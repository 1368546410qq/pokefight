# 招式批量精修导入

在仓库根目录使用 .NET 10 SDK 运行。工具引用 PokeFight.Core，与客户端和服务端共用生成表、字段合并和时间轴校验逻辑。运行工具无需启动 Godot。

## 用隔离副本试一批

[示例文件](example.json) 把喷射火焰的蓄力改为 0.35 秒、冷却改为 2 秒，给电光一闪配置 8 米突进。以下 PowerShell 命令只改变临时副本。将 `godot` 换成本机 Godot 4.8 (.NET) 控制台程序。

```powershell
$lab = Join-Path $env:TEMP ("pokefight-" + [guid]::NewGuid().ToString("N"))
New-Item -ItemType Directory -Path $lab | Out-Null
Copy-Item data/generated,data/custom_moves -Destination $lab -Recurse
dotnet run --project tools/move-import -- tools/move-import/example.json --data $lab --merge
dotnet run --project tools/move-import -- tools/move-import/example.json --data $lab --merge --apply
dotnet build PokeFight.sln
godot --path src/PokeFight.Client -- --sandbox "--sandbox-data=$lab"
```

点击 Q 卡片，输入 `flamethrower` 并回车。右侧应显示精修、0.35 s 和 CD 2 s。按 C 恢复正常冷却，再按 Q 试招。接下来可以修改示例，对同一副本加 `--merge --apply` 导入，等到输出 `APPLIED` 后按 F5。重载失败时保留上一次成功的沙盒数据。完整操作见[客户端说明](../../src/PokeFight.Client/README.md)。

## 输入与冲突处理

| 输入或选项 | 行为 |
| --- | --- |
| 第一个参数 | 一个 UTF-8 JSON 对象、对象数组，或目录下按文件名排序的所有顶层 `*.json` 文件 |
| `--data DIR` | 默认 `data`。从 `DIR/generated` 读取基础数据，写入 `DIR/custom_moves` |
| 无写入参数 | 只预览。输出 ADD、MERGE 或 SAME、合并后的原型、轮盘、蓄力和冷却。遇错退出码为 1 |
| `--merge` | 允许更新已有 ID，按 ID 找到原文件，递归合并对象、整体替换数组，保留未提供的字段。相同配置直接跳过 |
| `--apply` | 启用写入。已有不同配置时仍需显式加 `--merge` |
| `--design` | 兼容扁平设计表，对象数组或以 Showdown ID 为键的对象。把 mode、range 等归入 targeting，移动和打断归入 chargeRule，高度归入 verticality，目标范围归入 doubles。note 只输出跳过提示 |

正式导入时省略 `--data`。先看预览，再追加 `--apply`。如果本机有配套设计工具，可预览它的覆盖表。

```powershell
dotnet run --project tools/move-import -- tools/moves-design/overrides.json --design --merge
```

只有结构化的战斗字段参与导入。Markdown、备注、招式原始描述及带有设计过程字段的中间文件需先整理。示例中的设计工具和中文名表是可选输入。Git 拉取后只用本目录示例和仓库数据也能操作。

## 数据约定

- 每条记录使用 [custom-move.schema.json](../../data/schemas/custom-move.schema.json) 的字段。ID 必须存在于当前生成表且在整批中唯一。未知字段、冲突文件名、无效枚举、时间轴乱序和缺失动作参数会报错。按文件名、从 1 开始的记录序号和 ID 排查。JSON 语法错误按解析器的行列信息排查。
- `effectivePP`、`priority`、`chargeTimeSec`、`cooldownSec` 会统一放进 `overrides`，其中的 null 恢复继承。未指定手写时间轴时，调整蓄力会一起移动默认释放和后摇。手写时间轴采用从开始施法算起的秒数，修改蓄力时需自行核对动作时刻。
- 用 [已有脚本](../../data/custom_moves/README.md) 核对动作。除 play_telegraph 外的动作不得早于释放，末尾必须且只能有一个 end_recovery。launch 需要 speed，spawn_hitbox 需要 expandSpeed，飞行按 takeoff、dive、land 排列。counter 目前仅支持突袭。原型和视觉字段不会自动创造新动作，新增特殊机制仍需 Core 或客户端实现。
- 写入前工具会在临时目录加载整份合并结果。每个目标先写临时文件再替换，写入报错会尝试回滚本次已写文件。跨文件替换期间请勿同时手改或重载，断电或强行结束进程后需检查 Git 差异。正式使用时同步更新双方的数据并重启客户端和服务端。
