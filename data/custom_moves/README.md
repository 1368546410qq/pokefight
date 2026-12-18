# 手工招式覆盖

每个 JSON 文件存一个对象，以 Showdown 的 `id` 对应生成表。建议使用 `<id>.json` 命名。对象按字段递归合并，数组整段替换。省略字段或将 `overrides` 中的数值写为 `null` 即继承默认值。示意配置如下，仓库默认不启用任何精修。

```json
{
  "$schema": "../schemas/custom-move.schema.json",
  "id": "suckerpunch",
  "overrides": { "chargeTimeSec": 0.15 },
  "targeting": { "range": 10 }
}
```
