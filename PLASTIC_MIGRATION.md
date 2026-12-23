# 《向西守望》（Westward Watch）Plastic SCM / Unity Version Control 迁移指南

> **历史迁移记录**　`/main/unity-native-refactor` 已包含场景、资源和 GUID。请按[原生工程验收报告](UNITY_REFACTOR_REPORT.md)操作，跳过下方的初次迁移、生成资源与初始化仓库步骤。

本文档用于指导团队将当前 Git 仓库（`IGNGserver/westward-watch`）平滑迁移到 Unity Version Control（UVCS / Plastic SCM），并支撑 Game Jam 团队的 Unity `6000.7.1f1` 协作开发。

> 当前迁移包仅在本地准备分支 `chore/plastic-prep` 生成，**未改动 GitHub `main`，也未推送到任何远端**。

## 1. 仓库快照与目录体积

| 目录 / 文件 | 体积 | 说明 | 迁移建议 |
| --- | --- | --- | --- |
| `assets/` | 68 MB | 主图集 `.png`/`.clip`、音频 `.ogg`、字体 `.ttf` 与 OFL 许可 | **必须迁入** |
| `art-source/` | 25 MB | 美术源文件 | 建议迁入（程序可 cloak） |
| `docs/` | 11 MB | 策划与研发文档、截图 | 建议迁入（程序可 cloak） |
| `Script/watch/` | 7.4 MB | 历史 Dora SSR 原型代码 | 按方案 A/B 选择 |
| `Unity/` | 52 KB | 8 个代码与配置文件，暂无 `.meta`/`.unity`/`.prefab` | **必须迁入并升级** |
| `Web/`、`tools/` | ~1.9 MB | 网页壳、输入桥与构建脚本 | **必须迁入** |

### 两种快照方案

- **本次已采纳方案 B（精简 Unity 轨）**：已从迁移快照剔除旧 Dora SSR 轨道（`Script/watch/`、`.github/`、`init.ts`、`init.lua`、`tsconfig.json`）及 Git 元数据（`.git`、`.gitignore`、`.gitattributes`），干净快照约 **107 MB（671 个文件）**，位于 `/Users/lvziw/dev/.dot-work/westward-watch-plastic-snapshot`；Dora 历史代码仅保留在 GitHub。
- **方案 A（完整保留，备选）**：若以后需要查对旧版逻辑，可在 GitHub 查阅历史分支，或从 Git 重新导出含 `Script/watch/` 的快照（约 114 MB）。

## 2. 将 `Unity/` 升级为标准 Unity Editor 工程

根据 `tools/unity-web/web.py` 与 `Unity/Assets/Editor/WebBuild.cs` 的现有逻辑，`Unity/` 目前只是“源码模板”，并非可直接双击打开的完整工程：

1. **资源尚未在 `Unity/Assets/` 下**：`web.py stage` 会在 `~/.build/westward-watch/unity-web/` 临时副本内创建 `Assets/Resources/`，从根目录 `assets/` 复制：
   - 8 张主图集 PNG（`street`、`gate`、`actors-hd`、`actors_enemies_anim`、`scene_dark_pixel`、`props_ming`、`sprites`、`vfx_ming_fx`，均校验最大边 `<= 2048`）；
   - 由 6 份 `.clip` XML 解析生成的 `Assets/Resources/frames.txt`；
   - 9 个战斗音效 `.ogg` 到 `Assets/Resources/Combat/`；
   - BGM `gate_siege_45s.ogg` 到 `Assets/Resources/`。
2. **缺少 `.meta` 与入口场景**：`WebBuild.Build()` 会在打包时动态创建 `Assets/Watch.unity`（挂载 `WatchPlayer` 与一个禁用的 `SpriteRenderer` 以带入默认 Sprite 材质）。
3. **纹理导入由脚本接管**：`PixelArt : AssetPostprocessor` 会在导入 `Assets/Resources/` 下贴图时自动设置为 `Default`、`npotScale = None`、`maxTextureSize = 2048`、`mipmapEnabled = false`、`Uncompressed`、`FilterMode.Point`。

### 升级步骤（安装 Unity `6000.7.1f1` + Web Build Support 后执行）

