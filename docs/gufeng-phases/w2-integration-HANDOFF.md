# 《孤锋出关》Wave 2 · M0 集成与 Final QA

2026-12-23，macos26-dev，Plastic SCM，`/Users/lvziw/dev/westward-watch`。

**本地 N/C/B 全部通过，已合入主线。** 基线 `/main` cs:23，集成 `/main/gf-w2-integration` **<w2-int-cs> = cs:34**，主线 **<final-cs> = cs:35**。合并前复核目标头、工作区与预览，79 项全部为预期的新增或替换，无冲突。按用户授权完成 M0 审查与 Plastic 服务端 merge changeset，未切换当前工作区。

```sh
cm merge cs:34 --to=br:/main --no-dst-changes --nointeractiveresolution
cm merge cs:34 --to=br:/main --merge --no-dst-changes --nointeractiveresolution -c="merge: reviewed Gufeng Wave 2 campaign cs:34 after local N/C/B QA on cs:23"
```

`cm find changeset` 确认 cs:35 属于 /main。cs:34 → cs:35 路径差异为零，cs:23 → cs:35 与审查清单 79/79 匹配。合并前后和复验后 `cm status --short --machinereadable` 均为空。当前工作区保留在集成分支 cs:34。已用 `cm find branch` 核对五个模块分支及集成分支均保留。未接触其他主机，未改 GitHub，未发布或部署。此处为 Plastic 工作区，无 .git、Git PR 或 worktree，未运行依赖 Git 元数据的仓库检查。本机无 wt，未执行 wt audit 或 wt done，未盘点设备级 Git 孤儿。

**验收边界**。本轮覆盖本地脚本、引用程序集及模拟 Web 宿主。Unity Editor 导入与 Play、真实 WebGL/IL2CPP、设备和人工试玩均未执行。下方 E/W/D 仅为后续可选步骤。

## 集成审查

| 顺序 | 来源分支 | 来源 | 集成结果 | 审查范围 |
|---|---|---|---|---|
| M2 | `/main/gf-w2-content` | cs:26 | cs:29 | 14 个路径，规则、成长、存档、测试 |
| M1 | `/main/gf-w2-sim` | cs:27 | cs:30 | 12 个路径，战斗、Boss、扫测 |
| M5 | `/main/gf-w2-viewaudio` | cs:25 | cs:31 | 9 个路径，P1、表现、音效路由 |
| M3 | `/main/gf-w2-ui` | cs:28 | cs:32 | 6 个路径，HUD、页面和回归 |
| M4 | `/main/gf-w2-input` | cs:24 | cs:33 | 6 个路径，输入、插件和回归 |
| M0 | `/main/gf-w2-integration` | cs:33 | cs:34 | 43 个路径，20 新增、23 修改 |

五次工作区 merge 无文件冲突。每次检查待签入的来源和路径，五个清单的并集与 cs:23 → cs:33 的 47 条完全吻合。M0 定向签入清单与 cs:33 → cs:34 的 43 条完全吻合。相对 cs:23 共 79 个不同路径。冻结 Contracts 与共享 fixtures 未动。逐个文本执行 `git diff --no-index --check`，并查冲突标记、凭据特征、禁入路径和文件摘要。塔楼导入器继承的行尾空格已清理，清理前后 YAML 相同。无 Library、Temp、Logs、UserSettings、Build、bin、obj、node_modules 或生成工程进入签入。

### 运行入口和数据

