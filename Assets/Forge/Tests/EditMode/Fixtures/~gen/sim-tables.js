// sim-tables.json: the species and behaviour tables straight from the web's own code (buildSpeciesRuntime and behRow of
// packages/ecology/ecology-sim.js over packages/kit/ecology-species.js), and the same as flat text for sim-gold.rs.
//   node sim-tables.js <interactions_library>/packages/ <out dir>      -> <out dir>/sim-tables.json, <out dir>/tables.txt
const fs = require('fs');
const root = process.argv[2].replace(/\/?$/, '/'), out_dir = process.argv[3].replace(/\/?$/, '/');
globalThis.window = {};
new Function(fs.readFileSync(root + 'kit/ecology-species.js', 'utf8'))();
const sim = fs.readFileSync(root + 'ecology/ecology-sim.js', 'utf8').split('\n');
function grab(startRe, indent) {
  const a = sim.findIndex((l) => startRe.test(l));
  let b = a + 1; while (sim[b] !== indent + '}') b++;
  return sim.slice(a, b + 1).join('\n');
}
const src = grab(/^  function buildSpeciesRuntime/, '  ') + '\n' + grab(/^    function behRow/, '    ') + '\nreturn { buildSpeciesRuntime, behRow };';
const T = new Float64Array(48 * 64);
const { buildSpeciesRuntime, behRow } = new Function('eg', src)({ beh: T });
const RT = buildSpeciesRuntime(window.EcologySpecies), SP = RT.SP, S = SP.length;
const num = (v) => (v !== v ? null : v);
const out = { keys: SP.map((s) => s.key), species: [], beh: [], prey: [], predators: [], rest: [], groundHome: [], pop: [], sting: [], blink: [], tier: [] };
const D = window.EcologySpecies;
for (let i = 0; i < S; i++) {
  const sp = SP[i], sw = sp.swim;
  out.species.push([sw.sep, sw.len, sw.speed, sw.waves, sw.bend, sp.wing || 0, RT.isPredator[i] ? 1 : 0, sp.predators.size ? 1 : 0, sp.hostSet.size ? 1 : 0, sp.preySet.size ? 1 : 0]);
  behRow(sp.beh, i);
  out.beh.push(Array.from(T.subarray(i * 48, i * 48 + 48)).map(num));
  let p = '', q = '';
  for (let j = 0; j < S; j++) { p += sp.preySet.has(j) ? '1' : '0'; q += sp.predators.has(j) ? '1' : '0'; }
  out.prey.push(p); out.predators.push(q);
  out.rest.push(num(sp.beh.rest === undefined ? NaN : sp.beh.rest));
  out.groundHome.push(sp.beh.amphi && sp.beh.amphi.home === 'ground' ? 1 : 0);
  out.pop.push(RT.POP_DEFAULT[sp.key] ?? 4);
  out.sting.push(sp.beh.sting || 0); out.blink.push(sp.beh.blink || 0);
  out.tier.push(D.TIER3_KEYS.includes(sp.key) ? 2 : D.TIER2_KEYS.includes(sp.key) ? 1 : 0);
}
fs.writeFileSync(out_dir + 'sim-tables.json', JSON.stringify(out));
// flat text for the Rust harness
const t = (v) => (v === null ? 'nan' : String(v));
let s = S + '\n';
for (let i = 0; i < S; i++) s += out.species[i].map(t).join(' ') + '\n' + out.beh[i].map(t).join(' ') + '\n' + out.prey[i] + '\n' + out.predators[i] + '\n' + t(out.rest[i]) + ' ' + out.groundHome[i] + ' ' + out.pop[i] + ' ' + out.sting[i] + ' ' + out.tier[i] + '\n';
fs.writeFileSync(out_dir + 'tables.txt', s);
console.log(S, 'species; rest', out.rest.join(','));
console.log('sting', out.sting.join(','), 'blink', out.blink.join(','), 'ground', out.groundHome.join(''), 'hosts', out.species.map(r=>r[8]).join(''));
console.log('wing', out.species.map((r) => r[5]).join(','));
