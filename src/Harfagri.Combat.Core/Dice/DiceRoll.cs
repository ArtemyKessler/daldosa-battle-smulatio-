namespace Harfagri.Combat.Core.Dice
{
    /// <summary>Бросок двух четырёхгранных кубов. Грань 1 — «дал».</summary>
    public readonly struct DiceRoll
    {
        public const int Dal = 1;

        public readonly byte D1;
        public readonly byte D2;

        public DiceRoll(int d1, int d2)
        {
            if (d1 < 1 || d1 > 4 || d2 < 1 || d2 > 4) throw new System.ArgumentOutOfRangeException();
            D1 = (byte)d1;
            D2 = (byte)d2;
        }

        public int Sum => D1 + D2;
        public bool HasDal => D1 == Dal || D2 == Dal;
        public bool IsDoubleDal => D1 == Dal && D2 == Dal;

        public override string ToString() => $"{Face(D1)}+{Face(D2)}";

        private static string Face(int v) => v == Dal ? "дал" : v.ToString();
    }
}
