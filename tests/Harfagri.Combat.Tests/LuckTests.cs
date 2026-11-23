using System.Collections.Generic;
using Harfagri.Combat.Ai;
using Harfagri.Combat.Core.Dice;
using Harfagri.Combat.Core.Engine;
using Harfagri.Combat.Core.Rules;
using Harfagri.Combat.Core.State;
using NUnit.Framework;

namespace Harfagri.Combat.Tests
{
    /// <summary>Удача и перебросы (docs/luck-v0.md), малые отряды.</summary>
    public class LuckTests
    {
        /// <summary>Всегда отвечает одно и то же и считает вопросы о перебросе.</summary>
        private sealed class FixedAgent : IAgent
        {
            private readonly RerollChoice _choice;
            public int Asked;
            public FixedAgent(RerollChoice choice) { _choice = choice; }
            public string Name => "Fixed";
            public int ChooseMove(BattleState s, DiceRoll roll, IReadOnlyList<TurnMove> moves, DaldosRules rules) => 0;
            public RerollChoice ChooseReroll(BattleState s, DiceRoll roll, DaldosRules rules) { Asked++; return _choice; }
        }

        private sealed class RerollLog : IBattleObserver
        {
            public readonly List<(Player p, DiceRoll before, RerollChoice c, DiceRoll after)> Items = new List<(Player, DiceRoll, RerollChoice, DiceRoll)>();
            public readonly List<DiceRoll> Final = new List<DiceRoll>();
            public void OnReroll(Player p, DiceRoll before, RerollChoice choice, DiceRoll after) => Items.Add((p, before, choice, after));
            public void OnThrow(BattleState before, DiceRoll roll, IReadOnlyList<TurnMove> moves, int chosen, MoveOutcome outcome, BattleState after) => Final.Add(roll);
        }

        private static RulesConfig Cfg(int maxThrows)
        {
            var c = RulesConfig.Default();
            c.MaxThrows = maxThrows;
            return c;
        }

        [Test]
        public void RerollBoth_SpendsLuck_AndReplacesRoll()
        {
            var runner = new BattleRunner(new DaldosRules(Cfg(1)));
            var dice = new ScriptedDice(new[] { new DiceRoll(2, 3), new DiceRoll(1, 4) });
            var log = new RerollLog();
            var a = new FixedAgent(RerollChoice.Both);
            var r = runner.Play(a, a, dice, Player.A, log, squadA: Squad.Parse("luck:2"));
            Assert.That(log.Items.Count, Is.EqualTo(1), "один переброс на бросок");
            Assert.That(log.Items[0].after, Is.EqualTo(new DiceRoll(1, 4)));
            Assert.That(log.Final[0], Is.EqualTo(new DiceRoll(1, 4)), "ход делается новым броском");
            Assert.That(r.Rerolls[0], Is.EqualTo(1));
        }

        [Test]
        public void RerollOne_KeepsOtherDie()
        {
            var runner = new BattleRunner(new DaldosRules(Cfg(1)));
            // Второй элемент сценария — источник одного куба: берётся его первый куб (4).
            var dice = new ScriptedDice(new[] { new DiceRoll(2, 3), new DiceRoll(4, 2) });
            var log = new RerollLog();
            var a = new FixedAgent(RerollChoice.Second);
            runner.Play(a, a, dice, Player.A, log, squadA: Squad.Parse("luck:1"));
            Assert.That(log.Final[0], Is.EqualTo(new DiceRoll(2, 4)));
        }

        [Test]
        public void NoLuck_AgentIsNotAsked_AndUnaffordableChoiceIsIgnored()
        {
            var cfg = Cfg(2);
            cfg.RerollBothCost = 2;
            var runner = new BattleRunner(new DaldosRules(cfg));
            var dice = new ScriptedDice(new[] { new DiceRoll(2, 3), new DiceRoll(2, 3) });
            var a = new FixedAgent(RerollChoice.Both);
            var b = new FixedAgent(RerollChoice.Both);
            var log = new RerollLog();
            var r = runner.Play(a, b, dice, Player.A, log, squadA: Squad.Parse("luck:1"));
            Assert.That(b.Asked, Is.EqualTo(0), "у B нет удачи");
            Assert.That(a.Asked, Is.EqualTo(1));
            Assert.That(r.Rerolls[0], Is.EqualTo(0), "оба куба стоят 2, а удачи 1");
            Assert.That(log.Items[0].c, Is.EqualTo(RerollChoice.None), "отказ тоже записывается");
        }

        [Test]
        public void RerollOnlyWhenNoMove_DoesNotAskWhenMoveExists()
        {
            var cfg = Cfg(1);
            cfg.RerollOnlyWhenNoMove = true;
            var runner = new BattleRunner(new DaldosRules(cfg));
            var a = new FixedAgent(RerollChoice.Both);
            // Дал в начале партии — есть ход (активация), спрашивать не о чем.
            runner.Play(a, a, new ScriptedDice(new[] { new DiceRoll(1, 3) }), Player.A, squadA: Squad.Parse("luck:3"));
            Assert.That(a.Asked, Is.EqualTo(0));
            // Без дала в начале хода нет — спрашивают.
            runner.Play(a, a, new ScriptedDice(new[] { new DiceRoll(2, 3), new DiceRoll(1, 1) }), Player.A, squadA: Squad.Parse("luck:3"));
            Assert.That(a.Asked, Is.EqualTo(1));
        }

