'use strict';
const fs = require('fs');
const path = require('path');
const { Dex } = require('../showdown-extractor/node_modules/pokemon-showdown');
const {
  ABILITY_ZH_OVERRIDES,
  ITEM_ZH_OVERRIDES,
  TYPE_ZH,
  STAT_ZH,
  WEATHER_ZH,
  TERRAIN_ZH,
  STATUS_ZH,
} = require('./zh_overrides.cjs');

const ROOT = path.resolve(__dirname, '..', '..');
const CACHE = path.join(__dirname, '.cache');
const AB_OUT = path.join(ROOT, 'docs', 'abilities_desgin');
const IT_OUT = path.join(ROOT, 'docs', 'items_desgin');

function parseCsv(filePath) {
  const text = fs.readFileSync(filePath, 'utf8');
  const rows = [];
  let row = [], cur = '', inQ = false;
  for (let i = 0; i < text.length; i++) {
    const c = text[i];
    if (c === '"') {
      if (inQ && text[i + 1] === '"') { cur += '"'; i++; }
      else inQ = !inQ;
    } else if (c === ',' && !inQ) {
      row.push(cur); cur = '';
    } else if ((c === '\n' || c === '\r') && !inQ) {
      if (c === '\r' && text[i + 1] === '\n') i++;
      row.push(cur); cur = '';
      if (row.length > 1 || row[0] !== '') rows.push(row);
      row = [];
    } else {
      cur += c;
    }
  }
  if (cur !== '' || row.length) { row.push(cur); rows.push(row); }
  const hdr = rows[0];
  return rows.slice(1).map(r => {
    const o = {};
    for (let i = 0; i < hdr.length; i++) o[hdr[i]] = r[i] || '';
    return o;
  });
}

const norm = s => String(s || '').toLowerCase().replace(/[^a-z0-9]/g, '');
const cleanText = s => String(s || '').replace(/\r?\n/g, ' ').replace(/\s+/g, ' ').trim();
const esc = s => cleanText(s).replace(/\|/g, '\\|');

function loadPokeApiMaps() {
  // Abilities zh-Hans names + latest zh-Hans flavor_text
  const abCsv = parseCsv(path.join(CACHE, 'abilities.csv'));
  const abNames = parseCsv(path.join(CACHE, 'ability_names.csv'));
  const abFlavors = parseCsv(path.join(CACHE, 'ability_flavor_text.csv'));
  const abNameById = new Map();
  for (const r of abNames) if (r.local_language_id === '12') abNameById.set(r.ability_id, r.name);
  const abFlavorById = new Map();
  for (const r of abFlavors) {
    if (r.language_id === '12') {
      const vg = parseInt(r.version_group_id, 10) || 0;
      const prev = abFlavorById.get(r.ability_id);
      if (!prev || vg >= prev.vg) abFlavorById.set(r.ability_id, { vg, text: cleanText(r.flavor_text) });
    }
  }
  const abZhName = new Map();
  const abZhFlavor = new Map();
  for (const r of abCsv) {
    const key = norm(r.identifier);
    if (abNameById.has(r.id)) abZhName.set(key, abNameById.get(r.id));
    if (abFlavorById.has(r.id)) abZhFlavor.set(key, abFlavorById.get(r.id).text);
  }

  // Items zh-Hans names + latest zh-Hans flavor_text
  const itCsv = parseCsv(path.join(CACHE, 'items.csv'));
  const itNames = parseCsv(path.join(CACHE, 'item_names.csv'));
  const itFlavors = parseCsv(path.join(CACHE, 'item_flavor_text.csv'));
  const itNameById = new Map();
  for (const r of itNames) if (r.local_language_id === '12') itNameById.set(r.item_id, r.name);
  const itFlavorById = new Map();
  for (const r of itFlavors) {
    if (r.language_id === '12') {
      const vg = parseInt(r.version_group_id, 10) || 0;
      const prev = itFlavorById.get(r.item_id);
      if (!prev || vg >= prev.vg) itFlavorById.set(r.item_id, { vg, text: cleanText(r.flavor_text) });
    }
  }
  const itZhName = new Map();
  const itZhFlavor = new Map();
  for (const r of itCsv) {
    const key = norm(r.identifier);
    if (itNameById.has(r.id)) itZhName.set(key, itNameById.get(r.id));
    if (itFlavorById.has(r.id)) itZhFlavor.set(key, itFlavorById.get(r.id).text);
    // Also map --held / --bag variants cleanly
    if (r.identifier.endsWith('--held')) {
      const baseKey = norm(r.identifier.replace(/--held$/, ''));
      if (!itZhName.has(baseKey) && itNameById.has(r.id)) itZhName.set(baseKey, itNameById.get(r.id));
      if (!itZhFlavor.has(baseKey) && itFlavorById.has(r.id)) itZhFlavor.set(baseKey, itFlavorById.get(r.id).text);
    }
  }

  // Species zh-Hans names (for Mega stones / signature items)
  const spCsv = parseCsv(path.join(CACHE, 'pokemon_species.csv'));
  const spNames = parseCsv(path.join(CACHE, 'pokemon_species_names.csv'));
  const spNameById = new Map();
  for (const r of spNames) if (r.local_language_id === '12') spNameById.set(r.pokemon_species_id, r.name);
  const spZhName = new Map();
  for (const r of spCsv) {
    if (spNameById.has(r.id)) spZhName.set(norm(r.identifier), spNameById.get(r.id));
  }

  return { abZhName, abZhFlavor, itZhName, itZhFlavor, spZhName };
}

// ============================================================================
// ABILITIES REAL-TIME ADAPTATION ENGINE (ALL 317 ABILITIES)
// ============================================================================

