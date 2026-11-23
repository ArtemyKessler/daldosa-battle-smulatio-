using System.Collections.Generic;
using Harfagri.Combat.Core.Dice;
using Harfagri.Combat.Core.Engine;
using Harfagri.Combat.Core.Rules;
using Harfagri.Combat.Core.State;

namespace Harfagri.Combat.Ai
{
    /// <summary>
    /// Любой бот, который сдаётся, когда шанс победы по таблице «свои фишки / чужие» ниже порога.
    /// Ходы и перебросы — как у внутреннего бота.
    /// </summary>
    public sealed class SurrenderingAgent : IAgent, ISurrenderPolicy
    {
        private readonly IAgent _inner;
        private readonly WinTable _table;
        private readonly double _threshold;

        public SurrenderingAgent(IAgent inner, WinTable table, double threshold)
        {
            _inner = inner;
            _table = table;
            _threshold = threshold;
        }

        public string Name => $"{_inner.Name}!{_threshold * 100:F0}%";

        public bool ShouldSurrender(BattleState s, DaldosRules rules)
        {
            var me = s.ToMove;
            return _table.Estimate(s.Alive(me), s.Alive(me.Other())) < _threshold;
        }

        public int ChooseMove(BattleState s, DiceRoll roll, IReadOnlyList<TurnMove> moves, DaldosRules rules) => _inner.ChooseMove(s, roll, moves, rules);
        public RerollChoice ChooseReroll(BattleState s, DiceRoll roll, DaldosRules rules) => _inner.ChooseReroll(s, roll, rules);
    }
}
