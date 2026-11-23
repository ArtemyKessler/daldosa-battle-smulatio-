using System;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using Harfagri.Combat.Core.Engine;
using Harfagri.Combat.Core.Rules;
using Harfagri.Combat.Core.State;

namespace Harfagri.Combat.Sim
{
    /// <summary>
    /// Турнир «все против всех»: для каждой пары ботов --games партий, стороны и первый ход чередуются,
    /// кубы партии №i общие для всех пар. В ячейке — процент побед бота строки над ботом столбца (ничьи не считаются).
    /// </summary>
    public static class Tournament
    {
        public static void Run(Options o)
        {
            var bots = o.Matrix!;
            int k = bots.Length;
            var pct = new double[k, k];
            var ci = new string[k, k];
            var throwsMedian = new int[k, k];
            var sw = Stopwatch.StartNew();
            Console.WriteLine($"Турнир: {string.Join(", ", bots)}; по {o.Games:N0} партий на пару; веса {o.Weights}");

            for (int i = 0; i < k; i++)
                for (int j = i + 1; j < k; j++)
                {
                    var (wins, decided, medianThrows) = PlayPair(o, bots[i], bots[j]);
                    double p = decided == 0 ? 0 : (double)wins / decided;
                    var (lo, hi) = Report.Wilson(wins, decided);
                    pct[i, j] = p; pct[j, i] = 1 - p;
                    ci[i, j] = $"±{(hi - lo) / 2:P1}"; ci[j, i] = ci[i, j];
                    throwsMedian[i, j] = throwsMedian[j, i] = medianThrows;
                    Console.WriteLine($"  {bots[i]} против {bots[j]}: {p:P1} (95%: {lo:P1}–{hi:P1}), медиана {medianThrows} бросков");
                }

            Console.WriteLine();
            Console.Write($"{"",-14}");
            foreach (var b in bots) Console.Write($"{b,14}");
            Console.WriteLine();
            for (int i = 0; i < k; i++)
            {
                Console.Write($"{bots[i],-14}");
                for (int j = 0; j < k; j++) Console.Write(i == j ? $"{"—",14}" : $"{pct[i, j],14:P1}");
                Console.WriteLine();
            }
            Console.WriteLine($"Время: {sw.Elapsed.TotalSeconds:F1} с");
        }

        /// <summary>Победы бота x над y. В чётных партиях x сидит за A, в нечётных за B.</summary>
        public static (int wins, int decided, int medianThrows) PlayPair(Options o, string x, string y)
        {
            int n = o.Games;
            int wins = 0, decided = 0;
            var throws = new int[n];
            Parallel.For(0, n, new ParallelOptions { MaxDegreeOfParallelism = o.Threads },
                () => new BattleRunner(new DaldosRules(o.Rules)),
                (g, _, runner) =>
                {
                    bool xIsA = (g / 2) % 2 == 0; // первый ход чередуется по g, места — по g/2: все 4 сочетания поровну
                    var r = Program.PlayOne(o, g, null, runner, xIsA ? x : y, xIsA ? y : x);
                    throws[g] = r.Throws;
                    if (r.Winner.HasValue)
                    {
                        Interlocked.Increment(ref decided);
                        var xSide = xIsA ? Player.A : Player.B;
                        if (r.Winner.Value == xSide) Interlocked.Increment(ref wins);
                    }
                    return runner;
                },
                _ => { });
            Array.Sort(throws);
            return (wins, decided, throws[n / 2]);
        }
    }
}
