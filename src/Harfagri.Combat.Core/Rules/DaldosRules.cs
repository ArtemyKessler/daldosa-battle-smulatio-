using System;
using System.Collections.Generic;
using Harfagri.Combat.Core.Dice;
using Harfagri.Combat.Core.State;

namespace Harfagri.Combat.Core.Rules
{
    /// <summary>
    /// Правила Далдоса (docs/rules-v0.md) и модификаторы (docs/modifiers-v0.md): генерация допустимых ходов
    /// и их применение. Игрок, бот и автобой выбирают ход только из списка, который возвращает GenerateMoves.
    /// Способности фишек читаются из RulesConfig.Units в нескольких «хуках»: длина хода, защита, выстрел, жизни.
    /// </summary>
    public sealed class DaldosRules
    {
        public RulesConfig Config { get; }

        private BattleState? _scratch;
        private readonly List<MovePart> _firstParts = new List<MovePart>(32);
        private readonly List<MovePart> _secondParts = new List<MovePart>(32);

        public DaldosRules(RulesConfig config)
        {
            config.Validate();
            Config = config;
        }

        public UnitStats Stats(BattleState s, Player p, int i) => Config.Unit(s.Kind(p, i));

        /// <summary>
        /// Может ли фишка i игрока p сдвинуться на значение куба (или суммы) die. canActivate — есть ли дал
        /// для активации неактивной фишки. Учитывает StepBonus; свои фишки нельзя перепрыгивать и занимать;
        /// чужую фишку под защитой щитоносца нельзя взять.
        /// </summary>
        public bool CanMove(BattleState s, Player p, int i, int die, bool canActivate) => CanMove(s, p, i, die, canActivate, false);

        /// <summary>То же, с учётом лёгкой активации: hasTwo — среди использованных кубов есть двойка.</summary>
        public bool CanMove(BattleState s, Player p, int i, int die, bool hasDal, bool hasTwo)
        {
            if (!s.IsAlive(p, i)) return false;
            var st = Stats(s, p, i);
            if (!s.IsDalled(p, i))
            {
                if (!(hasDal || (hasTwo && st.EasyActivation))) return false;
                if (Config.DalOnlySternmost && s.SternmostUndalled(p) != i) return false;
            }
            int steps = die + st.StepBonus;
            var track = s.Track;
            int t = s.Position(p, i);
            int cell = -1;
            for (int k = 0; k < steps; k++)
            {
                t = track.Next(t);
                cell = track.CellOf(p, t);
                if (s.TryGetOccupant(cell, out var owner, out var occ))
                {
                    if (owner == p) return false;
                    // Стена щитов: чужую фишку с BlocksJumps нельзя перепрыгнуть, только встать на неё.
                    if (k < steps - 1 && Stats(s, owner, occ).BlocksJumps) return false;
                }
            }
            if (s.TryGetOccupant(cell, out var o2, out _) && o2 != p && IsGuarded(s, cell, o2)) return false;
            return true;
        }

        /// <summary>Стоит ли рядом со своей фишкой в лунке cell щитоносец её владельца (тот же ряд, x±1).</summary>
        public bool IsGuarded(BattleState s, int cell, Player owner)
        {
            var (row, x) = s.Track.Describe(cell);
            if (HasGuard(s, s.Track.CellAt(row, x - 1), owner, across: false) || HasGuard(s, s.Track.CellAt(row, x + 1), owner, across: false))
                return true;
            int a = s.Track.AcrossCells(cell, out int b);
            return HasGuard(s, a, owner, across: true) || HasGuard(s, b, owner, across: true);
        }

        private bool HasGuard(BattleState s, int cell, Player owner, bool across)
        {
            if (cell < 0 || !s.TryGetOccupant(cell, out var o, out var idx) || o != owner) return false;
            var st = Stats(s, o, idx);
            return across ? st.GuardsAcross : st.Guards;
        }

