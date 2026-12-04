# Vibe Coder‘s Screamer Field

**VCSField** is a series of plugins made by AI and inspired by my accidental inspiration. They are not very useful, just for fun. If you plan to stop me, then give up.
"它完全由CHATGPT制作，你能看到的唯一人工部分就是现在这段话。""It is entirely made by CHATGPT, and the only artificial part you can see is this message."

## 怎么开始/How the hell you use this?

1. **玩家下载**仓库 Releases 里的 **`VCSField-2.6.11-win-x64.zip`**。需要 Windows x64、Direct3D 11 和 BepInEx 5 x64。本版使用 BepInEx 5.4.23.3 验证。[BepInEx 官方下载](https://github.com/BepInEx/BepInEx/releases/tag/v5.4.23.3)
2. 退出游戏，把压缩包里的 `BepInEx` 文件夹和 `rfoptao` 合并到含有 `ravenfield.exe` 的目录。从旧版 RFOpt 升级时先备份原文件，整目录替换超分插件。[安装、升级和卸载](docs/INSTALL.md)
3. 启动游戏，进入 **Options → Video**。第一次可以保持 **Super Resolution → Native** 看一局，再在同一机位切到 **FSR 1 Custom 85%** 比较。开图时等光照准备完成，重进同一地图会尝试复用缓存。

同一份玩家包适用于 NVIDIA、AMD 和 Intel 的 Windows DX11 设备。笔记本按游戏实际使用的显卡选择功能。[显卡兼容表与驱动设置](docs/COMPATIBILITY.md)

## 六个组件分别做了什么

| 组件 | 进游戏能看到的变化 | 从哪里调 |
|---|---|---|
| 核心画质与玩法 · 2.6.11 | 高级抗锯齿可以和动态模糊共用。另有 AI 转向、瞄准和掩体修正，以及对部分武器射击间隔、伤害和初速的调整。 | 视频页的 **Graphics Preset**、**Advanced AA**、**Motion Blur**。武器平衡单独由 `RFOpt.cfg` 里的 `weaponBalance` 控制。 |
| 地图光照 · 0.6.20 | 利用场景几何估算太阳遮挡和窗边天光。发光材质可为周围墙地和人物提供直射光。圆柱或球形模型最多补一盏灯，其他模型最多两盏。保留原有夜视切换。 | **Lighting Range & Count**；灯具识别、按视角筛选和点光／聚光形状在光照配置中。 |
| AI 装备渲染 · 1.1.2 | 根据武器在主画面中占用的像素选择细节，降低远处高面数装备的开销。独立瞄具、透明或镂空等特殊材质使用原模型。 | 自动生效。要改变切换条件，可修改装备渲染源码。 |
| 空间超分 · 0.1.4 | FSR 1 将低分辨率场景放大，HUD 和屏幕准星按输出分辨率绘制。提供原生、85%、77%、67% 四档。 | **Super Resolution**、**FSR Sharpness**。首次默认原生，锐化默认 15%。 |
| 驱动帧生成 · 1.1.0 | GeForce RTX 40 / 50 可检查 Smooth Motion，Radeon 可在 Adrenalin 检查 AFMF。 | **Driver Frame Generation** 显示当前设备的入口。 |
| 第一人称武器归位 · 1.0.0 | 转动视角时仍有枪模滞后，停止转动后，俯仰和水平偏转更快收回。 | 默认自动生效。可单独停用这个组件，也可在源码中调整归位速度。 |

## 常用改法

- **想保留清晰度，同时减少 GPU 工作量**　从 **FSR 1 Custom 85%** 开始。1080p 实测内部渲染为 1632×918；若远处士兵或围栏在移动中难以辨认，可切回 **Native** 对照。
- **工坊地图的屏幕、标牌也在照墙，或灯多时很卡**　严格灯具识别与按视角筛选是两个独立开关。默认的 `(fixtures: all)` 表示所有合格模型补光都参与。配置指南列出了各自的位置和生效条件。
- **想用原来的武器数值**　在游戏根目录的 `RFOpt.cfg` 设置 `weaponBalance=0` 后重启。抗锯齿、光照和枪模归位仍可分别使用。

[玩家设置与配置示例](docs/CONFIGURATION.md) · [修改源码与构建](docs/BUILD.md)

## 本版验证

Island 的 1080p 实机测试覆盖了三档 FSR、切回原生，以及 8× MSAA、SMAA 和动态模糊的组合。本版使用材质直射光和 FSR 1；旧版的插件反弹光和 DLSS 超分已移除。200 AI 的实际帧率随地图、武器和硬件变化，本次发布未测得新的 200 AI 帧时间。

VCSField 是发行名称，游戏菜单、日志和配置路径沿用 `RFOpt`，旧设置可以继续使用。[2.6.11 显卡兼容与实测](docs/COMPATIBILITY.md) · [第三方组件与署名](THIRD_PARTY_NOTICES.md)
