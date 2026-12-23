# 《孤锋出关》Phase 0 · M0 INT 交接

**Contract v0 已冻结，Wave 1 可从 `cs:11` 开始独立开发。**

| 项目 | 结果 |
|---|---|
| Plastic 仓库与工作区 | `westward-watch` · `~/dev/westward-watch` |
| 分支 | `/main/gf-m0-contracts` |
| 父基线 | `/main` 的 `cs:10` |
| `<contract-cs>` | **`cs:11`** |
| 签入 | `/usr/local/bin/cm add` 后执行 `/usr/local/bin/cm checkin --all` |
| 复核 | `cm status` 为本分支 `cs:11 - head`，机器可读状态 0 项。用 `cm log cs:11` 核对 59 个路径，与签入前清单完全相同 |
| 边界 | 未合入 `/main`，未创建 Wave 1 分支，未发布、部署或访问远端 GPU 设备。无需 Git PR 或 worktree 清理 |

## 结果与兼容性

- 旧版 Core、场景、Prefab、Config、组合根和 WebGL 插件保持原样。8 个脚本及 8 个元文件沿用已有移动。布局、提示和 HUD 按计划 §2 拆到 `Web/hud.js`，输入仍在 `Web/watch.js`，`Web/index.html` 依次加载 profile、HUD、输入与启动脚本。M2 的 profile 空壳无存储行为。旧 `window.watch.read/hud` 保持 10 个浮点数和 7 个整数。V2 桥留给集成切换。
- 五份契约均属于 `Westward.Contracts`。无 UnityEngine、资源字符串、墙钟或存储依赖。`WatchReadV2` 定义 13 个槽位及 Count、Version。`HudModel.Clear()` 原地复位 Slots，Ver 为 2，Selection 为 -1，其余为 0，保留低频元数据。
- §3.5 原稿的两个 readonly struct 含可写字段，会触发 CS8340。为保留 readonly struct、字段名和类型，`StatBlock` 与 `HealRule` 的字段也加了 readonly 并提供同序构造函数。`CompiledRules(GameRules snapshot)` 初始化只读属性。M2 的 Compile 要先做校验和深复制，再移交独立快照。数组内容仍可写，消费者须遵守只读约定。测试展示了如何为两个只读结构体从 JSON 显式构造值。
- 六份 JSON 是可独立使用的样例。枚举使用名称，HUD 和输入线序使用数值。事件是房间 4 首次授印的独立示例，锁定帧是房间 2 的画面。不能将两个样例拼成同一场完整回放。
- 输入表依 Tick 顺序逐条读取。Overlay 的进入和退出对应边界清理，RollRemaining 表示本次输入前报告的剩余 tick。末 6 tick 的按下沿被锁存，退出时只置一次 RollExitBuffered。帧样例按 §3 注释顺序用 bit1 表示 CounterArmed、Stage 0 表示 Windup、Flags 3 表示 Counterable 与 Danger。
- 最小规则仅覆盖 2 房、G/A、3 张牌，Boss 为空。它服务于模块测试，完整战役仍须校验 3 区 12 房。样例中 Packets 按敌人 ID 平铺，固定种子文件另列分组。种子 `20261222`、revision 1、首房 G → A → G+A、总 HP 140、第 30 tick 锁定、第 96 tick 结算，首轮牌 ID 为 2、5、4。未实现 M1/M2 的生产随机流或回放。

## 验证与复现

在工作区根目录运行。SDK、PyYAML、Playwright 和 Chromium 复用本机已有的隔离工具。临时项目与测试副本均在本机 scratch。

```sh
export BUILD_SCRATCH_ROOT="$HOME/.build/westward-watch/m0-contracts"
D="$HOME/.build/westward-watch/unity-native-refactor"
export DOTNET_ROOT="$D/dotnet" PATH="$D/dotnet:$PATH"
export DOTNET_CLI_HOME="$BUILD_SCRATCH_ROOT" NUGET_PACKAGES="$BUILD_SCRATCH_ROOT/packages"
export DOTNET_CLI_TELEMETRY_OPTOUT=1 PYTHONDONTWRITEBYTECODE=1
export PYTHONPATH="$D/lib" NODE_PATH="$D/node_modules" PLAYWRIGHT_BROWSERS_PATH="$D/browsers"
python3 tests/contracts/verify.py
python3 tools/unity-web/check-native.py
python3 tools/audit-assets.py
python3 tools/unity-web/web.py test
python3 tools/unity-web/web.py browser
```

