# Vibe Coder‘s Screamer Field（VCSField）2.6.10

VCSField 是 Ravenfield 的 Windows x64 插件合集。这次以新名称发布现有的六个组件，原来 RFOpt 的配置可以直接沿用。玩家下载 **`VCSField-2.6.10-win-x64.zip`**，修改代码可下载 **`VCSField-2.6.10-source.zip`**。

- **光照**按地图几何估算太阳遮挡和窗边天光。材质补光能照到周围墙地和人物。新增的配置说明介绍了如何限制招牌等发光物件、如何在灯具密集处启用按视角筛选。
- **画面**支持原生分辨率与三档 FSR 1，也能组合使用高级抗锯齿和动态模糊。独立的 NVIDIA Smooth Motion 2× 入口供支持的 RTX 50 系列使用。
- **装备与操作**会为合适的远处 AI 武器选择更轻的模型。玩家转身时的武器摆动仍在，停手后归位更快。武器数值调整可通过 `weaponBalance=0` 单独关闭。
- **安装**需要 BepInEx 5 x64。退出游戏，把玩家包内的 `BepInEx` 和 `rfoptao` 合并到游戏根目录，再从 **Options → Video** 调节。由旧版升级时，先在游戏目录外备份原文件，再替换超分插件的整个目录。
- **查说明**可在玩家 ZIP 中打开 `VCSField-Docs/INSTALL.md` 和 `VCSField-Docs/CONFIGURATION.md`。源码仓库另附编译方法和每个功能的修改入口。

本版沿用已经在 Island 验证的 FSR 1 版本。旧 DLSS 档位会回到原生。此次更名沿用原有运行组件和性能表现。
