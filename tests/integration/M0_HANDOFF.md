# 《孤锋出关》Round 2 · M0 门禁 A 交接

2026-12-24 · Plastic SCM · 基线 `/main` 的 `cs:37` · 本次 `/main/gf-round2` 的 **`cs:38`**。仅签入任务分支，未合入主线。以 [Round 2 方案](../../docs/gufeng-plans/GUFENG_ROUND2_PLAN.md) §2、§9、§11 为准。

**门禁 A 通过，Wave 1 可据此开工。** 保留原有 14 个修改和 14 个新增文件，在其上补齐测试、版本握手和交接。最终 19 个修改、23 个新增文件及 1 个新增目录。未改 M1–M8 专属文件。当前运行默认值仍为 `Watch.unity` 的 `useLegacy=0`、`GameRules.asset` 的 Revision 2。V3 只提供契约、版本辨认和样例。没有启用新玩法、切换存档、导入新音效或验收门禁 B–E。

## 入口与版本

| 入口 | 规则 | Web 输入 / HUD | 门禁 A 的行为 |
|---|---|---|---|
| `useLegacy=true` | 不读取战役资产 | V1，10 / 7 | 运行 GateRun。第二版网页宿主须有显式 `readLegacy` 适配和位置参数 HUD |
| `SliceRules.Create()` | Revision 1 | V2，13 / 20 | 仅供两房测试。正式 Watch 场景不能选它 |
| `CampaignRun` | Revision 2 | V2，13 / 20 | 12 房旧战役保持默认，沿用 `ICampaign` 与旧包 |
| Round 2 | Revision 3 | V3，15 / 32 | 可构造 DTO 和测试替身。组合入口在建局和写档前拒绝尚未接通的 V3 |

[GameEntry](../../Unity/Assets/Core/Contracts/EntryContracts.cs) 的 `Select` 按旧开关与规则修订选择路径，`Bridge` 显式映射协议，`Matches` 检查包长及版本槽。房数只校验旧表，不能选择入口。存档键仍为 `gufeng.profile.v1`。规则修订、桥版本、存档版本与元数据 `rev` 独立。

[web.py](../../tools/unity-web/web.py) 从 stage 的场景及规则读取配置，写入站点 [boot.js](../../Web/boot.js) 的 `requiredBridge`。禁止用缓存宿主自报的版本决定加载哪一套。V3 宿主须声明 `version=3`、`inputCount=15`、`hudCount=32` 并提供 `read/hud/meta`。握手不得试读。版本不符时显示刷新提示，停止加载。M6 仍须实现实际的 jslib、解码、运行中断和重连，M8 负责唯一活动的 HUD 发送者。

## 契约清单

以下文件均在 [Unity/Assets/Core/Contracts](../../Unity/Assets/Core/Contracts/) 下，命名空间为 `Westward.Contracts`。Core 不依赖 Unity。

| 文件 | 发布的类型及约定 |
|---|---|
| `EntryContracts.cs` | `CampaignMode`、`GameEntry`。未知修订失败，不能退回旧平地 |
| `InputContracts.cs` | `WatchReadV1/V2/V3`、`WatchReadV3.Valid`、`InputFrame`、`TickInput`。移动 Y 表示 Z，指针 AimY 是屏幕坐标。非指针 AimX 是有符号轴。V3 第 7 槽为 SlidePressed，第 13/14 槽为 JumpPressed/JumpHeld。UseReleased 在锁存层推导，不多占槽 |
| `HudContracts.cs` | `HudSlotsV1`、`HudSlots`、`HudSlotsV3`、`HudModel(3)`、`WatchMetaV3`、`DefenseFlags`、`FeedbackFlags`。V3 第 8 槽是活敌数，第 10 槽是滑铲冷却。20–31 依次为目标种类、完成数、总数、剩余 tick、目标位、交互、护具、连杀、连杀剩余 tick、反馈 Seq、反馈位、局次 |
| `SpatialContracts.cs` | `WorldPoint`、`XZRect`、`MotionSpec.Player`、`BodyState`、`MotionResult`、`SurfaceDef/SurfaceState`、`CollisionSnapshot`、`Threat`、`Trajectory`、`HitQuery/HitResult`、`ISpatialQueries.StepBody/Query/Project` |
| `RoomContracts.cs`、`RulesContracts.cs` | `GameRulesV3.Round2` → `Round2Book`，按 ID 关联 `RoomLayout`、`ChunkLayout`、`EnemyMotion`、`AttackVolume`，保留旧表字段集。M2 负责验证、深拷贝和资产包装。规划结果经 `IRoomSource.Open(roomId)` 交给 Sim。只读 `RoomBlueprint` 复制面、锚点、导航边、机关连线、目标、刷怪槽和路线，不存运行状态 |
| `EncounterContracts.cs` | `MechanismDef/Link/Command/View`、`IMechanismStep.BeginTick/Collect`、`DamageRequest`、`ObjectiveDef/Target/State/Signal`、`DirectorDef`、`SpawnSlot/SpawnIntent`、`IObjectiveStep.Advance/Propose`、`InteractionCandidate` |
| `FrameContracts.cs`、`WorldContracts.cs` | 旧 `Frame` 增加可空的 `WorldFrame World`，提供身体与接影面、相机、动态面、预告体积、投射物、机关、预留、`AimSolution`、交互、目标与反馈状态。旧版 ActorView.Y 仍为屏幕脚点 |
| `EventContracts.cs` | `EntityRef` 以房次、类型、ID 三元组区分同号实例。`SimEvent` 增加 RoomInstance、SubjectKind、TargetKind。新旧事件共用一条按局递增的 Seq |

