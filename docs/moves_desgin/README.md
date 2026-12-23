# 宝可梦招式即时化技能描述（全 951 招 · 第一版初稿）

> 以 [技能即时化设计模板](../技能即时化设计模板.md) 第 4 节「方式 A：轻量表格录入」为格式，为 PokeFight 现有 data/generated/moves_base.json 的**全部 951 个招式**（第 1–9 世代 + Z 招式 + 极巨/超极巨招式 + 觉醒力量 16 个属性变体）各写一份技能描述。
> 本稿是**第一遍全量初稿**：数值基准由 Showdown 数据自动继承，即时化分类由模板/需求文档规则推导，特殊机制由覆盖层与逐批说明补全；后续可逐招精修。

## 1. 文件索引

| 文件 | 世代 | 招式数 | 编号范围 |
| :--- | :--- | :---: | :--- |
| [01-gen1.md](./01-gen1.md) | 第一世代 | 165 | #1–#165 |
| [02-gen2.md](./02-gen2.md) | 第二世代 | 102 | #166–#251 |
| [03-gen3.md](./03-gen3.md) | 第三世代 | 103 | #252–#354 |
| [04-gen4.md](./04-gen4.md) | 第四世代 | 114 | #355–#468 |
| [05-gen5.md](./05-gen5.md) | 第五世代 | 91 | #469–#559 |
| [06-gen6.md](./06-gen6.md) | 第六世代 | 62 | #560–#621 |
| [07-gen7.md](./07-gen7.md) | 第七世代（含 Z 招式） | 102 | #622–#741 |
| [08-gen8.md](./08-gen8.md) | 第八世代（含极巨招式） | 109 | #742–#850 |
| [09-gen9.md](./09-gen9.md) | 第九世代 | 70 | #851–#920 |
| [10-gmax.md](./10-gmax.md) | 超极巨招式 | 33 | #1000 |
| 合计 | — | 951 | — |

## 2. 列说明（每招 8 列）

| 列 | 含义 | 来源 |
| :--- | :--- | :--- |
| 技能名 (ID) | 中文名 + Showdown ID | PokeAPI zh-hans（Z 招式取 --physical 条目；超极巨招式取 52poke 极巨招式表；觉醒力量 16 变体按属性命名） |
| 自动继承基准 | 属性·分类·威力 / PP→有效PP→冷却 / 先制 / 命中 | moves_base.json + 模板第 1 节公式 |
| 原型 (archetype) | 12 个行为原型之一（见模板 2.1） | 规则推导 + 覆盖层 |
| 轮盘 / 命中表现 | targeting.mode + 命中率→轮盘缩放 + 射程/半径 | 模板 2.2 + 需求文档 3.4 |
| 蓄力与打断 | 蓄力秒数 + 蓄力期移动 + 抗打断 + 闪避取消 | 需求文档 3.3 + fallback.ts 的 windup 梯度 |
| 立体高度 / 双打说明 | hitLayer + 加伤状态 + targetScope/分摊 | 模板 2.4 / 2.5 + 需求文档 5.2 |
| 即时战斗独特机制（忠实原版描述） | 该招的原版效果 + 即时化细则 | 结构化 effects + 原版英文短描述转写 + 覆盖层 |
| 特效与打击感说明 | 前摇蓄力 / 释放主光效与贴图 / 近战残影 / 命中顿帧震屏节拍 | `data/custom_moves/*.json` `vfx` 字段 + `tools/moves-design/vfx.cjs`（同步输出 `data/generated/vfx_descriptions_zh.json`） |

## 3. 自动换算规则速查

### 3.1 PP → 有效 PP → 冷却（cooldown = 60 / effectivePP）

effectivePP = basePP × 1.6（即 PP Max 满提升）；basePP = 1 的招式（写生、复生祈祷、Z 招式等）为独立长冷却，本稿暂按兜底生成器的 **30s** 标注。

| 基础 PP | 有效 PP | 冷却 |  | 基础 PP | 有效 PP | 冷却 |
| :---: | :---: | :---: | :--- | :---: | :---: | :---: |
| 40 | 64 | 0.94s |  | 15 | 24 | 2.50s |
| 35 | 56 | 1.07s |  | 10 | 16 | 3.75s |
| 30 | 48 | 1.25s |  | 5 | 8 | 7.50s |
| 25 | 40 | 1.50s |  | 1 | 1 | 独立 30s |
| 20 | 32 | 1.875s |  |  |  |  |

### 3.2 先制 → 蓄力时长梯度（与 tools/showdown-extractor/src/fallback.ts 一致）

| 先制 | 蓄力 | 说明 |
| :---: | :---: | :--- |
| +4 / +5 | 0.06s | 瞬发防御/防反 |
| +3 | 0.15s | 极快控制/团队盾 |
| +2 | 0.22s | 超快瞬切 |
| +1 | 0.30s | 快速突击/条件反制 |
| 0 | 0.45s（威力 <80）/ 0.60s（80–119）/ 0.85s（≥120） | 常规档，按威力分三档 |
| -1 / -2 / -3 | 1.0s / 1.2s / 1.4s | 后手重击 |
| -4 / -5 / -6 / -7 | 1.4s / 1.6s / 1.8s / 2.0s | 反击、强制换人、空间改写 |

