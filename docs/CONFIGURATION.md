# VCSField 设置指南

画面先从 **Options → Video** 调起。要手改配置，先退出游戏，保存文件后重新启动。以下路径均从含有 `ravenfield.exe` 的游戏根目录算起。

## 画质与超分

如果 **Graphics Preset** 当前是 **Game (core graphics)**，核心画质由游戏接管。要比较 VCSField 的高级抗锯齿与模糊效果，可先选 **Quality** 或 **Cinematic**，再调下面两项。

| 想改什么 | 实际入口 | 怎样调整 |
|---|---|---|
| 抗锯齿与动态模糊 | **Advanced AA**、**Motion Blur** | 例如选择 **MSAA 8 + SMAA**，再把动态模糊从 **0%** 调到 **30%**。模糊强度每次可调 10%，两者可以同时生效。 |
| 预设、阴影和枪身反光 | **Graphics Preset**、**Shadow Quality**、**Weapon Gloss** | 可以先选预设，再比较阴影或枪身材质。**Weapon Gloss** 有 **Original**、**Realistic**、**Matte** 三种观感。 |
| 场景分辨率和锐化 | **Super Resolution**、**FSR Sharpness** | 85% 保留最多内部像素，77% 和 67% 依次降低绘制分辨率。锐化从 0% 到 100%，菜单步长为 5%。 |
| 驱动帧生成 | **Driver Frame Generation** | 驱动公开开关且有 Ravenfield 专属配置时可选择 **2x (Smooth Motion)**，保存后重启游戏。其他状态和 AMD 设置见[显卡兼容表](COMPATIBILITY.md)。 |
| 画面对照 | **RFOpt Tools → Compare core graphics** | 用同一机位比较核心画质效果。此项作用于核心画质，FSR、独立光照和玩法调整使用各自的设置。 |

在 Island 以 1920×1080 输出时，三档 FSR 分别实测为 **1632×918**、**1476×830**、**1280×720**。游戏菜单显示当前摄像机实际使用的尺寸。菜单显示 **Native (custom camera)** 时，当前自定义视角已回到原生。

设备无法创建超分所需的纹理时，行标题显示 **Native** 和原因。保存的超分档位、锐化值和高级 AA 选择仍可在另一台支持它们的设备上使用。动态模糊需要运动矢量。

超分配置位于 `BepInEx/config/local.rfopt.sr.cfg`。以下示例选中 FSR 85% 并把锐化设为 15%。`Mode` 的 0、1、2、3 分别对应原生、85%、77%、67%。初装使用 0。

```ini
[Display]
Mode = 1
Sharpening = 15
```

## 哪些发光物件可以照亮场景

打开 `BepInEx/config/local.rfopt.occluded-lighting.cfg`。灯具识别决定哪些材质能生成补光；按视角筛选决定当前摄像机需要提交哪些灯。两项可以独立启用。

| 设置 | 初装值 | 作用 |
|---|---|---|
| `[Diagnostics] StrictFixtureIdentification` | `false` | 开启后只给通过灯具识别的发光面补光。地图上的显示屏仍能显示亮色，缺少可识别特征的模型灯也可能只剩自发光。 |
| `[Diagnostics] CullFixturesByView` | `false` | 开启后按当前视角和光的影响范围筛选，并在适用时考虑遮挡。位于镜头背后的灯，其光照范围仍可能覆盖眼前的墙。 |
| `[Lighting] ResponsePercent` | `75` | 对应 **Lighting Range & Count**，可在游戏里调 50–100%。开启按视角筛选后，这个比例参与模型补光的距离和数量筛选。默认显示 **(fixtures: all)** 时，降低滑块仍会保留全部合格的模型补光灯。 |
| `[Lighting] FixtureLightShape` | `Point` | 可选 `Point`（全向点光）、`SpotMax`（179° 聚光）或 `Spot135`（135° 聚光）。适用于插件生成的模型灯。 |
| `[Lighting] Enabled` | `true` | 设为 `false` 可关闭独立光照模块，比较同一地图在核心光照路径下的表现。 |

排查**招牌也在照墙**时，先只把 `StrictFixtureIdentification` 改为 `true`，重启后回到原机位比较。如果问题是**面对很多真灯时卡顿**，可以单独开启 `CullFixturesByView`，进图后试着调低 **Lighting Range & Count**。一次改一项，更容易看出起作用的是哪一个开关。

## 武器、AI 与第一人称手感

游戏根目录的 `RFOpt.cfg` 使用 `键=值` 格式。只改想调整的行，已有同名键就修改原行。没有这个文件时，可从玩家包里的 `VCSField-Docs/RFOpt.cfg.example` 复制一份。已有视频菜单保存值时，预设和高级 AA 等重叠项目会优先采用游戏保存的值。

| 目标 | 改法 |
|---|---|
| 恢复部分武器原来的射击间隔、伤害和初速 | 设 `weaponBalance=0`，重启游戏。设回 `1` 可启用项目的武器平衡表。 |
| 使用游戏原有的 AI 交战转向上限 | 设 `aiTurnSpeed=0`。参考配置为 `90`，单位是度／秒。 |
| 调整近距离 AI 视线检测 | `aiSightSamples=2` 使用两次采样，设为 `1` 改为一次。此项会影响 AI 的感知判断。 |
| 恢复原有的第一人称转身归位速度 | 退出游戏，把 `BepInEx/plugins/RFOpt.FpTurnReturn.dll` 移到游戏目录之外。放回并重启即可恢复更快归位。 |

第一人称归位和 AI 装备细节在本版中采用固定算法。要自定义归位速度或装备细节切换阈值，源码仓库中的 `docs/BUILD.md` 列有对应文件与构建方法。