世界坐标按 1/256 逻辑像素存储，X 向右、Z 向近、Y 向上。屏幕投影先将世界量除以 256，再按 `X-cameraX` 与 `306+Z-Y+cameraLift` 计算。支撑面与接影面独立，0 表示没有对应面。空间区间半开，封边和有向接触按方案处理。步进频率 60 Hz，单显示帧最多 5 tick。只有 SliceSession 管理正式时钟。数组只读有效 Count，借用期止于下一步。

旧版音效回归枚举全部 18 个 `SimEventKind`。新增值使用 **`Round2Events` 中类型为 `SimEventKind` 的常量**，能直接用于 `switch (e.Kind)`。V3 JSON 样例使用数值，不能依靠旧枚举的 `Enum.IsDefined` 或名称反射筛掉它们。C 为激活 ID，无值用 0。

| 新编号 | A | B | Value |
|---|---|---|---|
| 18 Landed | 角色 | 面 | 落地速度 |
| 19 MechanismChanged | 机关 | 阶段 | 剩余 tick |
| 20 ObjectiveAdvanced | 目标 | 目标物 | 已完成数 |
| 21 ObjectiveDone | 目标 | 种类 | 已完成数 |
| 22 DefenseSpent | 角色 | 护具位 | 吸收量 |
| 23 PrecisionHit | 角色 | 被击实体 | 额外伤害 |

## 六组基准样例

[Round2Checks.cs](../contracts/Round2Checks.cs) 对下列样例执行类型、数值、边界和跨包核对。它们是供各模块接入的预期结果，未执行 V3 实战。旧六个 fixture 未改写。

| 样例 | 关键断言 |
|---|---|
| [input-jump-slide.json](../contracts/fixtures/v3/input-jump-slide.json) | 6 个 15 槽包，短按、续按、背退指向、滑沿、同按开火与回中 |
| [platforms.json](../contracts/fixtures/v3/platforms.json) | 同 XZ 的地面、36 高平台与空中角色，脚点 306/270/256，影子 306/270/270。只用于几何，SafeRoute 为空，不能用作关卡可达证明 |
| [locked-geometry.json](../contracts/fixtures/v3/locked-geometry.json) | 13 个枪线和滚木边界，另有 290→310 的飞箭及 297 挡板样例 |
| [mechanism-chain.json](../contracts/fixtures/v3/mechanism-chain.json) | 两次激活、四次投递，33 tick 引信和下一 tick 传播，同因果、同归属、同号异类 |
| [live-exit.json](../contracts/fixtures/v3/live-exit.json) | 2 名活敌、1 次击杀，完成时撤销预留，保留 RoomCleared/ExitReady，门上方不可用，需要新确认 |
| [hud-zh.json](../contracts/fixtures/v3/hud-zh.json) | 4 个 32 槽中文样例与低频 JSON。61 tick 显示 2 秒，出门交互 ID 为 5，同序号不重放完成脉冲 |

## 字体、元文件与候选音频

同源字体 `assets/font/lxgw-neo-zhisong.ttf` 共 1,335,240 字节，SHA-256 为 `673d524237a9f1dbb5d33102f57a3f32614a3b864f957d9dddf97898af8e2615`。Unity Config 下的 TTF 和对应 OFL 与源文件逐字节相同。Watch.unity 与 NativeScene.Rebuild 绑定 `WatchPlayer.hudFont`，原生校验要求动态字体及关键字形。WebGL 构建回调只在临时构建场景清除该引用，网页直接加载 TTF，实际包体仍需真构建核实。M8 的 IMGUI 样式需显式使用该字体并复验首帧。缺字「燧」「阱」对应的可见词统一写作 **「烽火台」「机关区」**。

