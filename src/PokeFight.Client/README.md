# 风铃溪 · 本地 1v1

从仓库根目录运行下列命令。将 `godot` 换成本机 Godot 4.8 .NET 的可执行文件路径。也可以在 Godot 中导入此目录的 `project.godot` 后按 F5。运行时从仓库根目录的 `data/` 加载数据，请保留目录结构。

```powershell
dotnet build PokeFight.sln
godot --path src/PokeFight.Client
```

## 第一局

左侧青色标记是玩家「暮羽」，右侧橙色标记是电脑「焰甲」。电脑会接近、绕行、蓄力攻击和防守。第一发波导弹蓄力时点按 Q，等光球抵达就会触发防反。想躲开地震，可以在扩散波触及自己之前跳起来。

| 操作 | 键鼠 | 手柄 |
| --- | --- | --- |
| 移动与瞄准 | WASD 移动，鼠标指向地面 | 左摇杆移动，右摇杆瞄准 |
| 冲刺、跳跃、闪避 | Shift、空格、右键或 Alt | RB、A、B |
| 突袭、波导弹、十万伏特、地震 | Q、E、R、F 或 1 至 4 | X、Y、LB、按下左摇杆 |
| 切换昼夜、景深、帧率显示 | N、V、F3 | — |
| 暂停或继续、暂停或结算时重开 | Esc、Enter | — |

点按技能会自动蓄力并释放。按住可调整瞄准，松开后蓄力完成即释放。没有鼠标移动或摇杆输入时默认朝向对手。两边按 450% 耐久进行试玩，场地边长 20 米，溪流和桥面均可通过。技能组合为测试预设，当前不校验学习面。

## 本机素材包

未配置素材时直接使用代码绘制的原创像素精灵。可将自己有权使用的 PNG 放在仓库外部素材目录，复制 [示例清单](../../external_assets/asset_manifest.example.json) 到同目录下的 `asset_manifest.json` 并按实际帧数修改。默认读取 `external_assets/`，也可将环境变量 `POKEFIGHT_ASSET_DIR` 指向包含清单的目录。更改后重启客户端。

- 键名格式为 `物种或形态ID[:shiny]/front或back/动作`，动作可选 `idle`、`move`、`cast`、`hit`。试玩读取 `absol/front` 和 `arcanine/front`，默认素材向右，渲染时自动翻转。
- `files` 按顺序列出包内相对路径。单图、帧序列、矩形图集均可。图集用 `columns` 和 `rows` 指定列数和行数，先从左到右，再从上到下，默认各为 1。每个动作最多 128 帧，默认 8 帧/秒。GIF 请先拆为帧序列。
- 指定形态动态帧优先，随后尝试基础形态动态帧、静态图和属性色占位图。客户端在开局时加载两位出战者的动作，缓存最多 48 个请求结果。清单和图像文件保留在本机。

## 重复验收

```powershell
godot --path src/PokeFight.Client --headless --fixed-fps 60 --quit-after 550 -- --arena-test
godot --path src/PokeFight.Client -- --arena-test
```

第一条检查素材回退、AI 胜负和重开、移动、冲刺、跳跃、闪避、四招与防反、昼夜和暂停。预期输出 `ASSETS PASS`、`REMATCH PASS`、`ARENA PASS`。第二条在真实渲染窗口回放 510 个物理帧，跳过前 64 帧后统计渲染帧率。可在末尾加 `--capture` 将调试截图保存到 Godot 的 `user://` 目录。截图会干扰帧率，性能验收时请省略。