1. 运行一次 `python3 tools/unity-web/web.py stage`，查看输出临时工程中的 `Assets/Resources/` 内容；将其复制进 `Unity/Assets/Resources/`（同时更新或确认 `web.py` 后续不再覆盖已生成的 `.meta`）。
2. 在 Unity Hub 中选择 **Add project from disk**，指向 `Unity/`，使用 **`6000.7.1f1`** 打开。
3. 等待 Unity 完成首次导入，自动生成 `Unity/Assets/` 下全部 **`.meta` 文件** 及 `ProjectSettings/` 缺失配置文件。
4. 在 Editor 中执行菜单或批处理调用 `Westward.WebBuild.Build()`，或手动新建 `Assets/Watch.unity`，创建空物体 `Watch` 并挂载 `WatchPlayer` 与禁用的 `SpriteRenderer`，然后保存场景。
5. 确认 `PlayerSettings` 对齐 `WebBuild.cs`：`productName = Westward Watch`、`companyName = IGNGserver`、WebGL 关闭预压缩与多线程、`runInBackground = false`。
6. **把 `Unity/Assets/` 中所有 `.meta`、`Assets/Watch.unity` 和 `ProjectSettings/` 一并签入 Plastic SCM**。

## 3. 创建 Unity Cloud 仓库与配置锁规则

1. 登录 [Unity Cloud Dashboard](https://cloud.unity.com/) → **DevOps** → **Unity Version Control**。
2. 创建组织仓库（建议名称：`westward-watch`），选择区域靠近团队的节点。
3. 在仓库 **Settings → Lock rules** 中导入或粘贴本目录 `lock.conf` 的规则（独占锁覆盖 `.unity`、`.prefab`、`.asset`、`.mat`、`.psd`、`.glb`、`.fbx`、`.ogg`、`.wav`、`.ttf`，默认含 `.png`）。
   - 如果美术希望并行新增不同图片，可将 `*.png` 收窄为 `assets/art/*.png` 与 `Unity/Assets/Resources/*.png`。

## 4. `cm` CLI 首次签入参考命令

在已安装 `cm`（见下节）并完成 `cm configure` 登录 Unity Cloud 后：

```sh
# 1. 进入准备好的快照目录（示例，不含 .git 目录）
cd /path/to/westward-watch-plastic-staging

# 2. 关联 Unity Cloud 仓库并初始化工作区
cm workspace create westward-watch . --repository=westward-watch@your-org@cloud

# 3. 确认 ignore.conf / lock.conf 已放在根目录，查看待签入清单
cm status --all

# 4. 添加所有未忽略文件并首次签入
cm add -R .
cm checkin -c "chore: initial migration snapshot from Git bdbdf98"

# 5. 按需在本地配置 cloaked.conf（不提交）
cp cloaked.conf.example cloaked.conf
```

> 建议：正式迁入 UVCS 时，用**干净快照目录**（移除 `.git/`）作为 Plastic 工作区，避免与 Git 元数据混用；如需保留 Git 镜像，可按阶段单向同步。

## 5. `macos26-dev` 安装 `cm` 选项

当前机器已通过 Homebrew 安装 `unity-version-control`（`11.0.16.10784`，含 `PlasticSCM.app`、`Gluon.app`、`PlasticSCMServer.app` 及 `/usr/local/bin/cm`），尚未安装 Unity Hub/Editor：

- **首次登录绑定 Unity Cloud**：运行 `macplastic --configure`（或打开 `PlasticSCM.app`）完成浏览器 SSO 登录并生成 `~/.plastic4/client.conf`（Cloud Edition 不走文本模式 `cm configure`）。
- **Unity CLI**：`brew install --cask unity-cli`（版本 `1.4.0`，Unity 通用 CLI，不含 UVCS `cm`）。
- 若需要桌面端打开工程再安装 `unity-hub`（不建议在未确认磁盘与账号的情况下直接拉取数 GB 的 Editor 安装包）。

## 6. Game Jam 团队协作速查（Gluon vs Plastic）

| 角色 | 推荐客户端 | 工作流 | 关键习惯 |
| --- | --- | --- | --- |
| 美术 / 策划 | **Gluon** | 单文件/文件夹按需拉取与签入 | 用 `cloaked.conf` 跳过 `/Script/watch`、`/tools`；改动 `.unity`/`.prefab`/`.psd`/`.png` 前会自动加独占锁 |
| 程序 | **Plastic SCM 完整客户端** | 分支开发（如 `/main/task-xxx`），合入前先更新并跑本地验证 | 严禁忽略 `*.meta`；修改场景尽量走约定时段或独占锁；WebGL 出包在本地验证通过后再打 tag |
| 全员 | — | 每次签入写清改动范围与影响资源 | 切勿提交 `Library/`、`Temp/`、`Build*/`、`.plastic/`、`cloaked.conf` |
