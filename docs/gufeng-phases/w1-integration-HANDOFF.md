# 《孤锋出关》Wave 1 · M0 INT 交接

2026-12-23，macos26-dev，Plastic SCM，工作区 `~/dev/westward-watch`。

**本轮本地 N/C/B 合并条件全部满足。集成签入 `<int-cs> = cs:22`，已合入 `/main`，`<slice-cs> = cs:23`。** 依据本轮明确授权，在本地验证全部通过且工作区干净后执行。合并前主线为 `cs:10`，契约父基线为 `cs:11`。工作区保留在 `/main/gf-w1-integration` 的 `cs:22 - head`，待处理 0 项。五个源分支均保留。

**完整垂直切片验收仍待 E、W 和三人无指导试玩。** D 设备验收也未执行。暂缓 Wave 2 扩内容与资产批次，先按下文补验。未访问 win11-gpu，未改 GitHub，未发布或部署。无 Git PR、Git worktree 或 wt 清理。

## 合并记录

| 顺序 | 来源分支 | 来源 | 集成父 | 集成结果 | 核查范围 |
|---|---|---|---|---|---|
| M2 | `/main/gf-w1-content` | cs:12 | cs:11 | cs:17 | Content、profile、内容测试 |
| M1 | `/main/gf-w1-sim` | cs:15 | cs:17 | cs:18 | Sim、战斗和回放测试 |
| M4 | `/main/gf-w1-input` | cs:13 | cs:18 | cs:19 | Input、WebGL 插件、watch.js、输入测试 |
| M5 | `/main/gf-w1-viewaudio` | cs:16 | cs:19 | cs:20 | View、Audio、测试与 P1 清单 |
| M3 | `/main/gf-w1-ui` | cs:14 | cs:20 | cs:21 | UI、页面、字体引用、浏览器和坐标测试 |
| M0 | `/main/gf-w1-integration` | 五模块合并结果 | cs:21 | cs:22 | 新脚本元文件、组合根、编辑器检查、桥接修正、回归 |
| M0 | `/main/gf-w1-integration` → `/main` | cs:22 | cs:10 | cs:23 | 预览后用 `cm merge cs:22 --to=br:/main --merge --no-dst-changes --nointeractiveresolution`，未切换现场 |

Plastic 没有文件冲突。发现一处跨模块行为冲突。M4 静默丢弃错误版本和长度的 HUD 包，使 M3 的刷新提示无法显示。初次 UI 联测在 mismatch 断言失败。直接改成错误提示后，普通数组金包触发 4 次 DOM 变更。最终在 Web/watch.js 的 HUD 边界同时接受 20 槽 Int32Array 和数组，校验版本与长度，将无效状态交给 M3 显示错误。保留 V1 七参数入口及 jslib 的版本、长度和堆边界检查。未改冻结接口或 M3 渲染逻辑。重测包括错误恢复、120 次相同包无 DOM 变更和无 JSON 调用。

## 组合根和资产

- `WatchPlayer` 默认启用 V2，勾选 `useLegacy` 可走 V1。两条路径互斥。服务端锁列表为空，临时 checkout 场景与 ProjectSettings 后也没有本工作区独占锁记录。仅对照 cs:11 验证字节相同后撤回这两项自己的 checkout。未改场景、Prefab、序列化 .asset 和已有 .meta。运行时禁用原 WatchHud，在同一对象获取或添加 WatchHudV2。NativeScene.Validate 检查 GameController 名与初始绘制，未在现场执行 Rebuild。WebBuild 和 boot 使用中文产品名，静态 ProjectSettings 仍为原名，原生标题暂用英文。Web 打包移除未引用的龙藏体字库，保留许可。
- 用程序生成 17 个唯一 UUID，按仓库 Unity 6 默认脚本格式写入同名 .meta。M2 4、M1 6、M4 2、M5 2、M3 1、M0 2。M0 新脚本为 `Unity/Assets/SliceRules.cs`、`Unity/Assets/SliceSession.cs`。61 个原 GUID 保留。补齐清单在 scratch 的 module-meta.txt、root-meta.txt。Unity 实际导入待 E。
- 两房 DTO 与 `rules-min.json` 逐字段比对，运行时用 `RulesCompiler(requireCampaign: false)` 校验并深复制。第一局 seed 20261222，revision 1，重试新实例、种子递增。显式将 RoomPlanner.Plan 的 Props 按 Id、Kind、X、Y 映射成新 Sim.Placement 数组，传给 CombatSim 第三个参数。M1 保持波次与出生调度。房 2 木障 11 在 (160,295)。出门仅进入选牌，选牌奖励和入房治疗由模拟执行一次，与 M2 Draft、FloorHeal 对照。编译结果及快照数组只读消费。
- 每帧只采样一次。单个 60 Hz 累加器，最多追 5 tick，每个战斗 tick 前写 CanExit，每步后回写 RollTicks。HUD 的就绪倒计时用 CooldownTicks，输入缓冲用剩余移动 tick。失焦、暂停、选牌与恢复清理跨阶段累积，恢复需回中。只在未暂停的选牌界面传 PickAt。新局重置两组消费者，按序读完所有追帧事件，单路 Present，最后 ClearEvents。低频 meta 仅在开局和结果更新。
- 浏览器设置通过 watch:settings 交给 gufengProfile，刷新恢复，静音通过 GameController.SetMuted 交给音频。减少闪烁和关闭震屏已覆盖 DOM，Unity 内特效、原生设置和实际听感待验。两房演示不发 12 房战役奖励，不写通关进度。整备购买、正式战役、完整波次映射及专用音效留给后续。当前 P0 仍为 46 帧，P1 仅验证 78 行清单。

