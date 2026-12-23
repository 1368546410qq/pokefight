'use strict';
const fs = require('fs');
const path = require('path');
const C = require('./common.cjs');
const CL = require('./classify.cjs');
const NT = require('./notes.cjs');
const SP = require('./special.cjs');

const ROOT = path.resolve(__dirname, '..', '..');
const CACHE = path.join(__dirname, '.cache');
const DOCS = path.join(ROOT, 'docs', 'moves_desgin');

const ARCH_ZH = {
  melee_strike:'近战打击', dash_attack:'突进/瞬切', projectile:'弹道', aoe_ground:'范围地面爆发', beam_channel:'光束/引导',
  counter_stance:'条件反制/架势', shield_guard:'防御/护盾', invuln_phase:'二段蓄力不可选中', buff_status:'强化/回复/异常',
  field_hazard:'场地/天气/陷阱', pivot_switch:'游击换人', custom_script:'专属脚本'
};

// generation buckets by num
const GENS = [
  { key:'01-gen1', name:'第一世代', range:[1,165] },
  { key:'02-gen2', name:'第二世代', range:[166,251] },
  { key:'03-gen3', name:'第三世代', range:[252,354] },
  { key:'04-gen4', name:'第四世代', range:[355,468] },
  { key:'05-gen5', name:'第五世代', range:[469,559] },
  { key:'06-gen6', name:'第六世代', range:[560,621] },
  { key:'07-gen7', name:'第七世代（含 Z 招式）', range:[622,741] },
  { key:'08-gen8', name:'第八世代（含极巨招式）', range:[742,850] },
  { key:'09-gen9', name:'第九世代', range:[851,920] },
  { key:'10-gmax', name:'超极巨招式', range:[1000,1000] }
];

function buildFacts() {
  const facts = [];
  for (const m of C.MOVES) {
    const o = C.OVERRIDES[m.id] || {};
    const arch = CL.archetypeOf(m);
    const auto = NT.composeAuto(m);
    const sp = SP.specialNote(m);
    let note = o.note || C.BESPOKE[m.id] || sp || auto.text;
    let source = o.note ? 'override' : (C.BESPOKE[m.id] ? 'bespoke' : (sp ? 'special' : 'auto'));
    const needsBespoke = !o.note && !C.BESPOKE[m.id] && !sp && !!(auto.rest && auto.rest.length > 1);
    facts.push({
      id: m.id, zh: C.NAMES[m.id] ? C.NAMES[m.id].zh : '', num: m.num,
      type: m.type, typeZh: C.TYPE_ZH[m.type] || m.type, category: m.category, basePower: m.basePower, basePP: m.basePP,
      effectivePP: C.effPP(m), cooldownSec: C.cooldownSec(m), priority: m.priority, accuracy: m.accuracy, target: m.target,
      flags: m.flags, effects: m.effects, description: m.description,
      gmaxEffect: C.NAMES[m.id] ? C.NAMES[m.id].gmaxEffect || '' : '', gmaxSpecies: C.NAMES[m.id] ? C.NAMES[m.id].gmaxSpecies || '' : '',
      archetype: arch, archetypeZh: ARCH_ZH[arch] || arch,
      mode: CL.targetingOf(m).mode, chargeTimeSec: CL.chargeOf(m), hitLayer: CL.heightOf(m), targetScope: CL.targetScopeOf(m),
      note: note, noteSource: source, needsBespoke: needsBespoke, rest: auto.rest, autoText: auto.text
    });
  }
  return facts;
}

function writeFacts(facts) {
  fs.mkdirSync(CACHE, { recursive: true });
  fs.writeFileSync(path.join(CACHE, 'facts.json'), JSON.stringify(facts, null, 1));
  const missing = facts.filter(f => f.needsBespoke).map(f => f.id);
  fs.writeFileSync(path.join(CACHE, 'bespoke_ids.json'), JSON.stringify(missing, null, 1));
  const stats = {};
  for (const f of facts) stats[f.archetype] = (stats[f.archetype] || 0) + 1;
  console.log('facts', facts.length, 'needsBespoke', missing.length, 'override', facts.filter(f=>f.noteSource==='override').length, 'bespoke', facts.filter(f=>f.noteSource==='bespoke').length);
  console.log('archetypes', JSON.stringify(stats));
}

const cmd = process.argv[2] || '--facts';
const facts = buildFacts();
if (cmd === '--facts') { writeFacts(facts); }
if (cmd === '--emit') {
  const vfxMap = require('./vfx.cjs').writeVfxMap(facts);
  for (const f of facts) f.vfxSummary = vfxMap[f.id].summary;
  writeFacts(facts);
  require('./emit.cjs').emitDirs(facts, GENS, ARCH_ZH);
  require('./readme.cjs').writeReadme(facts, GENS, ARCH_ZH);
  console.log('docs & vfx_descriptions_zh.json emitted');
}