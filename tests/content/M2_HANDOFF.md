# 孤锋出关 · Round 2 M2 地图与规则交接

Plastic 分支 `/main/gf-round2/m2`，起点 `cs:43`。本次只签入任务分支。用下列命令核对签入号及文件清单。

```sh
cm find changeset "where branch='/main/gf-round2/m2'" --format='{changesetid} {branch}' --nototal
cm diff br:/main/gf-round2/m2 --repositorypaths --format='{status} {path}'
```

依据 [方案 §4、§6](../../docs/gufeng-plans/GUFENG_ROUND2_PLAN.md)、[M0 契约](../integration/M0_HANDOFF.md)、[M1 + M3 接线](../mechanisms/README.md)及 [M6 输入](../input/M6_HANDOFF.md)。M2 验证了空间可行性、机关和配置往返。默认场景、四份 Config 资产及 Web 入口仍为原有组合。正式切换由 M0 负责。

## 三街区与 12 房

[战役样例](round2-campaign.json) 固定原始布局与保底的预期 tick。下表列出三档实际抽中的正常布局范围。边数为原始布局的有向边数。所有房间保留返回路、左右两个关键刷点和独立的稳定出口。

| 房间 | 目标 | 地形与选择 | 首个普通敌人 | 边 | 连续回放 tick | 保底 tick |
|---|---|---|---|---:|---:|---:|
| 1 城墙 | 点亮 2 盏灯 | 24 高矮垛、32 宽短沟、后沿绕行、滚木 | 枪手 | 12 | 345 | 331 |
| 2 城墙 | 破坏 2 把锁，各 20 HP | 跳上挡弹砖垛、射挡销放滚木 | 斧手 | 16 | 369–370 | 356 |
| 3 城墙 | 守门 20 秒 | 全宽 36 短沟、周期滚木和压板 | 低突进手 | 10 | 1530 | 1517 |
| 4 城墙 | 信使夺钥 | 两垛间拦截、可碎砖、备用跳线 | 斧手 | 10 | 331 | 331 |
| 5 集市 | 收集 3 枚令牌 | 篷布、22 高箱、40 高双檐 | 盾卫 | 16 | 371 | 344 |
| 6 集市 | 破坏 2 辆粮车，各 30 HP | 檐下、24 高坡台、屋顶枪位、44 宽桥、绞盘连桶 | 枪手 | 20 | 390–391 | 356 |
| 7 集市 | 点亮 3 盏灯 | 高低灯、双火盆、可排泥水 | 投掷手 | 14 | 345–346 | 344 |
| 8 集市 | 队长夺钥 | 上檐、檐下截击、油桶连锁 | 盾卫 | 14 | 343–344 | 331 |
| 9 瓮城 | 破坏 2 座烽火台，各 40 HP | 落火教学、压板与 48 宽吊桥 | 斧手 | 14 | 356–357 | 356 |
| 10 瓮城 | 守门 26 秒 | 32 高双台，箭墙和落砖错开 90 tick，拉杆停箭 | 枪手 | 16 | 1902–1904 | 1877 |
| 11 瓮城 | 信使夺钥 | 升降台、地面追截、烟口 | 低突进手 | 10 | 330–331 | 331 |
| 12 瓮城·西门 | 两阶段督将 | 地面中路、高台、拉杆锁桥，落火仅由 Boss 调度 | 无 | 8 | 317 | 317 |

## M0 接入与资产

```cs
var dto = CampaignRules.CreateRound2();
var compiled = new RulesCompiler().Compile(dto);
var planner = new Round2Planner(compiled, seed, tier);
IRoomSource rooms = planner;
RoomBlueprint sample = rooms.Open(6);
```

