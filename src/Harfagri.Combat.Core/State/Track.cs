using System;

namespace Harfagri.Combat.Core.State
{
    /// <summary>
    /// Геометрия доски и маршрут фишек (docs/rules-v0.md, разделы 1 и 3).
    ///
    /// Лунки: ряд A x=0..L-1 → id x; средний ряд x=0..L → id L+x; ряд B x=0..L-1 → id 2L+1+x.
    /// x считается от кормы; средний x=L — носовая лунка.
    ///
    /// Маршрут игрока — индексы t: 0..L-1 свой ряд от носа к корме (x = L-1-t),
    /// дальше цикл длины 2L+1: средний ряд x=0..L, потом ряд противника x=L-1..0.
    /// После конца цикла маршрут возвращается к t=L (средний ряд, x=0).
    /// </summary>
    public sealed class Track
    {
        public int RowLength { get; }
        public int CellCount { get; }
        public int Length { get; }
        public int CycleStart => RowLength;

        private readonly int[][] _cellOf;

        public Track(int rowLength)
        {
            if (rowLength < 2) throw new ArgumentOutOfRangeException(nameof(rowLength));
            RowLength = rowLength;
            CellCount = 3 * rowLength + 1;
            Length = rowLength + 2 * rowLength + 1;
            _cellOf = new[] { Build(Player.A), Build(Player.B) };
        }

        public int RowACell(int x) => x;
        public int MiddleCell(int x) => RowLength + x;
        public int RowBCell(int x) => 2 * RowLength + 1 + x;

        public int HomeCell(Player p, int x) => p == Player.A ? RowACell(x) : RowBCell(x);
        public int EnemyRowCell(Player p, int x) => p == Player.A ? RowBCell(x) : RowACell(x);

        /// <summary>Лунка, где стоит фишка игрока p на индексе маршрута t.</summary>
        public int CellOf(Player p, int t) => _cellOf[(int)p][t];

        public int Next(int t) => t + 1 < Length ? t + 1 : CycleStart;

        public int Advance(int t, int steps)
        {
            for (int i = 0; i < steps; i++) t = Next(t);
            return t;
        }

        /// <summary>Индекс маршрута для неактивной фишки, стоящей в своём ряду на координате x.</summary>
        public int HomeIndexOfX(int x) => RowLength - 1 - x;

        /// <summary>Ряд (0 = A, 1 = средний, 2 = B) и координата x для лунки.</summary>
        public (int row, int x) Describe(int cell)
        {
            int l = RowLength;
            if (cell < l) return (0, cell);
            if (cell < 2 * l + 1) return (1, cell - l);
            return (2, cell - 2 * l - 1);
        }

        /// <summary>Лунка по ряду (0 = A, 1 = средний, 2 = B) и x; -1, если такой нет.</summary>
        public int CellAt(int row, int x)
        {
            if (x < 0) return -1;
            switch (row)
            {
                case 0: return x < RowLength ? RowACell(x) : -1;
                case 1: return x <= RowLength ? MiddleCell(x) : -1;
                case 2: return x < RowLength ? RowBCell(x) : -1;
                default: return -1;
            }
        }

        /// <summary>Лунки напротив (тот же x в соседних рядах): для среднего ряда — до двух, для крайнего — одна.</summary>
        public int AcrossCells(int cell, out int second)
        {
            var (row, x) = Describe(cell);
            if (row == 1)
            {
                second = CellAt(2, x);
                return CellAt(0, x);
            }
            second = -1;
            return CellAt(1, x);
        }

        private int[] Build(Player p)
        {
            int l = RowLength;
            var arr = new int[Length];
            for (int t = 0; t < Length; t++)
            {
                if (t < l)
                {
                    arr[t] = HomeCell(p, l - 1 - t);
                }
                else
                {
                    int c = t - l;
                    arr[t] = c <= l ? MiddleCell(c) : EnemyRowCell(p, 2 * l - c);
                }
            }
            return arr;
        }
    }
}
