# 向西守望 · 原生 Unity 重构验收

Unity `6000.7.1f1`，Plastic 分支 `/main/unity-native-refactor`，起点 `cs:4`。仅提交到任务分支。Windows Editor 导入、Play 与真实 WebGL 构建待验收。

| Changeset | 范围 |
| --- | --- |
| `cs:5` | 暂存保留已有资源及 GUID，浏览器桥支持无宿主页，补充浏览器回归 |
| `cs:6` | 原生输入、场景、HUD、预制体、配置和 YAML 检查，构建沿用已编排场景 |
| `cs:7` | Editor 验证与重建、构建前验证、视口与输入适配 |
| `cs:8` | 本报告、开发指南及历史迁移提示 |

## 场景与操作

原先 `WatchPlayer.Awake` 创建相机、音源和图集，只有网页输入能推进游戏。现在 [Watch.unity](Unity/Assets/Watch.unity) 已列为首个构建场景，Editor、独立播放器与 WebGL 共用同一循环。保留 `Battlefield` 和 `GateRun` 规则，仅提取网页采样解码逻辑。

- **GameController** 的 `WatchPlayer` 驱动规则和表现。`WatchInput` 使用[内置 Input System](https://docs.unity.com/en-us/engine/6000.7/manual/packages-list/packages-all/pack-core/com-unity-inputsystem) 6.7.0。仅 WebGL 检查宿主页，存在时沿用网页键鼠、触屏、手柄和中文 HUD，缺失时回退到原生输入与英文 IMGUI HUD。
- **Main Camera** 配有 AudioListener 与 `WatchViewport`，正交尺寸 180，位置 (320, −180, −10)。鼠标映射到左上角为原点的 640 × 360 画面，黑边不接受点击。
- **Battlefield** 的 `BattlefieldView` 根据 `SpriteCatalog.asset` 读取帧表和贴图，复用 `SpriteLayer.prefab`。**HUD** 的 `WatchHud` 显示目标、状态、预警和菜单。
- **AudioRig.prefab** 在场景中有 Music、Effects 两个子音源。`WatchAudio` 使用 `SoundBank.asset` 的守城音乐、九个音效及音量设置。

| Editor Play 操作 | 键鼠 |
| --- | --- |
| 开始、继续、重试 | E、Enter、小键盘 Enter，或在菜单画面内单击左键 |
| 移动 | WASD 或方向键 |
| 开火 | 护送战斗与守城时按住左键瞄准射击，或按住 F 自动选敌 |
| 交互、补给、提前装填 | E 或任一 Enter，无可用交互时装填，打空自动装填 |
| 翻滚、暂停 | 空格翻滚，Esc 暂停或继续，失焦暂停 |

## windows-vm 验收

1. 在该仓库的干净 Plastic 工作区根目录关闭 Unity，执行下列 PowerShell 命令。首个 `cm status` 如有本地改动，改用独立干净工作区。已在任务分支时可跳过 switch。

   ```powershell
   cm status
   cm switch br:/main/unity-native-refactor
   cm update
   cm status
   py -3 tools/unity-web/web.py stage
   ```

2. 确认分支及上述提交。用 Python 3.10+ 暂存到本地盘，至少留 20 GiB。Unity Hub → Add project from disk 选择最后打印的 `Unity` 目录，用 `6000.7.1f1` 打开。此副本可直接 Play，无需构建或启动服务器。
3. 等待导入和脚本编译完成，双击 `Assets/Watch.unity`，执行 **Westward Watch → Rebuild → Validate Native Scene**。Console 应显示 `native scene validation passed`。如需重新序列化，先备份自定义改动，再在副本执行 **Westward Watch → Rebuild → Rebuild Native Scene** 并确认。它会重写场景和两个预制体，重新绑定两份配置，保存、重开并验证。脚本编译失败时应先处理 Console 的首个错误。
4. 按 Play，聚焦 Game 视图。开始后向右接应小满，清掉两名追兵，走到街尾交互。到城门启动绞盘，检查音乐、补给、翻滚、暂停和 45 秒后撤离。切换宽高比核对瞄准与黑边。退出 Play 再进入应回到标题。
5. Web 回归另需同版本 Web Build Support。按[开发指南](Unity/README.md)设置 `UNITY_EDITOR` 指向 Unity.exe，依次执行 `py -3 tools/unity-web/web.py build` 和 `py -3 tools/unity-web/web.py smoke`。检查实际画面、声音、触控与实体手柄。

## macos26-dev 本地验证

- `python3 tools/unity-web/check-native.py` 通过。47 个 GUID 唯一，7 个 YAML 文件、91 个引用、8 张贴图和 46 帧通过检查。`shasum -c` 确认起点 31 份元数据（含场景）字节未变。`web.py stage` 副本的三个工程目录与源码一致。
- 13 个 C# 文件通过 Tree-sitter。系统无 Unity、.NET、Mono 或 mcs。在本地 scratch 使用隔离的 .NET SDK 10.0.405、同版本 Unity Linux 发行包托管程序集及其 Input System 运行时代码，按 C# 9 分别定义 Editor、WebGL、Standalone 编译项目脚本，三组均零警告、零错误。独立运行视口数学测试，28 组尺寸共 448 个采样点和区域外拒绝检查通过。此检查未运行 Unity 的导入器、生命周期、渲染、音频或 IL2CPP。
- `python3 tools/unity-web/web.py test` 与 `browser` 通过，覆盖胜负、重试、装填、预警、暂停、键鼠、模拟手柄、多点触控及缺失宿主页。Chromium 测试使用真实 C# 核心配合模拟加载器和堆，未运行 Unity WASM。
- `python3 tools/audit-assets.py` 通过，但快照无旧 Dora 源码，旧引用计数为零。`tools/check-repo.py` 依赖 Git 索引，在 Plastic 快照中无法运行。用 `git diff --no-index --check` 对照 Plastic 起点检查改动空白。