- 原场景 GameController 默认 useLegacy=0。绑定 Config/GameRules.asset 和 EnemyBook、RoomBook、RewardBook。NativeScene.Validate 检查四个引用、规则编译、首帧、P1 图集、音库与组件。Rebuild 仅为新建资产调用 LoadDefaults，不重置已有数据。用隔离的 ScriptableObject 替身各初始化一次，按 Unity 文本格式写入配置。从 YAML 反读小端 int 数组、字段和引用后，再用四个包装类 Validate/Compile，与 CampaignRules.Create 编译快照相同。真正的 Unity 反序列化仍需 E 验收。
- 78 份原 .meta 逐字节不变，新增 14 份。M2 的 CampaignRules、Progression、RunRewards、四个数据包装脚本共 7 份，M1 的 Boss 1 份，M5 的 tower.png 1 份，M0 的 CampaignRun 脚本和四个配置资产共 5 份。M3、M4 未新增 Unity 文件。塔楼沿用 street 的 Point、禁 mipmaps、原尺寸。SpriteCatalog 与 web.py 同时登记 78 帧和 9 图。
- CampaignRun 按局持有 RoomPlanner、当前 RoomPlan 与 RunRewards。M1 通过 ICampaign 读包、上限、出生点、掉落和周期，预留标记，危险换位重新给足 45 tick，无位置则退回队列。第 9 房先落火，12 房督将固定入场。实战使用 M2 的选牌、等级、武器距离和一次性过门治疗。战斗计时、消耗和实际击杀由 M1 处理。保留原两房 DTO 和独立回归。
- SliceSession 使用 60 Hz 单一时钟、每帧最多 5 tick。ProfileAward 读完同批事件后再完成结算，避免 RunWon 先到时漏印或重发。存档键仍是 gufeng.profile.v1。Web 用已有受保护的 localStorage 写入，原生走 PlayerPrefs。只记录持久进度，不恢复战斗。整备可购买 9、10、2，选已拥有的短铳可换回火铳。键盘左右切换焦点，整备 Esc 或手柄 Start 轮换已开难度，网页也可点难度按钮。静音、减闪和关闭震屏传递给宿主，Unity 减闪抑制瞬时效果，场景未添加相机震动。
- 保留 V1，原因是场景 WatchHud、GateRun、旧桥及浏览器回归仍使用同一套 GUID 和入口。两条路径互斥。V2 的 WatchHudV2 负责发送，恢复宿主后重发 meta。V1 的 10/7 与 V2 的 13/20 均回归。smoke.cjs 已按正式战役改为前两房出门后均选牌、第三房失败重试。真正的 WebGL smoke 未执行。
- 正式音库仍为 9 个短音效加 1 首 siege。afterimage_whoosh、shot_enemy、talent_pick、menu_confirm、street_alley_tension、layer_combat_pulse 六项仅为候选，未复制到 Resources 或绑定正式音库。候选路由的测试替身不代表获批。

## Final QA 复现与证据

本机 macos26-dev，.NET SDK 10.0.405、C# 9、Node 24.20.0、Chromium 161.0.8219.4、Python 3.14.7。签入前和 cs:34 上均跑过完整本地矩阵。签入后整轮并行编译与顺序测试耗时约 68 秒。以下命令从 Plastic 工作区根执行。

```sh
export S="$HOME/.build/westward-watch/unity-native-refactor"
export Q="$S/w2-final-qa"
export BUILD_SCRATCH_ROOT="$Q" DOTNET_ROOT="$S/dotnet" PATH="$S/dotnet:$PATH"
export DOTNET_CLI_HOME="$Q" NUGET_PACKAGES="$Q/packages" DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1
export PYTHONPATH="$S/lib" PYTHONDONTWRITEBYTECODE=1 NODE_PATH="$S/node_modules" PLAYWRIGHT_BROWSERS_PATH="$S/browsers"
df -h "$Q"
python3 tests/contracts/verify.py
python3 tools/audit-assets.py
python3 tools/unity-web/check-native.py
python3 tools/unity-web/web.py stage
python3 tests/core-sim/verify.py
dotnet run --project tests/content/ContentTests.csproj -- tests/contracts/fixtures/rules-min.json
node tests/content/profile-fixture.cjs
node tests/content/profile-browser.cjs
python3 tests/view-audio/verify.py
dotnet run --project tests/input/InputTests.csproj
node tests/input/browser-input.test.cjs
python3 tests/ui/font-coverage.py
node tests/ui/ui-fixture.cjs
python3 tools/unity-web/web.py test
python3 tools/unity-web/web.py browser
bash "$Q/compile.sh"
python3 "$Q/roundtrip.py"
(cd "$Q/config" && dotnet run -- verify)
cm status --short --machinereadable
cm diff cs:34 cs:35 --format='{path}'
```

