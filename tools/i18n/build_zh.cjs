'use strict';
const fs = require('fs');
const path = require('path');

const ROOT = path.resolve(__dirname, '..', '..');
const GEN = path.join(ROOT, 'data', 'generated');
const CACHE = path.join(ROOT, 'tools', 'catalog-design', '.cache');
const OUT = path.join(GEN, 'i18n_zh.json');

const { ABILITY_ZH_OVERRIDES, ITEM_ZH_OVERRIDES, TYPE_ZH } = require('../catalog-design/zh_overrides.cjs');
const MOVE_NAMES = JSON.parse(fs.readFileSync(path.join(ROOT, 'tools', 'moves-design', 'data', 'names_zh.json'), 'utf8'));
const VFX_MAP = JSON.parse(fs.readFileSync(path.join(GEN, 'vfx_descriptions_zh.json'), 'utf8'));
const FACTS_PATH = path.join(ROOT, 'tools', 'moves-design', '.cache', 'facts.json');
const MOVE_FACTS = fs.existsSync(FACTS_PATH) ? JSON.parse(fs.readFileSync(FACTS_PATH, 'utf8')) : [];
const MOVE_NOTES = new Map(MOVE_FACTS.map(f => [f.id, f.note || '']));

const POKEDEX = JSON.parse(fs.readFileSync(path.join(GEN, 'pokedex.json'), 'utf8'));
const ABILITIES = JSON.parse(fs.readFileSync(path.join(GEN, 'abilities.json'), 'utf8'));
const ITEMS = JSON.parse(fs.readFileSync(path.join(GEN, 'items.json'), 'utf8'));
const NATURES = JSON.parse(fs.readFileSync(path.join(GEN, 'natures.json'), 'utf8'));
const MOVES = JSON.parse(fs.readFileSync(path.join(GEN, 'moves_base.json'), 'utf8'));

const norm = s => String(s || '').toLowerCase().replace(/[^a-z0-9]/g, '');

function parseCsv(filePath) {
  const text = fs.readFileSync(filePath, 'utf8');
  const rows = [];
  let row = [], cur = '', inQ = false;
  for (let i = 0; i < text.length; i++) {
    const ch = text[i];
    if (inQ) {
      if (ch === '"') {
        if (text[i + 1] === '"') { cur += '"'; i++; }
        else inQ = false;
      } else cur += ch;
    } else {
      if (ch === '"') inQ = true;
      else if (ch === ',') { row.push(cur); cur = ''; }
      else if (ch === '\n' || ch === '\r') {
        if (ch === '\r' && text[i + 1] === '\n') i++;
        row.push(cur); cur = '';
        if (row.length > 1 || row[0] !== '') rows.push(row);
        row = [];
      } else cur += ch;
    }
  }
  if (cur.length || row.length) { row.push(cur); rows.push(row); }
  return rows;
}

function loadNamesByLang(csvPath) {
  const rows = parseCsv(csvPath);
  const enById = new Map();
  const zhById = new Map();
  for (let i = 1; i < rows.length; i++) {
    const [id, lang, name] = rows[i];
    if (lang === '9') enById.set(id, name);
    else if (lang === '12') zhById.set(id, name);
  }
  const bySlug = new Map();
  for (const [id, zh] of zhById) {
    const en = enById.get(id);
    if (en) bySlug.set(norm(en), zh);
  }
  return { enById, zhById, bySlug };
}

function loadFlavorZh(csvPath, slugById, preferredLang = '12') {
  const rows = parseCsv(csvPath);
  const best = new Map(); // slug -> { ver, text }
  for (let i = 1; i < rows.length; i++) {
    const [id, ver, lang, raw] = rows[i];
    if (lang !== preferredLang) continue;
    const slug = slugById.get(id);
    if (!slug) continue;
    const clean = String(raw || '').replace(/[\r\n]+/g, ' ').replace(/\s+/g, ' ').trim();
    if (!clean) continue;
    const v = Number(ver) || 0;
    const prev = best.get(slug);
    if (!prev || v >= prev.ver) best.set(slug, { ver: v, text: clean });
  }
  const out = new Map();
  for (const [k, v] of best) out.set(k, v.text);
  return out;
}

