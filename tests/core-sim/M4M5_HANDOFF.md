# 《孤锋出关》Round 2 · M4 战斗与 M5 目标导演

Plastic 分支 `/main/gf-round2/m4m5`，从 `cs:45` 开始。只签入本任务分支。M0 保留正式场景的 Revision 2、V2 桥和存档。以[方案](../../docs/gufeng-plans/GUFENG_ROUND2_PLAN.md)、[契约](../integration/M0_HANDOFF.md)、[运动和机关](../mechanisms/README.md)、[输入](../input/M6_HANDOFF.md)、[地图](../content/M2_HANDOFF.md)为依据。

## M0-INT 接线

[CombatSim.World.cs](../../Unity/Assets/Core/Sim/CombatSim.World.cs) 提供 `Round2Setup` 和 `IRound2Rewards`。V3 必须显式传入 setup，不接受旧的 layout、draft、campaign 参数。旧版 `ICampaign` 未变。可直接对照 [Round2Checks.cs](Round2Checks.cs) 里的 `Ledger` 和 `New`。

```cs
var rules = new RulesCompiler().Compile(CampaignRules.CreateRound2());
uint run = unchecked((uint)seed);
var setup = new Round2Setup(
    new Round2Planner(rules, run, tier), ledger, RouteProof.TryTraverse,
    CampaignRules.Reinforcements, CampaignRules.ThreatCost, CampaignRules.ProgressSupply,
    room => SeedStream.For(run, 0, 0, room, StreamId.Director).Index);
var sim = new CombatSim(rules, seed, tier: tier, round2: setup);
```

- `ledger` 是组合根持有的单局 `RunRewards` 适配器。传实际武器和解锁表。`ShotDamage(distance)` 用 `counter=false`，加倍和对齐由 Sim 处理。`TryEnter` 成功才进下一房，宿主不再加血、补弹或二次发牌。示例用于正常 1–12 房战役。
- `IRoomSource.Open` 每次入房调用一次。`sim.Blueprint` 借出只读地图。V3 不读旧 Packets。运行时角色、目标、机关和导演均按房次重建，保留局内激活号、事件序号、奖励和印。普通增援使用独立导演流，标记与活敌共同占席。
- 由 SliceSession 持有时钟，每显示帧只 Push 一次 `InputLatch(3)`，每步设 `CanExit`。中断、选牌和恢复时清队列并等待回中。Step 后按 Seq 消费完整事件批，最后一次 ClearEvents。`RunWon` 后同批仍有 3 印。档案只消费 `ProfileAward`，不按击杀数、门或 `ObjectiveDone` 补发。重试新建 Sim、规划器和账本。
- 只在 `Play` 内推进。M3 提交上步命令，M1 移动，M5 交有界出生意图，M4 预约、玩家开枪、按接触分数时刻及激活号结算。已离手的抛弹保留，未发出的直击取消。整批伤害后确认反击，再判死亡、推进目标、换相或开门、提出增援。`Publish` 仅发布快照。V3 不调用旧波次与旧平面伤害路径。

## M7 和 M8 读取约定

