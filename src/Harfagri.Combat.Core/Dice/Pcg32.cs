namespace Harfagri.Combat.Core.Dice
{
    /// <summary>
    /// PCG32 (O'Neill, pcg-random.org). Свой генератор вместо System.Random и UnityEngine.Random:
    /// одинаковый результат на любой платформе и версии .NET, состояние можно сохранить в сейв.
    /// </summary>
    public sealed class Pcg32
    {
        private ulong _state;
        private readonly ulong _inc;

        public Pcg32(ulong seed, ulong stream = 0xda3e39cb94b95bdbUL)
        {
            _state = 0;
            _inc = (stream << 1) | 1UL;
            NextUInt();
            _state += seed;
            NextUInt();
        }

        private Pcg32(ulong state, ulong inc, bool raw)
        {
            _state = state;
            _inc = inc;
        }

        public ulong State => _state;
        public ulong Increment => _inc;

        /// <summary>Восстановить генератор из сохранённого состояния.</summary>
        public static Pcg32 FromState(ulong state, ulong increment) => new Pcg32(state, increment, raw: true);

        public uint NextUInt()
        {
            unchecked
            {
                ulong old = _state;
                _state = old * 6364136223846793005UL + _inc;
                uint xorshifted = (uint)(((old >> 18) ^ old) >> 27);
                int rot = (int)(old >> 59);
                return (xorshifted >> rot) | (xorshifted << ((-rot) & 31));
            }
        }

        /// <summary>Равномерное целое в [0, bound) без смещения.</summary>
        public int NextInt(int bound)
        {
            if (bound <= 1) return 0;
            unchecked
            {
                uint b = (uint)bound;
                uint threshold = (0u - b) % b;
                while (true)
                {
                    uint r = NextUInt();
                    if (r >= threshold) return (int)(r % b);
                }
            }
        }

        /// <summary>SplitMix64: из базового сида и номера партии получить независимый сид.</summary>
        public static ulong Mix(ulong seed, ulong index)
        {
            unchecked
            {
                ulong z = seed + (index + 1) * 0x9E3779B97F4A7C15UL;
                z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
                z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
                return z ^ (z >> 31);
            }
        }
    }
}
