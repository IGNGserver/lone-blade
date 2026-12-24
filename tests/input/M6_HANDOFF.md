# M6 操作与 Web 桥交接

Plastic 分支 `/main/gf-round2/m6`，基线 `/main/gf-round2` 的 `cs:41`。可用下列只读命令核对签入号和实际路径。当前分支不合并、不发布。

```sh
cm find changeset "where branch='/main/gf-round2/m6'" --format='{changesetid} {branch}' --nototal
cm diff br:/main/gf-round2/m6 --repositorypaths --format='{status} {path}'
```

依据 [Round 2 方案](../../docs/gufeng-plans/GUFENG_ROUND2_PLAN.md) §3.1、§9.3、§11 和 [M0 交接](../integration/M0_HANDOFF.md)。默认场景、规则、网页、热区、存档和 M0 的版本选择保持原样。当前真实入口仍是 Revision 2。V3 入口通过隔离测试，待 M0、M4 和 M8 成组接入。

## M0 与 M4

| 入口 | 每显示帧调用一次 | 输入 / HUD | 对应导出 |
|---|---|---|---|
| V1 | `WatchInput.Sample(menu)` | 10 float / 7 个 int 位置参数 | `WatchRead`、`WatchHud`。V2 宿主只用显式 `readLegacy` 适配 V1 |
| V2 | `WatchInput.SampleV2(menu, pickAt)` | 13 float / 20 int | `WatchReadV2`、`WatchHudV2`、`WatchMetaV2`。保留现有 WatchHudV2 发送者 |
| V3 | `WatchInput.SampleV3(menu, pickAt)` | 15 float / 32 int | `WatchReadV3`、`WatchHudV3`、`WatchMetaV3`。返回 1 表示成功，0 表示拒绝 |

- 建局时按 `GameEntry.Bridge(mode)` 确定版本。V2 用默认 `new InputLatch()`，V3 用 `new InputLatch(WatchReadV3.Version)`。V1 走 GateRun。回放可调 `InputPacket.Decode(values, version)` 或 `TryDecode(values, version, out frame)`。单参数 Decode 固定 V2。各入口均先校验全包。禁止靠试读、截短或补零跨版本解码。
- V3 的 0–14 槽依次是 X、移动 Z、AimX、AimY、Point、Fire、Use、SlidePressed、Pause、Interrupt、UseHeld、NavEdge、Pick、JumpPressed、JumpHeld。Point 为 0 时 AimX 是有符号轴，AimY 为 0。右杆 X 死区 ±0.2，超出时保留方向与幅度。M4 依据 AimX、移动 X、角色面向依次选向。Point 为 1 时用 640×360 屏幕坐标。
- 组合根每显示帧只 Push 一次，按已有时钟调用 TryTick，最多 5 次。V3 的跳、滑、开火和交互同时交给模拟。跳滑取舍、宽限、取消窗口和开火合法性由模拟裁决。短按交互可同 tick 给出 UsePressed 与 UseReleased。续按后的松开沿在采样时推导，即使该帧没有 tick 也进入 FIFO。道具射击取消普通交互由 M4 处理。
- 保留中断、暂停、菜单、可用出口的优先级。每步按最新状态设 CanExit，过房、切菜单、暂停和恢复沿用 EnterOverlay / LeaveOverlay 清队列与回中。SetRollRemaining 只影响 V2 翻滚缓冲。V3 HUD 第 10 槽是滑铲冷却。
- WebGL 读失败时 Hosted 为 false，返回仅带 Interrupt 的帧。发送失败使下一次读取中断。恢复后等待回中，重新发送同修订号的 meta。宿主不可用时不读原生输入。V3 每帧最多一个 HUD 发送者，由 M8 调用 `WatchInput.PresentV3(HudModel)`，传 `new HudModel(3)` 对应的模型。无需另写一套 DllImport。旧的未使用 PresentV2 转发已移除。

## M8 页面接口

[watch.js](../../Web/watch.js) 读取 `createWatchHud(clear)` 的返回值。提供 `hudV3(slots, sync)` 即选择新版，必须同时提供 `meta(json)` 与两个独立的 jump、slide 控件。缺少其中之一时拒绝建立 V3 宿主。旧版仍使用 hud / hudV2。保留 ready、inMenu、hint、enableTouch、forgetPad 和过渡时的 clear 回调。M0 打包后的 boot.js 独立核验版本与包长，不读输入。

| 动作 | 键鼠 | 标准手柄索引 | DOM |
|---|---|---|---|
| 移动 | WASD / 方向键 | 左杆或 12–15 | `#stick[data-action="move"]` 及首个子元素 |
| 跳跃 | Space | 南 0 | `data-action="jump"`，可按住 |
| 滑铲 | 左右 Shift 或 C | 东 1 | `data-action="slide"`，只取沿 |
| 开火 | F 或画布左键 | RT 7 或西 2，右杆 X 选向 | `data-action="fire"` |
| 交互、确认、装填 | E 或 Enter | 北 3 或 RB 5 | `data-action="use"` |
| 暂停、继续 | Escape | Start 9 | `data-action="pause"` |
| 选牌 | 左右、确认或点击 | 左右、确认 | `data-pick="1"` 至 `"3"` |

