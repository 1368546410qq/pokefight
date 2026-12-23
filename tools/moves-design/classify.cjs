'use strict';
const fs = require('fs');
const path = require('path');
const C = require('./common.cjs');
const { MOVES, NAMES, OVERRIDES, BESPOKE, TYPE_ZH, CAT_ZH, STAT_ZH, STATUS_ZH, fmtNum, secs, boostVerb, boostShort, volText, baselineText } = C;

// ================= classification =================
const SHIELD_IDS = new Set(['protect','detect','endure','kingsshield','banefulbunker','spikyshield','obstruct','burningbulwark','silktrap','maxguard','wideguard','quickguard','craftyshield','matblock']);
const COUNTER_IDS = new Set(['suckerpunch','counter','mirrorcoat','metalburst','bide','comeuppance','thunderclap','upperhand']);
const INVULN_IDS = new Set(['fly','dig','dive','bounce','phantomforce','shadowforce','skydrop']);
const DASH_EXTRA = new Set(['aerialace','dragonclaw','flareblitz','doubleedge','bravebird','wildcharge','volttackle','headlongrush','wavecrash','xscissor','firstimpression','fakeout','jetpunch','accelerock','aquajet','bulletpunch','extremespeed','machpunch','quickattack','shadowsneak','vacuumwave','iceshard','wickedblow','smartstrike','psyshieldbash','skittersmack','tripleaxel']);
const FIELD_EXTRA = new Set(['trickroom','gravity','magicroom','wonderroom','mudsport','iondeluge','watersport','fairylock','haze']);
const CUSTOM_IDS = new Set(['transform','sketch','metronome','mimic','mirrormove','copycat','assist','sleeptalk','snatch','magiccoat','mefirst','naturepower','camouflage','conversion','conversion2','reflecttype','roleplay','skillswap','entrainment','doodle','trick','switcheroo','bestow','fling','present','perishsong','destinybond','futuresight','doomdesire','wish','healingwish','lunardance','revivalblessing','substitute','rest','curse','instruct','afteryou','quash','allyswitch','powersplit','guardsplit','powerswap','guardswap','heartswap','speedswap','psychup','recycle','stockpile','spitup','swallow','purify','psychoshift','powertrick','powershift','gearup','magneticflux','flowershield','teatime','courtchange','laserfocus','taunt','torment','disable','encore','spite','grudge','imprison','healblock','yawn','nightmare','lockon','mindreader','foresight','odorsleuth','miracleeye']);
const GROUND_ONLY_IDS = new Set(['earthquake','bulldoze','magnitude','fissure','spikes','toxicspikes','stickyweb','stealthrock']);
const ANTI_AIR_IDS = new Set(['thunder','hurricane','gust','twister','skyuppercut','smackdown','thousandarrows']);
const ANTI_BURROW_IDS = new Set(['earthquake','magnitude']);
const ANTI_DIVE_IDS = new Set(['surf','whirlpool']);
const HAZARD_IDS = new Set(['spikes','toxicspikes','stickyweb','stealthrock']);
const SPREAD_TARGETS = new Set(['allAdjacent','allAdjacentFoes','all']);

function isSpread(m) { return SPREAD_TARGETS.has(m.target); }
function isDamage(m) { return m.category !== 'Status'; }

function windup(priority, power) {
  if (priority >= 4) return 0.06;
  if (priority === 3) return 0.15;
  if (priority === 2) return 0.22;
  if (priority === 1) return 0.30;
  if (priority === 0) return power >= 120 ? 0.85 : power >= 80 ? 0.60 : 0.45;
  return priority >= -3 ? (8 - priority * 2) / 10 : (6 - priority * 2) / 10;
}
function wheelScale(acc) {
  if (acc === true || acc === 100) return 1;
  if (acc >= 90) return 0.85;
  if (acc >= 80) return 0.7;
  if (acc >= 70) return 0.55;
  return 0.35;
}

function hasFieldEffect(m) {
  const fx = m.effects || {};
  if (m.category !== 'Status') return false;
  if (FIELD_EXTRA.has(m.id)) return true;
  if (fx.weather || fx.terrain) return true;
  if (fx.sideCondition && !SHIELD_IDS.has(m.id)) return true;
  return false;
}

