# 孤锋出关 · Wave 3 M0-INT 串行集成与门禁 E

**2026-12-24，Plastic `/main/gf-round2`，父版本 `cs:49`，集成版本 `cs:50`。** 此次仅在该分支签入。未合入 `/main`，未同步 GitHub，未发布。

**结论**　V3 已成为默认入口。可在本机运行的契约、内容、模拟、输入、表现、静态资源、引用程序集和 Chromium 联调均已通过。**门禁 E 仍待真实引擎验收**。本机实际有 Unity 6000.7.1f1 和 Web Build Support，Editor 在授权检查时退出 198，未生成 WASM。真实构建、设备、性能和盲测未签收。

## 集成范围

核对 [M0](M0_HANDOFF.md)、[M1/M3](../mechanisms/README.md)、[M6](../input/M6_HANDOFF.md)、[M2](../content/M2_HANDOFF.md)、[M4/M5](../core-sim/M4M5_HANDOFF.md)、[M7/M8](../presentation/M7M8_HANDOFF.md) 及 [Round 2 计划第 12 节](../../docs/gufeng-plans/GUFENG_ROUND2_PLAN.md)。基线依次包含 cs:38、41、43、45、47、49。

- [WatchPlayer](../../Unity/Assets/WatchPlayer.cs) 按场景和规则选择一次入口。场景已有 `useLegacy=0`、四书引用和中文字体绑定，无须重写场景。GameRules 设 Revision 3，RoomBook 补 12 个布局、14 个区块和安全路线，EnemyBook 补 6 组移动能力、10 个攻击体积。RewardBook 与本次默认表逐字节一致。三份变更资产由同一份 `CreateRound2()` 数据经四个包装器的 `Load` 导出，保留原 GUID。已反读四份 staged YAML，比对全部序列化字段、DTO 和编译结果。此处尚缺 Unity 自行保存、重开后的验证。
- [SliceRules](../../Unity/Assets/SliceRules.cs) 提供同源 V3 默认值。[CampaignRun](../../Unity/Assets/CampaignRun.cs) 只为 V3 传入 Round2Setup，接通地图、路线证明、增援、威胁预算、补给、独立导演随机流、实际武器与单局奖励。V1、两房样例和 V2 战役保留显式回归入口。按 M2 的兼容约定，旧的无参 `CampaignRules.Create()` 和 `LoadDefaults()` 仍提供 V2。Editor 重建对新资产使用 V3，已有手调数据保持原状。
- [SliceSession](../../Unity/Assets/SliceSession.cs) 独占 60 Hz 时钟，每显示帧采样一次，最多补 5 步。中断、暂停、选牌和恢复会处理队列与回中。每步读取当下的出门资格。Sim 依序处理机关、空间移动、AI 与预约、伤害、目标和导演。目标完成与主动出门分开，允许敌人存活。按序消费整批事件，结算包括胜利事件之后的 3 印，最后清事件。沿用 `gufeng.profile.v1`，无存档迁移。
- 场景停用旧 HUD，复用一个 `Round2Hud` 和一个 `WatchHudV2.PresentV3` 发送端。每局重置画面和声音，消费同一份 World、Blueprint 和事件。低频元数据随局次、档案、设置和选牌变化更新。修复低突进、抛弹、滚木、飞箭、落砖、失足跌落沿用旧死因的问题，保留旧数值，补齐中英词表与致死回归。
- [Web 入口](../../Web/index.html) 和 [启动器](../../Web/boot.js) 同为 V3，15 个输入槽、32 个 HUD 槽。构建时从 staged 场景和规则成组写入。混版拒绝加载或暂停，重连回中并重发元数据。V1 10/7 经旧页显式适配，V2 13/20 用独立测试页。V3 测试不拦截改写页面版本。
- [Web 工具](../../tools/unity-web/web.py) 覆盖分文件实现的 PixelPainter、CueRouter、BrowserHost、HUD 与规则资产。共享输入桥测试替身和公开输入脚本只编进 scratch 的测试工程。真实 [smoke](../../tools/unity-web/smoke.cjs) 和浏览器夹具共用[前两房操作](../../tools/unity-web/first-rooms.cjs)，按目标状态、交互 ID、房号和中文文案断言。真实 smoke 不替换加载器。操作说明见 [Unity 指南](../../Unity/README.md)。

## 运行环境和证据

