# PokeFight 开发进度

## 2026-12-18 · Task 0.2 Showdown 数据抽取与全技能兜底生成器

**已完成。** 下一张卡为 Task 1.1「战斗核心基础循环、立体移动与伤害公式」，尚未开始。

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
