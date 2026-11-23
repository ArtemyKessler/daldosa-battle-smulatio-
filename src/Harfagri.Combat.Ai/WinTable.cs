using System.Text;

namespace Harfagri.Combat.Ai
{
    /// <summary>
    /// Шанс победы по числу фишек (свои, чужие), собранный из партий ботов. Используется для сдачи
    /// и для метрики «хвост партии». Клетки с малым числом случаев берут среднее по той же разнице фишек.
    /// </summary>
    public sealed class WinTable
    {
        public const int MinCount = 30;
        private readonly int _max;
        private readonly int[,] _wins;
        private readonly int[,] _games;

        public WinTable(int maxPieces)
        {
            _max = maxPieces;
            _wins = new int[maxPieces + 1, maxPieces + 1];
            _games = new int[maxPieces + 1, maxPieces + 1];
        }

        public void Add(int mine, int theirs, bool won)
        {
            _games[mine, theirs]++;
            if (won) _wins[mine, theirs]++;
        }

        public int Count(int mine, int theirs) => _games[mine, theirs];

        public double Raw(int mine, int theirs) => _games[mine, theirs] == 0 ? 0.5 : (double)_wins[mine, theirs] / _games[mine, theirs];

        public double Estimate(int mine, int theirs)
        {
            if (mine > _max || theirs > _max) return 0.5;
            if (_games[mine, theirs] >= MinCount) return (_wins[mine, theirs] + 0.5) / (_games[mine, theirs] + 1.0);
            int d = mine - theirs, w = 0, g = 0;
            for (int a = 0; a <= _max; a++)
            {
                int b = a - d;
                if (b < 0 || b > _max) continue;
                w += _wins[a, b]; g += _games[a, b];
            }
            if (g >= MinCount) return (w + 0.5) / (g + 1.0);
            return d > 0 ? 0.9 : d < 0 ? 0.1 : 0.5;
        }

        /// <summary>Таблица оценок как массив C#: [свои, чужие], проценты.</summary>
        public string ToCode()
        {
            var sb = new StringBuilder();
            sb.AppendLine($"// [свои, чужие] → шанс победы в %, фишек до {_max}");
            for (int a = 0; a <= _max; a++)
            {
                sb.Append("{ ");
                for (int b = 0; b <= _max; b++) sb.Append($"{System.Math.Round(Estimate(a, b) * 100),3}, ");
                sb.AppendLine("},");
            }
            return sb.ToString();
        }
    }
}
