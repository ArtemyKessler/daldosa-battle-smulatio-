// node tools/test.js — правила из RulesTests/ModifierTests + замеры ИИ против замеров C#-сима.
const path = require('path');
for (const f of ['engine.js', 'ai.js', 'runner.js']) require(path.join(__dirname, '..', 'src', f));
const D = globalThis.Daldos, A = globalThis.DaldosAi, R = globalThis.DaldosRunner;
const L = 16, Home = (x) => L - 1 - x, Mid = (x) => L + x, EnemyRow = (x) => 3 * L - x;
let fails = 0;
const ok = (c, msg) => { if (!c) { fails++; console.log('FAIL', msg); } };
const rules = (tw) => { const c = D.defaultConfig(); if (tw) tw(c); return new D.DaldosRules(c); };

// T01–T10
{ const s = D.BattleState.initial(D.defaultConfig()); ok(s.alive[0] === 16 && s.alive[1] === 16, 'T01'); s.assertConsistent(); }
{ const r = rules(), s = D.BattleState.initial(r.cfg); const m = r.generateMoves(s, 2, 3); ok(m.length === 1 && m[0].k === 'pass', 'T02'); }
{ const r = rules(), s = D.BattleState.initial(r.cfg); const m = r.generateMoves(s, 1, 3);
  ok(m.length === 1 && m[0].k === 'sum' && m[0].p1 === 0, 'T03'); r.apply(s, m[0]); ok(s.isDalled(0, 0) && s.cellOfPiece(0, 0) === s.track.mid(3), 'T03 apply'); }
{ const r = rules(), s = D.BattleState.initial(r.cfg); const m = r.generateMoves(s, 1, 1);
  ok(m.some((x) => x.k === 'two' && x.p1 === 0 && x.p2 === 1), 'T03b'); ok(m.every((x) => x.p1 === 0), 'T03b first'); }
{ const fr = rules(), st = rules((c) => { c.DalOnlySternmost = true; }); const s = D.BattleState.empty(fr.cfg);
  s.place(0, 0, Home(0), false); s.place(0, 5, Home(5), false); s.place(1, 0, Home(15), false);
  ok(fr.canMove(s, 0, 5, 1, true), 'T03c a'); ok(!st.canMove(s, 0, 5, 1, true), 'T03c b'); ok(st.canMove(s, 0, 0, 1, true), 'T03c c'); ok(!fr.canMove(s, 0, 5, 2, false), 'T03c d'); }
{ const r = rules(), s = D.BattleState.empty(r.cfg); s.place(0, 0, Mid(0), true); s.place(0, 1, Mid(2), true); s.place(1, 0, Home(15), false);
  ok(r.canMove(s, 0, 0, 1, false) && !r.canMove(s, 0, 0, 2, false) && !r.canMove(s, 0, 0, 3, false), 'T04'); }
{ const r = rules(), s = D.BattleState.empty(r.cfg); s.place(0, 0, Mid(0), true); s.place(1, 0, Mid(1), true); s.place(1, 1, Home(15), false);
  const o = r.apply(s, D.Move.single(0, 2, -1)); ok(o.captures === 0 && s.isAlive(1, 0) && s.cellOfPiece(0, 0) === s.track.mid(2), 'T05'); }
{ const r = rules((c) => { c.CaptureOnIntermediate = false; }), s = D.BattleState.empty(r.cfg); s.place(0, 0, Mid(0), true); s.place(1, 0, Mid(1), true); s.place(1, 1, Mid(4), true);
  const o = r.apply(s, D.Move.sum(0, 1, 3)); ok(o.captures === 1 && !s.isAlive(1, 1) && s.isAlive(1, 0), 'T06'); }
{ const r = rules((c) => { c.CaptureOnIntermediate = true; }), s = D.BattleState.empty(r.cfg); s.place(0, 0, Mid(0), true); s.place(1, 0, Mid(1), true); s.place(1, 1, Mid(4), true); s.place(1, 2, Home(15), false);
  ok(r.generateMoves(s, 1, 3).filter((m) => m.k === 'sum').length === 2, 'T06b'); ok(r.apply(s, D.Move.sum(0, 1, 3)).captures === 2, 'T06b apply'); }
{ const r = rules(), s = D.BattleState.empty(r.cfg); s.place(0, 0, EnemyRow(15), true); s.place(1, 0, Home(13), false);
  ok(r.apply(s, D.Move.single(0, 2, -1)).captures === 1 && s.alive[1] === 0, 'T06c'); }
{ const t = new D.Track(L);
  ok(t.cellOf(0, t.next(Home(0))) === t.mid(0) && t.cellOf(0, t.next(Mid(16))) === t.rowB(15) && t.cellOf(0, t.next(EnemyRow(0))) === t.mid(0), 'T07 A');
  ok(t.cellOf(1, Home(3)) === t.rowB(3) && t.cellOf(1, EnemyRow(3)) === t.rowA(3), 'T07 B'); }
{ const r = rules(), s = D.BattleState.empty(r.cfg); s.place(0, 0, Mid(0), true); s.place(0, 1, Mid(10), true); s.place(1, 0, Home(15), false);
  const m = r.generateMoves(s, 2, 3); ok(!m.some((x) => x.k === 'single') && m.some((x) => x.k === 'two') && m.some((x) => x.k === 'sum'), 'T08'); }
{ const r = rules((c) => { c.AllowSum = false; }), s = D.BattleState.initial(r.cfg); const m = r.generateMoves(s, 1, 2); ok(m.length === 1 && m[0].k === 'single' && m[0].s1 === 1, 'T08b'); }
{ const r = rules(), s = D.BattleState.empty(r.cfg); s.place(0, 0, Mid(0), true); s.place(1, 0, Mid(2), true); r.apply(s, D.Move.sum(0, 1, 1)); ok(r.winner(s) === 0, 'T10'); }
// Модификаторы: старт активными за одной фишкой, Харальд ранен и отступает, щитоносец, берсерк, лучник.
{ const cfg = D.defaultConfig(); const s = D.BattleState.initial(cfg, 0, D.parseSquad('harald,berserker*2,shieldbearer,archer'));
  const k = [0, 1, 2, 3, 4].map((i) => s.kindOf(0, i));
  ok(JSON.stringify(k) === JSON.stringify([3, 5, 2, 2, 4]), 'squad layout ' + k); ok(s.isDalled(0, 1) && !s.isDalled(0, 0), 'ready dalled'); }
{ const r = rules(), s = D.BattleState.empty(r.cfg); s.place(0, 0, Mid(0), true); s.place(1, 0, Mid(2), true, D.KIND.Harald, 2); s.place(1, 1, Home(15), false);
  const o = r.apply(s, D.Move.single(0, 2, -1)); ok(o.wounds === 1 && s.isAlive(1, 0) && !s.isDalled(1, 0) && s.cellOfPiece(1, 0) === s.track.rowB(14), 'Harald wound'); }
{ const r = rules(), s = D.BattleState.empty(r.cfg); s.place(0, 0, Mid(0), true); s.place(1, 0, Mid(2), true); s.place(1, 1, Mid(3), true, D.KIND.Shieldbearer, 2);
  ok(!r.canMove(s, 0, 0, 2, false), 'shield guards neighbour'); }
{ const r = rules(), s = D.BattleState.empty(r.cfg); s.place(0, 0, Mid(0), true, D.KIND.Berserker); s.place(1, 0, Mid(4), true); s.place(1, 1, Home(15), false);
  ok(r.apply(s, D.Move.single(0, 3, -1)).captures === 1, 'berserker +1'); }
{ const r = rules(), s = D.BattleState.empty(r.cfg); s.place(0, 0, Mid(5), true, D.KIND.Archer); s.place(1, 0, Home(6), false); s.place(1, 1, Home(15), false);
  ok(r.shotTargets(s, 0, 0, 1).includes(s.track.rowB(6)), 'archer diagonal / any die (v0.4)');
  const st = rules((c) => { c.Storm = true; }); ok(st.shotTargets(s, 0, 0, 3).length === 0 && st.shotTargets(s, 0, 0, 4).length === 1, 'storm arrows need 4'); }
{ const r = rules((c) => { c.Storm = true; }), s = D.BattleState.empty(r.cfg); s.place(0, 0, Mid(0), true); s.place(0, 1, Mid(5), true); s.place(1, 0, Home(15), false);
  ok(!r.generateMoves(s, 2, 3).some((m) => m.k === 'sum'), 'storm no sum');
  const e = r.applyEnvironment(s, 2, 2); ok(e.lost === 1 && !s.isAlive(0, 0) && s.cellOfPiece(0, 1) === s.track.mid(4), 'storm wave'); }

