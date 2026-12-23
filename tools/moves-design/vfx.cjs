'use strict';
const fs = require('fs');
const path = require('path');

const ROOT = path.resolve(__dirname, '..', '..');
const CUSTOM_DIR = path.join(ROOT, 'data', 'custom_moves');
const OUT_JSON = path.join(ROOT, 'data', 'generated', 'vfx_descriptions_zh.json');

const PRESET_DESC = {
  cleave: '高速斩击光弧斜切目标，附带锐利拖尾与金属闪光',
  claw: '三道撕裂爪痕依次划破空气，迸发属性火花',
  bite: '能量化上下利齿急速咬合，瞬间收束爆裂',
  flurry: '连环拳影错峰轰击，每段拳风独立炸开气浪',
  strike: '贴身重击冲击波迸发，拳脚落点激起高亮闪环',
  bolt: '锯齿状主副双层电弧贯穿目标，落点炸开电光火花',
  beam: '高能光束直穿直线路径，核心白炽高光并伴随散逸粒子',
  flare: '滚烫焰流沿路径翻涌升腾，尾焰化作火星与金光扩散',
  torrent: '激流高压浪涌奔袭目标，水花四溅并泛起白沫高光',
  frost: '锐利冰晶棱柱破空激射，命中处绽放寒霜碎芒',
  wind: '旋风气刃高速卷动，羽毛与风环逐层扩散',
  meteor: '多枚能量陨石/冰锥/岩石自高空斜坠轰砸落点',
  rift: '大地裂隙沿冲击波放射撕开，伴随碎石飞溅与低频震感',
  nova: '球形能量波剧烈膨胀爆轰，边缘环带高速外扩',
  field: '场地能量脉冲从自身铺展至全场，重塑地面光纹',
  guard: '六边形晶体能量护盾在身前张开，抵御攻击时泛起涟漪',
  prism: '多面棱镜折射光幕展开，连线光栅形成防护结界',
  voice: '扇形声波圆弧层层推进，随距离逐圈扩张',
  pulse: '同心圆能量脉冲连续涌出，空气产生波形扭曲',
  aura: '强化光环自脚下升腾聚拢，能量粒子盘旋汇入体内',
  heal: '翠绿十字微光与柔光粒子自下而上漂浮环绕自身',
  trap: '尖刺/陷阱物件沿弧线散落至敌方场地并半嵌入地面',
  spores: '孢子与叶片在空中缓慢飘散坠落，形成持续区域雾尘',
  hex: '诡秘暗色微粒从四周向目标急速汇聚吞噬',
  drain: '多缕生命能量光流自目标体内逆向抽回施法者',
  vortex: '高速旋转的漩涡光弧持续缠绕目标并扬起中心残影',
  barrage: '多发能量弹幕错峰齐射，弧线轨迹交错命中',
  bind: '能量锁链/藤蔓三圈螺旋收紧并捆缚目标周身',
  mist: '半透明元素毒雾/烟幕在目标周围膨胀升腾',
  gaze: '慑人瞳孔光纹在目标上方骤然睁开并释放精神波',
  exchange: '两道光环沿相反弧线互换穿梭，直观展现状态交换',
  orb: '凝聚饱满的高亮能量球高速飞向目标，命中时炸裂扩散'
};

const TEX_ZH = {
  sword: '剑锋', rightclaw: '利爪', rightslash: '斩光', rightchop: '手刀', topbite: '獠牙',
  fist: '拳影', fist1: '重拳', foot: '飞踢', impact: '冲击星', lightning: '闪电',
  electroball: '电球', fireball: '火球', flareball: '爆炎球', bluefireball: '苍蓝龙焰',
  waterwisp: '水涡', icicle: '冰锥', iceball: '寒冰球', feather: '风羽',
  rock1: '岩块', rock2: '巨岩', rock3: '地裂石', leaf1: '锐叶', leaf2: '落叶',
  mistball: '念力球', energyball: '能量球', shadowball: '暗影球', purplewisp: '幽毒雾',
  blackwisp: '黑雾', mudwisp: '泥浪', poisonwisp: '毒雾', wisp: '白雾',
  greenmetal1: '虫光', greenmetal2: '钢芒', petal: '花瓣', heart: '爱心光',
  shine: '星辉', sound: '声纹', stare: '凝视瞳', web: '蛛网', caltrop: '铁菱',
  poisoncaltrop: '毒菱', gear: '齿轮', bone: '骨棒', switchleft: '交换环'
};

