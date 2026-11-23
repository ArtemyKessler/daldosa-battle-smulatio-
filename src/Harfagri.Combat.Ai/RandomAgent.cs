using System.Collections.Generic;
using Harfagri.Combat.Core.Dice;
using Harfagri.Combat.Core.Engine;
using Harfagri.Combat.Core.Rules;
using Harfagri.Combat.Core.State;

namespace Harfagri.Combat.Ai
{
    /// <summary>Случайный допустимый ход. Нижняя планка и проверка правил на зависания.</summary>
    public sealed class RandomAgent : IAgent
    {
        private readonly Pcg32 _rng;
        public RandomAgent(Pcg32 rng) { _rng = rng; }
        public string Name => "Random";
        public int ChooseMove(BattleState s, DiceRoll roll, IReadOnlyList<TurnMove> moves, DaldosRules rules) => _rng.NextInt(moves.Count);
        public RerollChoice ChooseReroll(BattleState s, DiceRoll roll, DaldosRules rules) => RerollChoice.None;
    }

    /// <summary>Повторяет записанные решения: для воспроизведения партии.</summary>
    public sealed class ReplayAgent : IAgent
    {
        private readonly IReadOnlyList<int> _choices;
        private readonly IReadOnlyList<RerollChoice>? _rerolls;
        private int _next, _nextReroll;
        /// <summary>Решения обоих игроков по порядку партии (DecisionRecorder.Choices и .Rerolls).</summary>
        public ReplayAgent(IReadOnlyList<int> allChoices, IReadOnlyList<RerollChoice>? allRerolls = null)
        {
            _choices = allChoices;
            _rerolls = allRerolls;
        }
        public string Name => "Replay";
        public int ChooseMove(BattleState s, DiceRoll roll, IReadOnlyList<TurnMove> moves, DaldosRules rules) => _choices[_next++];
        public RerollChoice ChooseReroll(BattleState s, DiceRoll roll, DaldosRules rules)
            => _rerolls == null ? RerollChoice.None : _rerolls[_nextReroll++];
    }
}