function archetypeOf(m) {
  const fx = m.effects || {};
  if (m.id in OVERRIDES && OVERRIDES[m.id].archetype) return OVERRIDES[m.id].archetype;
  if (fx.isZ) return 'custom_script';
  if (fx.isMax) return 'custom_script';
  if (SHIELD_IDS.has(m.id)) return 'shield_guard';
  if (COUNTER_IDS.has(m.id)) return 'counter_stance';
  if (INVULN_IDS.has(m.id)) return 'invuln_phase';
  if (m.flags.includes('recharge')) return 'beam_channel';
  if (['solarbeam','solarblade','electroshot','meteorbeam','freezeshock','iceburn'].includes(m.id)) return 'beam_channel';
  if (fx.selfSwitch) return 'pivot_switch';
  if (hasFieldEffect(m)) return 'field_hazard';
  if (CUSTOM_IDS.has(m.id)) return 'custom_script';
  if (m.category === 'Status') return 'buff_status';
  if (isSpread(m)) return 'aoe_ground';
  if (m.flags.includes('contact')) {
    if (m.priority > 0 || DASH_EXTRA.has(m.id)) return 'dash_attack';
    return 'melee_strike';
  }
  return 'projectile';
}

function targetScopeOf(m) {
  const o = OVERRIDES[m.id] || {};
  if (o.targetScope) return o.targetScope;
  const t = m.target;
  if (t === 'allAdjacent' || t === 'all') return 'all_adjacent';
  if (t === 'allAdjacentFoes' || t === 'foeSide') return 'all_enemies';
  if (t === 'allySide' || t === 'allyTeam' || t === 'allies') return 'ally_side';
  if (t === 'self' || t === 'adjacentAlly' || t === 'adjacentAllyOrSelf') return 'ally_target';
  return 'single_enemy';
}

function targetingOf(m) {
  const o = OVERRIDES[m.id] || {};
  let mode = o.mode;
  const acc = m.accuracy;
  if (!mode) {
    if (HAZARD_IDS.has(m.id)) mode = 'ground_circle';
    else if (m.category === 'Status' && m.target === 'allAdjacentFoes') mode = 'cone_sector';
    else if (m.category === 'Status' && m.target === 'allAdjacent') mode = 'self_ring';
    else if (m.category === 'Status' && (m.target === 'self' || m.target === 'allySide' || m.target === 'allyTeam' || m.target === 'allies' || m.target === 'foeSide' || m.target === 'all')) mode = 'self_instant';
    else if (hasFieldEffect(m)) mode = 'self_instant';
    else if (CUSTOM_IDS.has(m.id) && m.category === 'Status' && m.target !== 'normal') mode = 'self_instant';
    else if (isSpread(m) && isDamage(m)) mode = m.target === 'allAdjacent' ? 'self_ring' : 'ground_circle';
    else if (m.id === 'thunder') mode = 'ground_circle';
    else if (acc === true) mode = 'auto_lock_range';
    else if (m.flags.includes('contact')) mode = (archetypeOf(m) === 'dash_attack' ? 'line_skillshot' : 'cone_sector');
    else mode = 'line_skillshot';
  }
  const spread = isSpread(m) && isDamage(m);
  const autoLock = o.autoLock !== undefined ? o.autoLock : (mode === 'auto_lock_range');
  const scale = o.accuracyScaleFactor !== undefined ? o.accuracyScaleFactor : wheelScale(acc);
  let range = o.range;
  if (range === undefined) {
    if (mode === 'self_instant') range = 0;
    else if (mode === 'self_ring') range = 9;
    else if (HAZARD_IDS.has(m.id)) range = 12;
    else if (spread) range = 9;
    else if (mode === 'cone_sector') range = m.category === 'Status' ? 6 : 2;
    else if (m.flags.includes('contact')) range = 7;
    else range = 12;
  }
  let radius = o.radius;
  if (radius === undefined) {
    if (mode === 'self_instant') radius = 0;
    else if (mode === 'self_ring') radius = range;
    else if (HAZARD_IDS.has(m.id)) radius = 3;
    else if (mode === 'ground_circle') radius = Math.max(1, Math.round(range * scale * 0.4 * 10) / 10);
    else if (mode === 'cone_sector') radius = 1.5;
    else radius = 1;
  }
  const scatter = o.scatterRadius !== undefined ? o.scatterRadius : (acc === 70 ? 0.35 : 0);
  return { mode, autoLock, scale, range, radius, scatter, spread };
}

