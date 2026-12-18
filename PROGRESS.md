# PokeFight 开发进度

## 2026-12-18 · Task 0.1 解决方案与仓库初始化

**已完成，已统一到 Godot 4.8 (.NET) 和 .NET 10 (net10.0)。** 下一张卡是 Task 0.2「Showdown 数据抽取与全技能兜底生成器」，尚未开始。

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
