using System;
using System.Text;
using Harfagri.Combat.Core.Rules;

namespace Harfagri.Combat.Core.State
{
    /// <summary>
    /// Состояние партии: только данные, без правил. Быстро копируется (Clone/CopyFrom) —
    /// это нужно ботам с перебором и сейву перед боем.
    /// </summary>
    public sealed class BattleState
    {
        public const int Dead = -1;

        public Track Track { get; }
        public int PiecesPerPlayer { get; }

        /// <summary>Чей ход.</summary>
        public Player ToMove { get; set; }

        // Индекс фишки: player * PiecesPerPlayer + i.
        private readonly int[] _pos;      // индекс маршрута или Dead
        private readonly bool[] _dalled;
        private readonly int[] _board;    // лунка → 0 (пусто) или глобальный индекс фишки + 1
        private readonly PieceKind[] _kind;
        private readonly byte[] _lives;   // сколько взятий ещё выдержит (1 = обычная фишка)
        private readonly int[] _alive = new int[2];
        private readonly int[] _luck = new int[2];  // единицы удачи на перебросы

        private BattleState(Track track, int pieces)
        {
            Track = track;
            PiecesPerPlayer = pieces;
            _pos = new int[2 * pieces];
            _dalled = new bool[2 * pieces];
            _board = new int[track.CellCount];
            _kind = new PieceKind[2 * pieces];
            _lives = new byte[2 * pieces];
        }

        /// <summary>
        /// Стартовая позиция: фишки стоят в своих рядах, начиная от кормы. Обычные неактивны;
        /// ветераны, берсерки и Харальд начинают активными (UnitStats.StartsDalled).
        /// </summary>
        public static BattleState Initial(RulesConfig rules, Player first = Player.A, Squad? squadA = null, Squad? squadB = null)
        {
            rules.Validate();
            var s = new BattleState(new Track(rules.RowLength), rules.EffectivePieces) { ToMove = first };
            foreach (var p in new[] { Player.A, Player.B })
            {
                var squad = (p == Player.A ? squadA : squadB) ?? Squad.Warriors();
                var kinds = new PieceKind[s.PiecesPerPlayer];
                for (int i = 0; i < kinds.Length; i++) kinds[i] = squad.KindAt(i);
                if (rules.ReadyPosition >= 0)
                {
                    // Готовые к бою встают начиная с x = ReadyPosition, остальные заполняют ряд от кормы вокруг них.
                    var rest = new System.Collections.Generic.List<PieceKind>(kinds.Length);
                    var ready = new System.Collections.Generic.List<PieceKind>();
                    foreach (var k in kinds) (rules.Unit(k).StartsDalled ? ready : rest).Add(k);
                    int at = System.Math.Min(rules.ReadyPosition, rest.Count);
                    rest.InsertRange(at, ready);
                    kinds = rest.ToArray();
                }
                s._luck[(int)p] = squad.Luck;
                int size = squad.Size > 0 ? Math.Min(squad.Size, s.PiecesPerPlayer) : s.PiecesPerPlayer;
                for (int i = 0; i < s.PiecesPerPlayer; i++)
                {
                    if (i >= size)
                    {
                        // Малый отряд: лишние фишки сразу «сняты», носовые лунки пусты.
                        s._pos[s.Gi(p, i)] = Dead;
                        s._kind[s.Gi(p, i)] = kinds[i];
                        continue;
                    }
                    // Фишка i стоит на x = i (0 — у кормы). Если фишек меньше длины ряда, носовые лунки пусты.
                    var kind = kinds[i];
                    var stats = rules.Unit(kind);
                    s.Place(p, i, s.Track.HomeIndexOfX(i), stats.StartsDalled, kind, stats.Lives);
                }
            }
            return s;
        }

        /// <summary>Пустая доска: для тестов и особых расстановок. Фишки добавляются через Place.</summary>
        public static BattleState Empty(RulesConfig rules, Player toMove = Player.A)
        {
            rules.Validate();
            var s = new BattleState(new Track(rules.RowLength), rules.EffectivePieces) { ToMove = toMove };
            for (int i = 0; i < s._pos.Length; i++) s._pos[i] = Dead;
            return s;
        }