本机 macOS 26.7.4 x86_64，Python 3.14.7、PyYAML 6.0.5、.NET SDK 10.0.405、C# 9、Node 24.20.0、Chromium 161.0.8219.4。工作区为 `/Users/lvziw/dev/lone-blade`，无 Git 元数据。使用本机 APFS scratch，首次检查可用 113 GiB，终验时可用 95 GiB，任务目录约 241 MiB。保留快照、日志、回放、构建副本和截图用于复核。没有 CI、PR 或 Git worktree，CI 用量 0 分钟。本机无 `wt` 命令。

以下为本机路径，其他机器可使用各自的安装位置。在仓库根目录执行表内命令。日志键 `name` 对应 `$S/logs/final-name.log`，含命令、输出、耗时和退出码。辅助脚本只在本机 scratch 留存。

```sh
export S="$HOME/.build/lone-blade/m0-int"
export T="$HOME/.build/westward-watch/unity-native-refactor"
export BUILD_SCRATCH_ROOT="$S" DOTNET_ROOT="$T/dotnet" PATH="$T/dotnet:$PATH"
export DOTNET_CLI_HOME="$S" NUGET_PACKAGES="$S/packages" DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1
export PYTHONPATH="$T/lib" PYTHONDONTWRITEBYTECODE=1 NODE_PATH="$T/node_modules" PLAYWRIGHT_BROWSERS_PATH="$T/browsers"
export UR="/Applications/Unity/Hub/Editor/6000.7.1f1/Unity.app/Contents/Resources"
export UNITY_REFS="$UR/Scripting/Managed/UnityEngine"
export UNITY_INPUT_DLL="$UR/PackageManager/ProjectTemplates/libcache/com.unity.template.2d-cross-platform-8.0.4/ScriptAssemblies/Unity.InputSystem.dll"
mkdir -p "$S"
df -h "$S"
```

候选清单 `$S/candidate.sha256` 含 Unity 的 Assets、Packages、ProjectSettings 共 255 个文件和 Web 7 个文件。按相对路径排序，每行是小写 SHA-256、两个空格、路径、LF。清单 SHA-256 为 `f19653476393a96de1d79add40403324a95649b53075923bcc9734686284ce4c`。stage、test、browser、build 四份工程输入逐字节相同。浏览器 V3 页仅替换加载器所需的四项测试文件名。

## 本机命令与结果

下表均退出 0。多次运行只记最终候选数据，同一批种子不重复计数。两项受限命令在末节单列。

