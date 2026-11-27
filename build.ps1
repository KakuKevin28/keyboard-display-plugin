# Build KeyDisplay.exe.
# Requires: .NET Framework 4.x (built into Windows) and any .NET SDK (provides Roslyn csc).
# Keep this file ASCII-only: Windows PowerShell 5.1 mis-parses UTF-8 without BOM.
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$src = Join-Path $root 'src'
$out = Join-Path $root 'KeyDisplay.exe'
$ico = Join-Path $src 'KeyDisplay.ico'

$csc = Get-ChildItem (Join-Path $env:ProgramFiles 'dotnet\sdk') -Directory -ErrorAction SilentlyContinue |
    Sort-Object { [version]$_.Name } -Descending |
    ForEach-Object { Join-Path $_.FullName 'Roslyn\bincore\csc.exe' } |
    Where-Object { Test-Path $_ } |
    Select-Object -First 1
if (-not $csc) { throw 'Roslyn compiler not found (install .NET SDK).' }

$fw = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319'
if (-not (Test-Path (Join-Path $fw 'mscorlib.dll'))) { throw '.NET Framework 4.x not found.' }

if (-not (Test-Path $ico)) { & (Join-Path $root 'tools\make-icon.ps1') }

& $csc /nologo /target:winexe /platform:x86 /optimize+ /langversion:7.3 /nostdlib+ /codepage:65001 `
    "/win32manifest:$src\app.manifest" "/win32icon:$ico" "/out:$out" `
    "/r:$fw\mscorlib.dll" "/r:$fw\System.dll" "/r:$fw\System.Core.dll" `
    "/r:$fw\System.Drawing.dll" "/r:$fw\System.Windows.Forms.dll" `
    "$src\KeyDisplay.cs"
if ($LASTEXITCODE -ne 0) { throw "Build failed with exit code $LASTEXITCODE" }

Write-Host "Built $out"