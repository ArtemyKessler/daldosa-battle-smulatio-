using System.Linq;
using Harfagri.Combat.Core.Rules;
using Harfagri.Combat.Core.State;

namespace Harfagri.Combat.Ai
{
    /// <summary>
    /// Карта угроз: для каждой лунки — маска из 16 бит, по биту на исход броска (a, b) с индексом (a-1)*4 + (b-1).
    /// Бит стоит, если игрок может закончить ход в этой лунке при таком броске: одним кубом (a или b)
    /// или суммой (a+b). Это оценка сверху: не учитывает обязанность потратить второй куб.
    /// </summary>
    public static class ThreatMap
    {
        public const int Outcomes = 16;

        private static readonly ushort[] SingleMask = new ushort[9];  // хотя бы один куб = d
        private static readonly ushort[] SumMask = new ushort[9];     // a + b = d
        private static readonly ushort DalMask;                        // хотя бы один дал

        static ThreatMap()
        {
            for (int a = 1; a <= 4; a++)
                for (int b = 1; b <= 4; b++)
                {
                    ushort bit = (ushort)(1 << ((a - 1) * 4 + (b - 1)));
                    SingleMask[a] |= bit;
                    SingleMask[b] |= bit;
                    SumMask[a + b] |= bit;
                    if (a == 1 || b == 1) DalMask |= bit;
                }
        }

        private static readonly ushort ShotMask3 = BuildShotMask(3);

        private static ushort BuildShotMask(int minDie)
        {
            ushort m = 0;
            for (int a = 1; a <= 4; a++)
                for (int b = 1; b <= 4; b++)
                    if (a >= minDie || b >= minDie) m |= (ushort)(1 << ((a - 1) * 4 + (b - 1)));
            return m;
        }

        /// <summary>
        /// Заполнить map[cell] масками бросков, при которых attacker может взять фишку в лунке cell:
        /// встать на неё (с учётом бонуса шагов) или выстрелить (лучник). Защиту щитоносцем учитывает Evaluator.
        /// </summary>
        public static void Build(BattleState s, Player attacker, ushort[] map, DaldosRules rules)
        {
            System.Array.Clear(map, 0, map.Length);
            var track = s.Track;
            for (int i = 0; i < s.PiecesPerPlayer; i++)
            {
                if (!s.IsAlive(attacker, i)) continue;
                var st = rules.Stats(s, attacker, i);
                bool dalled = s.IsDalled(attacker, i);
                int bonus = st.StepBonus;
                int t = s.Position(attacker, i);
                int maxSteps = (dalled ? 8 : 5) + bonus; // неактивная: дал (1) или дал + другой куб (до 5)
                for (int d = 1; d <= maxSteps; d++)
                {
                    t = track.Next(t);
                    int cell = track.CellOf(attacker, t);
                    bool blocked = false;
                    if (s.TryGetOccupant(cell, out var owner, out var occ))
                    {
                        if (owner == attacker) break; // свою не перепрыгнуть
                        blocked = rules.Stats(s, owner, occ).BlocksJumps; // стена щитов: дальше не пройти
                    }
                    int v = d - bonus; // значение кубов, которое даёт d шагов
                    if (v < 1) { if (blocked) break; continue; }
                    ushort m;
                    if (dalled) m = (ushort)((v <= 4 ? SingleMask[v] : 0) | (v <= 8 ? SumMask[v] : 0));
                    else m = v == 1 ? DalMask : (ushort)(v <= 8 ? SumMask[v] & DalMask : 0);
                    map[cell] |= m;
                    if (blocked) break;
                }
                if (st.CanShoot && (dalled || st.ShootsUndalled))
                {
                    int minDie = rules.ShotMinDie(st);
                    ushort shot = minDie == 3 ? ShotMask3 : BuildShotMask(minDie);
                    var (row, x) = track.Describe(s.CellOfPiece(attacker, i));
                    int spread = st.ShotSpread ? 1 : 0;
                    for (int r = row - 1; r <= row + 1; r += 2)
                        for (int dx = -spread; dx <= spread; dx++)
                        {
                            int c = r < 0 || r > 2 ? -1 : track.CellAt(r, x + dx);
                            if (c >= 0) map[c] |= shot;
                        }
                }
            }
        }