| 日志键 | 实跑命令 | 实测结果 |
|---|---|---|
| contracts | `python3 tests/contracts/verify.py` | 冻结的 20 步输入、枪线、6 事件、9 HUD、规则及种子通过。三版槽位、V3 六组样例、六种新增事件通过 |
| consumers | `python3 tests/contracts/verify.py --spatial-tests tests/spatial --with-consumers` | 递归编译 Spatial、Content、Sim 及嵌套探针。M1 共 170 项，1,000 种子各 120 步逆序地面回放一致 |
| mechanisms | `python3 tests/mechanisms/verify.py` | M3 共 1,587 项、14 类型，连锁归属、安全与生命周期通过。60,000 步预热后托管分配 0 |
| native | `python3 tools/unity-web/check-native.py` | 136 GUID、11 YAML、101 处引用，9 图、78 帧。配置、音库、动态字体、输入后端、版本标志通过。原生与网页合并扫描 569 个字符无缺失 |
| font | `python3 tests/ui/font-coverage.py` | 13 文件、585 个字符，缺字 0，禁用字 U+71E7 / U+9631 命中 0 |
| assets | `python3 tools/audit-assets.py` | 网页 473 个非 ASCII 字符无缺失。旧版扫描的资产引用及图集帧计数均为 0，Unity 资源证据另见 native 与 presentation |
| audio | `python3 tools/audit-audio.py` | 247 份 OGG，26 处静态引用无缺失。保留 221 份未直接命中的历史扫描警告，使用标准库模式 |
| map | `python3 tools/verify-map-surfaces.py` | 旧 GLB 八张地图共 70 个表面采样点通过 |
| view-audio | `python3 tests/view-audio/verify.py` | 9 张 PNG、78 帧、10 份旧音频、18 个原事件、1/2/5 步批次和重试通过 |
| input | `dotnet run --project tests/input/InputTests.csproj` | V1/V3 各 6 个输入样例、20 帧冻结输入、FIFO、设备归属、同帧意图、释放、失焦及重连通过 |
| in-browser-base、in-browser | `node tests/input/browser-input.test.cjs` 和 `node tests/input/browser-input.test.cjs --with-core` | DOM、堆、UTF-8、异常恢复、键鼠、模拟手柄与多触点通过。扩展路径到 .NET 闩锁和 M1，短跳、长跳、开火、触摸滑铲通过 |
| in-bridge | `node tests/input/bridge.test.cjs` | 三版堆、黄金包、错配与错误处理共 85 / 116 / 128 项 |
| boot | `node tests/integration/boot-versions.cjs` | 36 组握手，不试读输入判版 |
| content-default、content | `dotnet run --project tests/content/ContentTests.csproj -- tests/contracts/fixtures/rules-min.json` 和 `dotnet run -c Release --project tests/content/ContentTests.csproj -- tests/contracts/fixtures/rules-min.json` | 两种编译均通过。V2/V3 四书往返、深复制、旧 38 组与新 36 组非法规则、不可达反例通过。覆盖数据见下节 |
| profile、profile-browser | `node tests/content/profile-fixture.cjs` 和 `node tests/content/profile-browser.cjs` | 旧档、损坏、新版、拒写、跨页过期、重复发奖、设置、购买、真实 localStorage 刷新及原值保护通过 |
| core-sim | `python3 tests/core-sim/verify.py` | 42 条 PASS。空间命中、机关、AI、关键席恢复、目标、主动出门、Boss、同帧死亡、重试与回放通过 |
| presentation | `python3 tests/presentation/verify.py --unity-refs --captures` | 引用编译、ViewportChecks、音画、UI 和截图均通过。子命令与细节见下节 |
| split | `python3 "$S/split.py"` | 另用 Roslyn 和 Unity 自带 .NET Standard 2.1 引用分程序集编译，75 个运行时代码文件，Editor 另编 2 个编辑器文件，警告视作错误，零诊断 |
| stage | `python3 tools/unity-web/web.py stage` | 成功生成 `$S/lone-blade/unity-web/stage-afrfw7vc/Unity`，保留资源与 GUID |
| test | `python3 tools/unity-web/web.py test` | 四份 YAML 与 V3 默认 DTO、编译结果一致。V1、两房、V2 和 V3 完整回归通过 |
| browser | `python3 tools/unity-web/web.py browser` | Chromium 回环 HTTP，真实页面、脚本、jslib、.NET 核心，测试加载器、替代堆、仿真触摸和手柄。三类操作通过，21 笔档案逐笔读回及刷新一致 |
| stage-evidence | `python3 "$S/check-stage.py"` | 136 份 .meta 相对 cs:49 零字节变化，候选与四副本一致。V1/V2/V3 版本写入和 7 种非法配置拒绝通过，Web 和 Unity 源码、规则及场景禁用字为零 |
| syntax | `python3 "$S/syntax.py"` | `node --check` 逐查 4 JS、12 CJS 及标准输入的 Watch.jslib，Python `compile()` 检查 12 文件 |

## 战役与跨模块证据

**地图与模拟分开核算。** M2 每档 1,000 种子 × 12 房，合计 36,000 房、20,797,899 路线 tick、246 种变体。正常回退 0，另有 36 例连续拒绝 8 次候选后的保底路线通过。旧版另测 36,000 房次。CoreSim 独立执行 V3 代表房 1,000 × 240 步，在 30/60/120 Hz 下摘要均为 `414793F81D0F3036`。压力与轮换各 36,000 步，压力段两半托管分配为 0/0 字节。旧版三种显示速率各 2,169,794 步，1,000 种子均通过。

**由 SliceSession 战役入口通关。** [CampaignChecks](CampaignChecks.cs) 用空档起步，通过 15 槽解码和 SliceSession.Display 操作，不写入模拟状态。每局核对 12 次完成目标、12 次开门与主动出门、11 次选牌、11 次治疗、1 次换相、3 笔授印共 5 印，驱动画面和音频路由后清事件。活敌列统计完成目标时仍有敌人的房数。

| 难度与武器 | 种子 | 最终 tick | 击杀 | 反击 | 活敌 | 结余 |
|---|---|---:|---:|---:|---:|---:|
| 初更 · 火铳 | 20261222 | 12,178 | 28 | 8 | 10 | 5 |
| 二更 · 火铳 | 20261223 | 12,157 | 28 | 7 | 10 | 10 |
| 三更 · 火铳 | 20261224 | 12,188 | 28 | 7 | 11 | 15 |
| 三更 · 短铳 | 20261225 | 10,602 | 28 | 9 | 10 | 10 |