const ABILITY_BESPOKE = {
  noability: {
    hook: '`NonCombat`（占位）',
    cat: '系统占位',
    orig: '无任何特性效果（内部占位条目）。',
    adapt: '仅用于无特性测试或被胃液/烦恼种子清空后的占位状态，不挂载任何战斗事件钩子。',
  },
  pressure: {
    hook: '`CastMod`（光环）',
    cat: '即时化改写',
    orig: '给予对手压迫感，使其针对自身招式的 PP 消耗翻倍。',
    adapt: '在自身周围 `14m` 压迫光环内，敌方释放指向自身或覆盖自身的常规招式后，基础冷却时间延长 **40%**（与 Task 1.2 已实装口径一致，对应原版双倍 PP 消耗）。',
  },
  intimidate: {
    hook: '`OnSwitchIn`（登场）',
    cat: '直接映射',
    orig: '出场时威吓对手，令其物攻降低 1 级。',
    adapt: '登场落地瞬间向周围敌方单位发出威吓冲击波，令敌方物攻 -1 级（双打同时影响两名对手）；受「恒净之躯/胆量/精神力/清净坠饰」免疫，触发对手「不服输/好胜/胆怯球」。',
  },
  levitate: {
    hook: '`Passive` + `OnBeforeHit`',
    cat: '空间/动作联动',
    orig: '浮在空中，免疫地面属性招式与地面陷阱。',
    adapt: '常驻处于低空悬浮高度：免疫 `ground_only` 判定（地震/重踏/撒菱/毒菱/黏黏网）且不受四大地面场地加成；同时获得**二段跳与更强空中滞空**（与 Task 1.1 已实装浮空规则一致）；受「重力/击落/千箭齐发」强制落地后暂时失去悬浮。',
  },
  disguise: {
    hook: '`OnBeforeHit`（拦截）',
    cat: '直接映射',
    orig: '谜拟丘专属：用画皮完全抵挡首次攻击伤害，随后画皮破裂并损失 1/8 最大 HP。',
    adapt: '在 `IBattleEventHook.OnBeforeHit` 中优先于扣血触发（次于守住与突袭防反）：抵挡首次非破格攻击伤害并赋予 `0.25s` 保护无敌帧防多段连击瞬杀，随后切换破皮形态并扣除 1/8 最大 HP（每局限 1 次）。',
  },
  multiscale: {
    hook: '`OnBeforeHit`（减伤）',
    cat: '直接映射',
    orig: 'HP 全满时受到的攻击伤害减半。',
    adapt: '当前 HP 等于最大 HP 时，受到的首次单次或单段伤害 ×0.5（受「破格」无视；连续多段技仅第一段享受减半）。',
  },
  shadowshield: {
    hook: '`OnBeforeHit`（减伤）',
    cat: '直接映射',
    orig: 'HP 全满时受到的攻击伤害减半，且不可被破格类特性无视。',
    adapt: '当前 HP 全满时受到伤害 ×0.5，且免疫「破格/兆级电压/涡轮火焰」穿透。',
  },
  sturdy: {
    hook: '`OnBeforeHit`（保命）',
    cat: '直接映射',
    orig: '免疫一击必杀技；HP 全满时受到致命一击会保留 1 HP。',
    adapt: '完全免疫绝对零度/地裂等一击必杀判定；满血受到单次致命伤害时强制保留 1 HP，并附带 `0.25s` 极短防余伤保护窗口（多段招式后续段仍可击倒）。',
  },
  speedboost: {
    hook: '`OnTick`（周期）',
    cat: '即时化改写',
    orig: '每回合结束时速度提升 1 级。',
    adapt: '在场期间每持续 **`5.0s`** 自动提升速度 +1 级（上限 +6，离场重置）；移速、冲刺速度随之提升，常规招式蓄力加速按上限 10% 封顶。',
  },
  prankster: {
    hook: '`CastMod`（先制）',
    cat: '即时化改写',
    orig: '变化招式先制度 +1，但对恶属性宝可梦无效。',
    adapt: '所有变化类（Status）招式按**先制度 +1** 缩短蓄力前摇（常规变化技蓄力由 `0.45s` 降至 `0.30s`）；但以此特性加速释放、以敌方为目标的变化招式对**恶属性**目标完全无效。',
  },
  galewings: {
    hook: '`CastMod`（先制）',
    cat: '即时化改写',
    orig: 'HP 全满时，飞行属性招式先制度 +1。',
    adapt: '满血状态下释放飞行系招式时，视同先制度 +1 缩短蓄力时间；受精神场地对地面目标先制拦截规则约束。',
  },
  triage: {
    hook: '`CastMod`（先制）',
    cat: '即时化改写',
    orig: '带回复效果的招式先制度 +3。',
    adapt: '所有带 `heal` 标签的吸取/回复招式（终极吸取、吸取之吻、自我再生、光合作用等）按**先制度 +3** 极速蓄力（`0.15s`），大幅强化即时残血反杀与续航。',
  },
  dazzling: {
    hook: '`OnBeforeHit`（拦截）',
    cat: '双打/先制联动',
    orig: '阻止对手向自己或队友使出先制招式。',
    adapt: '在 `OnBeforeHit` 拦截所有敌方发起的 **Priority > 0** 招式（含电光一闪、神速、突袭、击掌奇袭与恶作剧之心加速变化技），双打同时保护搭档。',
  },
  queenlymajesty: {
    hook: '`OnBeforeHit`（拦截）',
    cat: '双打/先制联动',
    orig: '威严压制对手，阻止其向自己或队友使出先制招式。',
    adapt: '同「鲜艳之躯」：在 `OnBeforeHit` 无效化敌方所有 **Priority > 0** 的招式命中与触发，双打同时庇护己方搭档。',
  },
  armortail: {
    hook: '`OnBeforeHit`（拦截）',
    cat: '双打/先制联动',
    orig: '奇异尾甲阻止对手向自己或队友使出先制招式。',
    adapt: '同「鲜艳之躯」：在 `OnBeforeHit` 无效化敌方所有 **Priority > 0** 的招式，双打保护己方全员。',
  },
  arenatrap: {
    hook: '`SwitchMod`（禁切）',
    cat: '切换联动',
    orig: '令未浮空的对手无法替换离场。',
    adapt: '自身在场时锁定敌方所有**贴地单位（非飞行系/非漂浮/非幽灵系）**的主动切换槽（禁用方案 4 主动换人），敌方仅能通过游击招式（急速折返/伏特替换）或携带「美丽空壳」脱离。',
  },
  shadowtag: {
    hook: '`SwitchMod`（禁切）',
    cat: '切换联动',
    orig: '踩住对手影子，令非幽灵系且无踩影的对手无法替换。',
    adapt: '自身在场时禁用敌方非幽灵系、非踩影单位的方案 4 主动换人槽；游击招式与「美丽空壳」仍可正常离场。',
  },
  magnetpull: {
    hook: '`SwitchMod`（禁切）',
    cat: '切换联动',
    orig: '磁力吸住钢属性对手使其无法替换。',
    adapt: '自身在场时禁用敌方**钢属性**单位（幽灵双属性除外）的方案 4 主动换人槽，配合高爆发火/地/格斗招式实现即时抓杀。',
  },
  regenerator: {
    hook: '`SwitchMod`（离场）',
    cat: '切换联动',
    orig: '替换离场时回复最大 HP 的 1/3。',
    adapt: '通过方案 4 主动切换或游击技能收回精灵球瞬间，立即回复自身最大 HP 的 `1/3`（受方案 4 常规 `5.5s` 换人 CD 制约，天然防止无限秒切刷血）。',
  },
  naturalcure: {
    hook: '`SwitchMod`（离场）',
    cat: '切换联动',
    orig: '替换离场时治愈自身异常状态。',
    adapt: '收回精灵球离场瞬间，自动清除灼伤/中毒/剧毒/麻痹/冰冻/睡眠等非挥发性异常状态。',
  },
  truant: {
    hook: '`CastMod`（节奏惩罚）',
    cat: '即时化改写',
    orig: '每行动 1 回合就必须偷懒 1 回合。',
    adapt: '每次成功释放任意招式后，自身进入 **`3.5s`「偷懒疲劳态」**（期间 4 个技能槽全部锁定不可施法，且无法冲刺，但仍可低速走位与闪避），还原高种族值的强力限制。',
  },
  slowstart: {
    hook: '`OnSwitchIn` + `OnTick`',
    cat: '即时化改写',
    orig: '登场后 5 回合内物攻与速度减半。',
    adapt: '每次登场后进入 **`20.0s`「慢启动」**倒计时，期间物攻伤害系数 ×0.5、移速/冲刺速度大幅降低；计时结束或离场重置，撑过 `20s` 后恢复全部战力并播放觉醒音效。',
  },
  defeatist: {
    hook: '`Threshold`（血线）',
    cat: '直接映射',
    orig: 'HP 降至一半或以下时，物攻与特攻减半。',
    adapt: '当前 HP ≤ 50% 时双攻即时变为 0.5×；若通过回复招式或训练家道具将 HP 拉回 50% 以上，立即解除减益。',
  },
  analytic: {
    hook: '`CastMod`（时机）',
    cat: '即时化改写',
    orig: '回合最后行动时招式威力 ×1.3。',
    adapt: '即时化改写为**“后手反击增益”**：当目标在最近 `1.2s` 内刚释放过招式、正处于招式后摇期，或正在切换落地硬直中，自身命中该目标的攻击威力 ×1.3。',
  },
  noguard: {
    hook: '`CastMod`（轮盘）',
    cat: '空间/动作联动',
    orig: '双方使出的招式必然命中（可击中飞翔/挖洞等态）。',
    adapt: '自身释放及指向自身的所有非必中招式全部升级为 **`auto_lock_range` 范围内自动追踪必中**，并无视「飞翔/挖洞/潜水/潜灵奇袭」的不可选中态（仍可被守住和闪避无敌帧规避）。',
  },
  compoundeyes: {
    hook: '`CastMod`（轮盘）',
    cat: '空间/动作联动',
    orig: '招式命中率 ×1.3。',
    adapt: '所有非必中招式的**施法轮盘宽度/有效半径放大至 1.3×**，显著缩小打雷/暴风/催眠粉等低命中招式的落点偏移环。',
  },
  hustle: {
    hook: '`CastMod`（轮盘+伤害）',
    cat: '空间/动作联动',
    orig: '物理攻击威力 ×1.5，但物理招式命中率 ×0.8。',
    adapt: '物理招式攻击力 ×1.5，但所有非必中物理招式的**施法轮盘宽度/判定半径缩窄至 0.8×**（并略微增加边缘偏移），高风险高回报。',
  },
  sandveil: {
    hook: '`OnBeforeHit`（闪避联动）',
    cat: '空间/动作联动',
    orig: '沙暴天气下闪避率提升（对手命中 ×0.8），且免疫沙暴伤害。',
    adapt: '免疫沙暴持续掉血；沙暴天气中闪避动作无敌帧延长 `+0.06s`、闪避冷却缩短 `20%`，且敌方非必中轮盘对自身有效判定缩窄 `20%`。',
  },
  snowcloak: {
    hook: '`OnBeforeHit`（闪避联动）',
    cat: '空间/动作联动',
    orig: '雪天/冰雹下闪避率提升（对手命中 ×0.8），且免疫冰雹伤害。',
    adapt: '雪天中闪避动作无敌帧延长 `+0.06s`、闪避冷却缩短 `20%`，且敌方非必中轮盘对自身有效判定缩窄 `20%`。',
  },
  stancechange: {
    hook: '`CastMod`（形态切换）',
    cat: '即时化改写',
    orig: '坚盾剑怪专属：使用攻击技变刀剑形态，使用王者盾牌变盾牌形态。',
    adapt: '释放任意物理/特殊攻击招式蓄力瞬间切换为**刀剑形态**（高双攻、像素精灵实时换图）；释放「王者盾牌」瞬间切回**盾牌形态**（高双防）。',
  },
  protean: {
    hook: '`CastMod`（改属性）',
    cat: '直接映射',
    orig: '使出招式前变为该招式属性（Gen 9 每次出场限触发 1 次）。',
    adapt: '每次登场后首次蓄力释放招式瞬间，自身属性切换为该招式属性以获得本系 STAB（离场重置次数，遵循 Gen 9 平衡规则）。',
  },
  libero: {
    hook: '`CastMod`（改属性）',
    cat: '直接映射',
    orig: '使出招式前变为该招式属性（Gen 9 每次出场限触发 1 次）。',
    adapt: '同「变幻自如」：每次登场后首次释放招式前切换为对应属性并获取 STAB，离场重置。',
  },
  parentalbond: {
    hook: '`CastMod`（多段）',
    cat: '直接映射',
    orig: '单体攻击招式连续攻击 2 次，第 2 次伤害为第 1 次的 25%。',
    adapt: '单体物理/特殊招式命中后延迟 `0.15s` 追加一次 `25%` 伤害的小袋兽追击（独立触发附加效果与破气势披带/画皮）。',
  },
  magicbounce: {
    hook: '`OnBeforeHit`（反射）',
    cat: '空间/动作联动',
    orig: '反弹对手指向自己的状态、能力下降与入场陷阱类变化招式。',
    adapt: '在 `OnBeforeHit` 拦截所有带 `reflectable` 标签的敌方变化招式与钉子陷阱，立即以镜面光效沿反方向反弹回施法者或其半场！',
  },
  magicguard: {
    hook: '`OnBeforeHit` + `OnTick`',
    cat: '直接映射',
    orig: '只受直接攻击伤害，免疫异常掉血、天气、钉子、反伤与生命宝珠扣血。',
    adapt: '免疫灼伤/中毒/剧毒 DoT、沙暴伤害、隐形岩/撒菱落点伤害、生命宝珠反伤与招式反作用力（仍保留麻痹减速与灼伤物攻减半）。',
  },
  wonderguard: {
    hook: '`OnBeforeHit`（免疫）',
    cat: '直接映射',
    orig: '脱壳忍者专属：仅效果绝佳的直接攻击才能造成伤害。',
    adapt: '在 `OnBeforeHit` 拦截所有克制倍率 `< 2x` 的直接攻击招式（提示「免疫」特效）；仍受异常 DoT、沙暴、入场钉子、生命宝珠与破格招式影响。',
  },
  dancer: {
    hook: '`OnAfterHit`（联动）',
    cat: '即时化改写',
    orig: '场上其他宝可梦使出舞蹈类招式后，自身立即模仿使出同一招式。',
    adapt: '场上任意单位完成 `dance` 标签招式释放后 `0.25s`，自身无视冷却自动免费追加释放同一舞蹈招式（内置 `2.0s` 触发防递归冷却）。',
  },
  commander: {
    hook: '`OnSwitchIn`（双打专属）',
    cat: '双打专属',
    orig: '米立龙专属：双打队友为吃吼霸时钻入其口中，自身不可被选中，吃吼霸全能力 +2。',
    adapt: '双打场上队友为吃吼霸时自动合体：米立龙进入不可选中/不可操控状态（单人双打自动锁定主控吃吼霸；2P 双打米立龙玩家切换为辅助观战视角），吃吼霸五项能力 +2 且不可主动换人直至倒下。',
  },
  zerotohero: {
    hook: '`SwitchMod`（形态切换）',
    cat: '切换联动',
    orig: '海豚侠专属：替换离场后变身为全能形态。',
    adapt: '海豚侠首次通过方案 4 主动切换或「快速折返」离场收回精灵球后，永久变身为全能形态，再次登场时播放英雄变身光效并启用高种族值面板。',
  },
  unseenfist: {
    hook: '`OnBeforeHit`（破盾）',
    cat: '空间/动作联动',
    orig: '接触类招式无视守住/看穿/王者盾牌等保护效果。',
    adapt: '所有带 `contact` 标签的近战/突进招式直接穿透敌方 `shield_guard` 护盾判定（极巨防壁除外），在即时对决中强力克制守住拖 CD 战术。',
  },
  goodasgold: {
    hook: '`OnBeforeHit`（免疫）',
    cat: '直接映射',
    orig: '赛富豪专属：免疫其他宝可梦使出的所有变化招式。',
    adapt: '在 `OnBeforeHit` 完全免疫敌方以自己为目标或覆盖自己的变化类招式（含鬼火、电磁波、挑衅、清除浓雾、吹飞等）。',
  },
  myceliummight: {
    hook: '`CastMod`（后手破特性）',
    cat: '即时化改写',
    orig: '变化招式变为后手（先制度 -6），但无视对手特性。',
    adapt: '使用变化类招式时蓄力时间延长至后手档（`1.4s` 并附带霸体防轻击打断），但命中判定完全无视对手防御型特性（如黄金之躯、魔法镜、防尘）。',
  },
  imposter: {
    hook: '`OnSwitchIn`（变身）',
    cat: '直接映射',
    orig: '百变怪专属：登场瞬间变身为正对面的对手（复制能力/招式/特性/像素外观，HP 除外）。',
    adapt: '登场落地瞬间自动锁定最近敌方单位并复制其当前外观、属性、能力阶级、特性与 4 技能槽（冷却重置为满可用，HP 保持自身数值）。',
  },
  illusion: {
    hook: '`OnSwitchIn`（伪装）',
    cat: '视觉/信息博弈',
    orig: '索罗亚克专属：伪装成队伍最后一只存活宝可梦的外貌与名称，受到直接伤害后现出原形。',
    adapt: '登场时像素精灵、HUD 名称与属性图标均伪装为队尾存活队友；首次受到直接攻击伤害后播放烟雾破碎特效显露真身（数值与真实属性始终按索罗亚克计算）。',
  },
  moody: {
    hook: '`OnTick`（周期）',
    cat: '即时化改写',
    orig: '每回合结束随机 1 项能力 +2、另 1 项能力 -1（不含命中/闪避）。',
    adapt: '在场每持续 **`6.0s`** 触发一次随机波动（随机五维之一 +2、另一项 -1），HUD 顶部实时飘出升降提示。',
  },
  poisonpuppeteer: {
    hook: '`OnAfterHit`（联动）',
    cat: '直接映射',
    orig: '桃歹郎专属：被自身招式陷入中毒/剧毒的对手同时陷入混乱。',
    adapt: '当自身技能或特性令敌方附加中毒/剧毒瞬间，同步施加 `4.0s` 混乱状态（轻度方向扰动与施法反伤风险）。',
  },
  terashift: {
    hook: '`OnSwitchIn`（形态切换）',
    cat: '直接映射',
    orig: '太乐巴戈斯专属：登场瞬间变为太晶形态。',
    adapt: '首次登场落地时自动切换为太晶形态并启用高种族值面板，像素精灵与光效同步切换。',
  },
  terashell: {
    hook: '`OnBeforeHit`（减伤）',
    cat: '直接映射',
    orig: '太乐巴戈斯专属：满血时受到的所有攻击招式均变为效果不好（0.5×）。',
    adapt: '满血时将本次来袭的非无视属性直接攻击克制倍率强制压低为 `0.5×`（多段招式整轮生效，免疫无效属性保持 `0×`）。',
  },
  teraformzero: {
    hook: '`OnSwitchIn`（清场）',
    cat: '直接映射',
    orig: '太乐巴戈斯星晶形态专属：登场/变身时清除场上所有天气与场地。',
    adapt: '太晶化变为星晶形态瞬间，立即清除全局天气与四大地面场地，场景光照与粒子平滑恢复默认清朗状态。',
  },
};

