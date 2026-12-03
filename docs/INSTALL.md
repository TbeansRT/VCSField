# 玩家安装说明

需要 Windows x64 版 Ravenfield、Direct3D 11 和 BepInEx 5 x64。通过 Steam 的「管理 → 浏览本地文件」可以找到含有 `ravenfield.exe` 的目录。

## 首次安装

1. 退出游戏。从 BepInEx 官方发布页下载 **Windows x64 的 5.4.23.3**，解压到游戏目录，启动一次并退出。确认游戏目录已有 `BepInEx/core/BepInEx.dll`。[BepInEx 官方下载](https://github.com/BepInEx/BepInEx/releases/tag/v5.4.23.3)
2. 解压本仓库 Releases 的 `RFOpt-2.6.10-win-x64.zip`。把包里的 `BepInEx` 文件夹和 `rfoptao` 复制到游戏根目录。安装后应能看到 `BepInEx/plugins/RFOptPlugin.dll`，并且 `rfoptao` 与 `ravenfield.exe` 同级。
3. 全新安装可将包里 `RFOpt-Docs/RFOpt.cfg.example` 复制为游戏根目录的 `RFOpt.cfg`，使用项目的参考配置。已有 `RFOpt.cfg` 的玩家继续用自己的文件。
4. 启动后进入 **Options → Video**。在 **Super Resolution** 选择原生或 FSR 档位，**FSR Sharpness** 调整锐化。**RFOpt Tools** 包含预设切换和画面对照。装有其他插件的玩家可以在 `BepInEx/LogOutput.log` 里搜索本包的六条 `Loading [RFOpt` 记录。

## 从旧版升级

先退出游戏，把将替换的 RFOpt DLL、资源及 `RFOpt.cfg` 和 `BepInEx/config/local.rfopt.*.cfg` 备份到游戏目录之外。保留其他插件和键位文件。

把旧 `BepInEx/plugins/RFOpt.SuperResolution` 整个移入备份，再复制新包。同一个插件在 `BepInEx/plugins` 的子目录中也会被加载，备份应放在该目录之外。旧 DLSS 用户首次启动会自动回到原生，已有 FSR 锐化值会保留。若还装有早期独立反弹光插件，请把 `BepInEx/plugins/RFOpt.SpatialBounce` 移到备份目录。

## 配置与卸载

- 首次进入地图需要准备光照，生成的缓存会在重进时复用。时间随地图内容变化。
- NVIDIA 帧生成菜单仅对插件识别到的 RTX 50 系列显示。选择 2× 会写入 Ravenfield 的 NVIDIA 驱动配置，重启游戏后生效。如需撤销这项更改，在卸载前选 **Driver default**。
- 卸载时退出游戏，移走本包内列出的 RFOpt DLL、两个资源子目录和根目录的 `rfoptao`。其他 BepInEx 插件可以继续使用。要回退旧版，恢复升级前备份的对应文件和配置。
