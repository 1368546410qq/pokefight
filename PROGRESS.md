# PokeFight 开发进度

## 2026-12-21 · Task 5.1 双打核心规则、主控 + AI 搭档与真 2v2 组队

**单人双打和真 2v2 均已通过本机验收。** 下一张卡为 Task 5.2 多环境生态竞技场与 HD-2D 反射/昼夜打磨。

- [控制器与搭档 AI](src/PokeFight.Core/Combat/Doubles/Controllers.cs) 共用四单位战场。单人双打支持单机与两人联机。每方六选四，前两只首发，第三、四只分别作为两只首发的专属替补。Tab 当帧切控，B 切换自由协同、保守保命和集火我的目标，Shift + 1 至 4 指挥搭档。短时丢包时保留控制位和姿态。AI 会判断蓄力预警、跳躲友方地震、避开可预见的友军误伤，辅助招式由训练家下令。
- [房间和匹配](src/PokeFight.Server/Lobby/MatchLobby.cs) 支持两种双打分池。四人房按加入顺序分为前两位和后两位，每人从队伍前三只里选二，合计每方六选四。各自固定控制一只并持有一只专属替补，无 AI 接管。变身次数和背包按训练家计，陷阱和团队盾按阵营计。有替补则倒下后自动补位，单个出战位耗尽不再反复暂停，整队耗尽才结算。中途离房会关闭房间。
- [双打技能结算](src/PokeFight.Core/Combat/Skills/) 支持友军误伤、跳躲、守住、吸收及范围伤害 0.75 倍分摊。地震按扩散波首次有效接触时的目标情况锁定倍率，后续仍按实际接触检查躲避。看我嘛和愤怒粉吸引 3 秒，击掌奇袭限登场后前 5 秒起手并强制打断、畏缩 48 帧，广域防守和快速防守持续 90 帧。帮手持续 240 帧，下一次命中招式的威力为 1.5 倍，落空或免疫保留强化。
- [客户端操作与验收](src/PokeFight.Client/README.md) 新增四个状态卡、搭档指令和存活单位动态取景。单机常规配招按 D → 1 → 2 → 3 → 4 → Enter，再按 Shift + 1、Q 可体验帮手和地震。UDP 升至第 4 版，每条输入保持 20 字节。四端使用独立的输入确认和回溯帧数。PFR1 回放记录两名或四名训练家的权威输入，逐帧核对四个单位和战斗事件。客户端、服务端、战斗数据需要一起更新。
- 四工程 net10.0 构建 0 警告、0 错误，Core 无项目或 NuGet 引用。Debug、Release 各通过 316 项测试，含 [29 项双打专项](src/PokeFight.Tests/DoublesTests.cs)。Godot 4.8 (.NET) 编辑器构建通过。arena / team / environment / item / gimmick / power / doubles 均通过无界面和 Vulkan 验收。无素材回退通过环境、道具、两组世代机制和双打。
- [本机回环测试](src/PokeFight.Tests/OnlineSmoke.ps1) 的两人双打验证了副手指令、切控、结算和两份录像。真 2v2 使用四个独立 Godot 进程，在 Vulkan、无界面和无素材无界面三种环境中都确认了四个席位的移动、施法、补位和胜负，并分别回放至终局。最后一轮 Vulkan 四份录像各 360 帧。单打私人房、快速匹配和弱网回放回归通过。修复了两端均已报告成功后，先退出的测试端可能导致另一端停留在单机选队页的问题，快速匹配连续复跑两次均正常结束。未跨机器实测，未模拟四人弱网。素材、清单、截图与录像均留在本机。

## 2026-12-21 · Task 4.2 Z 招式与极巨化 / 超极巨化及同局规则矩阵

**单机、联机与录像验收通过。** 下一张卡为 Task 5.1 双打核心规则、主控 + AI 搭档与真 2v2 组队。

