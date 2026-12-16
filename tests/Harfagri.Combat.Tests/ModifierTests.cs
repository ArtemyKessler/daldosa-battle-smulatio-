using System.Collections.Generic;
using System.Linq;
using Harfagri.Combat.Ai;
using Harfagri.Combat.Core.Dice;
using Harfagri.Combat.Core.Engine;
using Harfagri.Combat.Core.Rules;
using Harfagri.Combat.Core.State;
using NUnit.Framework;

namespace Harfagri.Combat.Tests
{
    /// <summary>Тесты по docs/modifiers-v0.md.</summary>
    public class ModifierTests
    {
        private const int L = 16;
        private static int Home(int x) => L - 1 - x;
        private static int Mid(int x) => L + x;

        private static DaldosRules Rules(System.Action<RulesConfig>? tweak = null)
        {
            var c = RulesConfig.Default();
            tweak?.Invoke(c);
            return new DaldosRules(c);
        }

        [Test]
        public void Squad_ParsesFromStern()
        {
            var sq = Squad.Parse("harald, berserker*2,archer");
            Assert.That(sq.Kinds, Is.EqualTo(new[] { PieceKind.Harald, PieceKind.Berserker, PieceKind.Berserker, PieceKind.Archer }));
            Assert.That(sq.KindAt(10), Is.EqualTo(PieceKind.Warrior));
            Assert.That(sq.ToString(), Is.EqualTo("harald,berserker*2,archer"));
            Assert.Throws<System.ArgumentException>(() => Squad.Parse("dragon"));
        }

        [Test]
        public void Initial_SpecialPiecesStartDalled_HaraldHasTwoLives()
        {
            var rules = Rules(c => c.ReadyPosition = -1);
            var s = BattleState.Initial(rules.Config, Player.A, Squad.Parse("harald,berserker,veteran,archer,shieldbearer"));
            Assert.That(s.IsDalled(Player.A, 0), Is.True, "Харальд");
            Assert.That(s.Lives(Player.A, 0), Is.EqualTo(2));
            Assert.That(s.IsDalled(Player.A, 1), Is.True, "берсерк");
            Assert.That(s.IsDalled(Player.A, 2), Is.True, "ветеран");
            Assert.That(s.IsDalled(Player.A, 3), Is.False, "лучник");
            Assert.That(s.IsDalled(Player.A, 4), Is.False, "щитоносец");
            Assert.That(s.Kind(Player.B, 0), Is.EqualTo(PieceKind.Warrior));
            s.AssertConsistent();

            // Харальд у кормы активен с начала: первый бросок без дала уже даёт ход.
            var moves = rules.GenerateMoves(s, new DiceRoll(2, 3));
            Assert.That(moves[0].Kind, Is.Not.EqualTo(MoveKind.Pass));
        }

        [Test]
        public void Initial_Default_ReadyPiecesStandBehindOneWarrior()
        {
            var rules = Rules();
            Assert.That(rules.Config.ReadyPosition, Is.EqualTo(1));
            var s = BattleState.Initial(rules.Config, Player.A, Squad.Parse("harald,berserker,shieldbearer"));
            s.AssertConsistent();
            // В x = 0 стоит обычная неактивная фишка, готовые к бою встают с x = 1.
            int sternT = rules.Config.RowLength - 1;
            int dalledAtStern = 0, dalled = 0, shieldLives = 0;
            for (int i = 0; i < rules.Config.EffectivePieces; i++)
            {
                if (s.IsDalled(Player.A, i)) { dalled++; if (s.Position(Player.A, i) == sternT) dalledAtStern++; }
                if (s.Kind(Player.A, i) == PieceKind.Shieldbearer) shieldLives = s.Lives(Player.A, i);
            }
            Assert.That(dalled, Is.EqualTo(2));
            Assert.That(dalledAtStern, Is.EqualTo(0));
            Assert.That(shieldLives, Is.EqualTo(2), "щитоносец держит один удар");
        }

