// node tools/build.js — собирает один HTML (dist/daldos-playtest.html) для публикации.
const fs = require('fs'), path = require('path'), src = (f) => fs.readFileSync(path.join(__dirname, '..', 'src', f), 'utf8');
let html = src('page.html');
for (const [k, f] of [['ENGINE', 'engine.js'], ['AI', 'ai.js'], ['TABLES', 'tables.js'], ['UI', 'ui.js']]) html = html.replace(`/*${k}*/`, () => src(f));
fs.mkdirSync(path.join(__dirname, '..', 'dist'), { recursive: true });
fs.writeFileSync(path.join(__dirname, '..', 'dist', 'daldos-playtest.html'), html);
console.log('ok', html.length);
