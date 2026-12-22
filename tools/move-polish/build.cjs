// Produce ordinary move-import batches. Review and merge explicitly, never edit generated tables.
const { Dex } = require('../showdown-extractor/node_modules/pokemon-showdown');
const fs = require('node:fs');
const path = require('node:path');
const {profile, guards} = require('./profiles.cjs');
const usage = require('./usage.json');
const base = new Map(require('../../data/generated/moves_base.json').map(m=>[m.id,m]));
const defaults = new Map(require('../../data/generated/moves_realtime_fallback.json').map(m=>[m.id,m]));
const manual = new Set('aurasphere batonpass earthquake flipturn fly partingshot protect spikes stealthrock stickyweb suckerpunch thunder thunderbolt toxicspikes uturn'.split(' '));
const dash = new Set('aquajet quickattack extremespeed machpunch bulletpunch shadowsneak jetpunch accelerock firstimpression flareblitz doubleedge bravebird wildcharge volttackle headlongrush wavecrash xscissor psyshieldbash dragonrush takedown grassyglide'.split(' '));
const airborne = new Set('bounce skydrop'.split(' '));
const phases = new Set('dig dive phantomforce shadowforce'.split(' '));
const teamGuards = new Set('quickguard wideguard maxguard'.split(' '));
const delayed = new Set('futuresight doomdesire'.split(' '));
const batches = [[],[],[]];
function refine(m, dex, rt, vfx) {
  const id = m.id, row = {id, vfx};
  // The existing fifteen scripts have authored timestamps and collision rules.
  if (manual.has(id)) return row;
  const field = rt.archetype === 'field_hazard', status = m.category === 'Status';
  const charge = rt.chargeTimeSec;
  const rule = row.chargeRule = {
    moveMode: field || guards.has(id) ? 'free_move' : rt.chargeRule.moveMode,
    interruptible: id === 'focuspunch' ? 'cancel_on_hit' : m.priority < 0 ? 'super_armor' : 'interruptible',
    dodgeCancelBeforeRatio: charge <= .1 ? 0 : m.priority > 0 ? .35 : .5
  };
  let action = {...rt.timeline[1]};
  let recovery = m.flags.includes('recharge') ? .85 : status ? .22 : m.priority > 0 ? .18 :
    m.basePower >= 120 ? .4 : m.basePower < 65 ? .2 : .25;
  if (m.effects.isMax || m.effects.isZ) {
    row.archetype = 'custom_script';
    recovery = .25;
  } else if (guards.has(id)) {
    row.archetype = 'shield_guard';
    if (!teamGuards.has(id)) action = {atSec:charge, action:'guard', durationSec:1, repeatWindowSec:6};
  } else if (dash.has(id)) {
    row.archetype = 'dash_attack';
    row.targeting = {mode:'line_skillshot', autoLock:false, range:id === 'extremespeed' ? 8 : 7, radius:rt.targeting.accuracyScaleFactor};
    action.action = 'dash';
  } else if (vfx.preset === 'beam' || m.flags.includes('recharge')) {
    row.archetype = 'beam_channel';
  } else if (m.effects.selfSwitch) row.archetype = 'pivot_switch';
  else if (id === 'gravity' || id === 'haze') {
    row.archetype = 'field_hazard';
    action.action = 'apply_field';
  } else if (['counter','mirrorcoat','metalburst','comeuppance','bide'].includes(id)) {
    row.archetype = 'custom_script';
    row.targeting = {mode:'auto_lock_range', autoLock:true, range:12};
  }
  if (['hurricane','gust','twister','skyuppercut','smackdown','thousandarrows'].includes(id))
    row.verticality = {hitLayer:'anti_air', bonusAgainstStates:[{state:'high_air',damageMultiplier:2}]};
  if (id === 'magnitude') row.verticality = {bonusAgainstStates:[{state:'burrowed',damageMultiplier:2}]};
  if (['surf','whirlpool'].includes(id)) row.verticality = {bonusAgainstStates:[{state:'diving',damageMultiplier:2}]};
  if (rt.targeting.mode === 'cone_sector') row.targeting ??= {radius:+(1.5*rt.targeting.accuracyScaleFactor).toFixed(3)};
  const steps = [];
  if (airborne.has(id) || phases.has(id)) {
    row.archetype = 'invuln_phase';
    row.overrides = {chargeTimeSec:.25};
    row.targeting = {mode:'ground_circle', autoLock:false, range:12, radius:1.7};
    rule.moveMode = 'locked';
    if (airborne.has(id)) steps.push({atSec:.25, action:'takeoff',height:5}, {atSec:1.1,action:'dive'});
    else steps.push({atSec:.25, action:'vanish'});
    action = {atSec:1.4, action:'land'};
  } else if (delayed.has(id)) {
    row.targeting = {mode:'ground_circle', autoLock:false, range:12, radius:2.4};
    steps.push({atSec:charge,action:'warn',sunExtraSec:0,sunRadiusScale:1});
    action.atSec = charge + 1.5;
  } else if (id === 'hyperbeam' || id === 'gigaimpact' || id === 'meteorbeam') {
    rule.moveMode = 'locked';
    row.targeting = {range:14, radius:1.4};
  }
  if (m.category === 'Status' && ['recover','moonlight','morningsun','synthesis','slackoff','milkdrink','roost','shoreup','healorder','softboiled','lifedew','junglehealing','lunarblessing'].includes(id))
    action = {atSec:charge,action:'restore',fraction: dex.heal ? dex.heal[0]/dex.heal[1] : ['junglehealing','lunarblessing'].includes(id) ? .25 : .5};
  steps.push(action);
  row.timeline = [{atSec:0,action:'play_telegraph',shape:row.targeting?.mode ?? rt.targeting.mode}, ...steps,
    {atSec:+(action.atSec+recovery).toFixed(3),action:'end_recovery'}];
  return row;
}
if (!process.argv[2]) throw Error('Supply an empty batch directory');
const out = process.argv[2];
fs.mkdirSync(out,{recursive:true});
if (fs.readdirSync(out).length) throw Error('Expected an empty directory');
if (new Set(usage.map(m=>m.id)).size !== base.size || usage.length !== base.size) throw Error('Stale ranking');
usage.forEach(({id,ou,vgc},i)=>{
  const m = base.get(id), dex = Dex.moves.get(id), rt = defaults.get(id);
  if (!dex.exists || !m || !rt) throw Error(id);
  const batch = i < 100 ? 1 : ou+vgc > 0 ? 2 : 3;
  batches[batch-1].push(refine(m,dex,rt,profile(m,dex,rt,batch,i+1)));
});
batches.forEach((rows,i)=>{
  const name = 'batch-'+(i+1)+'.json';
  fs.writeFileSync(path.join(out,name), JSON.stringify(rows,null,2)+'\n');
  console.log(name, rows.length);
});