## 本地验证矩阵

| 门禁 | 实测结果 |
|---|---|
| N 契约和范围 | 20 步输入、枪手锁定、6 个关键事件、9 个 HUD 包、规则及种子通过。Contract v0 源文件和 fixtures 与 cs:11 无差异。相对 cs:11 的 71 个变动文件逐个执行 git diff --no-index --check、凭据特征与路径检查通过。Plastic 无 .git，按计划 §4.4 不用 git diff --check 或 tools/check-repo.py 作门禁 |
| N 完整性 | 78 个唯一 GUID、7 份 YAML、91 处引用，0 孤立 meta。P0 46 帧、8 张图。旧资产审计 30 字形与新增 Web 全量检查 340 个非 ASCII 字符均零缺字。CDP 验证标题使用内置字体。Web 和测试 JS、jslib 语法通过 |
| C 程序集 | SDK 10.0.405、C# 9、Unity 引用和 Input System，UNITY_EDITOR、UNITY_WEBGL、UNITY_STANDALONE 各 0 警告 0 错误。三档各 448 个投影样本，含卡片、缩放和黑边。额外本机动态库替身验证 M3/M4 P/Invoke、UTF-8、修订去重、M4 宿主恢复，无设备原生输入和卡片命中通过 |
| C M1 | 16 组战斗与边界全过。首枪手 30 锁定、96 结算，首房总 HP 140。几何、走路与滚动闪避、反击、伤害保护、同时死亡、调度与危险物均通过。30/60/120 Hz 各 480 tick，固定种子 Frame 和事件一致 |
| C M2 | 规则深复制、29 项非法规则与空数据、补给、治疗和强制第 8 次回退通过。1,000 种子 × 12 合成房间及反序输入，0 次意外回退，96 种牌序。Node 覆盖幂等、购买、设置、刷新、拒读拒写、损坏、新版本和并发改写 |
| C/B M4 | InputLatch 20 帧、FIFO、5 tick、优先级、失焦、1–7 tick 缓冲边界通过。Playwright 验证 13 浮点与 20 整数偏移、哨兵、脱离堆复制、UTF-8、键鼠、多点触控、手柄模拟和重连 |
| C M5 | 独立姿态、危险几何、缺键、音频、静音、重试、Boss 与结果通过。P1 78 个唯一键、9 张图、原 XML 顺序与区域一致。M1/M5 联测逐显示帧比较启用和禁用表现层的 Frame、Events，三档均 480 tick，17 个 cue 顺序相同，规则快照未变 |
| B M3 | Chromium 161.0.8219.4 鼠标、触屏各 9 组金包 × 7 视口通过。覆盖横竖屏、暂停覆盖、Boss、三张牌、可访问性设置、错误提示、恢复、字体与重复包 |
| C/B 集成 | V2 首确认即控制、清房、近门、过门不误选、三选一、木障、治疗、两房 10 击杀胜利、死亡重试、失焦暂停通过。V1 24 击杀、84 生命、46 帧，胜负重试和旧桥通过。浏览器用真实页面、jslib、模拟堆和 .NET 驱动，触屏或鼠标配合键盘完成 V2 流程并验证静音刷新。加载器和 Unity SendMessage 使用替身 |
| 签入后 | cs:21 → cs:22 共 31 路径，与定向签入清单一致。cs:10 → cs:23 共 132 路径，无 Library、Temp、Logs、UserSettings、Build、bin、obj 或构建产物。保留源模块已跟踪的两个手写测试 csproj，未添加生成工程。cm diff cs:22 cs:23 输出 0 行。重新 stage 并在独立副本重跑 check-native、契约、web.py test、web.py browser 全通过 |

