# 《孤锋出关》模块化多会话并行开发架构（Contract v0）

> 基线：`GUFENG_REDESIGN_PLAN.md`（Plastic `/main`，`cs:10`，Unity `6000.7.1f1`）。本文只定义开发组织、文件所有权与冻结接口，不改变基线中的玩法数值；数值冲突时以基线和后续 playtest 为准。所有路径相对 `~/dev/lone-blade`。本文不修改游戏仓库。

## 1. 模块化总览与设计取舍

目标：把基线的 18 个线性里程碑改成 **1 个守门模块 + 5 个可并行模块**。Wave 1/2 同一时刻最多开 6 个写会话（M0 串行守门 + M1–M5 并行），每个会话用独立 Plastic 分支和独立工作区，从 Day-1 起只依赖 `Contract v0`、fixture 和 mock 独立编译测试，不等待其他模块完成。

| 模块 | 会话职责 | 技术栈 / 主目录 | 依赖 Unity Editor | 并行度 | 独立验证 |
|---|---|---|---|---|---|
| **M0 INT** 集成、场景与 Plastic 守门 | `Contract v0`、`WatchPlayer` 组合根、Serialized Assets、`Editor/NativeScene`、`Editor/WebBuild`、`Tools`、合入与 RC | C# Editor、Python、Node；`Core/Contracts`, `Editor`, `Config`, `Prefabs`, `tools/unity-web` | 必须 | 守门写锁全局串行；可开只读 QA 会话 | N/C/E/B/W、分支 review、fresh stage |
| **M1 SIM** Core 战斗与模拟 | 60 Hz 固定 tick、玩家移动/翻滚、`闪身→回铳`、`G/A/S`、西门督将、Attack 几何、Hazard 结算、`Frame`/`SimEvent` 生成 | 纯 C#（无 UnityEngine）；`Core/Sim` | 否 | 高；Wave 1 起独立 | `dotnet` 单测 / 固定种子 trace |
| **M2 CONTENT** 内容、规则与成长 | `RulesCompiler`、`GameRules`/三本 Book、房间/模板/Chunk 组成、奖励与 4 属性/6 relic、floor-heal、profile/difficulty、seed 流 | 纯 C# + Runtime Data 包装 + `Web/profile.js`；`Core/Content`, `Runtime/Data` | 纯逻辑否；`.asset` 校验由 M0 执行 | 高；Wave 1 起独立 | `dotnet`、1000-seed sweep、JSON fixture |
| **M3 UI** 界面层 | HUD（IMGUI + DOM）、标题/暂停/结算/选牌/整备、字体修复、响应式布局、减少闪烁/无震屏/静音、视觉打磨 | C# IMGUI、HTML/CSS/JS；`Runtime/UI`, `Web/hud.js`, `Web/watch.css`, `Web/index.html` | 原生 IMGUI 需要；DOM 用浏览器 | 高；Wave 1 起独立 | 浏览器 fixture + Editor 截图/布局 |
| **M4 INPUT** 交互与输入层 | `InputLatch`、Input System `6.7.0` 键鼠/手柄/触摸、输入优先序、6-tick 翻滚退出缓冲、失焦复位、`Watch.jslib`/`Web/watch.js` 13-float V2 桥 | 纯 C# + Unity Input System + JS/.jslib；`Core/Input`, `Runtime/Input`, `Watch.jslib` | 原生输入/手柄需要；桥用 Node | 高；Wave 1 起独立 | `dotnet`、Playwright 输入 fixture |
| **M5 VIEW** 表现/渲染与音频 | `PixelPainter`、`BattlefieldView` sprite pool、脚底危险预警、金色反击/金币 VFX、P1 atlas（46→78，`tower.png`）、`WatchAudio` 事件路由 | Unity Sprite/Audio + 纯 C# painter；`Runtime/View`, `Runtime/Audio`, `Resources` 原始内容 | 必须 | 中高；Wave 1 起独立 | pose sweep、事件路由单测、staged Editor |

**为什么这样切最优**

- **Core 拆成 M1/M2，而不是一个“Core 大模块”**：战斗模拟和内容/成长是两条不同变更频率的线。M1 只消费编译后的不可变规则和房间计划；M2 不引用战斗内部状态。两者可以同时改而不会争用 `GateRun.cs`，且都留在纯 C# `Assets/Core`，继续适配 `tools/unity-web/web.py test` 的 `.NET` runner。
- **不把 Boss、敌人、Hazard 再拆开**：它们共享 `Attack` 几何、scheduler、activation ID 和 tick 顺序；拆开只会制造跨文件契约和同 tick 顺序争议。M1 内部按文件分层，不按会话拆。
- **不拆桌面/触摸输入**：两端输出同一个 13-float `InputFrame` 和同一个 `InputLatch`；拆开会产生两套优先序和两套失焦语义。Web 端只做采样桥。
- **不拆渲染与音频**：两者共用 `Frame` + `SimEvent` 路由、同一批 P1 资产审批和同一次 `WatchAudio` 验收；目录和文件仍分开，未来需要时可无痛拆成两个会话。
- **不拆 DOM UI 与 IMGUI**：两端共享同一 `HudModel`/20-int 槽位；UI 只消费模型，不读模拟对象。只是 `Web/watch.js` 归 M4、`Web/hud.js` 归 M3，避免一个 JS 文件被两个会话同时改。
- **M0 单写者**：Unity YAML、GUID、`.meta`、场景/Prefab 和 Plastic 合并无法安全并行；把序列化资产集中给 M0，其他会话产出“代码 + 数据 + 资产变更清单”，由 M0 在独占窗口落盘，冲突面从“全仓库”缩到 0。
- **采用绞杀式迁移**：Phase 0 只做行为保持的目录接缝、文件移动和契约骨架；Wave 1 模块在自有目录里新增 V2 API/类型，旧 `GateRun`/`Battlefield`/旧 HUD 路径保持可编译，垂直切片时由 M0 一次性切组合根，随后删除旧路径。不要在第一天重写一切。

## 2. 严格不重叠的文件/目录所有权矩阵

以下是 **Phase 0 完成后的稳态所有权**。Phase 0 由 M0 独占执行行为保持的 seam：

```text
Runtime/WatchInput.cs, BrowserHost.cs        -> Runtime/Input/        （M4）
Runtime/WatchHud.cs, WatchViewport.cs        -> Runtime/UI/           （M3）
Runtime/BattlefieldView.cs, SpriteCatalog.cs -> Runtime/View/         （M5）
Runtime/WatchAudio.cs, SoundBank.cs          -> Runtime/Audio/        （M5）
Web/watch.js                                 -> 输入部分留 Web/watch.js（M4），HUD/屏幕拆到 Web/hud.js（M3）
Web/profile.js                               -> M0 建空壳并在 Web/index.html 挂引用，Phase 0 后交 M2
```

移动 `.cs` 必须连同 `.meta` 一起移动，保留 GUID；移动后 Unity 引用不得断。旧 `Core/GateRun.cs`、`Core/Battlefield.cs`、根目录旧 Runtime 文件在切点前由 M0 锁定，只有 M0 删除/改接。Wave 1 模块只新增 V2 API/类型，旧 `WatchRead/WatchHud`、旧 `Battlefield.Paint`、旧 `WatchHud.Present` 路径保留可编译，等 M0 在切点一次性改接后删除。

