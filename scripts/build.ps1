param([Parameter(Mandatory = $true)][string]$GameDir)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$game = (Resolve-Path -LiteralPath $GameDir).Path
$managed = Join-Path $game 'ravenfield_Data/Managed'
$core = Join-Path $game 'BepInEx/core'
foreach ($file in @("$managed/Assembly-CSharp.dll", "$core/BepInEx.dll", "$core/0Harmony.dll")) {
    if (!(Test-Path -LiteralPath $file -PathType Leaf)) { throw "Missing build reference: $file" }
}
$null = Get-Command dotnet -ErrorAction Stop
$null = Get-Command cl.exe -ErrorAction Stop
$csc = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
if (!(Test-Path -LiteralPath $csc)) { throw 'Install the .NET Framework C# compiler (x64).' }
$bin = [IO.Directory]::CreateDirectory((Join-Path $root 'build/bin')).FullName
$dist = [IO.Directory]::CreateDirectory((Join-Path $root 'dist')).FullName

# Building RFOptPlugin also builds its RFOpt project reference.
foreach ($project in @('RFOptPlugin', 'AIEquipment')) {
    & dotnet build "$root/src/$project/$project.csproj" --configuration Release --output $bin "-p:RFOptGame=$game" --nologo
    if ($LASTEXITCODE) { throw "$project build failed" }
}
$refs = @(Get-ChildItem -LiteralPath $managed -Filter 'UnityEngine*.dll' | ForEach-Object { '/r:' + $_.FullName })
$refs += @("/r:$managed/Assembly-CSharp.dll", "/r:$managed/Unity.Postprocessing.Runtime.dll", "/r:$managed/netstandard.dll",
           "/r:$core/BepInEx.dll", "/r:$core/0Harmony.dll", "/r:$bin/RFOpt.dll")
$targets = [ordered]@{
    'FirstPerson' = 'RFOpt.FpTurnReturn'
    'FrameGeneration' = 'RFOpt.FrameGeneration'
    'OccludedLighting' = 'RFOpt.OccludedLighting'
    'SuperResolution' = 'RFOpt.SuperResolution'
}
foreach ($target in $targets.Keys) {
    $files = @(Get-ChildItem -LiteralPath "$root/src/$target" -Filter '*.cs' -File | Sort-Object Name | ForEach-Object FullName)
    $name = $targets[$target]
    $optimize = if ($target -eq 'FrameGeneration') { '/optimize-' } else { '/optimize+' }
    & $csc /nologo /target:library $optimize /unsafe+ "/out:$bin/$name.dll" @refs @files
    if ($LASTEXITCODE) { throw "$name build failed" }
}
Push-Location -LiteralPath $bin
try {
    & cl.exe /nologo /O2 /MT /EHsc /std:c++17 /LD "$root/src/AIEquipment/equipment-readback.cpp" /link /OUT:equipment-readback.dll
    if ($LASTEXITCODE) { throw 'Native D3D11 helper build failed' }
    $pe = [IO.File]::ReadAllBytes((Join-Path $bin 'equipment-readback.dll'))
    $machine = [BitConverter]::ToUInt16($pe, [BitConverter]::ToInt32($pe, 60) + 4)
    if ($machine -ne 0x8664) { throw 'Use the x64 Native Tools command prompt for Visual Studio.' }
} finally { Pop-Location }

# The release contains only these files; local settings and game libraries never enter the archive.
$plugins = 'BepInEx/plugins'
$light = "$plugins/RFOpt.OccludedLighting"
$sr = "$plugins/RFOpt.SuperResolution"
$files = [ordered]@{
    "$plugins/RFOpt.dll" = "$bin/RFOpt.dll"
    "$plugins/RFOptPlugin.dll" = "$bin/RFOptPlugin.dll"
    "$plugins/RFOpt.AIEquipment.dll" = "$bin/RFOpt.AIEquipment.dll"
    "$plugins/RFOpt.AIEquipment.Native.dll" = "$bin/equipment-readback.dll"
    "$plugins/RFOpt.FpTurnReturn.dll" = "$bin/RFOpt.FpTurnReturn.dll"
    "$plugins/RFOpt.FrameGeneration.dll" = "$bin/RFOpt.FrameGeneration.dll"
    "$light/RFOpt.OccludedLighting.dll" = "$bin/RFOpt.OccludedLighting.dll"
    "$light/relightsky-061" = "$root/assets/bundles/relightsky-061"
    "$light/world-sky" = "$root/assets/bundles/world-sky"
    "$sr/RFOpt.SuperResolution.dll" = "$bin/RFOpt.SuperResolution.dll"
    "$sr/rfsr" = "$root/assets/bundles/rfsr"
    "$sr/FSR-LICENSE.txt" = "$root/LICENSES/AMD-FSR.txt"
    'rfoptao' = "$root/assets/bundles/rfoptao"
    'VCSField-Docs/COMPATIBILITY.md' = "$root/docs/COMPATIBILITY.md"
    'VCSField-Docs/INSTALL.md' = "$root/docs/INSTALL.md"
    'VCSField-Docs/CONFIGURATION.md' = "$root/docs/CONFIGURATION.md"
    'VCSField-Docs/RFOpt.cfg.example' = "$root/examples/RFOpt.cfg.example"
    'VCSField-Docs/THIRD_PARTY_NOTICES.md' = "$root/THIRD_PARTY_NOTICES.md"
    'VCSField-Docs/LICENSES/AMD-FSR.txt' = "$root/LICENSES/AMD-FSR.txt"
    'VCSField-Docs/LICENSES/Unity-Builtin-Shaders.txt' = "$root/LICENSES/Unity-Builtin-Shaders.txt"
}
Add-Type -AssemblyName System.IO.Compression.FileSystem
$package = Join-Path $dist 'VCSField-2.6.11-win-x64.zip'
$tmp = Join-Path $dist ([Guid]::NewGuid().ToString('N') + '.tmp')
try {
    $zip = [IO.Compression.ZipFile]::Open($tmp, 'Create')
    try {
        foreach ($entry in $files.GetEnumerator()) {
            [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip, $entry.Value, $entry.Key)
        }
    } finally { $zip.Dispose() }
    if ([IO.File]::Exists($package)) { [IO.File]::Replace($tmp, $package, [System.Management.Automation.Language.NullString]::Value) }
    else { [IO.File]::Move($tmp, $package) }
} finally { if ([IO.File]::Exists($tmp)) { [IO.File]::Delete($tmp) } }
$hash = [Security.Cryptography.SHA256]::Create()
$stream = [IO.File]::OpenRead($package)
try { Write-Output (([BitConverter]::ToString($hash.ComputeHash($stream)) -replace '-', '') + '  ' + $package) }
finally { $stream.Dispose(); $hash.Dispose() }
