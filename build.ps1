# Build KeyDisplay.exe.
# Requires: .NET Framework 4.x (built into Windows). .NET SDK Roslyn is optional and used when present.
# Keep this file ASCII-only: Windows PowerShell 5.1 mis-parses UTF-8 without BOM.
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$src = Join-Path $root 'src'
$out = Join-Path $root 'KeyDisplay.exe'
$ico = Join-Path $src 'KeyDisplay.ico'

$fw = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319'
if (-not (Test-Path (Join-Path $fw 'mscorlib.dll'))) { throw '.NET Framework 4.x not found.' }

$compilerExe = $null
$compilerArgs = @()

$sdkRoot = Join-Path $env:ProgramFiles 'dotnet\sdk'
$sdkDirs = @()
if (Test-Path $sdkRoot) {
    $sdkDirs = Get-ChildItem $sdkRoot -Directory -ErrorAction SilentlyContinue |
        ForEach-Object {
            $baseName = ($_.Name -split '-')[0]
            [version]$parsed = $null
            if ([version]::TryParse($baseName, [ref]$parsed)) {
                [PSCustomObject]@{
                    Version = $parsed
                    IsStable = ($_.Name -notmatch '-')
                    FullName = $_.FullName
                }
            }
        } |
        Sort-Object @{ Expression = 'Version'; Descending = $true }, @{ Expression = 'IsStable'; Descending = $true }
}

foreach ($sdk in $sdkDirs) {
    $roslynExe = Join-Path $sdk.FullName 'Roslyn\bincore\csc.exe'
    if (Test-Path $roslynExe) {
        $compilerExe = $roslynExe
        $compilerArgs = @('/langversion:7.3')
        break
    }
}

if (-not $compilerExe) {
    $dotnetExe = Join-Path $env:ProgramFiles 'dotnet\dotnet.exe'
    if (-not (Test-Path $dotnetExe)) {
        $dotnetCmd = Get-Command dotnet -ErrorAction SilentlyContinue
        if ($dotnetCmd) { $dotnetExe = $dotnetCmd.Source }
    }

    if ($dotnetExe -and (Test-Path $dotnetExe)) {
        foreach ($sdk in $sdkDirs) {
            $roslynDll = Join-Path $sdk.FullName 'Roslyn\bincore\csc.dll'
            if (Test-Path $roslynDll) {
                $compilerExe = $dotnetExe
                $compilerArgs = @('exec', $roslynDll, '/langversion:7.3')
                break
            }
        }
    }
}

if (-not $compilerExe) {
    $fwCsc = Join-Path $fw 'csc.exe'
    if (Test-Path $fwCsc) {
        $compilerExe = $fwCsc
        $compilerArgs = @()
    }
}

if (-not $compilerExe) {
    throw 'C# compiler not found (.NET SDK Roslyn or .NET Framework csc.exe).'
}

if (-not (Test-Path $ico)) { & (Join-Path $root 'tools\make-icon.ps1') }

$compileArgs = $compilerArgs + @(
    '/nologo',
    '/target:winexe',
    '/platform:x86',
    '/optimize+',
    '/nostdlib+',
    '/codepage:65001',
    "/win32manifest:$src\app.manifest",
    "/win32icon:$ico",
    "/out:$out",
    "/r:$fw\mscorlib.dll",
    "/r:$fw\System.dll",
    "/r:$fw\System.Core.dll",
    "/r:$fw\System.Drawing.dll",
    "/r:$fw\System.Windows.Forms.dll",
    "$src\KeyDisplay.cs"
)

& $compilerExe @compileArgs
if ($LASTEXITCODE -ne 0) { throw "Build failed with exit code $LASTEXITCODE" }

Write-Host "Built $out using $compilerExe"