三次购买消耗 10 印。网页从 [Watch.jslib](../../Unity/Assets/Plugins/WebGL/Watch.jslib) 回读 21 笔 C# 实跑存档，涵盖四次通关、三次购买、换武器、一次失败，刷新后最远 12 房、三更、短铳、10 印。新开局在未再次落盘时刷新，仍以最近一次存盘为准。独立 CoreSim 解锁配置四局另得 12,165 / 12,243 / 12,192 / 11,939 tick。旧 V2 三档为 17,190 / 18,298 / 19,430 tick、105 / 114 / 114 击杀。两房样例 10 击杀，V1 为 24 击杀、剩 84 体力。

[SliceChecks](SliceChecks.cs) 另在 30/60/120 Hz 下同输入跑 240 tick。每两步比较身体、面、机关、投射物、预约、威胁、目标和事件顺序，均一致。补步上限、失焦冻结、回中、死亡重试及反馈清零通过。首次联调时 `web.py test` 在种子 20261226 第 1 房 tick 6006 等不到死亡，见 `$S/logs/web1.log`。起点处于安全位置，改为落地后用真实滑铲进入灯前受击区，并断言滑铲冷却和交互目标，随后失败与重试通过。未改变起点保护。

**浏览器覆盖**　键鼠、触摸、模拟手柄分别操作点灯、跳沟、毁锁、暂停、两次选牌、第三房死亡、重试和刷新。第六房用公开输入先走完 1–5 房，从第六房 tick 0 交给各输入设备，毁两车、越沟、登台、出门、选牌进入第七房。V1/V2 另验旧版入口、装备、难度与读档。测试输出在 `$S/lone-blade/unity-web/test-ynzbohys/`，包括 `ledger.jsonl` 和 `round2-*.png`。

## 编译、表现与资源

引用来自已安装的 Unity 6000.7.1f1 及随附模板的 Unity.InputSystem.dll，工程声明 Input System 6.7.0。`tests/presentation/verify.py` 对临时项目运行 `dotnet build <Game.csproj> --nologo -v:q` 及 `dotnet <Game.dll>`，定义 ENABLE_INPUT_SYSTEM 和各自目标，启用警告视作错误。

| 目标 | 含测试源文件数 | 警告 | 错误 | ViewportChecks |
|---|---:|---:|---:|---|
| UNITY_EDITOR | 78 | 0 | 0 | 448 投影点、卡片命中、缩放和黑边拒绝通过 |
| UNITY_WEBGL | 76 | 0 | 0 | 同上 |
| UNITY_STANDALONE | 76 | 0 | 0 | 同上 |

`presentation` 日志还包含以下实际子命令。临时 `HUD_TRACE` 由验证脚本设置。

| 命令 | 结果 |
|---|---|
| `node --check Web/hud.js`、`python3 tests/ui/words.py`、`python3 tests/ui/font-coverage.py` | 语法通过，中英 130 项同步，585 字符无缺失 |
| `python3 tests/presentation/audio/verify.py` | 六项资源、绑定、漏文件报错、静音、暂停、增益和循环通过。1/2/5 步批次各 615 次调用，其中玩家 328、敌方 13、预警 71、选牌 11。预热后 36,000 步分配 0 |
| `python3 tests/presentation/view/verify.py --captures`、`node tests/presentation/view/contact-sheet.cjs` | 12 房 12,176 帧，峰值 316 层。阴影、弹体、落点、取消、桥与机关通过。压力 36,000 帧两半分配 0/0 字节，25 张图集预览 |
| `python3 tests/presentation/hud/verify.py` | 288 个字号宽度样例、字体首帧探针、伤害、吸收、重试、断线与混版拒绝通过。36,000 次稳定 HUD 构建零分配 |
| `node tests/ui/ui-fixture.cjs` | V2 鼠标、触摸各 16 个视口，9 组包、13 个奖励、12 房，Chromium 492 个非 ASCII 字符无字体回退 |
| `WATCH_COMPOSITE=1 node tests/ui/round2.cjs` | V3 中英 × 触摸或键鼠加模拟手柄 × 28 视口，含 320×568、安全区和恢复。454 条真实 C# 样本通过 JS 桥，20 张同帧 HUD 合成图 |