function adaptAbility(a, dexAb, zhFlavor) {
  const id = a.id;
  if (ABILITY_BESPOKE[id]) return ABILITY_BESPOKE[id];

  const desc = a.description || '';
  const dLow = desc.toLowerCase();
  const origZh = zhFlavor || translateAbilityFallback(desc);

  // 1. Non-combat / flavor-only abilities
  if (dLow.includes('no competitive use') || ['ballfetch', 'honeygather', 'illuminate', 'pickup', 'runaway'].includes(id)) {
    if (id === 'illuminate') {
      return {
        hook: '`CastMod`（轮盘保护）',
        cat: '空间/动作联动',
        orig: origZh,
        adapt: 'Gen 9 规则：自身命中率阶级不会降低，且无视敌方闪避率增益（保证自身施法轮盘范围不被压缩）。',
      };
    }
    return {
      hook: '`NonCombat`（非对战）',
      cat: '非对战保留',
      orig: origZh,
      adapt: '原版无直接对战数值效果，对战引擎默认不挂载钩子（保留特性槽位与识别 ID，供特性交换/胃液等交互）。',
    };
  }

  // 2. Weather summoners (OnSwitchIn)
  if (/on switch-in.*summons (rain dance|sunny day|sandstorm|snow|hail)/i.test(desc) ||
      /extremely harsh sunlight|heavy rain|strong winds/i.test(desc) ||
      ['orichalcumpulse', 'drizzle', 'drought', 'sandstream', 'snowwarning', 'desolateland', 'primordialsea', 'deltastream'].includes(id)) {
    const isPrimal = ['desolateland', 'primordialsea', 'deltastream'].includes(id);
    const extra = id === 'orichalcumpulse' ? '，且大晴天下自身物攻 ×1.333' : '';
    return {
      hook: '`OnSwitchIn`（天气）',
      cat: '直接映射',
      orig: origZh,
      adapt: isPrimal
        ? '登场瞬间开启专属极端天气（场景光照与粒子实时剧变），在自身离场前持续压制常规天气改写，离场立即结束。'
        : `登场落地瞬间开启对应天气并触发全场景光影/天气粒子过渡（默认持续 \`30s\`，携带对应天气岩石延长至 \`45s\`）${extra}。`,
    };
  }

  // 3. Terrain summoners (OnSwitchIn)
  if (/on switch-in.*summons (electric|grassy|misty|psychic) terrain/i.test(desc) || id === 'hadronengine') {
    const extra = id === 'hadronengine' ? '，且电气场地上自身特攻 ×1.333' : '';
    return {
      hook: '`OnSwitchIn`（场地）',
      cat: '直接映射',
      orig: origZh,
      adapt: `登场落地瞬间展开对应地面场地特效与边界（默认持续 \`30s\`，携带大地膜延长至 \`40s\`，仅对未跳跃/未浮空的贴地单位生效）${extra}。`,
    };
  }

  // 4. Weather speed doublers
  if (/(chlorophyll|swiftswim|sandrush|slushrush|surgesurfer)/.test(id)) {
    return {
      hook: '`Passive`（移速联动）',
      cat: '空间/动作联动',
      orig: origZh,
      adapt: '在对应天气/场地生效期间，基础移动速度、冲刺速度显著提升（按速度阶级翻倍折算移速上限，并享受上限 10% 的常规蓄力加速）；沙暴/雪天同类特性同步免疫对应天气掉血。',
    };
  }

  // 5. Weather / Terrain healing or passive tick
  if (/(raindish|icebody|dryskin|solarpower|hydration|baddreams|harvest|pickup|cudchew|shedskin|healer|powerspot|grasspelt)/.test(id)) {
    if (id === 'dryskin') {
      return {
        hook: '`OnBeforeHit` + `OnTick`',
        cat: '直接映射',
        orig: origZh,
        adapt: '受水系招式命中免疫伤害并回复 1/4 最大 HP；雨天每 `2.5s` 回复 1/8 HP，晴天每 `2.5s` 损失 1/8 HP，受火系伤害 ×1.25。',
      };
    }
    if (id === 'solarpower') {
      return {
        hook: '`Passive` + `OnTick`',
        cat: '直接映射',
        orig: origZh,
        adapt: '大晴天下特攻伤害 ×1.5，但每 `2.5s` 扣除 1/8 最大 HP（受耐久系数缩放）。',
      };
    }
    if (id === 'baddreams') {
      return {
        hook: '`OnTick`（光环）',
        cat: '直接映射',
        orig: origZh,
        adapt: '自身在场时，处于睡眠状态的敌方单位每 `2.0s` 额外损失 1/8 最大 HP。',
      };
    }
    if (id === 'hydration' || id === 'shedskin' || id === 'healer') {
      return {
        hook: '`OnTick`（净化）',
        cat: '即时化改写',
        orig: origZh,
        adapt: id === 'hydration'
          ? '雨天时每 `3.0s` 自动清除自身所有非挥发性异常状态。'
          : id === 'shedskin'
            ? '处于异常状态时每 `3.0s` 有 33% 概率自动蜕皮痊愈。'
            : '双打中每 `3.0s` 有 30% 概率治愈身旁搭档的异常状态。',
      };
    }
    if (id === 'harvest' || id === 'cudchew') {
      return {
        hook: '`OnTick`（树果联动）',
        cat: '即时化改写',
        orig: origZh,
        adapt: id === 'harvest'
          ? '消耗树果后，每 `5.0s` 有 50%（大晴天下 100%）概率重新长出原树果并可再次触发。'
          : '吃下树果后经过 `4.0s`，自动反刍并再次完整触发一次同一树果效果。',
      };
    }
    if (id === 'powerspot') {
      return {
        hook: '`Aura`（双打光环）',
        cat: '双打专属',
        orig: origZh,
        adapt: '双打中自身在场时，己方搭档所有攻击招式威力 ×1.3。',
      };
    }
    return {
      hook: '`OnTick`（周期）',
      cat: '直接映射',
      orig: origZh,
      adapt: '满足对应天气/场地条件时，每 `2.5s` 周期触发回血（或对应防御增益），随环境变化实时启停。',
    };
  }

  // 6. Type absorb / immunity + boost / redirection (Lightning Rod, Storm Drain, Flash Fire, Water Absorb, etc.)
  if (/(waterabsorb|voltabsorb|eartheater|flashfire|sapsipper|motordrive|lightningrod|stormdrain|wellbakedbody|windrider|thermalexchange|watercompaction|steamengine|justified|rattled|purifyingsalt)/.test(id)) {
    if (id === 'lightningrod' || id === 'stormdrain') {
      return {
        hook: '`OnBeforeHit`（吸附拦截）',
        cat: '空间/动作联动',
        orig: origZh,
        adapt: `免疫对应属性招式并令自身特攻 +1 级；双打或弹道对决中，将自身周围 \`10m\` 内所有单体对应属性直线弹道/轮盘招式强制偏折吸附向自己（保护队友）！`,
      };
    }
    return {
      hook: '`OnBeforeHit`（免疫/受击）',
      cat: '直接映射',
      orig: origZh,
      adapt: '在 `OnBeforeHit` 判定对应属性来袭命中：免疫型特性完全取消该伤害并触发回血/能力提升/招式增伤；受击强化型按原版倍率提升对应能力阶级或伤害。',
    };
  }

  // 6b. Anti-forced-switch (Suction Cups, Guard Dog)
  if (id === 'suctioncups' || id === 'guarddog') {
    return {
      hook: '`OnBeforeHit` + `SwitchMod`',
      cat: '切换联动',
      orig: origZh,
      adapt: id === 'guarddog'
        ? '受到敌方「威吓」时不降反升（物攻 +1 级），且完全免疫吹飞/吼叫/龙尾/红牌等强制强制换人效果。'
        : '免疫吹飞、吼叫、龙尾、巴投、红牌等所有强制换人效果（固定站场不轻易被吹离阵型）。',
    };
  }

  // 6c. Specific well-known tactical abilities
  if (id === 'stench') {
    return {
      hook: '`OnAfterHit`（畏缩）',
      cat: '直接映射',
      orig: origZh,
      adapt: '无原有畏缩概率的直接攻击命中时附加 10% 畏缩概率（触发 `0.4s` 硬直并打断敌方蓄力）。',
    };
  }
  if (id === 'damp') {
    return {
      hook: '`Aura`（禁用爆炸）',
      cat: '直接映射',
      orig: origZh,
      adapt: '自身在场期间，锁死场上所有宝可梦的大爆炸、自爆、薄雾炸裂、惊爆大头技能槽，并无效化「引爆」特性反伤。',
    };
  }
  if (id === 'synchronize') {
    return {
      hook: '`OnAfterHit`（反传异常）',
      cat: '直接映射',
      orig: origZh,
      adapt: '因对手招式或特性陷入灼伤、麻痹或中毒/剧毒瞬间，立即向来源敌方同步施加相同异常状态（受属性免疫约束）。',
    };
  }
  if (id === 'colorchange') {
    return {
      hook: '`OnAfterHit`（变属性）',
      cat: '直接映射',
      orig: origZh,
      adapt: '受到直接攻击伤害后，自身属性即时变更为本次来袭招式的属性（像素轮廓叠加对应属性微光提示）。',
    };
  }
  if (id === 'battlearmor' || id === 'shellarmor') {
    return {
      hook: '`OnBeforeHit`（防暴击）',
      cat: '直接映射',
      orig: origZh,
      adapt: '在伤害结算阶段永久免疫所有要害（暴击）判定，保障稳定联防承伤预期。',
    };
  }
  if (id === 'shielddust') {
    return {
      hook: '`OnBeforeHit`（免疫追加效果）',
      cat: '直接映射',
      orig: origZh,
      adapt: '完全免疫敌方直接攻击招式附带的概率/必发追加效果（畏缩、异常状态、能力下降等，同「密探斗篷」）。',
    };
  }
  if (id === 'angershell') {
    return {
      hook: '`Threshold`（受击半血爆发）',
      cat: '直接映射',
      orig: origZh,
      adapt: '因受到敌方攻击令 HP 首次跌至 ≤50% 时立即触发：物攻/特攻/速度各 +1 级（移速与冲刺显著提升），同时物防/特防各 -1 级。',
    };
  }
  if (id === 'seedsower') {
    return {
      hook: '`OnAfterHit`（受击改场地）',
      cat: '直接映射',
      orig: origZh,
      adapt: '受到敌方直接攻击伤害瞬间，自动在脚下展开持续 `30s` 的「青草场地」（地面草坪特效，贴地单位周期回血且地震减半）。',
    };
  }
  if (id === 'electromorphosis' || id === 'windpower') {
    return {
      hook: '`OnAfterHit`（受击充电）',
      cat: '直接映射',
      orig: origZh,
      adapt: id === 'windpower'
        ? '受到风类招式命中或己方开启「顺风」瞬间进入充电态，下一次电属性招式威力 ×2.0。'
        : '每次受到直接攻击伤害后立即进入充电态，下一次释放的电属性招式威力 ×2.0（角色体表缠绕高压电弧特效）。',
    };
  }
  if (id === 'supremeoverlord') {
    return {
      hook: '`OnSwitchIn`（残局增伤）',
      cat: '直接映射',
      orig: origZh,
      adapt: '登场时统计己方已倒下队友数 N（上限 5），常驻获得 `(1 + 0.1 × N)` 倍攻击与特攻加成（最高 1.5×），是 6 选 6 残局清场核心。',
    };
  }
  if (id === 'toxicdebris') {
    return {
      hook: '`OnAfterHit`（受击布钉）',
      cat: '空间/动作联动',
      orig: origZh,
      adapt: '受到敌方物理招式伤害时，自动向敌方半场/换人落点区域散布 1 层「毒菱」（最多 2 层），敌方贴地单位换人落地即中毒/剧毒。',
    };
  }
  if (id === 'rockypayload' || id === 'steelworker' || id === 'steelyspirit' || id === 'transistor' || id === 'dragonsmaw') {
    return {
      hook: '`Passive`（属性增伤）',
      cat: '直接映射',
      orig: origZh,
      adapt: '使用对应属性招式时，攻击/特攻有效值常驻 ×1.5（钢之意志在双打中同时为搭档钢系招式提供 ×1.5 加成）。',
    };
  }
  if (id === 'opportunist') {
    return {
      hook: '`Passive`（模仿强化）',
      cat: '直接映射',
      orig: origZh,
      adapt: '场上敌方单位提升任意能力阶级瞬间，自身立刻同步复制同等幅度的能力提升（无需消耗道具，与模仿香草同机制）。',
    };
  }

  // 7. Contact punish / status infliction on hit
  if (/make contact|makes contact|contact move|if this pokemon is hit by|when hit by|contact with this pokemon|attacker.*contact|touch/i.test(desc) ||
      ['static', 'flamebody', 'poisonpoint', 'effectspore', 'roughskin', 'ironbarbs', 'cutecharm', 'mummy', 'lingeringaroma', 'wanderingSpirit', 'wanderingspirit', 'gooey', 'tanglinghair', 'perishbody', 'pickpocket', 'aftermath'].includes(id)) {
    return {
      hook: '`OnAfterHit`（受击接触反馈）',
      cat: '直接映射',
      orig: origZh,
      adapt: '当敌方带 `contact`（接触）标签的近战/突进招式命中自身时，立即在 `OnAfterHit` 结算反伤、异常附加（30% 麻痹/灼伤/中毒/孢子）、减速或改写特性（受「防护垫/拳击手套」规避接触判定）。',
    };
  }

  // 8. Skin / -ate abilities (Aerilate, Pixilate, Refrigerate, Galvanize, Normalize, Liquid Voice, Dragonize)
  if (/normal-type moves become|sound-based moves become|all moves become/i.test(desc) || id === 'dragonize') {
    return {
      hook: '`MoveModifier`（属性转换）',
      cat: '直接映射',
      orig: origZh,
      adapt: '蓄力与伤害结算时自动改写符合条件招式的属性标签与特效色泽，并按原版倍率（1.2×）加成威力与享受对应本系 STAB。',
    };
  }

  // 9. Pinch 1/3 HP type boosters (Blaze, Overgrow, Torrent, Swarm)
  if (/at 1\/3 or less of its max hp/i.test(desc)) {
    return {
      hook: '`Threshold`（血线）',
      cat: '直接映射',
      orig: origZh,
      adapt: '当前 HP ≤ 1/3 最大 HP 时，对应属性招式的攻击/特攻有效值即时 ×1.5，角色身上浮现属性爆气粒子提示。',
    };
  }

  // 10. KO-triggered abilities (Moxie, Beast Boost, Chilling Neigh, Grim Neigh, Soul-Heart, Battle Bond, As One)
  if (/koes another pokemon|koing a pokemon|another pokemon faints/i.test(desc) || id.startsWith('asone')) {
    return {
      hook: '`OnAfterHit`（击倒触发）',
      cat: '直接映射',
      orig: origZh,
      adapt: '击倒目标（或场上任意单位倒下）瞬间立即触发对应能力阶级提升/形态强化，提升效果带入方案 4 阵亡保护暂停后的下一轮交锋（人马一体同时叠加「紧张感」禁用敌方树果）。',
    };
  }

  // 11. Ruin / Aura / Field-wide modifiers
  if (/active pokemon without this ability|while this pokemon is active/i.test(desc)) {
    return {
      hook: '`Aura`（全场光环）',
      cat: '直接映射',
      orig: origZh,
      adapt: '自身在场期间作为全场持续光环生效，实时修正场上符合条件单位的攻防数值、招式威力、天气压制或招式禁令，离场瞬间自动解除。',
    };
  }

  // 12. Switch-in triggers (Download, Trace, Forewarn, Anticipation, Frisk, Dauntless Shield, Intrepid Sword, Screen Cleaner, Embody Aspect, Costar, Hospitality, etc.)
  if (/on switch-in/i.test(desc) || id.startsWith('embodyaspect')) {
    return {
      hook: '`OnSwitchIn`（登场）',
      cat: '直接映射',
      orig: origZh,
      adapt: '宝可梦抛出落地瞬间触发一次（标注“每局限一次”的特性记录对局标记），实时完成能力提升、复制特性/阶级、清除双墙、治疗队友或侦测敌方道具/克制招式并在 HUD 弹出提示。',
    };
  }

  // 13. Stat stage drop protection / Defiant / Competitive / Contrary / Simple / Unaware
  if (/cannot be lowered|prevents other pokemon from lowering|for each of its stats that is lowered|stat stage|ignores other pokemon's stat/i.test(desc)) {
    return {
      hook: '`Passive`（阶级交互）',
      cat: '直接映射',
      orig: origZh,
      adapt: '挂接于能力阶级变更管线：实时拦截外部降级、触发反转/加倍阶级倍率、在受敌方降能力（含威吓）瞬间反加双攻，或在伤害结算时无视对手的强化/弱化阶级。',
    };
  }

  // 14. Status immunity / status-powered abilities (Guts, Marvel Scale, Quick Feet, Toxic Boost, Flare Boost, Poison Heal, Immunity, Limber, Insomnia, etc.)
  if (/cannot be (burned|poisoned|paralyzed|frozen|asleep|statused|confused|infatuated)|fall asleep|if this pokemon is (burned|poisoned|statused)|has a non-volatile status/i.test(desc)) {
    return {
      hook: '`Passive` + `OnBeforeHit`',
      cat: '直接映射',
      orig: origZh,
      adapt: '在异常施加管线中直接免疫对应异常，或在身处异常态时实时激活攻防/移速加成（如「毅力」无视灼伤物攻减半并物攻 ×1.5；「飞毛腿」无视麻痹减速并大幅提升移速；「毒疗」将中毒 2s 扣血反转为每 2s 回复 1/8 HP）。',
    };
  }

  // 15. Offensive multipliers & move-flag modifiers (Technician, Sheer Force, Tough Claws, Strong Jaw, Iron Fist, Mega Launcher, Sharpness, Reckless, Adaptability, Sniper, Tinted Lens, Skill Link, Serene Grace, Mold Breaker, etc.)
  if (/power|stab|critical|secondary effect|multi-hit|ignores the abilities|bullet|sound|punch|slicing|biting|recoil|pulse|wind/i.test(desc)) {
    return {
      hook: '`MoveModifier`（招式修正）',
      cat: '直接映射',
      orig: origZh,
      adapt: '在招式蓄力与伤害计算管线中直接读取招式标签（接触/拳类/啃咬/切割/波动/声音/子弹/反伤/多段/附加效果等），按原版精确倍率修正威力、暴击、触发率、多段次数或无视对手防御特性。',
    };
  }

  // 16. Defensive multipliers & immunities (Thick Fat, Filter, Solid Rock, Fur Coat, Ice Scales, Fluffy, Heatproof, Battle Armor, Shell Armor, Bulletproof, Soundproof, Overcoat, Friend Guard, etc.)
  if (/damage|halved|immune|critical hit|defense is doubled|sp\. def/i.test(desc)) {
    return {
      hook: '`OnBeforeHit`（防御修正）',
      cat: '直接映射',
      orig: origZh,
      adapt: '在伤害结算与受击过滤阶段按原版倍率减免特定属性/分类伤害、免疫暴击/粉末/声音/弹丸类招式，或为双打搭档提供减伤庇护。',
    };
  }

  // 17. Threshold / Berry / Item / Misc mechanics (Berserk, Anger Shell, Unburden, Gluttony, Cheek Pouch, Emergency Exit, Wimp Out, Shields Down, Schooling, Power Construct, Gulp Missile, Ice Face, Protosynthesis, Quark Drive, etc.)
  if (/1\/2 or less|1\/4 or less|berry|item|loses its held item|protosynthesis|quark drive/i.test(desc) || /(protosynthesis|quarkdrive|unburden|emergencyexit|wimpout)/.test(id)) {
    if (id === 'unburden') {
      return {
        hook: '`Passive`（移速联动）',
        cat: '空间/动作联动',
        orig: origZh,
        adapt: '消耗或失去携带道具后，移速与冲刺速度翻倍（并享蓄力微加速上限），持续至切换离场重置。',
      };
    }
    if (id === 'emergencyexit' || id === 'wimpout') {
      return {
        hook: '`Threshold` + `SwitchMod`',
        cat: '切换联动',
        orig: origZh,
        adapt: 'HP 首次跌破 50% 时自动触发一次无冷却「危险回避」强制精灵球收回，弹出快速换人（不消耗方案 4 常规换人 CD）。',
      };
    }
    return {
      hook: '`Threshold`（血线/道具）',
      cat: '直接映射',
      orig: origZh,
      adapt: '实时监测 HP 阈值、携带物消耗或天气/场地/驱劲能量激活条件，达标瞬间触发形态变化、能力提升、树果提前触发或额外回血。',
    };
  }

  // Default clean adaptation for remaining unique abilities
  return {
    hook: '`Passive` / `CustomHook`',
    cat: '即时化改写',
    orig: origZh,
    adapt: '挂载为专属 `IBattleEventHook`，忠实还原原版触发条件与数值修正，在 60Hz 战斗事件管线中实时结算（涉及“每回合”按 `3s~5s` 周期折算，涉及“命中/闪避”映射至施法轮盘与闪避无敌帧）。',
  };
}