        [Test]
        public void Berserker_MovesOneStepFurther()
        {
            var rules = Rules();
            var s = BattleState.Empty(rules.Config);
            s.Place(Player.A, 0, Mid(0), true, PieceKind.Berserker);
            s.Place(Player.B, 0, Home(15), false);
            rules.Apply(s, TurnMove.Single(0, 2));
            Assert.That(s.CellOfPiece(Player.A, 0), Is.EqualTo(s.Track.MiddleCell(3)));
            rules.Apply(s, TurnMove.Sum(0, 1, 3));
            Assert.That(s.CellOfPiece(Player.A, 0), Is.EqualTo(s.Track.MiddleCell(8)), "сумма 4 + бонус 1 один раз");
        }

        [Test]
        public void Shieldbearer_GuardsNeighboursButNotItself()
        {
            var rules = Rules();
            var s = BattleState.Empty(rules.Config);
            s.Place(Player.A, 0, Mid(0), true);
            s.Place(Player.B, 0, Mid(2), true);                          // воин B
            s.Place(Player.B, 1, Mid(3), true, PieceKind.Shieldbearer);  // щитоносец рядом
            Assert.That(rules.CanMove(s, Player.A, 0, 2, false), Is.False, "воин под защитой");
            Assert.That(rules.CanMove(s, Player.A, 0, 3, false), Is.True, "сам щитоносец уязвим");
            Assert.That(rules.CanMove(s, Player.A, 0, 4, false), Is.True, "прыжок через защищённых");

            s.Remove(Player.B, 1);
            Assert.That(rules.CanMove(s, Player.A, 0, 2, false), Is.True, "без щитоносца защиты нет");
        }

        [Test]
        public void Shieldbearer_GuardsOnlySameRow()
        {
            var rules = Rules();
            var s = BattleState.Empty(rules.Config);
            s.Place(Player.B, 0, Home(5), false);                                 // ряд B, x=5
            s.Place(Player.B, 1, Mid(5), true, PieceKind.Shieldbearer);           // средний ряд, x=5 — не сосед по ряду
            Assert.That(rules.IsGuarded(s, s.Track.RowBCell(5), Player.B), Is.False);
            s.Place(Player.B, 2, Home(6), false, PieceKind.Shieldbearer);         // ряд B, x=6
            Assert.That(rules.IsGuarded(s, s.Track.RowBCell(5), Player.B), Is.True);
        }

        [Test]
        public void Archer_V04_ShootsWithAnyDie()
        {
            var rules = Rules();
            var s = BattleState.Empty(rules.Config);
            s.Place(Player.A, 0, Mid(5), true, PieceKind.Archer);
            s.Place(Player.B, 0, Home(5), false);
            s.Place(Player.B, 1, Home(15), false);
            Assert.That(rules.ShotTargets(s, Player.A, 0, 1, out _, out _), Is.GreaterThan(0));
        }

        [Test]
        public void Archer_ShootsAcrossWithThreeOrFour()
        {
            // Проверка порога куба: явно ставим старый порог 3 (v0.3). В v0.4 лучник стреляет с любого куба.
            var rules = Rules(c => c.Unit(PieceKind.Archer).ShotMinDie = 3);
            var s = BattleState.Empty(rules.Config);
            s.Place(Player.A, 0, Mid(5), true, PieceKind.Archer);
            s.Place(Player.B, 0, Home(5), false);  // ряд B, x=5 — напротив лучника
            s.Place(Player.B, 1, Home(15), false);

            Assert.That(rules.ShotTargets(s, Player.A, 0, 2, out _, out _), Is.Zero, "куб 2 мал для выстрела");
            Assert.That(rules.ShotTargets(s, Player.A, 0, 3, out int t, out _), Is.EqualTo(1));
            Assert.That(t, Is.EqualTo(s.Track.RowBCell(5)));

            var moves = rules.GenerateMoves(s, new DiceRoll(3, 2));
            // Один лучник: «два куба на разные фишки» невозможно, сумма возможна — значит, выстрел одним кубом не разрешён.
            Assert.That(moves.All(m => m.Kind == MoveKind.Sum), Is.True);

            var o = rules.Apply(s, TurnMove.Single(0, 3, t));
            Assert.That(o.Captures, Is.EqualTo(1));
            Assert.That(o.Shots, Is.EqualTo(1));
            Assert.That(s.CellOfPiece(Player.A, 0), Is.EqualTo(s.Track.MiddleCell(5)), "лучник не двигается");
            s.AssertConsistent();
        }

