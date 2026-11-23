using System.Linq;
using Harfagri.Combat.Ai;
using Harfagri.Combat.Core.Dice;
using Harfagri.Combat.Core.Engine;
using Harfagri.Combat.Core.Rules;
using Harfagri.Combat.Core.State;
using NUnit.Framework;

namespace Harfagri.Combat.Tests
{
    public class AiTests
    {
        private const int L = 16;
        private static int Home(int x) => L - 1 - x;
        private static int Mid(int x) => L + x;
        private static readonly DaldosRules Rules0 = new DaldosRules(RulesConfig.Default());

        [Test]
        public void ThreatMap_DalledAttacker_CountsSingleDieAndSum()
        {
            var s = BattleState.Empty(RulesConfig.Default());
            s.Place(Player.A, 0, Mid(0), dalled: true);
            var map = new ushort[s.Track.CellCount];
            ThreatMap.Build(s, Player.A, map, Rules0);
            // 3 лунки вперёд: один из кубов = 3 (7 исходов) или сумма 1+2 / 2+1 (2 исхода).
            Assert.That(ThreatMap.PopCount(map[s.Track.MiddleCell(3)]), Is.EqualTo(9));
            // 8 лунок вперёд: только 4+4.
            Assert.That(ThreatMap.PopCount(map[s.Track.MiddleCell(8)]), Is.EqualTo(1));
            Assert.That(map[s.Track.MiddleCell(9)], Is.EqualTo(0));
        }

        [Test]
        public void ThreatMap_UndalledAttacker_NeedsDal()
        {
            var s = BattleState.Empty(RulesConfig.Default());
            s.Place(Player.A, 0, Home(0), dalled: false);
            var map = new ushort[s.Track.CellCount];
            ThreatMap.Build(s, Player.A, map, Rules0);
            Assert.That(ThreatMap.PopCount(map[s.Track.MiddleCell(0)]), Is.EqualTo(7), "любой бросок с далом");
            Assert.That(ThreatMap.PopCount(map[s.Track.MiddleCell(2)]), Is.EqualTo(2), "дал + 2");
        }

        [Test]
        public void ThreatMap_OwnPieceBlocksPath()
        {
            var s = BattleState.Empty(RulesConfig.Default());
            s.Place(Player.A, 0, Mid(0), dalled: true);
            s.Place(Player.A, 1, Mid(2), dalled: true);
            var map = new ushort[s.Track.CellCount];
            ThreatMap.Build(s, Player.A, map, Rules0);
            Assert.That(map[s.Track.MiddleCell(3)], Is.Not.EqualTo(0), "фишка с Mid(2) достаёт Mid(3)");
            // Фишка с Mid(0) не может пройти сквозь Mid(2): до Mid(4) достаёт только фишка с Mid(2) на 2.
            var only = BattleState.Empty(RulesConfig.Default());
            only.Place(Player.A, 1, Mid(2), dalled: true);
            var map2 = new ushort[s.Track.CellCount];
            ThreatMap.Build(only, Player.A, map2, Rules0);
            Assert.That(map[s.Track.MiddleCell(4)], Is.EqualTo(map2[s.Track.MiddleCell(4)]));
        }

        [Test]
        public void Evaluation_IsAntisymmetric_WhenDangerEqualsAttack()
        {
            var cfg = RulesConfig.Default();
            var rules = new DaldosRules(cfg);
            // Антисимметрия есть только при Danger = Attack (иначе оценка учитывает, чей следующий бросок).
            var eval = new Evaluator(new EvalWeights { Danger = 4, Attack = 4 });
            var rng = new Pcg32(5);
            var s = BattleState.Initial(cfg);
            var dice = new FairDice(new Pcg32(6));
            for (int k = 0; k < 200 && rules.Winner(s) == null; k++)
            {
                var moves = rules.GenerateMoves(s, dice.Roll());
                rules.Apply(s, moves[rng.NextInt(moves.Count)]);
                s.ToMove = s.ToMove.Other();
                Assert.That(eval.Evaluate(s, Player.A, rules), Is.EqualTo(-eval.Evaluate(s, Player.B, rules)).Within(1e-9));
            }
        }

        [Test]
        public void Heuristic_TakesAvailableCapture()
        {
            var cfg = RulesConfig.Default();
            var rules = new DaldosRules(cfg);
            var s = BattleState.Empty(cfg);
            s.Place(Player.A, 0, Mid(0), dalled: true);
            s.Place(Player.A, 1, Mid(10), dalled: true);
            s.Place(Player.B, 0, Mid(2), dalled: true);   // для A: средний ряд, 2 лунки впереди фишки 0
            s.Place(Player.B, 1, Home(10), dalled: false);
            var roll = new DiceRoll(2, 3);
            var moves = rules.GenerateMoves(s, roll);
            Assert.That(moves.Count, Is.GreaterThan(1));
            var agent = new HeuristicAgent(new Pcg32(1));
            int k = agent.ChooseMove(s, roll, moves, rules);
            rules.Apply(s, moves[k]);
            Assert.That(s.IsAlive(Player.B, 0), Is.False, $"выбран ход {moves[k]}");
        }

        [TestCase("greedy")]
        [TestCase("heuristic")]
        [TestCase("lookahead")]
        [TestCase("heuristic~30")]
        public void Agent_PlaysValidGames_AndBeatsRandom(string spec)
        {
            var cfg = RulesConfig.Default();
            var runner = new BattleRunner(new DaldosRules(cfg));
            int games = spec == "lookahead" ? 40 : 200, wins = 0;
            for (ulong g = 0; g < (ulong)games; g++)
            {
                ulong seed = Pcg32.Mix(321, g);
                var me = AgentFactory.Create(spec, seed);
                var rnd = AgentFactory.Create("random", seed + 1);
                var r = runner.Play(me, rnd, new FairDice(new Pcg32(seed, 1)), g % 2 == 0 ? Player.A : Player.B);
                if (r.Winner == Player.A) wins++;
            }
            Assert.That(wins, Is.GreaterThan(games * 8 / 10), $"{spec} выиграл у Random {wins} из {games}");
        }

        [Test]
        public void AgentFactory_ParsesNoiseAndWeights()
        {
            Assert.That(AgentFactory.Create("heuristic~25", 1).Name, Is.EqualTo("Heuristic~25%"));
            Assert.That(AgentFactory.Create("heuristic@1,2,3,4", 1).Name, Is.EqualTo("Heuristic"));
            Assert.Throws<System.ArgumentException>(() => AgentFactory.Create("chess", 1));
            Assert.That(EvalWeights.Parse("1,2,3,4").ToCsv(), Is.EqualTo("1,2,3,4"));
        }
    }
}