| 数据 | 读取方式 |
|---|---|
| `Frame.World` | 只用各 Count 内的条目，借用到下一步。以房次、EntityKind、Id 关联。BodyView 中的坐标和高度均为 1/256 像素。ActorView.Y 已投影。支撑和接影分开 |
| 演员 | `Frame.Actors` 只含玩家与活敌。`sim.EnemyId(actorId)` 返回敌书 ID，5 和 6 借用 Axe、Gunner 外观。关键标记看 `Objective.Critical`。ExitReady 时存活者冻结并脱离机关乘客，可淡出，不再开火或计击杀 |
| 目标 | 现有契约没有目标物数组。`World.Bodies` 附带 Objective 灯、Prop 破坏物、Pickup 令牌和钥匙。灯高 0 表示已点亮。Prop 耐久另读 `Frame.Props`，用房号决定锁、车、烽火台。补给 Pickup 10000 对应 Medicine 或 Ammo。守区范围读 `Blueprint.Objective.Zone` |
| 预告与弹体 | 用 `World.Threats` 的 Bounds、MinY、MaxY、Path、ClipPoint、StartTick、EndTick。直枪可斜射。Segment 和 Falling 预告为全程，生效后为当步。Ballistic 为发射初态和重力，实际位置看 `Projectiles`。`Frame.Attacks` 和旧 `Markers` 只用于旧入口。出生预告读 `World.Spawns`，换点会换 ReservationId |
| 瞄准与交互 | 只画 `World.Aim`，被挡时 Target 为空，BlockedBy 与 Impact 是首个遮挡。`World.Interaction` 只给一个候选，普通交互在松开时复核 Sequence 和目标。射击组合取消松开动作，出口需要新的确认沿 |
| HUD | 8 为活敌数，10 取 `CooldownTicks`。守区 Done/Required 从 0/1 到 1/1，倒计时取 RemainingTicks。Defenses、Combo、ComboTicks 读 World。连杀窗 150 tick。Feedback 依完整事件批去重。`PerfectDodge` 的 C 为步行 0、滑铲 1、跳跃 2。新事件 18–23 按 M0 常量分派 |

## 实跑证据

[完整战役](Round2Checks.cs) 由 M2 路线生成输入，经 M6 V3 锁存器、公开 Step 和真实奖励账本。没有跳房、改血或直接推进目标。点灯补松开沿，破坏物持续开火，钥匙持有者靠点射击杀，西门按预警换道。每局 12 次目标完成、12 次主动出门、11 次选牌与过门治疗、1 次换相、5 印。

| 难度 | 种子 | 武器 | 战斗及出门 tick | 击杀 | 金反击命中 | 有活敌开门 |
|---|---|---|---:|---:|---:|---:|
| 一更 | 20261222 | 1 | 12165 | 27 | 7 | 11 |
| 二更 | 20261223 | 1 | 12243 | 29 | 8 | 10 |
| 三更 | 20261224 | 1 | 12192 | 27 | 8 | 11 |
| 三更 | 20261224 | 短铳 | 11939 | 28 | 8 | 11 |

[专项注入](Round2Arena.cs) 只编入测试。以下断言独立于整局成绩。

- [战斗](Round2Combat.cs) 同线站立扣 15，T−8 至 T 主动出带或跳离可得金，提前离开安全无金。滑铲年龄 0/7 与 8/11 区分，受伤取消整批反击。全宽全深、高至 200 的 T=67 威胁，滑铲冷却 81 时返回 `BookingRefusal.NoEscape`，可滑时通过，延长 24 tick 再拒绝。
- [房间](Round2Rooms.cs) 守区离开宽限 90，掉坑救援、钥匙与拾取死亡、同层门、开门保桥、火盆重告、连桶扣车 20、初次补给、关键席恢复。第 60 tick 预留，第 105 tick 被占换点，第 150 tick 才兑现，30 tick 内不起手。
- [西门](Round2Duel.cs) 斧手上檐、盾卫留地面。M2 督将不能跳，实测搭乘 15 号面至 Y=32。低刺后 15 tick 无二次伤害，半血不截伤，休整 60，连铳按 54 和 48 两次锁定。冲突重试仍给完整预告。落火借伤 25，连铳中击杀清场，同归于尽判负。M3 滚木接地扣 10、跳过无伤。
- [回放与长驻](Round2Replay.cs) 1,000 个代表房次直接选房，每房 240 tick，30/60/120 Hz 逐步比对身体、面、机关、目标、威胁、命中事件和预留，摘要 `414793F81D0F3036`。第 10 房免伤驻留预热后 36,000 tick，峰值 4 敌、1 标记、4 威胁、1 弹、每 tick 3 事件，逐步清事件，两个半程当前线程分配均为 0 字节。另一组免伤持续击杀 36,000 tick 共 256 次成形、254 次击杀，仅一次补给、零印。数据限本机 .NET 测试循环。

