# 《孤锋出关》开发与提交指南

当前工作区为 `~/dev/lone-blade`，由 Unity Version Control 管理。先用 `cm status . --all` 核对已有修改，提交和集成遵循 [AGENTS.md](AGENTS.md)。GitHub 项目为 [IGNGserver/lone-blade](https://github.com/IGNGserver/lone-blade)，派生自「局外人（OUTSIDER）」团队的[比赛原仓](https://github.com/hxsx1016/dora-game)。

## 运行与验证

- 游戏入口为 [WatchPlayer.cs](Unity/Assets/WatchPlayer.cs)，浏览器入口为 [Web/index.html](Web/index.html)。按 [Unity Web 开发指南](Unity/README.md) 在源码树外的本机构建区运行测试和构建。
- 静态检查运行 `python3 tools/unity-web/check-native.py`、`python3 tools/audit-assets.py` 和 `python3 tests/ui/font-coverage.py`。逐个对 `Web/*.js` 执行 `node --check`。
- 存档改动运行 `node tests/content/profile-fixture.cjs`，使用隔离数据验证迁移和回退。输入、渲染或打包改动还需记录实际设备、系统、分辨率和启动结果。
- 保留 `assets/`、`art-source/` 中的素材及相应许可。开发计划见 [第二轮计划](docs/gufeng-plans/GUFENG_ROUND2_PLAN.md)。

## 比赛版存档与发行记录

[历史文档](docs/README.md)中的 Dora SSR 脚本链接对应旧工作区，可在 Plastic `cs:34` 查阅当时的工具。原版运行源码见[比赛原仓](https://github.com/hxsx1016/dora-game)，安装包见[比赛版 Releases](https://github.com/hxsx1016/dora-game/releases)。本项目不沿用比赛发布凭据。

标题页「继续游戏」读取**最近一次**存档（自动档或三个手动槽中 `savedAt` 最新者）。「开始游戏」固定从序章重开，覆盖自动档，保留手动槽与已解锁内容（通关记录、时间穿梭器、博物馆）。章节预览使用独立的 `chapter` 来源。测试存档时使用隔离文件，覆盖正式局保存、重启续读及预览后原档可读三种情况。

三端使用同一套相对布局（物理落点由引擎决定）：

| 平台 | 存档根目录 | 文件 |
| --- | --- | --- |
| Windows 便携包 | 游戏根目录 `saves/`（只读时回退 `%APPDATA%\IppClub\DoraGame-<id>\saves\`） | `profile.sav` / `autosave.sav` / `slots/slot_1..3.sav` / `settings.ini` / `backups/` |
| Android / 掌机 | 应用私有存储（`Content.writablePath`，卸载即清） | 同上 |
| Web | 浏览器 IndexedDB 的 `/user`（离线包与解压目录绑定） | 同上 |

自动档每次写入会滚动 `backups/autosave.sav.1..3` 历史代；覆盖/删除前会隔离到 `backups/*.prev` 或 `*.reset`。旧版 `watch-save/` 布局（`archive.txt` / `session.txt` / `slots/` / `controls.txt`）由存档模块在启动时自动迁移并保留读取回退；Windows 引导仍会额外迁移 `save/` 与 `%APPDATA%` 下的更旧存档。