        public BattleState Clone()
        {
            var s = new BattleState(Track, PiecesPerPlayer);
            s.CopyFrom(this);
            return s;
        }

        public void CopyFrom(BattleState other)
        {
            if (other.Track.RowLength != Track.RowLength || other.PiecesPerPlayer != PiecesPerPlayer)
                throw new ArgumentException("Разная геометрия состояний");
            ToMove = other.ToMove;
            Array.Copy(other._pos, _pos, _pos.Length);
            Array.Copy(other._dalled, _dalled, _dalled.Length);
            Array.Copy(other._board, _board, _board.Length);
            Array.Copy(other._kind, _kind, _kind.Length);
            Array.Copy(other._lives, _lives, _lives.Length);
            _alive[0] = other._alive[0];
            _alive[1] = other._alive[1];
            _luck[0] = other._luck[0];
            _luck[1] = other._luck[1];
        }

        /// <summary>Запас удачи игрока: каждая единица — один переброс.</summary>
        public int Luck(Player p) => _luck[(int)p];
        public void SetLuck(Player p, int value) => _luck[(int)p] = Math.Max(0, value);

        public int Alive(Player p) => _alive[(int)p];
        public bool IsAlive(Player p, int i) => _pos[Gi(p, i)] != Dead;
        public int Position(Player p, int i) => _pos[Gi(p, i)];
        public bool IsDalled(Player p, int i) => _dalled[Gi(p, i)];
        public int CellOfPiece(Player p, int i) => Track.CellOf(p, _pos[Gi(p, i)]);
        public PieceKind Kind(Player p, int i) => _kind[Gi(p, i)];
        public int Lives(Player p, int i) => _pos[Gi(p, i)] == Dead ? 0 : _lives[Gi(p, i)];

        /// <summary>Кто стоит в лунке. false — пусто.</summary>
        public bool TryGetOccupant(int cell, out Player owner, out int index)
        {
            int v = _board[cell];
            if (v == 0) { owner = default; index = -1; return false; }
            int g = v - 1;
            owner = g < PiecesPerPlayer ? Player.A : Player.B;
            index = g % PiecesPerPlayer;
            return true;
        }

        /// <summary>Поставить фишку (для стартовой позиции и тестов). Лунка должна быть свободна.</summary>
        public void Place(Player p, int i, int trackIndex, bool dalled, PieceKind kind = PieceKind.Warrior, int lives = 1)
        {
            int g = Gi(p, i);
            if (_pos[g] != Dead && _board[Track.CellOf(p, _pos[g])] == g + 1)
            {
                // Переставляем существующую фишку.
                _board[Track.CellOf(p, _pos[g])] = 0;
                _alive[(int)p]--;
            }
            int cell = Track.CellOf(p, trackIndex);
            if (_board[cell] != 0) throw new InvalidOperationException($"Лунка {cell} занята");
            _pos[g] = trackIndex;
            _dalled[g] = dalled;
            _kind[g] = kind;
            _lives[g] = (byte)Math.Max(1, lives);
            _board[cell] = g + 1;
            _alive[(int)p]++;
        }

        /// <summary>
        /// Ранить фишку с запасом жизней: она отступает в свой ряд, в свободную лунку ближе всего к носу,
        /// и становится неактивной. false — свободной лунки нет (тогда фишку снимают).
        /// </summary>
        public bool TryWoundAndRetreat(Player p, int i)
        {
            int g = Gi(p, i);
            for (int x = Track.RowLength - 1; x >= 0; x--)
            {
                int cell = Track.HomeCell(p, x);
                if (_board[cell] != 0) continue;
                _board[Track.CellOf(p, _pos[g])] = 0;
                _pos[g] = Track.HomeIndexOfX(x);
                _board[cell] = g + 1;
                _dalled[g] = false;
                _lives[g]--;
                return true;
            }
            return false;
        }

        /// <summary>Сдвинуть фишку на индекс маршрута назад или вперёд без проверок правил (шторм).</summary>
        internal void ForceMove(Player p, int i, int trackIndex) => MoveTo(p, i, trackIndex);

        /// <summary>Снять фишку с доски.</summary>
        public void Remove(Player p, int i)
        {
            int g = Gi(p, i);
            if (_pos[g] == Dead) return;
            _board[Track.CellOf(p, _pos[g])] = 0;
            _pos[g] = Dead;
            _alive[(int)p]--;
        }