        [Test]
        public void LuckOnPass_IsGranted_UpToMax()
        {
            var cfg = Cfg(6);
            cfg.LuckOnPass = 1;
            cfg.LuckMax = 2;
            var runner = new BattleRunner(new DaldosRules(cfg));
            var none = new FixedAgent(RerollChoice.None);
            var rolls = new List<DiceRoll>();
            for (int i = 0; i < 6; i++) rolls.Add(new DiceRoll(2, 3)); // без дала — все броски пропадают
            var r = runner.Play(none, none, new ScriptedDice(rolls), Player.A);
            Assert.That(r.Passes[0], Is.EqualTo(3));
            Assert.That(r.LuckGained[0], Is.EqualTo(2), "сверх предела не копится");
        }

        [Test]
        public void LuckOnLoss_GoesToTheLosingSide()
        {
            var cfg = Cfg(1);
            cfg.LuckOnLoss = 1;
            var rules = new DaldosRules(cfg);
            var s = BattleState.Empty(cfg);
            var t = s.Track;
            // A стоит в среднем ряду на x = 0, B — на x = 5; бросок 3 + 2 ведёт A ровно туда (сумма).
            s.Place(Player.A, 0, t.CycleStart, dalled: true);
            int cell = t.MiddleCell(5);
            s.Place(Player.B, 0, IndexOnTrack(t, Player.B, cell), dalled: true);
            s.Place(Player.A, 1, 0, false); s.Place(Player.A, 2, 1, false); s.Place(Player.B, 1, 0, false); s.Place(Player.B, 2, 1, false);
            var runner = new BattleRunner(rules);
            var r = runner.Play(new FixedAgent(RerollChoice.None), new FixedAgent(RerollChoice.None),
                new ScriptedDice(new[] { new DiceRoll(3, 2) }), Player.A, start: s);
            Assert.That(r.Captures[0], Is.GreaterThanOrEqualTo(1));
            Assert.That(r.LuckGained[1], Is.EqualTo(r.Captures[0]));
        }

        private static int IndexOnTrack(Track t, Player p, int cell)
        {
            for (int i = 0; i < t.Length; i++)
                if (t.CellOf(p, i) == cell) return i;
            throw new System.InvalidOperationException();
        }

        [Test]
        public void SmallSquad_HasFewerPieces_ProwHolesEmpty()
        {
            var cfg = RulesConfig.Default();
            var squad = Squad.Parse("harald,size:12,luck:2");
            Assert.That(squad.Size, Is.EqualTo(12));
            Assert.That(squad.Luck, Is.EqualTo(2));
            Assert.That(squad.ToString(), Is.EqualTo("harald,size:12,luck:2"));
            var s = BattleState.Initial(cfg, Player.A, squad);
            s.AssertConsistent();
            Assert.That(s.Alive(Player.A), Is.EqualTo(12));
            Assert.That(s.Alive(Player.B), Is.EqualTo(16));
            Assert.That(s.Luck(Player.A), Is.EqualTo(2));
            Assert.That(s.Luck(Player.B), Is.EqualTo(0));
            bool harald = false;
            for (int i = 0; i < s.PiecesPerPlayer; i++)
                if (s.IsAlive(Player.A, i) && s.Kind(Player.A, i) == PieceKind.Harald) harald = true;
            Assert.That(harald, Is.True, "особые фишки не срезаются");
        }

        [Test]
        public void HeuristicRerolls_ALostThrow_WhenRerollIsCheap()
        {
            var cfg = RulesConfig.Default();
            var rules = new DaldosRules(cfg);
            var s = BattleState.Initial(cfg, Player.A, Squad.Parse("luck:3"));
            var bot = new HeuristicAgent(new Pcg32(1), null, rerollThreshold: 0.1);
            Assert.That(bot.ChooseReroll(s, new DiceRoll(2, 3), rules), Is.Not.EqualTo(RerollChoice.None), "без дала ход пропадает");
            Assert.That(bot.ChooseReroll(s, new DiceRoll(1, 1), rules), Is.EqualTo(RerollChoice.None), "дал + дал — лучший бросок");
            var never = new HeuristicAgent(new Pcg32(1), null, rerollThreshold: 99);
            Assert.That(never.ChooseReroll(s, new DiceRoll(2, 3), rules), Is.EqualTo(RerollChoice.None));
        }

        [Test]
        public void GameWithLuck_ReplaysFromSeedAndDecisions()
        {
            var cfg = RulesConfig.Default();
            var squadA = Squad.Parse("harald,luck:3");
            var squadB = Squad.Parse("luck:2");
            BattleResult Play(IAgent a, IAgent b, DecisionRecorder? rec) =>
                new BattleRunner(new DaldosRules(cfg)).Play(a, b, new FairDice(new Pcg32(777, 1)), Player.A, rec, squadA: squadA, squadB: squadB);

            var rec = new DecisionRecorder();
            var r1 = Play(new HeuristicAgent(new Pcg32(5)), new GreedyAgent(new Pcg32(6)), rec);
            Assert.That(r1.Rerolls[0] + r1.Rerolls[1], Is.GreaterThan(0), "в партии были перебросы");
            var replay = new ReplayAgent(rec.Choices, rec.Rerolls);
            var r2 = Play(replay, replay, null);
            Assert.That(r2.Winner, Is.EqualTo(r1.Winner));
            Assert.That(r2.Throws, Is.EqualTo(r1.Throws));
            Assert.That(r2.Rerolls, Is.EqualTo(r1.Rerolls));
            Assert.That(r2.PiecesLeft, Is.EqualTo(r1.PiecesLeft));
        }
    }
}
