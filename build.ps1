# Builds DockFinder.exe from src\*.cs with the C# compiler from Visual Studio Build Tools.
# Uses only .NET Framework 4.8 (part of Windows) - nothing is downloaded.
param([switch]$Run, [string]$OutDir)
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$vswhere = "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe"
$vs = & $vswhere -latest -products * -property installationPath
$csc = "$vs\MSBuild\Current\Bin\Roslyn\csc.exe"
$winmd = "${env:ProgramFiles(x86)}\Windows Kits\10\UnionMetadata\10.0.26100.0\Windows.winmd"
$fw = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
$out = if ($OutDir) { $OutDir } else { "$root\bin" }
New-Item -ItemType Directory -Force $out | Out-Null
$refs = 'mscorlib','System','System.Core','System.Xml','System.Drawing','System.Windows.Forms','System.Management','Microsoft.CSharp','System.Xaml',
        'System.Runtime','System.Runtime.WindowsRuntime','System.Runtime.InteropServices.WindowsRuntime','System.Threading.Tasks','System.Collections','System.Web.Extensions','System.ServiceProcess','System.Data' | ForEach-Object { "/r:$fw\$_.dll" }
$refs += 'PresentationCore','PresentationFramework','WindowsBase','WindowsFormsIntegration','UIAutomationClient','UIAutomationTypes' | ForEach-Object { "/r:$fw\WPF\$_.dll" }
$src = Get-ChildItem "$root\src" -Filter *.cs | ForEach-Object { $_.FullName }
$a = @('/nologo','/noconfig','/nostdlib+','/target:winexe','/platform:x64','/optimize+','/highentropyva+','/langversion:latest','/utf8output','/nowarn:1701,1702,0649,0169,0414,0067',
       "/win32manifest:$root\src\app.manifest", "/out:$out\DockFinder.exe", "/r:$winmd") + $refs + $src
if (Test-Path "$root\src\app.ico") { $a += "/win32icon:$root\src\app.ico" }
# A running copy keeps its file: move it aside, the new one is used at the next start.
Get-ChildItem $out -Filter 'DockFinder.old*.exe' | ForEach-Object { try { Remove-Item $_.FullName -Force -ErrorAction Stop } catch {} }
if (Test-Path "$out\DockFinder.exe") { try { Remove-Item "$out\DockFinder.exe" -Force -ErrorAction Stop } catch { Rename-Item "$out\DockFinder.exe" "DockFinder.old$(Get-Random).exe" } }
$rsp = "$out\build.rsp"
$a | ForEach-Object { if ($_ -eq '/noconfig') { return }; if ($_ -match '\s') { if ($_ -match '^(/[a-z0-9]+:)(.*)$') { $matches[1] + '"' + $matches[2] + '"' } else { '"' + $_ + '"' } } else { $_ } } | Set-Content $rsp -Encoding utf8
& $csc /noconfig "@$rsp"
$code = $LASTEXITCODE
Remove-Item $rsp -Force
if ($code -ne 0) { exit $code }
foreach ($d in 'lang','themes') { if (Test-Path "$root\$d") { Copy-Item "$root\$d" $out -Recurse -Force } }
"OK  $out\DockFinder.exe  $([math]::Round((Get-Item "$out\DockFinder.exe").Length/1KB)) KB"
if ($Run) { Start-Process "$out\DockFinder.exe" }
