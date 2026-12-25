[CmdletBinding()]
param(
    [string]$OutputDir = '',
    [string]$DnlibPath = '',
    [string]$ReferenceAssembliesPath = ''
)

$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
if (-not $OutputDir) { $OutputDir = Join-Path $root 'dist' }
if (-not $DnlibPath) { $DnlibPath = Join-Path $root 'third_party\dnlib\dnlib.dll' }
$version = '1.0'

function Find-Csc {
    $candidates = @(
        (Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'),
        (Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe')
    )
    foreach ($candidate in $candidates) {
        if (Test-Path $candidate) { return $candidate }
    }
    throw '找不到 .NET Framework 4.x 的 csc.exe。请安装 .NET Framework 4.8 Developer Pack 后重试。'
}

function Resolve-ReferenceAssemblies {
    param([string]$Hint)
    $candidates = New-Object System.Collections.Generic.List[string]
    if ($Hint) { $candidates.Add($Hint) }
    $candidates.Add((Join-Path ${env:ProgramFiles(x86)} 'Reference Assemblies\Microsoft\Framework\.NETFramework\v4.8'))
    $candidates.Add((Join-Path $env:ProgramFiles 'Reference Assemblies\Microsoft\Framework\.NETFramework\v4.8'))
    $candidates.Add((Join-Path $root '.build\net48refs\build\.NETFramework\v4.8'))
    foreach ($candidate in $candidates) {
        if ($candidate -and (Test-Path (Join-Path $candidate 'PresentationFramework.dll')) -and (Test-Path (Join-Path $candidate 'System.Windows.Forms.dll'))) {
            return $candidate
        }
    }

    Write-Host '本机未找到 .NET Framework 4.8 参考程序集，正在从 NuGet 下载...'
    $refRoot = Join-Path $root '.build\net48refs'
    $zipPath = Join-Path $root '.build\net48refs.zip'
    New-Item -ItemType Directory -Force (Join-Path $root '.build') | Out-Null
    if (-not (Test-Path $zipPath)) {
        $ProgressPreference = 'SilentlyContinue'
        Invoke-WebRequest -Uri 'https://www.nuget.org/api/v2/package/Microsoft.NETFramework.ReferenceAssemblies.net48/1.0.3' -OutFile $zipPath -UseBasicParsing -TimeoutSec 120
    }
    if (Test-Path $refRoot) { Remove-Item $refRoot -Recurse -Force }
    Expand-Archive -Path $zipPath -DestinationPath $refRoot -Force
    $resolved = Join-Path $refRoot 'build\.NETFramework\v4.8'
    if (-not (Test-Path (Join-Path $resolved 'PresentationFramework.dll'))) {
        throw '.NET Framework 4.8 参考程序集下载/解压失败。请通过 -ReferenceAssembliesPath 指定参考程序集目录。'
    }
    return $resolved
}

$csc = Find-Csc
if (-not (Test-Path $DnlibPath)) {
    throw "找不到 dnlib.dll：$DnlibPath"
}
$refs = Resolve-ReferenceAssemblies -Hint $ReferenceAssembliesPath
$buildDir = Join-Path $root '.build\out'
New-Item -ItemType Directory -Force $buildDir | Out-Null
New-Item -ItemType Directory -Force $OutputDir | Out-Null

$helperDll = Join-Path $buildDir 'PclDarkPatch.dll'
$patcherExe = Join-Path $buildDir 'PclPatcher.exe'
$toolExe = Join-Path $buildDir 'PCL2深色模式补丁.exe'

Write-Host '1/3 编译运行时辅助组件 PclDarkPatch.dll ...'
$helperArgs = @(
    '/nologo', '/noconfig', '/nostdlib+', '/target:library', '/platform:anycpu',
    "/out:$helperDll",
    "/r:$refs\mscorlib.dll", "/r:$refs\System.dll", "/r:$refs\System.Core.dll",
    "/r:$refs\PresentationFramework.dll", "/r:$refs\PresentationCore.dll",
    "/r:$refs\WindowsBase.dll", "/r:$refs\System.Xaml.dll",
    (Join-Path $root 'src\PclDarkPatch.cs')
)
& $csc @helperArgs
if ($LASTEXITCODE -ne 0) { throw 'PclDarkPatch 编译失败。' }

Write-Host '2/3 编译补丁器 PclPatcher.exe ...'
$patcherArgs = @(
    '/nologo', '/noconfig', '/nostdlib+', '/target:exe', '/platform:anycpu',
    "/out:$patcherExe",
    "/r:$refs\mscorlib.dll", "/r:$refs\System.dll", "/r:$refs\System.Core.dll",
    "/r:$DnlibPath",
    (Join-Path $root 'src\PclPatcher.cs')
)
& $csc @patcherArgs
if ($LASTEXITCODE -ne 0) { throw 'PclPatcher 编译失败。' }

Write-Host '3/3 编译单文件安装器 PCL2深色模式补丁.exe ...'
$toolArgs = @(
    '/nologo', '/noconfig', '/nostdlib+', '/target:winexe', '/platform:anycpu',
    "/out:$toolExe",
    "/win32icon:$(Join-Path $root 'src\pcl.ico')",
    "/resource:$patcherExe,PatcherExe",
    "/resource:$DnlibPath,DnlibDll",
    "/resource:$helperDll,HelperDll",
    "/r:$refs\mscorlib.dll", "/r:$refs\System.dll", "/r:$refs\System.Core.dll",
    "/r:$refs\System.Drawing.dll", "/r:$refs\System.Windows.Forms.dll",
    (Join-Path $root 'src\PclDarkInstaller.cs')
)
& $csc @toolArgs
if ($LASTEXITCODE -ne 0) { throw 'PclDarkInstaller 编译失败。' }

$distTool = Join-Path $OutputDir 'PCL2深色模式补丁.exe'
Copy-Item $toolExe $distTool -Force
Copy-Item (Join-Path $root '使用说明.txt') (Join-Path $OutputDir '使用说明.txt') -Force

$stage = Join-Path $OutputDir "PCL2深色模式补丁-v$version"
New-Item -ItemType Directory -Force $stage | Out-Null
Copy-Item $distTool (Join-Path $stage 'PCL2深色模式补丁.exe') -Force
Copy-Item (Join-Path $root '使用说明.txt') (Join-Path $stage '使用说明.txt') -Force
$zip = Join-Path $OutputDir "PCL2深色模式补丁-v$version.zip"
if (Test-Path $zip) { Remove-Item $zip -Force }
Compress-Archive -Path $stage -DestinationPath $zip -CompressionLevel Optimal

Write-Host ''
Write-Host "构建完成：$distTool"
Write-Host "发布包：$zip"
Get-Item $distTool, $zip | Select-Object Name, Length, LastWriteTime | Format-Table -AutoSize
