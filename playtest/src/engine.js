// Harfagri — порт ядра боя (Harfagri.Combat.Core) на JS для играбельного прототипа.
// Правила: docs/rules-v0.md v0.4, модификаторы docs/modifiers-v0.md v0.2, удача docs/luck-v0.md.
// Структура повторяет C#: Track, BattleState, DaldosRules. Игрок A = 0, B = 1.
(function (G) {
  'use strict';

  const KIND = { Warrior: 0, Veteran: 1, Berserker: 2, Shieldbearer: 3, Archer: 4, Harald: 5 };

  function defaultUnits() {
    const u = (o) => Object.assign({ StartsDalled: false, StepBonus: 0, EasyActivation: false, Guards: false, GuardsAcross: false,
      BlocksJumps: false, CanShoot: false, ShootsUndalled: false, ShotSpread: false, ShotMinDie: 3, Lives: 1 }, o);
    return [
      u({}),                                                   // Warrior
      u({ StartsDalled: true }),                               // Veteran
      u({ StartsDalled: true, StepBonus: 1 }),                 // Berserker
      u({ Guards: true, Lives: 2 }),                           // Shieldbearer
      u({ CanShoot: true, ShotMinDie: 1, ShotSpread: true }),  // Archer (v0.4: любой куб)
      u({ StartsDalled: true, Lives: 2 }),                     // Harald
    ];
  }

  function defaultConfig() {
    return {
      RowLength: 16, PiecesPerPlayer: 0, DalOnlySternmost: false, ExtraThrowOnDoubleDal: true, AllowSum: true,
      MustUseBothDice: true, MustUseLargerIfOnlyOne: false, CaptureOnIntermediate: true, LoseAtOnePiece: true,
      ReadyPosition: 1, MaxThrows: 500,
      Storm: false, StormShift: 1, StormOverboard: true, StormNoSum: true, StormShotMinDie: 4,
      RerollOneCost: 1, RerollBothCost: 1, MaxRerollsPerThrow: 1,
      Units: defaultUnits(),
    };
  }
  const pieces = (cfg) => cfg.PiecesPerPlayer > 0 ? cfg.PiecesPerPlayer : cfg.RowLength;

  // ── Track ──
  class Track {
    constructor(L) {
      this.L = L; this.CellCount = 3 * L + 1; this.Length = 3 * L + 1; this.CycleStart = L;
      this._cellOf = [this._build(0), this._build(1)];
    }
    rowA(x) { return x; }
    mid(x) { return this.L + x; }
    rowB(x) { return 2 * this.L + 1 + x; }
    home(p, x) { return p === 0 ? this.rowA(x) : this.rowB(x); }
    enemyRow(p, x) { return p === 0 ? this.rowB(x) : this.rowA(x); }
    cellOf(p, t) { return this._cellOf[p][t]; }
    next(t) { return t + 1 < this.Length ? t + 1 : this.CycleStart; }
    advance(t, n) { for (let i = 0; i < n; i++) t = this.next(t); return t; }
    homeIndexOfX(x) { return this.L - 1 - x; }
    describe(cell) { const l = this.L; if (cell < l) return [0, cell]; if (cell < 2 * l + 1) return [1, cell - l]; return [2, cell - 2 * l - 1]; }
    cellAt(row, x) {
      if (x < 0) return -1;
      if (row === 0) return x < this.L ? this.rowA(x) : -1;
      if (row === 1) return x <= this.L ? this.mid(x) : -1;
      if (row === 2) return x < this.L ? this.rowB(x) : -1;
      return -1;
    }
    across(cell) { const [row, x] = this.describe(cell); if (row === 1) return [this.cellAt(0, x), this.cellAt(2, x)]; return [this.cellAt(1, x), -1]; }
    _build(p) {
      const l = this.L, arr = new Array(this.Length);
      for (let t = 0; t < this.Length; t++) {
        if (t < l) arr[t] = this.home(p, l - 1 - t);
        else { const c = t - l; arr[t] = c <= l ? this.mid(c) : this.enemyRow(p, 2 * l - c); }
      }
      return arr;
    }
  }

  // ── BattleState ──
  const DEAD = -1;
  class BattleState {
    constructor(track, n) {
      this.track = track; this.n = n; this.toMove = 0;
      this.pos = new Int16Array(2 * n); this.dalled = new Uint8Array(2 * n); this.board = new Int16Array(track.CellCount);
      this.kind = new Uint8Array(2 * n); this.lives = new Uint8Array(2 * n); this.alive = [0, 0]; this.luck = [0, 0];
    }
    static initial(cfg, first, squadA, squadB) {
      const n = pieces(cfg), s = new BattleState(new Track(cfg.RowLength), n);
      s.toMove = first || 0;
      [squadA, squadB].forEach((sq, p) => {
        sq = sq || { kinds: [], size: 0, luck: 0 };
        let kinds = []; for (let i = 0; i < n; i++) kinds.push(i < sq.kinds.length ? sq.kinds[i] : KIND.Warrior);
        if (cfg.ReadyPosition >= 0) {
          const rest = [], ready = [];
          for (const k of kinds) (cfg.Units[k].StartsDalled ? ready : rest).push(k);
          const at = Math.min(cfg.ReadyPosition, rest.length);
          rest.splice(at, 0, ...ready); kinds = rest;
        }
        s.luck[p] = sq.luck || 0;
        const size = sq.size > 0 ? Math.min(sq.size, n) : n;
        for (let i = 0; i < n; i++) {
          const g = p * n + i;
          if (i >= size) { s.pos[g] = DEAD; s.kind[g] = kinds[i]; continue; }
          const st = cfg.Units[kinds[i]];
          s.place(p, i, s.track.homeIndexOfX(i), st.StartsDalled, kinds[i], st.Lives);
        }
      });
      return s;
    }
    static empty(cfg, toMove) {
      const s = new BattleState(new Track(cfg.RowLength), pieces(cfg)); s.toMove = toMove || 0; s.pos.fill(DEAD); return s;
    }
    clone() { const s = new BattleState(this.track, this.n); s.copyFrom(this); return s; }
    copyFrom(o) {
      this.toMove = o.toMove; this.pos.set(o.pos); this.dalled.set(o.dalled); this.board.set(o.board); this.kind.set(o.kind);
      this.lives.set(o.lives); this.alive[0] = o.alive[0]; this.alive[1] = o.alive[1]; this.luck[0] = o.luck[0]; this.luck[1] = o.luck[1];
    }
    gi(p, i) { return p * this.n + i; }
    isAlive(p, i) { return this.pos[p * this.n + i] !== DEAD; }
    position(p, i) { return this.pos[p * this.n + i]; }
    isDalled(p, i) { return this.dalled[p * this.n + i] === 1; }
    cellOfPiece(p, i) { return this.track.cellOf(p, this.pos[p * this.n + i]); }
    kindOf(p, i) { return this.kind[p * this.n + i]; }
    livesOf(p, i) { const g = p * this.n + i; return this.pos[g] === DEAD ? 0 : this.lives[g]; }
    occupant(cell) { const v = this.board[cell]; if (v === 0) return null; const g = v - 1; return g < this.n ? [0, g] : [1, g - this.n]; }
    place(p, i, t, dalled, kind, lives) {
      const g = this.gi(p, i), cell = this.track.cellOf(p, t);
      if (this.board[cell] !== 0) throw new Error('cell busy ' + cell);
      this.pos[g] = t; this.dalled[g] = dalled ? 1 : 0; this.kind[g] = kind || 0; this.lives[g] = Math.max(1, lives || 1);
      this.board[cell] = g + 1; this.alive[p]++;
    }
    tryWoundAndRetreat(p, i) {
      const g = this.gi(p, i), L = this.track.L;
      for (let x = L - 1; x >= 0; x--) {
        const cell = this.track.home(p, x);
        if (this.board[cell] !== 0) continue;
        this.board[this.track.cellOf(p, this.pos[g])] = 0;
        this.pos[g] = this.track.homeIndexOfX(x); this.board[cell] = g + 1; this.dalled[g] = 0; this.lives[g]--;
        return true;
      }
      return false;
    }
    remove(p, i) {
      const g = this.gi(p, i); if (this.pos[g] === DEAD) return;
      this.board[this.track.cellOf(p, this.pos[g])] = 0; this.pos[g] = DEAD; this.alive[p]--;
    }
    moveTo(p, i, t) {
      const g = this.gi(p, i);
      this.board[this.track.cellOf(p, this.pos[g])] = 0;
      const cell = this.track.cellOf(p, t);
      if (this.board[cell] !== 0) throw new Error('cell busy ' + cell);
      this.pos[g] = t; this.board[cell] = g + 1;
    }
    sternmostUndalled(p) {
      let best = -1, bp = -1;
      for (let i = 0; i < this.n; i++) { const g = this.gi(p, i); if (this.pos[g] === DEAD || this.dalled[g]) continue; if (this.pos[g] > bp) { bp = this.pos[g]; best = i; } }
      return best;
    }
    assertConsistent() {
      const alive = [0, 0]; let occ = 0;
      for (let g = 0; g < this.pos.length; g++) {
        if (this.pos[g] === DEAD) continue;
        const p = g < this.n ? 0 : 1; alive[p]++;
        if (this.board[this.track.cellOf(p, this.pos[g])] !== g + 1) throw new Error('piece not on its cell');
        if (!this.dalled[g] && this.pos[g] >= this.track.L) throw new Error('undalled outside home');
      }
      for (let c = 0; c < this.board.length; c++) if (this.board[c] !== 0) occ++;
      if (alive[0] !== this.alive[0] || alive[1] !== this.alive[1]) throw new Error('alive count');
      if (occ !== alive[0] + alive[1]) throw new Error('extra pieces');
    }
  }

  // ── Moves ──
  // {k: 'pass'|'single'|'two'|'sum', p1, s1, t1, p2, s2, t2}; t = лунка цели выстрела или -1.
  const Move = {
    pass: () => ({ k: 'pass', p1: -1, s1: 0, t1: -1, p2: -1, s2: 0, t2: -1 }),
    single: (p, d, t) => ({ k: 'single', p1: p, s1: d, t1: t, p2: -1, s2: 0, t2: -1 }),
    two: (a, b) => ({ k: 'two', p1: a.piece, s1: a.die, t1: a.target, p2: b.piece, s2: b.die, t2: b.target }),
    sum: (p, a, b) => ({ k: 'sum', p1: p, s1: a, t1: -1, p2: p, s2: b, t2: -1 }),
  };

  // ── DaldosRules ──
  class DaldosRules {
    constructor(cfg) { this.cfg = cfg; this._scratch = null; }
    stats(s, p, i) { return this.cfg.Units[s.kindOf(p, i)]; }
    shotMinDie(st) { return this.cfg.Storm ? Math.max(st.ShotMinDie, this.cfg.StormShotMinDie) : st.ShotMinDie; }

    canMove(s, p, i, die, hasDal, hasTwo) {
      if (!s.isAlive(p, i)) return false;
      const st = this.stats(s, p, i);
      if (!s.isDalled(p, i)) {
        if (!(hasDal || (hasTwo && st.EasyActivation))) return false;
        if (this.cfg.DalOnlySternmost && s.sternmostUndalled(p) !== i) return false;
      }
      const steps = die + st.StepBonus, tr = s.track;
      let t = s.position(p, i), cell = -1;
      for (let k = 0; k < steps; k++) {
        t = tr.next(t); cell = tr.cellOf(p, t);
        const o = s.occupant(cell);
        if (o) {
          if (o[0] === p) return false;
          if (k < steps - 1 && this.stats(s, o[0], o[1]).BlocksJumps) return false;
        }
      }
      const o2 = s.occupant(cell);
      if (o2 && o2[0] !== p && this.isGuarded(s, cell, o2[0])) return false;
      return true;
    }
    isGuarded(s, cell, owner) {
      const tr = s.track, [row, x] = tr.describe(cell);
      if (this._hasGuard(s, tr.cellAt(row, x - 1), owner, false) || this._hasGuard(s, tr.cellAt(row, x + 1), owner, false)) return true;
      const [a, b] = tr.across(cell);
      return this._hasGuard(s, a, owner, true) || this._hasGuard(s, b, owner, true);
    }
    _hasGuard(s, cell, owner, across) {
      if (cell < 0) return false;
      const o = s.occupant(cell); if (!o || o[0] !== owner) return false;
      const st = this.stats(s, o[0], o[1]);
      return across ? st.GuardsAcross : st.Guards;
    }
    shotTargets(s, p, i, die) {
      const out = [];
      if (!s.isAlive(p, i)) return out;
      const st = this.stats(s, p, i);
      if (!st.CanShoot || die < this.shotMinDie(st)) return out;
      if (!s.isDalled(p, i) && !st.ShootsUndalled) return out;
      const tr = s.track, [row, x] = tr.describe(s.cellOfPiece(p, i)), dxMax = st.ShotSpread ? 1 : 0;
      for (let r = row - 1; r <= row + 1; r += 2) {
        if (r < 0 || r > 2) continue;
        for (let dx = -dxMax; dx <= dxMax; dx++) {
          const cell = tr.cellAt(r, x + dx);
          if (this._shootable(s, cell, p)) out.push(cell);
        }
      }
      return out;
    }
    _shootable(s, cell, shooter) {
      if (cell < 0) return false; const o = s.occupant(cell);
      if (!o || o[0] === shooter) return false;
      return !this.isGuarded(s, cell, o[0]);
    }
    collectParts(s, p, die) {
      const parts = [];
      for (let i = 0; i < s.n; i++) {
        if (this.canMove(s, p, i, die, die === 1, die === 2)) parts.push({ piece: i, die, target: -1 });
        for (const t of this.shotTargets(s, p, i, die)) parts.push({ piece: i, die, target: t });
      }
      return parts;
    }
    generateMoves(s, d1, d2) {
      const list = [], p = s.toMove, n = s.n, cfg = this.cfg;
      if (!this._scratch || this._scratch.n !== n || this._scratch.track.L !== s.track.L) this._scratch = s.clone();
      this._addTwo(s, p, d1, d2, list);
      if (d1 !== d2) this._addTwo(s, p, d2, d1, list);
      if (cfg.AllowSum && !(cfg.Storm && cfg.StormNoSum)) {
        const hasDal = d1 === 1 || d2 === 1, hasTwo = d1 === 2 || d2 === 2;
        for (let i = 0; i < n; i++) {
          if (this.canMove(s, p, i, d1 + d2, hasDal, hasTwo)) {
            // При взятии в промежуточной лунке порядок кубов важен. Неактивная фишка сначала активируется,
            // поэтому первым идёт куб активации (дал, у EasyActivation ещё и 2).
            const ord = cfg.CaptureOnIntermediate && !s.isDalled(p, i), ea = this.stats(s, p, i).EasyActivation;
            const act = (d) => d === 1 || (d === 2 && ea);
            if (!ord || act(d1)) list.push(Move.sum(i, d1, d2));
            if (cfg.CaptureOnIntermediate && d1 !== d2 && (!ord || act(d2))) list.push(Move.sum(i, d2, d1));
          }
        }
      }
      const bothUsable = list.length > 0;
      if (bothUsable && cfg.MustUseBothDice) return list;
      const start = list.length;
      for (const part of this.collectParts(s, p, d1)) list.push(Move.single(part.piece, part.die, part.target));
      if (d2 !== d1) for (const part of this.collectParts(s, p, d2)) list.push(Move.single(part.piece, part.die, part.target));
      if (!bothUsable && cfg.MustUseLargerIfOnlyOne && d1 !== d2 && list.length > start) {
        const larger = Math.max(d1, d2);
        if (list.some((m, k) => k >= start && m.s1 === larger)) {
          for (let k = list.length - 1; k >= 0; k--) if (list[k].k === 'single' && list[k].s1 !== larger) list.splice(k, 1);
        }
      }
      if (list.length === 0) list.push(Move.pass());
      return list;
    }
    _addTwo(s, p, first, second, list) {
      const sc = this._scratch;
      const firsts = this.collectParts(s, p, first);
      for (const a of firsts) {
        sc.copyFrom(s);
        this._applyPart(sc, p, a, 0, null);
        for (const b of this.collectParts(sc, p, second)) {
          if (b.piece === a.piece) continue;
          list.push(Move.two(a, b));
        }
      }
    }
    // events (необязательно): массив, куда пишутся события для журнала и саги.
    apply(s, m, events) {
      const p = s.toMove, out = { captures: 0, wounds: 0, activations: 0, shots: 0 };
      const acc = (o) => { out.captures += o.captures; out.wounds += o.wounds; out.activations += o.activations; out.shots += o.shots; };
      if (m.k === 'single') acc(this._applyPart(s, p, { piece: m.p1, die: m.s1, target: m.t1 }, 0, events));
      else if (m.k === 'two') {
        acc(this._applyPart(s, p, { piece: m.p1, die: m.s1, target: m.t1 }, 0, events));
        acc(this._applyPart(s, p, { piece: m.p2, die: m.s2, target: m.t2 }, 0, events));
      } else if (m.k === 'sum') {
        const mid = this.cfg.CaptureOnIntermediate ? m.s1 : 0;
        acc(this._applyPart(s, p, { piece: m.p1, die: m.s1 + m.s2, target: -1 }, mid, events));
      }
      return out;
    }
    _applyPart(s, p, part, intermediateDie, events) {
      const out = { captures: 0, wounds: 0, activations: 0, shots: 0 }, enemy = 1 - p;
      if (part.target >= 0) {
        const o = s.occupant(part.target);
        if (!o || o[0] !== enemy) throw new Error('bad shot');
        this._hit(s, enemy, o[1], out, events, { by: part.piece, how: 'shot' });
        out.shots++;
        return out;
      }
      const tr = s.track, i = part.piece, bonus = this.stats(s, p, i).StepBonus;
      const from = s.cellOfPiece(p, i);
      if (!s.isDalled(p, i)) { s.dalled[s.gi(p, i)] = 1; out.activations++; if (events) events.push({ t: 'activate', p, i }); }
      const t = s.position(p, i), steps = part.die + bonus;
      if (intermediateDie > 0 && intermediateDie < part.die) {
        const mid = tr.advance(t, intermediateDie + bonus), mc = tr.cellOf(p, mid), o = s.occupant(mc);
        if (o && o[0] === enemy && !this.isGuarded(s, mc, enemy)) this._hit(s, enemy, o[1], out, events, { by: i, how: 'move' });
      }
      const dest = tr.advance(t, steps), dc = tr.cellOf(p, dest), o = s.occupant(dc);
      if (o) {
        if (o[0] === p) throw new Error('own cell');
        this._hit(s, enemy, o[1], out, events, { by: i, how: 'move' });
      }
      s.moveTo(p, i, dest);
      if (events) events.push({ t: 'move', p, i, from, to: dc, steps });
      return out;
    }
    _hit(s, vo, v, out, events, src) {
      const cell = s.cellOfPiece(vo, v);
      if (s.livesOf(vo, v) > 1 && s.tryWoundAndRetreat(vo, v)) {
        out.wounds++;
        if (events) events.push({ t: 'wound', p: 1 - vo, by: src.by, how: src.how, victim: v, vo, cell });
        return;
      }
      s.remove(vo, v); out.captures++;
      if (events) events.push({ t: 'kill', p: 1 - vo, by: src.by, how: src.how, victim: v, vo, cell });
    }
    // Шторм: после дубля 2+2/3+3/4+4 активные фишки среднего ряда сдвигаются к корме; у кормы смывает.
    applyEnvironment(s, d1, d2, events) {
      const cfg = this.cfg; let lost = 0, shifted = 0;
      if (!cfg.Storm || d1 !== d2 || d1 === 1) return { shifted, lost };
      const tr = s.track, k = Math.max(1, cfg.StormShift);
      for (let x = 0; x <= tr.L; x++) {
        const cell = tr.mid(x), o = s.occupant(cell);
        if (!o || !s.isDalled(o[0], o[1])) continue;
        const to = x - k;
        if (to < 0) {
          if (!cfg.StormOverboard) continue;
          const wounded = s.livesOf(o[0], o[1]) > 1 && s.tryWoundAndRetreat(o[0], o[1]);
          if (!wounded) s.remove(o[0], o[1]);
          lost++;
          if (events) events.push({ t: wounded ? 'wave-wound' : 'wave-kill', vo: o[0], victim: o[1], cell });
          continue;
        }
        let dest = x;
        for (let y = x - 1; y >= to; y--) { if (s.occupant(tr.mid(y))) break; dest = y; }
        if (dest === x) continue;
        s.moveTo(o[0], o[1], tr.L + dest);
        shifted++;
        if (events) events.push({ t: 'wave-shift', vo: o[0], victim: o[1], from: cell, to: tr.mid(dest) });
      }
      return { shifted, lost };
    }
    winner(s) {
      const th = this.cfg.LoseAtOnePiece ? 1 : 0, a = s.alive[0], b = s.alive[1];
      const aL = a <= th, bL = b <= th;
      if (aL && bL) { if (a === b) return null; return a < b ? 1 : 0; }
      if (aL) return 1; if (bL) return 0; return null;
    }
    grantsExtraThrow(d1, d2) { return this.cfg.ExtraThrowOnDoubleDal && d1 === 1 && d2 === 1; }
  }

  // ── PCG32 (как в C#, на BigInt: нужен только для бросков, скорость не важна) ──
  const M64 = (1n << 64n) - 1n;
  class Pcg32 {
    constructor(seed, stream) {
      seed = BigInt.asUintN(64, BigInt(seed)); stream = stream === undefined ? 0xda3e39cb94b95bdbn : BigInt.asUintN(64, BigInt(stream));
      this.state = 0n; this.inc = ((stream << 1n) | 1n) & M64;
      this.nextUInt(); this.state = (this.state + seed) & M64; this.nextUInt();
    }
    nextUInt() {
      const old = this.state;
      this.state = (old * 6364136223846793005n + this.inc) & M64;
      const xs = Number((((old >> 18n) ^ old) >> 27n) & 0xffffffffn) >>> 0;
      const rot = Number(old >> 59n);
      return ((xs >>> rot) | (xs << ((-rot) & 31))) >>> 0;
    }
    nextInt(bound) {
      if (bound <= 1) return 0;
      const b = bound >>> 0, threshold = ((0x100000000 - b) % b) >>> 0;
      for (;;) { const r = this.nextUInt(); if (r >= threshold) return r % b; }
    }
  }
  // Быстрый генератор для ботов и массовых прогонов (mulberry32).
  function fastRng(seed) {
    let a = seed >>> 0;
    const next = () => { a = (a + 0x6D2B79F5) >>> 0; let t = a; t = Math.imul(t ^ (t >>> 15), t | 1); t ^= t + Math.imul(t ^ (t >>> 7), t | 61); return ((t ^ (t >>> 14)) >>> 0); };
    return { nextUInt: next, nextInt: (b) => b <= 1 ? 0 : next() % b };
  }
  const FairDice = (rng) => ({ rollDie: () => 1 + rng.nextInt(4), roll() { return [this.rollDie(), this.rollDie()]; } });

  // Разбор отряда: "harald,berserker*2,archer,size:12,luck:2" (как Squad.Parse).
  function parseSquad(spec) {
    const kinds = []; let size = 0, luck = 0;
    for (let part of (spec || '').split(',').map((x) => x.trim()).filter(Boolean)) {
      if (part === 'warriors') continue;
      if (part.startsWith('size:')) { size = +part.slice(5); continue; }
      if (part.startsWith('luck:')) { luck = +part.slice(5); continue; }
      let count = 1; const star = part.indexOf('*');
      if (star >= 0) { count = +part.slice(star + 1); part = part.slice(0, star); }
      const name = Object.keys(KIND).find((k) => k.toLowerCase() === part.toLowerCase());
      if (name === undefined) throw new Error('unknown kind ' + part);
      for (let k = 0; k < count; k++) kinds.push(KIND[name]);
    }
    return { kinds, size, luck };
  }

  G.Daldos = { KIND, defaultConfig, defaultUnits, pieces, Track, BattleState, DaldosRules, Move, Pcg32, fastRng, FairDice, parseSquad, DEAD };
})(typeof window !== 'undefined' ? window : globalThis);
