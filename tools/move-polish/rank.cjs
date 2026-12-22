// Two archived Smogon chaos files. Only the per-move aggregates are stored in Git.
const fs = require('node:fs');
const path = require('node:path');
const base = require('../../data/generated/moves_base.json');
const ids = new Set(base.map(m => m.id));
const inputs = ['gen9ou-1695', 'gen9vgc2025regi-1760'];
const scores = inputs.map((format, i) => {
  const {info, data} = JSON.parse(fs.readFileSync(process.argv[i + 2], 'utf8'));
  if (info.metagame + '-' + info.cutoff !== format) throw Error('Expected ' + format);
  const sum = {};
  let total = 0;
  for (const mon of Object.values(data)) for (const [id, weight] of Object.entries(mon.Moves)) {
    if (!ids.has(id)) continue;
    total += weight;
    sum[id] = (sum[id] ?? 0) + weight;
  }
  if (!(total > 0)) throw Error('Empty stats');
  return id => +(1e6 * (sum[id] || 0) / total).toFixed(6);
});
const list = base.map(({id}) => ({id, ou: scores[0](id), vgc: scores[1](id)}));
list.sort((a,b) => b.ou+b.vgc-a.ou-a.vgc || (a.id < b.id ? -1 : 1));
fs.writeFileSync(path.join(__dirname,'usage.json'), '[\n' + list.map(row => JSON.stringify(row)).join(',\n') + '\n]\n');