- [四种机制的规则与执行](src/PokeFight.Core/Combat/Gimmicks/) 由 Core 按队裁决。默认竞技和快速匹配四选二。私人房支持四选一、四选二、大乱斗、四种单项及全部禁用。每队每种最多一次，普通极巨和超极巨共用一次。同一成员 Mega 与极巨化或 Z 互斥，太晶可与极巨化叠加。
- [数据抽取](tools/showdown-extractor/README.md) 生成 864 条基础招式升级数据、18 颗属性纯晶、17 颗专属纯晶和 41 条超极巨来源形态映射，覆盖 33 招。队伍支持 `Gigantamax: Yes`，校验使用者、原招式与可用形态。按 J 待发或取消，实际释放才消耗 Z 次数。攻击 Z 覆盖 14 米，攻击 Z 与极巨招式穿过普通守住造成 25% 伤害。极巨防壁可挡住两者，武道熊师的两招专属超极巨招式例外。
- 按 K 立即极巨化，持续 1080 个有效帧（18 秒），换下或倒下提前结束。体型与碰撞半径按 2.6 倍计算，当前与最大 HP 翻倍，结束时当前 HP 减半向上取整。四槽临时替换，变化招式变极巨防壁，共享 5 秒冷却，原招冷却继续计时。极巨期间免疫畏缩与神速的小幅击退。附效包含天气、场地、能力变化、持续伤害、异常、重力与入场陷阱等。
- [客户端操作与验收](src/PokeFight.Client/README.md) 包含单机 P 切换大乱斗、Y 切换喷火龙超极巨因子、纯晶选择和联机编辑器配置。Z 招式使用暖色近景与像素粒子，巨化时显示三朵旋转红云、红光、地面波纹及倒计时环。形态精灵通过 AssetManifest 读取，素材、清单、截图和录像留在本机。UDP 升至第 3 版，输入仍为 20 字节，客户端、服务端及数据须同步更新。PFR1 逐帧校验新增状态。
- 四工程 dotnet build 0 警告、0 错误，Debug 和 Release 各通过 287 项，含 [33 项新增测试](src/PokeFight.Tests/PowerMoveTests.cs)。Core 无项目或 NuGet 引用。Showdown 数据重建比对、Godot 4.8 (.NET) 编辑器构建、arena / team / environment / item / gimmick / power 无界面和 Vulkan 测试通过。无素材回退也通过环境、道具、两组世代机制与弱网回放测试。
- [本机双开](src/PokeFight.Tests/OnlineSmoke.ps1) 通过私人房 6 选 3 和快速匹配 6 选 6。弱网每方向加 30 毫秒、每 100 包丢 1 包，Vulkan、无界面及无素材三组均在双方确认四种机制、预测闪避、突袭和补位后逐帧验证 840 帧录像。Vulkan 两端采样 RTT 为 69 / 71 毫秒。尚未跨机器实测。
- 当前为单打适配。变化 Z 的基础效果沿用已有技能执行器，部分仍为兜底逻辑。超极巨劣化衰变将 PP 削减折算成额外一次冷却，热情拥抱需要配队文本指定相异性别，特大金币只实现对战中的混乱效果。专项测试覆盖全部纯晶及超极巨招式的映射与释放，未穷举每个附效与所有特性、道具的组合。

## 2026-12-21 · Task 4.1 Mega 进化与太晶化

**单机、联机与录像验收通过。** 下一张卡为 Task 4.2 Z 招式与极巨化 / 超极巨化及同局规则矩阵。