const TELEGRAPH_ZH = {
  bolt: '电弧聚拢蓄势',
  flare: '火星向周身汇聚',
  frost: '寒霜微粒旋绕凝聚',
  torrent: '水汽旋流集聚',
  guard: '护盾微光即刻成形',
  prism: '棱镜纹路浮现',
  heal: '翠绿光点温和聚拢',
  aura: '强化气息环绕升起',
  strike: '重心下沉，脚下亮起突进焦点环',
  claw: '爪尖寒光一闪，脚下亮起突进焦点环',
  cleave: '锋刃蓄光，脚下亮起突进焦点环',
  flurry: '双拳燃起气劲，脚下亮起突进焦点环',
  bite: '口部暗芒凝聚，脚下亮起突进焦点环',
  beam: '核心能量极速压缩成亮点'
};

function readCustomVfx(id) {
  const file = path.join(CUSTOM_DIR, id + '.json');
  if (!fs.existsSync(file)) return null;
  const raw = JSON.parse(fs.readFileSync(file, 'utf8').replace(/^\uFEFF/, ''));
  return raw.vfx || null;
}

function feelTier(shake, hitstop) {
  if (hitstop >= 0.045 || shake >= 0.42) return '重磅冲击';
  if (hitstop >= 0.035 || shake >= 0.28) return '扎实重击';
  if (hitstop > 0 || shake > 0) return '利落轻击';
  return '柔和演出';
}

function buildVfxEntry(fact) {
  const v = readCustomVfx(fact.id) || {};
  const preset = v.preset || (fact.category === 'Status' ? 'aura' : 'orb');
  const tex = TEX_ZH[v.texture] || v.texture || '能量光';
  const color = v.dynamicLightColor || '#ffe5bf';
  const intensity = typeof v.intensity === 'number' ? v.intensity : 1;
  const beats = typeof v.beats === 'number' ? v.beats : 1;
  const frames = typeof v.durationFrames === 'number' ? v.durationFrames : 22;
  const shake = typeof v.cameraShake === 'number' ? v.cameraShake : 0;
  const hitstop = typeof v.hitstopSec === 'number' ? v.hitstopSec : 0;
  const isMelee = fact.archetype === 'melee_strike';
  const isUltimate = !!(fact.effects && (fact.effects.isZ || fact.effects.isMax));

  const telegraph = TELEGRAPH_ZH[preset] || (isMelee ? '脚下亮起突进焦点环，凝聚冲击气势' : '属性光点向施法者中心收束');
  const lungePart = isMelee ? '释放时拖出 3 段主题色残影并向前突进贴身；' : '';
  const ultimatePart = isUltimate ? '触发全屏级高能爆发与加强版动态照明；' : '';
  const release = `${ultimatePart}${lungePart}${PRESET_DESC[preset] || '能量特效高速释放'}（主光色 ${color} · 贴图「${tex}」 · 强度 ${intensity.toFixed(2)} · 持续 ${(frames / 60).toFixed(2)}s${beats > 1 ? ` · ${beats} 段节拍` : ''}）`;

  const feel = feelTier(shake, hitstop);
  const impact = fact.category === 'Status'
    ? `效果落地：${feel}，无受击硬直（震屏 0 · 顿帧 0ms）`
    : `命中反馈：${feel}（震屏 ${(shake * 100).toFixed(0)}% · 顿帧 ${Math.round(hitstop * 1000)}ms${beats > 1 ? ` · 连击火花逐段放大` : ''}）；绝佳触发双层冲击环与碎芒，暴击触发十字星爆闪`;

  const summary = `前摇：${telegraph}；释放：${release}；${impact}`;
  return {
    preset,
    texture: v.texture || '',
    color,
    intensity,
    beats,
    durationFrames: frames,
    cameraShake: shake,
    hitstopSec: hitstop,
    telegraph,
    release,
    impact,
    summary
  };
}

function writeVfxMap(facts) {
  const map = {};
  for (const f of facts) map[f.id] = buildVfxEntry(f);
  fs.mkdirSync(path.dirname(OUT_JSON), { recursive: true });
  fs.writeFileSync(OUT_JSON, JSON.stringify(map, null, 2) + '\n');
  return map;
}

module.exports = { buildVfxEntry, writeVfxMap, PRESET_DESC, TEX_ZH };