| 模块 | 独占写入路径（只允许该模块提交） | 明确禁止修改 |
|---|---|---|
| **M0 INT** | `Unity/Assets/Core/Contracts/**`；`Unity/Assets/Core/GateRun.cs`、`Core/Battlefield.cs`（迁移过渡）；`Unity/Assets/WatchPlayer.cs`；`Unity/Assets/Editor/**`；`Unity/Assets/Watch.unity` 及其 `.meta`；`Unity/Assets/Prefabs/**`；`Unity/Assets/Config/**`（`SpriteCatalog.asset`、`SoundBank.asset`、`GameRules.asset`、`EnemyBook.asset`、`RoomBook.asset`、`RewardBook.asset`）；**所有** `Unity/Assets/**/*.meta`；`Unity/ProjectSettings/**`；`Unity/Packages/**`；`tools/unity-web/**`；`Web/boot.js`；`ignore.conf`；`lock.conf`；`tests/contracts/**`；`tests/integration/**` | 不改各模块的 `Core/Sim`、`Core/Content`、`Core/Input`、`Runtime/{UI,Input,View,Audio}` 业务实现；除非模块 owner 已明确交接，不代替模块改玩法代码 |
| **M1 SIM** | `Unity/Assets/Core/Sim/**`；`tests/core-sim/**` | 不写 `Core/Contracts`、`Core/Content`、任何 `Runtime/**`、场景/Prefab/Asset/meta、Web、tools；不引入 `UnityEngine`、时钟、随机、字符串资源名 |
| **M2 CONTENT** | `Unity/Assets/Core/Content/**`；`Unity/Assets/Runtime/Data/**`；`Web/profile.js`；`tests/content/**` | 不写 `Core/Contracts`、`Core/Sim`、`Config/*.asset`、`.meta`、场景/Prefab、`web.py`；不在 Core 中写显示名、图标路径或音频 key |
| **M3 UI** | `Unity/Assets/Runtime/UI/**`（含移动后的 `WatchHud.cs`、`WatchViewport.cs`，新增 `WatchHudV2.cs`、`BrowserHudHost.cs`）；`Web/hud.js`；`Web/watch.css`；`Web/index.html`；`Web/credits.html`；`assets/font/lxgw-neo-zhisong.ttf` 与 `OFL-LXGW-NeoZhiSong.txt`；`tests/ui/**` | 不写 `Web/watch.js`、`Watch.jslib`（输入桥）、`Web/boot.js`、`Web/profile.js`、`Config/*.asset`、字体以外的 Resources/场景/Editor；不改 `WatchViewport.Field/TryAim` 的冻结签名 |
| **M4 INPUT** | `Unity/Assets/Core/Input/**`；`Unity/Assets/Runtime/Input/**`（含移动后的 `WatchInput.cs`、`BrowserHost.cs`）；`Unity/Assets/Plugins/WebGL/Watch.jslib`；`Web/watch.js`；`tests/input/**` | 不写 `Runtime/UI/WatchViewport.cs`（只读 API）、`Web/hud.js`、`Web/index.html`、`Web/watch.css`、`Config/*.asset`、场景/Prefab/Editor；不改 13-float 顺序 |
| **M5 VIEW** | `Unity/Assets/Runtime/View/**`（含移动后的 `BattlefieldView.cs`、`SpriteCatalog.cs`，新增 `PixelPainter.cs`）；`Unity/Assets/Runtime/Audio/**`（含移动后的 `WatchAudio.cs`、`SoundBank.cs`）；`Unity/Assets/Resources/frames.txt`；`Unity/Assets/Resources/*.png`、`Combat/*.ogg`、`gate_siege_45s.ogg` 的**文件字节**；`assets/art/**` 与 `assets/audio/**` 中经批准的 P1 源文件；`tests/view-audio/**` | 不写任何 `.meta`、`SpriteCatalog.asset`、`SoundBank.asset`、`Config/**`、`web.py`、场景/Prefab/Editor；不使用 `Core/Input` 或 `Runtime/UI` 的可写路径；不在运行时读资源字符串决定规则 |

**共享只读与跨模块规则**

- 所有模块只读：`Core/Contracts/**`（M0 唯一写）、`Unity/Assets/Config/**`、`Unity/Assets/Resources/**`（原始图片/音频只由 M5 写，但 `.meta` 由 M0 写）、`tools/unity-web/**`、`ProjectSettings/**`、`Packages/**`、`Web/boot.js`。M4 额外只读 `Runtime/UI/WatchViewport.cs` 的冻结 API；M1 只读 `Core/Contracts` 的 `TickInput` 契约（`InputLatch` 实现由 M0 组合根调用）；M3/M5 只读各自需要的事件/帧契约。
- **扩展名优先规则**：任何 `*.unity`、`*.prefab`、`*.asset`、`*.meta`、`Editor/**`、`ProjectSettings/**`、`Packages/**` 无条件归 M0。模块即使在自己的目录旁新增 `.png`/`.ogg`，也只能提交源文件或由 M0 连同 `.meta` 一起接收，禁止自行提交 `.meta`。
- 需要跨模块改动时，在自己的分支写 `ASSET_REQUEST.md` 或 `CONTRACT_REQUEST.md`（不提交到共享目录），由 M0 在独立分支处理并广播新 changeset；禁止“顺手改一行”别人的目录。
- **P1 atlas 的例外配对**：M5 独占 `frames.txt`、图片字节、`assets/art/*.clip` 和 `tests/view-audio/atlas-p1.expected.txt`；M0 独占 `web.py` 的 `SHEETS`/`SOUNDS`、`SpriteCatalog.asset`、`SoundBank.asset`、所有 `.meta`。二者在同一资产窗口由 M0 合并成一个 reviewed asset changeset，禁止 M5 直接改 `.asset` 或 `web.py`。

## 3. 冻结接口契约 `Contract v0`（Day-0 Lock）

契约文件位于 `Unity/Assets/Core/Contracts/`，由 M0 在 Phase 0 一次提交并记录为 `<contract-cs>`；之后只有 M0 能改。所有类型放 `namespace Westward.Contracts`，纯 C#、无 UnityEngine、无显示名/资源名、无墙钟/存储。坐标统一 640×360 逻辑像素，脚底坐标为 `(X,Y)`，Y 向下为正。

### 3.1 `InputFrame` / `InputLatch` 与 13-float `WatchReadV2`