- [CampaignRules](../../Unity/Assets/Core/Content/CampaignRules.cs) 的 `Create()` 仍为 V2，`Create(3)` 与 `CreateRound2()` 显式启用 V3。V3 的旧表供原成长与历史兼容使用。禁止用旧 `RoomPlanner` 的 Packets、HazardIds、FallbackRoomIds 推断新版目标和增援。缺少 V3 表、错误关联或过期路线必须重新校验。
- [四份包装](../../Unity/Assets/Runtime/Data/) 在新建或明确迁移时对 GameRulesAsset、EnemyBookAsset、RoomBookAsset、RewardBookAsset 分别调用同一份 `Load(dto)`，再连接三个子资产。无参 `LoadDefaults()` 保留 V2。新增 Enemies.Motions、Enemies.Volumes、Rooms.Layouts、Rooms.MapChunks 都是可序列化行。修改 Chunk 后应同批重算布局和路线。默认加载、ToDto、Validate 和 Compile 均不改手调值。V3 的序列化回归采用 C# 字段和 JSON，另已反读现有 V2 YAML。M0 仍须在 Unity 实际保存并重读 V3。
- [地图](../../Unity/Assets/Core/Content/Round2Maps.cs) 把入口片 1、中片 101–112、出口片 3 的局部 X 按 Origin.X 接合。仅中片有种子平移，翼片调整接缝宽度。MapId 是中片 ID，保底为 901–912。RoomId 始终不变。种子流 Layout / Waves / Cards / Director / Mechanisms 为 1 / 2 / 3 / 4 / 5。布局重试只用 1。重复模式按 cycle 新建规划器。
- [规划器](../../Unity/Assets/Core/Content/Round2Planner.cs) 的 `Plan(seed, roomId, reject)` 提供额外候选否决回调，返回空字符串或 null 表示接受。诊断包含 Seed、Tier、Attempts、ShiftPixels、UsedFallback、LastFailure。保底按本房目标和关键单位独立构建，去除非必需危险，编译阶段也要通过回放。默认 1、12 房固定，其他房各有 8 个接缝位置。
- 保留 `gufeng.profile.v1`、难度、短铳、牌池、旧成绩、设置和治疗逻辑。未增档案字段，不需要迁移。撤回 M2 时保留入口及资产 V2，按分支清单成组逆向应用代码、元文件和测试，复跑旧档及旧战役验证。

### 新增 Unity 元文件

| 对应脚本，相对 Unity/Assets | GUID |
|---|---|
| Core/Content/Round2Maps.cs | `7888a6741a584e059c40b7696e9b2ee4` |
| Core/Content/Round2Planner.cs | `5d9c40a9807143768c4f865c11264183` |
| Core/Content/Round2Validation.cs | `f6359e7d26434ad394d160f65495fe63` |
| Core/Content/RouteProof.cs | `6e2d3fa904ee4b2abd54df5f19df7480` |
| Runtime/Data/Round2Rows.cs | `9035b38a076c4f9492e7fc7bb57e1dc6` |

## M4、M5 消费约定

1. 以房次创建运行实例。蓝图只读。所有坐标、面、攻击尺寸、Clearance 和 MinDistanceX 都是 1/256 像素，走速和纵深速度为像素/秒，时钟 60 Hz。导航边 Ticks 是基础玩家耗时。按 EnemyId 查 EnemyMotion，用 `RouteProof.TryTraverse(blueprint, edge, motion, out steps)` 预筛有向边，累加 steps.Ticks 获取该敌人耗时。运行中遇拓扑变化重新判定。静态图只发布已证实的通路，动态捷径不授予 AI 自动穿越权。
2. 枪手、斧手、盾卫、督将、低突进手、投掷手的 EnemyId 分别为 1–6。查 AttackVolume.OwnerEnemyId 与 AttackId。督将保留 4–8，1650/825 HP，换相休整 60 tick。低突进手和投掷手的攻击为 100、101。机关的攻击标识为 200 加 MechanismKind，体积由 M3 发布。
3. 每个目标物按 Kind 和 Id 区分，AnchorId 查位置。点灯用 Objective，收集用 Pickup，锁、车、烽火台用 Prop。破坏目标的射击停点为 AnchorId 减一。第 6 房绞盘 34 一次 Hit 锁桥并经 42 连到 41，首车可收到一笔 20 点机关伤害。第 7 房火盆 22 初始禁用，M5 在首个进度后显式激活，之前拦截直接交互。承重面 BlocksShots 仅指遮弹，不能据此自动调用 BreakCover。
4. 守区用 Zone 与 DurationTicks，离开宽限 90 tick。关键目标 Actor 行是拦截标记，CriticalEnemyId 是敌书 ID。运行时角色实例号由 Sim 分配。第 4、11 房采用枪手身份，第 8 房采用斧手身份。钥匙须实际拾取，掉落不可达时用 DropAnchorId。任务完成与出门分开。活敌不挡门，死亡优先。开门调用 M3 OpenExit，保通路，确认需复核门面、落地、横差 ≤32、纵深差 ≤5 像素和新交互沿。
5. `CampaignRules.Reinforcements(roomId)` 给普通候选，首项为介绍敌种。ThreatCost 为 1/2/3。Director 每 15 tick 评估，普通预算上限 4，街区间隔 180/165/150，二、三更 3–11 房缩短 15，三更第 9 房落火周期 420。标记至少 45 tick，预留、成形都复核 100 像素横距及预测落点。第 9 房延至 150 tick。关键席 1，决斗不加普通敌人。实际权重、上限、重击缓冲和预约由 M4、M5 执行。
6. ProgressSupply 给出 2、8 房药和 5、10 房弹，M5 保证每房至多一次。第 4、8 房完成各授 1 印，12 房出门授 3 印。1–11 房沿用 RunRewards 的一次选牌与治疗，进入 5、9、12 保底 60%，其余 40%。

