'use strict';
const fs = require('fs');
const path = require('path');
const ROOT = path.resolve(__dirname, '..', '..');
const DOCS = path.join(ROOT, 'docs', 'moves_desgin');
const BASE = JSON.parse(fs.readFileSync(path.join(ROOT, 'data', 'generated', 'moves_base.json'), 'utf8'));
const ARCH = new Set(['melee_strike','dash_attack','projectile','aoe_ground','beam_channel','counter_stance','shield_guard','invuln_phase','buff_status','field_hazard','pivot_switch','custom_script']);
const files = fs.readdirSync(DOCS).filter(f => /^\d\d-.*\.md$/.test(f)).sort();
let rows = 0; const errs = []; const seen = new Set();
for (const file of files) {
  const lines = fs.readFileSync(path.join(DOCS, file), 'utf8').split('\n');
  const start = lines.findIndex(l => l.startsWith('| 技能名'));
  if (start < 0) { errs.push(file + ': no table header'); continue; }
  for (const line of lines.slice(start + 2).filter(l => l.startsWith('|'))) {
    rows++;
    const cells = line.replace(/\\\|/g, '§').split('|').slice(1, -1).map(s => s.trim());
    if (cells.length !== 8) { errs.push(file + ': cols=' + cells.length); continue; }
    for (let i = 0; i < 8; i++) if (!cells[i]) errs.push(file + ': empty col ' + i + ' :: ' + line.slice(0, 60));
    const m = cells[2].match(/^`([a-z_]+)`/);
    if (!m || !ARCH.has(m[1])) errs.push(file + ': bad archetype ' + cells[2]);
    const idm = cells[0].match(/`([a-z0-9]+)`/);
    if (!idm) errs.push(file + ': no id in name cell');
    else { if (seen.has(idm[1])) errs.push('duplicate id ' + idm[1]); seen.add(idm[1]); }
  }
}
for (const m of BASE) if (!seen.has(m.id)) errs.push('missing move id ' + m.id);
for (const id of seen) if (!BASE.some(m => m.id === id)) errs.push('extra move id ' + id);
console.log('files=' + files.length + ' rows=' + rows + ' uniqueIds=' + seen.size + ' base=' + BASE.length + ' errors=' + errs.length);
if (errs.length) { console.log(errs.slice(0, 30).join('\n')); process.exit(1); }
const readme = fs.readFileSync(path.join(DOCS, 'README.md'), 'utf8');
if (!readme.includes('| 合计 | — | 951 |')) errs.push('README total mismatch');
const vfxPath = path.join(ROOT, 'data', 'generated', 'vfx_descriptions_zh.json');
if (!fs.existsSync(vfxPath)) errs.push('missing data/generated/vfx_descriptions_zh.json');
else {
  const vfxMap = JSON.parse(fs.readFileSync(vfxPath, 'utf8'));
  for (const m of BASE) if (!vfxMap[m.id] || !vfxMap[m.id].summary) errs.push('missing vfx desc ' + m.id);
}
for (const f of files) if (!readme.includes('(' + './' + f + ')')) errs.push('README missing link ' + f);
if (errs.length) { console.log(errs.join('\n')); process.exit(1); }
console.log('README links OK; verify passed');