        /// <summary>Передвинуть фишку на новый индекс маршрута. Лунка назначения должна быть пуста.</summary>
        internal void MoveTo(Player p, int i, int trackIndex)
        {
            int g = Gi(p, i);
            _board[Track.CellOf(p, _pos[g])] = 0;
            int cell = Track.CellOf(p, trackIndex);
            if (_board[cell] != 0) throw new InvalidOperationException($"Лунка {cell} занята");
            _pos[g] = trackIndex;
            _board[cell] = g + 1;
        }

        internal void SetDalled(Player p, int i) => _dalled[Gi(p, i)] = true;

        /// <summary>Неактивная живая фишка, ближайшая к корме, или -1.</summary>
        public int SternmostUndalled(Player p)
        {
            int best = -1, bestPos = -1;
            for (int i = 0; i < PiecesPerPlayer; i++)
            {
                int g = Gi(p, i);
                if (_pos[g] == Dead || _dalled[g]) continue;
                if (_pos[g] > bestPos) { bestPos = _pos[g]; best = i; }
            }
            return best;
        }

        /// <summary>Проверка внутренних инвариантов. Для тестов и отладки.</summary>
        public void AssertConsistent()
        {
            int[] alive = new int[2];
            int occupied = 0;
            for (int g = 0; g < _pos.Length; g++)
            {
                if (_pos[g] == Dead) continue;
                var p = g < PiecesPerPlayer ? Player.A : Player.B;
                alive[(int)p]++;
                int cell = Track.CellOf(p, _pos[g]);
                if (_board[cell] != g + 1) throw new InvalidOperationException($"Фишка {g} не на своей лунке");
                if (!_dalled[g] && _pos[g] >= Track.RowLength) throw new InvalidOperationException($"Неактивная фишка {g} вне своего ряда");
            }
            for (int c = 0; c < _board.Length; c++) if (_board[c] != 0) occupied++;
            if (alive[0] != _alive[0] || alive[1] != _alive[1]) throw new InvalidOperationException("Счётчик живых фишек сбит");
            if (occupied != alive[0] + alive[1]) throw new InvalidOperationException("Лишние фишки на доске");
        }

        /// <summary>
        /// ASCII-доска: нос слева, корма справа; сверху ряд B, снизу ряд A.
        /// Воины: a/b — неактивная, A/B — активная. Особые фишки игрока A — заглавной буквой, B — строчной:
        /// H/h Харальд, R/r берсерк, S/s щитоносец, L/l лучник, V/v ветеран. . — пусто.
        /// </summary>
        public string Render()
        {
            int l = Track.RowLength;
            var sb = new StringBuilder();
            sb.Append("   B ");
            for (int x = l - 1; x >= 0; x--) sb.Append(Glyph(Track.RowBCell(x)));
            sb.Append('\n');
            sb.Append("   M");
            for (int x = l; x >= 0; x--) sb.Append(Glyph(Track.MiddleCell(x)));
            sb.Append('\n');
            sb.Append("   A ");
            for (int x = l - 1; x >= 0; x--) sb.Append(Glyph(Track.RowACell(x)));
            sb.Append('\n');
            sb.Append($"   живых A={Alive(Player.A)} B={Alive(Player.B)}, ходит {ToMove}");
            return sb.ToString();
        }

        private char Glyph(int cell)
        {
            if (!TryGetOccupant(cell, out var owner, out var idx)) return '.';
            bool d = IsDalled(owner, idx);
            char special;
            switch (Kind(owner, idx))
            {
                case PieceKind.Harald: special = 'H'; break;
                case PieceKind.Berserker: special = 'R'; break;
                case PieceKind.Shieldbearer: special = 'S'; break;
                case PieceKind.Archer: special = 'L'; break;
                case PieceKind.Veteran: special = 'V'; break;
                default:
                    if (owner == Player.A) return d ? 'A' : 'a';
                    return d ? 'B' : 'b';
            }
            return owner == Player.A ? special : char.ToLowerInvariant(special);
        }

        private int Gi(Player p, int i) => (int)p * PiecesPerPlayer + i;
    }
}
