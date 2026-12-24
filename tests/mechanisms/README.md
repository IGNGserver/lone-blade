# Round 2 M1 + M3 回归与接入

基线为 Plastic `/main/gf-round2` 的 `cs:38`。开发分支为 `/main/gf-round2/m1m3`。沿用 [M0 交接](../integration/M0_HANDOFF.md) 和 [方案 §2–5、§8、§11](../../docs/gufeng-plans/GUFENG_ROUND2_PLAN.md)。本组证据来自合成房和纯 Core 回放。没有切换正式入口、规则修订或存档。门禁 B、C 仍需跨模块集成。

## 回归入口

在仓库根执行。使用 M0 的 .NET 10、C# 9、PyYAML、Playwright 工具链，将 `BUILD_SCRATCH_ROOT`、`DOTNET_CLI_HOME` 和 NuGet 缓存放在工作区外的独立本地目录。本次用 `~/.build/lone-blade/gf-round2-m1m3`。

```sh
python3 tests/contracts/verify.py
python3 tests/contracts/verify.py --spatial-tests tests/spatial --with-consumers
python3 tests/mechanisms/verify.py
python3 tests/core-sim/verify.py
python3 tools/unity-web/check-native.py
python3 tests/ui/font-coverage.py
python3 tools/audit-assets.py
python3 tools/unity-web/web.py test
python3 tools/unity-web/web.py browser
```

- [SpatialTests.cs](../spatial/SpatialTests.cs) 只引用 Contracts 和 Spatial。读 [输入](../contracts/fixtures/v3/input-jump-slide.json) 的 Expected 意图、[平台](../contracts/fixtures/v3/platforms.json)、[锁定几何](../contracts/fixtures/v3/locked-geometry.json)。170 条断言通过。短按峰值 4,768 子像素，第 22 步回地。满跳 13,984，第 38 步回地。连续 5 个起跳时机跨越 42 像素净缺口并停稳，110 像素缺口失败。种子 1–1,000 各 120 步，反转面顺序逐步相同。平台样例的空 SafeRoute 不构成整房证明。
- [MechanismTests.cs](MechanismTests.cs) 经 [独立运行器](verify.py) 复用 M0 编译函数，合编 Contracts、Spatial、Sim。1,587 条断言通过。[连锁](../contracts/fixtures/v3/mechanism-chain.json) 第 96 步命中，第 97 步激活 51，130 步爆炸，131 步激活 52。两对重复投递、因果 50 和发起者均核对。覆盖 14 类机关、运动接入、多人占用、防夹、危害遮挡、延迟破坏、非法输入、输出续读和换房。预热后的单计时器空房 60,000 步本机分配 0 字节。该数字只描述测试循环。
- 旧 Sim 25 项通过，1,000 个种子三种显示频率各 2,169,794 tick。旧 Content 三档 36,000 房次无回退。Web 核心旧战役三档分别为 17,190、18,298、19,430 tick。浏览器回归用模拟加载器连接 .NET 核心。原生检查 106 GUID、11 YAML、101 引用通过。字体、资产检查通过。引用程序集下 Editor、WebGL、Standalone 三档编译无警告无错误。机器缺获许可的 Unity 6000.7.1f1 和 Web Build Support，`web.py build` 未产出 WASM。未验真机、Editor 导入、Play、IL2CPP 或 V3 实战。

## 接线示例

```cs
var space = new Westward.Spatial.SpatialQueries();
var locomotion = new Westward.Sim.Locomotion(space,
    Westward.Spatial.SpatialQueries.Shadow, Westward.Spatial.SpatialQueries.Trace,
    Westward.Spatial.SpatialQueries.CanMove);
var devices = new Westward.Sim.Mechanisms(roomInstance, blueprint, locomotion, nextActivation);
```

### M2 地图与路线

- `ISpatialQueries.StepBody` 每次只走一个 60 Hz tick。X/Z/Y、相机、Bounds、Travel、Velocity 以 1/256 像素为单位，MotionSpec 的三个水平速度字段用像素/秒。输入 X/Y 是移动 X/Z。方向先限单位圆再量化，余数保留在 BodyState。每条边连续传回完整状态。起跳沿只发一次。脚点合法范围 X 25–615、Z −13–12，未支撑且低于 −64 像素报 OutOfBounds。
- 面 ID 必须正且唯一，0 留空。实体面厚度为正。落地按相对穿越时刻和 ID 决定。脚底半宽 5/2 只用于支撑及实体碰撞，受击不扩 XZ。滑姿受击高 20，实体通道保留 42 站立净空。单向面与挡弹属性独立。StableTicks 至少 12 后，由调用方证明锚点可达且短窗安全才调 `Locomotion.Remember`。落坑救援、扣血、无敌和死亡由 M4/M5 判定。
- 每房最多 64 个机关、128 条连线、8 跳。机关与连线分别按 ID 排序。桥、砖必须指定面且独占执行器，一面可另挂传感器。Area 是初始世界 XZ 作用区，随绑定面平移。危险区要求非空，Origin 为初始位置。桥和飞行物 Travel 是总位移，弹板 Travel.Y 可覆盖起速 1,920。桥正向终点定义为通路打开。桥默认 60 步到位，释放后 90 步回程。砖 30 步裂纹、15 步后消失、180 步后尝试安全复位。计时周期由 PeriodTicks 显式配置，正值从入房步起算。多孔箭墙用多实例及 Timer 延迟连线分列。
- 桶/盆/滚木/箭墙/落砖/落火预告下限分别为 33/36/42/48/54/84。滚木默认按 100 像素/秒换算时长，箭默认 30 步，落物默认 24 步。桶高 36，火区和滚木高 12，箭以 Origin.Y 为中心上下各 2，落物高 10。除桶和火盆外危险初值 10 伤害。泥水移动 80%，松手最多漂 4 步。烟内辅助距离减半。这些初值供样板房调校。
- 静态路线直接用 Spatial。动态路线须回放同一套机关、接触和运动适配，M0 组合根可注入回放器。Content 独立编译不引用 Sim，不能用独立近似公式代替动态边。M2/M4 接入时需在其独立工程纳入递归 Spatial。旧 core-sim 仍只编译顶层 Sim 和 Contracts。