| 项目 | 实测结论 |
|---|---|
| N | Contract v0 的 20 步输入、枪手锁定、6 事件、9 HUD 包、规则与种子通过。旧资产审计统计 0 资产、0 图集引用，30 字形无缺字。独立原生检查通过 92 个 GUID、11 份 YAML、100 处引用、0 孤立元文件、78 帧、9 图和全 Web 400 字形。JS、CJS、jslib 语法检查通过 |
| C 引用程序集 | compile.sh 从 fresh stage 取 Assets，在 scratch/native 执行 `dotnet build Game.csproj -p:SRC="$U/Assets" -p:Flavor="$flavor" --nologo -warnaserror`。UNITY_EDITOR、UNITY_WEBGL、UNITY_STANDALONE 各 0 警告、0 错误，每档加跑 28 种宽高比、448 投影点与黑边拒绝。没有运行 Unity 编译器或 IL2CPP |
| C M1 | 25/25 通过。合成战役 seed 20261222，23,368 tick，105 击杀、33 反击。独立扫测种子 20261222–20262221，三档 30/60/120 Hz 各 1,000/1,000 房，逐 tick Frame、计时器、预警与事件一致，每档 2,169,794 tick，最长单房 4,637 tick |
| C M2 | 38 项指名非法规则与空数据、深复制、成长上限、补给、开放回退通过。tier 0/1/2 各 1,000 种子 × 12 个正式房间，脚本击杀 105,000/114,000/114,000，击杀后出口可达各 12,000 次，合计 36,000，意外回退 0。反序候选一致，96 种牌序。此项使用脚本击杀，战斗实跑另列 |
| C 正式战役 | 新增 CampaignChecks 走实际 SliceSession、InputLatch、RoomPlan、M1、M5。三档各一局，seed 20261222/20261223/20261224，17,190/18,298/19,430 tick，105/114/114 击杀。每局 12 次清房并步行出门、11 选牌、11 次过门治疗、一次 Boss 换相、5 枚关印。检查首波槽位和上限、第 9 房延迟、第 12 房 1650 HP、结算、购买、短铳远伤和重试。初版测试持续按键未回中，且未考虑同时在场上限。已让测试先回中，并按计划上限和安全位置核对每个标记 |
| C M5 | P1 78 项逐行校验、9 图字节、XML 顺序和区域、10 个实际音频与音库引用通过。5 类角色 × 14 姿态 × 36 时点、18 类事件、1/2/5 tick 批次、连锁、重复、缺失、静音、重试和 Boss 通过。M1/M5 对照三档各 480 tick，Frame 与 Events 一致，各 18 个 cue 同序 |
| B M3 | 9 份金包、13 奖励、12 房、鼠标与触屏各 16 视口，含菜单光标、整备难度按钮、边界、热区中心及四方向、焦点、重复包、堆覆写和静音刷新。7 个 Web 文件共 400 个不同非 ASCII 字符，0 缺字，Chromium 400 个字形均使用内置字体 |
| C/B M4 与存档 | InputTests.csproj 的 20 帧、优先级、FIFO、5 tick、翻滚缓冲、重连通过。browser-input.test.cjs 的 13/20 槽、UTF-8、越界、协议错误恢复、键鼠、多指、模拟手柄和掉焦通过。profile-fixture 与 Chromium 的刷新、旧档、重复授印、拒读写、损坏、新版本、跨页冲突通过 |
| 集成 | web.py test 与 browser 均通过。两房 fixture 10 击杀、V1 24 击杀 84 HP、暂停、死亡胜利重试通过。新增正式入口 Chromium → jslib → .NET 回归，鼠标与触屏各验证整备、5 印购买并装短铳、切换二更、清首房、选牌、第二房失败、刷新恢复。使用模拟加载器、堆和 SendMessage，未在浏览器跑真实 WASM 或全程通关 |

## 合入后 fresh stage 与存储

