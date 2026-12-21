# Showdown 数据抽取

仓库已包含生成的 JSON。只运行 .NET 构建和测试时无需安装 Node.js。更新数据时使用 Node.js 20+，在仓库根目录执行以下命令。

~~~sh
npm --prefix tools/showdown-extractor ci --ignore-scripts --omit=optional
npm --prefix tools/showdown-extractor run generate
npm --prefix tools/showdown-extractor run check
dotnet test
~~~

首次安装需要访问 npm 或已有缓存。之后抽取使用本地锁定的 `pokemon-showdown@0.11.11`，许可证见 [SHOWDOWN-LICENSE.txt](../../data/SHOWDOWN-LICENSE.txt)。`generate` 校验后写入八张表，`check` 在内存中重建并逐文件比较，忽略 CRLF 与 LF 的差异。两条命令都会校验 [精修文件](../../data/custom_moves/README.md)，不会覆盖手工内容。

## 数据范围

- 保留跨世代、地区、战斗形态及源包标记的 Past、Future 等记录，排除 CAP、Custom。图鉴的 `learnset` 合并 Showdown 提供的形态和进化链学习面，去重后按 ID 排序。它表示候选招式，具体赛制的配招合法性需要另行判断。
- `type_chart.json` 以进攻属性为行、防守属性为列，使用 Showdown 英文名，保留 18 种常规属性。星晶 Stellar 不参与此矩阵。
- `moves_base.json` 使用 Showdown 数据表的原始键，保留 16 个觉醒力量属性变体。命中率 `true` 表示必中，数字 `100` 仍需瞄准。提取基础字段和可序列化的效果数据，专属脚本留待后续战斗逻辑处理。
- `move_upgrades.json` 保存 864 条基础招式的 Z 威力、变化 Z 增益和极巨威力。图鉴保存超极巨形态、对应专属招式与极巨化禁用标记。纯晶的属性或专属使用者、原招式与目标 Z 招式写在 `items.json`。组队时只接受基础招式。
- `moves_realtime_fallback.json` 对普通招式采用满 PP 和 `60 / effectivePP` 秒。基础 PP 为 1 时保留 1，暂用 30 秒独立冷却。蓄力由先制度和威力推导，轮盘由目标范围、接触标记和命中率推导。战斗时由 Core 裁决反制、世代次数和临时技能映射。

## Core 加载

从仓库根目录运行时可用 `DataRegistry.Load("data")`，其他工作目录传入数据根目录的绝对路径。读取 `Moves["aurasphere"].Base` 可查来源字段，`Realtime` 是合并结果。传入 `DataRegistry.Load(generatedDirectory, null)` 可单独检查兜底数据。

精修的 `overrides` 内非空字段优先于同名顶层字段。单独修改有效 PP 会重算冷却，显式指定冷却时以指定值为准。只修改蓄力时长会同步平移默认释放与收招时间，手写时间线则完整保留。重复 ID、无对应招式、拼错字段或时间倒序会在加载时报错。