### M4 战斗与 M5 房间

1. 每房新建实例，传入全局正整数激活号分配器 `Func<int>`。暂停时不推进。以完整的上步存活 BodyView 调 `Advance(tick, due, actors)`，或用 `IMechanismStep.BeginTick` 和足够大的面输出，后者沿用上次 Observe 的乘客。二选一。首步可用局内绝对 tick，此后连续。外部 due 的 EffectiveTick 必须等于当步。Snapshot 及其 span 只读到下一步。TopologyVersion 变化需重查导航边。
2. 每演员保留 BodyState 和 MotionMemory。用 `InMud`、`Locomotion.Step`、`Bounce(ref result)`、`View`，再把所有演员交 `Observe` 一次。滑铲计数含当前步，从 16 到 1。前 12 步用 Protected。取消保留冷却。落地缓存下步积分，弹板先清缓存。末 6 步缓存的开火只兑现一次，Step 的 fire 仍须过武器规则。中断清缓存，死亡和换房重建状态。
3. Hit、Interact 调 `Signal`，无对应连线时直接请求激活。Enter/Occupied 在首人进入时发，Leave 在末人离开时发。压板配 Hold 和 Release 两条连线。显式锁高于压力、高于周期。命令的激活号、目标和生效时间一经生成不可改写。同一因果向下传 Instigator，新链最早下一步。内部 pending 自行消费，Pending 只供观察。
4. `Collect(snapshot, requests, output)` 接未来命令，返回本页 Threat 数。输出可按 Count 预分配，容量不足则用空 requests 续读到 Remaining 为 0。未读完不得推进。预告和实弹每步重取。先用纯 Query 预测及按分数时刻、激活号排序，再对已选目标调用一次 `TryDamage`。它会占用命中或节流记录，只返回请求。桶对敌 50、对己 20，火盆 8 且同一目标隔 30 步。火楔要核实 Instigator 为玩家。免伤、HP、击杀、奖励、Seq 和事件只由 M4 结算。可破坏静态掩体调用 `BreakCover`，下一步才撤销挡弹和支撑。
5. M4 按 Landed 和 `View(index, out changed)` 产生 M0 的两种事件。M5 在当步死亡优先裁决后调用 `OpenExit` 停止危险、保桥并安全恢复砖。离房释放整个实例和动作记忆。

### M7 显示与 M0 契约缺口

- 用 Project 投影，Shadow 从脚点向下找最近接影面。SupportId 与 Shadow.SurfaceId 独立。0 不画完整接影。镜头、脚点、命中点和截点只在绘制时吸附到整像素。
- Stationary 按发布的 XZ 危险带和高度区间判定。朝左采用镜像半开区间。斜枪可给 Path.Start/End，MinY/MaxY 取起点高度带。Segment/Falling 的端点是当前一步的轨迹，Ballistic 从发射初态按重力先行计算。飞行预告给整条路线，生效后换成当步轨迹。用 BlockedBy 和 ClipPoint 截断。面与投射物按稳定 ID 关联，禁止由屏幕位置倒推判伤。
- M0 的 ISpatialQueries 尚无接影、射线、防夹入口，本次用三个委托注入。同一空间实现可直接传方法组。IMechanismStep 尚无乘客、接触、伤害请求、视图及续读游标，扩展在具体类型上。BodyView 无各演员半宽，防夹采用玩家半宽和实际高度。MotionMemory 承载额外漂移与开火缓存。M0 统一决定是否纳入共享契约。未修改 Contracts。

## 文件与回退

下表每项都有同名新增 `.meta`，路径相对 `Unity/Assets/Core/`。

| 资源 | GUID |
|---|---|
| Spatial | `d7da091622a6472b89a3caab28aeccfb` |
| Spatial/Hits.cs | `5109efb8145b4a009ce13285ca590efe` |
| Spatial/Motion.cs | `84ada44e6d99444f83c1b3043beed1b2` |
| Spatial/SpatialQueries.cs | `c16e7106de2848cb989c2bcb26d86bc6` |
| Sim/Locomotion.cs | `7632f8beb8894bcb91755da307002f42` |
| Sim/Mechanisms.cs | `c9df59bbe72544d2b7ab7b714793dc03` |
| Sim/Surfaces.cs | `db12d32c370c4a2295ed45bae0d7ee52` |

另改 `Sim/Hazards.cs`，原 GUID 保留。新增测试文件为 `tests/spatial/SpatialTests.cs`、`tests/mechanisms/{MechanismTests.cs,verify.py,README.md}`。回退时按本次 changeset 清单逐项做逆向变更，源码与元文件成组，保留后续工作。复跑上述回归。
