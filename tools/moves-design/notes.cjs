'use strict';
const C = require('./common.cjs');
const CL = require('./classify.cjs');
const { TYPE_ZH, CAT_ZH, STATUS_ZH, WEATHER_ZH, TERRAIN_ZH, SIDE_ZH, fmtNum, boostVerb, volText, statusPhrase } = C;

const SIDE_TEXT = {
  reflect:'展开「反射壁」（5 回合）：己方受到的物理伤害减半',
  lightscreen:'展开「光墙」（5 回合）：己方受到的特殊伤害减半',
  auroraveil:'展开「极光幕」（5 回合）：同时获得反射壁与光墙效果（需下雪）',
  safeguard:'展开「神秘守护」（5 回合）：己方不会陷入异常状态',
  mist:'展开「白雾」（5 回合）：己方能力不会被对方降低',
  tailwind:'展开「顺风」（4 回合）：己方速度 ×2',
  luckychant:'展开「幸运咒语」（5 回合）：己方不会被击中要害',
  craftyshield:'展开「戏法防守」（1 回合）：阻挡对方变化类招式',
  wideguard:'展开「广域防守」（1 回合）：阻挡对方的多目标招式',
  quickguard:'展开「快速防守」（1 回合）：阻挡对方的先制招式',
  matblock:'展开「掀榻榻米」（1 回合，仅出场首回合可用）：阻挡对方攻击招式',
  spikes:'在对方场地布设「撒菱」（最多 3 层）：换入的地面目标受伤',
  stealthrock:'在对方场地布设「隐形岩」：换入目标按岩石属性克制受伤',
  toxicspikes:'在对方场地布设「毒菱」（最多 2 层）：换入的地面目标中毒 / 2 层剧毒',
  stickyweb:'在对方场地布设「黏黏网」：换入的地面目标速度 -1'
};
const WEATHER_TEXT = {
  RainDance:'布设天气「下雨」（5 回合）：水属性招式 ×1.5、火属性招式 ×0.5、打雷/暴风必中',
  sunnyday:'布设天气「大晴天」（5 回合）：火属性招式 ×1.5、水属性招式 ×0.5、日光束免蓄力',
  Sandstorm:'布设天气「沙暴」（5 回合）：岩石/地面/钢属性特防 ×1.5，其余每回合损 1/16 HP',
  hail:'布设天气「冰雹」（5 回合）：每回合对非冰属性造成 1/16 HP 伤害',
  snowscape:'布设天气「下雪」（5 回合）：冰属性防御 ×1.5、暴风雪必中、极光幕可用'
};
const TERRAIN_TEXT = {
  electricterrain:'展开「电气场地」（5 回合）：地面目标电属性招式 ×1.3、不会陷入睡眠',
  grassyterrain:'展开「青草场地」（5 回合）：地面目标草属性招式 ×1.3、每回合回复 1/16 HP、地震/重踏伤害减半',
  mistyterrain:'展开「薄雾场地」（5 回合）：地面目标不会陷入异常、龙属性招式伤害 ×0.5',
  psychicterrain:'展开「精神场地」（5 回合）：地面目标超能力招式 ×1.3、先制招式失效'
};