新增 7 份 `.meta`，以下路径相对 `Unity/Assets/`。原有 92 份保持原字节。

| 对应资源 | GUID |
|---|---|
| `Core/Contracts/EntryContracts.cs` | `965ea148b745499c89b7aff83d6b536e` |
| `Core/Contracts/SpatialContracts.cs` | `2d3d558a7c3e4fba9b8d586fdc6727d2` |
| `Core/Contracts/RoomContracts.cs` | `fc0f83b855304f43b15b51fd710a799b` |
| `Core/Contracts/EncounterContracts.cs` | `61800afdeccc4566aac5488da317e0d8` |
| `Core/Contracts/WorldContracts.cs` | `ed46ad8ddc734c2e9f2ae367358b20e6` |
| `Config/lxgw-neo-zhisong.ttf` | `fa29873db0044209832d24dcfd894dc8` |
| `Config/OFL-LXGW-NeoZhiSong.txt` | `557c69ae5122498aa65ec1c15a9de44f` |

已批准的六项均在 `assets/audio/` 下核实存在。按本线程边界，留待 M7、M8 与 M0 集成，当前音库仍为 9 个短音效和 1 首 siege。

| 源文件 | 后续核验 |
|---|---|
| `combat/afterimage_whoosh.ogg` | 动作起始和重试去重 |
| `combat/shot_enemy.ogg` | 区分敌我开枪 |
| `ui/talent_pick.ogg` | 选牌反馈 |
| `ui/menu_confirm.ogg` | 菜单确认 |
| `bgm/street_alley_tension.ogg` | 源目录为 BGM，核对场景、循环和静音恢复 |
| `bgm/layer_combat_pulse.ogg` | 源目录为 BGM，核对叠层、增益和退场 |

M7 与 M8 先确认触发和混音约束。M0 同批核对导入参数、GUID、SoundBank、NativeScene、web.py 与音频清单，未绑定的候选不能作为正式播放证据。

## Wave 1 / Wave 2 接入约束

| 负责人 | 接入点 |
|---|---|
| M1 | 在 `Core/Spatial/**` 实现纯查询，复用 MotionSpec 和同一碰撞快照。不要另建时钟、重复投影或在查询中发事件 |
| M2 | 补 Revision 3 校验、深拷贝、作者资产与可达证据。旧编译器只复制旧字段。沿用流号 1/2/3，导演 4、机关 5。新攻击定义从 100 起，Boss 4–8 保留。显式映射敌种与角色 |
| M3 | 每房新建机关状态，步首提交到期命令，再发布碰撞快照。新连锁最早下步生效，按激活与目标去重，保留发起者 |
| M4 | 独占战斗 tick、集合、预约、结算和 Seq。调用 M1/M3/M5 读取有界结果。死亡优先于完成与授印，整帧消费后才清事件 |
| M5 | 独占目标、关键席、预留和过房。活敌数只统计，目标完成取消危险与普通预留，保留通路，开门和出门分开 |
| M6 | 一次采样，沿与按住分开，不吞同 tick 跳滑和开火。负责 V3 解码、jslib 边界、失焦回中与混版暂停。不能把 V3 包送给 V2 解码器 |
| M7 | 使用发布的体积、影子和命中点，按局与 Seq 去重。当前独立音画测试只复制 FrameContracts 和 EventContracts，接 V3 时须纳入全部 Contracts |
| M8 | 唯一 HUD 发送者，简中优先、同源字体、词表及交互同步。按局次与反馈 Seq 去重，重连先同步状态并重发 meta，不补播旧脉冲 |

所有新 Unity 文件和目录的 `.meta` 清单交给 M0 统一维护。各模块独立使用 scratch。门禁 B 接动作，C 接第 1 和第 6 房，D 扩展并实跑 12 房，E 做完整验收。届时 M0 同批调整入口保护、规则资产、宿主和断言。现阶段禁止仅切换 Revision 或只改网页版本。

## 验证与复现

本机 macOS，.NET SDK 10.0.405 / C# 9、Python 3.14.7、Node 24.20.0、Chromium 161.0.8219.4。已有工具链使用下列环境，源码目录不写入编译产物。其他机器可使用各自的 SDK、PyYAML 与 Playwright。

```sh
export S="$HOME/.build/westward-watch/unity-native-refactor"
export Q="$HOME/.build/lone-blade/gf-round2-m0"
export BUILD_SCRATCH_ROOT="$Q" DOTNET_ROOT="$S/dotnet" PATH="$S/dotnet:$PATH"
export DOTNET_CLI_HOME="$Q" NUGET_PACKAGES="$Q/packages" DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1
export PYTHONPATH="$S/lib" PYTHONDONTWRITEBYTECODE=1 NODE_PATH="$S/node_modules" PLAYWRIGHT_BROWSERS_PATH="$S/browsers"
mkdir -p "$Q"
df -h "$Q"
python3 tests/contracts/verify.py
python3 tests/contracts/verify.py --with-consumers
node tests/integration/boot-versions.cjs
python3 tools/unity-web/check-native.py
python3 tools/unity-web/web.py stage
python3 tools/unity-web/web.py test
python3 tools/unity-web/web.py browser
```

