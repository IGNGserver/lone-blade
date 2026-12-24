# M8 原生 HUD 接线与验证

保持现有场景的 V1 和 V2 入口。M0 切换到 V3 时，复用同一个 `WatchHudV2` 组件和原卡片热区，停用场景中的旧 `WatchHud`。每个会话建立一个 [Round2Hud](../../../Unity/Assets/Runtime/UI/Round2Hud.cs)，在完整批次结算、存档授印之后和 `sim.ClearEvents()` 之前运行。先按 [M6 约定](../../input/M6_HANDOFF.md) 调用一次 `input.SampleV3`。以下代码使用已有的会话值。

```cs
HudModel model = sim == null || loadout
    ? builder.Menu(data, loadout, tier, saved.seals, cursor, rules.Start.MaxHp)
    : builder.Build(sim, data, saved.seals, cursor);
presenter.PresentV3(model, input);
```

- `data` 为 [WatchMetaV3](../../../Unity/Assets/Core/Contracts/HudContracts.cs)。重试改变 `data.run`。档案、设置、等级或装备变化时更新 `weapon/bestRoom/clearedTier/ranks/relics/best/unlocked/settings` 并增加 `data.rev`。传入实际档案余额。HUD 不写档，不操作时钟，不清事件，不缓存模拟借出的数组。
- 输出沿用 32 槽，含实际滑铲冷却、活敌、交互候选和目标状态。HUD 从 Sim 填充 `room`、`roomKey`、`cause` 和终局 `result`。选牌光标来自 Sim，其他菜单光标由宿主维护。只在下次构建前使用返回的模型。
- 低频 JSON 的发送修订独立递增。档案字段每次随包保留。下表的附加字段仅用于展示，不写入档案。M6 按修订发送，断线后重发同一份元数据再传 HUD。重连应复用构建器以保留事件观察窗口。宿主拒包时走 M6 的中断流程。
- 以局次和序号聚合伤害、护具、实际扣弹、连杀、金反击命中、目标完成。反击就绪读剩余 tick，金弹不扣弹。首次同步、重复批次和暂停不补播。
- 原生 IMGUI 的字号和字形来自场景 `WatchPlayer.hudFont`。WebGL 的 TTF 由网页加载。中文词表见 [Round2Text.cs](../../../Unity/Assets/Runtime/UI/Round2Text.cs)，Web 内联投影由 [words.py](../../ui/words.py) 验证。原生默认简中，英文词表供 Web 可选语言使用。

| 附加字段 | 含义 |
|---|---|
| `pressure` | 0 常态，1 喘气窗口，2 有待成形的增援，3 西门换相休整。M4 的 `Director.Rest` 未作为正式快照发布，显示端利用重击原伤害含吸收、关键目标掉钥和换相事件推导窗口，分别采用 75、90 和事件给出的 tick。喘气不表示已预约攻击消失 |
| `bossPhase` | 0 无，1 一阶段，2 二阶段。读取演员第 3 位标记和换相事件。半血时先等已承诺的招式结束 |
| `teach` | 0 无，1 机关区，2 前后移步，3 跳过滚木。取面向玩家且尚未生效的对应预告中最早的一项 |
| `mirrorSaved`、`wardSaved` | 当房各格实际吸收数值。仅在该格对应的消耗沿播放 |

## 回归

工作区根下使用 .NET 10 和项目约定的本地构建区。可选 `HUD_TRACE` 指向构建区内的输出文件，供 [Web 实测](../../ui/round2.cjs) 消费。测试只在构建区创建临时项目。

```sh
python3 tests/presentation/hud/verify.py
python3 tests/ui/words.py
python3 tests/ui/font-coverage.py
python3 tests/presentation/verify.py --unity-refs
```

[HudChecks.cs](HudChecks.cs) 使用 [M4/M5 的十二房输入](../../core-sim/Round2Checks.cs)，以 1、2、5 步批次核对目标、开门、重试、反馈、两阶段和授印，逐显示帧比对测试程序集暴露的 `Director.Rest`。选项和初始档案为测试值。单独在注入场景验证护具吸收、暂停与同批掉钥。重复投影分配数字仅描述预热后的 .NET 未变化模型循环。

[DrawProbe.cs](DrawProbe.cs) 在测试中记录实际 IMGUI 标签调用并核对绑定。校验器读取内置 TTF 的 cmap 和 hmtx 核对非零字形、标称宽度和矩形。测试中的 WebGL 路径用 M6 端口替身检查唯一发送。Unity 引用程序集编译、真实 Editor 首帧、设备字形栅格和 WASM 运行是独立的验收项。