        /// <summary>Лунки, в которые лучник i может выстрелить кубом die (до 6). Возвращает число целей.</summary>
        public int ShotTargets(BattleState s, Player p, int i, int die, int[] targets)
        {
            if (!s.IsAlive(p, i)) return 0;
            var st = Stats(s, p, i);
            if (!st.CanShoot || die < ShotMinDie(st)) return 0;
            if (!s.IsDalled(p, i) && !st.ShootsUndalled) return 0;
            var track = s.Track;
            var (row, x) = track.Describe(s.CellOfPiece(p, i));
            int n = 0;
            int dxMax = st.ShotSpread ? 1 : 0;
            for (int r = row - 1; r <= row + 1; r += 2)
            {
                if (r < 0 || r > 2) continue;
                for (int dx = -dxMax; dx <= dxMax; dx++)
                {
                    int cell = track.CellAt(r, x + dx);
                    if (IsShootable(s, cell, p)) targets[n++] = cell;
                }
            }
            return n;
        }

        /// <summary>Минимальный куб для выстрела с учётом погоды.</summary>
        public int ShotMinDie(UnitStats st) => Config.Storm ? System.Math.Max(st.ShotMinDie, Config.StormShotMinDie) : st.ShotMinDie;

        /// <summary>Прежняя форма (до двух целей): для тестов.</summary>
        public int ShotTargets(BattleState s, Player p, int i, int die, out int target1, out int target2)
        {
            int n = ShotTargets(s, p, i, die, _shotBuf);
            target1 = n > 0 ? _shotBuf[0] : -1;
            target2 = n > 1 ? _shotBuf[1] : -1;
            return n;
        }

        private readonly int[] _shotBuf = new int[6];

        private bool IsShootable(BattleState s, int cell, Player shooter)
        {
            if (cell < 0 || !s.TryGetOccupant(cell, out var o, out _) || o == shooter) return false;
            return !IsGuarded(s, cell, o);
        }

        /// <summary>Все допустимые ходы игрока s.ToMove для броска. Всегда хотя бы один (может быть Pass).</summary>
        public List<TurnMove> GenerateMoves(BattleState s, DiceRoll roll, List<TurnMove>? into = null)
        {
            var list = into ?? new List<TurnMove>();
            list.Clear();
            var p = s.ToMove;
            int n = s.PiecesPerPlayer;
            int d1 = roll.D1, d2 = roll.D2;

            // 1. Оба куба на две разные фишки, в обоих порядках (первое действие может освободить путь второму).
            if (_scratch == null || _scratch.Track.RowLength != s.Track.RowLength || _scratch.PiecesPerPlayer != n)
                _scratch = s.Clone();
            AddTwo(s, p, d1, d2, list);
            if (d1 != d2) AddTwo(s, p, d2, d1, list);

            // 2. Оба куба одной фишкой на сумму (только движение, не выстрел).
            if (Config.AllowSum && !(Config.Storm && Config.StormNoSum))
            {
                for (int i = 0; i < n; i++)
                {
                    if (CanMove(s, p, i, d1 + d2, roll.HasDal, d1 == 2 || d2 == 2))
                    {
                        // Порядок кубов важен, только если снимаются фишки в промежуточной лунке.
                        // Неактивная фишка сначала активируется, поэтому первым идёт куб активации
                        // (дал, у EasyActivation ещё и 2).
                        bool ordered = Config.CaptureOnIntermediate && !s.IsDalled(p, i);
                        bool easy = Stats(s, p, i).EasyActivation;
                        bool Act(int d) => d == 1 || (d == 2 && easy);
                        if (!ordered || Act(d1)) list.Add(TurnMove.Sum(i, d1, d2));
                        if (Config.CaptureOnIntermediate && d1 != d2 && (!ordered || Act(d2))) list.Add(TurnMove.Sum(i, d2, d1));
                    }
                }
            }

            bool bothUsable = list.Count > 0;
            if (bothUsable && Config.MustUseBothDice) return list;

            // 3. Один куб.
            int start = list.Count;
            CollectParts(s, p, d1, _firstParts);
            foreach (var part in _firstParts) list.Add(TurnMove.Single(part.Piece, part.Die, part.Target));
            if (d2 != d1)
            {
                CollectParts(s, p, d2, _firstParts);
                foreach (var part in _firstParts) list.Add(TurnMove.Single(part.Piece, part.Die, part.Target));
            }

            if (!bothUsable && Config.MustUseLargerIfOnlyOne && d1 != d2 && list.Count > start)
            {
                int larger = Math.Max(d1, d2);
                bool largerUsable = false;
                for (int k = start; k < list.Count; k++) if (list[k].Steps1 == larger) { largerUsable = true; break; }
                if (largerUsable) list.RemoveAll(m => m.Kind == MoveKind.Single && m.Steps1 != larger);
            }

            if (list.Count == 0) list.Add(TurnMove.Pass());
            return list;
        }

