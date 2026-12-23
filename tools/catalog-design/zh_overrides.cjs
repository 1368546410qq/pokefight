'use strict';

// 100% official zh-Hans overrides for entries missing or differently-slugged in PokeAPI CSV
const ABILITY_ZH_OVERRIDES = {
  noability: '无特性',
  embodyaspectteal: '面影辉映（碧草面具）',
  embodyaspectwellspring: '面影辉映（水井面具）',
  embodyaspecthearthflame: '面影辉映（火灶面具）',
  embodyaspectcornerstone: '面影辉映（础石面具）',
  dragonize: '龙化皮肤',
  megalauncher: '超级发射器',
  piercingdrill: '穿透钻头',
  spiceyspray: '辛辣喷雾',
  asoneglastrier: '人马一体（雪暴马）',
  asonespectrier: '人马一体（灵幽马）',
};

const ITEM_ZH_OVERRIDES = {
  aloraichiumz: '阿罗雷Z',
  berry: '树果（第二世代）',
  berserkgene: '破坏基因',
  bitterberry: '苦涩树果（第二世代）',
  buginiumz: '虫Z',
  burntberry: '灼伤树果（第二世代）',
  darkiniumz: '恶Z',
  decidiumz: '狙射树枭Z',
  dragoniumz: '龙Z',
  eeviumz: '伊布Z',
  electriumz: '电Z',
  fairiumz: '妖精Z',
  fightiniumz: '格斗Z',
  firiumz: '火Z',
  flyiniumz: '飞行Z',
  ghostiumz: '幽灵Z',
  goldberry: '黄金树果（第二世代）',
  grassiumz: '草Z',
  groundiumz: '地面Z',
  iceberry: '冰冻树果（第二世代）',
  iciumz: '冰Z',
  inciniumz: '炽焰咆哮虎Z',
  kommoniumz: '杖尾鳞甲龙Z',
  leek: '大葱',
  lunaliumz: '露奈雅拉Z',
  lycaniumz: '鬃岩狼人Z',
  mail: '邮件',
  marshadiumz: '玛夏多Z',
  mewniumz: '梦幻Z',
  mimikiumz: '谜拟丘Z',
  mintberry: '薄荷树果（第二世代）',
  miracleberry: '奇迹树果（第二世代）',
  mysteryberry: '神秘树果（第二世代）',
  normaliumz: '一般Z',
  pikaniumz: '皮卡丘Z',
  pikashuniumz: '智皮卡Z',
  pinkbow: '粉红丝带（第二世代）',
  poisoniumz: '毒Z',
  polkadotbow: '波点丝带（第二世代）',
  prettyfeather: '美丽之羽',
  primariumz: '西狮海壬Z',
  przcureberry: '解麻树果（第二世代）',
  psncureberry: '解毒树果（第二世代）',
  psychiumz: '超能力Z',
  rockiumz: '岩石Z',
  snorliumz: '卡比兽Z',
  solganiumz: '索尔迦雷欧Z',
  steeliumz: '钢Z',
  tapuniumz: '卡璞Z',
  ultranecroziumz: '究极奈克洛Z',
  wateriumz: '水Z',
};

const TYPE_ZH = {
  Normal: '一般', Fire: '火', Water: '水', Electric: '电', Grass: '草', Ice: '冰',
  Fighting: '格斗', Poison: '毒', Ground: '地面', Flying: '飞行', Psychic: '超能力',
  Bug: '虫', Rock: '岩石', Ghost: '幽灵', Dragon: '龙', Dark: '恶', Steel: '钢', Fairy: '妖精'
};

const STAT_ZH = {
  atk: '物攻', def: '物防', spa: '特攻', spd: '特防', spe: '速度',
  accuracy: '命中率', evasion: '闪避率',
  Attack: '物攻', Defense: '物防', 'Sp. Atk': '特攻', 'Sp. Def': '特防', Speed: '速度',
  HP: 'HP', accuracy_: '命中率', evasion_: '闪避率'
};

const WEATHER_ZH = {
  'Sunny Day': '大晴天', 'Rain Dance': '求雨', Sandstorm: '沙暴', Snow: '雪天', Hail: '冰雹',
  'Harsh Sunlight': '大晴天', 'Heavy Rain': '始源之海', 'Extremely Harsh Sunlight': '终结之地', 'Strong Winds': '乱流'
};

const TERRAIN_ZH = {
  'Electric Terrain': '电气场地', 'Grassy Terrain': '青草场地',
  'Misty Terrain': '薄雾场地', 'Psychic Terrain': '精神场地'
};

const STATUS_ZH = {
  burn: '灼伤', burned: '灼伤', burns: '灼伤',
  poison: '中毒', poisoned: '中毒', 'badly poison': '剧毒', 'badly poisoned': '剧毒',
  paralysis: '麻痹', paralyzed: '麻痹', paralyze: '麻痹',
  freeze: '冰冻', frozen: '冰冻',
  sleep: '睡眠', asleep: '睡眠',
  confusion: '混乱', confused: '混乱',
  flinch: '畏缩', flinching: '畏缩',
  infatuation: '着迷', infatuated: '着迷', infatuating: '着迷'
};

module.exports = {
  ABILITY_ZH_OVERRIDES,
  ITEM_ZH_OVERRIDES,
  TYPE_ZH,
  STAT_ZH,
  WEATHER_ZH,
  TERRAIN_ZH,
  STATUS_ZH,
};