const FORME_ZH = {
  'mega': '超级',
  'mega-x': '超级X',
  'mega-y': '超级Y',
  'mega-z': '超级Z',
  'alola': '阿罗拉',
  'galar': '伽勒尔',
  'hisui': '洗翠',
  'paldea': '帕底亚',
  'paldea-combat': '帕底亚·斗战种',
  'paldea-blaze': '帕底亚·火炽种',
  'paldea-aqua': '帕底亚·水澜种',
  'gmax': '超极巨',
  'origin': '起源',
  'therian': '灵兽',
  'incarnate': '化身',
  'ash': '小智版',
  'primal': '原始',
  'ultra': '究极',
  'crowned': '剑/盾之王',
  'eternamax': '无极巨',
  'wellspring': '水井面具',
  'hearthflame': '火灶面具',
  'cornerstone': '础石面具',
  'teal': '碧草面具',
  'wellspring-tera': '水井太晶',
  'hearthflame-tera': '火灶太晶',
  'cornerstone-tera': '础石太晶',
  'teal-tera': '碧草太晶',
  'bloodmoon': '赫月',
  'rapid-strike': '连击流',
  'rapid-strike-gmax': '连击流·超极巨',
  'single-strike-gmax': '一击流·超极巨',
  'ice': '白马',
  'shadow': '黑马',
  'dusk': '黄昏',
  'dawn': '拂晓',
  'dusk-mane': '黄昏之鬃',
  'dawn-wings': '拂晓之翼',
  'midnight': '黑夜',
  'midday': '白昼',
  'sky': '天空',
  'attack': '攻击',
  'defense': '防御',
  'speed': '速度',
  'heat': '加热',
  'wash': '清洗',
  'frost': '结冰',
  'fan': '旋转',
  'mow': '切割',
  'sandy': '砂土',
  'trash': '垃圾',
  'plant': '草木',
  'sunshine': '晴天',
  'sunny': '太阳',
  'rainy': '雨水',
  'snowy': '雪云',
  'zen': '达摩',
  'galar-zen': '伽勒尔·达摩',
  'pirouette': '舞步',
  'black': '暗黑',
  'white': '焰白',
  'resolute': '觉悟',
  'blade': '刀剑',
  'shield': '盾牌',
  'unbound': '解放',
  '10%': '10%',
  'complete': '完全体',
  'sensu': '轻盈',
  'pom-pom': '啪滋',
  'pau': '呼拉',
  'baile': '热辣',
  'school': '鱼群',
  'meteor': '流星',
  'busted': '现形',
  'low-key': '低调',
  'noice': '解冻',
  'hangry': '空腹',
  'hero': '全能',
  'roaming': '徒步',
  'terastal': '太晶',
  'stellar': '星晶',
  'male': '雄性',
  'female': '雌性',
  'f': '雌性',
  'm': '雄性',
  'four': '四只',
  'three-segment': '三节',
  'two-segment': '两节',
  'starter': '搭档',
  'original': '原始',
  'cosplay': '换装',
  'rock-star': '摇滚',
  'belle': '贵妇',
  'pop-star': '偶像',
  'phd': '博士',
  'libre': '面罩',
  'partner': '搭档',
  'alola-cap': '阿罗拉帽',
  'galar-cap': '伽勒尔帽',
  'world-cap': '世界帽',
  'kanto-cap': '关都帽',
  'hoenn-cap': '丰缘帽',
  'sinnoh-cap': '神奥帽',
  'unova-cap': '合众帽',
  'kalos-cap': '卡洛斯帽',
  'artisan': '杰作',
  'masterpiece': '杰作',
  'antique': '真品',
  'stretchy': '平挺',
  'droopy': '下垂',
  'curly': '上弓',
  'black-striped': '黑纹',
  'white-striped': '白纹',
  'blue-striped': '蓝纹',
  'east': '东海',
  'west': '西海',
  'spring': '春天',
  'summer': '夏天',
  'autumn': '秋天',
  'winter': '冬天',
  'ordinary': '平常',
  'aria': '歌声',
  'red-meteor': '红流星',
  'orange-meteor': '橙流星',
  'yellow-meteor': '黄流星',
  'green-meteor': '绿流星',
  'blue-meteor': '蓝流星',
  'indigo-meteor': '靛流星',
  'violet-meteor': '紫流星'
};

