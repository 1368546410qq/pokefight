'use strict';
const C = require('./common.cjs');
const { WEATHER_ZH, TERRAIN_ZH, SIDE_ZH, TYPE_ZH } = C;

const Z_EFFECT = {
  '10000000voltthunderbolt':'极高要害率（击中要害率 +2 级）',
  catastropika:'无附加效果',
  clangoroussoulblaze:'自身攻击、防御、特攻、特防、速度各 +1 级',
  extremeevoboost:'自身攻击、防御、特攻、特防、速度各 +2 级',
  genesissupernova:'命中后展开精神场地（5 回合）',
  guardianofalola:'造成目标当前 HP 3/4 的固定伤害',
  lightthatburnsthesky:'自身攻击高于特攻时按物理结算，并无视目标特性',
  maliciousmoonsault:'目标处于「缩小」状态时伤害 ×2',
  menacingmoonrazemaelstrom:'无视目标的特性',
  oceanicoperetta:'无附加效果',
  pulverizingpancake:'无附加效果',
  searingsunrazesmash:'无视目标的特性',
  sinnerarrowraid:'无附加效果',
  sinisterarrowraid:'无附加效果',
  soulstealing7starstrike:'无附加效果',
  splinteredstormshards:'命中后清除场上的场地效果',
  stokedsparksurfer:'100% 概率使目标麻痹',
  letssnuggleforever:'无附加效果',
  '10,000,000voltthunderbolt':'极高要害率（击中要害率 +2 级）'
};

// Max move (极巨招式) effects by id
const MAX_EFFECT = {
  maxflare:'命中后展开大晴天（5 回合）',
  maxgeyser:'命中后展开下雨（5 回合）',
  maxhailstorm:'命中后展开冰雹（5 回合）',
  maxrockfall:'命中后展开沙暴（5 回合）',
  maxlightning:'命中后展开电气场地（5 回合）',
  maxmindstorm:'命中后展开精神场地（5 回合）',
  maxovergrowth:'命中后展开青草场地（5 回合）',
  maxstarfall:'命中后展开薄雾场地（5 回合）',
  maxknuckle:'命中后己方全体攻击 +1 级',
  maxooze:'命中后己方全体特攻 +1 级',
  maxsteelspike:'命中后己方全体防御 +1 级',
  maxquake:'命中后己方全体特防 +1 级',
  maxairstream:'命中后己方全体速度 +1 级',
  maxstrike:'命中后敌方全体速度 -1 级',
  maxflutterby:'命中后敌方全体特攻 -1 级',
  maxdarkness:'命中后敌方全体特防 -1 级',
  maxphantasm:'命中后敌方全体防御 -1 级',
  maxwyrmwind:'命中后敌方全体攻击 -1 级'
};
const MAXGUARD_NOTE = '极巨防壁：完全抵挡对手包括极巨招式在内的攻击，持续 1 回合；连续使出则容易失败。';

function normW(x) { return x.replace(/[\uff10-\uff19]/g, function (c) { return String.fromCharCode(c.charCodeAt(0) - 0xfee0); }).replace(/ＰＰ/g, 'PP').replace(/ＨＰ/g, 'HP'); }

function specialNote(m) {
  const fx = m.effects || {};
  const zh = C.NAMES[m.id] ? C.NAMES[m.id].zh : m.id;
  if (m.id.startsWith('hiddenpower')) {
    if (m.id === 'hiddenpower') return '觉醒力量：属性由使用者的个体值决定（本作拆分为 16 个属性变体分别配置）；命中造成特殊伤害（威力 60）。';
    return '觉醒力量的属性变体：固定为' + (TYPE_ZH[m.type] || m.type) + '属性（原版属性由个体值决定）；命中造成' + (TYPE_ZH[m.type] || m.type) + '属性特殊伤害（威力 60）。';
  }
  if (fx.isZ) {
    if (Z_EFFECT[m.id]) return 'Z 招式（单局限用 1 次，由对应 Z 纯晶触发）：' + Z_EFFECT[m.id] + '。';
    const mm = (m.description || '').match(/Raises the user's [^.]*\./);
    const rr = (m.description || '').match(/Raises the user's Atk\/Def\/SpAtk\/SpDef\/Spe by (\d+)\./);
    if (rr) return 'Z 招式（单局限用 1 次，由对应 Z 纯晶触发）：自身攻击、防御、特攻、特防、速度各 +' + rr[1] + ' 级。';
    if (/No additional effect/.test(m.description || '')) return 'Z 招式（单局限用 1 次，由对应 Z 纯晶触发）：将原招式升格为一次性高威力 Z 爆发，无附加效果。';
    return 'Z 招式（单局限用 1 次，由对应 Z 纯晶触发）：将原招式升格为一次性高威力 Z 爆发（基础威力由原招式的 Z 威力映射决定）。';
  }
  if (fx.isMax) {
    if (m.id === 'maxguard') return MAXGUARD_NOTE;
    const g = normW(C.NAMES[m.id] ? C.NAMES[m.id].gmaxEffect || '' : '');
    if (g) {
      const isG = fx.isMax !== true;
      return (isG ? '超极巨招式（超极巨化期间替换原招式，单场限 1 次极巨化）' : '极巨招式（极巨化期间替换原招式）') + '：伤害威力由原招式映射' + (m.basePower === 160 ? '（本招固定 160 威力）' : '') + '；' + g;
    }
    if (MAX_EFFECT[m.id]) {
      const mm = m.id === 'maxflare' ? 100 : 10;
      return '极巨招式（极巨化期间替换原招式）：伤害威力由原招式映射；' + MAX_EFFECT[m.id] + '。';
    }
    return '极巨招式（极巨化期间替换原招式）：伤害威力由原招式映射。';
  }
  return null;
}

module.exports = { specialNote, MAX_EFFECT, Z_EFFECT };