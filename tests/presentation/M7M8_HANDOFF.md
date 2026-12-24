# 《孤锋出关》Round 2 · M7 画面音效与 M8 中文 HUD

分支 `/main/gf-round2/m7m8`，父线 `/main/gf-round2` 的 `cs:47`。以[方案 §7–12](../../docs/gufeng-plans/GUFENG_ROUND2_PLAN.md)、[M0 契约](../integration/M0_HANDOFF.md)、[M3 机关](../mechanisms/README.md)、[M6 输入](../input/M6_HANDOFF.md)、[M2 内容](../content/M2_HANDOFF.md)及 [M4/M5 战斗](../core-sim/M4M5_HANDOFF.md)为准。仅提交任务分支。可用以下只读命令查签入号。

```sh
cm find changeset "where branch='/main/gf-round2/m7m8'" --format='{changesetid} {branch}' --nototal
```

## 集成入口

**当前场景和网页默认仍为 V2。** M0 集成时需在同一版本内切换规则、WatchPlayer 会话、网页 `data-bridge` 和启动器版本。V3 使用 M6 的 15 个输入和 32 个 HUD 槽。测试只在浏览器拦截响应中对齐两处版本标识，工作区的 boot、watch、profile 脚本、场景、Core、输入及数据层均保持原状。切换前可继续沿用 V1/V2。回退本交付时可在隔离分支从父线 `cs:47` 重建，保留音频与引用方的版本一致性。

每局开始或重试调用 `battlefield.BeginRun()` 和 `audio.BeginRun()`，并更新 `data.run`。每显示帧仅采样一次 `input.SampleV3`，在模拟及档案结算后、`sim.ClearEvents()` 前按下例消费同一批输出。菜单与重连细节见[原生 HUD 交接](hud/README.md)。

```cs
battlefield.Render(sim.Frame, sim.Events, reducedFlash: settings.reducedFlash,
                   blueprint: sim.Blueprint);
audio.Sync(sim.Frame, sim.Events, settings.mute);
presenter.PresentV3(builder.Build(sim, data, saved.seals, cursor), input);
```

- `Frame.World` 发布角色、支撑面、弹体、机关、门和威胁的运行状态。额外传入同房 `RoomBlueprint` 用于守区、感应区和静态连线。缺省保留旧调用签名的兼容行为。
- 每个会话复用一个 `Round2Hud`。复用 `WatchHudV2.PresentV3`，WebGL 经 M6 端口唯一发送。低频数据变更递增修订，重连先同步状态，重复包、暂停和重试不补播反馈。
- `WatchAudio.Awake` 通过 `Resources.Load<AudioClip>("Wave2/" + key)` 装载六项。已有 SoundBank 继续提供九个短音及 siege。原生场景重建和 web.py 的旧音库白名单未动。M0 维护总清单时应覆盖这组独立资源，避免同名二次绑定。

## M7 画面与反馈

| 部分 | 可观察结果 |
|---|---|
| 投影与地形 | 使用 M1 的投影、相机和支撑点。双层面、缺口、斜坡、移动桥面与遮挡分开绘制。按真实 Z 排序，跳起时接触影缩小，玩家脚点保留，弹体另有地影。重叠前景淡化 |
| 三街区 | 1–4 房城墙用冷月与城垛，5–8 房集市用木架与灯笼，9–12 房瓮城用门楼与火光。复用 tower、street、gate 及已有图集，无新美术引用 |
| 目标、门与西门 | 目标物、关键携带者、钥匙、守区、上锁与放行随快照变化。有活敌时也可按目标开门。西门区分一、二阶段，换相休整和督将血量单独展示 |
| 危险与机关 | 按已发布的威胁体、时刻与遮挡画锁定带、低招齿、高招刻线、落物收拢框和增援点。保留落砖及落火生效后的落点提示。绘制踏板、绞盘、断桥、滚木、箭墙、弹簧、火盆和火药桶的预警、激活与连锁 |
| 命中 | 使用瞄点与命中位置，区分格挡、金反击、击中和死亡。减闪保留形状与计时，跨房拒绝已过期的实例事件 |

## 六份 Wave 2 音频

