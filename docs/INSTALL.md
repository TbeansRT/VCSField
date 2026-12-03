# VCSField 玩家安装说明

**Vibe Coder‘s Screamer Field（VCSField）** 适用于 Windows x64 版 Ravenfield、Direct3D 11 和 BepInEx 5 x64。在 Steam 里对 Ravenfield 选择「管理 → 浏览本地文件」，含有 `ravenfield.exe` 的目录就是游戏根目录。

## 首次安装

1. 退出游戏。下载 **BepInEx 5.4.23.3 的 Windows x64 包**，解压到游戏根目录，启动一次再退出。确认已有 `BepInEx/core/BepInEx.dll`。[BepInEx 官方下载](https://github.com/BepInEx/BepInEx/releases/tag/v5.4.23.3)
2. 从本项目 GitHub Releases 下载 **`VCSField-2.6.11-win-x64.zip`**。解压后，把其中的 `BepInEx` 文件夹和 `rfoptao` 复制到游戏根目录。安装正确时，`BepInEx/plugins/RFOptPlugin.dll` 存在，且 `rfoptao` 与 `ravenfield.exe` 同级。
3. 第一次可以直接启动。想采用项目提供的参考配置时，将压缩包里的 `VCSField-Docs/RFOpt.cfg.example` 复制为游戏根目录的 `RFOpt.cfg`。该示例选用 `extreme` 核心画质预设。已有个人配置的玩家可只把所需的键补到原文件里。
4. 进入 **Options → Video**。能看到 **RFOpt Tools** 和 **Super Resolution** 就能开始调节。完整六件套启动后，也可在 `BepInEx/LogOutput.log` 搜索 `Loading [RFOpt` 对照六个组件。在日志里搜索 `Rendering GPU` 可确认游戏实际使用的显卡。**Driver Frame Generation** 显示该设备的驱动选项或设置提示。[显卡兼容表](COMPATIBILITY.md)

进图后等光照准备结束再比较明暗。FSR 内部尺寸会在进入支持的游戏视角后显示在超分菜单上。[设置方法与示例](CONFIGURATION.md)

## 从 RFOpt 或较早版本升级

1. 退出游戏，把准备替换的 RFOpt 插件、`rfoptao`、已有的 `RFOpt.cfg` 和 `BepInEx/config/local.rfopt.*.cfg` 备份到游戏目录之外。
2. 将旧的 `BepInEx/plugins/RFOpt.SuperResolution` 整目录移入备份，再复制这次的文件。旧 DLSS 设置首次启动会自动切回原生，之前保存的 FSR 锐化值会保留。若曾装过独立反弹光组件，另将 `BepInEx/plugins/RFOpt.SpatialBounce` 移入备份。
3. 保留原有配置并正常启动。BepInEx 会扫描 `plugins` 的子目录，旧 DLL 和备份请放在该目录之外。

## 卸载或回退

若改过 NVIDIA Smooth Motion，想撤销驱动覆盖，可在卸载前将 **Driver Frame Generation** 调回 **Driver default**。若该项提示使用 NVIDIA App，在 App 的 Ravenfield 程序配置中还原 Smooth Motion。退出游戏后，按玩家 ZIP 内的文件清单移走 VCSField 的 DLL、两个插件资源子目录及根目录的 `rfoptao`。保留其他模组和 BepInEx。要回退旧版，恢复自己之前备份的文件和配置。