        /// <summary>Все способы использовать один куб: движения и выстрелы.</summary>
        private void CollectParts(BattleState s, Player p, int die, List<MovePart> parts)
        {
            parts.Clear();
            for (int i = 0; i < s.PiecesPerPlayer; i++)
            {
                if (CanMove(s, p, i, die, die == DiceRoll.Dal, die == 2)) parts.Add(new MovePart(i, die, -1));
                int nt = ShotTargets(s, p, i, die, _shotBuf);
                for (int k = 0; k < nt; k++) parts.Add(new MovePart(i, die, _shotBuf[k]));
            }
        }

        private void AddTwo(BattleState s, Player p, int first, int second, List<TurnMove> list)
        {
            var scratch = _scratch!;
            CollectParts(s, p, first, _firstParts);
            // Копия: CollectParts ниже перезапишет _secondParts, а _firstParts нужен целиком.
            var firsts = _firstParts.ToArray();
            foreach (var a in firsts)
            {
                scratch.CopyFrom(s);
                ApplyPart(scratch, p, a, 0);
                CollectParts(scratch, p, second, _secondParts);
                foreach (var b in _secondParts)
                {
                    if (b.Piece == a.Piece) continue; // одна фишка обоими кубами — это ход на сумму
                    list.Add(TurnMove.FromParts(MoveKind.Two, a, b));
                }
            }
        }

        /// <summary>Применить ход игрока s.ToMove. Очередь хода не меняет (это делает BattleRunner).</summary>
        public MoveOutcome Apply(BattleState s, TurnMove m)
        {
            var p = s.ToMove;
            var outcome = new MoveOutcome();
            switch (m.Kind)
            {
                case MoveKind.Pass:
                    break;
                case MoveKind.Single:
                    Accumulate(ref outcome, ApplyPart(s, p, new MovePart(m.Piece1, m.Steps1, m.Target1), 0));
                    break;
                case MoveKind.Two:
                    Accumulate(ref outcome, ApplyPart(s, p, new MovePart(m.Piece1, m.Steps1, m.Target1), 0));
                    Accumulate(ref outcome, ApplyPart(s, p, new MovePart(m.Piece2, m.Steps2, m.Target2), 0));
                    break;
                case MoveKind.Sum:
                    int mid = Config.CaptureOnIntermediate ? m.Steps1 : 0;
                    Accumulate(ref outcome, ApplyPart(s, p, new MovePart(m.Piece1, m.Steps1 + m.Steps2, -1), mid));
                    break;
            }
            return outcome;
        }

        private MoveOutcome ApplyPart(BattleState s, Player p, in MovePart part, int intermediateDie)
        {
            var outcome = new MoveOutcome();
            var enemy = p.Other();
            if (part.Target >= 0)
            {
                // Выстрел лучника: фишка не двигается.
                if (!s.TryGetOccupant(part.Target, out var o, out var idx) || o != enemy)
                    throw new InvalidOperationException("Недопустимый выстрел: в лунке нет чужой фишки");
                Hit(s, enemy, idx, ref outcome);
                outcome.Shots++;
                return outcome;
            }

            var track = s.Track;
            int i = part.Piece;
            int bonus = Stats(s, p, i).StepBonus;
            if (!s.IsDalled(p, i))
            {
                s.SetDalled(p, i);
                outcome.Activations++;
            }
            int t = s.Position(p, i);
            int steps = part.Die + bonus;
            if (intermediateDie > 0 && intermediateDie < part.Die)
            {
                int mid = track.Advance(t, intermediateDie + bonus);
                if (s.TryGetOccupant(track.CellOf(p, mid), out var o, out var idx) && o == enemy && !IsGuarded(s, track.CellOf(p, mid), enemy))
                    Hit(s, enemy, idx, ref outcome);
            }
            int dest = track.Advance(t, steps);
            if (s.TryGetOccupant(track.CellOf(p, dest), out var owner, out var victim))
            {
                if (owner == p) throw new InvalidOperationException("Недопустимый ход: лунка занята своей фишкой");
                Hit(s, enemy, victim, ref outcome);
                // Раненый с запасом жизней мог отступить, а мог остаться, если отступать некуда — тогда он снят.
            }
            s.MoveTo(p, i, dest);
            return outcome;
        }

