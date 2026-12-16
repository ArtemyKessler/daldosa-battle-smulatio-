using System.Collections.Generic;
using System.Linq;
using Harfagri.Combat.Core.Dice;
using Harfagri.Combat.Core.Rules;
using Harfagri.Combat.Core.State;
using NUnit.Framework;

namespace Harfagri.Combat.Tests
{
    /// <summary>Тесты по разделу 11 docs/rules-v0.md. Доска 16+17+16, L = 16.</summary>
    public class RulesTests
    {
        private const int L = 16;

        // Индексы маршрута игрока: свой ряд, средний ряд, ряд противника.
        private static int Home(int x) => L - 1 - x;
        private static int Mid(int x) => L + x;
        private static int EnemyRow(int x) => 3 * L - x;

        private static DaldosRules Rules(System.Action<RulesConfig>? tweak = null)
        {
            var c = RulesConfig.Default();
            tweak?.Invoke(c);
            return new DaldosRules(c);
        }

        [Test]
        public void T01_InitialPosition_AllPiecesUndalledInHomeRows()
        {
            var s = BattleState.Initial(RulesConfig.Default());
            Assert.That(s.Alive(Player.A), Is.EqualTo(16));
            Assert.That(s.Alive(Player.B), Is.EqualTo(16));
            for (int x = 0; x <= L; x++)
                Assert.That(s.TryGetOccupant(s.Track.MiddleCell(x), out _, out _), Is.False, $"средний ряд x={x}");
            for (int i = 0; i < 16; i++)
            {
                Assert.That(s.IsDalled(Player.A, i), Is.False);
                Assert.That(s.CellOfPiece(Player.A, i), Is.EqualTo(s.Track.RowACell(i)));
                Assert.That(s.CellOfPiece(Player.B, i), Is.EqualTo(s.Track.RowBCell(i)));
            }
            s.AssertConsistent();
        }

        [Test]
        public void T02_NoDalAndNoActivePieces_ThrowIsLost()
        {
            var s = BattleState.Initial(RulesConfig.Default());
            var moves = Rules().GenerateMoves(s, new DiceRoll(2, 3));
            Assert.That(moves.Select(m => m.Kind), Is.EqualTo(new[] { MoveKind.Pass }));
        }

        [Test]
        public void T03_FirstDal_OnlySternPieceActivates_AndEntersMiddleRow()
        {
            var rules = Rules();
            var s = BattleState.Initial(rules.Config);
            var moves = rules.GenerateMoves(s, new DiceRoll(1, 3));
            // Дал активирует фишку у кормы; 3 некому потратить, кроме неё же, — значит ход на сумму.
            Assert.That(moves.Count, Is.EqualTo(1));
            Assert.That(moves[0].Kind, Is.EqualTo(MoveKind.Sum));
            Assert.That(moves[0].Piece1, Is.EqualTo(0));

            rules.Apply(s, moves[0]);
            Assert.That(s.IsDalled(Player.A, 0), Is.True);
            Assert.That(s.CellOfPiece(Player.A, 0), Is.EqualTo(s.Track.MiddleCell(3)));
            s.AssertConsistent();
        }

        [Test]
        public void T03b_DoubleDal_ActivatesTwoPieces()
        {
            var rules = Rules();
            var s = BattleState.Initial(rules.Config);
            var moves = rules.GenerateMoves(s, new DiceRoll(1, 1));
            Assert.That(moves.Any(m => m.Kind == MoveKind.Two && m.Piece1 == 0 && m.Piece2 == 1), Is.True);
            Assert.That(moves.All(m => m.Piece1 == 0), Is.True, "первой может выйти только фишка у кормы");

            var two = moves.First(m => m.Kind == MoveKind.Two);
            rules.Apply(s, two);
            Assert.That(s.CellOfPiece(Player.A, 0), Is.EqualTo(s.Track.MiddleCell(0)));
            Assert.That(s.CellOfPiece(Player.A, 1), Is.EqualTo(s.Track.RowACell(0)));
            s.AssertConsistent();
        }

        [Test]
        public void T03c_FreeActivation_AnyUndalledPieceWithFreeHoleAhead()
        {
            var free = Rules();
            var stern = Rules(c => c.DalOnlySternmost = true);
            var s = BattleState.Empty(free.Config);
            s.Place(Player.A, 0, Home(0), dalled: false);
            s.Place(Player.A, 5, Home(5), dalled: false);
            s.Place(Player.B, 0, Home(15), dalled: false);

            Assert.That(free.CanMove(s, Player.A, 5, 1, canActivate: true), Is.True);
            Assert.That(stern.CanMove(s, Player.A, 5, 1, canActivate: true), Is.False);
            Assert.That(stern.CanMove(s, Player.A, 0, 1, canActivate: true), Is.True);
            Assert.That(free.CanMove(s, Player.A, 5, 2, canActivate: false), Is.False, "без дала неактивная фишка не ходит");
        }