M1 可加 `--spatial-tests <含唯一 Main 的测试目录>`，参数为 V3 样例目录。入口递归编译 Contracts 和 Spatial，并在 scratch 放嵌套探针。已实际用独立桩测试目录及 `--with-consumers` 分别跑通 Content、Sim。当前 M1 实现文件为 0。原 `tests/core-sim/verify.py` 和 `tests/content/ContentTests.csproj` 仍由 M4/M2 维护，接入时要同步其源列表。

| 实跑项目 | 结果 |
|---|---|
| 契约、版本与 stage | 旧版 20 条输入、枪线、6 事件、9 HUD、规则与种子通过。V3 六组样例及 6 类事件通过。Node 32 个宿主用例无试读。隔离 stage 验证 V1/V2/V3 写入及错误配置拒绝 |
| 原生及配置 | 99 个 GUID、11 份 YAML、101 处引用、78 帧、9 图通过。隔离反读四份旧规则资产与默认编译结果一致。用已有 Unity 引用程序集编译 UNITY_EDITOR、UNITY_WEBGL、UNITY_STANDALONE，各 0 警告、0 错误，分别运行 `tests/ui/ViewportChecks.cs`，每档 448 个投影点、卡片点击及黑边拒绝通过 |
| `python3 tests/core-sim/verify.py` | 25 项通过。旧版 1,000 个种子在 30/60/120 Hz 各 2,169,794 tick，结果一致 |
| `dotnet run --project tests/content/ContentTests.csproj -- tests/contracts/fixtures/rules-min.json` | 38 项非法规则与深复制通过。旧版三档共 36,000 房次脚本校验，0 次回退 |
| `web.py test` 与 `browser` | V1 24 击杀、84 HP，两房 10 击杀。旧战役种子 20261222/23/24 各通关 12 房，依次 17,190/18,298/19,430 tick，105/114/114 击杀，每局 11 次选牌与过门治疗、1 次换相、5 印，与修改前一致。Chromium 用模拟加载器与堆连接实际 .NET 核心，鼠标、触屏、模拟手柄及存档刷新通过 |
| `dotnet run --project tests/input/InputTests.csproj`、`node tests/input/browser-input.test.cjs`、`node tests/content/profile-fixture.cjs`、`node tests/content/profile-browser.cjs` | 输入 FIFO、回中、V2 堆边界、UTF-8、失焦、重连、旧存档、损坏数据、拒写和重复授印通过 |
| `python3 tests/ui/font-coverage.py`、`node tests/ui/ui-fixture.cjs` | Web 400 个非 ASCII 字符无缺字，鼠标和触屏各 16 视口通过。原生静态检查共 493 个不同字符映射到非零字形。Chromium 实测 50 个 V3 样例字符均来自内置字体 |
| `python3 tools/audit-assets.py`、`python3 tools/audit-audio.py`、`python3 tests/view-audio/verify.py`、`python3 tools/verify-map-surfaces.py` | 全通过。历史脚本静态图集引用计数为 0。音频 247 份，标准库检查 26 处引用无缺失，另有 221 份未被原静态扫描直接命中的警告。独立核对原生 10 个音频与绑定、18 种事件。历史 GLB 共 70 个采样点通过 |
| 语法与范围 | 逐文件 `node --check` 覆盖 4 个 Web JS、7 个 CJS 和 Watch.jslib。Python 语法、旧 GUID、路径清单、文本空白、冲突标记与凭据特征检查通过 |

**未测项**。实际调用 `python3 tools/unity-web/web.py build`，本机缺获许可的 Unity 6000.7.1f1 和 Web Build Support，未产生 WASM。Editor 导入、Validate/Rebuild、Play 首帧、字体包体、IL2CPP、真实 WebGL smoke、实体设备及试玩均未验收。没有运行需要 Git 元数据的仓库脚本，没有触发 CI。日志在 `$Q/logs/final-*.log`。

**回退**。保持旧开关和旧资产成组。若需要撤销 M0，从 `cs:37` 到本次变更的路径清单逐项审查后做配套逆向变更，保留后续模块工作。字体、引用、导入器和元文件一起处理。复跑契约、场景、旧战役与浏览器测试，勿重置共享工作区。
