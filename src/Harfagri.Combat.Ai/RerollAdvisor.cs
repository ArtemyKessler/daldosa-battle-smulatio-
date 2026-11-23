using System.Collections.Generic;
using Harfagri.Combat.Core.Dice;
using Harfagri.Combat.Core.Engine;
using Harfagri.Combat.Core.Rules;
using Harfagri.Combat.Core.State;

namespace Harfagri.Combat.Ai
{
    /// <summary>
    /// Решает, тратить ли удачу. Для каждого из 16 бросков считает лучшую оценку позиции после хода
    /// (как Heuristic). Ожидаемый выигрыш переброса = среднее по возможным новым броскам минус текущий бросок.
    /// Перебрасывает, если выигрыш больше порога. Порог — «цена» единицы удачи в единицах оценки
    /// (вес фишки в оценке по умолчанию 5); чем больше удачи в запасе, тем порог ниже.
    /// </summary>
    public sealed class RerollAdvisor
    {
        public const double DefaultThreshold = 4;

        private readonly Evaluator _eval;
        private readonly double _threshold;
        private readonly List<TurnMove> _moves = new List<TurnMove>(64);
        private readonly double[] _value = new double[16];
        private BattleState? _work;

        public RerollAdvisor(Evaluator eval, double threshold = DefaultThreshold)
        {
            _eval = eval;
            _threshold = threshold;
        }

        public double Threshold => _threshold;

        public RerollChoice Choose(BattleState s, DiceRoll roll, DaldosRules rules)
        {
            if (_threshold >= 99) return RerollChoice.None; // «никогда не тратит удачу»
            var me = s.ToMove;
            int luck = s.Luck(me);
            var cfg = rules.Config;
            for (int a = 1; a <= 4; a++)
                for (int b = 1; b <= 4; b++)
                    _value[Index(a, b)] = BestValue(s, new DiceRoll(a, b), me, rules);

            double now = _value[Index(roll.D1, roll.D2)];
            double both = 0, first = 0, second = 0;
            for (int f = 1; f <= 4; f++)
            {
                first += _value[Index(f, roll.D2)];
                second += _value[Index(roll.D1, f)];
                for (int g = 1; g <= 4; g++) both += _value[Index(f, g)];
            }
            // Выигрыш на единицу потраченной удачи.
            double gBoth = (both / 16 - now) / cfg.RerollBothCost;
            double gFirst = (first / 4 - now) / cfg.RerollOneCost;
            double gSecond = (second / 4 - now) / cfg.RerollOneCost;

            // Порог падает с запасом: при 1 единице — полный, при 4 — вдвое ниже.
            double threshold = _threshold / System.Math.Sqrt(System.Math.Max(1, luck));
            var choice = RerollChoice.None;
            double best = threshold;
            if (luck >= cfg.RerollOneCost && gFirst > best) { best = gFirst; choice = RerollChoice.First; }
            if (luck >= cfg.RerollOneCost && gSecond > best) { best = gSecond; choice = RerollChoice.Second; }
            if (luck >= cfg.RerollBothCost && gBoth > best) { choice = RerollChoice.Both; }
            return choice;
        }

        private static int Index(int a, int b) => (a - 1) * 4 + (b - 1);

        private double BestValue(BattleState s, DiceRoll roll, Player me, DaldosRules rules)
        {
            rules.GenerateMoves(s, roll, _moves);
            double best = double.NegativeInfinity;
            for (int k = 0; k < _moves.Count; k++)
            {
                _work ??= s.Clone();
                _work.CopyFrom(s);
                rules.Apply(_work, _moves[k]);
                rules.ApplyEnvironment(_work, roll);
                double v = rules.Winner(_work) == me ? 1000 : _eval.Evaluate(_work, me, rules);
                if (v > best) best = v;
            }
            return best;
        }
    }
}
