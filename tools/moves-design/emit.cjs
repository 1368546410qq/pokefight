'use strict';
const fs = require('fs');
const path = require('path');
const C = require('./common.cjs');
const CL = require('./classify.cjs');
const VFX = require('./vfx.cjs');
const RAW = new Map(C.MOVES.map(m => [m.id, m]));
const BT = String.fromCharCode(96);
const CODE = (s) => BT + s + BT;

function esc(s) { return String(s == null ? '' : s).replace(/\|/g, '\\|').replace(/\r?\n/g, '<br>').replace(/ {2}<br>/g, '<br>'); }

function rowFor(f) {
  const name = '**' + (f.zh || f.id) + '**（' + CODE(f.id) + '）';
  const raw = RAW.get(f.id);
  const base = C.baselineText(raw);
  const arch = CODE(f.archetype) + '（' + f.archetypeZh + '）' + (f.effects.isZ ? ' · Z 招式' : f.effects.isMax ? (f.effects.isMax === true ? ' · 极巨招式' : ' · 超极巨招式') : '');
  const wheel = CL.wheelText(raw);
  const charge = CL.chargeText(raw);
  const hd = CL.heightDoublesText(raw);
  const vfx = f.vfxSummary || VFX.buildVfxEntry(f).summary;
  return '| ' + [name, esc(base), esc(arch), esc(wheel), esc(charge), esc(hd), esc(f.note), esc(vfx)].join(' | ') + ' |';
}

const HEADER = '| 技能名 (' + CODE('ID') + ') | 自动继承基准（属性·分类·威力 / PP→CD / 先制·命中） | 原型 (' + CODE('archetype') + ') | 轮盘 / 命中表现 | 蓄力与打断 | 立体高度 / 双打说明 | 即时战斗独特机制（忠实原版描述） | 特效与打击感说明 |\n| :--- | :--- | :--- | :--- | :--- | :--- | :--- | :--- |';

function emitDirs(facts, GENS, ARCH_ZH) {
  const ROOT = path.resolve(__dirname, '..', '..');
  const DOCS = path.join(ROOT, 'docs', 'moves_desgin');
  fs.mkdirSync(DOCS, { recursive: true });
  for (const g of GENS) {
    const rows = facts.filter(f => f.num >= g.range[0] && f.num <= g.range[1]).sort((a, b) => a.num - b.num || (a.id < b.id ? -1 : 1));
    const lines = [];
    lines.push('# ' + g.name + (g.range[0] === 1000 && g.range[1] === 1000 ? '（编号 #1000，共 33 条）' : '（招式 #' + g.range[0] + '–#' + g.range[1] + '）'));
    lines.push('');
    lines.push('> 共 ' + rows.length + ' 招。字段与规则见 [README](./README.md)；数据源 data/generated/moves_base.json、中文名 PokeAPI。');
    lines.push('');
    lines.push(HEADER);
    for (const f of rows) lines.push(rowFor(f));
    lines.push('');
    fs.writeFileSync(path.join(DOCS, g.key + '.md'), lines.join('\n'));
  }
}

module.exports = { emitDirs, rowFor, HEADER, esc, CODE };