function composeAuto(m) {
  const fx = m.effects || {};
  let rest = (m.description || '').trim();
  rest = rest.replace(/Sp\. Def/g, 'SpDef').replace(/Sp\. Atk/g, 'SpAtk').replace(/Sp\.Def/g, 'SpDef').replace(/Sp\.Atk/g, 'SpAtk');
  const clauses = [];
  const extra = [];
  const at = (re, text) => {
    if (re.test(rest)) {
      rest = rest.replace(re, ' ').replace(/\s+/g, ' ').trim();
      if (text) extra.push(text);
      return true;
    }
    return false;
  };
  const take = (re, fn) => {
    const mm = rest.match(re);
    if (mm) { rest = rest.replace(mm[0], ' ').replace(/\s+/g, ' ').trim(); const t = fn(mm); if (t) extra.push(t); return true; }
    return false;
  };

  const isDmg = m.category !== 'Status';
  const typeZh = TYPE_ZH[m.type] || m.type;
  const catZh = CAT_ZH[m.category] || '';
  const allyTarget = m.target === 'adjacentAlly' || m.target === 'adjacentAllyOrSelf' || m.target === 'allySide' || m.target === 'allyTeam' || m.target === 'allies';
  const scopeWord = (m.target === 'self' ? '自身' : (allyTarget ? '队友' : (m.target === 'allAdjacentFoes' ? '敌方全体' : (m.target === 'allAdjacent' ? '周围全体' : '目标'))));

  if (isDmg) {
    const powerTxt = m.basePower > 0 ? '威力 ' + m.basePower : '威力 变化';
    const tgt = CL.isSpread(m) ? '范围内目标' : '目标';
    clauses.push('命中' + tgt + '造成' + typeZh + '属性' + catZh + '伤害（' + powerTxt + '）');
  }

  // ---- structured effects ----
  for (const s of (fx.secondaries || [])) {
    const ch = s.chance != null ? s.chance + '% 概率' : '';
    if (s.status) extra.push(ch + '使目标' + statusPhrase(s.status));
    if (s.volatileStatus === 'flinch') extra.push(ch + '使目标畏缩');
    else if (s.volatileStatus === 'confusion') extra.push(ch + '使目标混乱');
    else if (s.volatileStatus) extra.push(ch + '使目标陷入「' + volText(s.volatileStatus) + '」');
    if (s.boosts) extra.push(ch + '使目标' + boostVerb(s.boosts));
    if (s.self && s.self.boosts) extra.push(ch + '使自身' + boostVerb(s.self.boosts));
    if (s.self && s.self.volatileStatus) extra.push(ch + '使自身进入「' + volText(s.self.volatileStatus) + '」');
  }
  if (fx.status) extra.push('命中使目标' + statusPhrase(fx.status));
  if (fx.boosts) extra.push(scopeWord + boostVerb(fx.boosts));
  if (fx.volatileStatus) extra.push('命中使目标进入「' + volText(fx.volatileStatus) + '」');
  if (fx.self) {
    if (fx.self.boosts) extra.push('自身' + boostVerb(fx.self.boosts));
    if (fx.self.volatileStatus === 'mustrecharge') extra.push('使用后进入换气硬直（下一动无法行动）');
    else if (fx.self.volatileStatus === 'lockedmove') extra.push('连续攻击 2~3 回合，结束后自身混乱');
    else if (fx.self.volatileStatus === 'uproar') extra.push('持续吵闹 3 回合，期间双方无法入睡');
    else if (fx.self.volatileStatus === 'bide') extra.push('忍耐 2 回合，随后返还期间所受伤害的 2 倍');
    else if (fx.self.volatileStatus) extra.push('自身进入「' + volText(fx.self.volatileStatus) + '」');
    if (fx.self.sideCondition) extra.push(SIDE_TEXT[fx.self.sideCondition] || ('展开「' + (SIDE_ZH[fx.self.sideCondition] || fx.self.sideCondition) + '」'));
    if (fx.self.pseudoWeather === 'gravity') extra.push('展开「重力」（5 回合）：地面免疫失效、命中率 ×1.67');
  }
  if (fx.weather) extra.push(WEATHER_TEXT[fx.weather] || ('布设天气「' + (WEATHER_ZH[fx.weather] || fx.weather) + '」（5 回合）'));
  if (fx.terrain) extra.push(TERRAIN_TEXT[fx.terrain] || ('展开「' + (TERRAIN_ZH[fx.terrain] || fx.terrain) + '」（5 回合）'));
  if (fx.sideCondition) extra.push(SIDE_TEXT[fx.sideCondition] || ('布设「' + (SIDE_ZH[fx.sideCondition] || fx.sideCondition) + '」'));
  if (fx.selfSwitch) {
    if (isDmg) extra.push('命中后立刻换人（不消耗常规换人冷却）');
    else if (fx.selfSwitch === 'copyvolatile') extra.push('换人并把自身能力变化与部分状态传给接替者');
    else if (fx.selfSwitch === 'shedtail') extra.push('消耗 1/2 最大 HP 制造替身并换人');
    else extra.push('使用后立刻换人（不消耗常规换人冷却）');
  }
  if (fx.forceSwitch) extra.push('命中后强制目标换人');

  // ---- consume structured descriptions ----
  at(/No additional effect\.?/);
  at(/Hits adjacent Pokemon\.?/);
  at(/Hits adjacent foes\.?/);
  at(/Hits foe\(s\)\.?/);
  at(/User cannot move next turn\./);
  at(/Usually goes first\.?/);
  at(/Nearly always goes first\.?/);
  at(/This move does not check accuracy\.?/);
  at(/The user faints\.?/, '使用后自身倒下');
  at(/User faints\.?/, '使用后自身倒下');
  at(/No competitive use\.?/, '无战斗效果（纪念/演出招式）');

  // crit
  at(/Very high critical hit ratio\.?/, '极高要害率（击中要害率 +2 级）');
  at(/High critical hit ratio\.?/, '高要害率（击中要害率 +1 级）');
  at(/Always results in a critical hit\.?/, '必定击中要害');

  // multihit
  at(/Hits 2-5 times in one turn\./, '随机连击 2~5 次（每段独立判定命中）');
  take(/Hits (\d+)-(\d+) times in one turn\./, mm => '连击 ' + mm[1] + '~' + mm[2] + ' 次（每段独立判定命中）');
  take(/Hits (\d+) times in one turn\./, mm => '连击 ' + mm[1] + ' 次（每段独立判定命中）');
  at(/Hits twice\./, '连击 2 次（每段独立判定命中）');
  at(/Hits 3 times\. Each hit can miss, but power rises\./, '连击 3 次（每段独立判定命中，威力 10→20→30）');
  at(/Hits 10 times\. Each hit can miss\./, '连击 10 次（每段独立判定命中，威力 20）');

  // recoil / drain
  take(/Has (\d+%|1\/\d) recoil\./, mm => {
    let pct;
    if (mm[1].includes('/')) { const p = mm[1].split('/'); pct = Math.round(100 * Number(p[0]) / Number(p[1])); } else pct = Number(mm[1].replace('%', ''));
    return '反作用力：造成伤害的 ' + pct + '% 返还自身';
  });
  take(/User recovers (\d+)% of the damage dealt\./, mm => '回复造成伤害的 ' + mm[1] + '% HP');
  take(/User gains (1\/\d) HP inflicted\./, mm => '回复造成伤害的 ' + Math.round(100 / Number(mm[1].split('/')[1])) + '% HP');

  // stat-change sentences (consumed; clause comes from structure)
  at(/Raises the user's [^.]* by \d+\./);
  at(/Lowers the user's [^.]* by \d+\./);
  at(/Raises the target's [^.]* by \d+\./);
  at(/Lowers the target's [^.]* by \d+\./);
  at(/Raises the foe\(s\) [^.]* by \d+\./);
  at(/Lowers the foe\(s\) [^.]* by \d+\./);
  at(/Raises the foe's [^.]* by \d+\./);
  at(/Lowers the foe's [^.]* by \d+\./);
  at(/Raises an ally's [^.]* by \d+\./);
  at(/Lowers an ally's [^.]* by \d+\./);
  at(/Raises the user's and allies' [^.]* by \d+\./);
  at(/Raises the user's and ally's [^.]* by \d+\./);
  at(/Raises the [^.]* of all active [^.]* by \d+\./);

  // status sentences
  at(/Causes the target to fall asleep\./);
  at(/Paralyzes the target\./);
  at(/Burns the target\./);
  at(/Badly poisons the target\./);
  at(/Poisons the target\./);
  at(/Confuses the target\./);
  at(/Causes the target to become confused\./);
  at(/The target is infatuated\./);


  // ---- generic stat-change consume (relaxed) ----
  at(/(Raises|Lowers) (the )?(user|target|foe)(\(s\)|'s)? [^.]* by \d+\./);
  at(/(Raises|Lowers) (the )?(user|target|foe)(\(s\)|'s)? [^.]* by \d+; \d+ in (Sun|Rain|Snow)\./);

  // ---- field / weather / terrain descriptions (clause already from structure) ----
  if (fx.weather || fx.terrain || fx.sideCondition || (fx.self && (fx.self.sideCondition || fx.self.pseudoWeather))) {
    at(/For \d+ turns, [^.]*\./);
    at(/\d+ turns\. [^.]*\./);
    at(/Protects (allies|user) from [^.]*\./);
    at(/Summons (Reflect|Light Screen|Aurora Veil|Rain|Sun|Sandstorm|Hail|Snow)\./);
    at(/Starts (Snow|Rain|Sun|Sandstorm|Hail)\./);
    at(/Snow only\./);
    at(/Can't miss in (rain|Snow)\.?/);
  }
  at(/Can't miss in rain\.?/, '雨天必中');
  at(/Can't miss in Snow\.?/, '下雪时必中');

  // ---- common special phrases ----
  at(/User recovers 1\/16 max HP per turn\./, '每回合回复 1/16 最大 HP');
  take(/Traps and damages the target for (\d+)-(\d+) turns\./, mm => '束缚目标 ' + mm[1] + '~' + mm[2] + ' 回合，每回合造成 1/8 最大 HP 伤害');
  at(/Prevents the target from switching out\./, '命中使目标无法换人');
  at(/Forces the target to switch to a random ally\./);
  at(/OHKOs the target\. Fails if user is a lower level\./, '一击必杀：命中直接击倒目标（原版：目标等级高于自身时失败）');
  at(/Does damage equal to the user's level\./, '造成等于自身等级的固定伤害（无视攻防）');
  take(/Does damage equal to (\d+)\/(\d+) target's current HP\./, mm => '造成目标当前 HP ' + mm[1] + '/' + mm[2] + ' 的固定伤害');
  at(/Always leaves the target with at least 1 HP\./, '至少为目标保留 1 HP（不会直接击倒）');
  at(/User loses 50% max HP\./, '自身损失 50% 最大 HP');
  at(/User loses 33% of its max HP\./, '自身损失 33% 最大 HP');
  take(/User loses (\d+)% of its max HP\./, mm => '自身损失 ' + mm[1] + '% 最大 HP');
  at(/User is hurt by 50% of its max HP if it misses\./, '未命中时自身损失 50% 最大 HP');
  take(/Heals the user by (\d+)% of its max HP\./, mm => '回复自身 ' + mm[1] + '% 最大 HP');
  take(/Heals the target by (\d+)% of its max HP\./, mm => '回复目标 ' + mm[1] + '% 最大 HP');
  at(/Heals the user by a weather-dependent amount\./, '按天气回复自身 HP：晴天 2/3、无天气 1/2、沙暴/冰雹/下雪 1/4');
  at(/Cures the user's party of all status conditions\./, '治愈己方全队异常状态');
  at(/Eliminates all stat changes\./, '清除场上所有能力变化');
  at(/User's next move will not miss the target\./, '自身下一次招式必中（锁定目标）');
  at(/User takes 1\/4 its max HP to put in a substitute\./, '消耗自身 1/4 最大 HP 制造替身');
  at(/User sleeps 2 turns and restores HP and status\./, '自身陷入睡眠 2 回合，回复全部 HP 并治愈异常状态');
  at(/Revives a fainted Pokemon to 50% HP\./, '复活 1 只倒下的队友并回复其 50% HP');
  at(/User faints\. Next hurt Pokemon is fully healed\./, '自身倒下，接替登场的队友回复全部 HP');
  at(/User faints\. Next hurt Pkmn is cured, max HP\/PP\./, '自身倒下，接替登场的队友回复全部 HP 并治愈异常状态');
  at(/If an opponent knocks out the user, it also faints\./, '同命：若自身被对手击倒，则击倒者一同倒下');
  at(/All active Pokemon will faint in 3 turns\./, '场上所有宝可梦 3 回合后同时倒下');
  at(/User switches, passing stat changes and more\./, '换人并把自身能力变化与部分状态传给接替者');
  at(/User switches its held item with the target's\./, '命中后与目标交换携带道具');
  at(/Hits (the )?foe\(s\)\.?/);
  at(/Attacks twice in a row\./);
  at(/Hits all adjacent Pokemon\./);
  at(/Hits all adjacent foes\./);
  at(/Hits every Pokemon on the field\./);

  // chance sentences (secondaries)
  const chanceRe = /\d+% chance to [^.]*\./;
  let guard = 0;
  while (chanceRe.test(rest) && guard++ < 5) { rest = rest.replace(chanceRe, ' ').trim(); }
  rest = rest.replace(/\s+/g, ' ').trim();

  return { text: clauses.concat(extra).join('；'), rest: rest };
}
module.exports = { composeAuto, SIDE_TEXT, WEATHER_TEXT, TERRAIN_TEXT };