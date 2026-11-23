using System.Collections.Generic;
using Harfagri.Combat.Ai;
using Harfagri.Combat.Core.Dice;
using Harfagri.Combat.Core.Engine;
using Harfagri.Combat.Core.Rules;
using Harfagri.Combat.Core.State;
using NUnit.Framework;

namespace Harfagri.Combat.Tests
{
    /// <summary>Стычка (меньше фишек), сдача, таблица шансов.</summary>
    public class SkirmishTests
    {
        private sealed class QuitAgent : IAgent, ISurrenderPolicy
        {
            public string Name => "Quit";
            public int ChooseMove(BattleState s, DiceRoll roll, IReadOnlyList<TurnMove> moves, DaldosRules rules) => 0;
            public RerollChoice ChooseReroll(BattleState s, DiceRoll roll, DaldosRules rules) => RerollChoice.None;
            public bool ShouldSurrender(BattleState s, DaldosRules rules) => true;
        }

        [Test]
        public void Skirmish_EightPieces_StandAtStern_ProwEmpty()
        {
            var cfg = RulesConfig.Default();
            cfg.PiecesPerPlayer = 8;
            var s = BattleState.Initial(cfg);
            s.AssertConsistent();
            Assert.That(s.Alive(Player.A), Is.EqualTo(8));
            Assert.That(s.Alive(Player.B), Is.EqualTo(8));
            for (int x = 0; x < 16; x++)
                Assert.That(s.TryGetOccupant(s.Track.HomeCell(Player.A, x), out _, out _), Is.EqualTo(x < 8), $"x = {x}");
        }

        [Test]
        public void Skirmish_FullGameTerminates()
        {
            var cfg = RulesConfig.Default();
            cfg.PiecesPerPlayer = 6;
            var runner = new BattleRunner(new DaldosRules(cfg));
            for (ulong seed = 1; seed <= 50; seed++)
            {
                var r = runner.Play(new HeuristicAgent(new Pcg32(seed, 2)), new GreedyAgent(new Pcg32(seed, 3)), new FairDice(new Pcg32(seed, 1)), Player.A);
                Assert.That(r.Winner, Is.Not.Null);
                Assert.That(System.Math.Min(r.PiecesLeft[0], r.PiecesLeft[1]), Is.LessThanOrEqualTo(1), "проигрыш при одной фишке");
            }
        }

        [Test]
        public void Surrender_EndsGame_InFavourOfOpponent()
        {
            var runner = new BattleRunner(new DaldosRules(RulesConfig.Default()));
            var r = runner.Play(new QuitAgent(), new QuitAgent(), new FairDice(new Pcg32(1)), Player.B);
            Assert.That(r.SurrenderedBy, Is.EqualTo(Player.B), "спрашивают того, кто ходит");
            Assert.That(r.Winner, Is.EqualTo(Player.A));
            Assert.That(r.Throws, Is.Zero);
        }

        [Test]
        public void WinTable_UsesCell_ThenSameDifference_ThenFallback()
        {
            var t = new WinTable(16);
            for (int i = 0; i < 100; i++) t.Add(10, 12, i < 20);   // 20 % при 10 против 12
            for (int i = 0; i < 40; i++) t.Add(5, 7, i < 10);      // разница −2 по другой клетке
            Assert.That(t.Estimate(10, 12), Is.EqualTo(20.5 / 101).Within(1e-9));
            Assert.That(t.Estimate(6, 8), Is.EqualTo(30.5 / 141).Within(1e-9), "мало данных — среднее по разнице −2");
            Assert.That(t.Estimate(16, 9), Is.EqualTo(0.9), "нет данных — грубая оценка");
        }

        [Test]
        public void SurrenderingAgent_QuitsBelowThreshold()
        {
            var cfg = RulesConfig.Default();
            var rules = new DaldosRules(cfg);
            var t = new WinTable(16);
            for (int i = 0; i < 100; i++) t.Add(16, 16, i < 50);
            for (int i = 0; i < 100; i++) t.Add(4, 16, i < 2);
            var agent = new SurrenderingAgent(new GreedyAgent(new Pcg32(1)), t, 0.05);
            var s = BattleState.Initial(cfg);
            Assert.That(agent.ShouldSurrender(s, rules), Is.False);
            for (int i = 4; i < 16; i++) s.Remove(Player.A, i);
            Assert.That(agent.ShouldSurrender(s, rules), Is.True);
        }
    }
}
