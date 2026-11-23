using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Harfagri.Combat.Ai;
using Harfagri.Combat.Core.Dice;
using Harfagri.Combat.Core.Engine;
using Harfagri.Combat.Core.Rules;
using Harfagri.Combat.Core.State;

namespace Harfagri.Combat.Sim
{
    /// <summary>
    /// Таблица «шанс победы по числу фишек» и разбор сдачи.
    /// 1) Первая половина партий строит таблицу: перед каждым броском для обеих сторон пишется (свои, чужие) → выиграл ли.
    /// 2) Вторая половина (другие сиды) проверяет порог сдачи X: в какой момент сторона сдалась бы,
    ///    как часто она на самом деле выиграла бы (ошибочная сдача) и сколько бросков экономится.
    /// </summary>
    public static class Endgame
    {
        private sealed class Trace : IBattleObserver
        {
            public readonly List<(byte a, byte b)> Alive = new List<(byte, byte)>(128);
            public void OnReroll(Player p, DiceRoll before, RerollChoice choice, DiceRoll after) { }
            public void OnThrow(BattleState before, DiceRoll roll, IReadOnlyList<TurnMove> moves, int chosen, MoveOutcome outcome, BattleState after)
                => Alive.Add(((byte)before.Alive(Player.A), (byte)before.Alive(Player.B)));
        }

        public static void Run(Options o)
        {
            int n = o.Games, full = o.Rules.EffectivePieces;
            var games = Play(o, 0, n);
            var table = new WinTable(full);
            foreach (var (trace, winner) in games)
            {
                if (winner == null) continue;
                foreach (var (a, b) in trace.Alive.Distinct())
                {
                    table.Add(a, b, winner == Player.A);
                    table.Add(b, a, winner == Player.B);
                }
            }

            Console.WriteLine($"Шанс победы по числу фишек: боты {o.AgentA} / {o.AgentB}, отряды {o.SquadA} / {o.SquadB}, {n:N0} партий");
            Console.WriteLine("Строка — свои фишки, столбец — чужие; клетка — доля побед того, у кого строка (пусто — меньше 30 случаев).");
            Console.Write("     ");
            for (int b = full; b >= 2; b--) Console.Write($"{b,5}");
            Console.WriteLine();
            for (int a = full; a >= 2; a--)
            {
                Console.Write($"{a,5}");
                for (int b = full; b >= 2; b--)
                    Console.Write(table.Count(a, b) >= 30 ? $"{table.Raw(a, b) * 100,5:F0}" : "     ");
                Console.WriteLine();
            }

            // Проверка сдачи на других партиях.
            var test = Play(o, n, n);
            long totalThrows = test.Sum(g => (long)g.trace.Alive.Count);
            int decided = test.Count(g => g.winner != null);
            // Хвост: доля бросков после момента, когда у кого-то шанс по таблице ≥ 95 %.
            long tail = 0;
            foreach (var (trace, _) in test)
                for (int t = 0; t < trace.Alive.Count; t++)
                {
                    var (a, b) = trace.Alive[t];
                    if (table.Estimate(a, b) >= 0.95 || table.Estimate(b, a) >= 0.95) { tail += trace.Alive.Count - t; break; }
                }
            Console.WriteLine();
            Console.WriteLine($"Хвост партии: {(double)tail / totalThrows:P1} бросков идут после момента, когда у кого-то шанс ≥ 95 %.");
            Console.WriteLine($"{"Порог сдачи",12}{"Сдаются в",12}{"Зря (выиграли бы)",20}{"Бросков экономится",20}");
            foreach (double x in new[] { 0.02, 0.05, 0.10, 0.15, 0.20, 0.30 })
            {
                int surrenders = 0, wrong = 0; long saved = 0;
                foreach (var (trace, winner) in test)
                {
                    if (winner == null) continue;
                    for (int t = 0; t < trace.Alive.Count; t++)
                    {
                        var (a, b) = trace.Alive[t];
                        Player? quitter = table.Estimate(a, b) < x ? Player.A : table.Estimate(b, a) < x ? Player.B : (Player?)null;
                        if (quitter == null) continue;
                        surrenders++;
                        if (winner == quitter) wrong++;
                        saved += trace.Alive.Count - t;
                        break;
                    }
                }
                Console.WriteLine($"{x,12:P0}{(double)surrenders / decided,12:P1}{(surrenders == 0 ? 0 : (double)wrong / surrenders),20:P1}{(double)saved / totalThrows,20:P1}");
            }
            Console.WriteLine("«Сдаются в» — доля партий, где сдача сработала бы; «зря» — среди них доля, где сдавшийся на деле выиграл.");
            Console.WriteLine();
            Console.WriteLine("Таблица для кода (свои, чужие → шанс, сглажено):");
            Console.WriteLine(table.ToCode());
        }

        /// <summary>Таблица шансов из партий heuristic против heuristic на правилах прогона (свои сиды, не пересекаются с основными).</summary>
        public static WinTable BuildTable(Options o, int games)
        {
            var saved = (o.AgentA, o.AgentB, o.SquadA, o.SquadB);
            o.AgentA = o.AgentB = "heuristic";
            o.SquadA = o.SquadB = Squad.Warriors();
            var list = Play(o, 1_000_000_000, games);
            (o.AgentA, o.AgentB, o.SquadA, o.SquadB) = saved;
            var table = new WinTable(o.Rules.EffectivePieces);
            foreach (var (trace, winner) in list)
            {
                if (winner == null) continue;
                foreach (var (a, b) in trace.Alive.Distinct())
                {
                    table.Add(a, b, winner == Player.A);
                    table.Add(b, a, winner == Player.B);
                }
            }
            return table;
        }

        private static List<(Trace trace, Player? winner)> Play(Options o, int from, int count)
        {
            var res = new (Trace, Player?)[count];
            Parallel.For(0, count, new ParallelOptions { MaxDegreeOfParallelism = o.Threads },
                () => new BattleRunner(new DaldosRules(o.Rules)),
                (i, _, runner) =>
                {
                    var tr = new Trace();
                    var r = Program.PlayOne(o, from + i, tr, runner);
                    res[i] = (tr, r.Winner);
                    return runner;
                }, _ => { });
            return res.ToList();
        }
    }
}
