using System.Collections.Generic;
using Harfagri.Combat.Core.Dice;
using Harfagri.Combat.Core.Engine;
using Harfagri.Combat.Core.Rules;
using Harfagri.Combat.Core.State;

namespace Harfagri.Combat.Ai
{
    /// <summary>
    /// «Новичок»: берёт, если может; иначе активирует; иначе двигает самую продвинутую фишку.
    /// Ничего не знает об угрозах.
    /// </summary>
    public sealed class GreedyAgent : IAgent
    {
        private readonly Pcg32 _rng;
        private BattleState? _work;

        public GreedyAgent(Pcg32 rng) { _rng = rng; }
        public string Name => "Greedy";

        public int ChooseMove(BattleState s, DiceRoll roll, IReadOnlyList<TurnMove> moves, DaldosRules rules)
        {
            var me = s.ToMove;
            int best = -1, bestScore = int.MinValue, ties = 0;
            for (int k = 0; k < moves.Count; k++)
            {
                _work ??= s.Clone();
                _work.CopyFrom(s);
                var o = rules.Apply(_work, moves[k]);
                int lead = 0;
                for (int i = 0; i < _work.PiecesPerPlayer; i++)
                    if (_work.IsAlive(me, i) && _work.IsDalled(me, i) && _work.Position(me, i) > lead) lead = _work.Position(me, i);
                int score = (o.Captures + o.Wounds) * 1000 + o.Activations * 100 + lead;
                if (score > bestScore) { bestScore = score; best = k; ties = 1; }
                else if (score == bestScore && _rng.NextInt(++ties) == 0) best = k; // случайный среди равных
            }
            return best;
        }

        private readonly List<TurnMove> _check = new List<TurnMove>(64);

        /// <summary>Новичок тратит удачу только на пропавший бросок: перебрасывает оба куба.</summary>
        public RerollChoice ChooseReroll(BattleState s, DiceRoll roll, DaldosRules rules)
        {
            rules.GenerateMoves(s, roll, _check);
            return _check.Count == 1 && _check[0].Kind == MoveKind.Pass ? RerollChoice.Both : RerollChoice.None;
        }
    }

    /// <summary>
    /// «Умелый игрок»: пробует каждый ход и выбирает позицию с лучшей оценкой (материал, активные фишки,
    /// угрозы на следующем броске противника). Эти же веса потом пойдут в ИИ врага в игре.
    /// </summary>
    public sealed class HeuristicAgent : IAgent
    {
        private readonly Pcg32 _rng;
        private readonly Evaluator _eval;
        private BattleState? _work;

        private readonly RerollAdvisor _reroll;

        public HeuristicAgent(Pcg32 rng, EvalWeights? weights = null, double rerollThreshold = RerollAdvisor.DefaultThreshold)
        {
            _rng = rng;
            _eval = new Evaluator(weights ?? new EvalWeights());
            _reroll = new RerollAdvisor(_eval, rerollThreshold);
        }

        public string Name => "Heuristic";

        public RerollChoice ChooseReroll(BattleState s, DiceRoll roll, DaldosRules rules) => _reroll.Choose(s, roll, rules);

        public int ChooseMove(BattleState s, DiceRoll roll, IReadOnlyList<TurnMove> moves, DaldosRules rules)
        {
            var me = s.ToMove;
            int best = -1, ties = 0;
            double bestScore = double.NegativeInfinity;
            for (int k = 0; k < moves.Count; k++)
            {
                _work ??= s.Clone();
                _work.CopyFrom(s);
                rules.Apply(_work, moves[k]);
                rules.ApplyEnvironment(_work, roll);
                double score = _eval.Evaluate(_work, me, rules);
                if (score > bestScore + 1e-9) { bestScore = score; best = k; ties = 1; }
                else if (score > bestScore - 1e-9 && _rng.NextInt(++ties) == 0) best = k;
            }
            return best;
        }
    }