## 复现与证据

在本工作区根运行。工具链在本机 `~/.build/westward-watch/unity-native-refactor`。本次隔离根为 `~/.build/westward-watch/gf-w1-integration`，本地卷 256 GiB，开始与结束均可用 149 GiB。保留约 186 MiB 的基线比对、分支清单、编译副本、日志、截图、P/Invoke 替身及 fresh stage。未清除共享缓存。CI 未触发，0 分钟。

```sh
export BUILD_SCRATCH_ROOT="$HOME/.build/westward-watch/gf-w1-integration"
export S="$BUILD_SCRATCH_ROOT" D="$HOME/.build/westward-watch/unity-native-refactor"
export DOTNET_ROOT="$D/dotnet" PATH="$D/dotnet:$PATH" DOTNET_CLI_HOME="$S"
export NUGET_PACKAGES="$S/packages" DOTNET_CLI_TELEMETRY_OPTOUT=1 PYTHONDONTWRITEBYTECODE=1
export PYTHONPATH="$D/lib" NODE_PATH="$D/node_modules" PLAYWRIGHT_BROWSERS_PATH="$D/browsers"
df -h "$S"
python3 tests/contracts/verify.py
python3 tools/audit-assets.py
python3 tools/unity-web/check-native.py
python3 tests/core-sim/verify.py
dotnet run --project tests/content/ContentTests.csproj -- tests/contracts/fixtures/rules-min.json
node tests/content/profile-fixture.cjs
dotnet run --project tests/input/InputTests.csproj
node tests/input/browser-input.test.cjs
python3 tests/view-audio/verify.py
node tests/ui/ui-fixture.cjs
python3 tools/unity-web/web.py test
python3 tools/unity-web/web.py browser
bash "$S/compile.sh"
cm status --header
cm status --short --machinereadable
cm diff cs:22 cs:23 --format='{path}'
```

本机 scratch 中 `verify.sh` 另含 JS 语法检查，`compile.sh` 先 stage，再用隔离 Game.csproj 执行 `dotnet build Game.csproj -p:SRC="$U/Assets" -p:Flavor="$flavor" --nologo -warnaserror` 与对应视口测试。证据见 `verified.log`、`finalcompile.log`、`interop.log`、`no-device.log`、`fresh.log`、`screens/`、`main.paths` 和 `cs22-23.diff`。复验副本为 `$S/westward-watch/unity-web/stage-rza2wf8d/Unity`，勿在现场工程目录启动 Editor。

## 待验收与 Wave 2 建议

1. **E，Windows Unity 6000.7.1f1**。在目标机由验收者从 cs:23 单独 stage。检查新脚本默认导入、Console、Watch.unity、Validate Native Scene、运行时 V2 HUD 唯一性、GameController、首确认、实际 sprite 池、预警、姿态、卡片命中、掉焦回中、暂停和声音。验证出生提示、视口、金色反击的可读性以及实际计时。如需 Rebuild，仅用可丢弃副本，重开再验证。
2. **W，真实 WebGL/WASM**。使用同版本授权 Editor 与 Web Build Support，执行 `python3 tools/unity-web/web.py build`、`python3 tools/unity-web/web.py smoke`、`python3 tools/unity-web/web.py serve --port 8080`。确认站点路径为本次新构建，验证 WASM MIME、IL2CPP 链接、13/20 槽、meta、静音、首手势音频、两房胜利与重试。已改 smoke 脚本，尚未在真构建运行。
3. **D，实机**。桌面键鼠及实体手柄、iPad Safari、Android Chrome，覆盖多指、旋转、安全区、触控取消、掉线重连、失焦、刷新、静音与帧率。手机需要另行授权的可达预览。浏览器模拟只覆盖部分场景。
4. **人工门禁**。三人无指导试玩，记录 seed、房间、失败点和首次主动躲线、金反击。至少 2/3 主动躲线并打出一次金反击。未达标先修预警和反馈，不扩内容。
5. **Wave 2**。候选起点 cs:23，等垂直切片退出条件达成后再开内容分支。若修复切片则用复验后的新基线。先对齐正式 12 房数据、出生与波次、HazardId、奖励与存档幂等，随后开展盾卫和 Boss、P1 46→78 配对资产批次、整备、完整设置和设备输入。正式关卡按每个 tier 重跑 1,000 种子及击杀后可达性。

回退时用新建的受控逆向变更撤销主线 cs:23 相对 cs:10 的合入，核对需一并退回的 Phase 0 接缝及 .meta，重新走验证与合并。仅回退组合根时以 cs:22 相对 cs:21 的差异为依据，保留模块脚本配套的 15 份 .meta。不得重写历史或删除模块分支。