        [Test]
        public void Archer_ShotIsOfferedAsPartOfTwoDiceMove()
        {
            var rules = Rules();
            var s = BattleState.Empty(rules.Config);
            s.Place(Player.A, 0, Mid(5), true, PieceKind.Archer);
            s.Place(Player.A, 1, Mid(10), true);
            s.Place(Player.B, 0, Home(5), false);
            var moves = rules.GenerateMoves(s, new DiceRoll(4, 2));
            Assert.That(moves.Any(m => m.Kind == MoveKind.Two && m.IsShot1 && m.Piece2 == 1), Is.True);
        }

        [Test]
        public void Harald_FirstHitWounds_SecondRemoves()
        {
            var rules = Rules();
            var s = BattleState.Empty(rules.Config);
            s.Place(Player.A, 0, Mid(0), true);
            s.Place(Player.B, 0, Mid(2), true, PieceKind.Harald, lives: 2);
            var o = rules.Apply(s, TurnMove.Single(0, 2));
            Assert.That(o.Wounds, Is.EqualTo(1));
            Assert.That(o.Captures, Is.Zero);
            Assert.That(s.IsAlive(Player.B, 0), Is.True);
            Assert.That(s.IsDalled(Player.B, 0), Is.False, "раненый становится неактивным");
            Assert.That(s.CellOfPiece(Player.B, 0), Is.EqualTo(s.Track.RowBCell(15)), "отступил к носу своего ряда");
            Assert.That(s.Lives(Player.B, 0), Is.EqualTo(1));
            s.AssertConsistent();

            // Второе взятие снимает. A стоит на Mid(2); Харальд в ряду B на x=15 — для A это лунка ряда противника.
            s.Place(Player.A, 0, Mid(16), true);    // средний ряд, нос: следующий шаг — ряд B, x=15
            o = rules.Apply(s, TurnMove.Single(0, 1));
            Assert.That(o.Captures, Is.EqualTo(1));
            Assert.That(s.IsAlive(Player.B, 0), Is.False);
        }

        [Test]
        public void Storm_ShiftsActiveMiddlePiecesTowardStern_OnNonDalDoubles()
        {
            var rules = Rules(c => c.Storm = true);
            BattleState Setup()
            {
                var s = BattleState.Empty(rules.Config);
                s.Place(Player.A, 0, Mid(3), true);
                s.Place(Player.A, 1, Mid(4), true);
                s.Place(Player.B, 0, Mid(5), true);
                s.Place(Player.B, 1, Mid(0), true);   // у кормы: сдвигать некуда — смывает за борт
                s.Place(Player.B, 2, Mid(0) - 1, false); // в своём ряду шторм не трогает
                return s;
            }
            var st = Setup();
            Assert.That(rules.ApplyEnvironment(st, new DiceRoll(2, 2), out int lost), Is.EqualTo(3));
            Assert.That(lost, Is.EqualTo(1));
            Assert.That(st.CellOfPiece(Player.A, 0), Is.EqualTo(st.Track.MiddleCell(2)));
            Assert.That(st.CellOfPiece(Player.A, 1), Is.EqualTo(st.Track.MiddleCell(3)));
            Assert.That(st.CellOfPiece(Player.B, 0), Is.EqualTo(st.Track.MiddleCell(4)));
            Assert.That(st.IsAlive(Player.B, 1), Is.False, "смыло за борт");
            st.AssertConsistent();

            var calm = Rules(c => { c.Storm = true; c.StormOverboard = false; });
            var st2 = Setup();
            Assert.That(calm.ApplyEnvironment(st2, new DiceRoll(2, 2), out int lost2), Is.EqualTo(3));
            Assert.That(lost2, Is.Zero);
            Assert.That(st2.CellOfPiece(Player.B, 1), Is.EqualTo(st2.Track.MiddleCell(0)), "без «за борт» стоит на месте");

            Assert.That(rules.ApplyEnvironment(Setup(), new DiceRoll(1, 1)), Is.Zero, "дал+дал — не шторм");
            Assert.That(rules.ApplyEnvironment(Setup(), new DiceRoll(2, 3)), Is.Zero);
            Assert.That(Rules().ApplyEnvironment(Setup(), new DiceRoll(3, 3)), Is.Zero, "без шторма");
        }