> 8 个标杆招式（突袭、波导弹、十万伏特、打雷、地震、守住、急速折返、飞翔）使用 data/custom_moves/ 的精修覆盖值，与模板第 3 节一致。其余招式为默认梯度。

### 3.3 命中率 → 施法轮盘缩放（accuracyScaleFactor）

| 原版命中 | 轮盘表现 | 缩放 |
| :---: | :--- | :---: |
| 必中（—/true） | 射程内自动锁定追踪，无散布（auto_lock_range） | 1.0 |
| 100 | 标准宽裕轮盘，指哪打哪 | 1.0 |
| 90–95 | 中等精准轮盘（判定宽度/面积缩小） | 0.85 |
| 80–85 | 偏窄/高技巧轮盘 | 0.70 |
| 70–75 | 高风险窄判定，部分附带落点偏移环 | 0.55 |
| ≤60 | 极小核心点判定 | 0.35 |

### 3.4 立体高度（hitLayer）与双打（targetScope）

- hitLayer：默认 low_air；ground_only 仅贴地（地震/重踏/地裂/地面陷阱：跳跃腾空、飞行系、漂浮可规避）；anti_air 可命中高空并加伤（打雷/暴风/起风/龙卷风/冲天拳/击落/千箭齐发）；anti_burrow / anti_dive 命中挖洞/潜水加伤（地震·重踏；冲浪·漩涡）。
- targetScope：single_enemy / all_enemies（敌方全体，命中 ≥2 目标 0.75× 分摊）/ all_adjacent（含队友，可误伤，如地震、冲浪、放电）/ ally_target / ally_side。
- 蓄力期移动 locked / slow_move（30~50% 移速）/ free_move；打断等级 interruptible / super_armor（负先制霸体）/ cancel_on_hit（气合拳）；常规蓄力前 50% 可闪避取消。

## 4. 本稿的生成方式与来源统计

- 生成器：[tools/moves-design/](../../tools/moves-design/)（gen.cjs 为主入口，--facts 生成中间事实表，--emit 写出本目录全部 Markdown）。
- 手工覆盖层：[tools/moves-design/overrides.json](../../tools/moves-design/overrides.json)（8 个标杆招式 + 7 个不可选中两段蓄力招式的结构覆盖；可继续逐招添加）。
- 逐批说明：[tools/moves-design/bespoke/](../../tools/moves-design/bespoke/)（365 条由批次撰写、合并进 notes_bespoke.json 的机制说明）。
- 中文名数据：tools/moves-design/data/names_zh.json（PokeAPI zh-hans + 52poke 极巨招式表 + 手工补全的武道熊师两形态）。

| 说明来源 | 条数 |
| :--- | :---: |
| override（手工完整覆盖） | 8 |
| bespoke（批次撰写） | 365 |
| special（Z / 极巨 / 超极巨 / 觉醒力量变体统一模板） | 104 |
| auto（结构化 effects + 英文短描述规则转写） | 474 |

| 行为原型 | 条数 |
| :--- | :---: |
| melee_strike（近战打击） | 226 |
| dash_attack（突进/瞬切） | 26 |
| projectile（弹道） | 235 |
| aoe_ground（范围地面爆发） | 68 |
| beam_channel（光束/引导） | 17 |
| counter_stance（条件反制/架势） | 8 |
| shield_guard（防御/护盾） | 13 |
| invuln_phase（二段蓄力不可选中） | 7 |
| buff_status（强化/回复/异常） | 151 |
| field_hazard（场地/天气/陷阱） | 29 |
| pivot_switch（游击换人） | 9 |
| custom_script（专属脚本） | 162 |

## 5. 当前为「第一版初稿」的简化项（后续精修方向）

1. **距离/半径/偏移环为规则默认值**：除 8 个标杆外，射程与判定半径按模式取默认（单体 12m、近战 2m、突进 7m、自身环 9m、落点圆按命中率推导），未逐招打磨。
2. **蓄力时长为先制梯度默认值**：除标杆与两段蓄力结构覆盖外，未按招式手感逐招微调。
3. **Z 招式 / 极巨招式 / 超极巨招式是变体层**：当前 Core 只实现了普通招式，这些条目描述的是「极巨化/Z 系统实装后替换原招式」的行为。
4. **异常状态与能力阶级的即时数值未定**：灼伤/麻痹/睡眠/冰冻/中毒/剧毒的持续时间、移速/伤害修正，模板未给出，本稿未擅自补数值。
5. **专属脚本（custom_script）招式**：变身、写生、挥指、戏法等只给出机制口径，具体状态机与边界待实现任务逐个定义。
6. **双打分摊**：仅对伤害型范围招式统一按 0.75× 记录；变化类范围招式的友方/敌方判定待双打系统实装时复核。

## 6. 如何精修一招收进引擎

1. 在 tools/moves-design/overrides.json 中按 moveId 增加覆盖字段（archetype / mode / range / radius / chargeTimeSec / moveMode / interruptible / hitLayer / bonusAgainstStates / targetScope / friendlyFire / spreadMultiplier / note），或只改机制说明写进 tools/moves-design/notes_bespoke.json。
2. 运行 node tools/moves-design/gen.cjs --emit 重新生成本目录。
3. 需要进引擎时，把该招覆盖写进 data/custom_moves/<moveId>.json（字段见 data/schemas/custom-move.schema.json 与 data/custom_moves/README.md），再运行 npm --prefix tools/showdown-extractor run check。