        public static int PopCount(ushort m)
        {
            int c = 0;
            while (m != 0) { m &= (ushort)(m - 1); c++; }
            return c;
        }
    }

    /// <summary>Веса оценки позиции. Значения по умолчанию подобраны --tune (23.11.2026, 6000 партий на сравнение); оценка плоская, ±1–2% побед.</summary>
    public sealed class EvalWeights
    {
        /// <summary>За каждую фишку перевеса.</summary>
        public double Material = 5;
        /// <summary>За каждую активную фишку (своих минус чужих).</summary>
        public double Active = 3;
        /// <summary>Штраф: ожидаемое число своих фишек под ударом на следующем броске противника.</summary>
        public double Danger = 7;
        /// <summary>Бонус: ожидаемое число чужих фишек под моим ударом (после хода противника он может уйти, поэтому вес меньше).</summary>
        public double Attack = 1.5;

        public EvalWeights Clone() => (EvalWeights)MemberwiseClone();

        /// <summary>Разбор строки "mat,act,danger,attack".</summary>
        public static EvalWeights Parse(string csv)
        {
            var w = csv.Split(',');
            if (w.Length != 4) throw new System.FormatException("Нужно 4 веса: mat,act,danger,attack");
            double P(string x) => double.Parse(x, System.Globalization.CultureInfo.InvariantCulture);
            return new EvalWeights { Material = P(w[0]), Active = P(w[1]), Danger = P(w[2]), Attack = P(w[3]) };
        }

        public string ToCsv() => string.Join(",", new[] { Material, Active, Danger, Attack }
            .Select(v => v.ToString(System.Globalization.CultureInfo.InvariantCulture)));

        public override string ToString() => $"mat={Material} act={Active} danger={Danger} attack={Attack}";
    }

    /// <summary>
    /// Оценка позиции с точки зрения игрока me, когда следующим бросает противник: поэтому угроза моим фишкам
    /// (Danger) весит больше, чем мои угрозы (Attack). Если следующим бросает me, правильная оценка —
    /// -Evaluate(s, противник). При Danger = Attack оценка антисимметрична. float только здесь, в ИИ; в правилах его нет.
    /// </summary>
    public sealed class Evaluator
    {
        private readonly EvalWeights _w;
        private ushort[] _mine = new ushort[0];
        private ushort[] _theirs = new ushort[0];

        public Evaluator(EvalWeights weights) { _w = weights; }

        public EvalWeights Weights => _w;

        public double Evaluate(BattleState s, Player me, DaldosRules rules)
        {
            var them = me.Other();
            int myAlive = s.Alive(me), theirAlive = s.Alive(them);
            if (theirAlive == 0) return 10000;
            if (myAlive == 0) return -10000;

            if (_mine.Length != s.Track.CellCount)
            {
                _mine = new ushort[s.Track.CellCount];
                _theirs = new ushort[s.Track.CellCount];
            }
            ThreatMap.Build(s, me, _mine, rules);
            ThreatMap.Build(s, them, _theirs, rules);

            // Материал считается в «жизнях»: Харальд с запасом жизни стоит 2 фишки.
            int myLives = 0, theirLives = 0, myActive = 0, theirActive = 0, danger = 0, attack = 0;
            for (int i = 0; i < s.PiecesPerPlayer; i++)
            {
                if (s.IsAlive(me, i))
                {
                    myLives += s.Lives(me, i);
                    if (s.IsDalled(me, i)) myActive++;
                    int cell = s.CellOfPiece(me, i);
                    if (!rules.IsGuarded(s, cell, me)) danger += ThreatMap.PopCount(_theirs[cell]);
                }
                if (s.IsAlive(them, i))
                {
                    theirLives += s.Lives(them, i);
                    if (s.IsDalled(them, i)) theirActive++;
                    int cell = s.CellOfPiece(them, i);
                    if (!rules.IsGuarded(s, cell, them)) attack += ThreatMap.PopCount(_mine[cell]);
                }
            }

            return _w.Material * (myLives - theirLives)
                 + _w.Active * (myActive - theirActive)
                 - _w.Danger * danger / (double)ThreatMap.Outcomes
                 + _w.Attack * attack / (double)ThreatMap.Outcomes;
        }
    }
}
