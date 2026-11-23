using System;
using System.Collections.Generic;

namespace Harfagri.Combat.Core.State
{
    /// <summary>Тип фишки (docs/modifiers-v0.md). Поведение задаётся числами в UnitStats.</summary>
    public enum PieceKind : byte
    {
        Warrior = 0,
        Veteran = 1,
        Berserker = 2,
        Shieldbearer = 3,
        Archer = 4,
        Harald = 5,
    }

    /// <summary>
    /// Состав отряда от кормы: kinds[0] стоит на x = 0. Недостающие — воины.
    /// Size — число фишек (0 = полный ряд), Luck — стартовый запас удачи.
    /// </summary>
    public sealed class Squad
    {
        public PieceKind[] Kinds { get; }
        public int Size { get; set; }
        public int Luck { get; set; }

        public Squad(params PieceKind[] kinds) { Kinds = kinds; }

        public static Squad Warriors() => new Squad();

        public PieceKind KindAt(int index) => index < Kinds.Length ? Kinds[index] : PieceKind.Warrior;

        /// <summary>Разбор строки вида "harald,berserker*2,archer,size:12,luck:2". "warriors" — пустой список.</summary>
        public static Squad Parse(string? spec)
        {
            if (string.IsNullOrWhiteSpace(spec)) return Warriors();
            var list = new List<PieceKind>();
            int size = 0, luck = 0;
            foreach (var raw in spec!.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var part = raw.Trim();
                if (part.Equals("warriors", StringComparison.OrdinalIgnoreCase) || part == "воины") continue;
                if (part.StartsWith("size:", StringComparison.OrdinalIgnoreCase)) { size = int.Parse(part.Substring(5)); continue; }
                if (part.StartsWith("luck:", StringComparison.OrdinalIgnoreCase)) { luck = int.Parse(part.Substring(5)); continue; }
                int count = 1;
                int star = part.IndexOf('*');
                if (star >= 0)
                {
                    count = int.Parse(part.Substring(star + 1));
                    part = part.Substring(0, star);
                }
                if (!Enum.TryParse<PieceKind>(part, ignoreCase: true, out var kind))
                    throw new ArgumentException($"Неизвестный тип фишки {part}. Есть: {string.Join(", ", Enum.GetNames(typeof(PieceKind)))}");
                for (int k = 0; k < count; k++) list.Add(kind);
            }
            return new Squad(list.ToArray()) { Size = size, Luck = luck };
        }

        public override string ToString()
        {
            var parts = new List<string>();
            if (Kinds.Length == 0) parts.Add("воины");
            int i = 0;
            while (i < Kinds.Length)
            {
                int j = i;
                while (j < Kinds.Length && Kinds[j] == Kinds[i]) j++;
                parts.Add(j - i > 1 ? $"{Kinds[i]}*{j - i}" : Kinds[i].ToString());
                i = j;
            }
            if (Size > 0) parts.Add($"size:{Size}");
            if (Luck > 0) parts.Add($"luck:{Luck}");
            return string.Join(",", parts).ToLowerInvariant();
        }
    }
}