function chargeOf(m) {
  const o = OVERRIDES[m.id] || {};
  if (o.chargeTimeSec !== undefined) return o.chargeTimeSec;
  return windup(m.priority, m.basePower);
}

function moveModeOf(m) {
  const o = OVERRIDES[m.id] || {};
  if (o.moveMode) return o.moveMode;
  if (INVULN_IDS.has(m.id) || ['solarbeam','solarblade','electroshot','meteorbeam','freezeshock','iceburn','skullbash','skyattack','razorwind','geomancy','skyattack','razorwind','bide'].includes(m.id)) return 'locked';
  if (isSpread(m) && isDamage(m)) return 'locked';
  if (m.category === 'Status' && (hasFieldEffect(m) || SHIELD_IDS.has(m.id))) return 'free_move';
  return 'slow_move';
}

function interruptOf(m) {
  const o = OVERRIDES[m.id] || {};
  if (o.interruptible) return o.interruptible;
  if (m.id === 'focuspunch') return 'cancel_on_hit';
  if (m.priority < 0) return 'super_armor';
  return 'interruptible';
}

function heightOf(m) {
  const o = OVERRIDES[m.id] || {};
  if (o.hitLayer) return o.hitLayer;
  if (ANTI_AIR_IDS.has(m.id)) return 'anti_air';
  if (GROUND_ONLY_IDS.has(m.id)) return 'ground_only';
  return 'low_air';
}
function bonusesOf(m) {
  const o = OVERRIDES[m.id] || {};
  if (o.bonusAgainstStates) return o.bonusAgainstStates;
  const arr = [];
  if (ANTI_BURROW_IDS.has(m.id)) arr.push({ state: 'burrowed', damageMultiplier: 2 });
  if (ANTI_DIVE_IDS.has(m.id)) arr.push({ state: 'diving', damageMultiplier: 2 });
  if (ANTI_AIR_IDS.has(m.id)) arr.push({ state: 'high_air', damageMultiplier: 2 });
  return arr;
}

const MODE_LABEL = { auto_lock_range:'必中自动锁（auto_lock_range）', line_skillshot:'直线弹道（line_skillshot）', cone_sector:'前方扇形（cone_sector）', ground_circle:'落点圆圈（ground_circle）', self_ring:'自身扩散环（self_ring）', self_instant:'自身/全局即时（self_instant）' };
const MOVE_MODE_LABEL = { locked:'locked（原地定身）', slow_move:'slow_move（慢速走位 30~50%）', free_move:'free_move（自由移动）' };
const INTERRUPT_LABEL = { interruptible:'interruptible（可被畏缩/重击打断）', super_armor:'super_armor（霸体减伤不打断）', cancel_on_hit:'cancel_on_hit（受击即取消）' };

function wheelText(m) {
  const t = targetingOf(m);
  const acc = m.accuracy;
  const bits = [];
  bits.push(MODE_LABEL[t.mode]);
  if (t.mode === 'auto_lock_range') bits.push('射程 ' + fmtNum(t.range) + 'm 内自动锁定追踪，无散布');
  else if (t.mode === 'self_ring') bits.push('以自身为中心半径 ' + fmtNum(t.radius) + 'm 扩散');
  else if (t.mode === 'ground_circle') bits.push('指定落点（半径 ' + fmtNum(t.radius) + 'm' + (t.scatter > 0 ? '，偏移环 ±' + fmtNum(t.scatter) + 'm' : '') + '，射程 ' + fmtNum(t.range) + 'm）');
  else if (t.mode === 'line_skillshot') bits.push('射程 ' + fmtNum(t.range) + 'm，判定半宽 ' + fmtNum(t.radius) + 'm');
  else if (t.mode === 'cone_sector') bits.push('射程 ' + fmtNum(t.range) + 'm，张角按命中率缩放');
  else bits.push('无需瞄准');
  if (acc === true) bits.push(t.mode === 'auto_lock_range' ? '原版必中 → 自动锁定，走位不可甩开' : '原版必中 → 落点/判定无散布');
  else bits.push('命中 ' + acc + ' → 判定缩放 ×' + fmtNum(t.scale) + '（' + (acc >= 100 ? '标准宽裕' : acc >= 90 ? '中等精准' : acc >= 80 ? '偏窄/高技巧' : acc >= 70 ? '高风险窄判定' : '极小核心点') + '）');
  return bits.join('；');
}