均来自比赛原作《向西守望》「局外人（OUTSIDER）」团队，按 [CC BY 4.0](https://creativecommons.org/licenses/by/4.0/) 使用。[网页署名](../../Web/credits.html)列出来源、作者、许可和本作对触发及混音的调整，工具与音源说明见[素材许可](../../LICENSE-ASSETS.md)。原文件逐字节沿用，合计 1,539,203 字节，双声道 48 kHz Vorbis。四个短音载入解压，两个循环压缩驻留，均预载并按二维声音播放。

| 源路径，相对 assets/audio/ | 导入路径，相对 Unity/Assets/Runtime/Audio/Resources/Wave2/ | 触发 |
|---|---|---|
| `combat/afterimage_whoosh.ogg` | `afterimage_whoosh.ogg` | 滑铲起始、重落地、弹簧和箭墙 |
| `combat/shot_enemy.ogg` | `shot_enemy.ogg` | 敌铳确认开火，取消锁定不响 |
| `ui/talent_pick.ogg` | `talent_pick.ogg` | 实际选牌 |
| `ui/menu_confirm.ogg` | `menu_confirm.ogg` | 开局确认、选牌出现、分步目标推进 |
| `bgm/street_alley_tension.ogg` | `street_alley_tension.ogg` | 普通战斗底层循环 48 秒 |
| `bgm/layer_combat_pulse.ogg` | `layer_combat_pulse.ogg` | 与底层同步启动，按压力渐入、渐出，循环 16 秒 |

`CueRouter` 按局、房间实例、序号及激活编号处理重复事件。同批两桶可分别触发，门闩与完成不重响。敌铳缺少独立 Shot 时以锁定和动作确认，保留同帧再次锁定。危险与金反击压低伴奏。西门保留原 siege，换相不重启。暂停与静音期间仍消费事件。

## M8 显示与操作

- [Round2Text.cs](../../Unity/Assets/Runtime/UI/Round2Text.cs) 是双端遭遇词表来源。`python3 tests/ui/words.py --write` 可更新 [hud.js](../../Web/hud.js) 内联表。简中默认，V3 网页可用 `?lang=en`。原生 UI、独立署名页和宿主启动保底提示保持简中。
- 可见字形执行「燧 → 烽火台」「阱 → 机关区」。目标写作「毁掉烽火台」，教学写作「机关区」。原生显式使用 `WatchPlayer.hudFont`，Web 同源加载 `lxgw-neo-zhisong.ttf`。字形检查排除 glyph 0，并检查原生字符串、页面、样式、脚本和 V3 样例。
- 体力、弹药、护心镜与护符分格展示。中部显示目标进度、倒计时、增援、喘气窗口、换相和交互，右侧区分连杀、累计击败和关印。击中、吸收、扣弹、金反击与完成按批次反馈。当前快照没有独立休整计数，按含吸收的重击、掉钥、换相事件推导，并在专项回放中逐帧对照导演状态。
- V3 使用 `jump`、`slide`、`fire`、`use`、`pause`。空格或手柄南键跳，Shift/C 或东键滑，鼠标左键/F 或 RT 开火，E 或 Y 交互，Esc 或 Start 暂停。触摸双键分离，控制区与战场分开，竖屏有空间时 HUD 上移。保留原 V1/V2 的翻滚语义。

## 新增 Unity GUID

共 15 个，含 7 个脚本、2 个目录、6 个音频。路径相对 `Unity/Assets/Runtime/`。

| .meta | GUID |
|---|---|
| `Audio/CueRouter.World.cs.meta` | `20794270a8b84308a5cac17b9ddec151` |
| `Audio/Resources.meta` | `13d49bfbf9d445c1802fa950f481f08e` |
| `Audio/Resources/Wave2.meta` | `e4ccd2378b0d4099b3274ddecbf5e5cd` |
| `Audio/Resources/Wave2/afterimage_whoosh.ogg.meta` | `b4a245344fc34d5f954db35922d7fb2c` |
| `Audio/Resources/Wave2/layer_combat_pulse.ogg.meta` | `2f7b3d7ec5eb47a9b41b1a08b69cc6ef` |
| `Audio/Resources/Wave2/menu_confirm.ogg.meta` | `c898bf2fec144acf9f20856980fed6d4` |
| `Audio/Resources/Wave2/shot_enemy.ogg.meta` | `ec12b6b72572457f9e37219e2e3b5e63` |
| `Audio/Resources/Wave2/street_alley_tension.ogg.meta` | `6b47d78029484d5bb7bdb40f276f61fa` |
| `Audio/Resources/Wave2/talent_pick.ogg.meta` | `97aaf1b83f3c43fb84df1fdef7186270` |
| `UI/Round2Hud.cs.meta` | `fdc439acda084093b8f2b5a2fee1342b` |
| `UI/Round2Text.cs.meta` | `c4a1068c409443f7aa2d99dadb00e2b1` |
| `View/PixelPainter.District.cs.meta` | `676c036b72084029bc6ad7aa77b68da3` |
| `View/PixelPainter.Feedback.cs.meta` | `8a62d46bccfb4673ab8a5069e59a1164` |
| `View/PixelPainter.Threats.cs.meta` | `2d1c07f9f1c34b488608c4d53785a0c7` |
| `View/PixelPainter.World.cs.meta` | `3a64fa8018e44ea28cd7c0b5219efe40` |

## 复验与结果

在工作区根运行。依赖本机盘上的 .NET 10、Node、Playwright Chromium、PyYAML。三个编译目标另需 Unity 引用目录 `UNITY_REFS` 和 `UNITY_INPUT_DLL`。聚合脚本可识别已有的本机工具目录。临时编译工程随测试结束清理，截图和绘制数据只写到构建区。

```sh
export BUILD_SCRATCH_ROOT="$HOME/.build/lone-blade/gf-round2-m7m8"
python3 tests/presentation/verify.py --unity-refs --captures
python3 tests/contracts/verify.py
python3 tests/contracts/verify.py --spatial-tests tests/spatial --with-consumers
python3 tools/unity-web/check-native.py
python3 tools/audit-assets.py
python3 tools/audit-audio.py
python3 tools/unity-web/web.py stage
python3 tools/unity-web/web.py test
python3 tools/unity-web/web.py browser
python3 tests/view-audio/verify.py
node tests/input/browser-input.test.cjs
node tests/input/bridge.test.cjs
node tests/integration/boot-versions.cjs
node tests/content/profile-fixture.cjs
node tests/content/profile-browser.cjs
```

| 验收对象 | 实测结果 |
|---|---|
| [总入口](verify.py) | 含 `node --check Web/hud.js`、[词表](../ui/words.py)、[字形](../ui/font-coverage.py)、[旧 HUD](../ui/ui-fixture.cjs)、[V3 浏览器](../ui/round2.cjs)、下列三组专项。三套 Unity 引用编译均 0 警告、0 错误，每套通过 448 组瞄点与原生卡片、缩放、越界检查 |
| [画面](view/verify.py) | 12,165 tick、12,176 帧、12 次开门、2,728 帧西门二阶段，峰值 316 层、2 个威胁、2 个弹体。第 10 房预热后 36,000 帧，峰值 4 活敌、4 威胁、1 弹体、3 事件、287 层，两个半程当前线程分配均为 0 B |
| [音效](audio/verify.py) | 六项原文件、导入设置、署名、缺项失败、音量、静音与暂停通过。12 房按 1、2、5 tick 分批均有 615 次音效回调，含 328 次己方射击、13 次敌铳、71 次预警及 11 次选牌。36,000 tick 新激活压力场景预热后分配 0 B |
| [原生 HUD](hud/verify.py) | 1、2、5 tick 批次逐帧对照。均有 12 门、11 次有活敌开门、结算 5 印。288 组标签按 TTF 标称字宽适配。预热后静态模型连续构建 36,000 次分配 0 B |
| 字体与文字 | 102 项双端中英词条一致。13 个文件共 581 个不同字符，缺字 0，两个禁用字在可见实现中命中 0。Chromium 检查 488 个非 ASCII 字符，均用 LXGWNeoZhiSong，无回退 |
| 浏览器 | V2 鼠标、触摸各 16 个视口。V3 中英各自覆盖触摸和键鼠加模拟手柄各 28 个视口，含 320×568、分数 DPR、横屏安全区、四指并发、暂停、重连、重复包、减动效。454 条真实 C# 样本走 JS 桥。25 张图集预览，20 张配对同帧 HUD，输出 `frames/` 与 `screens/v3-*.png` |
| 资产与兼容 | 136 GUID、11 YAML、101 引用、9 图集、78 帧。stage 中的 6 个音频和 8 个资源元文件逐字节一致。旧审计工具未直接命中 221 项存量音频，直接引用缺失 0。契约、空间、内容、宿主、存档、旧音画与三难度战役回归通过 |

**验证限制**　`python3 tools/unity-web/web.py build` 在本机未找到所需的 Unity 6000.7.1f1 和 Web Build Support。尚未实测 Editor 导入与首帧、IL2CPP/WASM、真机手柄和扬声器、包体与引擎开销。图集预览由 Chromium 用实际绘制指令复现，HUD 通过真实 JS 和 jslib 配合替代堆及加载器，音频采用录制调用的测试端。分配数据仅针对相应 .NET 测试循环。后续集成须在真实构建中复核以上项目。