```csharp
namespace Westward.Contracts {
  public static class SimTime { public const int Hz = 60, MaxCatchUpTicks = 5, RollExitBufferTicks = 6; }
  public struct InputFrame {
    public float X, Y, AimX, AimY;      // X/Y 移动 [-1,1]；Aim 是 640×360 指针坐标，无效时 0
    public bool Point, Fire, Use, Roll, Pause, Interrupt, UseHeld;
    public sbyte NavEdge;               // 仅按下沿：-1 / 0 / +1
    public byte Pick;                   // 0 无；1..3 直接选牌
  }
  public interface IInputSource { bool TryRead(out InputFrame frame); }
  public enum InputPriority { Interrupt = 0, Pause = 1, Menu = 2, Exit = 3, Roll = 4, Shot = 5, Reload = 6 }
  public struct TickInput {
    public float X, Y, AimX, AimY;
    public bool Point, FireHeld, UsePressed, UseHeld, RollPressed, PausePressed, Interrupt;
    public bool RollExitBuffered;
    public sbyte NavEdge; public byte Pick;
  }
  // M4 在 Core/Input 实现 sealed class InputLatch : IInputLatch
  public interface IInputLatch {
    void Push(in InputFrame raw, bool focusLost); // 每显示帧一次
    void SetRollRemaining(int ticks);             // 每个 sim tick 后写；0 表示未翻滚
    void EnterOverlay();                          // 暂停/菜单/选牌：清 held/edges/累加器
    void LeaveOverlay();                          // 恢复后必须先回到 neutral，旧按住不穿透
    bool TryTick(int simTick, bool overlay, out TickInput input); // 最多 1 tick；FIFO
  }
}
```

- **13-float 顺序**：`0 X, 1 Y, 2 AimX, 3 AimY, 4 Point, 5 Fire, 6 Use, 7 Roll, 8 Pause, 9 Interrupt, 10 UseHeld, 11 NavEdge, 12 Pick`。布尔为 `0/1`；`Use/Roll/Pause` 是按下沿，`UseHeld` 是按住状态；`Fire` 是按住。
- **优先序**：`Interrupt → Pause → Menu choice → Exit → Roll → Shot → Reload`。同一 tick 只允许最高优先项消费 `UsePressed`；打开出口/确认过门的那一次 `Use` 不得同时买牌；`EnterOverlay/LeaveOverlay` 清掉跨阶段残留。
- **翻滚退出缓冲**：当 `SetRollRemaining` 报告剩余 `1..6` 个 tick 时，`RollPressed` 被单次锁存；翻滚结束后的首个合法 tick 以 `RollExitBuffered=true` 发出，不重复消费。失焦/暂停清空锁存。
- **失焦**：`focusLost=true` 立即清空所有 held 与待消费边沿并产生一次 `Interrupt`；恢复后要求所有 held 动作回到 neutral 才重新接收；菜单导航与 `Pick` 仍按真实边沿工作。
- **Web 桥**：`window.watch = { version: 2, read(): number[13], hud(Int32Array(20)), meta(json: string) }`。`WatchReadV2(float* out13)` 仅在 `version===2` 且返回长度 13 时写 `HEAPF32` 并返回 1，否则返回 0 走原生输入；`Watch.jslib` 同步校验长度。DOM 卡片用 `data-pick="1|2|3"`，由 `Web/watch.js` 转换为第 12 槽，UI 不直接改输入状态。

### 3.2 `Frame` 只读模拟快照

```csharp
public enum RunPhase { Title, Combat, ExitReady, Draft, Won, Lost, Loadout }
public enum ActorKind : byte { Player = 1, Gunner = 2, Axe = 3, Shield = 4, Boss = 5 }
public enum ActorPose : byte { Idle, Walk, Aim, Fire, Hit, Roll, Windup, Peak, Strike, Recover, Bash, Thrust, Fall, Down }
public enum AttackKind : byte { GunLine, AxeWedge, ShieldBash, Bayonet, BossGun, FallingFire, BrazierBurn, BarrelBlast }
public enum PropKind : byte { Wood, Brazier, Barrel, Medicine, Ammo }
public enum PropState : byte { Idle, Cracked, Armed, Fuse, Burning, Spent, Broken }
public enum ExitState : byte { Locked, Ready, Open }

public struct FootRect { public float X0, Y0, X1, Y1; } // 左/上闭、右/下开；以 Sim 的 Contains 为唯一权威
public struct ActorView {
  public int Id; public ActorKind Kind; public ActorPose Pose; public int Facing;
  public float X, Y, Hp, MaxHp; public int PoseAgeTicks; public byte Flags; // Invulnerable/CounterArmed/Shield/BossRage
}
public struct AttackView {
  public int Id, OwnerId; public AttackKind Kind; public FootRect Bounds;
  public int LockTicks, TicksToResolve; public byte Stage; public byte Flags; // Windup/Active/Done; Counterable/Danger/Hazard
}
public struct PropView {
  public int Id; public PropKind Kind; public PropState State; public float X, Y;
  public int Durability, TicksRemaining;
}
public struct ExitView { public int Id; public float X, Y; public ExitState State; public bool CanUse; }

public sealed class Frame {
  public int Tick; public RunPhase Phase; public bool Paused;
  public ActorView[] Actors; public int ActorCount;
  public AttackView[] Attacks; public int AttackCount;
  public PropView[] Props; public int PropCount;
  public ExitView Exit;
  public int Room, Kills, RemainingEnemies, BossHp, BossMaxHp;
}
```

`Frame` 是只读呈现契约：数组由 Sim 复用，消费者只能在本显示帧内读，禁止持有引用跨帧。`ActorPose` 是语义姿态，不是 sprite key；`AttackView.Bounds` 是脚底空间几何，预警绘制与伤害判定必须使用同一来源；Prop 状态含 `Fuse/Burning/Cracked` 及剩余 tick；Exit 状态区分 `Locked/Ready/Open`。`Frame` 不包含事件，事件走独立有序流。

### 3.3 `SimEvent` 有序事件流

```csharp
public enum SimEventKind : byte {
  Shot, ShotHit, PerfectDodge, CounterHit, Damage, EnemyDied, ReloadDone,
  PropLit, PropBurst, RoomCleared, ExitReady, DraftOffered, RewardTaken,
  HealApplied, BossPhase, RunWon, RunLost, ProfileAward
}
public struct SimEvent {
  public int Seq;          // 每 run 从 1 单调递增
  public int Tick;         // 60 Hz sim tick
  public SimEventKind Kind;
  public int A, B, C;      // 语义见下表；无值用 0
  public int Value;        // 伤害/数量/tier/剩余 tick
  public byte Flags;       // bit0 Counter, bit1 Fatal, bit2 CriticalPath
}
```

| 事件 | `A / B / C / Value` 语义 |
|---|---|
| `Shot` | A=射手 ActorId，B=武器 Id，C=0，Value=剩余弹药；`ShotHit` 追加目标/命中点信息（A=目标，B=攻击 Id，Value=伤害） |
| `PerfectDodge` | A=攻击者 Id，B=AttackId，C=闪避方式（0 走路/1 翻滚），Value=反击可用 tick 数；同一 AttackId 只发一次 |
| `CounterHit` | A=射手，B=目标，C=原 AttackId，Value=伤害；消耗充能后立即发，不自动开火 |
| `PropLit` / `PropBurst` | A=PropId，B=触发者 Id（可 0），C=activationId，Value=引信/爆炸/火焰剩余 tick |
| `RoomCleared` | A=RoomId，B=district，C=0，Value=active ticks；同一房间只发一次 |
| `ProfileAward` | A=award kind，B=稳定奖励 Id，C=transitionId 位掩码，Value=数额；用于关印/解锁/记录，幂等保存 |