function translateAbilityFallback(en) {
  if (!en) return '原版无特殊描述。';
  return `原版效果（Showdown）：${en}`;
}

// ============================================================================
// ITEMS REAL-TIME ADAPTATION ENGINE (ALL 581 ITEMS + TRAINER ITEMS)
// ============================================================================

const ITEM_BESPOKE = {
  choiceband: {
    cat: '锁招/代价型', hook: '`Passive` + `CastMod`',
    adapt: '物理招式威力 ×1.5；**成功释放任意 1 个招式后，其余 3 个技能槽立刻锁死（置灰）直至通过方案 4 切换离场才解锁**。',
  },
  choicespecs: {
    cat: '锁招/代价型', hook: '`Passive` + `CastMod`',
    adapt: '特殊招式威力 ×1.5；**成功释放任意 1 个招式后，其余 3 个技能槽立刻锁死直至切换离场解锁**。',
  },
  choicescarf: {
    cat: '锁招/代价型', hook: '`Passive` + `CastMod`',
    adapt: '速度有效值 ×1.5（显著提升基础移速、冲刺速度与常规蓄力微加速）；**成功释放任意 1 个招式后，其余 3 个技能槽锁死直至切换离场解锁**。',
  },
  lifeorb: {
    cat: '锁招/代价型', hook: '`OnAfterHit`（增伤反伤）',
    adapt: '所有直接攻击伤害 ×1.3；每次攻击命中造成伤害后自身扣除 1/10 最大 HP（受「魔法防守/强行」免除反伤）。',
  },
  focussash: {
    cat: '一次性触发', hook: '`OnBeforeHit`（保命）',
    adapt: '满血受到单次致命伤害时强制保留 1 HP 并消耗道具，同时赋予 **`0.25s` 极短防余伤保护**（连续多段技后续段仍可击倒）。',
  },
  focusband: {
    cat: '常驻增益', hook: '`OnBeforeHit`（概率保命）',
    adapt: '受到致命伤害时有 10% 概率保留 1 HP（不消耗道具，内置 `5s` 防连续触发冷却）。',
  },
  leftovers: {
    cat: '常驻增益', hook: '`OnTick`（周期回复）',
    adapt: '在场期间每 **`2.5s`** 自动回复自身 1/16 最大 HP（播放绿色像素回血微光，受耐久系数缩放）。',
  },
  blacksludge: {
    cat: '常驻增益', hook: '`OnTick`（周期回复）',
    adapt: '毒属性携带者每 **`2.5s`** 回复 1/16 最大 HP；非毒属性每 `2.5s` 损失 1/8 最大 HP（可用于戏法/掉包塞给对手持续扣血）。',
  },
  assaultvest: {
    cat: '锁招/代价型', hook: '`Passive` + `CastMod`',
    adapt: '特防常驻 ×1.5，但进入战斗后**所有变化类（Status）技能槽常驻锁死不可选中**。',
  },
  heavydutyboots: {
    cat: '常驻增益', hook: '`OnSwitchIn`（免疫陷阱）',
    adapt: '通过方案 4 换人或游击技能落地登场时，**完全免疫隐形岩、撒菱、毒菱与黏黏网**等入场陷阱伤害与减速。',
  },
  airballoon: {
    cat: '一次性触发', hook: '`Passive` + `OnBeforeHit`',
    adapt: '登场广播“气球漂浮”提示并在头顶渲染气球挂件：免疫 `ground_only` 地面判定与地面陷阱（但不获得额外二段跳）；**首次受到任意直接攻击伤害后气球破裂消失**。',
  },
  eviolite: {
    cat: '常驻增益', hook: '`Passive`',
    adapt: '尚可进化的未最终进化宝可梦携带时，物防与特防常驻 ×1.5。',
  },
  rockyhelmet: {
    cat: '常驻增益', hook: '`OnAfterHit`（反伤）',
    adapt: '受到敌方带 `contact` 标签的近战/突进招式命中时，令攻击者立即损失 1/6 最大 HP。',
  },
  weaknesspolicy: {
    cat: '一次性触发', hook: '`OnAfterHit`（受击爆发）',
    adapt: '受到效果绝佳（≥2×）招式命中且存活时消耗触发，立即令自身物攻 +2、特攻 +2。',
  },
  ejectbutton: {
    cat: '一次性触发', hook: '`OnAfterHit` + `SwitchMod`',
    adapt: '首次受到直接攻击伤害后消耗道具，立即触发一次**无换人 CD 的方案 4 快速精灵球收回并弹出换人**（用于吃招保节奏）。',
  },
  ejectpack: {
    cat: '一次性触发', hook: '`SwitchMod`（降能力换人）',
    adapt: '任意能力阶级下降（含自身使用近身战/流星群或中敌方威吓）时立即消耗，触发一次无换人 CD 的免费换人。',
  },
  redcard: {
    cat: '一次性触发', hook: '`OnAfterHit` + `SwitchMod`',
    adapt: '首次受到敌方攻击命中且存活时消耗，强制将攻击者**弹回精灵球并随机拉出对方一名存活队友登场**（打断对手强化节奏）。',
  },
  safetygoggles: {
    cat: '常驻增益', hook: '`OnBeforeHit` + `OnTick`',
    adapt: '免疫沙暴周期掉血，并完全免疫蘑菇孢子/催眠粉/愤怒粉等所有 `powder` 粉末类招式与嘲讽吸附。',
  },
  clearamulet: {
    cat: '常驻增益', hook: '`Passive`',
    adapt: '完全阻止敌方特性（如威吓）与敌方招式降低自身任何能力阶级。',
  },
  covertcloak: {
    cat: '常驻增益', hook: '`OnBeforeHit`',
    adapt: '完全免疫敌方攻击招式附带的**追加效果**（如岩崩畏缩、冰冻光束冰冻、热水灼伤、大声咆哮降特攻等）。',
  },
  loadeddice: {
    cat: '常驻增益', hook: '`CastMod`（多段强化）',
    adapt: '使用 2–5 次连续攻击招式（如鳞射、冰锥、种子机关枪）时必定打出 4–5 次；鼠数儿等固定多段判定大幅提高命中上限。',
  },
  abilityshield: {
    cat: '常驻增益', hook: '`Passive`',
    adapt: '自身特性不可被对手改写、消除或被破格/化学变化气体无视。',
  },
  boosterenergy: {
    cat: '一次性触发', hook: '`OnSwitchIn`',
    adapt: '古代活性/夸克充能宝可梦在无对应天气/场地时登场即消耗激活，持续提升最高项能力（离场重置）。',
  },
  blunderpolicy: {
    cat: '一次性触发', hook: '`CastMod`（空招补偿）',
    adapt: '当自身释放的**非必中轮盘招式完全落空（未命中任何目标）**时消耗触发，立即令自身速度 +2 级（显著提升移速与冲刺）。',
  },
  throatspray: {
    cat: '一次性触发', hook: '`CastMod`（声音联动）',
    adapt: '首次成功释放 `sound` 声音类招式（巨声、大声咆哮、虫鸣等）后消耗，立即提升特攻 +1 级。',
  },
  roomservice: {
    cat: '一次性触发', hook: '`OnSwitchIn` / `OnTick`',
    adapt: '场上开启「戏法空间」瞬间消耗，令自身速度 -1 级，在戏法空间速度权重反转下获得更高移速与出手优势。',
  },
  utilityumbrella: {
    cat: '常驻增益', hook: '`Passive`',
    adapt: '携带者无视大晴天与雨天对自身造成的所有攻防/回复/命中修正（不抵消沙暴与雪天）。',
  },
  quickclaw: {
    cat: '常驻增益', hook: '`CastMod`（蓄力加速）',
    adapt: '每次开始蓄力常规招式时有 **20% 概率触发金光特效**，本次招式蓄力时间缩短至 `0.25s`（视同小幅抢先手）。',
  },
  laggingtail: {
    cat: '锁招/代价型', hook: '`CastMod`（后手减速）',
    adapt: '携带者所有招式蓄力时间额外延长 `+0.45s` 并略微降低移速（常规用于戏法/掉包塞给对手拖慢出手）。',
  },
  fullincense: {
    cat: '锁招/代价型', hook: '`CastMod`（后手减速）',
    adapt: '同「后攻之尾」：所有招式蓄力时间延长 `+0.45s`（用于戏法干扰对手）。',
  },
  widelens: {
    cat: '常驻增益', hook: '`CastMod`（轮盘放大）',
    adapt: '所有非必中招式的**施法轮盘判定宽度与有效半径常驻放大至 1.1×**，降低高风险技能空招率。',
  },
  zoomlens: {
    cat: '常驻增益', hook: '`CastMod`（轮盘放大）',
    adapt: '当目标处于刚施法后的后摇窗口（最近 `1.2s` 内动过）时，自身非必中施法轮盘宽度与半径放大至 **1.2×**。',
  },
  brightpowder: {
    cat: '常驻增益', hook: '`OnBeforeHit`（闪避联动）',
    adapt: '敌方指向自身的非必中施法轮盘有效判定缩窄 `10%`，同时自身闪避冷却微幅缩短 `8%`。',
  },
  laxincense: {
    cat: '常驻增益', hook: '`OnBeforeHit`（闪避联动）',
    adapt: '同「光粉」：敌方指向自身的非必中轮盘判定缩窄 `10%`，闪避冷却微幅缩短 `8%`。',
  },
  flameorb: {
    cat: '周期触发', hook: '`OnTick`（自挂异常）',
    adapt: '登场存活满 **`2.5s`** 后自动令自身陷入灼伤（完美配合「毅力/热激」特性即时启动，或戏法塞给对手物攻手）。',
  },
  toxicorb: {
    cat: '周期触发', hook: '`OnTick`（自挂异常）',
    adapt: '登场存活满 **`2.5s`** 后自动令自身陷入剧毒（完美配合「毒疗/中毒激升」特性，或戏法干扰对手）。',
  },
  powerherb: {
    cat: '一次性触发', hook: '`CastMod`（免蓄力）',
    adapt: '首次释放两段长蓄力招式（流星光束、日光束、大地掌控、飞翔、潜灵奇袭等）时立即消耗，**跳过长蓄力前摇直接瞬发生效**！',
  },
  whiteherb: {
    cat: '一次性触发', hook: '`Passive`（清降级）',
    adapt: '任意能力阶级变为负数瞬间立即消耗，将所有负阶级清零复原（配合破壳/近身战/过热瞬间消除副作用）。',
  },
  mentalherb: {
    cat: '一次性触发', hook: '`OnBeforeHit`（解控）',
    adapt: '陷入挑衅、再来一次、无理取闹、定身法、着迷或回复封锁瞬间立即消耗并解除全部精神控制。',
  },
  shedshell: {
    cat: '常驻增益', hook: '`SwitchMod`（解禁切）',
    adapt: '完全无视踩影、沙穴、磁力与束缚类招式的禁切效果，随时可执行方案 4 主动换人。',
  },
  lightclay: {
    cat: '场地/天气延长', hook: '`CastMod`',
    adapt: '自身施放反射壁、光墙与极光幕时，团队减伤护盾持续时间由默认 `20s` 延长至 **`32s`**。',
  },
  terrainextender: {
    cat: '场地/天气延长', hook: '`CastMod` / `OnSwitchIn`',
    adapt: '自身通过招式或特性展开四大地面场地时，持续时间由默认 `30s` 延长至 **`40s`**。',
  },
  damprock: {
    cat: '场地/天气延长', hook: '`CastMod` / `OnSwitchIn`',
    adapt: '自身开启雨天时，天气持续时间由默认 `30s` 延长至 **`45s`**。',
  },
  heatrock: {
    cat: '场地/天气延长', hook: '`CastMod` / `OnSwitchIn`',
    adapt: '自身开启大晴天时，天气持续时间由默认 `30s` 延长至 **`45s`**。',
  },
  smoothrock: {
    cat: '场地/天气延长', hook: '`CastMod` / `OnSwitchIn`',
    adapt: '自身开启沙暴时，天气持续时间由默认 `30s` 延长至 **`45s`**。',
  },
  icyrock: {
    cat: '场地/天气延长', hook: '`CastMod` / `OnSwitchIn`',
    adapt: '自身开启雪天时，天气持续时间由默认 `30s` 延长至 **`45s`**。',
  },
  ironball: {
    cat: '锁招/代价型', hook: '`Passive`（重力接地）',
    adapt: '携带者基础移速与冲刺速度大幅降低（×0.5），**强制失去悬浮与二段跳**，变得可被 `ground_only` 地面招式与地面陷阱命中。',
  },
  punchingglove: {
    cat: '常驻增益', hook: '`MoveModifier`',
    adapt: '所有 `punch` 拳类招式威力 ×1.1，且移除 `contact` 接触判定（安全规避凸凸头盔、粗糙皮肤与静电反制）。',
  },
  protectivepads: {
    cat: '常驻增益', hook: '`MoveModifier`',
    adapt: '所有近战/突进攻击不再触发对手的接触类反制特性与凸凸头盔反伤。',
  },
  mirrorherb: {
    cat: '一次性触发', hook: '`Passive`（模仿强化）',
    adapt: '敌方单位提升任意能力阶级瞬间消耗触发，自身立即复制同等幅度的能力提升。',
  },
  shellbell: {
    cat: '常驻增益', hook: '`OnAfterHit`（吸血）',
    adapt: '每次攻击造成直接伤害后，回复本次造成伤害量的 1/8 HP。',
  },
  metronome: {
    cat: '常驻增益', hook: '`CastMod`（连击增伤）',
    adapt: '连续重复释放同一个技能槽（间隔不超过 `6s`）时，伤害每次递增 `+20%`，最高叠至 **2.0×**；切换招式或空招重置。',
  },
  muscleband: {
    cat: '常驻增益', hook: '`Passive`',
    adapt: '所有物理招式威力常驻 ×1.1。',
  },
  wiseglasses: {
    cat: '常驻增益', hook: '`Passive`',
    adapt: '所有特殊招式威力常驻 ×1.1。',
  },
  expertbelt: {
    cat: '常驻增益', hook: '`Passive`',
    adapt: '命中效果绝佳（≥2×）目标时，伤害额外 ×1.2。',
  },
  bigroot: {
    cat: '常驻增益', hook: '`Passive`',
    adapt: '吸取类招式、寄生种子、水流环、扎根与吸取力量的回复量提升至 ×1.3。',
  },
  bindingband: {
    cat: '常驻增益', hook: '`OnTick`',
    adapt: '束缚类持续区域/困敌招式（火焰旋涡、潮旋、死缠烂打等）的每 `2.0s` 持续掉血由 1/8 提升至 1/6 最大 HP。',
  },
  kingsrock: {
    cat: '常驻增益', hook: '`OnAfterHit`（畏缩）',
    adapt: '无原有畏缩概率的直接攻击命中时附加 10% 畏缩概率（触发 `0.4s` 硬直并打断敌方蓄力，配合多段技压制力极强）。',
  },
  razorfang: {
    cat: '常驻增益', hook: '`OnAfterHit`（畏缩）',
    adapt: '同「王者之证」：无原有畏缩概率的攻击命中时附加 10% 畏缩概率，打断敌方蓄力。',
  },
  scopelens: {
    cat: '常驻增益', hook: '`Passive`',
    adapt: '自身所有直接攻击的要害（暴击）阶级常驻 +1。',
  },
  razorclaw: {
    cat: '常驻增益', hook: '`Passive`',
    adapt: '同「焦点镜」：自身要害阶级常驻 +1。',
  },
  stickybarb: {
    cat: '锁招/代价型', hook: '`OnTick` + `OnAfterHit`',
    adapt: '携带者每 `2.5s` 损失 1/8 最大 HP；若无道具的对手以接触招式击中自己，附着针立即转移至对手身上。',
  },
  ringtarget: {
    cat: '锁招/代价型', hook: '`OnBeforeHit`',
    adapt: '移除携带者的属性免疫关系（如地面打飞行、格斗打幽灵变为正常 1×，多用于戏法破免疫）。',
  },
  adrenalineorb: {
    cat: '一次性触发', hook: '`OnSwitchIn` / `Passive`',
    adapt: '受到敌方「威吓」瞬间消耗，令自身速度 +1 级（提升移速与冲刺反制威吓手）。',
  },
  berserkgene: {
    cat: '一次性触发', hook: '`OnSwitchIn`',
    adapt: 'Gen 2 经典道具：登场瞬间消耗，物攻 +2 级但自身陷入混乱 `5s`（仅怀旧/全道具自定义规则启用）。',
  },
};