## M7、M8 表现约定

- 按 RoomId 判街区和目标名，不依赖 MapId 连续。读世界坐标、动态偏移、支撑与接影，使用 M1 投影。面和机关按 ID 关联，蓝图初值不能替代运行帧。可见词统一用「烽火台」「机关区」。
- 现有 ActorKind 仅有四类敌方表现。低突进手暂映射 Axe，投掷手暂映射 Gunner。用 EnemyId 和招式形状区分行为。若需独立角色资源或运行帧身份字段，由 M0 协调扩展。M8 读取 V3 ObjectiveState 和 InteractionCandidate，不能从剩余敌人数推测完成。

## 回放证据与复现

[路线校验](../../Unity/Assets/Core/Content/RouteProof.cs) 限定有序、双向停点。接缝与稳定支撑先筛选，再用 M1 尝试平移、换道、落下、短跳或满跳。必跳逐一核对起跳前后各 2 tick，离边宽限为零。落地脚底距横向边缘至少 6 像素，每站停稳 12 tick。逐段传回身体、速度和余数，记录输入及结束面，最后从入口连续重播。守区包含完整等待，破坏位用 Trace 查枪口到目标的视线。每段以步数限制搜索，不读墙钟。

- 三档各 seed 1–1000 × 12 房，各 12,000 次候选、0 次正常回退、6,932,633 tick。总计 **36,000 房次、20,797,899 tick**。反转房表和片段表得到相同结果。另注入 36 组连续 8 次候选失败，全部转入同目标保底，0 次无效回退。
- 每档 82 个正常布局，三档共 246 份蓝图。独立工程另用 M3 在正常和手动触发两种条件下回放，检查伤害、桥面变化、连锁归属，额外走后沿、弹跳、过桥、升降台载人和回程。可选路线由 [DynamicChecks](DynamicChecks.cs) 验证。按 M1 / M3 分层检查，不模拟玩家击杀、敌人压迫或目标状态机结算。
- 36 组非法表行及其他版本、入口、物理反例覆盖超宽缺口、低顶、断桥、单行落差、末灯死路、悬空钥匙、仅一处保底刷点等。旧 Content 38 组非法规则与三档 36,000 房次独立通过。
- 从仓库根沿用 [M0 工具链](../integration/M0_HANDOFF.md)，将 BUILD_SCRATCH_ROOT、DOTNET_CLI_HOME、NUGET_PACKAGES 指向独立本机 scratch。独立工程启用 M2_INTEGRATION，额外编入 Sim、Data 和测试用 ScriptableObject 替身。契约独立消费者仅编 Contracts、Spatial、Content。完整工程会写入 scratch 下的 `m2-sweep.txt` 和 `m2-evidence.json`，后者按布局保存代表种子、难度、输入和结束面，以及强制保底诊断。

```sh
dotnet run -c Release --project tests/content/ContentTests.csproj -- tests/contracts/fixtures/rules-min.json
node tests/content/profile-fixture.cjs
node tests/content/profile-browser.cjs
python3 tests/contracts/verify.py
python3 tests/contracts/verify.py --spatial-tests tests/spatial --with-consumers
python3 tests/mechanisms/verify.py
python3 tools/verify-map-surfaces.py
python3 tools/unity-web/check-native.py
python3 tests/ui/font-coverage.py
python3 tools/audit-assets.py
python3 tools/unity-web/web.py test
python3 tools/unity-web/web.py browser
```

其他实测包括 M1 170 项、M3 1,587 项、历史 GLB 70 个采样点、112 GUID、11 YAML、101 引用、78 帧、9 图、网页 400 字符无缺字、旧档损坏与拒写、Chromium 刷新。引用程序集编译 Editor、WebGL、Standalone 三档均 0 警告、0 错误。旧战役三档分别 17,190 / 18,298 / 19,430 tick，均为 12 房、11 次选牌、5 印。浏览器使用模拟加载器。实际执行 `python3 tools/unity-web/web.py build` 时本机缺获许可的 Unity 6000.7.1f1 与 Web Build Support，未产出 WASM。未验 Unity 导入、IL2CPP、真实 WebGL、实体设备及 V3 整局，不能据此关闭集成门禁 C–E。
