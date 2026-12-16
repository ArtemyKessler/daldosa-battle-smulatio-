// Harfagri — экран боя: подготовка отрядов, ход человека, ход ИИ, удача, сдача, сага после боя.
(function () {
  'use strict';
  const D = window.Daldos, AI = window.DaldosAi, K = D.KIND;
  const app = document.getElementById('app');

  const NAMES = ['Воин', 'Ветеран', 'Берсерк', 'Щитоносец', 'Лучник', 'Харальд'];
  const GLYPH = ['', 'В', 'Б', 'Щ', 'Л', 'Х'];
  const pieceName = (side, kind) => (side === 1 && kind === K.Harald) ? 'Конунг' : NAMES[kind];
  const glyph = (side, kind) => (side === 1 && kind === K.Harald) ? 'К' : GLYPH[kind];
  const face = (v) => v === 1 ? 'дал' : String(v);
  const esc = (t) => String(t).replace(/[&<>"]/g, (c) => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;' }[c]));
  const pct = (x) => Math.round(x * 100) + '%';

  // Очки отряда (docs/luck-v0.md): воин 10, ветеран +8.5, берсерк +12.5, щитоносец +14, лучник +4.5, Харальд +13, удача +17 (v0.4).
  const BONUS = { harald: 13, veteran: 8.5, berserker: 12.5, shieldbearer: 14, archer: 4.5 };
  const LUCK_PTS = 17;
  const AI_LEVELS = [
    { noise: 0, label: 'Сильный', note: 'бот heuristic без ошибок' },
    { noise: 5, label: 'Опытный', note: '5 % случайных ходов' },
    { noise: 10, label: 'Средний', note: '10 % случайных ходов' },
    { noise: 20, label: 'Слабый', note: '20 % случайных ходов' },
  ];
  const PRESETS = {
    equal: { label: 'Равный бой', mode: 'full', a: { harald: 1, veteran: 0, berserker: 2, shieldbearer: 1, archer: 1, luck: 2, size: 16 }, b: { harald: 1, veteran: 0, berserker: 2, shieldbearer: 1, archer: 1, luck: 2, size: 16 } },
    strong: { label: 'Враг сильнее', mode: 'full', a: { harald: 1, veteran: 0, berserker: 2, shieldbearer: 1, archer: 1, luck: 2, size: 16 }, b: { harald: 1, veteran: 2, berserker: 2, shieldbearer: 1, archer: 1, luck: 3, size: 16 } },
    weak: { label: 'Враг слабее', mode: 'full', a: { harald: 1, veteran: 0, berserker: 2, shieldbearer: 1, archer: 1, luck: 2, size: 16 }, b: { harald: 0, veteran: 0, berserker: 0, shieldbearer: 0, archer: 0, luck: 0, size: 12 } },
    skirm: { label: 'Стычка на 8', mode: 'skirm', a: { harald: 1, veteran: 0, berserker: 1, shieldbearer: 0, archer: 0, luck: 1, size: 8 }, b: { harald: 1, veteran: 0, berserker: 1, shieldbearer: 0, archer: 0, luck: 1, size: 8 } },
  };
  const UNIT_ROWS = [
    ['harald', 'Харальд', 'начинает активным, две жизни: раненым уходит домой'],
    ['veteran', 'Ветераны', 'начинают активными'],
    ['berserker', 'Берсерки', 'начинают активными, каждый ход +1 лунка'],
    ['shieldbearer', 'Щитоносцы', 'соседей по ряду нельзя взять, держит один удар'],
    ['archer', 'Лучники', 'вместо хода стреляют кубом 3–4 напротив и по диагонали'],
  ];

  const store = {
    get(k, d) { try { const v = localStorage.getItem(k); return v ? JSON.parse(v) : d; } catch (e) { return d; } },
    set(k, v) { try { localStorage.setItem(k, JSON.stringify(v)); } catch (e) { /* нет хранилища */ } },
  };

  const clone = (o) => JSON.parse(JSON.stringify(o));
  let setup = store.get('harfagri-setup', null) || { mode: 'full', storm: false, ai: 0, a: clone(PRESETS.equal.a), b: clone(PRESETS.equal.b) };
  let G = null; // текущий бой

  const fullN = (mode) => mode === 'skirm' ? 8 : 16;
  const specials = (sd) => sd.harald + sd.veteran + sd.berserker + sd.shieldbearer + sd.archer;
  function squadOf(sd) {
    const kinds = [];
    for (let i = 0; i < sd.harald; i++) kinds.push(K.Harald);
    for (let i = 0; i < sd.veteran; i++) kinds.push(K.Veteran);
    for (let i = 0; i < sd.berserker; i++) kinds.push(K.Berserker);
    for (let i = 0; i < sd.shieldbearer; i++) kinds.push(K.Shieldbearer);
    for (let i = 0; i < sd.archer; i++) kinds.push(K.Archer);
    return { kinds, size: sd.size, luck: sd.luck };
  }
  function points(sd) {
    let p = sd.size * 10 + sd.luck * LUCK_PTS;
    for (const k of Object.keys(BONUS)) p += sd[k] * BONUS[k];
    return p;
  }
  // Шанс по очкам: воин = 28 Эло в полном бою (модель Брэдли — Терри из luck-v0.md); в стычке фишка весит вдвое больше.
  function forecast(st) {
    const perPt = 2.8 * 16 / fullN(st.mode);
    const diff = (points(st.a) - points(st.b)) * perPt;
    return 1 / (1 + Math.pow(10, -diff / 400));
  }
  function clampSide(sd, mode) {
    const n = fullN(mode);
    sd.size = Math.max(mode === 'skirm' ? 4 : 8, Math.min(n, sd.size));
    sd.harald = Math.min(1, sd.harald);
    sd.luck = Math.max(0, Math.min(3, sd.luck));
    for (const k of ['harald', 'veteran', 'berserker', 'shieldbearer', 'archer']) { sd[k] = Math.max(0, sd[k]); }
    while (specials(sd) > sd.size) { for (const k of ['archer', 'shieldbearer', 'veteran', 'berserker', 'harald']) if (sd[k] > 0 && specials(sd) > sd.size) sd[k]--; }
  }

  // ───────────────── Подготовка ─────────────────
  function renderSetup() {
    clampSide(setup.a, setup.mode); clampSide(setup.b, setup.mode);
    store.set('harfagri-setup', setup);
    const p = forecast(setup);
    const tally = store.get('harfagri-tally', {});
    const sideCard = (key, title, sw) => {
      const sd = setup[key], n = fullN(setup.mode);
      const step = (field, val, min, max) => `<span class="stepper"><button data-act="step" data-side="${key}" data-field="${field}" data-d="-1" ${val <= min ? 'disabled' : ''} aria-label="меньше">−</button><output>${val}</output><button data-act="step" data-side="${key}" data-field="${field}" data-d="1" ${val >= max ? 'disabled' : ''} aria-label="больше">+</button></span>`;
      const room = sd.size - specials(sd);
      return `<section class="card">
        <div class="side-head"><span class="swatch ${sw}"></span><h2>${title}</h2></div>
        <div class="rows">
          <div class="row"><div class="lbl">Фишек в строю<small>из ${n} лунок ряда, остальные — обычные воины</small></div>${step('size', sd.size, setup.mode === 'skirm' ? 4 : 8, n)}</div>
          ${UNIT_ROWS.map(([f, name, note]) => `<div class="row"><div class="lbl">${key === 'b' && f === 'harald' ? 'Конунг' : name}<small>${note}</small></div>${step(f, sd[f], 0, f === 'harald' ? 1 : sd[f] + room)}</div>`).join('')}
          <div class="row"><div class="lbl">Удача<small>единица = переброс одного или обоих кубов</small></div>${step('luck', sd.luck, 0, 3)}</div>
        </div>
        <div class="points"><span>Очки отряда</span><b>${points(sd).toFixed(1).replace('.0', '')}</b></div>
      </section>`;
    };
    const lvl = AI_LEVELS.find((l) => l.noise === setup.ai) || AI_LEVELS[0];
    const t = tally[lvl.noise];
    app.innerHTML = `
      <header class="topbar">
        <div class="card title"><h1>Бой на Далдосе</h1></div>
        <div class="card meta">Прототип для плейтеста · правила v0.3, воины v0.2, удача 0–3</div>
      </header>
      <div class="setup">
        ${sideCard('a', 'Твой отряд', 'a')}
        ${sideCard('b', 'Враг', 'b')}
        <section class="card">
          <h2>Условия</h2>
          <div class="rows">
            <div class="row"><div class="lbl">Формат</div><div class="seg">
              <button data-act="mode" data-v="full" aria-pressed="${setup.mode === 'full'}">Полный бой</button>
              <button data-act="mode" data-v="skirm" aria-pressed="${setup.mode === 'skirm'}">Стычка</button></div></div>
            <div class="row"><div class="lbl">Погода<small>шторм: без суммы, волна на дублях, стрелы только с 4</small></div><div class="seg">
              <button data-act="storm" data-v="0" aria-pressed="${!setup.storm}">Штиль</button>
              <button data-act="storm" data-v="1" aria-pressed="${setup.storm}">Шторм</button></div></div>
            <div class="row"><div class="lbl">Враг играет<small>${lvl.note}</small></div><div class="seg">
              ${AI_LEVELS.map((l) => `<button data-act="ai" data-v="${l.noise}" aria-pressed="${setup.ai === l.noise}">${l.label}</button>`).join('')}</div></div>
          </div>
          <div class="rows"><div class="lbl">Готовые расклады</div>
            <div class="presets">${Object.entries(PRESETS).map(([k, v]) => `<button class="btn ghost small" data-act="preset" data-v="${k}">${v.label}</button>`).join('')}</div></div>
        </section>
        <section class="card forecast">
          <div><div class="big">${pct(p)}</div><div>шанс победы по очкам отрядов</div></div>
          <p class="note">Оценка по формуле очков из симуляции (бот против бота равной силы). Живой игрок может играть сильнее или слабее бота: ради этого прототип и нужен.${t ? ` Твой счёт против «${lvl.label}»: ${t.w} побед из ${t.w + t.l}.` : ''}</p>
          <button class="btn primary" data-act="start">В бой</button>
        </section>
      </div>
      <p class="foot">Ходы и ИИ — порт C#-симуляции Harfagri.Combat. Знамения в прототип не входят.</p>`;
  }

  // ───────────────── Бой ─────────────────
  function startBattle() {
    const cfg = D.defaultConfig();
    cfg.PiecesPerPlayer = setup.mode === 'skirm' ? 8 : 0;
    cfg.Storm = setup.storm;
    const seed = BigInt(Math.floor(Math.random() * 2 ** 31)) * 65536n + BigInt(Math.floor(Math.random() * 65536));
    const dice = new D.Pcg32(seed);
    const roll = () => [1 + dice.nextInt(4), 1 + dice.nextInt(4)];
    const rng = D.fastRng(Number(seed % 4294967296n));
    let agent = new AI.HeuristicAgent(rng);
    if (setup.ai > 0) agent = new AI.NoisyAgent(agent, rng, setup.ai);
    const N = D.pieces(cfg);
    const tbl = AI.tableFromPercent(window.DaldosTables[N === 8 ? 8 : 16]);
    // Кто ходит первым: оба бросают, у кого больше сумма; при равенстве заново.
    let ra, rb, rolls = [];
    do { ra = roll(); rb = roll(); rolls.push(`${face(ra[0])}+${face(ra[1])} против ${face(rb[0])}+${face(rb[1])}`); } while (ra[0] + ra[1] === rb[0] + rb[1]);
    const first = ra[0] + ra[1] > rb[0] + rb[1] ? 0 : 1;
    const s = D.BattleState.initial(cfg, first, squadOf(setup.a), squadOf(setup.b));
    G = {
      cfg, rules: new D.DaldosRules(cfg), s, dice, roll, rollDie: () => 1 + dice.nextInt(4), agent, tbl, N, seed: seed.toString(36),
      setupSnap: clone(setup), p0: forecast(setup), phase: 'roll', d: null, moves: null, stage: 0, first: null, preview: null,
      rerolled: false, sel: -1, pending: null, last: null, log: [], over: null, confirmSurrender: false, aiNote: '',
      T: { throws: 0, minA: 1, maxA: 0, firstA95: -1, leadSign: 0, leadChanges: 0, kills: new Array(N).fill(0), haraldWounded: false, haraldBack: false,
        enemyHaraldDead: false, double: false, dalDalKill: false, shieldHeld: false, waveKill: false },
    };
    addLog('sys', `Жребий: ${rolls.join(', затем ')}. Первым ходит ${first === 0 ? 'твой отряд' : 'враг'}.`);
    beginTurn();
  }

  function addLog(cls, html) { G.log.push({ cls, html }); }

  function beginTurn() {
    const w = G.rules.winner(G.s);
    if (w !== null) return finish({ winner: w });
    if (G.T.throws >= G.cfg.MaxThrows) return finish({ winner: null });
    G.sel = -1; G.pending = null; G.stage = 0; G.first = null; G.preview = null; G.d = null; G.moves = null; G.rerolled = false; G.confirmSurrender = false;
    if (G.s.toMove === 1) { G.phase = 'ai'; render(); setTimeout(aiTurn, 450); }
    else { G.phase = 'roll'; render(); }
  }

  function afterRoll() {
    G.moves = G.rules.generateMoves(G.s, G.d[0], G.d[1]);
    G.stage = 0; G.first = null; G.preview = null; G.sel = -1; G.pending = null;
    G.phase = 'choose';
    render();
  }

  function playerRoll() { if (G.phase !== 'roll') return; G.d = G.roll(); G.last = null; afterRoll(); }

  function playerReroll(which) {
    const s = G.s;
    if (G.phase !== 'choose' || G.stage !== 0 || G.rerolled || s.luck[0] < 1) return;
    const before = G.d.slice();
    if (which === 'first') G.d[0] = G.rollDie(); else if (which === 'second') G.d[1] = G.rollDie(); else G.d = G.roll();
    s.luck[0] -= 1; G.rerolled = true;
    addLog('a', `Ты тратишь удачу: ${face(before[0])}+${face(before[1])} → <b>${face(G.d[0])}+${face(G.d[1])}</b>.`);
    afterRoll();
  }

  // Варианты для текущей части хода: {piece, die, target, isSum, val, cell, label}.
  function options() {
    const base = G.stage === 0 ? G.s : G.preview, out = [], seen = new Set();
    for (const m of G.moves) {
      let o = null;
      if (G.stage === 0) {
        if (m.k === 'pass') continue;
        o = m.k === 'sum' ? { piece: m.p1, die: 0, target: -1, isSum: true, val: m.s1 + m.s2 } : { piece: m.p1, die: m.s1, target: m.t1 };
      } else {
        if (m.k !== 'two' || m.p1 !== G.first.piece || m.s1 !== G.first.die || m.t1 !== G.first.target) continue;
        o = { piece: m.p2, die: m.s2, target: m.t2 };
      }
      const key = `${o.piece}|${o.die}|${o.target}|${o.isSum ? 1 : 0}`;
      if (seen.has(key)) continue; seen.add(key);
      if (o.target >= 0) { o.cell = o.target; o.label = '⤴' + o.die; }
      else {
        const steps = (o.isSum ? o.val : o.die) + G.rules.stats(base, 0, o.piece).StepBonus;
        o.cell = base.track.cellOf(0, base.track.advance(base.position(0, o.piece), steps));
        o.label = o.isSum ? 'Σ' + o.val : (base.isDalled(0, o.piece) ? '+' + o.die : 'дал');
      }
      out.push(o);
    }
    return out;
  }

  function choosePart(o) {
    G.pending = null;
    if (G.stage === 0) {
      if (o.isSum) return commit(G.moves.find((m) => m.k === 'sum' && m.p1 === o.piece));
      const single = G.moves.find((m) => m.k === 'single' && m.p1 === o.piece && m.s1 === o.die && m.t1 === o.target);
      if (single) return commit(single);
      G.first = o; G.stage = 1; G.sel = -1;
      G.preview = G.s.clone();
      G.rules.apply(G.preview, D.Move.single(o.piece, o.die, o.target));
      const next = options();
      if (next.length === 0) { G.stage = 0; G.first = null; G.preview = null; }
      render();
      return;
    }
    const m = G.moves.find((x) => x.k === 'two' && x.p1 === G.first.piece && x.s1 === G.first.die && x.t1 === G.first.target && x.p2 === o.piece && x.s2 === o.die && x.t2 === o.target);
    commit(m);
  }

  function describe(side, move, events, before) {
    if (move.k === 'pass') return 'бросок пропадает';
    const parts = [];
    const nm = (p, i) => pieceName(p, before.kindOf(p, i));
    const bits = (piece) => events.filter((e) => (e.t === 'kill' || e.t === 'wound') && e.by === piece && e.p === side)
      .map((e) => e.t === 'kill' ? `сразил: ${nm(e.vo, e.victim)}` : `ранил: ${nm(e.vo, e.victim)}`);
    const part = (piece, die, target, sumVal) => {
      const n = nm(side, piece);
      if (target >= 0) return `${n} стреляет (${die})${bits(piece).length ? ' и ' + bits(piece).join(', ') : ''}`;
      const act = !before.isDalled(side, piece) ? ' встаёт в бой и' : '';
      const len = (sumVal || die) + G.rules.stats(before, side, piece).StepBonus;
      const b = bits(piece);
      return `${n}${act} идёт на ${len}${b.length ? ', ' + b.join(', ') : ''}`;
    };
    if (move.k === 'single') parts.push(part(move.p1, move.s1, move.t1));
    if (move.k === 'two') { parts.push(part(move.p1, move.s1, move.t1)); if (move.p2 !== move.p1) parts.push(part(move.p2, move.s2, move.t2)); }
    if (move.k === 'sum') parts.push(part(move.p1, move.s1, -1, move.s1 + move.s2) + ' (сумма)');
    return parts.join('; ');
  }

  function commit(move) {
    const s = G.s, p = s.toMove, before = s.clone(), events = [];
    const [d1, d2] = G.d;
    G.rules.apply(s, move, events);
    const env = G.rules.applyEnvironment(s, d1, d2, events);
    // Подсветка последнего хода.
    const last = { from: new Set(), to: new Set(), hit: new Set() };
    for (const e of events) {
      if (e.t === 'move') { last.from.add(e.from); last.to.add(e.to); }
      if (e.t === 'kill' || e.t === 'wave-kill') last.hit.add(e.cell);
      if (e.t === 'wound' || e.t === 'wave-wound') last.hit.add(e.cell);
    }
    G.last = last;
    const who = p === 0 ? 'Ты' : 'Враг';
    addLog(p === 0 ? 'a' : 'b', `<b>${who}</b> ${face(d1)}+${face(d2)}: ${esc(describe(p, move, events, before))}.`);
    const waves = events.filter((e) => e.t.startsWith('wave'));
    if (waves.length) {
      const lost = events.filter((e) => e.t === 'wave-kill' || e.t === 'wave-wound').map((e) => `${e.vo === 0 ? 'твой' : 'вражеский'} ${pieceName(e.vo, before.kindOf(e.vo, e.victim)).toLowerCase()}${e.t === 'wave-wound' ? ' (отброшен домой)' : ''}`);
      addLog('sys', `Волна! Средний ряд сносит к корме${lost.length ? '; за бортом: ' + lost.join(', ') : ''}.`);
    }
    trackSaga(p, events, before, d1, d2);
    if (G.rules.winner(s) !== null) return beginTurn();
    if (G.rules.grantsExtraThrow(d1, d2)) addLog('sys', 'Дал + дал: ещё один бросок.');
    else s.toMove = 1 - p;
    beginTurn();
  }

  function trackSaga(p, events, before, d1, d2) {
    const T = G.T, s = G.s;
    T.throws++;
    if (p === 0) {
      let hits = 0;
      for (const e of events) {
        if ((e.t === 'kill' || e.t === 'wound') && e.p === 0) {
          hits++; T.kills[e.by]++;
          if (before.kindOf(0, e.by) === K.Harald && T.haraldWounded) T.haraldBack = true;
        }
        if (e.t === 'wave-kill' || e.t === 'wave-wound') { if (e.vo === 1) T.waveKill = true; }
      }
      if (hits >= 2) T.double = true;
      if (hits >= 1 && d1 === 1 && d2 === 1) T.dalDalKill = true;
    }
    for (const e of events) {
      if (!('vo' in e)) continue;
      const kind = before.kindOf(e.vo, e.victim);
      if (e.vo === 0 && kind === K.Harald) T.haraldWounded = true;
      if (e.vo === 0 && kind === K.Shieldbearer && (e.t === 'wound' || e.t === 'wave-wound')) T.shieldHeld = true;
      if (e.vo === 1 && kind === K.Harald && (e.t === 'kill' || e.t === 'wave-kill')) T.enemyHaraldDead = true;
      if (p === 1 && e.vo === 1 && e.t.startsWith('wave')) T.waveKill = true;
    }
    const est = G.tbl.estimate(s.alive[0], s.alive[1]);
    T.minA = Math.min(T.minA, est); T.maxA = Math.max(T.maxA, est);
    if (est >= 0.95 && T.firstA95 < 0) T.firstA95 = T.throws;
    const sg = Math.sign(s.alive[0] - s.alive[1]);
    if (sg !== 0) { if (T.leadSign !== 0 && sg !== T.leadSign) T.leadChanges++; T.leadSign = sg; }
  }

  // ───────────────── ИИ ─────────────────
  function aiTurn() {
    if (!G || G.phase !== 'ai') return;
    const s = G.s;
    if (G.tbl.estimate(s.alive[1], s.alive[0]) < 0.05) {
      addLog('sys', `Враг сдаётся: по числу фишек (${s.alive[1]} против ${s.alive[0]}) у него меньше 5 % шансов.`);
      return finish({ winner: 0, surrendered: 1 });
    }
    G.d = G.roll(); G.last = null; G.aiNote = ''; render();
    setTimeout(() => {
      if (!G || G.phase !== 'ai') return;
      if (s.luck[1] >= 1) {
        const c = G.agent.chooseReroll(s, G.d[0], G.d[1], G.rules);
        if (c !== 'none') {
          const before = G.d.slice();
          if (c === 'first') G.d[0] = G.rollDie(); else if (c === 'second') G.d[1] = G.rollDie(); else G.d = G.roll();
          s.luck[1] -= 1;
          addLog('b', `Враг тратит удачу: ${face(before[0])}+${face(before[1])} → <b>${face(G.d[0])}+${face(G.d[1])}</b>.`);
          G.aiNote = 'Враг перебросил кубы'; render();
        }
      }
      setTimeout(() => {
        if (!G || G.phase !== 'ai') return;
        const moves = G.rules.generateMoves(s, G.d[0], G.d[1]);
        const k = moves.length > 1 ? G.agent.chooseMove(s, G.d[0], G.d[1], moves, G.rules) : 0;
        commit(moves[k]);
      }, G.aiNote ? 700 : 450);
    }, 650);
  }

  // ───────────────── Итог и сага ─────────────────
  function sagaFor(res) {
    const T = G.T, s = G.s, p = G.p0;
    const C = Math.max(0, Math.min(10, (0.9 - p) * 12.5));
    const max = Math.max(...T.kills), sum = T.kills.reduce((a, b) => a + b, 0);
    const hero = max >= 4 && max * 10 >= 4 * sum;
    const tail = T.firstA95 > 0 && (T.throws - T.firstA95) > 0.3 * T.throws;
    const G_ = (e) => e >= 20 ? 30 : e >= 12 ? Math.min(20, 10 + (e - 12)) : 3 + Math.min(C, 10) / 5;
    const everyday = [];
    if (T.double) everyday.push('двойной удар за один бросок');
    if (T.dalDalKill) everyday.push('взятие на дал + дал');
    if (T.enemyHaraldDead) everyday.push('пал вражеский конунг');
    if (T.shieldHeld) everyday.push('щитоносец принял удар');
    if (T.waveKill) everyday.push('волна смыла врага');
    if (max >= 3) everyday.push(`одна фишка взяла ${max}`);
    const ev = [
      { label: 'Камбэк: шанс падал ниже 10 %', w: 8, on: T.minA < 0.10 },
      { label: 'Камбэк: шанс падал ниже 20 %', w: 5, on: T.minA >= 0.10 && T.minA < 0.20 },
      { label: 'Победа с последними двумя фишками', w: 5, on: s.alive[0] <= 2 },
      { label: 'Лидер менялся 4+ раза', w: 4, on: T.leadChanges >= 4 },
      { label: 'Харальд ранен, вернулся и взял', w: 3, on: T.haraldBack },
      { label: 'Одна фишка взяла 40 %+ всех взятий (от 4)', w: 3, on: hero },
    ];
    const out = { C, p, ev, everyday, tail, E: null, level: '', glory: 0, note: '' };
    const top = (list) => list.filter((x) => x.on).sort((a, b) => b.w - a.w).slice(0, 3);
    if (res.surrendered === 0) {
      const chance = G.tbl.estimate(s.alive[0], s.alive[1]);
      out.ev = [];
      if (chance >= 0.10) { out.level = 'Чёрная сага'; out.black = true; out.glory = -10; out.note = `Ты сдался при шансе ${pct(chance)} (порог 10 %): позорная сдача.`; }
      else { out.level = 'Саги нет'; out.glory = 0; out.note = `Сдача при шансе ${pct(chance)}: меньше 10 %, позора нет.`; }
      return out;
    }
    if (res.winner === 0) {
      const t = top(ev);
      out.top = t;
      out.E = C + t.reduce((a, x) => a + x.w, 0) - (tail ? 3 : 0);
      out.level = out.E >= 20 ? 'Великая сага' : out.E >= 12 ? 'Хорошая сага' : 'Обычная сага';
      out.glory = Math.round(G_(out.E) * 10) / 10;
      return out;
    }
    // Поражение
    out.ev = ev.filter((x) => !x.label.startsWith('Камбэк') && !x.label.startsWith('Победа'));
    if (p >= 0.65) { out.level = 'Чёрная сага'; out.black = true; out.glory = -10; out.note = `Поражение при шансе ${pct(p)} до боя (от 65 %): позор.`; return out; }
    if (p <= 0.35 && s.alive[1] <= 3 && T.enemyHaraldDead) {
      const list = out.ev.concat([{ label: 'Героическое поражение: у врага ≤3 фишек и пал его конунг', w: 5, on: true }]);
      out.ev = list; const t = top(list); out.top = t;
      out.E = C + t.reduce((a, x) => a + x.w, 0);
      out.level = 'Героическое поражение'; out.glory = Math.round(Math.min(10, 0.5 * G_(out.E)) * 10) / 10;
      return out;
    }
    out.level = 'Саги нет'; out.glory = 0;
    out.note = p <= 0.35 ? 'Для героического поражения нужно: у врага осталось ≤3 фишек и пал его конунг.' : 'Обычное поражение: скальд промолчит.';
    return out;
  }

  function finish(res) {
    G.phase = 'over'; G.over = res; G.saga = sagaFor(res);
    if (res.winner === 0 || res.winner === 1) {
      const tally = store.get('harfagri-tally', {}); const k = G.setupSnap.ai;
      tally[k] = tally[k] || { w: 0, l: 0 }; if (res.winner === 0) tally[k].w++; else tally[k].l++;
      store.set('harfagri-tally', tally);
    }
    const msg = res.winner === 0 ? (res.surrendered === 1 ? 'Победа: враг сдался.' : 'Победа!') : res.winner === 1 ? (res.surrendered === 0 ? 'Ты сдался.' : 'Поражение.') : 'Ничья по лимиту бросков.';
    addLog('sys', msg);
    render();
  }

  // ───────────────── Отрисовка боя ─────────────────
  function cellHtml(st, cell, opts, flow) {
    const o = st.occupant(cell);
    const dests = opts ? opts.filter((x) => x.cell === cell) : [];
    const cls = ['cell', flow];
    if (dests.length) cls.push('dest'); if (dests.some((x) => x.target >= 0)) cls.push('shot');
    const L = G.last;
    if (L && L.from.has(cell) && !o) cls.push('from');
    if (L && L.to.has(cell)) cls.push('to');
    if (L && L.hit.has(cell) && !(L.to.has(cell))) cls.push('hit');
    let inner = '';
    if (o) {
      const [p, i] = o, kind = st.kindOf(p, i), dalled = st.isDalled(p, i), lives = st.livesOf(p, i);
      const pc = ['piece', p === 0 ? 'a' : 'b'];
      if (!dalled) pc.push('lying');
      const can = p === 0 && G.phase === 'choose' && !G.pending && G.curOpts && G.curOpts.some((x) => x.piece === i);
      if (can) pc.push('can');
      if (p === 0 && G.sel === i) pc.push('sel');
      const title = `${pieceName(p, kind)}${dalled ? '' : ', не в бою'}${lives > 1 ? ', держит удар' : ''}`;
      inner = `<div class="${pc.join(' ')}" ${p === 0 ? `data-act="piece" data-i="${i}"` : ''} title="${title}" role="${p === 0 ? 'button' : 'img'}" aria-label="${title}">${glyph(p, kind)}${lives > 1 ? '<span class="pip"></span>' : ''}</div>`;
    }
    const badge = dests.length ? `<span class="badge">${dests.map((x) => x.label).join('/')}</span>` : '';
    return `<div class="${cls.join(' ')}" data-cell="${cell}" ${dests.length ? 'data-act="cell" role="button"' : ''}>${inner}${badge}</div>`;
  }

  function boardHtml() {
    const st = G.stage === 1 && G.preview ? G.preview : G.s, tr = st.track, L = tr.L;
    let opts = null;
    G.curOpts = (G.phase === 'choose') ? options() : null;
    if (G.curOpts && G.sel >= 0) opts = G.curOpts.filter((x) => x.piece === G.sel);
    if (G.pending) opts = G.pending;
    let rowB = '<div></div>', mid = '', rowA = '<div></div>';
    for (let x = L - 1; x >= 0; x--) rowB += cellHtml(st, tr.rowB(x), opts, 'flowR');
    for (let x = L; x >= 0; x--) mid += cellHtml(st, tr.mid(x), opts, 'flowL');
    for (let x = L - 1; x >= 0; x--) rowA += cellHtml(st, tr.rowA(x), opts, 'flowR');
    return `<div class="shipwrap"><div class="ship"><div class="rail">${'<i></i>'.repeat(14)}</div><span class="prow">нос</span><span class="stern">корма</span>
      <div class="grid" style="grid-template-columns: repeat(${L + 1}, var(--cell))">${rowB}${mid}${rowA}</div></div></div>`;
  }

  function diceHtml() {
    if (!G.d) return `<div class="dice"><div class="die empty">·</div><div class="die empty">·</div></div>`;
    const foe = G.s.toMove === 1 ? ' foe' : '';
    let used = -1;
    if (G.stage === 1 && G.first) used = G.d[0] === G.first.die ? 0 : 1;
    return `<div class="dice">${G.d.map((v, k) => `<div class="die${v === 1 ? ' dal' : ''}${k === used ? ' used' : ''}${foe}" aria-label="куб ${face(v)}">${face(v)}</div>`).join('')}</div>`;
  }

  function controlsHtml() {
    const s = G.s;
    let main = '', sub = '', actions = '';
    if (G.phase === 'roll') {
      main = 'Твой бросок'; sub = 'Брось два длинных куба: грани дал, 2, 3, 4.';
      actions = `<button class="btn primary" data-act="roll" autofocus>Бросить</button>`;
    } else if (G.phase === 'ai') {
      main = 'Ходит враг'; sub = G.aiNote || (G.d ? 'Враг думает над ходом…' : 'Враг бросает…');
    } else if (G.phase === 'choose') {
      const pass = G.moves.length === 1 && G.moves[0].k === 'pass';
      if (pass) { main = 'Ни один куб не идёт'; sub = 'Бросок пропадает. Можно потратить удачу на переброс.'; actions = `<button class="btn" data-act="pass">Пропустить</button>`; }
      else if (G.pending) {
        main = 'Каким кубом?'; sub = 'В эту лунку можно попасть по-разному.';
        actions = G.pending.map((o, k) => `<button class="btn gold" data-act="pend" data-k="${k}">${o.target >= 0 ? 'выстрел кубом ' + o.die : o.isSum ? 'сумма ' + o.val : 'куб ' + face(o.die)}</button>`).join('') + `<button class="btn ghost" data-act="unpend">Отмена</button>`;
      } else if (G.stage === 0) {
        const kinds = new Set(G.moves.map((m) => m.k));
        main = G.sel >= 0 ? 'Выбери лунку' : 'Выбери фишку';
        sub = kinds.has('two') || kinds.has('sum') ? 'Нужно потратить оба куба: на две разные фишки или оба на одну (сумма).' : 'Идёт только один куб.';
      } else {
        main = 'Второй куб'; sub = `Первый куб (${face(G.first.die)}) уже потрачен. Теперь — другая фишка.`;
        actions = `<button class="btn ghost" data-act="undo">Отменить первый</button>`;
      }
    } else if (G.phase === 'over') { main = 'Бой окончен'; }
    let luck = '';
    const gems = (n) => `<span class="gems">${[0, 1, 2, 3].map((k) => `<i class="gem${k < n ? '' : ' off'}"></i>`).join('')}</span>`;
    const canReroll = G.phase === 'choose' && G.stage === 0 && !G.pending && !G.rerolled && s.luck[0] > 0;
    luck = `<div class="luck"><span>Удача: ${gems(s.luck[0])}</span>
      ${canReroll ? `<span class="choice"><button class="btn gold small" data-act="reroll" data-v="first">Перебросить ${face(G.d[0])}</button><button class="btn gold small" data-act="reroll" data-v="second">Перебросить ${face(G.d[1])}</button><button class="btn gold small" data-act="reroll" data-v="both">Перебросить оба</button></span>` : `<span class="sub" style="color:var(--ink-soft);font-size:14px">${G.rerolled ? 'В этот бросок удача уже потрачена.' : s.luck[0] > 0 ? 'Переброс — после броска, до хода.' : 'Удачи нет.'}</span>`}
      <span style="margin-left:auto;color:var(--ink-soft);font-size:14px">У врага: ${gems(s.luck[1])}</span></div>`;
    return `<section class="card controls">${diceHtml()}<div class="prompt"><div class="main">${main}</div><div class="sub">${sub}</div></div><div class="actions">${actions}</div>${luck}</section>`;
  }

  function overHtml() {
    const sg = G.saga, res = G.over, s = G.s;
    const title = res.winner === 0 ? (res.surrendered === 1 ? 'Победа: враг сдался' : 'Победа') : res.winner === 1 ? (res.surrendered === 0 ? 'Ты сдался' : 'Поражение') : 'Ничья';
    const rows = sg.ev.length ? sg.ev.map((x) => `<tr class="${x.on ? '' : 'off'}"><td>${x.label}</td><td>${x.on ? '+' + x.w : '—'}</td></tr>`).join('') : '';
    const calc = sg.E === null ? '' : `<tr><td>Контекст: шанс до боя ${pct(sg.p)} → C = (0.9 − p) × 12.5</td><td>${sg.C.toFixed(1)}</td></tr>${rows}
      ${sg.tail ? '<tr><td>Затянутый хвост: после шанса 95 % прошло больше 30 % бросков</td><td>−3</td></tr>' : ''}
      <tr><td><b>Эпичность E</b> = C + три самых весомых события</td><td>${sg.E.toFixed(1)}</td></tr>`;
    return `<section class="card over">
      <h2>${title}</h2>
      <div class="sum"><span>Бросков: <b>${G.T.throws}</b></span><span>Осталось фишек: твоих <b>${s.alive[0]}</b>, врага <b>${s.alive[1]}</b></span><span>Худший шанс по ходу боя: <b>${pct(G.T.minA)}</b></span><span>Смен лидера: <b>${G.T.leadChanges}</b></span></div>
      <div class="saga-verdict"><span class="lvl${sg.black ? ' black' : ''}">${sg.level}</span><span>Слава: <b>${sg.glory > 0 ? '+' : ''}${sg.glory}</b></span></div>
      ${sg.note ? `<p style="margin:0">${sg.note}</p>` : ''}
      ${calc ? `<table class="saga-table"><tbody>${calc}</tbody></table>` : ''}
      ${sg.everyday.length ? `<p style="margin:0;color:var(--ink-soft)">Строки для висы (без веса): ${sg.everyday.join(', ')}.</p>` : ''}
      <p style="margin:0;color:var(--ink-soft);font-size:14px">Сага считается по решению от 29.11: хорошая от E ≥ 12, великая от E ≥ 20. Повод, место и имя врага в прототипе не учитываются (добавка до +6).</p>
      <div class="actions" style="justify-content:flex-start"><button class="btn primary" data-act="again">Реванш</button><button class="btn ghost" data-act="setup">К подготовке</button><button class="btn ghost" data-act="copylog">Скопировать журнал</button></div>
    </section>`;
  }

  function render() {
    if (!G) return renderSetup();
    const s = G.s, est = G.tbl.estimate(s.alive[0], s.alive[1]);
    const lvl = AI_LEVELS.find((l) => l.noise === G.setupSnap.ai);
    const turnTxt = G.phase === 'over' ? 'Бой окончен' : s.toMove === 0 ? 'Твой ход' : 'Ход врага';
    const surrender = G.phase !== 'over' ? (G.confirmSurrender
      ? `<span>${est >= 0.10 ? `Шанс ${pct(est)}: сдача будет позорной (чёрная сага).` : `Шанс ${pct(est)}: позора не будет.`}</span><button class="btn small primary" data-act="surrender-yes">Сдаться</button><button class="btn small ghost" data-act="surrender-no">Нет</button>`
      : `<button class="btn small ghost" data-act="surrender">Сдаться</button>`) : '';
    const T = G.T;
    app.innerHTML = `
      <header class="topbar">
        <div class="card title"><h1>Бой на Далдосе</h1></div>
        <div class="card meta">${G.setupSnap.mode === 'skirm' ? 'Стычка' : 'Полный бой'} · враг: ${lvl ? lvl.label.toLowerCase() : ''} ${G.cfg.Storm ? '· <span class="pill storm">Шторм</span>' : ''} · сид <code>${G.seed}</code></div>
      </header>
      <div class="battle">
        <div class="boardcol">
          <section class="card status">
            <span class="turn${s.toMove === 1 && G.phase !== 'over' ? ' foe' : ''}">${turnTxt}</span>
            <span class="count"><span>Твоих <b>${s.alive[0]}</b> · врага <b>${s.alive[1]}</b></span>
              <span title="Шанс победы по числу фишек (таблица из 20 000 партий ботов)">шанс <b>${pct(est)}</b> <span class="meter"><i style="width:${Math.round(est * 100)}%"></i></span></span></span>
            <span class="count">${surrender}</span>
          </section>
          ${boardHtml()}
          ${G.phase === 'over' ? overHtml() : controlsHtml()}
        </div>
        <aside class="side">
          <section class="card"><h3>Журнал</h3><div class="log" id="log">${G.log.map((l) => `<p class="${l.cls}">${l.html}</p>`).join('')}</div></section>
          <section class="card"><h3>Фишки</h3><div class="legend">
            <span class="piece a">Х</span><span>Харальд: две жизни</span>
            <span class="piece a">Б</span><span>Берсерк: +1 лунка</span>
            <span class="piece a">Щ</span><span>Щитоносец: охраняет соседей</span>
            <span class="piece a">Л</span><span>Лучник: стреляет с 3–4${G.cfg.Storm ? ' (в шторм с 4)' : ''}</span>
            <span class="piece a">В</span><span>Ветеран</span>
            <span class="piece a lying"></span><span>Лежит: не в бою, ждёт дала</span>
            <span class="piece b">К</span><span>Вражеский конунг</span>
          </div></section>
          <section class="card"><details class="rules"><summary>Правила коротко</summary><ul>
            <li>Путь: свой ряд к корме → средний ряд к носу → ряд врага к корме → снова средний, по кругу.</li>
            <li>Лежащая фишка встаёт в бой только с дала (1) и сразу делает шаг.</li>
            <li>Кубы тратятся на две разные фишки или оба на одну (ход на сумму). Если можно потратить оба, нужно оба.</li>
            <li>Свои фишки не перепрыгнуть. Чужие можно, без взятия. Взятие — закончить ход на чужой фишке.</li>
            <li>Дал + дал даёт ещё бросок. Проигрывает тот, у кого первым осталась одна фишка.</li>
            <li>Удача: перед ходом перебросить один куб или оба, не больше раза за бросок.</li>
            ${G.cfg.Storm ? '<li>Шторм: суммы нет; после 2+2, 3+3, 4+4 средний ряд сносит на лунку к корме, у кормы смывает за борт.</li>' : ''}
          </ul></details></section>
          <section class="card saga-live">Сага копится: худший шанс ${pct(T.minA)}, смен лидера ${T.leadChanges}${T.haraldBack ? ', Харальд вернулся в бой' : ''}.</section>
        </aside>
      </div>`;
    const log = document.getElementById('log'); if (log) log.scrollTop = log.scrollHeight;
  }

  // ───────────────── События ─────────────────
  app.addEventListener('click', (ev) => {
    const el = ev.target.closest('[data-act]'); if (!el) return;
    const act = el.dataset.act;
    if (!G) {
      if (act === 'step') { const sd = setup[el.dataset.side]; sd[el.dataset.field] += +el.dataset.d; if (el.dataset.field === 'size') clampSide(sd, setup.mode); return renderSetup(); }
      if (act === 'mode') {
        setup.mode = el.dataset.v; const n = fullN(setup.mode);
        for (const k of ['a', 'b']) { if (setup.mode === 'skirm') setup[k].size = Math.min(setup[k].size, n); else if (setup[k].size === 8) setup[k].size = 16; }
        return renderSetup();
      }
      if (act === 'storm') { setup.storm = el.dataset.v === '1'; return renderSetup(); }
      if (act === 'ai') { setup.ai = +el.dataset.v; return renderSetup(); }
      if (act === 'preset') { const pr = PRESETS[el.dataset.v]; setup.mode = pr.mode; setup.a = clone(pr.a); setup.b = clone(pr.b); return renderSetup(); }
      if (act === 'start') return startBattle();
      return;
    }
    if (act === 'roll') return playerRoll();
    if (act === 'reroll') return playerReroll(el.dataset.v);
    if (act === 'pass') return commit(G.moves[0]);
    if (act === 'piece' && G.phase === 'choose' && !G.pending) {
      const i = +el.dataset.i;
      if (G.curOpts && G.curOpts.some((x) => x.piece === i)) { G.sel = G.sel === i ? -1 : i; render(); return; }
    }
    if (act === 'cell' && G.phase === 'choose') {
      const cell = +el.dataset.cell;
      // Клик по своей фишке в подсвеченной лунке — это выбор фишки, а не хода (свою лунку занять нельзя).
      const list = (G.pending || G.curOpts.filter((x) => x.piece === G.sel)).filter((x) => x.cell === cell);
      if (list.length === 1) return choosePart(list[0]);
      if (list.length > 1) { G.pending = list; render(); }
      return;
    }
    if (act === 'pend') return choosePart(G.pending[+el.dataset.k]);
    if (act === 'unpend') { G.pending = null; render(); return; }
    if (act === 'undo') { G.stage = 0; G.first = null; G.preview = null; G.sel = -1; render(); return; }
    if (act === 'surrender') { G.confirmSurrender = true; render(); return; }
    if (act === 'surrender-no') { G.confirmSurrender = false; render(); return; }
    if (act === 'surrender-yes') { addLog('sys', 'Ты сдаёшься.'); return finish({ winner: 1, surrendered: 0 }); }
    if (act === 'again') { setup = clone(G.setupSnap); return startBattle(); }
    if (act === 'setup') { setup = clone(G.setupSnap); G = null; return renderSetup(); }
    if (act === 'copylog') {
      const text = `Харфагри, прототип боя. Сид ${G.seed}. ${G.setupSnap.mode}, шторм ${G.cfg.Storm ? 'да' : 'нет'}, ИИ шум ${G.setupSnap.ai}%.\n` +
        G.log.map((l) => l.html.replace(/<[^>]+>/g, '')).join('\n') + `\nИтог: ${G.saga.level}, слава ${G.saga.glory}.`;
      const done = () => { el.textContent = 'Скопировано'; };
      try { navigator.clipboard.writeText(text).then(done, () => { el.textContent = 'Не вышло'; }); } catch (e) { el.textContent = 'Не вышло'; }
    }
  });
  document.addEventListener('keydown', (ev) => {
    if (!G || ev.target.closest('input, textarea, button')) return;
    if ((ev.key === ' ' || ev.key === 'Enter') && G.phase === 'roll') { ev.preventDefault(); playerRoll(); }
    if (ev.key === 'Escape' && G.phase === 'choose') { if (G.pending) G.pending = null; else if (G.sel >= 0) G.sel = -1; else if (G.stage === 1) { G.stage = 0; G.first = null; G.preview = null; } render(); }
  });

  renderSetup();
})();
