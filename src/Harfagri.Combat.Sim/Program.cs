using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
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
    /// Консольный прогон партий.
    ///   dotnet run -c Release --project src/Harfagri.Combat.Sim -- --games 100000 --a heuristic --b random
    ///   ... -- --matrix random,greedy,heuristic,lookahead --games 2000   турнир «все против всех»
    ///   ... -- --replay 17 --seed 42 --a heuristic --b greedy            напечатать партию №17 по броскам
    /// Боты: random, greedy, heuristic, lookahead; суффикс ~N — N% случайных ходов (heuristic~30).
    /// Флаги: --games N --seed S --rows L --dice fair|bag --threads T --csv путь --weights mat,act,danger,attack
    ///        --squad-a harald,berserker*2  --squad-b ...  отряды от кормы (остальные — воины); --storm шторм
    ///        --values  цена каждого типа воина в процентах побед
    ///        --unit veteran:start=easy  --unit shieldbearer:blocks=1,lives=2,guards=0  изменить параметры типа
    ///        --ready-at N  активные с начала стоят с x = N (99 — в носу); --lose-at-zero  выключить «проигрыш при одной фишке»
    ///        отряд может задавать размер и удачу: --squad-a harald,size:12,luck:2
    ///        --luck-on-loss N --luck-on-pass N --luck-max N --reroll-one N --reroll-both N --rerolls-per-throw N --reroll-pass-only  удача
    ///        бот heuristic#2 — порог переброса 2 (heuristic#99 — не тратит удачу)
    ///        --rating default | "отряд;отряд;..."  рейтинг отрядов (как Эло) и формула «очки фишек»
    ///        --endgame  таблица «шанс победы по числу фишек», хвост партии и разбор порога сдачи
    ///        бот heuristic!5 — сдаётся при шансе по таблице ниже 5 % (таблицу симуляция строит сама)
    ///        --storm-shift N --storm-overboard 0|1 --storm-no-sum 0|1 --storm-shot-min N  варианты шторма
    ///        --pieces N  фишек у каждого (стычка: 6–8)
    ///        --tune  подбор весов Heuristic (покоординатно, против текущих лучших)
    ///        --sternmost --lose-at-one --no-sum --capture-mid --larger --max-throws N
    /// </summary>
    public static class Program
    {
        public static int Main(string[] args)
        {
            CultureInfo.DefaultThreadCurrentCulture = CultureInfo.InvariantCulture;
            CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
            Console.OutputEncoding = System.Text.Encoding.UTF8;

            var o = Options.Parse(args);
            if (o == null) return 1;

            if (o.Values)
            {
                UnitValues.Run(o);
                return 0;
            }

            if (o.Tune)
            {
                Tuner.Run(o);
                return 0;
            }

            if (o.AgentA.Contains('!') || o.AgentB.Contains('!'))
                AgentFactory.SurrenderTable = Endgame.BuildTable(o, 10000);

            if (o.Endgame)
            {
                Endgame.Run(o);
                return 0;
            }

            if (o.Rating != null)
            {
                Rating.Run(o);
                return 0;
            }

            if (o.Matrix != null)
            {
                Tournament.Run(o);
                return 0;
            }

            if (o.Replay >= 0)
            {
                var result = PlayOne(o, o.Replay, new TextLogObserver(Console.Out));
                Console.WriteLine($"Итог: {(result.Winner?.ToString() ?? "ничья")}, бросков {result.Throws}");
                return 0;
            }

            var results = new GameRow[o.Games];
            var sw = Stopwatch.StartNew();
            Parallel.For(0, o.Games, new ParallelOptions { MaxDegreeOfParallelism = o.Threads },
                () => new BattleRunner(new DaldosRules(o.Rules)),
                (i, _, runner) =>
                {
                    results[i] = GameRow.From(i, PlayOne(o, i, null, runner));
                    return runner;
                },
                _ => { });
            sw.Stop();

            Report.Print(o, results, sw.Elapsed);
            if (o.CsvPath != null)
            {
                GameRow.WriteCsv(o.CsvPath, results);
                Console.WriteLine($"CSV: {o.CsvPath}");
            }
            return 0;
        }

        /// <summary>
        /// Партия №index: сид кубов и ботов выводится из базового сида и номера. Кубы партии №i одинаковы
        /// для любой пары ботов — так сравнение ботов и правил меньше зависит от случая.
        /// </summary>
        public static BattleResult PlayOne(Options o, long index, IBattleObserver? observer, BattleRunner? runner = null,
            string? specA = null, string? specB = null, Squad? squadA = null, Squad? squadB = null)
        {
            ulong gameSeed = Pcg32.Mix(o.Seed, (ulong)index);
            var diceRng = new Pcg32(gameSeed, 1);
            IDiceSource dice = o.Dice == "bag" ? new BagDice(diceRng) : new FairDice(diceRng);
            var a = AgentFactory.Create(specA ?? o.AgentA, Pcg32.Mix(gameSeed, 2), o.Weights);
            var b = AgentFactory.Create(specB ?? o.AgentB, Pcg32.Mix(gameSeed, 3), o.Weights);
            var first = index % 2 == 0 ? Player.A : Player.B; // стороны чередуются
            runner ??= new BattleRunner(new DaldosRules(o.Rules));
            return runner.Play(a, b, dice, first, observer, squadA: squadA ?? o.SquadA, squadB: squadB ?? o.SquadB);
        }
    }

    public sealed class Options
    {
        public int Games = 10000;
        public ulong Seed = 42;
        public string Dice = "fair";
        public int Threads = Environment.ProcessorCount;
        public string? CsvPath;
        public long Replay = -1;
        public string AgentA = "random";
        public string AgentB = "random";
        public string[]? Matrix;
        public bool Tune;
        public bool Values;
        public string[]? Rating;
        public bool Endgame;
        public System.Collections.Generic.List<string> UnitNotes = new System.Collections.Generic.List<string>();
        public Squad SquadA = Squad.Warriors();
        public Squad SquadB = Squad.Warriors();
        public EvalWeights Weights = new EvalWeights();
        public RulesConfig Rules = RulesConfig.Default();

        public static Options? Parse(string[] args)
        {
            var o = new Options();
            for (int i = 0; i < args.Length; i++)
            {
                string Next() => i + 1 < args.Length ? args[++i] : throw new ArgumentException($"Нет значения для {args[i]}");
                switch (args[i])
                {
                    case "--games": o.Games = int.Parse(Next()); break;
                    case "--seed": o.Seed = ulong.Parse(Next()); break;
                    case "--rows": o.Rules.RowLength = int.Parse(Next()); break;
                    case "--pieces": o.Rules.PiecesPerPlayer = int.Parse(Next()); break;
                    case "--dice": o.Dice = Next(); break;
                    case "--threads": o.Threads = int.Parse(Next()); break;
                    case "--csv": o.CsvPath = Next(); break;
                    case "--replay": o.Replay = long.Parse(Next()); break;
                    case "--max-throws": o.Rules.MaxThrows = int.Parse(Next()); break;
                    case "--sternmost": o.Rules.DalOnlySternmost = true; break;
                    case "--lose-at-one": o.Rules.LoseAtOnePiece = true; break;
                    case "--lose-at-zero": o.Rules.LoseAtOnePiece = false; break;
                    case "--ready-at": o.Rules.ReadyPosition = int.Parse(Next()); break;
                    case "--unit": UnitOverride.Apply(o.Rules, Next()); o.UnitNotes.Add(args[i]); break;
                    case "--no-sum": o.Rules.AllowSum = false; break;
                    case "--capture-mid": o.Rules.CaptureOnIntermediate = true; break;
                    case "--larger": o.Rules.MustUseLargerIfOnlyOne = true; break;
                    case "--a": o.AgentA = Next(); break;
                    case "--b": o.AgentB = Next(); break;
                    case "--matrix": o.Matrix = Next().Split(','); break;
                    case "--weights": o.Weights = EvalWeights.Parse(Next()); break;
                    case "--tune": o.Tune = true; break;
                    case "--values": o.Values = true; break;
                    case "--squad-a": o.SquadA = Squad.Parse(Next()); break;
                    case "--squad-b": o.SquadB = Squad.Parse(Next()); break;
                    case "--storm": o.Rules.Storm = true; break;
                    case "--storm-shift": o.Rules.StormShift = int.Parse(Next()); break;
                    case "--storm-overboard": o.Rules.StormOverboard = Next() != "0"; break;
                    case "--storm-no-sum": o.Rules.StormNoSum = Next() != "0"; break;
                    case "--storm-shot-min": o.Rules.StormShotMinDie = int.Parse(Next()); break;
                    case "--luck-on-loss": o.Rules.LuckOnLoss = int.Parse(Next()); break;
                    case "--luck-on-pass": o.Rules.LuckOnPass = int.Parse(Next()); break;
                    case "--luck-max": o.Rules.LuckMax = int.Parse(Next()); break;
                    case "--reroll-one": o.Rules.RerollOneCost = int.Parse(Next()); break;
                    case "--reroll-both": o.Rules.RerollBothCost = int.Parse(Next()); break;
                    case "--endgame": o.Endgame = true; break;
                    case "--reroll-pass-only": o.Rules.RerollOnlyWhenNoMove = true; break;
                    case "--rerolls-per-throw": o.Rules.MaxRerollsPerThrow = int.Parse(Next()); break;
                    case "--rating":
                        {
                            var v = Next();
                            o.Rating = v == "default" ? Sim.Rating.DefaultSquads : v.Split(';', StringSplitOptions.RemoveEmptyEntries);
                            break;
                        }
                    default:
                        Console.Error.WriteLine($"Неизвестный аргумент {args[i]}");
                        return null;
                }
            }
            if (o.Dice != "fair" && o.Dice != "bag") { Console.Error.WriteLine("--dice: fair или bag"); return null; }
            o.Rules.Validate();
            return o;
        }
    }

    public struct GameRow
    {
        public int Index;
        public sbyte Winner; // 0 = A, 1 = B, -1 = ничья
        public sbyte Surrendered; // кто сдался: 0 = A, 1 = B, -1 = никто
        public byte First;
        public int Throws;
        public int PassesA, PassesB, MaxPassStreak, CapturesA, CapturesB, DecisionsA, DecisionsB;
        public double AvgOptions;
        public int StormLosses, MaxPassStreakInPlay, RerollsA, RerollsB, LuckGainedA, LuckGainedB, MaxDeficitA, MaxDeficitB;

        public static GameRow From(int i, BattleResult r) => new GameRow
        {
            Index = i,
            Winner = r.Winner.HasValue ? (sbyte)r.Winner.Value : (sbyte)-1,
            First = (byte)r.FirstPlayer,
            Surrendered = r.SurrenderedBy.HasValue ? (sbyte)r.SurrenderedBy.Value : (sbyte)-1,
            Throws = r.Throws,
            PassesA = r.Passes[0], PassesB = r.Passes[1],
            MaxPassStreak = Math.Max(r.MaxPassStreak[0], r.MaxPassStreak[1]),
            CapturesA = r.Captures[0], CapturesB = r.Captures[1],
            DecisionsA = r.Decisions[0], DecisionsB = r.Decisions[1],
            AvgOptions = r.Throws > 0 ? (double)r.OptionsTotal / r.Throws : 0,
            StormLosses = r.StormLosses,
            MaxPassStreakInPlay = Math.Max(r.MaxPassStreakInPlay[0], r.MaxPassStreakInPlay[1]),
            RerollsA = r.Rerolls[0], RerollsB = r.Rerolls[1],
            LuckGainedA = r.LuckGained[0], LuckGainedB = r.LuckGained[1],
            MaxDeficitA = r.MaxDeficit[0], MaxDeficitB = r.MaxDeficit[1],
        };

        /// <summary>Сколько раз сторона отставала на 3+ фишки и сколько из них выиграла (камбэк).</summary>
        public static (int trailing, int comebacks) Comebacks(GameRow[] rows, int threshold = 3)
        {
            int t = 0, c = 0;
            foreach (var r in rows)
            {
                if (r.MaxDeficitA >= threshold) { t++; if (r.Winner == 0) c++; }
                if (r.MaxDeficitB >= threshold) { t++; if (r.Winner == 1) c++; }
            }
            return (t, c);
        }

        public static void WriteCsv(string path, GameRow[] rows)
        {
            using var w = new StreamWriter(path);
            w.WriteLine("game,winner,first,throws,passes_a,passes_b,max_pass_streak,captures_a,captures_b,decisions_a,decisions_b,avg_options,rerolls_a,rerolls_b,luck_gained_a,luck_gained_b,max_deficit_a,max_deficit_b,max_pass_streak_in_play,surrendered");
            foreach (var r in rows)
            {
                string win = r.Winner < 0 ? "draw" : r.Winner == 0 ? "A" : "B";
                w.WriteLine($"{r.Index},{win},{(r.First == 0 ? "A" : "B")},{r.Throws},{r.PassesA},{r.PassesB},{r.MaxPassStreak},{r.CapturesA},{r.CapturesB},{r.DecisionsA},{r.DecisionsB},{r.AvgOptions:F2},{r.RerollsA},{r.RerollsB},{r.LuckGainedA},{r.LuckGainedB},{r.MaxDeficitA},{r.MaxDeficitB},{r.MaxPassStreakInPlay},{(r.Surrendered < 0 ? "" : r.Surrendered == 0 ? "A" : "B")}");
            }
        }
    }

    public static class Report
    {
        public static void Print(Options o, GameRow[] rows, TimeSpan elapsed)
        {
            int n = rows.Length;
            int draws = rows.Count(r => r.Winner < 0);
            int decided = n - draws;
            int firstWins = rows.Count(r => r.Winner >= 0 && r.Winner == r.First);
            var throws = rows.Select(r => r.Throws).OrderBy(x => x).ToArray();
            long totalThrows = throws.Sum(x => (long)x);
            long passes = rows.Sum(r => (long)r.PassesA + r.PassesB);
            int streak3 = rows.Count(r => r.MaxPassStreak >= 3);
            int streak3InPlay = rows.Count(r => r.MaxPassStreakInPlay >= 3);
            double avgOptions = rows.Average(r => r.AvgOptions);

            Console.WriteLine($"Партий: {n:N0} за {elapsed.TotalSeconds:F1} с ({n / Math.Max(elapsed.TotalSeconds, 1e-9):N0} в секунду)");
            Console.WriteLine($"Правила: ряд {o.Rules.RowLength}, кубы {o.Dice}, только корма {(o.Rules.DalOnlySternmost ? "да" : "нет")}, " +
                              $"сумма {(o.Rules.AllowSum ? "да" : "нет")}, взятие в промежуточной {(o.Rules.CaptureOnIntermediate ? "да" : "нет")}, " +
                              $"проигрыш при одной {(o.Rules.LoseAtOnePiece ? "да" : "нет")}, лимит {o.Rules.MaxThrows}, сид {o.Seed}" +
                              (o.Rules.ReadyPosition >= 0 ? $", готовые с x={o.Rules.ReadyPosition}" : "") + (o.UnitNotes.Count > 0 ? ", " + string.Join(" ", o.UnitNotes) : ""));
            Console.WriteLine($"Боты: A = {o.AgentA}, B = {o.AgentB}; веса {o.Weights}");
            Console.WriteLine($"Отряды: A = {o.SquadA}, B = {o.SquadB}; шторм {(o.Rules.Storm ? "да" : "нет")}");
            Console.WriteLine($"Ничьих по лимиту: {draws:N0} ({Pct(draws, n)})");
            int aWins = rows.Count(r => r.Winner == 0);
            var (alo, ahi) = Wilson(aWins, decided);
            Console.WriteLine($"Победы A ({o.AgentA}): {Pct(aWins, decided)} (95%: {alo:P1}–{ahi:P1})");
            var (lo, hi) = Wilson(firstWins, decided);
            Console.WriteLine($"Победы первого ходящего: {Pct(firstWins, decided)} (95%: {lo:P1}–{hi:P1})");
            Console.WriteLine($"Бросков за партию: медиана {Q(throws, 0.5)}, 90% {Q(throws, 0.9)}, 95% {Q(throws, 0.95)}, макс {throws[^1]}");
            Console.WriteLine($"Пропавших бросков: {Pct(passes, totalThrows)}; партий с серией 3+ пропусков подряд: {Pct(streak3, n)}, из них не считая ожидания первого дала: {Pct(streak3InPlay, n)}");
            Console.WriteLine($"Вариантов хода на бросок в среднем: {avgOptions:F1}");
            if (o.Rules.Storm) Console.WriteLine($"Шторм: смыто за борт в среднем {rows.Average(r => r.StormLosses):F2} фишки за партию");
            int surA = rows.Count(r => r.Surrendered == 0), surB = rows.Count(r => r.Surrendered == 1);
            if (surA + surB > 0) Console.WriteLine($"Сдались: A {Pct(surA, n)}, B {Pct(surB, n)}");
            var (trailing, comebacks) = GameRow.Comebacks(rows);
            Console.WriteLine($"Камбэки: отставших на 3+ фишки выиграли {Pct(comebacks, trailing)} ({comebacks:N0} из {trailing:N0})");
            var cfg = o.Rules;
            if (o.SquadA.Luck + o.SquadB.Luck > 0 || cfg.LuckOnLoss > 0 || cfg.LuckOnPass > 0)
            {
                Console.WriteLine($"Удача: старт A {o.SquadA.Luck}, B {o.SquadB.Luck}; за потерю {cfg.LuckOnLoss}, за пропуск {cfg.LuckOnPass}, предел {cfg.LuckMax}; " +
                                  $"переброс одного {cfg.RerollOneCost}, обоих {cfg.RerollBothCost}");
                Console.WriteLine($"Перебросов за партию: A {rows.Average(r => r.RerollsA):F2}, B {rows.Average(r => r.RerollsB):F2}; " +
                                  $"получено удачи в бою: A {rows.Average(r => r.LuckGainedA):F2}, B {rows.Average(r => r.LuckGainedB):F2}");
            }
        }

        private static string Pct(long a, long b) => b == 0 ? "—" : ((double)a / b).ToString("P1");
        private static int Q(int[] sorted, double q) => sorted[Math.Min(sorted.Length - 1, (int)(q * sorted.Length))];

        public static (double, double) Wilson(int k, int n)
        {
            if (n == 0) return (0, 0);
            const double z = 1.96;
            double p = (double)k / n, d = 1 + z * z / n;
            double c = (p + z * z / (2 * n)) / d;
            double h = z * Math.Sqrt(p * (1 - p) / n + z * z / (4.0 * n * n)) / d;
            return (c - h, c + h);
        }
    }
}
