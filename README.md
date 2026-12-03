# Ravenfield RFOpt

RFOpt 是 Ravenfield 的 Windows x64 插件合集。它在游戏的视频设置里提供室内外光照、抗锯齿、动态模糊和 FSR 1 调节，也调整了远处 AI 手持装备的渲染，以及第一人称武器转动后的归位速度。

**玩家从本仓库的 Releases 下载 `RFOpt-2.6.10-win-x64.zip`。** 先安装 BepInEx 5 x64，然后按安装说明把文件放到 `ravenfield.exe` 所在目录。已安装的玩家可以保留自己的画质、按键和模组配置。[安装、升级和卸载](docs/INSTALL.md) · [BepInEx 5.4.23.3](https://github.com/BepInEx/BepInEx/releases/tag/v5.4.23.3)

## 这版包含什么

| 组件 | 版本 | 游戏中的作用 |
|---|---|---|
| RFOpt 核心 | 2.6.10 | 提供画质菜单，允许同时使用高级抗锯齿和动态模糊。另含 AI 行为和可单独开关的武器平衡调整。 |
| Occluded Lighting | 0.6.19 | 按地图几何估算遮挡、窗边天光和发光材质的直射光。首次进图会生成缓存。同一圆柱或球形模型最多补一盏灯，其他形状最多两盏。 |
| AI Equipment Rendering | 1.1.1 | 为符合条件的远处 AI 武器降低几何开销，根据画面中装备占用的像素选择细节。 |
| Super Resolution | 0.1.3 | 提供原生、FSR 1 85%、77%、67% 四档，在输出分辨率绘制 HUD。首次安装默认原生，FSR 锐化默认 15%。 |
| NVIDIA Frame Generation | 1.0.0 | 在支持的 RTX 50 系列驱动上提供 Smooth Motion 2×，从视频菜单保存后重启生效。 |
| First Person Turn Return | 1.0.0 | 保留枪模随视角转动的滞后感，加快转动停止后的归位。 |

本版移除了 DLSS 超分和插件反弹光。帧生成菜单中的 2× 使用驱动的 Smooth Motion。实际游戏帧率取决于地图、AI 数量、模组和硬件；本版没有 200 AI 达到 60 FPS 的实测结论。

## 兼容环境

这套组合在 Windows x64、Direct3D 11、Unity 2020.3.49 系列和 BepInEx 5.4.23.3 上使用。Island 的实机回归覆盖了 1080p 下三档 FSR、切回原生、高级抗锯齿和动态模糊。工坊地图的材质、光源数和自定义瞄具存在差异。

开发者可以用自己的游戏安装提供编译引用。[从源码构建](docs/BUILD.md) · [第三方组件与署名](THIRD_PARTY_NOTICES.md) · [本版发布说明](docs/RELEASE-v2.6.10.md)
