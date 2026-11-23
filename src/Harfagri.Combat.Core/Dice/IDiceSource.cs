using System.Collections.Generic;

namespace Harfagri.Combat.Core.Dice
{
    /// <summary>Источник бросков. Подменяемый: честные кубы, «мешок», заданная последовательность.</summary>
    public interface IDiceSource
    {
        DiceRoll Roll();

        /// <summary>Один куб (для переброса одного куба), 1..4.</summary>
        int RollDie();
    }

    /// <summary>Честные кубы: каждый из 16 исходов с шансом 1/16.</summary>
    public sealed class FairDice : IDiceSource
    {
        private readonly Pcg32 _rng;
        public FairDice(Pcg32 rng) { _rng = rng; }
        public DiceRoll Roll() => new DiceRoll(_rng.NextInt(4) + 1, _rng.NextInt(4) + 1);
        public int RollDie() => _rng.NextInt(4) + 1;
    }

    /// <summary>
    /// «Мешок»: все 16 сочетаний перемешиваются и выдаются без возврата, потом мешок собирается заново.
    /// За каждые 16 бросков каждое сочетание выпадает ровно один раз — длинных серий неудач меньше.
    /// </summary>
    public sealed class BagDice : IDiceSource
    {
        private readonly Pcg32 _rng;
        private readonly DiceRoll[] _bag = new DiceRoll[16];
        private int _next = 16;

        public BagDice(Pcg32 rng) { _rng = rng; }

        public DiceRoll Roll()
        {
            if (_next >= _bag.Length) Refill();
            return _bag[_next++];
        }

        /// <summary>Переброс одного куба мешок не трогает: это честный куб из того же генератора.</summary>
        public int RollDie() => _rng.NextInt(4) + 1;

        private void Refill()
        {
            int k = 0;
            for (int a = 1; a <= 4; a++)
                for (int b = 1; b <= 4; b++)
                    _bag[k++] = new DiceRoll(a, b);
            for (int i = _bag.Length - 1; i > 0; i--)
            {
                int j = _rng.NextInt(i + 1);
                var t = _bag[i]; _bag[i] = _bag[j]; _bag[j] = t;
            }
            _next = 0;
        }
    }

    /// <summary>Заданная последовательность бросков: для тестов и повтора бумажных партий.</summary>
    public sealed class ScriptedDice : IDiceSource
    {
        private readonly IReadOnlyList<DiceRoll> _rolls;
        private int _next;
        public ScriptedDice(IReadOnlyList<DiceRoll> rolls) { _rolls = rolls; }
        public DiceRoll Roll()
        {
            if (_next >= _rolls.Count) throw new System.InvalidOperationException("Заданные броски закончились");
            return _rolls[_next++];
        }

        /// <summary>Один куб из сценария: берётся первый куб следующего броска.</summary>
        public int RollDie() => Roll().D1;
    }
}