- [变身管理与处理器](src/PokeFight.Core/Combat/Gimmicks/) 由服务端按帧裁决。默认每队 Mega、太晶各一次，可由同一名成员先后激活。私人房可选二选一、仅 Mega、仅太晶或禁用。换下保留，倒下解除，复活不返还次数。UDP 协议升到第 2 版，单条输入仍为 20 字节，客户端和服务端需一起更新。PFR1 录像验证变身输入、次数和前后备状态。
- [数据抽取](tools/showdown-extractor/src/index.ts) 从 Showdown 读取 92 颗超级石的 96 条形态映射。另支持学会画龙点睛的烈空坐。进化时按性格、等级、IV 和 EV 重算能力，保留当前 HP、异常和能力阶级，即时切换属性、特性与悬浮状态。喷火龙 Y 的日照会触发大晴天，不重复结算入场陷阱。特性效果限于目前 Core 已实现的范围。
- [伤害公式](src/PokeFight.Core/Formulas/DamageFormula.cs) 支持 18 种太晶属性。防御改为单属性，进攻保留原本系，同属性通常为 2.0 倍。太晶爆发按计入阶级的双攻选择物理或特殊，平手用特殊。属性和类别同时影响引水、吸收、抗性果、双墙与伤害。星晶仅支持保存与导入导出。
- [客户端操作说明](src/PokeFight.Client/README.md) 补充选石、预设太晶属性、切换太晶爆发和 G / H 键。Team Builder 优先列出匹配超级石，组队时禁止直接选择 Mega 形态。战斗加入彩色进化光柱、形态光环、晶体折射、属性头冠与动态光。已进化成员的头像与战斗精灵优先取对应形态，避免普通形态动画覆盖 Mega 静态图。本机外部清单中 97 个 Mega 形态的正面待机图路径均存在，其中 24 个为多帧。素材、清单、截图与录像均留在本机。
- 四工程 dotnet build 0 警告、0 错误。Debug 和 Release 各通过 254 项，含 [22 项新增测试](src/PokeFight.Tests/GimmickTests.cs)。Core 无项目或 NuGet 引用。Showdown 生成数据一致性检查、Godot 4.8 (.NET) 编辑器构建、arena / team / environment / item / gimmick 无界面与 Vulkan 测试均通过。无素材时也通过环境、道具、变身和弱网测试。
- [本机双开](src/PokeFight.Tests/OnlineSmoke.ps1) 通过私人房 6 选 3 和快速匹配 6 选 6。弱网测试每方向加 30 毫秒、每 100 包丢 1 包，双端确认 Mega 与太晶后完成移动、闪避、防反、补位和结算，双方均逐帧验证 720 帧回放。最后一次 Vulkan 两端采样 RTT 为 112 / 66 毫秒，移动与闪避阶段最大单渲染帧位移均为 0.600 米。实际延迟受调度和轮询影响，未做跨机器实测。

## 2026-12-21 · Task 3.2 客户端预测、状态纠偏、延迟补偿与录像回放

**已完成本机弱网双开验收。** 下一张卡为 Task 4.1 Mega 进化与太晶化。

