using System.Collections.Generic;
using Harfagri.Combat.Ai;
using Harfagri.Combat.Core.Dice;
using Harfagri.Combat.Core.Engine;
using Harfagri.Combat.Core.Rules;
using Harfagri.Combat.Core.State;
using NUnit.Framework;

namespace Harfagri.Combat.Tests
{
    public class EngineTests
    {
        private sealed class TurnRecorder : IBattleObserver
        {
            public readonly List<Player> Movers = new List<Player>();
            public void OnReroll(Player p, DiceRoll before, RerollChoice choice, DiceRoll after) { }
            public void OnThrow(BattleState before, DiceRoll roll, IReadOnlyList<TurnMove> moves, int chosen, MoveOutcome outcome, BattleState after)
            {
                Movers.Add(before.ToMove);
                after.AssertConsistent();
            }
        }

        private sealed class FirstAgent : IAgent
        {
            public string Name => "First";
            public int ChooseMove(BattleState s, DiceRoll roll, IReadOnlyList<TurnMove> moves, DaldosRules rules) => 0;
            public RerollChoice ChooseReroll(BattleState s, DiceRoll roll, DaldosRules rules) => RerollChoice.None;
        }

        [Test]
        public void T09_DoubleDal_GivesExtraThrow()
        {
            var cfg = RulesConfig.Default();
            cfg.MaxThrows = 3;
            var runner = new BattleRunner(new DaldosRules(cfg));
            var dice = new ScriptedDice(new[] { new DiceRoll(1, 1), new DiceRoll(2, 3), new DiceRoll(2, 3) });
            var rec = new TurnRecorder();
            var r = runner.Play(new FirstAgent(), new FirstAgent(), dice, Player.A, rec);
            Assert.That(rec.Movers, Is.EqualTo(new[] { Player.A, Player.A, Player.B }));
            Assert.That(r.Winner, Is.Null, "лимит бросков — ничья");
        }

        [Test]
        public void T10b_Runner_StopsOnWin()
        {
            var cfg = RulesConfig.Default();
            var rules = new DaldosRules(cfg);
            var start = BattleState.Empty(cfg);
            start.Place(Player.A, 0, 16, dalled: true);   // средний ряд x=0
            start.Place(Player.B, 0, 18, dalled: true);   // средний ряд x=2
            var r = new BattleRunner(rules).Play(new FirstAgent(), new FirstAgent(),
                new ScriptedDice(new[] { new DiceRoll(1, 1) }), Player.A, start: start);
            Assert.That(r.Winner, Is.EqualTo(Player.A));
            Assert.That(r.Throws, Is.EqualTo(1));
            Assert.That(r.Captures[0], Is.EqualTo(1));
        }

        [Test]
        public void T11_SameSeed_SameGame_AndReplayFromDecisions()
        {
            var cfg = RulesConfig.Default();
            BattleResult PlayWithSeed(ulong seed, DecisionRecorder rec) =>
                new BattleRunner(new DaldosRules(cfg)).Play(
                    new RandomAgent(new Pcg32(seed, 2)), new RandomAgent(new Pcg32(seed, 3)),
                    new FairDice(new Pcg32(seed, 1)), Player.A, rec);

            var rec1 = new DecisionRecorder();
            var rec2 = new DecisionRecorder();
            var r1 = PlayWithSeed(12345, rec1);
            var r2 = PlayWithSeed(12345, rec2);
            Assert.That(rec2.Rolls, Is.EqualTo(rec1.Rolls));
            Assert.That(rec2.Choices, Is.EqualTo(rec1.Choices));
            Assert.That(r2.Winner, Is.EqualTo(r1.Winner));
            Assert.That(r2.Throws, Is.EqualTo(r1.Throws));

            // Повтор: заданные броски + записанные решения дают ту же партию.
            var replayAgent = new ReplayAgent(rec1.Choices);
            var r3 = new BattleRunner(new DaldosRules(cfg)).Play(replayAgent, replayAgent,
                new ScriptedDice(rec1.Rolls), Player.A);
            Assert.That(r3.Winner, Is.EqualTo(r1.Winner));
            Assert.That(r3.Throws, Is.EqualTo(r1.Throws));
            Assert.That(r3.PiecesLeft, Is.EqualTo(r1.PiecesLeft));
        }

        [Test]
        public void Pcg32_KnownSequenceIsStable()
        {
            // Фиксируем выход генератора: если он изменится, старые сейвы и сиды перестанут воспроизводиться.
            var a = new Pcg32(42, 54);
            var b = Pcg32.FromState(a.State, a.Increment);
            for (int i = 0; i < 100; i++) Assert.That(b.NextUInt(), Is.EqualTo(a.NextUInt()));
            var c = new Pcg32(42, 54);
            Assert.That(c.NextUInt(), Is.EqualTo(0xa15c02b7u), "эталон PCG32 для seed=42, seq=54");
        }

        [Test]
        public void BagDice_EachCombinationOncePer16()
        {
            var bag = new BagDice(new Pcg32(7));
            var seen = new HashSet<(int, int)>();
            for (int i = 0; i < 16; i++) { var r = bag.Roll(); seen.Add((r.D1, r.D2)); }
            Assert.That(seen.Count, Is.EqualTo(16));
        }

        private static IEnumerable<TestCaseData> Variants()
        {
            yield return new TestCaseData("default", (System.Action<RulesConfig>)(c => { }));
            yield return new TestCaseData("sternmost", (System.Action<RulesConfig>)(c => c.DalOnlySternmost = true));
            yield return new TestCaseData("norway-12", (System.Action<RulesConfig>)(c => c.RowLength = 12));
            yield return new TestCaseData("skirmish-7", (System.Action<RulesConfig>)(c => { c.RowLength = 8; c.PiecesPerPlayer = 7; }));
            yield return new TestCaseData("capture-mid", (System.Action<RulesConfig>)(c => c.CaptureOnIntermediate = true));
            yield return new TestCaseData("lose-at-one", (System.Action<RulesConfig>)(c => c.LoseAtOnePiece = true));
            yield return new TestCaseData("no-sum", (System.Action<RulesConfig>)(c => c.AllowSum = false));
            yield return new TestCaseData("larger", (System.Action<RulesConfig>)(c => { c.AllowSum = false; c.MustUseLargerIfOnlyOne = true; }));
        }

        [TestCaseSource(nameof(Variants))]
        public void Fuzz_RandomGames_KeepInvariants(string name, System.Action<RulesConfig> tweak)
        {
            var cfg = RulesConfig.Default();
            cfg.MaxThrows = 2000;
            tweak(cfg);
            var runner = new BattleRunner(new DaldosRules(cfg));
            var rec = new TurnRecorder(); // проверяет инварианты состояния после каждого броска
            int draws = 0;
            for (ulong g = 0; g < 300; g++)
            {
                ulong seed = Pcg32.Mix(99, g);
                var r = runner.Play(new RandomAgent(new Pcg32(seed, 2)), new RandomAgent(new Pcg32(seed, 3)),
                    new FairDice(new Pcg32(seed, 1)), g % 2 == 0 ? Player.A : Player.B, rec);
                if (!r.Winner.HasValue) draws++;
            }
            // Ничья по лимиту — не ошибка правил: в конце «одна фишка против одной» фишки могут кружить долго
            // (так, вариант «larger» без суммы, партия 249 с сидом 99). Но таких партий должно быть мало.
            Assert.That(draws, Is.LessThanOrEqualTo(15), $"{name}: {draws} из 300 партий не закончились за {cfg.MaxThrows} бросков");
        }
    }
}