## 验证与限制

在仓库根沿用 [M0 工具链](../integration/M0_HANDOFF.md)，用独立本机构建目录。`tests/core-sim/verify.py` 是本组唯一运行入口，递归包含 Contracts、Spatial、Sim、Content、Input 并定义 `M4M5_INTEGRATION`。契约独立消费者不定义该符号，仍单独验证 Sim 不依赖 Content。

```sh
python3 tests/core-sim/verify.py
python3 tests/contracts/verify.py
python3 tests/contracts/verify.py --spatial-tests tests/spatial --with-consumers
python3 tests/mechanisms/verify.py
dotnet run -c Release --project tests/content/ContentTests.csproj -- tests/contracts/fixtures/rules-min.json
node tests/content/profile-fixture.cjs
node tests/content/profile-browser.cjs
python3 tools/unity-web/check-native.py
python3 tests/ui/font-coverage.py
python3 tools/audit-assets.py
python3 tools/unity-web/web.py stage
python3 tools/unity-web/web.py test
python3 tools/unity-web/web.py browser
```

以上通过。旧 Sim 25 项，1,000 个种子每档显示频率 2,169,794 tick。M1 170 项，M3 1,587 项，M2 三档共 36,000 房次正常回退 0，强制保底 36 组。121 GUID、11 YAML、101 引用、78 帧、9 图、400 网页字符零缺字。历史资产脚本静态引用计数为 0。另通过 M6 输入和浏览器桥、UI、音画、地图，以及 Unity 引用程序集下 Editor、WebGL、Standalone 编译与各 448 点投影。

预约最多预测 420 tick，保留 12 tick 反应时间，检查到稳定落地。预测依据当前机关状态与已承诺轨迹，不预知玩家后续拉杆、踩板和手动引爆。拒绝依赖未证实弹板落点的方案。自动新预告可先撤销再完整重告。对未知拓扑不授予敌人额外跳跃能力。现有 AttackKind 没有全部新死因，M0 若需区分滚木、低冲和抛弹等死亡文案，需协调扩展。

本机 `web.py build` 缺少获许可的 Unity 6000.7.1f1 和 Web Build Support。浏览器使用模拟加载器，正式入口仍走旧战役。未验 V3 场景、Editor 导入、IL2CPP、真实 WebGL、实体设备、音画联调与盲测。

## 元文件与回退

下表路径相对于 `Unity/Assets/Core/Sim`，每项新增同名 `.meta`。既有 GUID 不变。

| 脚本 | GUID |
|---|---|
| Aiming.cs | `01cc68ab0bfe4b2593c70861994ec78f` |
| Attack.Settlement.cs | `0924ebad133847d08c3a615f4f50fbd1` |
| Attack.World.cs | `7c9a2164ffd44848b475d115b5a421f9` |
| CombatSim.World.cs | `08c33d291f7c43409d0e8b6f9960f771` |
| Director.cs | `ab3faa3970dd479aa0e368259709330c` |
| Navigation.cs | `969d7ca73fce4ce0b5264b210e14e827` |
| Objectives.cs | `8434df9ff03a4abeaec2f8425e62428b` |
| Player.World.cs | `d8ac88988808426b9f6f6307e221c73e` |
| Scheduler.World.cs | `95a67cf4b40244babecacd67d4383f77` |

用以下命令核对签入号与路径。回退可保持原 Revision 2 入口。需要撤销源码时，仅逆向本变更集中的 Sim、测试和配套元文件，保留其他模块和档案，复跑上述检查。

```sh
cm find changeset "where branch='/main/gf-round2/m4m5'" --format='{changesetid} {branch}' --nototal
cm diff br:/main/gf-round2/m4m5 --repositorypaths --format='{status} {path}'
```
