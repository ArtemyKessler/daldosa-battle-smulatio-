using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Harfagri.Combat.Core.Engine;
using Harfagri.Combat.Core.Rules;
using Harfagri.Combat.Core.State;

namespace Harfagri.Combat.Sim
{
    /// <summary>
    /// Рейтинг отрядов (решение 8 плана): все отряды играют со всеми одним ботом (--a за A, --b за B,
    /// стороны чередуются), по исходам подбирается модель Брэдли — Терри в шкале Эло (первый отряд = 0).
    /// Потом методом наименьших квадратов подбирается формула «очки фишек»: рейтинг ≈ сумма цен
    /// особых фишек + цена удачи − цена недостающих фишек.
    /// </summary>
    public static class Rating
    {
        public static readonly string[] DefaultSquads =
        {
            "warriors", "size:15", "size:14", "size:13", "size:12", "size:10",
            "veteran", "berserker", "shieldbearer", "archer", "harald",
            "veteran*3", "berserker*3", "shieldbearer*3", "archer*2,berserker*2",
            "harald,berserker*2,shieldbearer,archer",
            "harald,veteran*3,berserker*2,shieldbearer*2,archer*2",
            "luck:1", "luck:3", "harald,berserker*2,shieldbearer,archer,luck:2", "size:12,luck:3", "size:13,harald,berserker*2",
        };

        private static readonly PieceKind[] Specials = { PieceKind.Veteran, PieceKind.Berserker, PieceKind.Shieldbearer, PieceKind.Archer, PieceKind.Harald };

        public static void Run(Options o)
        {
            var squads = o.Rating!.Select(Squad.Parse).ToArray();
            int m = squads.Length;
            var score = new double[m, m]; // очки i против j (победа 1, ничья 0.5)
            var games = new int[m, m];
            int full = o.Rules.EffectivePieces;
            Console.WriteLine($"Рейтинг отрядов: боты {o.AgentA} / {o.AgentB}, {o.Games:N0} партий на пару, {m} отрядов, {m * (m - 1) / 2} пар");
            var sw = System.Diagnostics.Stopwatch.StartNew();

            for (int i = 0; i < m; i++)
                for (int j = i + 1; j < m; j++)
                {
                    double si = 0;
                    var lockObj = new object();
                    Parallel.For(0, o.Games, new ParallelOptions { MaxDegreeOfParallelism = o.Threads },
                        () => (runner: new BattleRunner(new DaldosRules(o.Rules)), local: 0.0),
                        (g, _, st) =>
                        {
                            // Пары меняются местами по номеру партии, чтобы отряд не был привязан к боту A или B.
                            bool swap = (g / 2) % 2 == 1;
                            var r = Program.PlayOne(o, g, null, st.runner, null, null, swap ? squads[j] : squads[i], swap ? squads[i] : squads[j]);
                            var iSide = swap ? Player.B : Player.A;
                            double v = r.Winner == null ? 0.5 : r.Winner.Value == iSide ? 1 : 0;
                            return (st.runner, st.local + v);
                        },
                        st => { lock (lockObj) si += st.local; });
                    score[i, j] = si; score[j, i] = o.Games - si;
                    games[i, j] = games[j, i] = o.Games;
                }
            sw.Stop();

            var elo = FitElo(score, games);
            Console.WriteLine($"Сыграно за {sw.Elapsed.TotalSeconds:F0} с. Рейтинг (Эло, {squads[0]} = 0); «против первого» — ожидаемая доля побед по рейтингу:");
            Console.WriteLine($"{"Отряд",-52}{"Эло",7}{"против первого",16}");
            foreach (int i in Enumerable.Range(0, m).OrderByDescending(i => elo[i]))
                Console.WriteLine($"{squads[i],-52}{elo[i],7:F0}{Expected(elo[i] - elo[0]),16:P1}");

            // Проверка модели: насколько предсказанные проценты расходятся с наблюдёнными.
            double se = 0, maxErr = 0; int pairs = 0; string worst = "";
            for (int i = 0; i < m; i++)
                for (int j = i + 1; j < m; j++)
                {
                    double obs = score[i, j] / games[i, j], pred = Expected(elo[i] - elo[j]);
                    se += (obs - pred) * (obs - pred); pairs++;
                    if (Math.Abs(obs - pred) > maxErr) { maxErr = Math.Abs(obs - pred); worst = $"{squads[i]} против {squads[j]}: {obs:P1}, модель {pred:P1}"; }
                }
            Console.WriteLine($"Точность модели: средняя ошибка {Math.Sqrt(se / pairs):P1}, худшая пара {worst}");

            // Формула «очки фишек»: признаки — число особых фишек каждого типа, недостающие фишки, удача.
            int f = Specials.Length + 2;
            var x = new double[m, f];
            for (int i = 0; i < m; i++)
            {
                int size = squads[i].Size > 0 ? Math.Min(squads[i].Size, full) : full;
                for (int k = 0; k < size; k++)
                {
                    int idx = Array.IndexOf(Specials, KindAfterReorder(squads[i], k));
                    if (idx >= 0) x[i, idx]++;
                }
                x[i, Specials.Length] = full - size;
                x[i, Specials.Length + 1] = squads[i].Luck;
            }
            var w = LeastSquares(x, elo, m, f);
            double warrior = -w[Specials.Length];
            Console.WriteLine();
            Console.WriteLine("Формула «очки фишек» (наименьшие квадраты по рейтингу). Очки: обычный воин = 10.");
            Console.WriteLine($"{"Что",-28}{"Эло",8}{"Очки",8}");
            Console.WriteLine($"{"воин (недостающая фишка)",-28}{warrior,8:F0}{10,8:F0}");
            for (int k = 0; k < Specials.Length; k++)
                Console.WriteLine($"{"+ " + Specials[k].ToString().ToLowerInvariant() + " вместо воина",-28}{w[k],8:F0}{10 * w[k] / warrior,8:F1}");
            Console.WriteLine($"{"+ 1 удача",-28}{w[Specials.Length + 1],8:F0}{10 * w[Specials.Length + 1] / warrior,8:F1}");
            double fe = 0; double fmax = 0; string fworst = "";
            for (int i = 0; i < m; i++)
            {
                double pred = 0;
                for (int k = 0; k < f; k++) pred += x[i, k] * w[k];
                fe += (pred - elo[i]) * (pred - elo[i]);
                if (Math.Abs(pred - elo[i]) > fmax) { fmax = Math.Abs(pred - elo[i]); fworst = $"{squads[i]}: {elo[i]:F0}, формула {pred:F0}"; }
            }
            Console.WriteLine($"Ошибка формулы: {Math.Sqrt(fe / m):F0} Эло в среднем, худший отряд {fworst}");
            Console.WriteLine();
            Console.WriteLine("Целевая кривая в Эло: 55% = +35, 35% у слабого = −108, 15% = −301, 12.5% = −338, 10% = −382.");
            if (warrior > 1)
                Console.WriteLine($"В фишках: 35% ≈ {108 / warrior:F1} воина разницы, 10–15% ≈ {301 / warrior:F1}–{382 / warrior:F1} воина.");
        }

