# 全招式精修与素材验收

当前版本有 951 份精修。运行游戏只需要仓库内的数据和客户端，重新生成配置时才需要 Node.js 与 Showdown。素材包另放在仓库根目录的 `external_assets/`，或用环境变量 `POKEFIGHT_ASSET_DIR` 指向本地目录。实际清单、素材、统计原件和截图都留在本机。

## 对战热度如何排序

固定使用 Smogon 2025 年 6 月的历史快照。两个赛制分别汇总每个物种 `Moves` 下的招式权重，只统计本项目收录的 ID。将各赛制的总量分别归一到一百万，保留六位小数，再按两列之和降序排列。同分按 ID 排序。权重不能直接解释成携带率或胜率。

| 输入 | 统计对局 | 数据源 |
| --- | ---: | --- |
| Gen 9 OU，1695 | 1,009,593 | [gen9ou-1695.json](https://www.smogon.com/stats/2025-06/chaos/gen9ou-1695.json) |
| VGC 2025 Regulation I，1760 | 1,007,669 | [gen9vgc2025regi-1760.json](https://www.smogon.com/stats/2025-06/chaos/gen9vgc2025regi-1760.json) |

[usage.json](usage.json) 保存两个赛制的汇总分。第一批为前 100 招，第二批为剩余有正分的 570 招，第三批为 281 招零分、规则外或历史招式。更换统计月份后请重新审查批次和相应测试。需要重算汇总时，按上表顺序传入两个下载到本机的 JSON。

```powershell
node tools/move-polish/rank.cjs "$env:TEMP/gen9ou-1695.json" "$env:TEMP/gen9vgc2025regi-1760.json"
```

## 生成和复查

在仓库根目录运行。需要 Node.js 20+、能构建 net10.0 的 SDK 和 Godot 4.8 (.NET)。已有 15 个手写招式的特别时间轴保留在 [custom_moves](../../data/custom_moves/) 中，生成器只给它们合并视觉字段。请保留这 15 个文件，其他招式也可继续手调。生成器只写空目录，导入工具默认预览。当前快照预期显示 `PREVIEW 0/951 changed`。

```powershell
npm --prefix tools/showdown-extractor ci
npm --prefix tools/showdown-extractor run check
$batch = Join-Path $env:TEMP ("pf-moves-" + [guid]::NewGuid())
node tools/move-polish/build.cjs $batch
dotnet run --project tools/move-import -- $batch --merge
```

要改动正式数据时，先检查生成器会重写的字段。按需使用 `dotnet run --project tools/move-import -- "$batch/batch-1.json" --merge --apply`，第二、三批同理。改动后重启服务端和正式对战客户端。单机沙盒可按 F5 重读。详见[批量导入指南](../move-import/README.md)。

## 视觉字段和战斗反馈

- [profiles.cjs](profiles.cjs) 按招式、属性、接触标记、声音、连击及世代机制选取 32 类共享演出。使用 44 个清单键。每招的 `vfx` 记录热度序号 `rank` 和批次 `batch`，仅供查阅。调参见 [Schema](../../data/schemas/custom-move.schema.json)。
- `preset` 决定画法，`texture` 对应清单 `fx`，`dynamicLightColor` 用六位十六进制色值。强度 `intensity` 取 0.1–2，演出节拍 `beats` 取 1–10，持续 `durationFrames` 取 6–120 帧。节拍只决定绘制密度。真实命中次数由 Core 结算。
- `cameraShake` 为 0–1，`hitstopSec` 为 0–0.05 秒。攻击命中后停顿受击精灵，单击 30–50 ms，连击 25 ms。多段伤害同一模拟帧结算，每隔 55 ms 演出一段。客户端至多保留 96 条效果，循环使用 8 路程序合成音效。F7 减弱闪光与位移并关闭震屏及停顿，M 静音。
- `World.HitAt(i)` 以上一次 Step 的事件序号查询实际属性、暴击、克制和段数。事件里的伤害为实际扣血。落空、免疫、替身吸收与守住完全拦截时不显示本体扣血。震动偏移在计算鼠标射线时暂时归零，不参与网络和录像逻辑。

## 全图鉴和特效回归

```powershell
python -m pip install Pillow
python -B tools/move-polish/test_audit.py
python tools/move-polish/audit.py --report "$env:TEMP/pf-assets.json"
dotnet build PokeFight.sln
dotnet test
godot --path src/PokeFight.Client --headless --fixed-fps 60 --quit-after 1800 -- --asset-audit
godot --path src/PokeFight.Client --headless --fixed-fps 60 --quit-after 1800 -- --effects-test --require-fx
godot --path src/PokeFight.Client --fixed-fps 60 --quit-after 1800 -- --effects-test --require-fx --capture
```

- Python 默认读取仓库的 `external_assets`。其他位置加 `--pack 目录`。检查 v2 清单、重复键、路径边界、图鉴字段及四个精灵槽、道具与特效引用。逐文件解码 PNG，按客户端上限检查切帧并检查 Ogg Vorbis 文件头。报告区分键数与独立路径数，发现缺口以非零状态退出。
- Godot 应输出 `ASSET PASS` 和 `EFFECTS PASS`。前者在引擎内读取每个形态的正面待机、图标和叫声。后者快进到每招释放，攻击招还要收到真实命中事件，遇到睡眠、树果、蓄力、反击等前置条件会先布置相应场景。图形模式加 `--capture` 可查看 `user://lab-招式ID.png` 的抽样截图。无素材回退测试需去掉 `--require-fx`。
- 当前覆盖 680 个攻击招式的扣血与 271 个变化招式的释放。试招通过不代表每种原作特殊规则均逐项对照过。例如变身只复制能力等级、特性与主属性，模仿和写生调用一次可用攻击，随机调用限制在可直接结算的攻击池。力量平分与防守平分按能力等级近似，指挥刷新搭档上次招式的冷却，场地交换只交换入场陷阱。部分道具、形态和场地组合还需专项对战验证。旧版本录像建议继续使用生成录像时的代码与数据播放。