- [网络协议](src/PokeFight.Core/Net/) 与 [双通道传输](src/PokeFight.Server/Transport/) 将房间、选队、UDP 票据和最终结算保留在 WebSocket，战斗切换至 LiteNetLib 2.1.5。输入 60 Hz，每条 20 字节，连同版本和最近两次输入最多 61 字节。服务端去重并独立模拟 60 Hz，以 30 Hz 可靠有序下发裁决输入、确认号、补偿帧、事件和权威状态。局域网需同时开放 TCP 5000 与 UDP 5001，详见[运行说明](src/PokeFight.Client/README.md)。
- [客户端](src/PokeFight.Client/Scripts/Net/) 预测移动、跳跃和闪避，基于权威帧重演未确认输入，平滑修正显示位置。对手按约 60 毫秒缓冲插值，换人和技能瞬移单独处理。命中、HP 和胜负由服务端裁决。若确认世界与服务端状态或事件不一致，客户端中止并提示。
- [延迟补偿](src/PokeFight.Core/Combat/LagCompensation.cs) 按服务端测得的半程 RTT 回溯，最多 12 帧（200 毫秒）。非必中轮盘核对历史位置、高度层和无敌状态，保留当前闪避保护。突袭自然到期后可补判一次，已触发的姿态和换人前的历史不能复用。
- [PFR1 录像](src/PokeFight.Core/Replay/) 在联机正常结算后保存至双方本机 `user://replays`。记录开局配置、双方输入、回溯量和逐帧摘要，按相同代码和数据版本重演。结算按 P，或在大厅选「对战录像」。空格暂停、Tab 切换 1/2/4 倍速、WASD 平移、滚轮缩放、Home 恢复跟随、Esc 返回列表。未完赛不保存，本次不含在线观战或断线重连。
- 四工程 `dotnet build` 0 警告、0 错误。Debug 和 Release 各 232 项通过，含 [23 项新增测试](src/PokeFight.Tests/NetcodeTests.cs)。Core 仍无项目引用或 NuGet 包。Godot 4.8 (.NET) 编辑器构建通过。单机 arena、team、environment、item 均通过无界面与 Vulkan 回归。无外部素材时环境、道具和弱网对局也通过。素材、实际清单、截图及录像均未提交。
- [OnlineSmoke.ps1](src/PokeFight.Tests/OnlineSmoke.ps1) 通过私人房 6 选 3 和快速匹配 6 选 6。弱网场景用两个独立 Godot 进程与本机服务端，UDP 每方向增加 30 毫秒延迟、每 100 包丢 1 包。无界面和 Vulkan 下均验证走动、预测闪避、突袭防反、两次补位及结算。两端独立重放完整 720 帧，逐帧校验及终局一致，暂停、镜头复位和从列表重开均通过。最后一轮 Vulkan 在活跃第 60 帧采样的两端 RTT 为 64 / 63 毫秒，连续移动与闪避阶段最大单渲染帧位移均为 0.600 米，停步后采样的位置误差为 0.002 / 0.000 米。无界面复测中客机曾采到 157 毫秒 RTT，实际延迟还受进程调度与轮询影响。这些数值来自本机自动化场景，未在跨机器网络上测试。

## 2026-12-21 · Task 3.1 服务端权威仿真、大厅匹配与 Team Builder

**已完成本机双开验收。** 下一张卡为 Task 3.2 客户端预测、状态纠偏、延迟补偿与录像回放。

- [服务端](src/PokeFight.Server/) 用 ASP.NET Core WebSocket 提供匿名私人房间和按 6 选 3 / 6 选 6 分池的快速匹配。房主可设置赛制、训练家背包、昼夜、初始天气、场地和 1–5 倍耐久。连接绑定阵营，服务端校验队伍、背包与输入，独立驱动 60 Hz BattleWorld。45 秒选队期间只公布对方物种和锁定状态，超时按原队顺序补齐，断开即关闭房间。
- [共享协议](src/PokeFight.Core/Net/) 按 30 Hz 下发服务端采用的输入、战斗事件、权威帧、场上位置、HP、状态、冷却和胜负。开战后两端会得到双方配置，用相同种子按序重演已裁决帧，事件或快照不一致时退出并提示。此阶段面向可信本机或局域网，使用 WebSocket，尚无账号、云同步、断线重连、观战、UDP、预测或回滚。
- [队伍编辑器](src/PokeFight.Client/Scripts/UI/) 可检索 1416 个形态，编辑特性、携带物、性格、IV、EV、太晶属性和学习面内的 1–4 招。[Showdown 英文文本](src/PokeFight.Core/Teams/Showdown.cs) 支持六人队校验、导入和导出，保存在本机 user://team.txt。联机统一 50 级，太晶属性仅保存。图鉴条目可配置，专属战斗效果沿用现有核心实现。
- [启动与双开说明](src/PokeFight.Client/README.md)。单机预览按 L 进大厅，也可传入 --lobby。AssetManifest 按需加载本机精灵、图鉴图标、携带物、训练家道具、登场叫声和 BGM。联机对战按 M 静音。真实素材、实际清单和截图未入库。
- dotnet build 四工程 0 警告、0 错误。Debug 与 Release 各 209 项通过，含 [19 项新增测试](src/PokeFight.Tests/OnlineTests.cs)，覆盖非法输入、房间与分池、私密选队、超时补齐、帧重演、强制补位和最终胜负。Core 无项目和 NuGet 引用，Showdown 数据一致性检查通过。
- [OnlineSmoke.ps1](src/PokeFight.Tests/OnlineSmoke.ps1) 在本机启动真实服务端与两个独立 Godot 4.8 (.NET) 客户端。无界面和 Vulkan 均通过 6 选 3 私人房、6 选 6 快速匹配，验证夜雨、电气场地、双倍耐久、双方受伤、禁药和用药冷却、两侧换至不同替补。缺外部包时无界面匹配也通过。单机 arena / team / environment / item 四项均通过无界面和 Vulkan 回归。
- 常规 Godot 编辑器 --editor --build-solutions --quit 构建通过。额外加 --headless 的编辑器构建在本机重试仍以 -1073741819 退出，日志含 Object was deleted while awaiting a callback。无界面运行游戏的验收不受影响。