`Seq` 全序：tick 升序，同 tick 内按 Sim 阶段顺序（输入/移动、AI/攻击、命中/危险、清除/结算）；`Seq` 跨 tick 连续。`WatchPlayer` 每次显示帧按序 flush 所有 tick 事件，再画最新 `Frame`；View/Audio/HUD/Profile 都不得截断或重排，Audio 不能因后续 tick 切阶段而丢弃早先的 counter cue。Profile 按 `transitionId` 幂等，重放/重复事件不重复发放。

### 3.4 `HudModel` / `WatchHudV2`（固定 20 个 int 槽位）

```csharp
public enum WirePhase { Title = 0, Combat = 1, ExitReady = 2, Draft = 3, Won = 4, Lost = 5, Loadout = 6 }
[Flags] public enum HudFlags { None = 0, Paused = 1, NearExit = 2, Reloading = 4, HazardLock = 8 }
public static class HudSlots {
  public const int Count = 20, Version = 2;
  public const int Ver=0, Phase=1, Flags=2, Hp=3, MaxHp=4, Ammo=5, Capacity=6,
    Room=7, Enemies=8, Kills=9, RollTicks=10, CounterTicks=11, BossHp=12, BossMax=13,
    Selection=14, CardA=15, CardB=16, CardC=17, Seals=18, Tier=19;
}
public sealed class HudModel {
  public readonly int[] Slots = new int[HudSlots.Count];
  public int MetaRevision; public string MetaJson;
  public void Clear() { /* 填 Ver=2，其余清零，Selection=-1 */ }
}
```

| 槽位 | 定义 | 槽位 | 定义 |
|---|---|---|---|
| 0 | version=2 | 10 | roll 剩余 tick |
| 1 | `WirePhase` 0..6 | 11 | counter 剩余 tick |
| 2 | `HudFlags` bitmask | 12 | Boss HP（无 Boss 为 0） |
| 3 / 4 | HP / max HP | 13 | Boss max HP |
| 5 / 6 | 当前弹数 / capacity（5） | 14 | 选牌高亮 `-1` 或 `0..2` |
| 7 | 房间 1..12 | 15..17 | 三张候选牌的稳定数值 CardId，0 为空 |
| 8 | 剩余敌人（含 reserve） | 18 | 关印余额 |
| 9 | kills | 19 | 难度 tier 0..2 |

`HudFlags` 只使用 bit0–bit3：`1 Paused, 2 NearExit, 4 Reloading, 8 HazardLock`；bits4–7 必须为 0，留待后续。暂停是 flag 而非 phase；`Paused` 叠在原 phase 上。`WatchHudV2` 每次显示帧最多构建一次 20-int 数组，IMGUI 与 WebGL DOM 读同一数组；只有 revision 变化才发送低频 `meta`：

```text
{"rev":3,"mode":0,"tier":1,"ranks":[0,1,0,0],"relics":[1],"unlocked":[5],
 "seals":4,"runTicks":1234,"cause":0,"best":[765,0,0],
 "settings":{"mute":false,"reducedFlash":false,"noShake":false},
 "result":{"seals":3,"counters":2,"kills":8,"timeTicks":765}}
```

- 函数导出：`int WatchReadV2(float* out13)`；`void WatchHudV2(const int* slots, int count)`（`count` 必须为 20）；`void WatchMetaV2(const char* utf8, int len)`。JS 侧 `window.watch.hud` 立即复制传入的 20 个 int（不保留 HEAP 视图），`meta` 只接收上述低频 JSON；禁止每帧 JSON 序列化或整块 DOM 重建。
- 切换前旧 10-float/7-int 桥继续可用；V2 切点必须同时切换 `Watch.jslib`、`Web/watch.js`、`Web/hud.js`、`WatchPlayer`、`RunChecks`、`browser.cjs`、`smoke.cjs`。host 版本不匹配时隐藏旧控件并提示刷新；`UNITY_WEBGL && !UNITY_EDITOR` 边界不得放宽。

### 3.5 `RulesCompiler` 不可变配置数据

```csharp
public enum EnemyKind : byte { Gunner = 1, Axe = 2, Shield = 3, Boss = 4 }
public enum ShapeKind : byte { GunLine, AxeWedge, ShieldBash, Bayonet, FallingColumn, Brazier, Barrel }
public enum CardKind : byte { Stat = 1, Relic = 2, Supply = 3 }
public enum RewardEffect : byte {
  Vitality=1, Damage=2, Tempo=3, Mobility=4, Bell=5, Quickbelt=6, FireWedge=7,
  HeartMirror=8, EchoShot=9, TravelBoots=10, SupplyHeal=11, SupplyReload=12, SupplyWard=13
}
public readonly struct StatBlock {
  public int MaxHp, Damage, FireIntervalTicks, ManualReloadTicks, EmptyReloadTicks,
    WalkSpeed, DepthSpeed, RollCooldownTicks;
}
public sealed class AttackDef { public int Id; public ShapeKind Shape; public int LockTicks, RecoveryTicks, Damage, A, B; }
public sealed class WeaponDef { public int Id, Damage, FireIntervalTicks, ManualReloadTicks, EmptyReloadTicks, NearX, FarX, FarDamage; }
public sealed class EnemyDef { public int Id; public EnemyKind Kind; public int Hp, Speed, PreferRange, BlockedWoodTicks; public AttackDef[] Attacks; }
public sealed class BossDef { public int Id, Hp, PhaseHp, RestTicks; public int[] AboveHalf, BelowHalf; }
public sealed class EnemyBook { public EnemyDef[] Enemies; public BossDef Boss; }
public sealed class ChunkDef { public int Id, Socket; public int[] PropIds; public int[] SpawnSlotIds; }
public sealed class RoomDef { public int Id, District, TemplateId, ActiveTargetSeconds; public bool Fixed; public int[] ChunkIds, Packets, HazardIds; }
public sealed class RoomBook { public RoomDef[] Rooms; public ChunkDef[] Chunks; public int[] FallbackRoomIds; }
public sealed class CardDef { public int Id; public CardKind Kind; public RewardEffect Effect; public int Amount, RankCap, UnlockId, SealPrice; }
public sealed class RewardBook { public CardDef[] Cards; public int[] RelicIds; public int[] SupplyIds; }
public readonly struct HealRule { public int NormalPct, ElevatedPct; public int[] ElevatedRoomIds; }
public sealed class GameRules {
  public int Revision; public StatBlock Start; public WeaponDef[] Weapons; public int[] TierRecoveryPct;
  public HealRule Heal; public EnemyBook Enemies; public RoomBook Rooms; public RewardBook Rewards;
}
public sealed class CompiledRules {
  public int Revision { get; } public StatBlock Start { get; }
  public WeaponDef[] Weapons { get; } public EnemyBook Enemies { get; }
  public RoomBook Rooms { get; } public RewardBook Rewards { get; }
  public HealRule Heal { get; } public int[] TierRecoveryPct { get; }
}
public sealed class ValidationReport { public bool Ok; public string[] Errors; }
public interface IRulesCompiler { // M2 在 Core/Content 实现 sealed class RulesCompiler : IRulesCompiler
  ValidationReport Validate(GameRules rules); // 无 Unity 依赖
  CompiledRules Compile(GameRules rules);     // 校验后复制为只读数组/索引，永不回写资产
}
```