function chargeText(m) {
  const ct = chargeOf(m);
  const mm = moveModeOf(m);
  const it = interruptOf(m);
  const o = OVERRIDES[m.id] || {};
  const ratio = o.dodgeCancelBeforeRatio !== undefined ? o.dodgeCancelBeforeRatio : (ct <= 0.1 ? 0 : 0.5);
  let tier = '';
  if (m.priority >= 4) tier = '先制 +' + m.priority + ' → 瞬发档';
  else if (m.priority === 3) tier = '先制 +3 → 极快档';
  else if (m.priority === 2) tier = '先制 +2 → 超快档';
  else if (m.priority === 1) tier = '先制 +1 → 快速档';
  else if (m.priority === 0) tier = '先制 0 → ' + (m.basePower >= 120 ? '重招式档' : m.basePower >= 80 ? '标准档' : '轻招式档');
  else tier = '先制 ' + m.priority + ' → 后手档';
  return '蓄力 ' + secs(ct) + '（' + tier + '）  \n' + MOVE_MODE_LABEL[mm] + '  \n' + INTERRUPT_LABEL[it] + (ratio > 0 ? '；蓄力前 ' + Math.round(ratio * 100) + '% 可闪避取消' : '；不可闪避取消');
}

function heightDoublesText(m) {
  const o = OVERRIDES[m.id] || {};
  const h = heightOf(m);
  const bonuses = bonusesOf(m);
  const scope = targetScopeOf(m);
  const spread = isSpread(m) && isDamage(m);
  const spreadMult = o.spreadMultiplier !== undefined ? o.spreadMultiplier : (spread ? 0.75 : 1);
  const parts = [];
  const layerDesc = { low_air:'常规高度，普通攻击均可命中（高空飞翔/潜地不可命中）', ground_only:'仅命中贴地目标；跳跃腾空最高段、飞行系/漂浮特性可规避', anti_air:'可命中高空目标，命中「飞翔」等高空格 +100% 伤害', anti_burrow:'可命中潜地目标并加伤', anti_dive:'可命中潜水目标并加伤' };
  let hl = '高度「' + h + '」— ' + (layerDesc[h] || '');
  if (bonuses.length) hl += '；加伤：' + bonuses.map(function (b) { return b.state + ' ×' + b.damageMultiplier; }).join('、');
  parts.push(hl);
  let d = '双打「' + scope + '」';
  if (scope === 'all_adjacent' && isDamage(m)) d += '（含队友，可误伤）';
  if (spread) d += '，命中 ≥2 目标 ' + fmtNum(spreadMult) + '× 分摊';
  if (scope === 'ally_side') d += '（己方全队）';
  if (scope === 'ally_target') d += '（自身/单友方）';
  parts.push(d);
  return parts.join('  \n');
}

module.exports = { SHIELD_IDS, COUNTER_IDS, INVULN_IDS, DASH_EXTRA, FIELD_EXTRA, CUSTOM_IDS, GROUND_ONLY_IDS, ANTI_AIR_IDS, ANTI_BURROW_IDS, ANTI_DIVE_IDS, HAZARD_IDS, archetypeOf, targetScopeOf, targetingOf, chargeOf, moveModeOf, interruptOf, heightOf, bonusesOf, wheelScale, windup, wheelText, chargeText, heightDoublesText, isSpread, isDamage };