    /// <summary>
    /// Перебор на один бросок вперёд (expectimax глубины 1): для каждого своего хода усредняет по 16 броскам
    /// противника его лучший ответ по той же оценке. «Потолок» умения: если он не сильнее Heuristic,
    /// глубокого планирования в бою нет. Примерно в 100 раз медленнее Heuristic.
    /// </summary>
    public sealed class LookaheadAgent : IAgent
    {
        private readonly Pcg32 _rng;
        private readonly Evaluator _eval;
        private readonly List<TurnMove> _replies = new List<TurnMove>(64);
        private BattleState? _afterMine;
        private BattleState? _afterReply;
        private static readonly DiceRoll[] AllRolls = BuildRolls();

        private readonly RerollAdvisor _reroll;

        public LookaheadAgent(Pcg32 rng, EvalWeights? weights = null, double rerollThreshold = RerollAdvisor.DefaultThreshold)
        {
            _rng = rng;
            _eval = new Evaluator(weights ?? new EvalWeights());
            _reroll = new RerollAdvisor(_eval, rerollThreshold);
        }

        public string Name => "Lookahead";

        /// <summary>Перебросы решает так же, как Heuristic: перебор на ход вперёд для 16 бросков был бы слишком дорог.</summary>
        public RerollChoice ChooseReroll(BattleState s, DiceRoll roll, DaldosRules rules) => _reroll.Choose(s, roll, rules);

        public int ChooseMove(BattleState s, DiceRoll roll, IReadOnlyList<TurnMove> moves, DaldosRules rules)
        {
            var me = s.ToMove;
            var them = me.Other();
            int best = -1, ties = 0;
            double bestScore = double.NegativeInfinity;
            // Ходы копируем: rules.GenerateMoves ниже не должен трогать список раннера, но на всякий случай.
            var mine = new TurnMove[moves.Count];
            for (int k = 0; k < moves.Count; k++) mine[k] = moves[k];

            for (int k = 0; k < mine.Length; k++)
            {
                _afterMine ??= s.Clone();
                _afterMine.CopyFrom(s);
                rules.Apply(_afterMine, mine[k]);
                rules.ApplyEnvironment(_afterMine, roll);
                double score;
                if (rules.Winner(_afterMine) == me)
                {
                    score = 1e6;
                }
                else
                {
                    bool extra = rules.GrantsExtraThrow(roll);
                    _afterMine.ToMove = extra ? me : them;
                    double sum = 0;
                    foreach (var r in AllRolls)
                    {
                        rules.GenerateMoves(_afterMine, r, _replies);
                        // Ход делает тот, чья очередь: противник минимизирует мою оценку, я (при доп. броске) максимизирую.
                        bool maximize = _afterMine.ToMove == me;
                        double bestReply = maximize ? double.NegativeInfinity : double.PositiveInfinity;
                        for (int j = 0; j < _replies.Count; j++)
                        {
                            _afterReply ??= _afterMine.Clone();
                            _afterReply.CopyFrom(_afterMine);
                            rules.Apply(_afterReply, _replies[j]);
                            rules.ApplyEnvironment(_afterReply, r);
                            // После ответа следующим бросает соперник того, кто ходил (доп. броски глубже не смотрим).
                            double v = maximize ? _eval.Evaluate(_afterReply, me, rules) : -_eval.Evaluate(_afterReply, them, rules);
                            if (maximize ? v > bestReply : v < bestReply) bestReply = v;
                        }
                        sum += bestReply;
                    }
                    score = sum / AllRolls.Length;
                }
                if (score > bestScore + 1e-9) { bestScore = score; best = k; ties = 1; }
                else if (score > bestScore - 1e-9 && _rng.NextInt(++ties) == 0) best = k;
            }
            return best;
        }

        private static DiceRoll[] BuildRolls()
        {
            var arr = new DiceRoll[16];
            int n = 0;
            for (int a = 1; a <= 4; a++)
                for (int b = 1; b <= 4; b++)
                    arr[n++] = new DiceRoll(a, b);
            return arr;
        }
    }