- `CompiledRules` 是 `Contract v0` 的只读结果：以数组 + count/索引暴露，所有 ID 为稳定数值；显示名、图标和音频由 M3/M5 用数值 ID 查表，Core 不出现 sprite/audio 名称。`GameRules` 及三本 Book 在 Unity 侧由 `Runtime/Data/*` 的可序列化包装映射而来；测试侧由 JSON fixture 反序列化到同一纯 DTO。
- 校验至少包含：缺 ID/重复 ID、tick 范围、数值 cap、3 个 district/12 个房间、Boss 阈值、开放 fallback、奖励前置解锁与关印价、非法 shape/effect。`Runtime` 只读 `CompiledRules`；任何运行期修改视为 bug。`CompiledRules.Revision` 与 run 记录绑定，重放要求同 revision。

### 3.6 Mock / Fixture：Day-1 起互不等待

Phase 0 在 `tests/contracts/fixtures/` 固定以下最小夹具，各模块只编译“自己的目录 + `Core/Contracts` + 夹具”，不链接其他模块实现：

| 夹具 | 内容 | 主要消费者 |
|---|---|---|
| `input-v2-13.json` | 13-float 正常/失焦/菜单/选牌/翻滚末 6 tick 样本与期望 `TickInput` | M1, M3, M4 |
| `frame-gunner-lock.json` | 枪手锁定帧：Actor/CounterArmed、Attack 几何、Wood、Exit | M1, M3, M5 |
| `events-perfect-counter.json` | `Shot → PerfectDodge → CounterHit → EnemyDied → RoomCleared → ProfileAward` 的 Seq 顺序 | M1, M2, M3, M5 |
| `hud-20-*.json` | 每个 `WirePhase`、暂停、Draft 三牌、Boss 的 20-int 黄金包 | M3, M4, M5 |
| `rules-min.json` + `seed-room1.json` | 最小 2 房间、3 张牌、G/A 规则与固定种子期望 | M1, M2 |
| `atlas-p1.expected.txt` | 46 → 78 行的期望 key 顺序（M5 产出，M0 应用） | M0, M5 |

Mock 约定：M4 提供 `FixtureInputSource : IInputSource` 回放 `input-v2-13.json`；M1 用 `CompiledRules` 夹具和固定 seed 输出 `Frame/SimEvent` trace；M3/M5 只吃夹具，不启动模拟；M2 用同一 JSON DTO 跑 `RulesCompiler`。Day-1 验证命令模板（Phase 0 产出 `.csproj`/脚本后生效）：

```bash
dotnet run --project tests/contracts/ContractTests.csproj
dotnet run --project tests/core-sim/CoreSimTests.csproj
dotnet run --project tests/content/ContentTests.csproj -- tests/content/fixtures/rules-min.json
dotnet run --project tests/input/InputTests.csproj
node tests/ui/ui-fixture.cjs
BUILD_SCRATCH_ROOT=/path/to/scratch-session python3 tools/unity-web/web.py stage
```

## 4. Unity 与 Plastic SCM 多会话并发安全规范

### 4.1 独占资产、GUID 与 Rebuild

- **M0 独占**：`*.unity`、`*.prefab`、`*.asset`、**所有** `*.meta`、`SpriteCatalog.asset`、`SoundBank.asset`、`GameRules.asset`、`EnemyBook.asset`、`RoomBook.asset`、`RewardBook.asset`、`Editor/NativeScene.cs`、`Editor/WebBuild.cs`、`ProjectSettings/**`、`Packages/manifest.json`、`tools/unity-web/**`。
- **Rebuild Native Scene 只属于 M0**：只在 disposable staged copy 上运行，先 `Validate Native Scene`，再按需 `Westward Watch/Rebuild Native Scene`，再重新打开/验证；**禁止**把 Rebuild 当日常测试，禁止在 live 工作区或模块分支运行。改 `NativeScene.cs` 与场景/Prefab 绑定必须在同一 M0 changeset。
- **移动文件必须带 `.meta` 保持 GUID**；新增文件由 M0 生成 `.meta` 并纳入同一资产 changeset。不得复制旧 `.meta`、手写 GUID 或让 Unity 在多个工作区自动生成后再各自提交。
- **锁**：`lock.conf` 已列 `.unity/.prefab/.asset/.mat/.png/.ogg/.ttf`；M0 在会话开始时确认服务端实际锁状态（`lock.conf` 只是声明，不证明强制）。抢到锁之前不开始改序列化资产；资产批次结束即释放。
- **scratch 隔离**：每个会话设置独立 `BUILD_SCRATCH_ROOT`（外置盘，≥20 GiB 空闲），不要共享 `last-build.txt`、`site/` 或 Unity 项目副本；`web.py stage` 只从当前工作区复制 `Unity/{Assets,Packages,ProjectSettings}`。多个 Unity Editor 只允许打开不同 scratch 副本，不能同时打开同一工作区。

### 4.2 分支与独立工作区

分支从对应基线 changeset 创建，命名使用 `/main/gf-<wave>-<module>`；一个模块一个短生命周期分支，不把 M1 和 M3 混在一支：

```text
/main/gf-m0-contracts                     # Phase 0，M0；基线 cs:10
/main/gf-w1-sim                           # Wave 1 M1
/main/gf-w1-content                       # Wave 1 M2
/main/gf-w1-ui                            # Wave 1 M3
/main/gf-w1-input                         # Wave 1 M4
/main/gf-w1-viewaudio                     # Wave 1 M5
/main/gf-w1-integration                   # Wave 1 M0 合入与切点
/main/gf-w2-*                             # Wave 2 同名模块，从 <slice-cs> 起
/main/gf-final-qa                         # Final QA / RC
```

```bash
cm branch create /main/gf-m0-contracts --changeset=cs:10 -c="Contract v0 + seams"
cm branch create /main/gf-w1-sim --changeset=<contract-cs> -c="W1 Core Sim"
cm workspace create gf-w1-sim /Users/lvziw/dev/westward-watch-gf-w1-sim
cm switch /main/gf-w1-sim --workspace=/Users/lvziw/dev/westward-watch-gf-w1-sim
cm status
cm checkin -c="W1 SIM: fixed tick, attack geometry, dodge/counter"
```

每个并行会话使用独立 workspace（例如 `/Users/lvziw/dev/westward-watch-gf-w1-sim`、`...-gf-w1-ui`），selector 指向自己的分支，不和别人共用工作区。分支创建与合并必须由用户授权后执行；本文只给流程，不创建任何分支。不要初始化 Git 或把 Git 元数据带进 Plastic。

### 4.3 合入 `/main` 的标准流程

