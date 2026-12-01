// Harfagri — порт ИИ (Harfagri.Combat.Ai): карта угроз, оценка позиции, боты Heuristic/Greedy/Noisy, советник перебросов, таблица шансов.
(function (G) {
  'use strict';
  const D = G.Daldos;

  // ── ThreatMap ──
  const SingleMask = new Uint16Array(9), SumMask = new Uint16Array(9); let DalMask = 0;
  for (let a = 1; a <= 4; a++) for (let b = 1; b <= 4; b++) {
    const bit = 1 << ((a - 1) * 4 + (b - 1));
    SingleMask[a] |= bit; SingleMask[b] |= bit; SumMask[a + b] |= bit; if (a === 1 || b === 1) DalMask |= bit;
  }
  function shotMask(minDie) { let m = 0; for (let a = 1; a <= 4; a++) for (let b = 1; b <= 4; b++) if (a >= minDie || b >= minDie) m |= 1 << ((a - 1) * 4 + (b - 1)); return m; }
  const POP = new Uint8Array(1 << 16); for (let i = 1; i < POP.length; i++) POP[i] = POP[i >> 1] + (i & 1);

  function buildThreats(s, attacker, map, rules) {
    map.fill(0);
    const tr = s.track;
    for (let i = 0; i < s.n; i++) {
      if (!s.isAlive(attacker, i)) continue;
      const st = rules.stats(s, attacker, i), dalled = s.isDalled(attacker, i), bonus = st.StepBonus;
      let t = s.position(attacker, i);
      const maxSteps = (dalled ? 8 : 5) + bonus;
      for (let d = 1; d <= maxSteps; d++) {
        t = tr.next(t);
        const cell = tr.cellOf(attacker, t), o = s.occupant(cell);
        let blocked = false;
        if (o) { if (o[0] === attacker) break; blocked = rules.stats(s, o[0], o[1]).BlocksJumps; }
        const v = d - bonus;
        if (v < 1) { if (blocked) break; continue; }
        let m;
        if (dalled) m = (v <= 4 ? SingleMask[v] : 0) | (v <= 8 ? SumMask[v] : 0);
        else m = v === 1 ? DalMask : (v <= 8 ? SumMask[v] & DalMask : 0);
        map[cell] |= m;
        if (blocked) break;
      }
      if (st.CanShoot && (dalled || st.ShootsUndalled)) {
        const shot = shotMask(rules.shotMinDie(st));
        const [row, x] = tr.describe(s.cellOfPiece(attacker, i)), spread = st.ShotSpread ? 1 : 0;
        for (let r = row - 1; r <= row + 1; r += 2) for (let dx = -spread; dx <= spread; dx++) {
          const c = r < 0 || r > 2 ? -1 : tr.cellAt(r, x + dx);
          if (c >= 0) map[c] |= shot;
        }
      }
    }
  }

  const DefaultWeights = { Material: 5, Active: 3, Danger: 7, Attack: 1.5 };

  class Evaluator {
    constructor(w) { this.w = Object.assign({}, DefaultWeights, w || {}); this.mine = null; this.theirs = null; }
    evaluate(s, me, rules) {
      const them = 1 - me, w = this.w;
      if (s.alive[them] === 0) return 10000;
      if (s.alive[me] === 0) return -10000;
      if (!this.mine || this.mine.length !== s.track.CellCount) { this.mine = new Uint16Array(s.track.CellCount); this.theirs = new Uint16Array(s.track.CellCount); }
      buildThreats(s, me, this.mine, rules); buildThreats(s, them, this.theirs, rules);
      let myL = 0, thL = 0, myA = 0, thA = 0, danger = 0, attack = 0;
      for (let i = 0; i < s.n; i++) {
        if (s.isAlive(me, i)) {
          myL += s.livesOf(me, i); if (s.isDalled(me, i)) myA++;
          const c = s.cellOfPiece(me, i); if (!rules.isGuarded(s, c, me)) danger += POP[this.theirs[c]];
        }
        if (s.isAlive(them, i)) {
          thL += s.livesOf(them, i); if (s.isDalled(them, i)) thA++;
          const c = s.cellOfPiece(them, i); if (!rules.isGuarded(s, c, them)) attack += POP[this.mine[c]];
        }
      }
      return w.Material * (myL - thL) + w.Active * (myA - thA) - w.Danger * danger / 16 + w.Attack * attack / 16;
    }
  }

  // ── RerollAdvisor ── 'none' | 'first' | 'second' | 'both'
  class RerollAdvisor {
    constructor(evalr, threshold) { this.eval = evalr; this.threshold = threshold === undefined ? 4 : threshold; this.work = null; }
    bestValue(s, d1, d2, me, rules) {
      const moves = rules.generateMoves(s, d1, d2); let best = -Infinity;
      for (const m of moves) {
        if (!this.work) this.work = s.clone(); this.work.copyFrom(s);
        rules.apply(this.work, m); rules.applyEnvironment(this.work, d1, d2);
        const v = rules.winner(this.work) === me ? 1000 : this.eval.evaluate(this.work, me, rules);
        if (v > best) best = v;
      }
      return best;
    }
    choose(s, d1, d2, rules) {
      if (this.threshold >= 99) return 'none';
      const me = s.toMove, luck = s.luck[me], cfg = rules.cfg, val = new Float64Array(16), I = (a, b) => (a - 1) * 4 + (b - 1);
      for (let a = 1; a <= 4; a++) for (let b = 1; b <= 4; b++) val[I(a, b)] = this.bestValue(s, a, b, me, rules);
      const now = val[I(d1, d2)]; let both = 0, first = 0, second = 0;
      for (let f = 1; f <= 4; f++) { first += val[I(f, d2)]; second += val[I(d1, f)]; for (let g = 1; g <= 4; g++) both += val[I(f, g)]; }
      const gB = (both / 16 - now) / cfg.RerollBothCost, gF = (first / 4 - now) / cfg.RerollOneCost, gS = (second / 4 - now) / cfg.RerollOneCost;
      const th = this.threshold / Math.sqrt(Math.max(1, luck));
      let choice = 'none', best = th;
      if (luck >= cfg.RerollOneCost && gF > best) { best = gF; choice = 'first'; }
      if (luck >= cfg.RerollOneCost && gS > best) { best = gS; choice = 'second'; }
      if (luck >= cfg.RerollBothCost && gB > best) choice = 'both';
      return { choice, gain: { first: gF, second: gS, both: gB }, threshold: th };
    }
  }

  class HeuristicAgent {
    constructor(rng, weights, rerollThreshold) { this.rng = rng; this.eval = new Evaluator(weights); this.reroll = new RerollAdvisor(this.eval, rerollThreshold); this.work = null; this.name = 'Heuristic'; }
    chooseReroll(s, d1, d2, rules) { return this.reroll.choose(s, d1, d2, rules).choice; }
    chooseMove(s, d1, d2, moves, rules) {
      const me = s.toMove; let best = -1, ties = 0, bestScore = -Infinity;
      for (let k = 0; k < moves.length; k++) {
        if (!this.work) this.work = s.clone(); this.work.copyFrom(s);
        rules.apply(this.work, moves[k]); rules.applyEnvironment(this.work, d1, d2);
        const sc = this.eval.evaluate(this.work, me, rules);
        if (sc > bestScore + 1e-9) { bestScore = sc; best = k; ties = 1; }
        else if (sc > bestScore - 1e-9 && this.rng.nextInt(++ties) === 0) best = k;
      }
      return best;
    }
  }

  class GreedyAgent {
    constructor(rng) { this.rng = rng; this.work = null; this.name = 'Greedy'; }
    chooseReroll(s, d1, d2, rules) { const m = rules.generateMoves(s, d1, d2); return m.length === 1 && m[0].k === 'pass' ? 'both' : 'none'; }
    chooseMove(s, d1, d2, moves, rules) {
      const me = s.toMove; let best = -1, bestScore = -Infinity, ties = 0;
      for (let k = 0; k < moves.length; k++) {
        if (!this.work) this.work = s.clone(); this.work.copyFrom(s);
        const o = rules.apply(this.work, moves[k]);
        let lead = 0;
        for (let i = 0; i < this.work.n; i++) if (this.work.isAlive(me, i) && this.work.isDalled(me, i) && this.work.position(me, i) > lead) lead = this.work.position(me, i);
        const sc = (o.captures + o.wounds) * 1000 + o.activations * 100 + lead;
        if (sc > bestScore) { bestScore = sc; best = k; ties = 1; }
        else if (sc === bestScore && this.rng.nextInt(++ties) === 0) best = k;
      }
      return best;
    }
  }

  class RandomAgent {
    constructor(rng) { this.rng = rng; this.name = 'Random'; }
    chooseReroll() { return 'none'; }
    chooseMove(s, d1, d2, moves) { return this.rng.nextInt(moves.length); }
  }

  class NoisyAgent {
    constructor(inner, rng, noise) { this.inner = inner; this.rng = rng; this.noise = noise; this.name = inner.name + '~' + noise; }
    chooseReroll(s, d1, d2, rules) { return this.inner.chooseReroll(s, d1, d2, rules); }
    chooseMove(s, d1, d2, moves, rules) {
      if (this.rng.nextInt(100) < this.noise) return this.rng.nextInt(moves.length);
      return this.inner.chooseMove(s, d1, d2, moves, rules);
    }
  }

  // ── WinTable: шанс по числу фишек (свои, чужие). Таблицы вшиты в tables.js. ──
  class WinTable {
    constructor(max) { this.max = max; this.wins = []; this.games = []; for (let a = 0; a <= max; a++) { this.wins.push(new Array(max + 1).fill(0)); this.games.push(new Array(max + 1).fill(0)); } }
    add(mine, theirs, won) { this.games[mine][theirs]++; if (won) this.wins[mine][theirs]++; }
    estimate(mine, theirs) {
      const max = this.max;
      if (mine > max || theirs > max) return 0.5;
      if (this.games[mine][theirs] >= 30) return (this.wins[mine][theirs] + 0.5) / (this.games[mine][theirs] + 1);
      const d = mine - theirs; let w = 0, g = 0;
      for (let a = 0; a <= max; a++) { const b = a - d; if (b < 0 || b > max) continue; w += this.wins[a][b]; g += this.games[a][b]; }
      if (g >= 30) return (w + 0.5) / (g + 1);
      return d > 0 ? 0.9 : d < 0 ? 0.1 : 0.5;
    }
    toPercent() { const t = []; for (let a = 0; a <= this.max; a++) { const r = []; for (let b = 0; b <= this.max; b++) r.push(Math.round(this.estimate(a, b) * 1000) / 10); t.push(r); } return t; }
  }
  // Таблица из процентов (вшитые данные).
  function tableFromPercent(arr) { return { max: arr.length - 1, estimate(a, b) { if (a > this.max || b > this.max) return 0.5; return arr[a][b] / 100; } }; }

  G.DaldosAi = { buildThreats, Evaluator, RerollAdvisor, HeuristicAgent, GreedyAgent, RandomAgent, NoisyAgent, WinTable, tableFromPercent, DefaultWeights };
})(typeof window !== 'undefined' ? window : globalThis);
