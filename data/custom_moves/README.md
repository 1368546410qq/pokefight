# 手工招式覆盖

每个 JSON 文件存一个对象，以 Showdown 的 `id` 对应生成表。对象按字段递归合并，数组整段替换。省略字段或将 `overrides` 中的数值写为 `null` 即继承默认值。仓库已启用八份精修。可从根目录执行 `npm --prefix tools/showdown-extractor run check` 核对生成表及覆盖文件结构。

## 在 Core 中施法

```csharp
var world = new BattleWorld(DataRegistry.Load("data"));
world.Spawn(first, moves: ["suckerpunch", "protect"]);
world.Spawn(second, 5000, moves: ["thunderbolt"]);
world.Step([new(Skill: 0), new(Skill: 0, Aim: new(0, 0))]);
```

- `first` 和 `second` 是对战配置 `Combatant`。出生顺序决定输入槽，默认各自为一队。双打需显式传入相同的 `team` 表示队友。
- 每秒调用 60 次 `Step`。用 `Skill` 发送一次施法请求，槽位从 0 开始，最多携带四招。点按会自动完成蓄力。长按时逐帧传 `Hold: true`，松开后最早在蓄力完成帧释放。`Aim` 是世界平面上的绝对毫米坐标。未指定时沿朝向瞄准。
- 每帧可读取 `unit.Skills.Cast?.Wheel`、`unit.Skills.Cooldown(slot)` 和 `world.Events`。下一帧开始时清空事件。客户端只传输入，不能直接提交命中结果。
- `PreselectPivot(slot, reserve, ...)` 可预选一名替补，也可在急速折返命中后的 60 帧内选择。入场保护暂定 12 帧。完整队伍管理留给 Task 2.1。

## 时间轴约定

时间戳以开始蓄力为零点，秒数向上取整到 60 Hz 帧。释放后按相对释放时间推进，不让蓄力加速缩短警戒、预警或飞行时间。轮盘距离以米为单位，直线的 `radius` 是半宽，已包含基础命中率缩放。按下列文件查看动作参数。

| 配置 | 释放行为 |
| --- | --- |
| [突袭](suckerpunch.json) | 警戒期结束或触发时开始冷却。优先尝试身后 1 米，受阻时沿周围方向寻找安全点 |
| [波导弹](aurasphere.json) | 发射追踪弹，速度暂定 24 米/秒 |
| [十万伏特](thunderbolt.json) | 直线单体命中，读取原版麻痹概率 |
| [打雷](thunder.json) | 先预警再结算。晴天追加 0.3 秒，半径减半。雨天锁定目标 |
| [地震](earthquake.json) | 向外扩散，每个目标只判定一次，首次有效接触时按圈内可受击人数确定分摊 |
| [守住](protect.json) | 6 秒内连守每次持续时间减半，冷却加 50% 基础值，最多叠三层 |
| [急速折返](uturn.json) | 沿路径突进，造成伤害后触发换人 |
| [飞翔](fly.json) | 起飞后可调落点，俯冲开始锁定落点，落地结算 |

生成表与精修表共用 [JSON Schema](../schemas/custom-move.schema.json) 中的字段约定。新增动作时还需在 Core 中实现行为并补充对应测试。