| 检查 | 结果 |
|---|---|
| 独立契约 | .NET SDK 10.0.405、C# 9、警告视为错误。临时项目只编译 5 份契约与 ContractTests.cs。20 步输入、枪手帧、6 个有序事件、9 组 HUD、规则与种子一致性全部通过 |
| Core 编译 | 将 `Unity/Assets/Core/*.cs` 两个文件及 `Contracts/*.cs` 五个文件复制到 scratch 的 `core/`，用 `dotnet build --configuration Release --nologo` 编译 net10.0，0 警告、0 错误 |
| Native / PyYAML 6.0.5 | 61 个唯一 GUID，7 份 YAML，91 处引用，8 张图集共 46 帧通过。未出现孤立 meta、丢失对象或错误脚本绑定 |
| 资产审计 | 通过，30 个非 ASCII 字形无缺字。旧 Lua 审计命中 0 个资源及 0 个图集帧，Unity 图集由 Native 检查覆盖 |
| Core 回归 | `web.py test` 通过，24 kills、84 life、46 atlas entries、胜负与重试通过 |
| 浏览器 | Node 语法检查通过。Chromium 161.0.8219.4 测试键鼠、多点触控与模拟手柄通过。使用真实 Core 和测试加载器 |
| 提交范围 | 29 个新增文件、12 个新增目录、16 个移动文件、2 个修改文件。严格路径清单、凭据特征扫描及逐文件空白检查通过。无 Library、Temp、Logs、UserSettings、Build、IDE 项目、缓存或本地配置 |
| Git 兼容性 | 此 Plastic 工作区没有 Git 元数据。`git diff --check` 与 `tools/check-repo.py` 尝试后无法运行，按计划 §4.4 不计作门禁。改用 `cm status`、`cm cat`、逐文件 `git diff --no-index --check` 及签入后清单复核 |

本机卷 256 GiB，可用 151 GiB。任务 scratch 约 15 MiB，保留原件对照、编译副本、测试副本、清单及日志供复查。独立测试的临时项目自动清理。未触发 CI，消耗 0 分钟。未运行 Unity Editor、Rebuild、真 WASM 构建、实机或实体手柄测试。

## Wave 1 接入

各模块分别从 **cs:11** 建独立工作区，按授权执行分支操作。契约、全部 meta 和序列化资产仍由 M0 维护。

| 模块 | 可直接使用的内容 | 下一项验证 |
|---|---|---|
| M1 SIM | Core/Sim、Frame、事件、输入、最小规则和首房种子 | 60 Hz 帧与事件 trace、脚底几何、反击时序 |
| M2 CONTENT | Core/Content、Runtime/Data、Web/profile.js、RulesContracts | 最小规则适配、生产校验、快照隔离和固定种子 |
| M3 UI | Runtime/UI、Web/hud.js、Web/index.html、9 组 HUD | 覆盖 7 个 phase、暂停叠层、三张牌和 Boss |
| M4 INPUT | Core/Input、Runtime/Input、Web/watch.js、13 槽输入样例 | FixtureInputSource、失焦、菜单、翻滚退出与输入优先序 |
| M5 VIEW/AUDIO | Runtime/View、Runtime/Audio、锁定帧和事件序列 | 姿态、预警、回铳音效与 P1 图集期望清单 |

M0 后续集成顺序为 M2 → M1 → M4 → M5 → M3。资产申请模板为「模块 / 源 CS / 目标路径 / 新增或移动 / 原 GUID 与引用 / 导入参数 / 许可 / 验证与回滚」。P1 atlas 期望顺序由 M5 提供。若需撤回本次签入，按计划从 cs:11 建逆向变更并重测，保留历史。

## 精确路径清单

所有路径相对工作区。下表每行同时列出脚本及其同名元文件。通过 `cm cat serverpath:/Unity/Assets/Runtime/<文件>#cs:10` 读取 16 份原件，全部与目标逐字节相同。Plastic 对 16 项均报告 100% 移动。

