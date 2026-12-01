// node tools/build-tables.js — таблица шансов «свои / чужие фишки» из 20 000 партий heuristic против себя (как Endgame/SagaLab).
const path = require('path'), fs = require('fs');
for (const f of ['engine.js', 'ai.js', 'runner.js']) require(path.join(__dirname, '..', 'src', f));
const D = globalThis.Daldos, A = globalThis.DaldosAi, R = globalThis.DaldosRunner;
const out = {};
for (const pieces of [16, 8]) {
  const cfg = D.defaultConfig(); cfg.PiecesPerPlayer = pieces === 16 ? 0 : pieces;
  const t = new A.WinTable(pieces);
  for (let g = 0; g < 20000; g++) {
    const rng = D.fastRng(777 + g * 104729);
    const seen = new Set([pieces * 100 + pieces]);
    const r = R.play(cfg, new A.HeuristicAgent(rng), new A.HeuristicAgent(rng), D.FairDice(rng), g % 2, null, null,
      (b, d1, d2, m, o, s) => seen.add(s.alive[0] * 100 + s.alive[1]));
    if (r.winner === null) continue;
    for (const k of seen) { const a = Math.floor(k / 100), b = k % 100; t.add(a, b, r.winner === 0); t.add(b, a, r.winner === 1); }
  }
  out[pieces] = t.toPercent();
  console.log(pieces, 'row', pieces, out[pieces][pieces].join(' '));
}
fs.writeFileSync(path.join(__dirname, '..', 'src', 'tables.js'),
  '// Сгенерировано tools/build-tables.js: [свои][чужие] → шанс победы, %. 20 000 партий heuristic против себя.\n' +
  'globalThis.DaldosTables = ' + JSON.stringify(out) + ';\n');
