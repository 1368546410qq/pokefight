# 全世代真实像素与音频素材包拉取工具（跨机器一键复现）

由于版权像素图片、特效贴图与音频素材体积较大且已被 `.gitignore` 忽略，本脚本用于在任意开发机上一键重建完整的 `external_assets/` 目录与 `external_assets/asset_manifest.json`（100% 向下兼容 `src/PokeFight.Client/Scripts/Assets/AssetManifest.cs`）。

## 运行前置依赖
- Python 3.10+
- Pillow：`pip install pillow`

## 一键拉满命令（在仓库根目录执行）

```powershell
python tools/fetch-assets/fetch_real_pack.py --workers 24
```

可选参数：
- `--skip-audio`：跳过叫声与 BGM，仅拉取全部视觉与图标素材。
- `--include-shiny-ani`：连同闪光形态也下载并转换动态 GIF 精灵图集（默认闪光使用静态像素 PNG 以加快构建速度）。

## 产出清单与目录结构（`external_assets/`）
- `sprites/gen5ani/` & `gen5ani-back/`：全图鉴动态像素 GIF 自动转换的单行 RGBA PNG 图集（`columns <= 64, rows = 1, 0 < fps <= 60`）。
- `sprites/gen5/`、`gen5-back/`、`gen5-shiny/`、`gen5-back-shiny/`：覆盖全图鉴 #1–#1025 及 Mega / 超极巨 / 地区形态的像素 PNG。
- `sprites/types/`：全部 18 属性徽章 + 星晶等属性图标。
- `sprites/categories/`：物理（Physical）、特殊（Special）、变化（Status）招式分类图标。
- `sprites/items/`：依据 `tools/fetch-assets/item_spritenums.json` 从 `itemicons-sheet.png` 无损切片的 **581 件独立 `24×24` 透明携带道具 PNG**。
- `sprites/trainer_items/`：PokeAPI 官方像素 **20 件训练家主动道具 PNG**（全满药、伤药、万能药、活力碎片/块、各 X 强化剂）。
- `sprites/fx/` & `sprites/arenas_bg/`：战斗技能粒子/打击/弹道特效、撒菱/毒菱/隐形岩/黏黏网、精灵球、Z/原始回归图标、四大场地与天气/空间贴图及多环境参考背景图。
- `sprites/misc/` & `sprites/substitutes/`：Mega 图标、性别图标、替身玩偶（正/背）。
- `sprites/icons/`：从 `pokemonicons-sheet.png` 无损切片的全图鉴 **#1–#1025 `40×30` 透明像素小头像**（供队伍切换栏与选人界面使用）。
- `sprites/trainers/`：历代人气主角、冠军、劲敌与经典训练家像素立绘。
- `audio/cries/`：全图鉴 `.ogg` 真实宝可梦叫声（含 Mega 与特殊形态叫声，Godot 4 原生直读）。
- `audio/bgm/`：19 首历代经典对战 `.ogg` 背景音乐。
- `asset_manifest.json`：统一索引上述所有资源的完整清单文件。