确认 cs:34 与 cs:35 零差异后，从干净的集成工作区执行 web.py stage，生成 `$Q/westward-watch/unity-web/stage-gcpbf00x/Unity`。将新 stage 与 Web、工具、测试、素材、许可复制到 `$Q/fresh-main`，构建输出另设为 `$Q/recheck`。79 个路径的 SHA-256 与签入前一致。在独立副本中复跑原生检查、契约、资产审计、配置反读、web.py test、web.py browser，全部通过。复验包含三个难度的正式战役全程。

- 证据在 `/Users/lvziw/.build/westward-watch/unity-native-refactor/w2-final-qa`。范围与摘要见 merged.paths、m0.paths、main.preview、main.paths、34-35.diff、final.sha、fresh.hash、final.status。验证见 final-compile.log、final-verify.log、int-qa.log、fresh.log、screens/。final.sh、compile.sh、verify.sh、roundtrip.py、fresh.sh 为本机复现辅助脚本，沿用本机隔离工具链和目录。
- 本地卷 /dev/disk4s1 容量 256 GiB，开工及收尾可用均约 147 GiB。任务目录约 230 MiB，保留基线、新旧 stage、配置反读、编译输出、日志和截图供复核。未清共享缓存。CI 未触发，无 run 链接，月度消耗 0 分钟。

## 可选补验清单

1. **E，windows-vm（192.168.5.69）**。从 cs:35 创建独立验收副本。确认本机盘有至少 20 GiB，设置 BUILD_SCRATCH_ROOT、UNITY_EDITOR 指向本机 scratch 和已授权 Unity 6000.7.1f1 的 Unity.exe。执行 `python tools/unity-web/web.py stage`，只打开命令输出的 Unity 目录。检查 Console、脚本与纹理导入、Input System、Watch.unity、四个配置、SpriteCatalog 的 9 图、SoundBank 的 10 项。执行 Westward Watch / Rebuild / Validate Native Scene。仅在可丢弃副本执行 Rebuild Native Scene，保存、重开、再 Validate，确保改过的规则行未重置。
2. **E Play**。检查 GameController 只有一个活动 HUD，标题确认即开局、整备、切难度、短铳切换、暂停回中与重试。观察首敌、换点重给预警、木障、双火盆和桶链、第 9 房首火、督将半血连铳、破阵、声音优先级和 80 秒自然结束。看实际 IMGUI 字宽、视口、鼠标卡片命中和出生标记。原生设置目前显示状态，未提供独立的原生设置编辑界面。
3. **W，真实 WebGL**。同版本安装 Web Build Support，准备 Node、Playwright 与 Chromium。在同一副本和相同 scratch 依次执行 `python tools/unity-web/web.py build`、`python tools/unity-web/web.py smoke`、`python tools/unity-web/web.py serve --port 8080`。核对 last-build.txt 指向本次构建，检查真实 WASM MIME、IL2CPP、13/20 槽、UTF-8、存档桥、首手势音频和浏览器控制台。自动冒烟覆盖暂停、前两次选牌、第三房失败重试。另手动通过 12 房，检查 4/8/12 奖励、通关记录、整备消费、刷新、跨页写入警告、静音和减闪。
4. **D 设备**。桌面键鼠、实体手柄、iPad Safari、Android Chrome。检查多指移动开火与交互、触控取消、横竖屏、安全区和地址栏变化、黑边拒绝、断连重连、后台切回、回中、长按、掉帧、音频和输入延迟。手机需要另行授权的可达预览。
5. **人工试玩**。三人无指导，记录版本、seed、难度、输入设备、房号、死因、首次主动躲线和金反击。至少 2/3 主动躲线并打出一次金反击。记录盾卫、爆桶与落火可读性、Boss 招式和混音反馈。未进行平衡性或听感签收。

## 回退

若需整体回退，从当时的 /main 建独立修复分支，对照 cs:23 → cs:35 的 79 项审查结果制作逆向 changeset，连同配置、场景、脚本、对应元文件和桥接一并验证，保留后续有效改动和原有存档。复跑 N/C/B 后以受审 merge 合入。仅排查 M0 时参考 cs:33 → cs:34 的 43 项，单独撤掉这些配对会让模块组合缺少元文件或配置。不得删除模块分支或改写共享历史。
