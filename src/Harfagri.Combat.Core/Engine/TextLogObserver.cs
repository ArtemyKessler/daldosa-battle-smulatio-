using System.Collections.Generic;
using System.IO;
using Harfagri.Combat.Core.Dice;
using Harfagri.Combat.Core.Rules;
using Harfagri.Combat.Core.State;

namespace Harfagri.Combat.Core.Engine
{
    /// <summary>Печатает партию по броскам с ASCII-доской. Для разбора странных партий.</summary>
    public sealed class TextLogObserver : IBattleObserver
    {
        private readonly TextWriter _out;
        private int _n;

        public TextLogObserver(TextWriter output) { _out = output; }

        public void OnReroll(Player p, DiceRoll before, RerollChoice choice, DiceRoll after)
        {
            if (choice == RerollChoice.None) return;
            string what = choice == RerollChoice.Both ? "оба куба" : choice == RerollChoice.First ? "первый куб" : "второй куб";
            _out.WriteLine($"   {p} тратит удачу: перебрасывает {what}, {before} → {after}");
        }

        public void OnThrow(BattleState before, DiceRoll roll, IReadOnlyList<TurnMove> moves, int chosen, MoveOutcome outcome, BattleState after)
        {
            _n++;
            string extra = (outcome.Captures > 0 ? $", взято {outcome.Captures}" : "")
                         + (outcome.Wounds > 0 ? $", ранено {outcome.Wounds}" : "")
                         + (outcome.StormShifts > 0 ? $", шторм сдвинул {outcome.StormShifts}" : "");
            _out.WriteLine($"#{_n} {before.ToMove}: {roll} → {moves[chosen]} (вариантов {moves.Count}){extra}");
            _out.WriteLine(after.Render());
        }
    }

    /// <summary>Записывает броски и номера выбранных ходов (только где был выбор): сид + этот список = повтор партии.</summary>
    public sealed class DecisionRecorder : IBattleObserver
    {
        public List<int> Choices { get; } = new List<int>();
        public List<DiceRoll> Rolls { get; } = new List<DiceRoll>();
        public List<RerollChoice> Rerolls { get; } = new List<RerollChoice>();

        /// <summary>Все ответы агентов на вопрос о перебросе, включая отказы (None).</summary>
        public void OnReroll(Player p, DiceRoll before, RerollChoice choice, DiceRoll after) => Rerolls.Add(choice);

        public void OnThrow(BattleState before, DiceRoll roll, IReadOnlyList<TurnMove> moves, int chosen, MoveOutcome outcome, BattleState after)
        {
            Rolls.Add(roll);
            if (moves.Count > 1) Choices.Add(chosen); // вынужденные ходы не записываем: агента о них не спрашивают
        }
    }
}
