# 从源码构建

在 Windows x64 上安装 .NET SDK、.NET Framework 4.7.2 开发包，以及带 C++ x64 工具和 Windows SDK 的 Visual Studio。原生辅助 DLL 使用 D3D11。再准备一份装有 BepInEx 5 x64 的 Ravenfield。游戏程序集和 BepInEx 作为本地编译引用。

## 构建玩家包

打开 **x64 Native Tools Command Prompt for Visual Studio**，切换到仓库根目录，运行下面的命令。将 `D:\Games\Ravenfield` 改为自己的游戏目录。

```bat
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\build.ps1 -GameDir "D:\Games\Ravenfield"
```

脚本从 `src/` 编译七个托管 DLL 和一个 C++ x64 辅助 DLL，再打包当前着色器资源。发行包位于 `dist/RFOpt-2.6.10-win-x64.zip`，脚本会打印其 SHA-256。游戏目录只作为输入。

## 着色器

`assets/bundles/` 包含发行版使用的资源，可以直接构建玩家包。要修改着色器，用 Unity 2020.3.49 系列编辑器打开 `shaders/`。本版制作环境为 2020.3.49f1c1。关闭编辑器后，可以从仓库根目录运行下面的 PowerShell 命令，替换其中的编辑器路径。

```powershell
$editor = 'D:\Unity\Editor\Unity.exe'
$project = (Resolve-Path .\shaders).Path
& $editor -batchmode -quit -force-d3d11 -projectPath $project -executeMethod BuildRFOptBundles.BuildAll -logFile "$project\bundle-build.log" | Out-Null
if ($LASTEXITCODE) { throw "见 $project\bundle-build.log" }
```

这一步会重新生成 `relightsky-061`、`world-sky` 和 `rfsr`，写回 `assets/bundles/`。早期 AO、弹道和烟雾共用的 `rfoptao` 沿用原项目的预编译资源，本次整理未找到其原始 ShaderLab 工程。修改完资源后，重新运行玩家包构建命令。