| 原路径 | 目标路径 | 保留的 GUID | YAML 绑定 |
|---|---|---|---|
| `Unity/Assets/Runtime/SoundBank.cs`、`Unity/Assets/Runtime/SoundBank.cs.meta` | `Unity/Assets/Runtime/Audio/SoundBank.cs`、`Unity/Assets/Runtime/Audio/SoundBank.cs.meta` | `8046000084ed4c5c8155851a502b3144` | Config/SoundBank.asset |
| `Unity/Assets/Runtime/WatchAudio.cs`、`Unity/Assets/Runtime/WatchAudio.cs.meta` | `Unity/Assets/Runtime/Audio/WatchAudio.cs`、`Unity/Assets/Runtime/Audio/WatchAudio.cs.meta` | `d77d9cf4458e476c994066757b7ae3fd` | Watch.unity, Prefabs/AudioRig.prefab |
| `Unity/Assets/Runtime/BrowserHost.cs`、`Unity/Assets/Runtime/BrowserHost.cs.meta` | `Unity/Assets/Runtime/Input/BrowserHost.cs`、`Unity/Assets/Runtime/Input/BrowserHost.cs.meta` | `ce5232b3bb49424696d5c8a26b9e300b` | 无，纯 C# IWatchInput 实现 |
| `Unity/Assets/Runtime/WatchInput.cs`、`Unity/Assets/Runtime/WatchInput.cs.meta` | `Unity/Assets/Runtime/Input/WatchInput.cs`、`Unity/Assets/Runtime/Input/WatchInput.cs.meta` | `6b9e22a90b1b44259aba614d061e9f3e` | Watch.unity |
| `Unity/Assets/Runtime/WatchHud.cs`、`Unity/Assets/Runtime/WatchHud.cs.meta` | `Unity/Assets/Runtime/UI/WatchHud.cs`、`Unity/Assets/Runtime/UI/WatchHud.cs.meta` | `37da93ae03da416fb30696bdae20cf8a` | Watch.unity |
| `Unity/Assets/Runtime/WatchViewport.cs`、`Unity/Assets/Runtime/WatchViewport.cs.meta` | `Unity/Assets/Runtime/UI/WatchViewport.cs`、`Unity/Assets/Runtime/UI/WatchViewport.cs.meta` | `b7eeea16785d4dbc9aa53077cf488445` | Watch.unity |
| `Unity/Assets/Runtime/BattlefieldView.cs`、`Unity/Assets/Runtime/BattlefieldView.cs.meta` | `Unity/Assets/Runtime/View/BattlefieldView.cs`、`Unity/Assets/Runtime/View/BattlefieldView.cs.meta` | `93482db781de43b2a8daee859c1da327` | Watch.unity |
| `Unity/Assets/Runtime/SpriteCatalog.cs`、`Unity/Assets/Runtime/SpriteCatalog.cs.meta` | `Unity/Assets/Runtime/View/SpriteCatalog.cs`、`Unity/Assets/Runtime/View/SpriteCatalog.cs.meta` | `02f9c7ca558040cea34f5f020bd98447` | Config/SpriteCatalog.asset |

### 新增目录（12）

- `Unity/Assets/Core/Content`
- `Unity/Assets/Core/Contracts`
- `Unity/Assets/Core/Input`
- `Unity/Assets/Core/Sim`
- `Unity/Assets/Runtime/Audio`
- `Unity/Assets/Runtime/Data`
- `Unity/Assets/Runtime/Input`
- `Unity/Assets/Runtime/UI`
- `Unity/Assets/Runtime/View`
- `tests`
- `tests/contracts`
- `tests/contracts/fixtures`

### 新增文件（29）

- `Unity/Assets/Core/Content.meta`
- `Unity/Assets/Core/Contracts.meta`
- `Unity/Assets/Core/Contracts/EventContracts.cs`
- `Unity/Assets/Core/Contracts/EventContracts.cs.meta`
- `Unity/Assets/Core/Contracts/FrameContracts.cs`
- `Unity/Assets/Core/Contracts/FrameContracts.cs.meta`
- `Unity/Assets/Core/Contracts/HudContracts.cs`
- `Unity/Assets/Core/Contracts/HudContracts.cs.meta`
- `Unity/Assets/Core/Contracts/InputContracts.cs`
- `Unity/Assets/Core/Contracts/InputContracts.cs.meta`
- `Unity/Assets/Core/Contracts/RulesContracts.cs`
- `Unity/Assets/Core/Contracts/RulesContracts.cs.meta`
- `Unity/Assets/Core/Input.meta`
- `Unity/Assets/Core/Sim.meta`
- `Unity/Assets/Runtime/Audio.meta`
- `Unity/Assets/Runtime/Data.meta`
- `Unity/Assets/Runtime/Input.meta`
- `Unity/Assets/Runtime/UI.meta`
- `Unity/Assets/Runtime/View.meta`
- `Web/hud.js`
- `Web/profile.js`
- `tests/contracts/ContractTests.cs`
- `tests/contracts/fixtures/events-perfect-counter.json`
- `tests/contracts/fixtures/frame-gunner-lock.json`
- `tests/contracts/fixtures/hud-20-samples.json`
- `tests/contracts/fixtures/input-v2-13.json`
- `tests/contracts/fixtures/rules-min.json`
- `tests/contracts/fixtures/seed-room1.json`
- `tests/contracts/verify.py`

### 修改文件（2）

- `Web/index.html`
- `Web/watch.js`