        [Test]
        public void T04_OwnPiece_CannotBeJumpedOrLandedOn()
        {
            var rules = Rules();
            var s = BattleState.Empty(rules.Config);
            s.Place(Player.A, 0, Mid(0), dalled: true);
            s.Place(Player.A, 1, Mid(2), dalled: true);
            s.Place(Player.B, 0, Home(15), dalled: false);

            Assert.That(rules.CanMove(s, Player.A, 0, 1, false), Is.True);
            Assert.That(rules.CanMove(s, Player.A, 0, 2, false), Is.False, "встать на свою");
            Assert.That(rules.CanMove(s, Player.A, 0, 3, false), Is.False, "перепрыгнуть свою");
        }

        [Test]
        public void T05_EnemyPiece_CanBeJumpedWithoutCapture()
        {
            var rules = Rules();
            var s = BattleState.Empty(rules.Config);
            s.Place(Player.A, 0, Mid(0), dalled: true);
            s.Place(Player.B, 0, Mid(1), dalled: true);
            s.Place(Player.B, 1, Home(15), dalled: false);

            var outcome = rules.Apply(s, TurnMove.Single(0, 2));
            Assert.That(outcome.Captures, Is.Zero);
            Assert.That(s.IsAlive(Player.B, 0), Is.True);
            Assert.That(s.CellOfPiece(Player.A, 0), Is.EqualTo(s.Track.MiddleCell(2)));
            s.AssertConsistent();
        }

        [Test]
        public void T06_CaptureOnFinalHole_IntermediateSurvivesWithoutFlag()
        {
            var rules = Rules(c => c.CaptureOnIntermediate = false);
            var s = BattleState.Empty(rules.Config);
            s.Place(Player.A, 0, Mid(0), dalled: true);
            s.Place(Player.B, 0, Mid(1), dalled: true);   // промежуточная лунка для суммы 1+3
            s.Place(Player.B, 1, Mid(4), dalled: true);   // конечная
            var outcome = rules.Apply(s, TurnMove.Sum(0, 1, 3));
            Assert.That(outcome.Captures, Is.EqualTo(1));
            Assert.That(s.IsAlive(Player.B, 1), Is.False);
            Assert.That(s.IsAlive(Player.B, 0), Is.True);
            s.AssertConsistent();
        }

        [Test]
        public void T06d_V04_UndalledSum_DalComesFirst()
        {
            var rules = Rules();
            Assert.That(rules.Config.CaptureOnIntermediate, Is.True, "v0.4: взятие в промежуточной лунке по умолчанию");
            var s = BattleState.Initial(rules.Config);
            var moves = rules.GenerateMoves(s, new DiceRoll(1, 3));
            Assert.That(moves.Count, Is.EqualTo(1));
            Assert.That(moves[0].Steps1, Is.EqualTo(1), "неактивная фишка сначала тратит дал");
        }

        [Test]
        public void T06e_V04_DalledSum_BothOrders()
        {
            var rules = Rules();
            var s = BattleState.Empty(rules.Config);
            s.Place(Player.A, 0, Mid(0), dalled: true);
            s.Place(Player.B, 0, Mid(3), dalled: true);
            s.Place(Player.B, 1, Mid(5), dalled: true);
            s.Place(Player.B, 2, Home(15), dalled: false);
            var sums = rules.GenerateMoves(s, new DiceRoll(2, 3)).Where(m => m.Kind == MoveKind.Sum).ToList();
            Assert.That(sums.Count, Is.EqualTo(2));
            Assert.That(rules.Apply(s, TurnMove.Sum(0, 3, 2)).Captures, Is.EqualTo(2));
        }

        [Test]
        public void T06b_CaptureOnIntermediate_Flag()
        {
            var rules = Rules(c => c.CaptureOnIntermediate = true);
            var s = BattleState.Empty(rules.Config);
            s.Place(Player.A, 0, Mid(0), dalled: true);
            s.Place(Player.B, 0, Mid(1), dalled: true);
            s.Place(Player.B, 1, Mid(4), dalled: true);
            s.Place(Player.B, 2, Home(15), dalled: false);
            var moves = rules.GenerateMoves(s, new DiceRoll(1, 3));
            Assert.That(moves.Count(m => m.Kind == MoveKind.Sum), Is.EqualTo(2), "порядок кубов важен");
            var outcome = rules.Apply(s, TurnMove.Sum(0, 1, 3));
            Assert.That(outcome.Captures, Is.EqualTo(2));
            s.AssertConsistent();
        }