// Случайные партии: инварианты.
{ const cfg = D.defaultConfig(); cfg.Storm = true; const rng = D.fastRng(5);
  for (let g = 0; g < 200; g++) {
    R.play(cfg, new A.RandomAgent(rng), new A.RandomAgent(rng), D.FairDice(rng), g % 2, D.parseSquad('harald,berserker*2,shieldbearer,archer,luck:2'), D.parseSquad('veteran*3,archer*2'),
      (b, d1, d2, m, o, s) => s.assertConsistent());
  } }

// PCG32 совпадает с C#: тот же сид даёт те же броски (проверка на известной последовательности невозможна без .NET, поэтому проверяем только диапазон и детерминизм).
{ const a = new D.Pcg32(42n), b = new D.Pcg32(42n); let same = true; for (let i = 0; i < 100; i++) { const x = a.nextInt(4); if (x !== b.nextInt(4) || x < 0 || x > 3) same = false; } ok(same, 'pcg determinism'); }

// v0.4: взятие в промежуточной лунке по умолчанию; неактивная фишка в сумме сначала тратит дал.
{ const r = rules(), s = D.BattleState.initial(r.cfg); const m = r.generateMoves(s, 1, 3);
  ok(r.cfg.CaptureOnIntermediate && m.length === 1 && m[0].s1 === 1 && m[0].s2 === 3, 'T06d dal first'); }
{ const r = rules(), s = D.BattleState.empty(r.cfg); s.place(0, 0, Mid(0), true); s.place(1, 0, Mid(3), true); s.place(1, 1, Mid(5), true); s.place(1, 2, Home(15), false);
  const m = r.generateMoves(s, 2, 3).filter((x) => x.k === 'sum'); ok(m.length === 2, 'T06e both orders');
  const a = s.clone(); ok(r.apply(a, D.Move.sum(0, 3, 2)).captures === 2, 'T06e 3 then 2 takes both');
  const b = s.clone(); ok(r.apply(b, D.Move.sum(0, 2, 3)).captures === 1, 'T06e 2 then 3 takes final only'); }