复核 `$S/frames/sheet.png`、`$S/screens/v3-*.png` 中点灯、粮车、换相、选牌与通关。图来自 Chromium 按绘制指令合成，音频验证记录调用，分配数据仅限对应 .NET 测试循环。字体文件与 OFL 在网页和 Unity 侧同源，TTF SHA-256 为 `673d524237a9f1dbb5d33102f57a3f32614a3b864f957d9dddf97898af8e2615`。Chromium 另对 50 个 V3 样例字符实测均使用 LXGW Neo ZhiSong。

**Wave 2 音频**　原 SoundBank 的 9 个短音与 siege 保留。新增组按文件名从 `Unity/Assets/Runtime/Audio/Resources/Wave2/` 读取，不重复加入 SoundBank。以下六份与 `assets/audio/` 下来源逐字节一致，合计 1,539,203 字节，均为 48 kHz 双声道 Vorbis。导入参数和 [Web 署名](../../Web/credits.html) 经检查，原作为「局外人（OUTSIDER）」团队《向西守望》，CC BY 4.0，已列来源和触发、音量、循环方式调整。

| 源文件 | 用途 |
|---|---|
| `combat/afterimage_whoosh.ogg` | 滑铲 |
| `combat/shot_enemy.ogg` | 敌方开火 |
| `ui/talent_pick.ogg` | 选牌 |
| `ui/menu_confirm.ogg` | 菜单确认 |
| `bgm/street_alley_tension.ogg` | 街巷循环 |
| `bgm/layer_combat_pulse.ogg` | 战斗压力叠层 |

## 外部阻塞与验收顺序

| 日志键 | 实跑命令 | 结果 |
|---|---|---|
| build | `python3 tools/unity-web/web.py build` | **受阻**。本机 Hub 下存在 6000.7.1f1 Editor 和同级 `PlaybackEngines/WebGLSupport`。第一次及改进 macOS 路径识别和报错后的终验均在导入前报 `No valid Unity Editor license found`。Editor 退出 198，最终包装脚本退出 1。终验日志在 `$S/lone-blade/unity-web/build-0154hwsu/editor.log` |
| smoke | `python3 tools/unity-web/web.py smoke` | **前置检查失败**。退出 1，`No completed build. Run web.py build first.`。本次独立 scratch 没有 last-build.txt，未借用旧包，未执行真实 WASM 操作 |

1. **E 引擎**　在已许可、已授权的独立验收副本重新 stage。按计划另验 Windows Unity，检查包导入与 Console、单一 HUD、动态字体首帧、四书、图集、排序与音库。运行 Validate Native Scene，在可丢弃副本 Rebuild、保存、重开、再 Validate，比较字段与 GUID。Play 覆盖首跳、穿台、同屏双层、桥面、预告、反击、换相、暂停和十次重试，分辨率 1280×720、1600×720、720×1280。
2. **W 真 WebGL**　同一候选重跑 build 和 smoke，核实 IL2CPP、WASM MIME、字体包体与加载、首手势解锁声音、控制台、刷新读档。确认真实时钟下的跳跃和按键时序，再手动走完 12 房。现有浏览器夹具不能验证实际 GPU、音频输出和加载器时序。
3. **D 设备**　桌面键鼠、实体手柄、iPad Safari、Android Chrome 分列测试。检查横竖屏、安全区、触点取消、背退射击、拔插、滚屏、切后台与按键延迟。
4. **性能与试玩**　第 6、11、12 房预热后各采至少 60 秒，记录 P50/P95、补步丢时、分配、层数、弹体、预告峰值，核验桌面 60 / 手机 30 fps。三人首次无讲解，至少两人在前三次尝试中主动纵向躲线、跳过低招并打出金反击，能解释上檐和保留活敌出门。

## 范围复核与回退

开工 `cm status . --all` 为 `/main/gf-round2` 的 `cs:49` 干净头版本。签入前用 `cm status --all`、`cm status . --all --short` 及 `python3 "$S/check-candidate.py"` 对照快照和明确路径清单，37 个修改、4 个新增、0 个删除。逐文件执行 `git diff --no-index --check`，并检查链接、冲突标记、凭据特征和禁入产物。原 Git 比赛版的 `tools/check-repo.py` 依赖 Git 元数据，未运行。只对清单中的文件签入。可用 `cm diff cs:49 cs:50 --repositorypaths --format="{status} {path}"` 复核，再用 `cm status --all` 检查工作区。

回退时审查上述差异，以新的逆向变更整组恢复 cs:49 的入口、三份规则资产、桥版本、表现、工具和测试，不覆盖后续改动。保留既有存档、授权文件、字体、音频及 GUID。重跑 V1、V2、资产和加载器混版检查。本次未部署。