function adaptItem(item, dexItem, zhFlavor, spZhName) {
  const id = item.id;
  const desc = item.description || '';
  const dLow = desc.toLowerCase();
  const origZh = zhFlavor || `原版效果（Showdown）：${desc}`;

  if (ITEM_BESPOKE[id]) {
    return { ...ITEM_BESPOKE[id], orig: origZh };
  }

  // 1. Mega Stones & Primal Orbs
  if (dexItem.megaStone || /allows it to mega evolve/i.test(desc)) {
    const ownerEn = dexItem.itemUser && dexItem.itemUser[0] ? dexItem.itemUser[0] : '';
    const ownerZh = spZhName.get(norm(ownerEn)) || ownerEn || '对应宝可梦';
    return {
      cat: 'Mega 超级石',
      hook: '`Gimmick`（系统激活）',
      orig: origZh,
      adapt: `仅「${ownerZh}」携带生效；不可被拍落/戏法移除。局内按下世代系统激活键（默认 \`G\`）触发 **Mega 进化**（彩色光柱演出、实时重算种族值/属性/特性与更换 Mega 像素精灵，离场保留形态）。`,
    };
  }
  if (id === 'blueorb' || id === 'redorb') {
    return {
      cat: '形态道具',
      hook: '`OnSwitchIn`（原始回归）',
      orig: origZh,
      adapt: '盖欧卡/固拉多携带登场落地瞬间自动触发**原始回归**（不占用 Mega 进化名额），实时切换原始形态面板并立即展开极端天气（始源之海 / 终结之地）。',
    };
  }

  // 2. Z-Crystals
  if (dexItem.zMove || /allows it to use a .* z-move|z-power|can use .* z-move|this item allows it to use/i.test(desc) && id.endsWith('z')) {
    return {
      cat: 'Z 纯晶',
      hook: '`Gimmick`（系统激活）',
      orig: origZh,
      adapt: '不可被拍落/戏法移除。局内满足属性或专属招式条件时按下系统激活键（`G`），将下一次对应招式升级为**高演出、穿透守住 25% 伤害的即时 Z 终结技**（变化 Z 招式同步附加原版强化；单局限 1 次）。',
    };
  }

  // 3. Plates / Drives / Memories / Ogerpon Masks
  if (dexItem.onPlate || /judgment is .* type/i.test(desc)) {
    return {
      cat: '形态道具',
      hook: '`Passive`（属性强化+形态）',
      orig: origZh,
      adapt: '对应属性招式威力常驻 ×1.2；阿尔宙斯携带时不可拍落，并实时改变自身属性、像素形态配色与「制裁光砾」属性。',
    };
  }
  if (dexItem.onMemory || /multi-attack is .* type/i.test(desc)) {
    return {
      cat: '形态道具',
      hook: '`Passive`（形态切换）',
      orig: origZh,
      adapt: '银伴战兽携带时不可拍落，实时切换自身属性与专属招式「多属性攻击」属性。',
    };
  }
  if (dexItem.onDrive || /techno blast is .* type/i.test(desc)) {
    return {
      cat: '专属强化',
      hook: '`Passive`',
      orig: origZh,
      adapt: '盖诺赛克特携带时不可拍落，将专属招式「高科技光炮」的属性与光束特效实时切换为对应属性。',
    };
  }
  if (/ogerpon|mask/i.test(desc) && id.endsWith('mask')) {
    return {
      cat: '形态道具',
      hook: '`Passive` + `Gimmick`',
      orig: origZh,
      adapt: '厄诡椪专属（不可拍落）：切换对应第二属性、外观面具与「棘藤棒」属性，所有招式威力 ×1.2；太晶化时自动激活对应「面影辉映」能力提升。',
    };
  }

  // 4. Type Gems (1.3x single use)
  if (id.endsWith('gem') && /1\.3x power/i.test(desc)) {
    return {
      cat: '一次性触发',
      hook: '`OnCast`（单次增伤）',
      orig: origZh,
      adapt: '首次成功命中对应属性直接攻击招式时消耗触发，本次伤害 ×1.3（并可联动触发「轻装」加速与「杂技」威力翻倍）。',
    };
  }

  // 5. Terrain Seeds
  if (id.endsWith('seed') && /terrain/i.test(desc)) {
    return {
      cat: '一次性触发',
      hook: '`OnSwitchIn` / `OnTick`',
      orig: origZh,
      adapt: '自身处于对应地面场地激活状态瞬间自动消耗，永久提升物防或特防 +1 级（离场重置；同步触发「轻装」加速）。',
    };
  }

  // 6. Berries
  if (item.isBerry || id.endsWith('berry')) {
    if (/cannot be eaten by the holder|no effect when eaten/i.test(desc)) {
      return {
        cat: '进化/收集(非对战)',
        hook: '`NonCombat`（仅自然之恩/投掷）',
        orig: origZh,
        adapt: '常规即时对战无法自动食用；仅保留作为「自然之恩」属性威力查表与「投掷」基础数据。',
      };
    }
    if (/halves damage taken from a supereffective|halves damage taken from a normal-type/i.test(desc)) {
      return {
        cat: '消耗树果',
        hook: '`OnBeforeHit`（属性抗性）',
        orig: origZh,
        adapt: '受到对应属性克制（或一般系）直接攻击命中瞬间自动消耗触发，本次伤害减半（×0.5），大幅提升即时换人联防容错。',
      };
    }
    if (/cured if it is|cured of/i.test(desc)) {
      return {
        cat: '消耗树果',
        hook: '`Threshold`（秒解异常）',
        orig: origZh,
        adapt: '陷入对应异常状态（木子果覆盖全部异常与混乱）瞬间零延迟自动食用解除，避免被麻痹减速或睡眠/冰冻控死。',
      };
    }
    if (/restores .* (hp|max hp)/i.test(desc)) {
      return {
        cat: '消耗树果',
        hook: '`Threshold`（血线自动回血）',
        orig: origZh,
        adapt: 'HP 跌至触发线（1/2 或 1/4，「贪吃鬼」提前至 1/2）瞬间自动消耗回血（文柚果 1/4、大回复树果 1/3，注意大回复树果对不合口味性格会附加 `3s` 混乱）。',
      };
    }
    if (/restores 10 pp|restores 5 pp/i.test(desc)) {
      return {
        cat: '消耗树果',
        hook: '`CastMod`（冷却瞬刷）',
        orig: origZh,
        adapt: '即时化改写（PP→CD 映射）：当任意 1 个高冷却招式（如 `60/8 = 7.5s` 大招）进入冷却瞬间自动消耗触发，**立即清空该技能槽剩余冷却时间**（单局 1 次）！',
      };
    }
    if (/raises holder's .* when at 1\/4 max hp/i.test(desc)) {
      return {
        cat: '消耗树果',
        hook: '`Threshold`（残血爆发）',
        orig: origZh,
        adapt: 'HP 跌至 1/4 或以下（「贪吃鬼」为 1/2）瞬间自动消耗，立即提升对应能力阶级或要害率，配合即时走位完成残血反杀。',
      };
    }
    if (/if holder is hit by a (physical|special) move/i.test(desc)) {
      return {
        cat: '消耗树果',
        hook: '`OnAfterHit`（受击反馈）',
        orig: origZh,
        adapt: '受到对应分类（物理/特殊）直接攻击命中瞬间消耗触发，反伤攻击者 1/8 最大 HP 或提升自身对应防御阶级。',
      };
    }
    if (id === 'custapberry') {
      return {
        cat: '消耗树果',
        hook: '`Threshold` + `CastMod`',
        orig: origZh,
        adapt: 'HP ≤ 1/4（「贪吃鬼」为 1/2）时消耗触发，下一次常规招式蓄力时间极速缩短至 `0.15s`（类似强力先手抢攻）！',
      };
    }
    if (id === 'micleberry') {
      return {
        cat: '消耗树果',
        hook: '`Threshold` + `CastMod`',
        orig: origZh,
        adapt: 'HP ≤ 1/4 时消耗触发，下一次非必中招式的施法轮盘宽度/有效半径放大至 `1.2×`。',
      };
    }
    return {
      cat: '消耗树果',
      hook: '`Threshold`（自动触发）',
      orig: origZh,
      adapt: '满足血线或受击条件瞬间自动食用触发一次性效果（可触发「颊囊」额外回血、「反刍」4s 后复吃与「轻装」加速）。',
    };
  }

  // 7. Species-specific boosters (Light Ball, Thick Club, Leek, Soul Dew, Adamant/Lustrous/Griseous Orb, Rusted Sword/Shield, Booster/Deep Sea Tooth/Scale, etc.)
  if (/if held by (a|an) /i.test(desc)) {
    return {
      cat: '专属强化',
      hook: '`Passive`',
      orig: origZh,
      adapt: '指定宝可梦携带时常驻生效，按原版精确倍率直接强化攻防、属性威力、暴击率或切换专属形态（苍响/藏玛然特腐朽剑盾不可拍落）。',
    };
  }

  // 8. 1.2x Type boosters (Charcoal, Mystic Water, Magnet, Black Belt, etc.)
  if (/attacks have 1\.2x power/i.test(desc)) {
    return {
      cat: '常驻增益',
      hook: '`Passive`',
      orig: origZh,
      adapt: '对应属性的所有直接攻击招式威力常驻 ×1.2（无任何副作用，适合需要自由切换 4 个技能槽的即时连招手）。',
    };
  }

  // 9. Single-use hit-absorbers (Absorb Bulb, Cell Battery, Luminous Moss, Snowball)
  if (/if hit by a .* attack\. single use/i.test(desc)) {
    return {
      cat: '一次性触发',
      hook: '`OnAfterHit`',
      orig: origZh,
      adapt: '首次受到对应属性攻击命中且存活后消耗触发，立即提升对应能力 +1 级（双打可主动配合队友弱威力冲浪/放电触发）。',
    };
  }

  // 10. EV training Power items / Macho Brace
  if (/speed is halved/i.test(desc)) {
    return {
      cat: '锁招/代价型',
      hook: '`Passive`（减速）',
      orig: origZh,
      adapt: '携带者移速与冲刺速度减半（戏法空间下反而获得速度反转优势，常用于戏法空间队特化或戏法塞给对手）。',
    };
  }

  // 11. Poké Balls, Fossils, Evolution Stones, Sweets, Mail, Treasures, Mint/BottleCap (non-combat held)
  if (/evolves|fossil|poke ball|catch|hyper training|stat.*ev|base stat|no competitive|gleam|mail|wild pokemon|cannot be used|berry juice/i.test(desc) ||
      id.endsWith('ball') || id.endsWith('fossil') || id.endsWith('sweet') || id.endsWith('mint') || id === 'mail') {
    if (id === 'berryjuice') {
      return {
        cat: '一次性触发',
        hook: '`Threshold`（血线回复）',
        orig: origZh,
        adapt: 'HP 跌至 1/2 或以下时自动消耗回复固定 HP（按耐久系数同比例换算，低等级赛制强势续航道具）。',
      };
    }
    return {
      cat: '进化/收集(非对战)',
      hook: '`NonCombat`（仅投掷数据）',
      orig: origZh,
      adapt: '属于原版进化/捕获/育成道具，实时对战携带无常驻特效；仅保留道具 ID 与原版「投掷（Fling）」基础威力查表。',
    };
  }

  // Default fallback
  return {
    cat: '常驻增益',
    hook: '`Passive` / `CustomHook`',
    orig: origZh,
    adapt: '按原版精确触发时机挂载至 `IBattleEventHook` 实时结算（单次消耗类触发后即时移除并联动「轻装/杂技」）。',
  };
}