        /// <summary>Взятие: фишка с запасом жизней ранена и отступает, иначе снимается.</summary>
        private static void Hit(BattleState s, Player victimOwner, int victim, ref MoveOutcome outcome)
        {
            if (s.Lives(victimOwner, victim) > 1 && s.TryWoundAndRetreat(victimOwner, victim))
            {
                outcome.Wounds++;
                return;
            }
            s.Remove(victimOwner, victim);
            outcome.Captures++;
        }

        /// <summary>
        /// Шторм (docs/modifiers-v0.md): после дубля 2+2/3+3/4+4 активные фишки среднего ряда сдвигаются
        /// на 1 лунку к корме, если она свободна. Обход от кормы, чтобы цепочка сдвигалась целиком.
        /// </summary>
        public int ApplyEnvironment(BattleState s, DiceRoll roll) => ApplyEnvironment(s, roll, out _);

        /// <summary>Шторм; lost — сколько фишек смыло за борт (StormOverboard).</summary>
        public int ApplyEnvironment(BattleState s, DiceRoll roll, out int lost)
        {
            lost = 0;
            if (!Config.Storm || roll.D1 != roll.D2 || roll.IsDoubleDal) return 0;
            var track = s.Track;
            int k = System.Math.Max(1, Config.StormShift);
            int shifted = 0;
            for (int x = 0; x <= track.RowLength; x++)
            {
                int cell = track.MiddleCell(x);
                if (!s.TryGetOccupant(cell, out var o, out var idx) || !s.IsDalled(o, idx)) continue;
                int to = x - k;
                if (to < 0)
                {
                    if (!Config.StormOverboard) continue;
                    // Фишку с запасом жизней (Харальд, щитоносец) не смывает, а отбрасывает домой.
                    if (!(s.Lives(o, idx) > 1 && s.TryWoundAndRetreat(o, idx))) s.Remove(o, idx);
                    lost++;
                    continue;
                }
                // Сдвиг на k лунок, если путь свободен; иначе — на сколько получится.
                int dest = x;
                for (int y = x - 1; y >= to; y--)
                {
                    if (s.TryGetOccupant(track.MiddleCell(y), out _, out _)) break;
                    dest = y;
                }
                if (dest == x) continue;
                s.ForceMove(o, idx, track.RowLength + dest); // средний ряд: индекс маршрута L + x у обоих
                shifted++;
            }
            return shifted;
        }

        private static void Accumulate(ref MoveOutcome total, MoveOutcome part)
        {
            total.Captures += part.Captures;
            total.Wounds += part.Wounds;
            total.Activations += part.Activations;
            total.Shots += part.Shots;
            total.StormShifts += part.StormShifts;
        }

        /// <summary>
        /// Победитель, если партия закончилась (rules-v0.md, раздел 8), иначе null.
        /// Если оба на пороге (только в особых расстановках), проигрывает тот, у кого меньше фишек; при равенстве игра идёт дальше.
        /// </summary>
        public Player? Winner(BattleState s)
        {
            int threshold = Config.LoseAtOnePiece ? 1 : 0;
            int a = s.Alive(Player.A), b = s.Alive(Player.B);
            bool aLost = a <= threshold, bLost = b <= threshold;
            if (aLost && bLost)
            {
                if (a == b) return null;
                return a < b ? Player.B : Player.A;
            }
            if (aLost) return Player.B;
            if (bLost) return Player.A;
            return null;
        }

        /// <summary>Даёт ли бросок дополнительный бросок тому же игроку.</summary>
        public bool GrantsExtraThrow(DiceRoll roll) => Config.ExtraThrowOnDoubleDal && roll.IsDoubleDal;
    }
}
