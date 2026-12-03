# 修改 VCSField 源码并构建玩家包

Vibe Coder‘s Screamer Field 的源码按功能拆分。归位速度、AI 装备细节阈值等固定算法在这里修改。画质预设、光照筛选和超分档位已有玩家设置入口。[玩家设置与配置示例](CONFIGURATION.md)

## 找到要修改的代码

| 想改的行为 | 修改入口与复核方法 |
|---|---|
| 第一人称转动后更快或更慢归位 | `TurnMotion.Released` 判断何时停止转动，`TurnMotion.Step` 用 `1 - exp(-2.5 × dt)` 衰减转身偏移。提高正系数 `2.5` 会加快松手后的收回。分别试一次持续转动和突然停手，再观察开火时的后坐反馈。[FpTurnReturn.cs](../src/FirstPerson/FpTurnReturn.cs) |
| 改变 AI 装备选择低模的时机 | `HeldEquipment.Select` 比较投影到屏幕的网格误差。进入和离开低模有不同的阈值。用主视角与独立瞄具分别观察同一把 AI 武器。[EquipmentPlugin.cs](../src/AIEquipment/EquipmentPlugin.cs) · [网格处理](../src/AIEquipment/EquipmentMesh.cs) |
| 改变什么模型算灯、每个模型可放几盏 | `FixtureFilter` 处理严格识别，`ModelLampShape.Limit` 给出每个模型的上限。点光和聚光在 `RoomLighting` 中创建。用灯管、双面灯牌和普通屏幕同框核对。[灯具识别](../src/OccludedLighting/FixtureFilter.cs) · [形状与上限](../src/OccludedLighting/ModelLampShape.cs) · [补光绘制](../src/OccludedLighting/RoomLighting.cs) |
| 调整 FSR 比例或着色器 | 内部尺寸和放大管线在 `SuperResolution.cs`，菜单文字与序号在 `Menu.cs`，两处一起核对。修改 `Upscale.compute` 后重建 `rfsr`，在原生及三档 FSR 下检查 HUD 和瞄具对齐。[渲染入口](../src/SuperResolution/SuperResolution.cs) · [菜单](../src/SuperResolution/Menu.cs) · [放大与锐化](../shaders/Assets/SR/Upscale.compute) |
| 调整核心画质或玩法 | 视频控件、保存逻辑和武器平衡表分别在下列文件。修改后可在同一场景切换画质，再检查武器数值只随独立玩法设置变化。[画质菜单](../src/RFOpt/RFOptVideoMenu.cs) · [配置读取和保存](../src/RFOpt/RFOptGraphicsConfig.cs) · [武器平衡](../src/RFOpt/RFOptWeaponBalance.cs) |

## 编译环境

在 Windows x64 上安装 .NET SDK、.NET Framework 4.7.2 开发包，以及带 C++ x64 工具和 Windows SDK 的 Visual Studio。原生辅助 DLL 使用 D3D11。再准备一份装有 BepInEx 5 x64 的 Ravenfield。游戏程序集和 BepInEx 作为本地编译引用。

## 构建玩家包

打开 **x64 Native Tools Command Prompt for Visual Studio**，切换到仓库根目录，运行下面的命令。将 `D:\Games\Ravenfield` 改为自己的游戏目录。

```bat
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\build.ps1 -GameDir "D:\Games\Ravenfield"
```

脚本从 `src/` 编译七个托管 DLL 和一个 C++ x64 辅助 DLL，再打包着色器和玩家说明。输出为 `dist/VCSField-2.6.10-win-x64.zip`，构建完成后会打印 SHA-256。游戏目录只用于读取编译引用。现有 BepInEx 插件 ID、DLL 名称和配置键都采用 `RFOpt` 命名，以便旧版设置和组件依赖继续工作。

## 着色器

`assets/bundles/` 包含发行版使用的资源，可以直接构建玩家包。要修改着色器，用 Unity 2020.3.49 系列编辑器打开 `shaders/`。本版制作环境为 2020.3.49f1c1。关闭编辑器后，可以从仓库根目录运行下面的 PowerShell 命令，替换其中的编辑器路径。

```powershell
$editor = 'D:\Unity\Editor\Unity.exe'
$project = (Resolve-Path .\shaders).Path
& $editor -batchmode -quit -force-d3d11 -projectPath $project -executeMethod BuildRFOptBundles.BuildAll -logFile "$project\bundle-build.log" | Out-Null
if ($LASTEXITCODE) { throw "见 $project\bundle-build.log" }
```

这一步会重新生成 `relightsky-061`、`world-sky` 和 `rfsr`，写回 `assets/bundles/`。早期 AO、弹道和烟雾共用的 `rfoptao` 沿用原项目的预编译资源，本次整理未找到其原始 ShaderLab 工程。修改完资源后，重新运行玩家包构建命令。