1. 会话开始记录父 changeset（Wave 1 为 `<contract-cs>`，Wave 2 为 `<slice-cs>`）；先 `cm status` 确认工作区干净，再拉最新父分支。
2. 模块分支只提交自己所有权内的文件；提交前 `cm status` 自查，禁止把 `Library/`、`Temp/`、`Logs/`、`UserSettings/`、`Build/`、`*.csproj`、`*.sln`、`checks/bin`、`checks/obj`、截图、本地 profile 或 scratch 路径带进去。
3. 通过本模块独立验证 + `python3 tools/unity-web/check-native.py`（若 M0 已提供可运行骨架）；写清 review note：目标、父 CS、影响路径、固定 seed、复现步骤、before/after、测试证据、未做项。
4. M0 review：检查路径越界、`.meta` 缺失/多余、`Contract` 私改、生成文件、禁止目录；一次只审一个 changeset 主题。
5. M0 先合入 `/main/gf-w1-integration`（不是直接合 `/main`）：按 §5 顺序合并，合入后跑 N/C/E/B/W 中适用门禁；冲突只由 M0 解决，模块 owner 不改别人的文件来“绕过冲突”。
6. 资产请求单独开 M0 资产 changeset（P1 atlas/音频/字体/场景）并在 disposable copy 上验证；不要把资产批次混进普通代码合并。
7. 全部模块就绪后，M0 在 integration 分支切 `WatchPlayer`/V2 桥、更新场景引用、移除旧路径，跑完整垂直切片/RC 门禁，再把 integration 以 **reviewed Plastic merge changeset** 合入 `/main`：

```bash
cm merge /main/gf-w1-sim --merge --to=/main/gf-w1-integration -c="Integrate W1 SIM"
cm merge /main/gf-w1-integration --merge --to=/main -c="Integrate W1 vertical slice"
```

8. 合入后在 fresh staged copy 验证，不使用 live workspace。失败时用引用失败 integration 的 inverse changeset 回滚并重测；禁止 reset/rewrite 历史、强推或删分支。

### 4.4 冲突预防清单与禁止事项

- 禁止：一个会话混改多个模块；修改别人的所有权路径；提交 `.meta`/`.asset`/`.unity`/`.prefab`；直接改 `watch.js` 与 `hud.js` 两侧逻辑；手动改 `frames.txt` 而不走 M0/M5 配对批次；绕过 `RulesCompiler` 在运行时改配置；让 View/Audio 调用伤害/推进状态。
- 禁止：`cm switch` 时带未提交修改；用 Plastic 的 undo/force 清理别人改动；把 `git diff --check`/`tools/check-repo.py` 当 Plastic 门禁（它们需要 Git 元数据）；提交 `docs` 旧规划或把 `GUFENG_REDESIGN_PLAN.md` 复制进游戏仓库。
- 冲突预防：先拉父 changeset 再开写；契约变更只能由 M0 在 `gf-m0-contracts` 或后续 `gf-contract-*` 分支做并广播新 CS；模块收到新 CS 后合入自己分支并重跑测试，不允许在本分支“先改一行契约”。
- 同一时刻只允许一个 M0 写会话持有序列化资产/合并锁；其他会话可以继续写各自纯代码与测试，不受阻塞。

## 5. 并行波次排期与依赖图

```text
cs:10
  └─ Phase 0 [M0 only] Contract v0 + seams + fixtures + test skeletons
        └─> <contract-cs>  (Day-0 Lock)
              ├─ W1 M1 SIM ───────────────┐
              ├─ W1 M2 CONTENT ───────────┤
              ├─ W1 M3 UI ────────────────┤──> [M0 /integration] merge queue
              ├─ W1 M4 INPUT ─────────────┤         │
              ├─ W1 M5 VIEW/AUDIO ────────┘         ▼
              └─ W1 M0 integration prep        Vertical Slice Gate + 3-player playtest
                                                        │ <slice-cs>
                                                        ▼
                                         Wave 2 [M1..M5 parallel from <slice-cs>]
                                           ├─ M2 rules/rooms/rewards/profile/difficulty
                                           ├─ M1 S/boss/hazards/scheduler
                                           ├─ M5 P1 46→78 / cues / VFX
                                           ├─ M3 screens / polish / a11y
                                           └─ M4 touch/pad/focus/bridge hardening
                                                        │ M0 asset batch + merge queue
                                                        ▼
                                         Final QA: N / C / E / B / W / D + 10 runs + seed sweeps
                                                        │
                                                        ▼
                                              /main Release Candidate (no auto deploy)
```

| 阶段 | 可同时开跑的会话 | 起点 | 合并/门禁顺序 | 退出条件（Gate） |
|---|---|---|---|---|
| **Phase 0 契约冻结** | M0（唯一写）；其他人只读/准备环境 | `cs:10` | M0 单分支完成：契约、seam、fixture、测试骨架、资产清单模板 | `N/C` + contract tests 通过；旧行为不变；记录 `<contract-cs>`；没有模块提前写自己的代码 |
| **Wave 1 核心并行** | **M0 + M1 + M2 + M3 + M4 + M5**（共 6 会话） | `<contract-cs>` | M0 在 `/main/gf-w1-integration` 按 **M2 → M1 → M4 → M5 → M3** 合入；每步跑模块测试；最后 M0 单次切 `WatchPlayer`/V2 桥并删旧路径 | 每模块独立测试绿；Web V2 13/20 槽位金包绿；固定种子 trace 一致；场景可编译；不要求主分支中途运行新玩法 |
| **垂直切片检查点** | 不新开内容会话；M1–M5 只修切片阻断问题 | `<contract-cs>` | M0 合入 integration → 跑 `N/C/E/B/W` → 3 人无指导试玩 | 首确认即控制，无 child/旧任务；1 条街 + 房间 2 + 三选一 + 木障 + floor-heal；`闪身→回铳`边界 tick；死亡重试；Web smoke 真 WASM；至少 2/3 玩家主动躲线并打出一次金反击。否则停加内容，先改预警/反馈 |
| **Wave 2 内容与表现并行** | **M0 + M1 + M2 + M3 + M4 + M5**（从 `<slice-cs>` 起） | `<slice-cs>` | M2 → M1 → M5 asset batch → M3 → M4；每个 changeset 跑所属测试 + `N/C/E`；资产批次单独 M0 review | 12 房间/3 district/3 普通敌人/Boss/4 属性/6 relic/关卡印/难度/短铳；P1 78 行与批准 cue；完整 UI/可访问性；1000 seeds × 12 rooms 每 tier 无 invalid fallback |
| **Final QA（真机 + WebGL RC）** | M0 主导；M1–M5 按需修复；可加只读 QA 会话 | `<wave2-cs>` | 冻结功能；只接 blocker 修复；M0 跑 `N/C/E/B/W/D`，最后合 `/main` | 10 次完整 standard run 中位 10–15 分钟；参考桌面 60 fps、测试手机可玩 30 fps；键盘/鼠标/手柄/触摸、失焦、刷新/profile、字体字形、音频、授权与署名全部通过；记录未测硬件 |

**合并顺序说明**：M2 先合入让 `CompiledRules`/房间数据可被 M1 引用；M1 再合入锁定 tick 与事件；M4 提供 V2 输入桥；M5 接 `Frame/SimEvent`；M3 最后接 20-int HUD 并做原生/DOM 视觉验收。因为所有权不重叠，顺序主要用于每步可测，不是文件冲突依赖。Wave 2 同一顺序，M0 的任何 P1 资产批次都在独立窗口执行；`endless` 放到 RC 后 `/main/gf-post-endless`，不在关键路径。

## 6. 各模块会话启动简报（Copy-Ready Kickoff Briefs）

> 使用方式：复制对应整段作为 Codex/Astra 会话首条消息。Wave 2 把分支/工作区的 `w1` 改为 `w2`、父 changeset 改为 `<slice-cs>`，其余约束不变。所有会话先读 `GUFENG_REDESIGN_PLAN.md` 与 `GUFENG_MODULAR_PLAN.md`，再读自己的契约文件；不要修改本计划文档。

