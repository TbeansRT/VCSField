# VCSField 2.6.11 显卡兼容表

同一个玩家 ZIP 用于 Windows x64、Direct3D 11 和 BepInEx 5 x64。FSR 1、光照和装备渲染分别检查实际需要的功能。进入 **Options → Video** 查看生效模式。双显卡笔记本可在 `BepInEx/LogOutput.log` 搜索 `Rendering GPU` 确认游戏选用的显卡。

| 设备 | 驱动帧生成入口 | 本版真机记录 |
|---|---|---|
| GeForce RTX 50 | NVIDIA Smooth Motion | RTX 5060 Ti，见下方记录 |
| GeForce RTX 40 | NVIDIA Smooth Motion | 待实机验证 |
| GeForce RTX 20 / 30、GTX | 通用画质功能按设备能力开放 | 待实机验证 |
| AMD Radeon 独显及 Ryzen 核显 | 在 Adrenalin 检查该游戏的 AFMF 选项 | 待实机验证 |
| Intel Arc、Intel 核显及其他 DX11 设备 | 通用画质功能按设备能力开放 | 待实机验证 |

## 驱动帧生成

- **NVIDIA**　受支持的 RTX 40 / 50 可在 **NVIDIA App → 图形 → 程序设置 → Ravenfield → 驱动程序设置 → Smooth Motion** 调整。游戏内开关要求驱动列出允许值，且 Ravenfield 有独立的驱动配置。选择 **Driver default** 清除游戏覆盖，修改后重启。游戏菜单显示配置值，驱动实际输出的帧率可在驱动叠加层查看。[NVIDIA 使用说明](https://www.nvidia.com/en-us/geforce/news/nvidia-app-global-dlss-overrides-rtx-40-series-smooth-motion/)
- **AMD**　打开 **AMD Software: Adrenalin Edition → 游戏 → Ravenfield → 图形**，查看 **AMD Fluid Motion Frames**。AFMF 2.1 要求游戏和驱动均关闭垂直同步。RX 6000 需要独占全屏，官方列出的部分更新型号也可使用无边框全屏。驱动面板会显示此设备可用的选项。[AMD 设备、窗口模式和驱动要求](https://www.amd.com/en/products/software/adrenalin/afmf.html)

## 功能回退

| 条件 | 游戏中的结果 |
|---|---|
| FSR 需要的计算着色器、纹理写入、HDR 或 MSAA 组合不可用 | 切回原生分辨率，菜单显示原因并记住玩家选择 |
| 缺少地图光照的浮点采样、天空纹理或 GPU 回读 | 使用地图自身光照并继续部署 |
| 只有墙体遮挡检测不可用 | 保留可能影响视野的灯 |
| AI 装备的 D3D11 读取辅助 DLL 不可用 | 可读网格仍用 CPU 处理，其余装备使用原模型 |
| 显卡只支持较低的 MSAA 或缺少运动矢量 | 使用设备支持的 MSAA，缺少运动矢量时关闭对应的动态模糊和 TAA，保留玩家设置 |

## 实机记录

测试机为 Core Ultra 5 230F、GeForce RTX 5060 Ti，驱动 617.42。Ravenfield 使用 Direct3D 11，以 1920×1080 窗口运行，开启 8× MSAA、SMAA 和动态模糊。NVIDIA 驱动能读出现有的 2× 配置，但没有列出本机可写的值，因此菜单指向 NVIDIA App。

| 地图与场景 | 2.6.10 基线 | 2.6.11 首测 | 2.6.11 发布包复测 |
|---|---:|---:|---:|
| Island，原生 | 14.94 / 15.66 | 16.11 / 17.41 | 16.09 / 17.06 |
| Island，FSR 85% | 13.22 / 13.62 | 14.46 / 15.53 | 15.35 / 18.82 |
| Island，FSR 77% | 15.46 / 24.01 | 14.58 / 16.04 | 13.57 / 14.86 |
| Island，FSR 67% | 12.87 / 14.93 | 12.74 / 15.38 | 12.04 / 13.49 |
| Operation Metro RE，FSR 85%，窗边墙面 | 12.81 / 16.70 | 10.47 / 11.69 | 14.08 / 26.38 |
| Operation Metro RE，FSR 85%，封闭隧道 | 11.51 / 13.00 | 10.75 / 13.26 | 11.20 / 12.56 |

表中每格为真实游戏整帧 P95 / P99，单位毫秒，越低越好。Island 配置 24 人，Metro 配置 8 人，每段计时 240 帧。Island 的 85% 档两次 P95 都高于旧版，差距在 1.24 至 2.13 ms 之间。同一局切回该档复测时，旧版为 15.92 ms，新版两次分别为 15.10 和 15.11 ms。Metro 窗边的两次结果分别快于和慢于旧版。旧版各场景只有一轮基线，这组数据不足以确认整体帧率变化。200 人对局和驱动插帧后的显示帧率仍待测量。

- **超分和界面**　Island 的原生和三档 FSR 均可来回切换。对比四张 1080p 游戏截图，生命值数字的 279 个亮像素位置完全一致，独立瞄具也保留了自己的渲染目标。
- **光照和夜视**　Metro 同机位能区分有天光的窗边墙面和完全封闭的隧道。隧道中打开、关闭 N 键夜视后，恢复了原来的遮光状态。
- **功能缺失时的行为**　在正式游戏中模拟 GPU 回读、纹理写入及 NVIDIA 驱动接口不可用，并实际移走装备读取 DLL。地图仍能部署，FSR 回到原生，能读取的装备网格仍可由 CPU 简化。另验证了保守保留灯光和将 8× MSAA 降为设备可用的 2×，保存的画质选项保持原值。
- **其他显卡**　已检查九组显卡标识的菜单分支。上表标为“待实机验证”的设备仍需玩家在对应硬件上验证驱动、画面和性能。