    /// <summary>
    /// Любой бот + с шансом p случайный ход. Плавная шкала сложности ИИ врагов
    /// и способ получить «умелого на 55%».
    /// </summary>
    public sealed class NoisyAgent : IAgent
    {
        private readonly IAgent _inner;
        private readonly Pcg32 _rng;
        private readonly int _noisePercent;

        public NoisyAgent(IAgent inner, Pcg32 rng, int noisePercent)
        {
            _inner = inner;
            _rng = rng;
            _noisePercent = noisePercent;
        }

        public string Name => $"{_inner.Name}~{_noisePercent}%";

        public int ChooseMove(BattleState s, DiceRoll roll, IReadOnlyList<TurnMove> moves, DaldosRules rules)
        {
            if (_rng.NextInt(100) < _noisePercent) return _rng.NextInt(moves.Count);
            return _inner.ChooseMove(s, roll, moves, rules);
        }

        public RerollChoice ChooseReroll(BattleState s, DiceRoll roll, DaldosRules rules) => _inner.ChooseReroll(s, roll, rules);
    }

    /// <summary>
    /// Создание ботов по имени: random, greedy, heuristic, lookahead; heuristic~30 — 30% случайных ходов;
    /// heuristic@10,1.5,7,1.5 — свои веса; heuristic#3 — порог переброса 3 (# 99 — не тратит удачу).
    /// heuristic!5 — сдаётся при шансе ниже 5 % (нужна AgentFactory.SurrenderTable).
    /// Порядок суффиксов: имя#порог~шум@веса!сдача.
    /// </summary>
    public static class AgentFactory
    {
        public static readonly string[] Known = { "random", "greedy", "heuristic", "lookahead" };

        /// <summary>Таблица шансов для сдачи (суффикс !N — сдаётся при шансе ниже N %). Задаёт раннер симуляции.</summary>
        public static WinTable? SurrenderTable;

        public static IAgent Create(string spec, ulong seed, EvalWeights? weights = null)
        {
            int bang = spec.IndexOf('!');
            if (bang >= 0)
            {
                // heuristic!5 — сдаётся, когда шанс по таблице ниже 5 %
                double x = double.Parse(spec.Substring(bang + 1).TrimEnd('%'), System.Globalization.CultureInfo.InvariantCulture) / 100;
                var inner = Create(spec.Substring(0, bang), seed, weights);
                if (SurrenderTable == null) throw new System.InvalidOperationException("Для сдачи нужна таблица шансов (AgentFactory.SurrenderTable)");
                return new SurrenderingAgent(inner, SurrenderTable, x);
            }
            int noise = 0;
            string name = spec;
            int at = spec.IndexOf('@');
            if (at >= 0)
            {
                // heuristic@10,1.5,7,1.5 — свои веса оценки (mat, act, danger, attack)
                weights = EvalWeights.Parse(spec.Substring(at + 1));
                spec = spec.Substring(0, at);
                name = spec;
            }
            double threshold = RerollAdvisor.DefaultThreshold;
            int tilde = spec.IndexOf('~');
            if (tilde >= 0)
            {
                name = spec.Substring(0, tilde);
                noise = int.Parse(spec.Substring(tilde + 1).TrimEnd('%'));
            }
            int hash = name.IndexOf('#');
            if (hash >= 0)
            {
                threshold = double.Parse(name.Substring(hash + 1), System.Globalization.CultureInfo.InvariantCulture);
                name = name.Substring(0, hash);
            }
            IAgent agent;
            switch (name.ToLowerInvariant())
            {
                case "random": agent = new RandomAgent(new Pcg32(seed, 11)); break;
                case "greedy": agent = new GreedyAgent(new Pcg32(seed, 12)); break;
                case "heuristic": agent = new HeuristicAgent(new Pcg32(seed, 13), weights, threshold); break;
                case "lookahead": agent = new LookaheadAgent(new Pcg32(seed, 14), weights, threshold); break;
                default: throw new System.ArgumentException($"Неизвестный бот {spec}. Есть: {string.Join(", ", Known)}");
            }
            return noise > 0 ? new NoisyAgent(agent, new Pcg32(seed, 15), noise) : agent;
        }
    }
}
