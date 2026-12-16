namespace Harfagri.Combat.Core.Rules
{
    /// <summary>
    /// Параметры типа фишки. Способности — комбинация чисел и флагов, их движок читает в хуках правил.
    /// В Unity эти же числа будут лежать в ScriptableObject.
    /// </summary>
    public sealed class UnitStats
    {
        /// <summary>Начинает бой активной.</summary>
        public bool StartsDalled;
        /// <summary>Добавка к длине каждого движения.</summary>
        public int StepBonus;
        /// <summary>Активируется не только далом, но и двойкой (мягкий вариант «начинает активным»).</summary>
        public bool EasyActivation;
        /// <summary>Свои фишки в соседних лунках того же ряда нельзя взять.</summary>
        public bool Guards;
        /// <summary>Защищает и свои фишки напротив (тот же x в соседних рядах).</summary>
        public bool GuardsAcross;
        /// <summary>Чужие фишки не могут перепрыгнуть эту фишку («стена щитов»), только встать на неё.</summary>
        public bool BlocksJumps;
        /// <summary>Может стрелять в лунку напротив вместо хода.</summary>
        public bool CanShoot;
        /// <summary>Стреляет и неактивной, прямо из своего ряда (лучники бьют с борта с начала боя).</summary>
        public bool ShootsUndalled;
        /// <summary>Бьёт не только напротив, но и по диагонали (x − 1 и x + 1 в соседних рядах).</summary>
        public bool ShotSpread;
        /// <summary>Минимальный куб для выстрела.</summary>
        public int ShotMinDie = 3;
        /// <summary>Сколько взятий выдерживает (1 = обычная фишка). После первого — отступает в свой ряд неактивной.</summary>
        public int Lives = 1;

        public UnitStats Clone() => (UnitStats)MemberwiseClone();

        /// <summary>Значения по умолчанию из docs/modifiers-v0.md, индекс = PieceKind.</summary>
        public static UnitStats[] Defaults() => new[]
        {
            new UnitStats(),                                       // Warrior
            new UnitStats { StartsDalled = true },                 // Veteran
            new UnitStats { StartsDalled = true, StepBonus = 1 },  // Berserker
            new UnitStats { Guards = true, Lives = 2 },            // Shieldbearer
            new UnitStats { CanShoot = true, ShotMinDie = 1, ShotSpread = true }, // Archer (v0.4: любой куб)
            new UnitStats { StartsDalled = true, Lives = 2 },      // Harald
        };
    }
}