### 6.0 M0 · 集成、场景与 Plastic 守门会话

```text
你是《孤锋出关》M0 集成守门会话。工作区：/Users/lvziw/dev/westward-watch-gf-m0-contracts（独立 Plastic workspace）；分支 /main/gf-m0-contracts；基线 cs:10。先读 GUFENG_REDESIGN_PLAN.md、GUFENG_MODULAR_PLAN.md 和 Unity/Assets/Editor/NativeScene.cs。
独占写入：Unity/Assets/Core/Contracts/**、Core/GateRun.cs、Core/Battlefield.cs（过渡）、WatchPlayer.cs、Editor/**、Watch.unity、Prefabs/**、Config/**、所有 *.meta、ProjectSettings/**、Packages/**、tools/unity-web/**、Web/boot.js、tests/contracts/**、tests/integration/**。
禁止：改 M1–M5 业务目录；在 live 工作区开 Unity/Rebuild；提交 Library/Temp/Logs/UserSettings/Build、*.csproj/*.sln、截图、scratch；创建/切换分支前未获用户授权。
Phase 0 交付：Contract v0 五个契约文件（Input/Frame/SimEvent/Hud/Rules）+ fixtures；行为保持的 seam 移动（带 .meta 保 GUID）；Web/watch.js→watch.js+hud.js 拆分骨架、Web/profile.js 空壳并在 index 挂 script（完成后 index 移交 M3，profile.js 移交 M2）；测试骨架；记录 <contract-cs>。不要改玩法数值。
Wave 1/2 交付：维护 integration 分支；review 各模块 changeset；按 M2→M1→M4→M5→M3 合入；切 WatchPlayer/V2 桥并删旧路径；应用 P1 atlas/音频/场景资产批次；维护 NativeScene.Validate/Rebuild 与 WebBuild；执行 N/C/E/B/W 门禁；在 fresh stage 复验后合 /main。
验证：dotnet run --project tests/contracts/ContractTests.csproj；python3 tools/unity-web/check-native.py；python3 tools/unity-web/web.py test；python3 tools/unity-web/web.py browser；Unity 6000.7.1f1 在独立 stage 上 Validate Native Scene；有授权时再 Build/Smoke。
验收：基线行为在 Phase 0 不变；契约可被五模块独立编译；合入路径无越界、无孤立 .meta/生成物；每步门禁证据和父 CS 写入 review note；不自动发布/部署。
```

### 6.1 M1 · Core 战斗与模拟会话

```text
你是《孤锋出关》M1 SIM 会话。工作区：/Users/lvziw/dev/westward-watch-gf-w1-sim；分支 /main/gf-w1-sim；父 changeset <contract-cs>。先读基线 §2–§4 与 GUFENG_MODULAR_PLAN.md §2–§3。
独占写入：Unity/Assets/Core/Sim/**；tests/core-sim/**。只读：Core/Contracts/**、tests/contracts/fixtures/**。禁止改其他任何路径，禁止 UnityEngine/墙钟/Unity Random/资源字符串。
依赖契约：TickInput（由 M4 InputLatch 产出，M0 组合根传入）；CompiledRules（ReadOnly）；输出 Frame/SimEvent；HUD 数值由 Frame 派生。
W1 交付：60 Hz 固定 tick、最多 5 tick catch-up、TickInput 消费；玩家移动/翻滚/无敌帧/grace；Attack 几何（枪线、斧楔、盾击）与锁定/结算；走路与翻滚完美闪避+反击充能/2×/免弹药/无视盾/消耗规则；G/A 敌人；统一 scheduler（并发锁定上限、impact 间隔、安全出口检查）；木障/火盆/桶/落火基础；Frame 与有序 SimEvent（Shot/PerfectDodge/CounterHit/PropLit/RoomCleared/ProfileAward 等）；固定 seed trace。W2 追加：S 盾卫、西门督将所有招式/阶段/破阵/连铳、全部 Hazard 链、失败/出口/结算边界、1000 房间逻辑运行测试。
独立验证：dotnet run --project tests/core-sim/CoreSimTests.csproj；固定 seed 边界 tick 与 events-perfect-counter.json 顺序断言；不启动 Unity。
验收：同一 tick 输入序列在 30/60/120 Hz 调度下产生相同 trace；边界 tick（枪线 Y=306 ±8、斧 53/54、翻滚 0–7/8–11/12–15、T+1..T+48、T−8/T−9）通过；Pause/失焦/重试不推进状态；事件不重复；View/Audio 不调用模拟内部。
```

### 6.2 M2 · 内容、规则与成长会话

```text
你是《孤锋出关》M2 CONTENT 会话。工作区：/Users/lvziw/dev/westward-watch-gf-w1-content；分支 /main/gf-w1-content；父 changeset <contract-cs>。先读基线 §2–§4、§5 profile 段与 GUFENG_MODULAR_PLAN.md §3.5。
独占写入：Unity/Assets/Core/Content/**；Unity/Assets/Runtime/Data/**；Web/profile.js；tests/content/**。只读：Core/Contracts/**、tests/contracts/fixtures/**。禁止改 Core/Sim、Core/Input、Config/*.asset、所有 .meta、Editor、场景/Prefab、Web/hud.js、Web/watch.js、tools/unity-web。
依赖契约：GameRules/EnemyBook/RoomBook/RewardBook 纯 DTO 与 CompiledRules；输出给 M1 消费；UI 只按数值 ID 查显示表。
W1 交付：实现 RulesCompiler : IRulesCompiler 的 Validate/Compile 与不可变 CompiledRules；最小 rules-min fixture、两房间、三张牌、floor-heal、固定 seed 流；合法三选一与无重复；W2 追加：12 房间/3 district 模板+Chunk 组成、G/A/S/Boss 数据、4 属性/6 relic/短铳、关印/解锁/二更三更/可选 endless 规则边界、1000 seeds sweep、运行时 profile 规则与 localStorage 适配器（失败/损坏/新版本数据的可见告警，不静默重置）。
独立验证：dotnet run --project tests/content/ContentTests.csproj -- tests/content/fixtures/rules-min.json；1000-seed 同 seed 同 layout/cards/route；node tests/content/profile-fixture.cjs（或等价脚本）。
验收：缺/重复 ID、非法 tick、越界 cap 被 Validate 指名拒绝；编译结果不可变；三选一永远给不同合法项且无合法项时只走补给 fallback；同 seed 同结果；不出现显示名/图标/音效字符串；profile 幂等、不逐 tick 保存。
```

### 6.3 M3 · UI 层会话

