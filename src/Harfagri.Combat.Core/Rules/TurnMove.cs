using Harfagri.Combat.Core.State;

namespace Harfagri.Combat.Core.Rules
{
    public enum MoveKind : byte
    {
        /// <summary>Бросок пропадает: ни один куб использовать нельзя.</summary>
        Pass = 0,
        /// <summary>Использован один куб (второй использовать нельзя).</summary>
        Single = 1,
        /// <summary>Кубы использованы раздельно двумя разными фишками, по порядку: сначала часть 1, потом часть 2.</summary>
        Two = 2,
        /// <summary>Оба куба одной фишкой одним движением на сумму. Steps1 — часть до промежуточной лунки.</summary>
        Sum = 3,
    }

    /// <summary>
    /// Ход игрока за один бросок. Каждая часть — либо движение фишки на значение куба (с активацией, если
    /// фишка неактивна; длину движения меняет StepBonus), либо выстрел лучника (Target ≥ 0 — лунка цели).
    /// </summary>
    public readonly struct TurnMove
    {
        public readonly MoveKind Kind;
        public readonly sbyte Piece1;
        public readonly byte Steps1;
        public readonly short Target1;
        public readonly sbyte Piece2;
        public readonly byte Steps2;
        public readonly short Target2;

        private TurnMove(MoveKind kind, int p1, int s1, int t1, int p2, int s2, int t2)
        {
            Kind = kind;
            Piece1 = (sbyte)p1;
            Steps1 = (byte)s1;
            Target1 = (short)t1;
            Piece2 = (sbyte)p2;
            Steps2 = (byte)s2;
            Target2 = (short)t2;
        }

        public bool IsShot1 => Target1 >= 0;
        public bool IsShot2 => Target2 >= 0;

        public static TurnMove Pass() => new TurnMove(MoveKind.Pass, -1, 0, -1, -1, 0, -1);
        public static TurnMove Single(int piece, int die, int target = -1) => new TurnMove(MoveKind.Single, piece, die, target, -1, 0, -1);
        public static TurnMove Two(int p1, int d1, int p2, int d2, int target1 = -1, int target2 = -1) => new TurnMove(MoveKind.Two, p1, d1, target1, p2, d2, target2);
        public static TurnMove Sum(int piece, int first, int second) => new TurnMove(MoveKind.Sum, piece, first, -1, piece, second, -1);

        internal static TurnMove FromParts(MoveKind kind, in MovePart a, in MovePart b) =>
            new TurnMove(kind, a.Piece, a.Die, a.Target, b.Piece, b.Die, b.Target);

        public override string ToString()
        {
            switch (Kind)
            {
                case MoveKind.Pass: return "пропуск";
                case MoveKind.Single: return Part(Piece1, Steps1, Target1);
                case MoveKind.Two: return $"{Part(Piece1, Steps1, Target1)}, {Part(Piece2, Steps2, Target2)}";
                default: return $"#{Piece1}+{Steps1 + Steps2} (сумма {Steps1}+{Steps2})";
            }
        }

        private static string Part(int piece, int die, int target) =>
            target >= 0 ? $"#{piece} стреляет ({die}) в лунку {target}" : $"#{piece}+{die}";
    }

    /// <summary>Одно использование куба: движение фишки или выстрел.</summary>
    internal readonly struct MovePart
    {
        public readonly int Piece;
        public readonly int Die;
        public readonly int Target;
        public MovePart(int piece, int die, int target) { Piece = piece; Die = die; Target = target; }
    }

    /// <summary>Что произошло при ходе: для метрик, журнала и саг.</summary>
    public struct MoveOutcome
    {
        /// <summary>Снятые чужие фишки.</summary>
        public int Captures;
        /// <summary>Раненые (отступившие) чужие фишки с запасом жизней, например Харальд.</summary>
        public int Wounds;
        public int Activations;
        public int Shots;
        /// <summary>Сдвинуто штормом (обе стороны).</summary>
        public int StormShifts;
    }
}