const NATURE_ZH = {
  hardy: '勤奋', lonely: '怕寂寞', brave: '勇敢', adamant: '固执', naughty: '顽皮',
  bold: '大胆', docile: '坦率', relaxed: '悠闲', impish: '淘气', lax: '乐天',
  timid: '胆小', hasty: '急躁', serious: '认真', jolly: '爽朗', naive: '天真',
  modest: '内敛', mild: '慢吞吞', quiet: '冷静', bashful: '害羞', rash: '马虎',
  calm: '温和', gentle: '温顺', sassy: '自大', careful: '慎重', quirky: '浮躁'
};
const STAT_LABEL = { atk: '攻击', def: '防御', spa: '特攻', spd: '特防', spe: '速度' };

// Species names from PokeAPI CSV
const spRows = parseCsv(path.join(CACHE, 'pokemon_species_names.csv'));
const spZhByNum = new Map();
const spSlugByNum = new Map();
for (let i = 1; i < spRows.length; i++) {
  const [num, lang, name] = spRows[i];
  const n = Number(num);
  if (lang === '12') spZhByNum.set(n, name);
  else if (lang === '9') spSlugByNum.set(n, norm(name));
}

const species = {};
for (const s of POKEDEX) {
  const baseZh = spZhByNum.get(s.num) || s.name;
  if (!s.forme) {
    species[s.id] = baseZh;
    continue;
  }
  const fKey = s.forme.toLowerCase();
  if (fKey === 'gmax') species[s.id] = `超极巨${baseZh}`;
  else if (fKey === 'mega') species[s.id] = `超级${baseZh}`;
  else if (fKey === 'mega-x') species[s.id] = `超级${baseZh} X`;
  else if (fKey === 'mega-y') species[s.id] = `超级${baseZh} Y`;
  else if (fKey === 'mega-z') species[s.id] = `超级${baseZh} Z`;
  else if (fKey === 'primal') species[s.id] = `原始${baseZh}`;
  else if (fKey === 'eternamax') species[s.id] = `无极巨${baseZh}`;
  else if (FORME_ZH[fKey]) species[s.id] = `${baseZh}（${FORME_ZH[fKey]}）`;
  else {
    const parts = fKey.split('-').map(p => FORME_ZH[p] || p);
    species[s.id] = `${baseZh}（${parts.join('·')}）`;
  }
}

// Abilities
const abNames = loadNamesByLang(path.join(CACHE, 'ability_names.csv'));
const abSlugById = new Map();
for (const [id, en] of abNames.enById) abSlugById.set(id, norm(en));
const abFlavor = loadFlavorZh(path.join(CACHE, 'ability_flavor_text.csv'), abSlugById);
const abilities = {};
for (const a of ABILITIES) {
  const zhName = ABILITY_ZH_OVERRIDES[a.id] || abNames.bySlug.get(a.id) || a.name;
  const zhDesc = abFlavor.get(a.id) || a.description || '';
  abilities[a.id] = { name: zhName, desc: zhDesc };
}