```text
你是《孤锋出关》M3 UI 会话。工作区：/Users/lvziw/dev/westward-watch-gf-w1-ui；分支 /main/gf-w1-ui；父 changeset <contract-cs>。先读基线 §2、§5 与 GUFENG_MODULAR_PLAN.md §2–§3.4。
独占写入：Unity/Assets/Runtime/UI/**（含 WatchHud.cs、WatchViewport.cs、WatchHudV2.cs、BrowserHudHost.cs）；Web/hud.js；Web/watch.css；Web/index.html；Web/credits.html；assets/font/lxgw-neo-zhisong.ttf 与 OFL-LXGW-NeoZhiSong.txt；tests/ui/**。只读：Core/Contracts/**、HudModel/20 槽位金包、Web/watch.js、Web/boot.js、Config/*.asset。禁止改 Watch.jslib、Web/watch.js、Web/boot.js、Web/profile.js、场景/Prefab/.meta/.asset。
依赖契约：HudModel + WirePhase + HudFlags + meta JSON；DOM 卡片使用 data-pick="1|2|3"、动作按钮使用 data-action，由 M4 watch.js 消费；不自己改输入状态。
W1 交付：WatchHudV2 原生 IMGUI 与 DOM HUD 同读 20-int；过渡期 `Web/hud.js` 兼容旧 V1 7-int 调用，不破坏旧构建；标题/暂停/结算/三选一/整备屏幕；三段式响应式布局（1×/2×/非整数、横竖屏、安全区、letterbox 拒绝）；字体全部使用 lxgw-neo-zhisong.ttf，移除 Brush 依赖（`web.py` 打包改动向 M0 提 ASSET_REQUEST）；减少闪烁/无震屏/静音设置入口；金色反击提示、危险条纹+收齿、金币计数 VFX 的 UI 规格。W2 追加：全量卡片/结果/整备文案、可访问性、触控 ±44px、视觉打磨、字体全字符覆盖与回退检测。
独立验证：node tests/ui/ui-fixture.cjs（真实 DOM/截图，输入来自 fixture）；在独立 stage 的 Unity 6000.7.1f1 中检查 IMGUI 不挡枪线、三视口居中、点击在 letterbox 无效。
验收：20 槽位金包逐 phase 通过；HUD 不每帧重建 DOM/不每帧 JSON；Draft 三张牌点击/键盘/手柄都能选中且不重复触发；字体覆盖“孤锋出关”及所有中文提示；静音/减少闪烁/无震屏实际生效；UI 不改模拟/不写输入。
```

### 6.4 M4 · 交互与输入层会话

```text
你是《孤锋出关》M4 INPUT 会话。工作区：/Users/lvziw/dev/westward-watch-gf-w1-input；分支 /main/gf-w1-input；父 changeset <contract-cs>。先读基线 §2、§5 bridge 段与 GUFENG_MODULAR_PLAN.md §3.1。
独占写入：Unity/Assets/Core/Input/**；Unity/Assets/Runtime/Input/**（含 WatchInput.cs、BrowserHost.cs）；Unity/Assets/Plugins/WebGL/Watch.jslib；Web/watch.js；tests/input/**。只读：Core/Contracts/**、Runtime/UI/WatchViewport.cs 的冻结 API、Web/hud.js、Web/index.html、Web/watch.css。禁止改 Contracts、Viewport、UI、Config/.meta/场景、Web/boot.js、tools/unity-web。
依赖契约：InputFrame 13-float 顺序、13-float WatchReadV2、WatchHudV2(int*,20)、WatchMetaV2(UTF8,len)、data-pick/data-action；IInputLatch + InputLatch 实现。
W1 交付：InputLatch : IInputLatch（优先序、最多 5 tick、6-tick 翻滚退出缓冲、overlay neutral、失焦清 held+Interrupt、菜单真实边沿）；原生 Input System 6.7.0 键鼠/手柄绑定；BrowserHost V2 13-float 与 HUD 20-int 桥；过渡期保留 V1 `WatchRead/WatchHud` 与 10-float 采样，切点由 M0 切 V2；Web/watch.js 输入采样、触摸摇杆/按钮、指针捕获取消、失焦/页面隐藏复位、pad 断开重连、Pick 1..3；browser fixture 更新。W2 追加：触摸混合键鼠/手柄、旋转/工具栏、多指、denied gamepad、版本不匹配提示与 V1 cutover 清理。
独立验证：dotnet run --project tests/input/InputTests.csproj；node tests/input/browser-input.test.cjs（fake heap + Playwright，驱动真实 jslib/watch.js）；如可编译 stage 项目，跑原生输入冒烟。
验收：13 值 round-trip 与 20 槽位计数精确；失焦后所有 held 为 0 且仅产生一次 Interrupt，恢复需 neutral；roll 末 6 tick 缓存单次生效；开场门 Use 不买牌；同一帧只有一个输入 owner；控制器断开重连不粘键；Web 与原生输出同一 TickInput 顺序。
```

### 6.5 M5 · 表现/渲染与音频层会话

```text
你是《孤锋出关》M5 VIEW & AUDIO 会话。工作区：/Users/lvziw/dev/westward-watch-gf-w1-viewaudio；分支 /main/gf-w1-viewaudio；父 changeset <contract-cs>。先读基线 §4、§5、§6 与 GUFENG_MODULAR_PLAN.md §2–§3.3。
独占写入：Unity/Assets/Runtime/View/**（含 BattlefieldView.cs、SpriteCatalog.cs、PixelPainter.cs）；Unity/Assets/Runtime/Audio/**（含 WatchAudio.cs、SoundBank.cs）；Unity/Assets/Resources/frames.txt 与 *.png/Combat/*.ogg 文件字节；批准范围内的 assets/art/**、assets/audio/**；tests/view-audio/**。只读：Core/Contracts/**、Config/*.asset、所有 .meta、web.py、场景/Prefab/Editor。禁止改 Config/.asset、web.py、.meta、UI、Input、Sim、Content。
依赖契约：Frame 的语义姿态/脚底几何/Prop/Exit；SimEvent 有序流；HudModel 仅用于数值叠加（若需要）；CompiledRules 不进入运行时表现。
W1 交付：提取 PixelPainter（从 Core/Battlefield.cs 迁移语义，保持 sprite pool/排序/翻转/负 Y/PPU=1），旧 `Battlefield.Paint(GateRun)` 过渡保留；BattlefieldView 新增 Frame 路径：脚底危险预警（先于角色、木障上方重复端帽）、金色反击/命中/硝烟/落火、血条/弹药/出口旗；WatchAudio 新增 SimEvent 路由（enemy_warn 优先、shot/counter/reload/PropLit/RoomCleared/ProfileAward/音乐切换），旧 `Sync(Phase, GateRun)` 过渡保留，静音来自 settings；事件可回放不重复触发。W2 交付：P1 atlas 46→78 行、tower.png、批准 cue 导入、pose/clip 全扫、音频试听与循环检查、未来 3D 视角仅通过同一 Frame/Events 契约保持可替换。
独立验证：dotnet run --project tests/view-audio/ViewAudioTests.csproj（Semantic→sprite key、事件→cue、缺 key 报错）；在独立 stage 的 Unity 6000.7.1f1 跑 pose sweep、原生视觉/音频检查；P1 变更交 M0 通过 web.py stage/check-native.py。
验收：PixelPainter/View 不调用伤害或推进状态；同一 seed trace 在有/无 View 时一致；危险几何与 Sim 的 AttackView.Bounds 同源；没注册的 sprite/cue 立即指名失败；P1 恰为 78 行（含 8 个完整 sheet 与 tower），标题/中文无缺字；音频不因多 tick catch-up 重播/漏播，静音与 Boss 80s 结束不依赖音频计时。
```
