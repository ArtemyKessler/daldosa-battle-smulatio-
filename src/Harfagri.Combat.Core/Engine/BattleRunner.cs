using System;
using System.Collections.Generic;
using Harfagri.Combat.Core.Dice;
using Harfagri.Combat.Core.Rules;
using Harfagri.Combat.Core.State;

namespace Harfagri.Combat.Core.Engine
{
    /// <summary>Итог партии.</summary>
    public sealed class BattleResult
    {
        /// <summary>Победитель; null — ничья по лимиту бросков.</summary>
        public Player? Winner;
        /// <summary>Кто сдался (null — партия доиграна).</summary>
        public Player? SurrenderedBy;
        public Player FirstPlayer;
        public int Throws;
        /// <summary>Бросков, где у игрока был выбор (больше одного допустимого хода).</summary>
        public readonly int[] Decisions = new int[2];
        /// <summary>Пропавших бросков (нет допустимого хода).</summary>
        public readonly int[] Passes = new int[2];
        /// <summary>Самая длинная серия пропавших бросков подряд.</summary>
        public readonly int[] MaxPassStreak = new int[2];
        /// <summary>То же, но без ожидания первого дала: серия считается, только пока у игрока есть активная фишка.</summary>
        public readonly int[] MaxPassStreakInPlay = new int[2];
        public readonly int[] Captures = new int[2];
        /// <summary>Ранения (Харальд отступил вместо снятия), нанесённые игроком.</summary>
        public readonly int[] Wounds = new int[2];
        public readonly int[] Shots = new int[2];
        public int StormShifts;
        /// <summary>Сколько фишек смыло за борт (обе стороны).</summary>
        public int StormLosses;
        public readonly int[] PiecesLeft = new int[2];
        /// <summary>Сколько перебросов сделал игрок.</summary>
        public readonly int[] Rerolls = new int[2];
        /// <summary>Сколько удачи игрок получил в бою (за потери и пропуски).</summary>
        public readonly int[] LuckGained = new int[2];
        /// <summary>Наибольшее отставание игрока по числу фишек за партию (для метрики камбэков).</summary>
        public readonly int[] MaxDeficit = new int[2];
        /// <summary>Сумма числа вариантов хода по броскам — для метрики «решений за ход».</summary>
        public long OptionsTotal;
    }

    /// <summary>Наблюдатель партии: журнал событий, ASCII-вывод, будущие саги.</summary>
    public interface IBattleObserver
    {
        /// <summary>
        /// Решение о перебросе (вызывается на каждый вопрос агенту, и на отказ тоже: тогда choice = None,
        /// after = before). Нужно для записи партии: сид + все решения = повтор.
        /// </summary>
        void OnReroll(Player p, DiceRoll before, RerollChoice choice, DiceRoll after);

        void OnThrow(BattleState before, DiceRoll roll, IReadOnlyList<TurnMove> moves, int chosen, MoveOutcome outcome, BattleState after);
    }

    /// <summary>
    /// Цикл партии: бросок → список ходов → выбор → применение → проверка конца.
    /// Партия полностью определяется источником бросков и решениями агентов.
    /// </summary>
    public sealed class BattleRunner
    {
        private readonly DaldosRules _rules;
        private readonly List<TurnMove> _moves = new List<TurnMove>(64);
        private BattleState? _before;

        public BattleRunner(DaldosRules rules) { _rules = rules; }

        public DaldosRules Rules => _rules;

