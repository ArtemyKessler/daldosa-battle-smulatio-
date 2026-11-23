using System.Collections.Generic;
using Harfagri.Combat.Core.Dice;
using Harfagri.Combat.Core.Rules;
using Harfagri.Combat.Core.State;

namespace Harfagri.Combat.Core.Engine
{
    /// <summary>Решение о перебросе: ничего, первый куб, второй куб, оба.</summary>
    public enum RerollChoice : byte { None = 0, First = 1, Second = 2, Both = 3 }

    /// <summary>Тот, кто выбирает ход: бот, игрок через UI или автобой.</summary>
    public interface IAgent
    {
        string Name { get; }

        /// <summary>
        /// Выбрать ход из списка допустимых. Вызывается только когда вариантов больше одного.
        /// Состояние менять нельзя (для перебора — s.Clone()).
        /// </summary>
        int ChooseMove(BattleState s, DiceRoll roll, IReadOnlyList<TurnMove> moves, DaldosRules rules);

        /// <summary>
        /// Потратить ли удачу на переброс. Спрашивают после броска, до хода, только если у игрока
        /// хватает удачи (s.Luck(s.ToMove)). Выбор, который не по карману, раннер считает отказом.
        /// </summary>
        RerollChoice ChooseReroll(BattleState s, DiceRoll roll, DaldosRules rules);
    }

    /// <summary>
    /// Агент, который умеет сдаваться. Раннер спрашивает его перед каждым своим броском;
    /// true — партия кончается победой соперника (BattleResult.SurrenderedBy).
    /// </summary>
    public interface ISurrenderPolicy
    {
        bool ShouldSurrender(BattleState s, DaldosRules rules);
    }
}