        /// <summary>Тип фишки на месте k после перестановки готовых к бою (как в BattleState.Initial) — порядок не важен, важен состав.</summary>
        private static PieceKind KindAfterReorder(Squad s, int k) => s.KindAt(k);

        public static double Expected(double eloDiff) => 1 / (1 + Math.Pow(10, -eloDiff / 400));

        /// <summary>Брэдли — Терри методом MM (Hunter 2004), результат в шкале Эло, первый отряд = 0.</summary>
        public static double[] FitElo(double[,] score, int[,] games)
        {
            int m = score.GetLength(0);
            var g = Enumerable.Repeat(1.0, m).ToArray();
            for (int it = 0; it < 5000; it++)
            {
                double change = 0;
                for (int i = 0; i < m; i++)
                {
                    double w = 0, d = 0;
                    for (int j = 0; j < m; j++)
                    {
                        if (j == i || games[i, j] == 0) continue;
                        w += score[i, j];
                        d += games[i, j] / (g[i] + g[j]);
                    }
                    double ng = Math.Max(1e-9, (w + 0.5) / (d + 1e-12)); // +0.5 — от нулевых побед
                    change = Math.Max(change, Math.Abs(Math.Log(ng / g[i])));
                    g[i] = ng;
                }
                double norm = g[0];
                for (int i = 0; i < m; i++) g[i] /= norm;
                if (change < 1e-10) break;
            }
            return g.Select(v => 400 * Math.Log10(v)).ToArray();
        }

        private static double[] LeastSquares(double[,] x, double[] y, int n, int f)
        {
            var a = new double[f, f + 1];
            for (int i = 0; i < n; i++)
                for (int p = 0; p < f; p++)
                {
                    for (int q = 0; q < f; q++) a[p, q] += x[i, p] * x[i, q];
                    a[p, f] += x[i, p] * y[i];
                }
            for (int p = 0; p < f; p++) a[p, p] += 1e-6; // признак без данных → 0
            for (int c = 0; c < f; c++)
            {
                int piv = c;
                for (int r = c + 1; r < f; r++) if (Math.Abs(a[r, c]) > Math.Abs(a[piv, c])) piv = r;
                for (int k = 0; k <= f; k++) { var t = a[c, k]; a[c, k] = a[piv, k]; a[piv, k] = t; }
                for (int r = 0; r < f; r++)
                {
                    if (r == c) continue;
                    double fac = a[r, c] / a[c, c];
                    for (int k = c; k <= f; k++) a[r, k] -= fac * a[c, k];
                }
            }
            var w = new double[f];
            for (int p = 0; p < f; p++) w[p] = a[p, f] / a[p, p];
            return w;
        }
    }
}
