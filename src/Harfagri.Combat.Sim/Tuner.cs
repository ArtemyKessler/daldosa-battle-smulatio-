using System;
using Harfagri.Combat.Ai;

namespace Harfagri.Combat.Sim
{
    /// <summary>
    /// Подбор весов оценки: по очереди умножаем каждый вес на 0.5 и 2 (потом 0.75 и 1.33) и играем
    /// претендента против текущих лучших весов. Принимаем, только если нижняя граница 95% интервала выше 50%.
    /// </summary>
    public static class Tuner
    {
        public static void Run(Options o)
        {
            var best = o.Weights.Clone();
            Console.WriteLine($"Старт: {best}; {o.Games:N0} партий на сравнение");
            foreach (var factors in new[] { new[] { 0.5, 2.0 }, new[] { 0.75, 1.33 } })
            {
                bool improved = true;
                int round = 0;
                while (improved && round++ < 3)
                {
                    improved = false;
                    for (int wi = 0; wi < 4; wi++)
                        foreach (var f in factors)
                        {
                            var cand = best.Clone();
                            Scale(cand, wi, f);
                            var (wins, decided, _) = Tournament.PlayPair(o, "heuristic@" + cand.ToCsv(), "heuristic@" + best.ToCsv());
                            var (lo, hi) = Report.Wilson(wins, decided);
                            double p = (double)wins / Math.Max(decided, 1);
                            bool accept = lo > 0.5;
                            Console.WriteLine($"  {cand,-48} против лучших: {p:P1} (95%: {lo:P1}–{hi:P1}){(accept ? "  ← принято" : "")}");
                            if (accept) { best = cand; improved = true; }
                        }
                }
            }
            Console.WriteLine($"Итог: {best}  (--weights {best.ToCsv()})");
        }

        private static void Scale(EvalWeights w, int index, double f)
        {
            switch (index)
            {
                case 0: w.Material = Math.Round(w.Material * f, 2); break;
                case 1: w.Active = Math.Round(w.Active * f, 2); break;
                case 2: w.Danger = Math.Round(w.Danger * f, 2); break;
                default: w.Attack = Math.Round(w.Attack * f, 2); break;
            }
        }
    }
}