## 2026-12-21 · Task 2.3 双层道具系统

**已完成。** 下一张卡为 Task 3.1 服务端权威仿真、大厅匹配与 Team Builder。

- [Core 道具逻辑](src/PokeFight.Core/Combat/Items/) 按 60 Hz 处理装备、消耗、引导和冷却。每位成员最多一件携带物，讲究头带、眼镜和围巾从招式释放开始锁定其余槽位，离场解除。突击背心限制变化招式，进化奇石依据图鉴进化关系判定。保留厚底靴的入场陷阱免疫。
- 气势披带满血保命后保留 1 HP 并提供 15 帧保护，二连踢等固定二段招式的第二击可击倒。文柚果、木子果、18 种抗性果、弱点保险和白色香草按条件消耗。吃剩的东西每 150 个在场帧回复最大 HP 的 1/16，生命宝珠按单次施法结算一次反伤，先扣原持有者 HP 再处理游击换人。
- 训练家战前可从 19 种道具中选最多 3 件，可重复和留空，确认后锁定。每侧独立背包，支持禁药规则。按逐件适配表，全满药、万能药和活力碎片分别引导 1.2、0.6、1.5 秒，共享冷却 15、10、18 秒。引导时可慢走，禁止施法和切换，闪避或阵亡中断不消费，生效时复查目标。活力碎片仅复活倒下的替补并恢复一半 HP。
- [客户端试玩](src/PokeFight.Client/README.md) 预览右键己方头像选择携带物，Z/X/C 配置或使用背包，B 切换纯对战。HUD 展示道具图标、锁招、共享冷却、投掷光球、引导光环和复活目标。当前仅开放首批 34 件可选携带物，未逐一实现全部 581 件。电脑对手未配置主动道具，房间联网接入留给后续任务。
- dotnet build 四工程 0 警告、0 错误。Debug 和 Release 的 dotnet test 各 190 项通过，新增 [携带物测试](src/PokeFight.Tests/HeldItemTests.cs) 16 项和 [背包测试](src/PokeFight.Tests/TrainerItemTests.cs) 18 项。Showdown 数据一致性检查通过，Core 无项目或 NuGet 引用。
- Godot 4.8 (.NET) 编辑器构建成功。无界面和 Vulkan 窗口均通过 --item-test、--arena-test、--team-test、--environment-test。道具回放用输入事件配置与使用道具，注入固定受伤和阵亡场景，验证重复装药、取消、恢复、锁招、冷却、重开和指定复活。12/12 外部素材加载成功，未配置外部包时无界面道具和环境回放同样通过。真实素材、清单及截图均留在本机。

## 2026-12-21 · Task 2.2 异常状态、高频特性与天气/场地视觉联动

**已完成。**

