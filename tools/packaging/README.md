# PokeFight 打包与联机开服便捷脚本

## 1. 客户端打包为绿色免安装 `.exe`（发给朋友或自己双击直接玩）

### 步骤 A：用 Godot 4.8 (.NET) 导出 `PokeFight.exe`
1. 用 **Godot 4.8 (.NET)** 打开 `src/PokeFight.Client/project.godot`。
2. 首次导出需先在顶部菜单点 **编辑器 → 管理导出模板 → 下载并安装**。
3. 点击 **项目 → 导出 → 添加 → Windows Desktop**，点「导出项目」，将 `PokeFight.exe` 导出到仓库下的 `dist\PokeFight_Client\PokeFight.exe`。

### 步骤 B：一键补齐 `data/`、真实素材包、快捷启动并打包成 `.zip`
在仓库根目录运行：

```powershell
.\tools\packaging\pack-client.ps1 -AssembleOnly -IncludeAssets -Zip
```

> 如果以后已经保存了 `Windows Desktop` 导出预设，也可以用一条命令全自动导出并打包：
> `.\tools\packaging\pack-client.ps1 -Godot "C:\你的路径\Godot_v4.8-stable_mono_win64.exe" -IncludeAssets -Zip`

产物说明（全部在 `.gitignore` 忽略的 `dist/` 下，不会污染 Git）：
- `dist\PokeFight_Client\`：你本机也可以直接双击里面的 `PokeFight.exe` 或 `启动联机大厅.bat` 进入游戏！
- `dist\PokeFight_Client.zip`：私发给朋友解压即玩（请勿将含 `external_assets/` 的压缩包公开上传至 GitHub Releases）。

---

## 2. 一键启动服务端（配合 SakuraFrp 与朋友联机）

假设你在 SakuraFrp 同一节点建了：
- TCP 隧道：`127.0.0.1:3000` → 远程端口 `55865`
- UDP 隧道：`127.0.0.1:3200` → 远程端口 `11193`

启动完 SakuraFrp 两条隧道后，在仓库根目录运行：

```powershell
.\tools\packaging\start-server.ps1
```

然后：
- **你自己**：双击 `dist\PokeFight_Client\启动联机大厅.bat`，地址填 `ws://127.0.0.1:3000/ws`，建私人房把 6 位码发给朋友。
- **朋友**：解压后双击 `启动联机大厅.bat`，地址填 `ws://<SakuraFrp节点域名>:55865/ws`，输房间码即可开打！服务端会自动按请求来源 Host 区分本机（UDP `3200`）与外网（UDP `11193`）；若 UDP 被拦截也会自动回退到 WebSocket 通道。
