# Vibe Coder‘s Screamer Field

**VCSField** · Ravenfield BepInEx plugins by **TbeansRT**

[中文](#中文) · [English](#english) · [下载 / Downloads](https://github.com/TbeansRT/VCSField/releases) · [反馈 / Issues](https://github.com/TbeansRT/VCSField/issues)

## 中文

我是 **TbeansRT**。**Vibe Coder‘s Screamer Field**，简称 **VCSField**，是我用来堆自己给《Ravenfield》做的 BepInEx 插件的仓库。最早我只是想让一场 200 AI 的对局跑得顺一点，后来连地图光照、枪械后坐力和人物怎么滑铲都改了，于是就有了现在这三个包。

**先说清楚：这个项目全程由 AI 制作。** 我负责提想法、进游戏试玩，再把看着不对劲的地方丢回去改。喜欢就拿去玩，不喜欢也请友善交流，不喜勿喷。要是碰到能稳定复现的 bug，我很想知道你是怎么触发的。

### 三个包怎么选

| 插件 | 装上后有什么变化 |
|---|---|
| **VCSField** | 完整版。建筑可以遮挡阳光，窗边能收到天光，场景里的发光面可以照亮附近的墙面和人物。提供高级抗锯齿、动态模糊、FSR 1、驱动帧生成入口，以及远处 AI 手持武器的细节优化。第一人称枪模在停止转身后归位更快，另含可调的 AI 和武器平衡改动。 |
| **VCSFieldLite** | 想保留地图原有光照、角色和枪械手感，可以选这个。它优化远处 AI 装备的渲染，减少原版枪口粒子的重复查找，也处理部分工坊装备每帧反复报错造成的开销。保留 FSR 1、锐化、驱动帧生成入口和可调采样数的动态模糊。首次启动使用原生分辨率，动态模糊跟随地图。 |
| **RavenForces** | 参考 Roblox《Phantom Forces》的枪战和机动重制。玩家与 AI 使用新的后坐力系统，玩家能在冲刺、滑铲或飞扑中开镜。包里还有 R6 角色与第一人称手臂、第三人称持枪动作，以及枪口火光、材质命中、爆炸和体积烟雾。想自己调枪，可以在局内编辑当前武器的后坐力。 |

**VCSField 和 VCSFieldLite 二选一。** 两者同时存在时，Lite 会自动停用。**RavenForces 可以单独使用，也可以搭配其中任意一个。** 例如，想保留地图作者的光照，同时用上新的枪战和身法，就装 **VCSFieldLite + RavenForces**。

### 首次安装

以下步骤适用于 **Windows 64 位版 Ravenfield**。FSR 和驱动帧生成功能使用 **Direct3D 11**。

1. **找到游戏根目录。** 在 Steam 库中右键 **Ravenfield → 管理 → 浏览本地文件**。看到 `ravenfield.exe` 的那一层就是根目录。先退出游戏。
2. **安装 BepInEx 5 x64。** 本项目验证过的版本是 **5.4.23.3**。在官方发布页的 **Assets** 里下载 `BepInEx_win_x64_5.4.23.3.zip`，把压缩包**里面的内容**解压到游戏根目录。装好后，`winhttp.dll` 应与 `ravenfield.exe` 并排。启动游戏一次，再退出。已经装好 BepInEx 5 x64 的玩家可以跳过这步。[BepInEx 官方下载](https://github.com/BepInEx/BepInEx/releases/tag/v5.4.23.3)
3. **下载想玩的插件。** 打开本仓库的 Release，在 **Assets** 里选以 `VCSField-`、`VCSFieldLite-` 或 `RavenForces-` 开头、以 `win-x64.zip` 结尾的玩家包。GitHub 自动生成的 `Source code` 是给开发者用的。[插件发布页](https://github.com/TbeansRT/VCSField/releases)
4. **解压到同一个游戏根目录。** 允许合并已有的 `BepInEx` 文件夹。完整版附带的 `rfoptao` 要和 `ravenfield.exe` 并排；RavenForces 的 `Ravenfield.GunplayRework.dll` 和 `RavenForces.PF2016.r6` 要一起放在 `BepInEx/plugins/`。保留压缩包内原有的目录结构即可。

### 进游戏后怎么用

- **画面与性能**：打开 **Options → Video**。可以先用 **Native** 看一眼远处的树叶、铁丝网和士兵，再试 **FSR 1 85%**。77% 和 67% 会进一步降低场景的内部渲染分辨率，HUD 和屏幕准星仍按输出分辨率绘制。
- **地图光照**：完整版第一次进图时会准备光照。等加载结束后再判断室内明暗；同一张地图下次进入时可以复用有效缓存。
- **RavenForces 调枪**：在第一人称持枪时按 **右 Ctrl + 反斜杠键**（`\`）打开调试菜单。选腰射或开镜，改数值后按住 **F** 就能连续试射。有效数值会立即生效并保存。
- **手动配置**：完整版核心设置可通过游戏根目录的 `RFOpt.cfg` 调整，包内提供示例。Lite 使用 `BepInEx/config/local.vcsfield.lite.cfg`，RavenForces 使用 `BepInEx/config/ravenfield.gunplayrework.cfg`。手动编辑前先退出游戏。

### 注意事项与反馈

- **升级和回退**：先把旧插件、配套资源和个人配置备份到游戏目录之外。BepInEx 会扫描 `plugins` 的子目录，把旧 DLL 放进 `plugins/backup` 也可能被加载。卸载时按玩家 ZIP 的文件清单移走对应文件即可。
- **帧生成取决于显卡和驱动**：游戏菜单会显示当前设备可用的选项或驱动设置提示。NVIDIA 设备可能需要去 NVIDIA App 开启 Smooth Motion；AMD 玩家可在 Adrenalin 检查 AFMF。驱动生成的显示帧不会加快 AI 和物理模拟，200 AI 对局的实际收益会随地图和模组组合变化。
- **遇到问题**：请带上插件版本、地图、显卡、启用的模组，以及最短的复现步骤。渲染问题最好附一张截图；加载失败或报错请附 `BepInEx/LogOutput.log`。完整版在日志里使用 `RFOpt` 这个名字。[提交 Issue](https://github.com/TbeansRT/VCSField/issues)

---

## English

I'm **TbeansRT**. **Vibe Coder‘s Screamer Field**, or **VCSField**, is where I keep the BepInEx plugins I make for *Ravenfield*. This started with me trying to get a 200-bot match to run better. Somewhere along the way I ended up changing how sunlight comes through windows, how rifles kick, and how infantry slide. That's how we got three packages.

**This project was made entirely with AI.** I come up with the ideas, playtest the results, and send things back for another pass when they feel wrong. If that sounds like your kind of mod, have fun. If AI-made mods aren't your thing, please keep it civil. If you find a bug you can reproduce, I'd genuinely like to know how you triggered it.

### Pick your package

| Plugin | What it does |
|---|---|
| **VCSField** | The full suite. Buildings can block sunlight, windows admit skylight, and emissive surfaces can light nearby walls and characters. It includes advanced anti-aliasing, motion blur, FSR 1, driver frame-generation controls, and distance-based detail for AI-held weapons. First-person weapons settle faster after a turn. AI behavior and weapon balance also have configurable changes. |
| **VCSFieldLite** | Pick this to keep the map's lighting, character models, and weapon handling. Lite reduces the rendering cost of distant AI equipment, avoids repeated lookups for vanilla muzzle particles, and prevents certain Workshop items from throwing the same error every frame. You still get FSR 1, sharpening, driver frame-generation controls, and adjustable motion blur samples. It starts at native resolution and uses the map's motion blur setting. |
| **RavenForces** | A gunplay and movement rework inspired by *Phantom Forces* on Roblox. Players and bots use spring-based recoil, and players can aim down sights while sprinting, sliding, or diving. It includes R6 characters and first-person arms, third-person weapon poses, muzzle flashes, material-specific impacts, explosions, and volumetric smoke. An in-game editor lets you tune recoil for the weapon you're holding. |

**Choose either VCSField or VCSFieldLite.** Lite disables itself if it finds the full suite. **RavenForces works on its own or alongside either one.** For example, install **VCSFieldLite + RavenForces** if you want the new gunplay and movement with the map author's lighting.

### Installation

These steps are for **Ravenfield on 64-bit Windows**. FSR and the driver frame-generation integration use **Direct3D 11**.

1. **Find your game folder.** In your Steam library, right-click **Ravenfield → Manage → Browse local files**. The folder containing `ravenfield.exe` is the game root. Close the game.
2. **Install BepInEx 5 x64.** The version tested with this project is **5.4.23.3**. Under **Assets** on the official release page, download `BepInEx_win_x64_5.4.23.3.zip`. Extract its **contents** into the game root. `winhttp.dll` should sit next to `ravenfield.exe`. Launch the game once, then quit. You can skip this step if BepInEx 5 x64 is already installed. [Official BepInEx download](https://github.com/BepInEx/BepInEx/releases/tag/v5.4.23.3)
3. **Download a player package.** Open this repository's Releases page. Under **Assets**, choose a ZIP starting with `VCSField-`, `VCSFieldLite-`, or `RavenForces-` and ending in `win-x64.zip`. GitHub's automatic `Source code` archives are for developers. [Plugin releases](https://github.com/TbeansRT/VCSField/releases)
4. **Extract it into the same game root.** Allow the `BepInEx` folders to merge. For the full suite, `rfoptao` belongs next to `ravenfield.exe`. For RavenForces, keep `Ravenfield.GunplayRework.dll` and `RavenForces.PF2016.r6` together in `BepInEx/plugins/`. The ZIP already has the correct layout.

### In-game controls and settings

- **Graphics and performance** — Open **Options → Video**. Start at **Native**, look at distant foliage, fences, or soldiers, then try **FSR 1 85%** in the same spot. The 77% and 67% modes lower the internal scene resolution further. The HUD and screen-space crosshair stay at output resolution.
- **Map lighting** — The full suite prepares lighting the first time you enter a map. Let it finish before judging how dark an interior looks. Returning to the same map can reuse a valid lighting cache.
- **RavenForces recoil editor** — Hold a weapon in first person and press **Right Ctrl + Backslash** (`\`). Select hip fire or aiming down sights, change a value, then hold **F** to test-fire. Valid edits take effect and save immediately.
- **Configuration files** — The full suite's core settings use `RFOpt.cfg` in the game root; the package includes an example. Lite uses `BepInEx/config/local.vcsfield.lite.cfg`. RavenForces uses `BepInEx/config/ravenfield.gunplayrework.cfg`. Close the game before editing these files by hand.

### Notes and bug reports

- **Updates and rollbacks** — Back up the previous plugin files, bundled resources, and personal settings outside the game folder. BepInEx scans subfolders under `plugins`, so an old DLL in `plugins/backup` can still load. To uninstall a package, use its ZIP as the list of files to remove.
- **Frame generation depends on the GPU and driver** — The menu shows the available control or points you to the driver software. NVIDIA users may need to enable Smooth Motion in the NVIDIA App. AMD users can check Adrenalin for AFMF. Generated display frames don't speed up bot AI or physics. Performance in a 200-bot match will depend on the map and the mods you're running.
- **Reporting a problem** — Include the plugin version, map, GPU, active mods, and the shortest steps that reproduce it. A screenshot helps with rendering issues. For startup failures or exceptions, attach `BepInEx/LogOutput.log`. The full suite appears as `RFOpt` in the log. [Open an issue](https://github.com/TbeansRT/VCSField/issues)