- [异常与环境](src/PokeFight.Core/Combat/Status/) 按 60 Hz 有效战斗帧结算。灼伤、中毒、剧毒、麻痹、冰冻和睡眠互斥，支持畏缩、混乱、挑衅、再来一次、定身、束缚及踩影。离场清除临时限制和剧毒累积层数，保留主异常。睡眠和冰冻会结束突袭架势，梦话、打鼾和融冰招式有独立判定。
- 登场、受击、接触、伤害与施法流程接入威吓、降雨、日照、漂浮、避雷针、引水、画皮、压迫感、变幻自如、静电、粗糙皮肤、低血线及天气增速等特性。招式读取基础表的异常与次要效果。本卡覆盖需求列出的高频交互，尚未逐一实现全图鉴特性和招式的专属脚本。
- 大晴天、雨天、沙暴、雪天、乱流与四场地联动伤害、锁定和免疫。默认 30 秒，对应天气岩石或场地延长器延长至 45 秒。戏法空间持续 20 秒，用 max(1, 200 − 基础速度) 反转速度权重，保留能力阶级与顺风的增益方向。普通蓄力最多加速 10%，先制蓄力不变。
- 试玩数值暂定为冰冻 3 秒、睡眠 4 秒、混乱等限制 6 秒、束缚 8 秒。麻痹使移速减半，每 3.5 秒有 25% 概率僵直 0.25 秒。顺风持续 24 秒，速度翻倍，普通招式冷却缩短 10%。双墙与极光幕默认 30 秒，对应非暴击伤害减半。
- [竞技场环境控制器](src/PokeFight.Client/Scripts/Rendering/ArenaEnvironmentController.cs) 监听 Core 事件，1.5 秒内渐变光照、体积雾和 GPU 粒子，联动雨天地面反射、水面涟漪、结霜、热浪、场地纹理、护盾及空间扭曲。HUD 显示异常、施法限制与环境倒计时。[试玩说明](src/PokeFight.Client/README.md) 包含环境配招与回放命令。预览按 T 切换，保留顺序与倒计时，测试配招不校验学习面。
- 四工程 dotnet build 通过，0 警告、0 错误。Debug 和 Release 的 dotnet test 各 156 项通过，新增 [异常测试](src/PokeFight.Tests/StatusTests.cs) 21 项和 [环境测试](src/PokeFight.Tests/EnvironmentTests.cs) 23 项，覆盖雨天反向瞄准打雷、精神场地对地面与腾空目标的区别、戏法空间移速与蓄力反转等。Showdown 提取器 check 通过，Core 无项目或 NuGet 引用。
- Godot 4.8 (.NET) 编辑器构建通过。无界面和 Vulkan 窗口均通过 --arena-test、--team-test、--environment-test。环境回放用真实输入施放求雨、打雷、戏法空间，直接设置其余天气与场地检查画面及过渡，覆盖暂停和过渡中途改换天气。本机读取 12/12 候选素材，无外部包的无界面环境回放同样通过。真实素材、清单和截图均保留在本机。

## 2026-12-21 · Task 2.1 方案 4 混合战术切换与 6 选 3 / 6 选 6 预览

**已完成。**

- [队伍与切换](src/PokeFight.Core/Combat/Switching/) 按 60 Hz 处理首发、备战、换人、入场效果与胜负。主动切换先收回 21 帧，再登场 21 帧，登场阶段可联防接招，落地后共享冷却 330 帧。禁切条件包含硬直、不可取消施法、束缚与困敌特性。
- 急速折返、伏特替换、快速折返、抛下狠话和接棒支持预选。未预选时有 60 帧选择窗口，超时换上首位存活替补。入场保护 12 帧，保留原换人冷却。接棒传递能力阶级与替身。阵亡双方暂停 210 帧，补位后准备 30 帧，支持同时阵亡、入场陷阱致死与平局。
- [招式配置](data/custom_moves/README.md) 按全世代适配表补充七份覆盖。四种入场陷阱用落点圆圈瞄准，按敌方整侧记录并在换入时结算。支持厚底靴、毒属性吸收毒菱、高速旋转和清除浓雾。仅实现切换所需的状态、特性和道具交互。
- [风铃溪试玩](src/PokeFight.Client/README.md) 公开双方六名候选。暂定选队 45 秒，超时保留已选顺序并自动补齐。采用 300% 耐久和固定测试配招，AI 按候选顺序出战，不校验学习面。新增选队和换人支持键鼠。AssetManifest 在本机读到全部 12 名候选的外部图，真实清单、素材与截图均留在本地。
- 四工程 dotnet build 通过，0 警告、0 错误。Debug 和 Release 的 dotnet test 各 112 项通过，其中 [切换测试](src/PokeFight.Tests/SwitchingTests.cs) 29 项。Showdown 提取器 check 通过，Core 无项目或 NuGet 引用。
- Godot 4.8 .NET 编辑器构建通过。无界面和 Vulkan 窗口均通过 --arena-test 与 --team-test。后者检查 6 选 6 重排和第五替补位，再完整运行一局 6 选 3，含主动切换、伏特替换、隐形岩、两次补位、AI 获胜与重开。--arena-test 另用本地 AI 将 6 选 6 模拟至五次补位、结算与重开。无外部包时也通过了无界面 --team-test。