        [Test]
        public void T06c_UndalledEnemyInHisRow_CanBeCaptured()
        {
            var rules = Rules();
            var s = BattleState.Empty(rules.Config);
            s.Place(Player.A, 0, EnemyRow(15), dalled: true);
            s.Place(Player.B, 0, Home(13), dalled: false); // ряд B, x=13 — для A это ряд противника
            var outcome = rules.Apply(s, TurnMove.Single(0, 2));
            Assert.That(outcome.Captures, Is.EqualTo(1));
            Assert.That(s.Alive(Player.B), Is.Zero);
        }

        [Test]
        public void T07_TrackTransitions()
        {
            var t = new Track(L);
            // A: свой ряд x=0 → средний x=0.
            Assert.That(t.CellOf(Player.A, Home(0)), Is.EqualTo(t.RowACell(0)));
            Assert.That(t.CellOf(Player.A, t.Next(Home(0))), Is.EqualTo(t.MiddleCell(0)));
            // Средний x=16 (нос) → ряд противника x=15.
            Assert.That(t.CellOf(Player.A, Mid(16)), Is.EqualTo(t.MiddleCell(16)));
            Assert.That(t.CellOf(Player.A, t.Next(Mid(16))), Is.EqualTo(t.RowBCell(15)));
            // Ряд противника x=0 → снова средний x=0, свой ряд больше не посещается.
            Assert.That(t.CellOf(Player.A, EnemyRow(0)), Is.EqualTo(t.RowBCell(0)));
            Assert.That(t.CellOf(Player.A, t.Next(EnemyRow(0))), Is.EqualTo(t.MiddleCell(0)));
            // B — зеркально.
            Assert.That(t.CellOf(Player.B, Home(3)), Is.EqualTo(t.RowBCell(3)));
            Assert.That(t.CellOf(Player.B, EnemyRow(3)), Is.EqualTo(t.RowACell(3)));
            Assert.That(t.Length, Is.EqualTo(L + 2 * L + 1));
        }

        [Test]
        public void T08_MustUseBothDice_WhenPossible()
        {
            var rules = Rules();
            var s = BattleState.Empty(rules.Config);
            s.Place(Player.A, 0, Mid(0), dalled: true);
            s.Place(Player.A, 1, Mid(10), dalled: true);
            s.Place(Player.B, 0, Home(15), dalled: false);
            var moves = rules.GenerateMoves(s, new DiceRoll(2, 3));
            Assert.That(moves.Any(m => m.Kind == MoveKind.Single), Is.False);
            Assert.That(moves.Any(m => m.Kind == MoveKind.Two), Is.True);
            Assert.That(moves.Any(m => m.Kind == MoveKind.Sum), Is.True);
        }

        [Test]
        public void T08b_OnlyOneDieUsable_PlayerUsesOne()
        {
            var rules = Rules(c => c.AllowSum = false);
            var s = BattleState.Initial(rules.Config);
            var moves = rules.GenerateMoves(s, new DiceRoll(1, 2));
            Assert.That(moves.Count, Is.EqualTo(1));
            Assert.That(moves[0].Kind, Is.EqualTo(MoveKind.Single));
            Assert.That(moves[0].Steps1, Is.EqualTo(1));
        }

        [Test]
        public void T08c_MustUseLarger_Flag()
        {
            var rules = Rules(c => { c.AllowSum = false; c.MustUseLargerIfOnlyOne = true; });
            var s = BattleState.Empty(rules.Config);
            s.Place(Player.A, 0, Mid(0), dalled: true);
            s.Place(Player.B, 0, Home(15), dalled: false);
            var moves = rules.GenerateMoves(s, new DiceRoll(2, 3));
            Assert.That(moves.Select(m => m.Steps1), Is.EqualTo(new[] { 3 }));

            var free = Rules(c => c.AllowSum = false);
            Assert.That(free.GenerateMoves(s, new DiceRoll(2, 3)).Count, Is.EqualTo(2), "по умолчанию игрок выбирает");
        }

        [Test]
        public void T10_Win_WhenLastEnemyPieceCaptured()
        {
            var rules = Rules();
            Assert.That(rules.Winner(BattleState.Initial(rules.Config)), Is.Null);
            var s = BattleState.Empty(rules.Config);
            s.Place(Player.A, 0, Mid(0), dalled: true);
            s.Place(Player.B, 0, Mid(2), dalled: true);
            rules.Apply(s, TurnMove.Sum(0, 1, 1));
            Assert.That(rules.Winner(s), Is.EqualTo(Player.A));

            var loseAtOne = Rules(c => c.LoseAtOnePiece = true);
            var s2 = BattleState.Empty(loseAtOne.Config);
            s2.Place(Player.A, 0, Mid(0), dalled: true);
            s2.Place(Player.A, 1, Mid(5), dalled: true);
            s2.Place(Player.B, 0, Mid(2), dalled: true);
            Assert.That(loseAtOne.Winner(s2), Is.EqualTo(Player.A));
        }
    }
}