        [Test]
        public void Storm_ProtectsHaraldFromOverboard_AndForbidsSum_AndWindNeedsFourForShots()
        {
            var rules = Rules(c => c.Storm = true);
            var s = BattleState.Empty(rules.Config);
            s.Place(Player.A, 0, Mid(0), true, PieceKind.Harald, 2);
            s.Place(Player.A, 1, Mid(6), true, PieceKind.Archer);
            s.Place(Player.B, 0, Mid(9), true);
            s.Place(Player.B, 1, s.Track.HomeIndexOfX(6), false); // напротив лучника в ряду B
            rules.ApplyEnvironment(s, new DiceRoll(3, 3), out int lost);
            Assert.That(lost, Is.EqualTo(1));
            Assert.That(s.IsAlive(Player.A, 0) && !s.IsDalled(Player.A, 0), Is.True, "Харальда отбросило домой раненым");
            Assert.That(s.Lives(Player.A, 0), Is.EqualTo(1));
            s.AssertConsistent();

            Assert.That(rules.ShotTargets(s, Player.A, 1, 3, out _, out _), Is.Zero, "в шторм куба 3 мало");
            Assert.That(rules.ShotTargets(s, Player.A, 1, 4, out _, out _), Is.EqualTo(1));
            s.ToMove = Player.A;
            foreach (var m in rules.GenerateMoves(s, new DiceRoll(2, 3)))
                Assert.That(m.Kind, Is.Not.EqualTo(MoveKind.Sum), "в шторм ход на сумму запрещён");
        }

        [Test]
        public void Archer_ShootsDiagonally()
        {
            var rules = Rules();
            var s = BattleState.Empty(rules.Config);
            s.Place(Player.A, 0, Mid(5), true, PieceKind.Archer);
            s.Place(Player.B, 0, s.Track.HomeIndexOfX(4), false); // ряд B, x = 4 — по диагонали
            s.Place(Player.B, 1, s.Track.HomeIndexOfX(6), false); // ряд B, x = 6
            s.Place(Player.A, 1, 0, false);
            Assert.That(rules.ShotTargets(s, Player.A, 0, 3, out _, out _), Is.EqualTo(2));
            var noSpread = Rules(c => c.Units[(int)PieceKind.Archer].ShotSpread = false);
            Assert.That(noSpread.ShotTargets(s, Player.A, 0, 3, out _, out _), Is.Zero);
        }

        private sealed class Checker : IBattleObserver
        {
            public void OnReroll(Player p, DiceRoll before, RerollChoice choice, DiceRoll after) { }
            public void OnThrow(BattleState before, DiceRoll roll, IReadOnlyList<TurnMove> moves, int chosen, MoveOutcome outcome, BattleState after) =>
                after.AssertConsistent();
        }

        [TestCase(16, false)]
        [TestCase(16, true)]
        [TestCase(12, true)]
        [TestCase(20, false)]
        public void Fuzz_FullSquads_KeepInvariants(int rows, bool storm)
        {
            var cfg = RulesConfig.Default();
            cfg.RowLength = rows;
            cfg.Storm = storm;
            cfg.MaxThrows = 2000;
            var runner = new BattleRunner(new DaldosRules(cfg));
            var squadA = Squad.Parse("harald,berserker*2,shieldbearer*2,archer*2,veteran");
            var squadB = Squad.Parse("archer*3,shieldbearer,harald,berserker");
            int unfinished = 0;
            for (ulong g = 0; g < 120; g++)
            {
                ulong seed = Pcg32.Mix(77, g);
                var a = AgentFactory.Create(g % 3 == 0 ? "random" : "heuristic", seed);
                var b = AgentFactory.Create(g % 3 == 1 ? "random" : "greedy", seed + 1);
                var r = runner.Play(a, b, new FairDice(new Pcg32(seed, 1)), g % 2 == 0 ? Player.A : Player.B,
                    new Checker(), squadA: squadA, squadB: squadB);
                if (!r.Winner.HasValue) unfinished++;
            }
            Assert.That(unfinished, Is.LessThanOrEqualTo(6));
        }
    }
}