## 2026-12-18 · Task 1.3 HD-2D 测试竞技场与像素精灵接入

**已完成。**

- Godot 4.8 .NET 打开 [客户端工程](src/PokeFight.Client/project.godot) 后按 F5 进入风铃溪。详见[试玩、按键和验收说明](src/PokeFight.Client/README.md)。场景使用 Forward+，包含草地、木桥、小溪 SSR、方向光阴影、桥灯、昼夜切换、39° 动态相机和可开关景深。
- 客户端将输入交给 60 Hz 的 BattleWorld，按事件绘制施法轮盘、投射物、反击轨迹、受击闪白和伤害飘字。WASD、Shift、空格、右键控制移动，Q/E/R/F 分别为突袭、波导弹、十万伏特和地震。支持键盘暂停、结算与重开。手柄映射已接入，未实机验证手柄。
- 试玩采用原创占位精灵「暮羽」与「焰甲」，分别读取 absol、arcanine 的基础数值。为观察技能交互，耐久暂设 450%，招式为测试组合。未更改 Core。[AssetManifest](src/PokeFight.Client/Scripts/Assets/AssetManifest.cs) 识别本机 PNG 序列、图集和静态图，支持 POKEFIGHT_ASSET_DIR 与形态回退。外部真实素材包未提供，使用临时生成的图片验证加载，未提交二进制素材。
- 四工程 dotnet build 无警告、无错误。Debug 和 Release 的 dotnet test 各 83 项通过。图形编辑器构建、无界面和窗口模式 --arena-test 均通过，覆盖素材回退、AI 胜负与重开、暂停、移动和技能输入、突袭防反、昼夜切换。
- Intel UHD 770、1280×720、Vulkan Forward+ 窗口实测，最终默认设置预热后约 7.4 秒平均 59.9 FPS，帧间隔 P95 为 18.12 ms。另一次关闭垂直同步时平均 88.7 FPS。截图回读时约 57 FPS。未做长时间或其他硬件压测。

## 2026-12-18 · Task 1.2 蓄力优先级、施法轮盘与 8 个标杆技能

**已完成。**

- [战斗技能](src/PokeFight.Core/Combat/Skills/) 在 60 Hz 主循环内处理四槽输入、点按和长按、蓄力移动限制、前半段闪避取消、同帧先制排序、六种轮盘、时间轴和逐帧事件。主动暂停期间技能、投射物和冷却均冻结。优先级相同按出生顺序结算。
- [八个精修配置与接入说明](data/custom_moves/README.md) 覆盖突袭、波导弹、十万伏特、打雷、地震、守住、急速折返和飞翔。原始 951 条兜底数据未改。场地、天气由世界提供，其他招式的专属行为和完整异常系统尚未实现。
- [防反验收](src/PokeFight.Tests/SuckerPunchCounterTests.cs) 覆盖 9 帧起势、120 帧警戒、敌方物理或特殊命中时免伤、21 帧无敌和瞬移背刺。变化技、队友攻击和空等不触发。反击或超时后开始 450 帧冷却。守住先于防反，防反先于特性吸收，精神场地保护地面目标。
- 暂定常规招式速度加速上限 10%，慢走为正常速度 40%，压迫感使指向该目标的常规冷却延长 40%。地震按首次命中时圈内可受击人数确定整波分摊。急速折返支持预选一名替补，命中后也可在 1 秒内选择，入场保护 12 帧。完整编队与常规换人交给 Task 2.1。客户端轮盘、预警、飘字及特效交给 Task 1.3。
- `dotnet build PokeFight.sln` 通过，0 警告、0 错误。`dotnet test` 与 `dotnet test -c Release --no-restore` 各 83 项通过，含 600 帧施法回放一致性。`npm --prefix tools/showdown-extractor run check` 通过。Core 无项目或 NuGet 包依赖。