// ============================================================================
// TRAINER ACTIVE ITEMS (00-trainer-items.md, max 3 per battle)
// ============================================================================

const TRAINER_ITEMS = [
  { name: '全满药', id: 'fullrestore', cat: '恢复+解异常', effect: '回复目标宝可梦全部 HP 并治愈所有非挥发性异常状态与混乱。', cast: '引导 `1.2s`，共享冷却 `15s`', adapt: '最高价值急救道具。使用后训练家向场上投出回复光球，`1.2s` 引导期间宝可梦可缓慢走位但不可施法；引导完成瞬间瞬间回满 HP 并清除异常。受「回复封锁」阻断回复部分。' },
  { name: '全复药', id: 'maxpotion', cat: '满血恢复', effect: '回复目标宝可梦全部 HP（不解除异常状态）。', cast: '引导 `1.1s`，共享冷却 `14s`', adapt: '专注大额回血，引导略短于全满药；适用于被爆发压至残血的坦克型宝可梦续命。' },
  { name: '厉害伤药', id: 'hyperpotion', cat: '中量恢复', effect: '回复固定 120 HP（按对战耐久系数等比缩放，约回复 45%~60% 最大 HP）。', cast: '引导 `0.9s`，共享冷却 `12s`', adapt: '引导时间更短、被对手远程打断风险更低的中快速回复手段。' },
  { name: '好伤药', id: 'superpotion', cat: '轻度恢复', effect: '回复固定 60 HP（按耐久系数等比缩放，约回复 25%~35% 最大 HP）。', cast: '引导 `0.7s`，共享冷却 `10s`', adapt: '轻量快喝型回血，用于微调血线维持满血特性（多重鳞片/结实）或脱出斩杀线。' },
  { name: '万能药', id: 'fullheal', cat: '全异常解除', effect: '治愈所有非挥发性异常状态（灼伤/中毒/剧毒/麻痹/冰冻/睡眠）与混乱。', cast: '引导 `0.6s`，共享冷却 `10s`', adapt: '针对睡眠/冰冻/麻痹硬控的极速解控道具，引导极短且可在宝可梦被控期间由训练家直接投掷解除！' },
  { name: '解麻药 / 灼伤药 / 解冻药 / 解毒药 / 解眠药', id: 'status_cures', cat: '定向解异常', effect: '定向解除对应单一异常状态。', cast: '引导 `0.5s`，共享冷却 `8s`', adapt: '单向解控读条最短，适合针对特定环境阵容携带。' },
  { name: '活力碎片', id: 'revive', cat: '复活补员', effect: '令 1 只已倒下的备战宝可梦复活并恢复 50% 最大 HP。', cast: '引导 `1.5s`，共享冷却 `18s`', adapt: '仅对后备已倒下槽位使用（场上当前存活宝可梦需保持安全走位完成 `1.5s` 引导，期间若当前在场宝可梦倒下则引导中断不消耗道具）；建议在竞技规则中限制同局最多携带 1 个活力类道具。' },
  { name: '活力块', id: 'maxrevive', cat: '满血复活', effect: '令 1 只已倒下的备战宝可梦复活并恢复 100% 最大 HP。', cast: '引导 `1.8s`，共享冷却 `20s`', adapt: '极高战略价值，附带最长引导时间与醒目全屏金色光柱提示对手，可被对手强压当前在场宝可梦迫使其闪避取消。' },
  { name: '力量强化 / 特攻强化', id: 'xattack_xspatk', cat: '进攻强化', effect: '令当前在场宝可梦物攻或特攻提升 +2 级（离场重置）。', cast: '引导 `0.8s`，共享冷却 `12s`', adapt: '等价于不占技能槽的一次强化，适合 4 攻手在安全拉扯窗口快速起爆。' },
  { name: '防御强化 / 特防强化', id: 'xdefense_xspdef', cat: '防御强化', effect: '令当前在场宝可梦物防或特防提升 +2 级（离场重置）。', cast: '引导 `0.8s`，共享冷却 `12s`', adapt: '应对敌方强攻手或极巨化爆发期的应急站场手段。' },
  { name: '速度强化', id: 'xspeed', cat: '机动强化', effect: '令当前在场宝可梦速度提升 +2 级（离场重置）。', cast: '引导 `0.8s`，共享冷却 `12s`', adapt: '大幅提升移速、冲刺与拉扯能力，助低速主力追击或规避大范围预警。' },
  { name: '命中强化', id: 'xaccuracy', cat: '轮盘强化', effect: '令当前在场宝可梦命中率提升 +2 级（离场重置）。', cast: '引导 `0.8s`，共享冷却 `12s`', adapt: '直接大幅放大施法轮盘宽度与有效半径，让打雷/暴风雪/真气弹/催眠粉等高风险技能极易命中。' },
  { name: '要害攻击', id: 'direhit', cat: '暴击强化', effect: '令当前在场宝可梦要害阶级提升 +2 级（离场重置）。', cast: '引导 `0.8s`，共享冷却 `12s`', adapt: '配合高暴击招式或「狙击手」特性实现稳定 100% 暴击穿透对手防御强化。' },
];

