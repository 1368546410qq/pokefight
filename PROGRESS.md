# PokeFight 开发进度

## 2026-12-18 · Task 1.1 战斗核心基础循环、立体移动与伤害公式

**已完成。** 下一张卡为 Task 1.2「蓄力优先级、施法轮盘与 8 个标杆技能」，尚未开始。

- [BattleWorld](src/PokeFight.Core/Combat/BattleWorld.cs) 每次调用 `Step` 推进 1/60 秒。输入按出生顺序排列，缺省槽位使用中立输入。玩家输入与权威命中请求分开传入。先更新所有单位移动，再按顺序处理高度、无敌帧、伤害和扣血。队伍预览和换人暂停期间只推进帧号与暂停计时。
- [立体移动](src/PokeFight.Core/Combat/PokemonEntity.cs) 使用毫米坐标，X/Z 输入各为 −1000 到 1000。冲刺为 1.5 倍速，耗尽后自动恢复到 20% 才能再次冲刺。默认闪避消耗 30% 耐力，位移 3 米，无敌 15 帧，冷却 72 帧。跳跃与闪避按下时触发。普通跳跃 36 帧，体重 300 kg 及以上缩短为 28 帧，飞行系与漂浮特性单位悬浮并可二段跳。离地期间避开 `ground_only`，落地当帧恢复受击。
- [能力与伤害](src/PokeFight.Core/Formulas/DamageFormula.cs) 使用已有 18 属性表和 25 性格。默认等级 50、个体值全 31、努力值全 0。世界默认耐久系数 3 倍，可通过 `durabilityPercent` 调整。直接调用公式时默认非暴击、100% 伤害。世界按种子生成未指定的暴击与 85%–100% 伤害档位。特性和道具由调用方按 Showdown ID 指定。
- 已实现常规物理和特殊伤害、能力阶级、STAB、克制、暴击、灼伤、分摊及常用天气、场地和道具修正。变威力招式可传入 `PowerOverride`。专属招式脚本、实际碰撞候选生成、状态和道具触发、阵亡补位流程及客户端表现留给后续任务。
- `dotnet build PokeFight.sln` 通过，0 警告、0 错误。`dotnet test` 和 `dotnet test -c Release --no-restore` 各 36 项通过。与本地 `pokemon-showdown@0.11.11` 的 6 组、共 96 个伤害样本一致。另验证了 600 帧同种子同输入复现、障碍碰撞、跳跃落地、无敌帧及冷却边界。

## 2026-12-18 · Task 0.2 Showdown 数据抽取与全技能兜底生成器

**已完成。**

- [TypeScript 抽取工具](tools/showdown-extractor/README.md) 锁定 `pokemon-showdown@0.11.11`。七张 JSON 表和 Schema 已入库，另一台机器可直接运行 `dotnet test`。
- 全国图鉴 1–1025 号，含形态共 1,416 条，25 种性格、18×18 属性表、317 条特性、581 条道具。基础招式与兜底表各 951 条，包含觉醒力量的 16 个属性变体。
- `PokeFight.Core.Data.DataRegistry.Load(dataDirectory)` 合并生成数据和 [手工精修](data/custom_moves/README.md)，提供只读字典。默认未启用手工精修。基础 PP 为 1 时暂用 30 秒独立冷却，特殊技能行为留给后续任务。
- 已验证独立目录按锁文件安装后 `npm run check` 全量一致。`dotnet build PokeFight.sln` 通过，`dotnet test` 覆盖全图鉴、兜底、精修合并和异常输入。「突袭」冷却 7.5 秒，「波导弹」冷却 1.875 秒并自动锁定。

## 2026-12-18 · Task 0.1 解决方案与仓库初始化

**已完成，已统一到 Godot 4.8 (.NET) 和 .NET 10 (net10.0)。**

### 工程与依赖

- 根目录的 `PokeFight.sln` 包含四个面向 `net10.0` 的工程。Core 是纯 C# 类库，无项目或 NuGet 包引用。Client、Server 和 Tests 各自单向引用 Core。
- Server 仅包含 ASP.NET Core 空宿主。Client 仅包含启动场景和 C# 入口，启动时在输出窗口打印 `PokeFight.Client ready`。当前没有战斗画面。
- `external_assets/` 仅跟踪 `asset_manifest.example.json`。真实清单、素材和导入缓存保留在本地。AssetManifest 加载与缺失回退留给 Task 1.3。

### 本次验收

两台机器均使用 Godot 4.8 (.NET) 和 .NET 10 运行时。客户端固定使用 `Godot.NET.Sdk/4.8.0`。`global.json` 优先使用 .NET 10 SDK，允许使用更高主版本。本机安装了 SDK 9 和 11，本次使用 SDK 11.0.101 编译，xUnit 在 .NET 10.0.16 上运行。

| 检查 | 结果 |
| --- | --- |
| `dotnet build PokeFight.sln` | 四个工程均成功，0 警告、0 错误 |
| `dotnet test` | 2 项通过，0 失败、0 跳过。覆盖 Core 的目标框架和程序集引用边界 |
| Godot 4.8 (.NET) 图形编辑器打开 `src/PokeFight.Client` 并执行 `--build-solutions` | C# 构建成功，退出码 0 |
| Godot 4.8 (.NET) 无界面运行主场景 | 输出 `PokeFight.Client ready`，退出码 0 |
| `git check-ignore` | 已确认本地素材、真实清单、Godot 缓存及 .NET 构建产物均被忽略 |

**已知限制**　本机在无界面编辑器模式下执行 `--headless --import` 或 `--headless --build-solutions` 会异常退出并打印 `Object was deleted while awaiting a callback.`。可在仓库根目录分两步验收。将下列 `godot` 替换为本机 Godot 4.8 .NET 可执行文件路径。

```shell
godot --path src/PokeFight.Client --editor --build-solutions --quit
godot --path src/PokeFight.Client --headless --quit-after 5
```
