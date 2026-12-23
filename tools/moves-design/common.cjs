'use strict';
const fs = require('fs');
const path = require('path');

const ROOT = path.resolve(__dirname, '..', '..');
const MOVES = JSON.parse(fs.readFileSync(path.join(ROOT, 'data', 'generated', 'moves_base.json'), 'utf8'));
const NAMES = JSON.parse(fs.readFileSync(path.join(__dirname, 'data', 'names_zh.json'), 'utf8'));
const OVERRIDES = JSON.parse(fs.readFileSync(path.join(__dirname, 'overrides.json'), 'utf8'));
const BESPOKE_PATH = path.join(__dirname, 'notes_bespoke.json');
const BESPOKE = fs.existsSync(BESPOKE_PATH) ? JSON.parse(fs.readFileSync(BESPOKE_PATH, 'utf8')) : {};

const TYPE_ZH = { Normal:'一般', Fighting:'格斗', Flying:'飞行', Poison:'毒', Ground:'地面', Rock:'岩石', Bug:'虫', Ghost:'幽灵', Steel:'钢', Fire:'火', Water:'水', Grass:'草', Electric:'电', Psychic:'超能力', Ice:'冰', Dragon:'龙', Dark:'恶', Fairy:'妖精', Stellar:'星晶' };
const CAT_ZH = { Physical:'物理', Special:'特殊', Status:'变化' };
const STAT_ZH = { atk:'攻击', def:'防御', spa:'特攻', spd:'特防', spe:'速度', accuracy:'命中率', evasion:'闪避率' };
const STATUS_ZH = { brn:'灼伤', par:'麻痹', slp:'睡眠', frz:'冰冻', psn:'中毒', tox:'剧毒' };
const VOL_ZH = {
  confusion:'混乱', flinch:'畏缩', attract:'着迷', curse:'诅咒', destinybond:'同命', disable:'定身法', encore:'再来一次',
  imprison:'封印', leechseed:'寄生种子', nightmare:'恶梦', perishsong:'灭亡之歌', yawn:'哈欠', taunt:'挑衅', torment:'无理取闹',
  healblock:'回复封锁', substitute:'替身', protect:'守住', endure:'挺住', kingsshield:'王者盾牌', spikyshield:'尖刺防守',
  banefulbunker:'碉堡', obstruct:'拦堵', burningbulwark:'火焰守护', silktrap:'线阱', maxguard:'极巨防壁', ingrain:'扎根',
  aquaring:'水流环', magnetrise:'电磁飘浮', smackdown:'击落', telekinesis:'意念移物', powder:'粉尘', focusenergy:'聚气',
  dragoncheer:'龙之声援', helpinghand:'帮助', followme:'看我嘛', ragepowder:'愤怒粉', spotlight:'聚光灯', foresight:'识破',
  miracleeye:'奇迹之眼', gastroacid:'胃液', embargo:'查封', healblock2:'回复封锁', noretreat:'背水一战', octolock:'缠身',
  partiallytrapped:'束缚', tarshot:'焦油射击', bide:'忍耐', charge:'蓄电', stockpile:'蓄力', minimize:'缩小', defensecurl:'变圆',
  powershift:'力量变换', powertrick:'力量戏法', electrify:'带电', saltcure:'盐腌', syrupbomb:'糖浆炸弹', sparklingaria:' sparkling',
  laserfocus:'激光聚焦', snatch:'抢夺', magiccoat:'魔法反射', grudge:'怨恨', laserfocus2:'激光聚焦', uproar:'吵闹'
};
const WEATHER_ZH = { sunnyday:'大晴天', RainDance:'下雨', Sandstorm:'沙暴', hail:'冰雹', snowscape:'下雪' };
const TERRAIN_ZH = { electricterrain:'电气场地', grassyterrain:'青草场地', mistyterrain:'薄雾场地', psychicterrain:'精神场地' };
const SIDE_ZH = { reflect:'反射壁', lightscreen:'光墙', auroraveil:'极光幕', safeguard:'神秘守护', mist:'白雾', tailwind:'顺风', luckychant:'幸运咒语', craftyshield:'戏法防守', wideguard:'广域防守', quickguard:'快速防守', matblock:'掀榻榻米', spikes:'撒菱', stealthrock:'隐形岩', toxicspikes:'毒菱', stickyweb:'黏黏网' };

