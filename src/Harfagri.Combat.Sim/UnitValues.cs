using System;
using Harfagri.Combat.Core.State;

namespace Harfagri.Combat.Sim
{
    /// <summary>
    /// Цена воинов: отряд A получает 1 или 3 особых фишки вместо воинов (от кормы), отряд B — только воины.
    /// Оба играют одним ботом (--a). Кубы партии №i общие для всех строк, стороны чередуются по номеру партии.
    /// Отклонение от 50% и есть цена модификатора в процентах победы.
    /// </summary>
    public static class UnitValues
    {
        public static void Run(Options o)
        {
            string bot = o.AgentA;
            Console.WriteLine($"Цена воинов: бот {bot} против себя же, {o.Games:N0} партий на строку, ряд {o.Rules.RowLength}, шторм {(o.Rules.Storm ? "да" : "нет")}, " +
                              $"проигрыш при одной {(o.Rules.LoseAtOnePiece ? "да" : "нет")}{(o.Rules.ReadyPosition >= 0 ? $", готовые с x={o.Rules.ReadyPosition}" : "")} {string.Join(" ", o.UnitNotes)}");
            Console.WriteLine($"{$"Отряд A (против {o.Rules.EffectivePieces} воинов)",-34}{"Победы A",10}{"95%",18}{"Медиана бросков",18}");
            var kinds = new[] { PieceKind.Veteran, PieceKind.Berserker, PieceKind.Shieldbearer, PieceKind.Archer, PieceKind.Harald };
            Row(o, bot, new Squad());
            foreach (var kind in kinds)
                foreach (int count in new[] { 1, 3 })
                {
                    if (kind == PieceKind.Harald && count > 1) continue;
                    var arr = new PieceKind[count];
                    for (int k = 0; k < count; k++) arr[k] = kind;
                    Row(o, bot, new Squad(arr));
                }
            Row(o, bot, Squad.Parse("harald,berserker,berserker,shieldbearer,archer"));
        }

        private static void Row(Options o, string bot, Squad squadA)
        {
            var saved = (o.SquadA, o.SquadB);
            o.SquadA = squadA;
            o.SquadB = Squad.Warriors();
            var (winsA, decided, median) = PlaySides(o, bot);
            o.SquadA = saved.Item1;
            o.SquadB = saved.Item2;
            var (lo, hi) = Report.Wilson(winsA, decided);
            double p = decided == 0 ? 0 : (double)winsA / decided;
            Console.WriteLine($"{squadA,-34}{p,10:P1}{$"{lo:P1}–{hi:P1}",18}{median,18}");
        }

        private static (int winsA, int decided, int median) PlaySides(Options o, string bot)
        {
            int n = o.Games, wins = 0, decided = 0;
            var throws = new int[n];
            System.Threading.Tasks.Parallel.For(0, n, new System.Threading.Tasks.ParallelOptions { MaxDegreeOfParallelism = o.Threads },
                () => new Harfagri.Combat.Core.Engine.BattleRunner(new Harfagri.Combat.Core.Rules.DaldosRules(o.Rules)),
                (g, _, runner) =>
                {
                    var r = Program.PlayOne(o, g, null, runner, bot, bot);
                    throws[g] = r.Throws;
                    if (r.Winner.HasValue)
                    {
                        System.Threading.Interlocked.Increment(ref decided);
                        if (r.Winner.Value == Player.A) System.Threading.Interlocked.Increment(ref wins);
                    }
                    return runner;
                },
                _ => { });
            Array.Sort(throws);
            return (wins, decided, throws[n / 2]);
        }
    }
}
