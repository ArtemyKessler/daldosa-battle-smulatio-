// Безголовый цикл партии (как BattleRunner): для проверки порта и сборки таблицы шансов.
(function (G) {
  'use strict';
  const D = G.Daldos;
  function play(cfg, agentA, agentB, dice, first, squadA, squadB, observer) {
    const rules = new D.DaldosRules(cfg);
    const s = D.BattleState.initial(cfg, first, squadA, squadB);
    const r = { winner: null, throws: 0, first, piecesLeft: [0, 0], rerolls: [0, 0], captures: [0, 0], wounds: [0, 0], stormLost: 0 };
    for (;;) {
      const w = rules.winner(s);
      if (w !== null) { r.winner = w; break; }
      if (r.throws >= cfg.MaxThrows) break;
      const p = s.toMove, agent = p === 0 ? agentA : agentB;
      let [d1, d2] = dice.roll(); r.throws++;
      if (s.luck[p] >= Math.min(cfg.RerollOneCost, cfg.RerollBothCost)) {
        const c = agent.chooseReroll(s, d1, d2, rules);
        const cost = c === 'both' ? cfg.RerollBothCost : cfg.RerollOneCost;
        if (c !== 'none' && cost <= s.luck[p]) {
          if (c === 'first') d1 = dice.rollDie(); else if (c === 'second') d2 = dice.rollDie(); else [d1, d2] = dice.roll();
          s.luck[p] -= cost; r.rerolls[p]++;
        }
      }
      const moves = rules.generateMoves(s, d1, d2);
      const k = moves.length > 1 ? agent.chooseMove(s, d1, d2, moves, rules) : 0;
      const before = observer ? s.clone() : null;
      const o = rules.apply(s, moves[k]);
      const env = rules.applyEnvironment(s, d1, d2);
      r.captures[p] += o.captures; r.wounds[p] += o.wounds; r.stormLost += env.lost;
      if (observer) observer(before, d1, d2, moves[k], o, s);
      if (!rules.grantsExtraThrow(d1, d2)) s.toMove = 1 - p;
    }
    r.piecesLeft = [s.alive[0], s.alive[1]];
    return r;
  }
  G.DaldosRunner = { play };
})(typeof window !== 'undefined' ? window : globalThis);