function fmtNum(x) { return String(Math.round(x * 1000) / 1000); }
function secs(x) { return fmtNum(x) + 's'; }
function pct(x) { return fmtNum(x) + '%'; }

function boostVerb(boosts) {
  const up = [], down = [];
  for (const k of Object.keys(boosts)) {
    const v = boosts[k];
    if (v > 0) up.push([STAT_ZH[k] || k, v]);
    if (v < 0) down.push([STAT_ZH[k] || k, -v]);
  }
  const seg = (arr, word) => arr.map(function (a) { return a[0] + word + ' ' + a[1] + ' 级'; }).join('，');
  return [seg(up, '提高'), seg(down, '降低')].filter(Boolean).join('，');
}
function boostShort(boosts) {
  return Object.keys(boosts).map(function (k) { const v = boosts[k]; return (STAT_ZH[k] || k) + ' ' + (v > 0 ? '+' : '') + v; }).join('、');
}
function volText(v) { return VOL_ZH[v] || v; }
function statusPhrase(st) { return '陷入' + (STATUS_ZH[st] || st); }

// ---------- baseline (auto inherited number column) ----------
function effPP(m) { return m.basePP === 1 ? 1 : Math.round(m.basePP * 1.6 * 100) / 100; }
const CD_BY_EFF = { 64: 0.94, 56: 1.07, 48: 1.25, 40: 1.5, 32: 1.875, 24: 2.5, 16: 3.75, 8: 7.5 };
function cooldownSec(m) { if (m.basePP === 1) return 30; return CD_BY_EFF[effPP(m)] || Math.round(60 / effPP(m) * 100) / 100; }

function baselineText(m) {
  const typeZh = TYPE_ZH[m.type] || m.type;
  const cat = CAT_ZH[m.category] || m.category;
  let bp;
  if (m.category === 'Status') bp = '威力 —';
  else if (m.effects.isZ && m.basePower <= 1) bp = '威力 特殊（按原招式 Z 威力映射）';
  else if (m.effects.isMax && m.basePower === 10) bp = '威力 由原招式映射';
  else if (m.basePower > 0) bp = '威力 ' + m.basePower;
  else bp = '威力 变化';
  const lines = [];
  lines.push(typeZh + ' · ' + cat + ' · ' + bp);
  if (m.basePP === 1) lines.push('PP 1→1 · 独立冷却 30s');
  else lines.push('PP ' + m.basePP + '→' + effPP(m) + ' · CD ' + secs(cooldownSec(m)));
  lines.push('先制 ' + (m.priority > 0 ? '+' : '') + m.priority + ' · ' + (m.accuracy === true ? '命中 必中' : '命中 ' + m.accuracy));
  let extra = '';
  if (m.effects.isZ) extra = 'Z 招式（单局限 1 次）';
  if (m.effects.isMax) extra = m.effects.isMax === true ? '极巨招式（极巨化专属冷却）' : '超极巨招式（极巨化专属冷却）';
  return lines.join('  \n') + (extra ? '  \n' + extra : '');
}

module.exports = { MOVES, NAMES, OVERRIDES, BESPOKE, TYPE_ZH, CAT_ZH, STAT_ZH, STATUS_ZH, VOL_ZH, WEATHER_ZH, TERRAIN_ZH, SIDE_ZH, fmtNum, secs, pct, boostVerb, boostShort, volText, statusPhrase, effPP, cooldownSec, baselineText };