- V1/V2 的 Space、南键和 `data-action="roll"` 保持翻滚。不要把 roll 当成 V3 的 slide。M8 负责文案、尺寸、间距、冷却和布局。
- 输入层统一处理 keydown / keyup、pointerdown / move / up、pointercancel、lostpointercapture 和键盘可访问的选牌 click。捕获元素使用 down 类，同元素最后一指释放才移除。取消不合成点击。已采样的交互在触点取消或手柄丢失时发中断，避免误触松手确认。暂停跨设备优先，普通动作只选整包。设置事件 `watch:settings` 不变。
- V3 宿主声明 version=3、inputCount=15、hudCount=32，保留 read / hud / meta / mismatch。HUD 为堆副本。首次和恢复首包 sync=true，先同步状态，按局次与反馈序号建立基准，后续脉冲去重由 M8 负责。收到 `hudV3(null, true)` 时置 ready=false、显示刷新提示并隐藏操作界面。有效包可恢复 ready。若拒绝 HUD 或 meta，回调返回 false。UTF-8 JSON 的 rev 独立于桥版本，-1 为启动设置。
- 新增 [WatchBridge.cs](../../Unity/Assets/Runtime/Input/WatchBridge.cs) 和 [对应元文件](../../Unity/Assets/Runtime/Input/WatchBridge.cs.meta)，GUID 为 `67e6f3787f184c33aed5b114af40efad`。其余 Unity 文件沿用原 GUID。

## 本轮实测

沿用 M0 的 .NET 10、Python、Node、Playwright 与 Chromium 环境，独立设置 BUILD_SCRATCH_ROOT。以下命令从工作区根执行。

| 命令 | 结果 |
|---|---|
| `dotnet run --project tests/input/InputTests.csproj` | 通过。V1 6、V2 20、V3 6 帧金包，非法槽拒绝，补步、菜单、跨房、回中、单读、断线和同版本 meta 重发 |
| `node tests/input/bridge.test.cjs` | 通过。三版真实 jslib 导出和依赖名、堆尾、未对齐、坏 UTF-8、混包、宿主替换、发送失败及恢复 |
| `node tests/input/browser-input.test.cjs --with-core` | 通过。真实 V2 页面与 V3 独立 DOM 替身，模拟手柄和堆。10 轮连续多指，失焦、取消、方向变化、重连。Chromium → jslib → .NET → M1 固定面，短跳与长跳峰值分别为 4768 和 13984 个子像素，同按跳滑开火只起跳一次且保留一次开火意图，触屏滑铲一次 |
| `node --check Web/watch.js`、`node --check < Unity/Assets/Plugins/WebGL/Watch.jslib`、`node tests/integration/boot-versions.cjs` | 通过。握手 32 例，无试读。另测 M8 替身与缺少滑铲键的缓存页面 |
| `python3 tests/contracts/verify.py` 及追加 `--spatial-tests tests/spatial --with-consumers` | 通过。契约、M1 的 170 项断言、1000 个种子回放、Content 和 Sim |
| `python3 tools/unity-web/check-native.py`、`python3 tests/ui/font-coverage.py`、`python3 tools/audit-assets.py`、`node tests/ui/ui-fixture.cjs` | 通过。107 GUID、11 YAML、101 引用、78 帧、9 图，400 个非 ASCII 字符无缺字，鼠标和触屏各 16 视口。历史资产脚本静态引用计数为 0 |
| `python3 tools/unity-web/web.py test` 和 `python3 tools/unity-web/web.py browser` | 通过。旧版 24 击杀、84 HP，两房 10 击杀。三档各 12 房为 17190 / 18298 / 19430 tick，105 / 114 / 114 击杀。模拟加载器验证存档刷新及旧入口 |

本地 scratch 另以 Unity 引用程序集编译 UNITY_EDITOR、UNITY_WEBGL、UNITY_STANDALONE 三档，均 0 警告、0 错误。模拟原生设备和调用接口验证 WatchInput 的同帧缓存、单次发送与失败中断。`python3 tools/unity-web/web.py build` 缺获许可的 Unity 6000.7.1f1 和 Web Build Support，未生成 WASM。未验收 Editor 导入、IL2CPP、真实 WebGL、实体手柄、手机和平板、M8 正式热区及 V3 整局。

回退时保留匹配的 Revision 2、V2 输入、HUD 与静态页面。若需撤销源码，按本分支相对 cs:41 的路径清单一起反向变更，连同新增脚本和元文件处理。保留其他模块和存档，复跑旧入口、握手和输入测试。
