# PokeFight 开发进度

## 2026-12-18 · Task 0.1 解决方案与仓库初始化

**已完成。** 下一张卡是 Task 0.2「Showdown 数据抽取与全技能兜底生成器」，尚未开始。Task 0.1 暂无已知未修复问题。

### 工程与依赖

- 根目录的 `PokeFight.sln` 包含四个面向 `net8.0` 的工程。Core 是纯 C# 类库，无项目或 NuGet 包引用。Client、Server 和 Tests 各自单向引用 Core。
- Server 仅包含 ASP.NET Core 空宿主。Client 仅包含启动场景和 C# 入口，启动时在输出窗口打印 `PokeFight.Client ready`。当前没有战斗画面。
- `external_assets/` 仅跟踪 `asset_manifest.example.json`。真实清单、素材和导入缓存保留在本地。AssetManifest 加载与缺失回退留给 Task 1.3。

### 本次验收

推荐使用 .NET 8 SDK 和 Godot 4.6.3 .NET 版。在仓库根目录执行以下命令。本机未安装 8.x SDK，`global.json` 允许使用更高主版本，本次实际使用 SDK 9.0.200 和 .NET 8.0.34 运行时。

| 检查 | 结果 |
| --- | --- |
| `dotnet build PokeFight.sln` | 四个工程均成功，0 警告、0 错误 |
| `dotnet test` | 2 项通过，0 失败、0 跳过。覆盖 Core 的目标框架和程序集引用边界 |
| Godot 4.6.3 .NET 无界面编辑器打开 `src/PokeFight.Client` 并执行 `--build-solutions` | C# 构建成功，运行主场景后收到启动日志 |
| `git check-ignore` | 已确认本地素材、真实清单、Godot 缓存及 .NET 构建产物均被忽略 |