        public BattleResult Play(IAgent agentA, IAgent agentB, IDiceSource dice, Player first,
            IBattleObserver? observer = null, BattleState? start = null, Squad? squadA = null, Squad? squadB = null)
        {
            var s = start?.Clone() ?? BattleState.Initial(_rules.Config, first, squadA, squadB);
            s.ToMove = first;
            var r = new BattleResult { FirstPlayer = first };
            var streak = new int[2];
            var streakInPlay = new int[2];
            int maxThrows = _rules.Config.MaxThrows;

            while (true)
            {
                var winner = _rules.Winner(s);
                if (winner.HasValue) { r.Winner = winner; break; }
                if (r.Throws >= maxThrows) { r.Winner = null; break; }

                var p = s.ToMove;
                int pi = (int)p;
                var agent = p == Player.A ? agentA : agentB;
                if (agent is ISurrenderPolicy sp && sp.ShouldSurrender(s, _rules))
                {
                    r.Winner = p.Other();
                    r.SurrenderedBy = p;
                    break;
                }
                var roll = dice.Roll();
                r.Throws++;
                roll = Reroll(s, p, roll, agent, dice, r, observer);
                _rules.GenerateMoves(s, roll, _moves);
                r.OptionsTotal += _moves.Count;

                int chosen = 0;
                if (_moves.Count > 1)
                {
                    r.Decisions[pi]++;
                    chosen = agent.ChooseMove(s, roll, _moves, _rules);
                    if (chosen < 0 || chosen >= _moves.Count)
                        throw new InvalidOperationException($"{agent.Name} выбрал несуществующий ход {chosen}");
                }

                var move = _moves[chosen];
                if (move.Kind == MoveKind.Pass)
                {
                    r.Passes[pi]++;
                    GainLuck(s, p, _rules.Config.LuckOnPass, r);
                    streak[pi]++;
                    if (streak[pi] > r.MaxPassStreak[pi]) r.MaxPassStreak[pi] = streak[pi];
                    if (HasActive(s, p))
                    {
                        streakInPlay[pi]++;
                        if (streakInPlay[pi] > r.MaxPassStreakInPlay[pi]) r.MaxPassStreakInPlay[pi] = streakInPlay[pi];
                    }
                    else streakInPlay[pi] = 0;
                }
                else
                {
                    streak[pi] = 0;
                    streakInPlay[pi] = 0;
                }

                if (observer != null)
                {
                    _before ??= s.Clone();
                    _before.CopyFrom(s);
                }
                var outcome = _rules.Apply(s, move);
                outcome.StormShifts = _rules.ApplyEnvironment(s, roll, out int washed);
                r.StormLosses += washed;
                r.Captures[pi] += outcome.Captures;
                r.Wounds[pi] += outcome.Wounds;
                r.Shots[pi] += outcome.Shots;
                r.StormShifts += outcome.StormShifts;
                int losses = outcome.Captures + outcome.Wounds + outcome.Shots;
                if (losses > 0) GainLuck(s, p.Other(), losses * _rules.Config.LuckOnLoss, r);
                int diff = s.Alive(Player.B) - s.Alive(Player.A);
                if (diff > r.MaxDeficit[0]) r.MaxDeficit[0] = diff;
                if (-diff > r.MaxDeficit[1]) r.MaxDeficit[1] = -diff;
                observer?.OnThrow(_before!, roll, _moves, chosen, outcome, s);

                if (!_rules.GrantsExtraThrow(roll)) s.ToMove = p.Other();
            }

            r.PiecesLeft[0] = s.Alive(Player.A);
            r.PiecesLeft[1] = s.Alive(Player.B);
            return r;
        }

        private DiceRoll Reroll(BattleState s, Player p, DiceRoll roll, IAgent agent, IDiceSource dice, BattleResult r, IBattleObserver? observer)
        {
            var cfg = _rules.Config;
            for (int n = 0; n < cfg.MaxRerollsPerThrow; n++)
            {
                int luck = s.Luck(p);
                if (luck < cfg.RerollOneCost && luck < cfg.RerollBothCost) break;
                if (cfg.RerollOnlyWhenNoMove)
                {
                    _rules.GenerateMoves(s, roll, _moves);
                    if (_moves.Count != 1 || _moves[0].Kind != MoveKind.Pass) break;
                }
                var choice = agent.ChooseReroll(s, roll, _rules);
                int cost = choice == RerollChoice.Both ? cfg.RerollBothCost : cfg.RerollOneCost;
                if (choice == RerollChoice.None || cost > luck)
                {
                    observer?.OnReroll(p, roll, RerollChoice.None, roll);
                    break;
                }
                var before = roll;
                switch (choice)
                {
                    case RerollChoice.First: roll = new DiceRoll(dice.RollDie(), roll.D2); break;
                    case RerollChoice.Second: roll = new DiceRoll(roll.D1, dice.RollDie()); break;
                    default: roll = dice.Roll(); break;
                }
                s.SetLuck(p, luck - cost);
                r.Rerolls[(int)p]++;
                observer?.OnReroll(p, before, choice, roll);
            }
            return roll;
        }

        private static bool HasActive(BattleState s, Player p)
        {
            for (int i = 0; i < s.PiecesPerPlayer; i++)
                if (s.IsAlive(p, i) && s.IsDalled(p, i)) return true;
            return false;
        }

        private void GainLuck(BattleState s, Player p, int amount, BattleResult r)
        {
            if (amount <= 0) return;
            int before = s.Luck(p);
            int after = Math.Min(_rules.Config.LuckMax, before + amount);
            if (after <= before) return;
            s.SetLuck(p, after);
            r.LuckGained[(int)p] += after - before;
        }
    }
}