console.log(fails ? `${fails} FAILED` : 'rule tests OK');

// Замеры ИИ (сравнение с C#: heuristic vs random 99.8%, vs greedy ~71–72%, heuristic vs heuristic~10 ~61%, отряд «Харальд, 2 берсерка, щитоносец, лучник» против 16 воинов 71%).
function match(label, mkA, mkB, games, sqA, sqB, tweak) {
  const cfg = D.defaultConfig(); if (tweak) tweak(cfg);
  let wa = 0, n = 0; const lens = []; const t0 = Date.now();
  for (let g = 0; g < games; g++) {
    const rng = D.fastRng(1000 + g * 7919);
    const r = R.play(cfg, mkA(rng), mkB(rng), D.FairDice(rng), g % 2, sqA && D.parseSquad(sqA), sqB && D.parseSquad(sqB));
    if (r.winner === null) continue; n++; if (r.winner === 0) wa++; lens.push(r.throws);
  }
  lens.sort((a, b) => a - b);
  console.log(`${label}: A ${(wa * 100 / n).toFixed(1)}% (${n} партий), медиана ${lens[lens.length >> 1]} бросков, ${((Date.now() - t0) / games).toFixed(1)} мс/партия`);
}
if (process.argv[2] !== 'quick') {
  const N = +(process.argv[2] || 1000);
  const H = (rng) => new A.HeuristicAgent(rng), Gr = (rng) => new A.GreedyAgent(rng), Rn = (rng) => new A.RandomAgent(rng);
  match('heuristic vs random', H, Rn, Math.min(N, 400));
  match('heuristic vs greedy', H, Gr, N);
  match('heuristic vs heuristic~10', H, (rng) => new A.NoisyAgent(new A.HeuristicAgent(rng), rng, 10), N);
  match('squad H,2B,S,L vs warriors', H, H, N, 'harald,berserker*2,shieldbearer,archer');
  match('luck:1 vs none', H, H, N, 'luck:1');
}
process.exit(fails ? 1 : 0);