function buildAll() {
  const { abZhName, abZhFlavor, itZhName, itZhFlavor, spZhName } = loadPokeApiMaps();
  const abilities = JSON.parse(fs.readFileSync(path.join(ROOT, 'data', 'generated', 'abilities.json'), 'utf8'));
  const items = JSON.parse(fs.readFileSync(path.join(ROOT, 'data', 'generated', 'items.json'), 'utf8'));

  // -------------------------------------------------------------------------
  // 1. EMIT ABILITIES (docs/abilities_desgin/)
  // -------------------------------------------------------------------------
  fs.mkdirSync(AB_OUT, { recursive: true });
  const AB_GENS = [
    { gen: 3, key: '03-gen3', title: '第三世代特性（Gen 3 · 特性系统初登场）' },
    { gen: 4, key: '04-gen4', title: '第四世代特性（Gen 4）' },
    { gen: 5, key: '05-gen5', title: '第五世代特性（Gen 5）' },
    { gen: 6, key: '06-gen6', title: '第六世代特性（Gen 6 · 含 Mega 专属特性）' },
    { gen: 7, key: '07-gen7', title: '第七世代特性（Gen 7）' },
    { gen: 8, key: '08-gen8', title: '第八世代特性（Gen 8）' },
    { gen: 9, key: '09-gen9', title: '第九世代及扩展特性（Gen 9 + 占位条目）' },
  ];

  const abBuckets = new Map(AB_GENS.map(g => [g.gen, []]));
  const abCatCounts = {};
  const abMissingZh = [];

  for (const a of abilities) {
    const dexAb = Dex.abilities.get(a.id);
    let gen = dexAb.gen || 9;
    if (gen < 3) gen = 9; // put noability (gen=0) into 09-gen9 appendix table cleanly
    const zh = ABILITY_ZH_OVERRIDES[a.id] || abZhName.get(a.id);
    if (!zh) abMissingZh.push(a.id);
    const zhFlavor = abZhFlavor.get(a.id) || '';
    const info = adaptAbility(a, dexAb, zhFlavor);
    abCatCounts[info.cat] = (abCatCounts[info.cat] || 0) + 1;
    abBuckets.get(gen).push({ ...a, gen, zh: zh || a.name, ...info });
  }

  for (const g of AB_GENS) {
    const list = abBuckets.get(g.gen).sort((a, b) => (a.num || 9999) - (b.num || 9999) || a.id.localeCompare(b.id));
    const lines = [
      `# ${g.title}`,
      '',
      `> 共 **${list.length}** 条特性。统一即时化口径与 \`IBattleEventHook\` 钩子说明见 [README](./README.md)；数据源 \`data/generated/abilities.json\` + Showdown 世代元数据 + PokeAPI 官方简中名。`,
      '',
      '| 特性名 (`ID` · `#编号`) | 触发时机 (`Hook`) | 适配分类 | 原版核心机制 | 即时战斗适配描述 |',
      '| :--- | :--- | :--- | :--- | :--- |',
    ];
    for (const r of list) {
      const titleCell = `**${esc(r.zh)}**（\`${r.id}\` · #${r.num}）`;
      lines.push(`| ${titleCell} | ${esc(r.hook)} | ${esc(r.cat)} | ${esc(r.orig)} | ${esc(r.adapt)} |`);
    }
    lines.push('');
    fs.writeFileSync(path.join(AB_OUT, `${g.key}.md`), lines.join('\n'), 'utf8');
  }

  const abReadme = [
    '# 宝可梦全世代特性即时化适配描述（全 317 条）',
    '',
    '> 依据 [需求文档2.md](../需求文档2.md) 与 [系统技术架构与分模块开发蓝图.md](../系统技术架构与分模块开发蓝图.md) 编写，覆盖 `data/generated/abilities.json` 全部 **317 条特性**，全部统一挂载至纯 C# 核心层的 `IBattleEventHook` 事件管线。',
    '> 注：宝可梦正统系列从 **第三世代（红蓝宝石）** 起正式引入特性系统，第一、二世代原版无独立特性表（初代/二代宝可梦在后续世代获得的特性已按其特性初登场世代归档）。',
    '',
    '## 1. 按世代文件索引',
    '',
    '| 文件 | 世代 | 特性数 |',
    '| :--- | :--- | :---: |',
    ...AB_GENS.map(g => `| [${g.key}.md](./${g.key}.md) | ${g.title} | ${abBuckets.get(g.gen).length} |`),
    `| **合计** | — | **${abilities.length}** |`,
    '',
    '## 2. 即时化统一换算口径',
    '',
    '- **回合周期 → 实时秒数**：原版“每回合结束触发”的特性按场景分为 `2.0s~2.5s`（回血/掉血 DoT）、`3.0s`（异常净化/蜕皮）、`5.0s~6.0s`（加速/心情不定等高强度阶级滚动）。',
    '- **速度类特性 → 立体机动**：悠游自如/叶绿素/拨沙/拨雪/轻装等提升基础移速、冲刺速度，并提供受上限（10%）约束的常规蓄力微加速。',
    '- **命中/闪避特性 → 施法轮盘与闪避无敌帧**：复眼/活力直接缩放非必中施法轮盘宽度与半径；无防守升级为射程内自动锁定必中；沙隐/雪隐延长闪避无敌帧与缩短闪避冷却。',
    '- **先制类特性 → 蓄力梯度与拦截**：恶作剧之心/疾风之翼/先行治疗按对应先制度档位缩短蓄力前摇；鲜艳之躯/女王的威严/尾甲在 `OnBeforeHit` 统一拦截所有 `Priority > 0` 招式。',
    '- **禁切/离场特性 → 方案 4 混合切换联动**：踩影/沙穴/磁力锁死敌方主动切换槽（游击技与美丽空壳可脱离）；再生力/自然回复在收回精灵球瞬间生效。',
    '',
    '## 3. 适配分类统计',
    '',
    '| 适配分类 | 条数 |',
    '| :--- | :---: |',
    ...Object.entries(abCatCounts).sort((a, b) => b[1] - a[1]).map(([k, v]) => `| ${k} | ${v} |`),
    '',
  ];
  fs.writeFileSync(path.join(AB_OUT, 'README.md'), abReadme.join('\n'), 'utf8');

  // -------------------------------------------------------------------------
  // 2. EMIT ITEMS (docs/items_desgin/)
  // -------------------------------------------------------------------------
  fs.mkdirSync(IT_OUT, { recursive: true });
  const IT_GENS = [
    { gen: 1, key: '01-gen1', title: '第一世代道具（Gen 1 · 经典进化石/化石等）' },
    { gen: 2, key: '02-gen2', title: '第二世代道具（Gen 2 · 携带道具系统初登场）' },
    { gen: 3, key: '03-gen3', title: '第三世代道具（Gen 3 · 讲究头带与完整树果体系）' },
    { gen: 4, key: '04-gen4', title: '第四世代道具（Gen 4 · 命玉/披带/围巾/天气岩/石板）' },
    { gen: 5, key: '05-gen5', title: '第五世代道具（Gen 5 · 奇石/气球/宝石/脱出按键/卡带）' },
    { gen: 6, key: '06-gen6', title: '第六世代道具（Gen 6 · Mega 超级石/突击背心/弱点保险）' },
    { gen: 7, key: '07-gen7', title: '第七世代道具（Gen 7 · Z 纯晶/场地种子/存储碟）' },
    { gen: 8, key: '08-gen8', title: '第八世代道具（Gen 8 · 厚底靴/打空保险/避难背包等）' },
    { gen: 9, key: '09-gen9', title: '第九世代及扩展道具（Gen 9 · 驱劲能量/密探斗篷/面具/新超级石）' },
  ];

  const itBuckets = new Map(IT_GENS.map(g => [g.gen, []]));
  const itCatCounts = {};
  const itMissingZh = [];

  for (const it of items) {
    const dexIt = Dex.items.get(it.id);
    const gen = (dexIt.gen >= 1 && dexIt.gen <= 9) ? dexIt.gen : 9;
    const zh = ITEM_ZH_OVERRIDES[it.id] || itZhName.get(it.id);
    if (!zh) itMissingZh.push(it.id);
    const zhFlavor = itZhFlavor.get(it.id) || '';
    const info = adaptItem(it, dexIt, zhFlavor, spZhName);
    itCatCounts[info.cat] = (itCatCounts[info.cat] || 0) + 1;
    itBuckets.get(gen).push({ ...it, gen, zh: zh || it.name, ...info });
  }

  // Emit 00-trainer-items.md
  const trainerLines = [
    '# 训练家主动道具设计（单局限带 3 个）',
    '',
    '> 对应 [需求文档2.md](../需求文档2.md) 第 2.4 节「训练家主动道具」规范。训练家对战前从本表自选最多 **3 个道具** 装入局内 `Z / X / C` 快捷槽位；支持在联机房间规则中自由开启或关闭（纯竞技禁药模式）。',
    '',
    '## 1. 全局使用规则与防拖延平衡',
    '- **携带上限**：单局每位训练家最多携带/使用 **3 个**（不可超限，战前队伍构筑器配置）。',
    '- **引导读条**：点击使用后训练家向场上投掷光球，需 `0.5s ~ 1.8s` 引导时间；引导期间宝可梦可缓慢移动但**不可蓄力施法**，主动按闪避可取消引导且不消耗道具。',
    '- **共享冷却**：任意训练家道具生效后，3 个训练家道具槽进入 `8s ~ 20s` 全局冷却，防止瞬间连续嗑药破坏即时竞技节奏。',
    '- **打断与视觉提示**：使用道具时宝可梦脚下与头顶浮现醒目回复/强化光环与读条提示，便于对手把握时机压制。',
    '',
    '## 2. 训练家道具清单与即时参数',
    '',
    '| 道具名 (`ID`) | 分类 | 引导与冷却 | 原版核心效果 | 即时战斗适配细则 |',
    '| :--- | :--- | :--- | :--- | :--- |',
    ...TRAINER_ITEMS.map(t => `| **${esc(t.name)}**（\`${t.id}\`） | ${esc(t.cat)} | ${esc(t.cast)} | ${esc(t.effect)} | ${esc(t.adapt)} |`),
    '',
  ];
  fs.writeFileSync(path.join(IT_OUT, '00-trainer-items.md'), trainerLines.join('\n'), 'utf8');

  // Emit Gen 1-9 held items
  for (const g of IT_GENS) {
    const list = itBuckets.get(g.gen).sort((a, b) => (a.num || 99999) - (b.num || 99999) || a.id.localeCompare(b.id));
    const lines = [
      `# ${g.title}`,
      '',
      `> 共 **${list.length}** 件携带/原版道具。双层道具体系与即时化统一口径见 [README](./README.md)；数据源 \`data/generated/items.json\` + Showdown 世代元数据 + PokeAPI 官方简中名。`,
      '',
      '| 道具名 (`ID`) | 道具类别 | 触发时机 (`Hook`) | 原版核心效果 | 即时战斗适配描述 |',
      '| :--- | :--- | :--- | :--- | :--- |',
    ];
    for (const r of list) {
      const titleCell = `**${esc(r.zh)}**（\`${r.id}\`）`;
      lines.push(`| ${titleCell} | ${esc(r.cat)} | ${esc(r.hook)} | ${esc(r.orig)} | ${esc(r.adapt)} |`);
    }
    lines.push('');
    fs.writeFileSync(path.join(IT_OUT, `${g.key}.md`), lines.join('\n'), 'utf8');
  }

  const itReadme = [
    '# 宝可梦全世代道具即时化适配描述（581 件携带道具 + 训练家主动道具）',
    '',
    '> 依据 [需求文档2.md](../需求文档2.md) 第 2.4 节双层道具体系编写：包含 **训练家局内主动道具（单局限带 3 个）** 与 `data/generated/items.json` 全部 **581 件宝可梦携带道具（Gen 1–9）**。',
    '',
    '## 1. 按世代文件索引',
    '',
    '| 文件 | 分类 / 世代 | 条目数 |',
    '| :--- | :--- | :---: |',
    `| [00-trainer-items.md](./00-trainer-items.md) | **训练家主动道具（单局限带 3 个）** | ${TRAINER_ITEMS.length} 类 |`,
    ...IT_GENS.map(g => `| [${g.key}.md](./${g.key}.md) | ${g.title} | ${itBuckets.get(g.gen).length} |`),
    `| **携带道具合计** | **Gen 1–9 全量** | **${items.length}** |`,
    '',
    '## 2. 即时化核心设计原则',
    '',
    '- **锁招代价型（讲究系列 / 突击背心）**：讲究头带/眼镜/围巾释放任意招式后立刻锁死其余 3 个技能槽，直至通过方案 4 切换离场才解锁；突击背心开局即锁死所有变化招式槽。',
    '- **周期回复/扣血（吃剩的东西 / 黑色污泥 / 附着针）**：统一按 `2.5s` 间隔触发一次周期结算（受对局耐久系数等比缩放）。',
    '- **保命防瞬杀（气势披带）**：保留 1 HP 同时附带 `0.25s` 极短防余伤保护，避免单次爆炸判定残留导致体验穿帮（多段招式仍可破披带击倒）。',
    '- **PP 恢复道具（苹野果等）**：按本项目 `CD = 60 / PP` 理念即时化为“自动清空单个刚进冷却大招的剩余 CD”。',
    '- **命中/先制类道具（广角镜 / 先制之爪 / 打空保险）**：直接联动施法轮盘宽度缩放、蓄力前摇加速与轮盘空招触发补偿。',
    '- **世代专属道具（Mega 超级石 / Z 纯晶 / 原始宝珠 / 厄诡椪面具）**：全数不可被拍落/戏法移除，直接联动局内 `G` 键系统激活槽。',
    '',
    '## 3. 携带道具分类统计',
    '',
    '| 道具类别 | 条数 |',
    '| :--- | :---: |',
    ...Object.entries(itCatCounts).sort((a, b) => b[1] - a[1]).map(([k, v]) => `| ${k} | ${v} |`),
    '',
  ];
  fs.writeFileSync(path.join(IT_OUT, 'README.md'), itReadme.join('\n'), 'utf8');

  // Strict verification
  let abTotal = 0; for (const g of AB_GENS) abTotal += abBuckets.get(g.gen).length;
  let itTotal = 0; for (const g of IT_GENS) itTotal += itBuckets.get(g.gen).length;
  console.log(`Abilities emitted: ${abTotal}/${abilities.length}, missingZh=${abMissingZh.length}`);
  console.log(`Items emitted: ${itTotal}/${items.length} (+ ${TRAINER_ITEMS.length} trainer item groups), missingZh=${itMissingZh.length}`);
  if (abTotal !== abilities.length || itTotal !== items.length || abMissingZh.length || itMissingZh.length) {
    console.error('Verification failed!', { abMissingZh, itMissingZh });
    process.exit(1);
  }
  console.log('Catalog docs verification PASSED!');
}

buildAll();