// Items
const itNames = loadNamesByLang(path.join(CACHE, 'item_names.csv'));
const itSlugById = new Map();
for (const [id, en] of itNames.enById) itSlugById.set(id, norm(en));
const itFlavor = loadFlavorZh(path.join(CACHE, 'item_flavor_text.csv'), itSlugById);
const MEGA_STONE_EXTRA = {
  absolite: '阿勃梭鲁进化石', charizarditex: '喷火龙进化石X', charizarditey: '喷火龙进化石Y',
  scizorite: '巨钳螳螂进化石', greninjite: '甲贺忍蛙进化石', venusaurite: '妙蛙花进化石',
  blastoisinite: '水箭龟进化石', gengarite: '耿鬼进化石', lucarionite: '路卡利欧进化石',
  garchompite: '烈咬陆鲨进化石', salamencite: '暴飞龙进化石', metagrossite: '巨金怪进化石',
  tyranitarite: '班基拉斯进化石', alakazite: '胡地进化石', kangaskhanite: '袋兽进化石',
  mawilite: '大嘴娃进化石', gardevoirite: '沙奈朵进化石', galladite: '艾路雷朵进化石',
  swampertite: '巨沼怪进化石', sceptilite: '蜥蜴王进化石', blazikenite: '火焰鸡进化石',
  lopunnite: '长耳兔进化石', diancite: '蒂安希进化石', rayquazite: '烈空坐进化石',
  mewtwonitex: '超梦进化石X', mewtwonitey: '超梦进化石Y', latiasite: '拉帝亚斯进化石',
  latiosite: '拉帝欧斯进化石', blueorb: '靛蓝色宝珠', redorb: '朱红色宝珠',
  heavydutyboots: '厚底靴', protectivepads: '部位护垫', throatspay: '爽喉喷雾',
  throatspray: '爽喉喷雾', utilityumbrella: '万能伞', roomservice: '客房服务',
  blunderpolicy: '打空保险', ejectpack: '避难背包', boosterenergy: '驱劲能量',
  clearamulet: '清净坠饰', covertcloak: '密探斗篷', loadeddice: '机变骰子',
  punchingglove: '拳击手套', mirrorherb: '模仿香草', abilityshield: '特性护具',
  fairyfeather: '妖精之羽', wellspringmask: '水井面具', hearthflamemask: '火灶面具',
  cornerstonemask: '础石面具', rustedsword: '腐朽的剑', rustedshield: '腐朽的盾',
  adamantcrystal: '大金刚宝玉', lustrousglobe: '大白宝玉', griseouscore: '大白金宝玉',
  legendplate: '传说石板', blankplate: '一般石板', electricseed: '电气种子',
  psychicseed: '精神种子', grassyseed: '青草种子', mistyseed: '薄雾种子',
  terrainextender: '大地膜', adrenalineorb: '胆怯球', weaknesspolicy: '弱点保险',
  assaultvest: '突击背心', safetygoggles: '防尘护目镜', luminousmoss: '光苔',
  snowball: '雪球', pixieplate: '妖精石板', roseradite: '罗丝雷朵进化石',
  heavyball: '沉重球', beastball: '究极球', dreamball: '梦境球',
  cherishball: '贵重球', quickball: '先机球', duskball: '黑暗球',
  timerball: '计时球', repeatball: '重复球', fastball: '速度球',
  levelball: '等级球', lureball: '诱饵球', loveball: '甜蜜球',
  friendball: '友友球', moonball: '月亮球', sportball: '竞赛球', safariball: '狩猎球'
};
const items = {};
for (const i of ITEMS) {
  let zhName = ITEM_ZH_OVERRIDES[i.id] || itNames.bySlug.get(i.id) || MEGA_STONE_EXTRA[i.id] || '';
  if (!zhName && i.megaStone) {
    const baseId = Object.keys(i.megaStone)[0];
    if (baseId && species[baseId]) zhName = `${species[baseId]}进化石`;
  }
  if (!zhName) zhName = i.name;
  const zhDesc = itFlavor.get(i.id) || i.description || '';
  items[i.id] = { name: zhName, desc: zhDesc };
}

// Moves
const moves = {};
for (const m of MOVES) {
  const name = (MOVE_NAMES[m.id] && MOVE_NAMES[m.id].zh) || m.name;
  const desc = MOVE_NOTES.get(m.id) || m.description || '';
  const vfx = (VFX_MAP[m.id] && VFX_MAP[m.id].summary) || '';
  moves[m.id] = { name, desc, vfx };
}

// Natures
const natures = {};
for (const n of NATURES) {
  const zh = NATURE_ZH[n.id] || n.name;
  const summary = n.plus && n.minus ? `${zh} (+${STAT_LABEL[n.plus]} -${STAT_LABEL[n.minus]})` : `${zh} (无修正)`;
  natures[n.id] = { name: zh, summary };
}

// Types
const types = { ...TYPE_ZH, Stellar: '星晶' };

const bundle = { species, moves, abilities, items, natures, types };
fs.writeFileSync(OUT, JSON.stringify(bundle) + '\n');

// Coverage stats
const hasZh = s => /[\u4e00-\u9fff]/.test(s);
const spOk = Object.values(species).filter(hasZh).length;
const mvOk = Object.values(moves).filter(m => hasZh(m.name)).length;
const abOk = Object.values(abilities).filter(a => hasZh(a.name)).length;
const itOk = Object.values(items).filter(i => hasZh(i.name)).length;
const naOk = Object.values(natures).filter(n => hasZh(n.name)).length;
console.log(`i18n_zh.json written (${(fs.statSync(OUT).size / 1024).toFixed(1)} KB)`);
console.log(`  species:   ${spOk}/${POKEDEX.length}`);
console.log(`  moves:     ${mvOk}/${MOVES.length}`);
console.log(`  abilities: ${abOk}/${ABILITIES.length}`);
console.log(`  items:     ${itOk}/${ITEMS.length}`);
console.log(`  natures:   ${naOk}/${NATURES.length}`);
console.log(`  types:     ${Object.keys(types).length}`);