## 2026-12-18 · Task 1.1 战斗核心基础循环、立体移动与伤害公式

**已完成。**

- [BattleWorld](src/PokeFight.Core/Combat/BattleWorld.cs) 每次调用 `Step` 推进 1/60 秒。输入按出生顺序排列，缺省槽位使用中立输入。玩家输入与权威命中请求分开传入。先更新所有单位移动，再按顺序处理高度、无敌帧、伤害和扣血。队伍预览和换人暂停期间只推进帧号与暂停计时。
- [立体移动](src/PokeFight.Core/Combat/PokemonEntity.cs) 使用毫米坐标，X/Z 输入各为 −1000 到 1000。冲刺为 1.5 倍速，耗尽后自动恢复到 20% 才能再次冲刺。默认闪避消耗 30% 耐力，位移 3 米，无敌 15 帧，冷却 72 帧。跳跃与闪避按下时触发。普通跳跃 36 帧，体重 300 kg 及以上缩短为 28 帧，飞行系与漂浮特性单位悬浮并可二段跳。离地期间避开 `ground_only`，落地当帧恢复受击。
- [能力与伤害](src/PokeFight.Core/Formulas/DamageFormula.cs) 使用已有 18 属性表和 25 性格。默认等级 50、个体值全 31、努力值全 0。世界默认耐久系数 3 倍，可通过 `durabilityPercent` 调整。直接调用公式时默认非暴击、100% 伤害。世界按种子生成未指定的暴击与 85%–100% 伤害档位。特性和道具由调用方按 Showdown ID 指定。
- 已实现常规物理和特殊伤害、能力阶级、STAB、克制、暴击、灼伤、分摊及常用天气、场地和道具修正。变威力招式可传入 `PowerOverride`。专属招式脚本、实际碰撞候选生成、状态和道具触发、阵亡补位流程及客户端表现留给后续任务。
- `dotnet build PokeFight.sln` 通过，0 警告、0 错误。`dotnet test` 和 `dotnet test -c Release --no-restore` 各 36 项通过。与本地 `pokemon-showdown@0.11.11` 的 6 组、共 96 个伤害样本一致。另验证了 600 帧同种子同输入复现、障碍碰撞、跳跃落地、无敌帧及冷却边界。

## 2026-12-18 · Task 0.2 Showdown 数据抽取与全技能兜底生成器

**已完成。**

- [TypeScript 抽取工具](tools/showdown-extractor/README.md) 锁定 `pokemon-showdown@0.11.11`。七张 JSON 表和 Schema 已入库，另一台机器可直接运行 `dotnet test`。
- 全国图鉴 1–1025 号，含形态共 1,416 条，25 种性格、18×18 属性表、317 条特性、581 条道具。基础招式与兜底表各 951 条，包含觉醒力量的 16 个属性变体。
- `PokeFight.Core.Data.DataRegistry.Load(dataDirectory)` 合并生成数据和 [手工精修](data/custom_moves/README.md)，提供只读字典。Task 0.2 验收时仅有兜底表，Task 1.2 已启用八份精修。基础 PP 为 1 时暂用 30 秒独立冷却，特殊技能行为留给后续任务。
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
