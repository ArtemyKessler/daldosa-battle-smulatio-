using System;

namespace Harfagri.Combat.Core.Rules
{
    /// <summary>
    /// Флаги варианта правил (docs/rules-v0.md, раздел 9). Значения по умолчанию = правила v0.1.
    /// </summary>
    public sealed class RulesConfig
    {
        /// <summary>Длина крайних рядов. Средний ряд на 1 длиннее (лишняя лунка в носу).</summary>
        public int RowLength = 16;

        /// <summary>Число фишек у игрока. 0 = равно RowLength (полный ряд).</summary>
        public int PiecesPerPlayer = 0;

        /// <summary>Активировать можно только ближайшую к корме неактивную фишку.</summary>
        public bool DalOnlySternmost = false;

        /// <summary>Дал + дал даёт дополнительный бросок.</summary>
        public bool ExtraThrowOnDoubleDal = true;

        /// <summary>Оба куба можно потратить одним движением одной фишки.</summary>
        public bool AllowSum = true;

        /// <summary>Если можно использовать оба куба, нужно использовать оба.</summary>
        public bool MustUseBothDice = true;

        /// <summary>Если можно использовать только один куб, обязательно больший.</summary>
        public bool MustUseLargerIfOnlyOne = false;

        /// <summary>При ходе на сумму снимается и чужая фишка в промежуточной лунке (после первого куба).</summary>
        public bool CaptureOnIntermediate = false;

        /// <summary>Проигрывает тот, у кого первым осталась одна фишка. Включено решением 23.11.2026.</summary>
        public bool LoseAtOnePiece = true;

        /// <summary>
        /// Куда ставить фишки, начинающие активными (StartsDalled): -1 — как в списке отряда (от кормы);
        /// N ≥ 0 — начиная с x = N, за спинами N обычных фишек (вариант нерфа, docs/modifiers-v0.md).
        /// Значение больше длины ряда ставит их в самый нос.
        /// </summary>
        public int ReadyPosition = 1;

        /// <summary>Лимит бросков в партии; после него ничья. Только для симуляции.</summary>
        public int MaxThrows = 500;

        /// <summary>Шторм: после дубля 2+2/3+3/4+4 активные фишки среднего ряда сдвигаются на 1 к корме.</summary>
        public bool Storm = false;

        /// <summary>На сколько лунок качка сдвигает фишки среднего ряда к корме.</summary>
        public int StormShift = 1;

        /// <summary>Фишку, которую качка сдвигает за корму (средний ряд, x меньше сдвига), смывает за борт.</summary>
        public bool StormOverboard = true;

        /// <summary>В шторм нельзя ходить на сумму: одна фишка не проходит оба куба.</summary>
        public bool StormNoSum = true;

        /// <summary>В шторм ветер сбивает стрелы: выстрел только с куба не меньше этого.</summary>
        public int StormShotMinDie = 4;

        // ── Удача (docs/luck-v0.md). Стартовый запас задаётся отрядом (Squad.Luck). ──

        /// <summary>Сколько удачи стоит переброс одного куба.</summary>
        public int RerollOneCost = 1;

        /// <summary>Сколько удачи стоит переброс обоих кубов.</summary>
        public int RerollBothCost = 1;

        /// <summary>Сколько раз можно перебросить один бросок.</summary>
        public int MaxRerollsPerThrow = 1;

        /// <summary>Перебрасывать можно только пропавший бросок (нет ни одного хода): удача только против «пустых» бросков.</summary>
        public bool RerollOnlyWhenNoMove = false;

        /// <summary>Удача, которую игрок получает за каждую потерянную фишку (взятие или ранение).</summary>
        public int LuckOnLoss = 0;

        /// <summary>Удача за пропавший бросок (нет допустимого хода).</summary>
        public int LuckOnPass = 0;

        /// <summary>Предел запаса удачи; накопление сверх него сгорает.</summary>
        public int LuckMax = 9;

        /// <summary>Параметры типов фишек, индекс = PieceKind.</summary>
        public UnitStats[] Units = UnitStats.Defaults();

        public int EffectivePieces => PiecesPerPlayer > 0 ? PiecesPerPlayer : RowLength;

        public static RulesConfig Default() => new RulesConfig();

        public UnitStats Unit(State.PieceKind kind) => Units[(int)kind];

        public RulesConfig Clone()
        {
            var c = (RulesConfig)MemberwiseClone();
            c.Units = new UnitStats[Units.Length];
            for (int i = 0; i < Units.Length; i++) c.Units[i] = Units[i].Clone();
            return c;
        }

        public void Validate()
        {
            if (RowLength < 2 || RowLength > 64) throw new ArgumentOutOfRangeException(nameof(RowLength));
            if (EffectivePieces < 1 || EffectivePieces > RowLength) throw new ArgumentOutOfRangeException(nameof(PiecesPerPlayer));
            if (MaxThrows < 1) throw new ArgumentOutOfRangeException(nameof(MaxThrows));
        }
    }
}
