param(
    [string]$Version = "0.1.0",
    [switch]$SkipBridge
)

$ErrorActionPreference = "Stop"

$root = Split-Path -Parent $PSScriptRoot
$project = Join-Path $root "src\LyricsSync.WinForms\LyricsSync.WinForms.csproj"
$artifacts = Join-Path $root "artifacts\release"
$publishDir = Join-Path $artifacts "LyricsSync-v$Version"
$zipPath = Join-Path $artifacts "LyricsSync-v$Version-portable.zip"

function Get-AssemblyVersion([string]$version) {
    $parts = $version.Split(".")
    while ($parts.Count -lt 4) {
        $parts += "0"
    }

    return ($parts[0..3] -join ".")
}

function Find-MSBuild {
    $candidates = @(
        "C:\Program Files\Microsoft Visual Studio\2022\Community\MSBuild\Current\Bin\amd64\MSBuild.exe",
        "C:\Program Files\Microsoft Visual Studio\2022\Professional\MSBuild\Current\Bin\amd64\MSBuild.exe",
        "C:\Program Files\Microsoft Visual Studio\2022\Enterprise\MSBuild\Current\Bin\amd64\MSBuild.exe",
        "C:\Program Files\Microsoft Visual Studio\18\Community\MSBuild\Current\Bin\amd64\MSBuild.exe",
        "C:\Program Files\Microsoft Visual Studio\18\Professional\MSBuild\Current\Bin\amd64\MSBuild.exe",
        "C:\Program Files\Microsoft Visual Studio\18\Enterprise\MSBuild\Current\Bin\amd64\MSBuild.exe"
    )

    foreach ($candidate in $candidates) {
        if (Test-Path -LiteralPath $candidate) {
            return $candidate
        }
    }

    return $null
}

New-Item -ItemType Directory -Path $artifacts -Force | Out-Null
if (Test-Path -LiteralPath $publishDir) {
    Remove-Item -LiteralPath $publishDir -Recurse -Force
}

$assemblyVersion = Get-AssemblyVersion $Version
dotnet publish $project -c Release -o $publishDir `
    /p:Version=$Version `
    /p:AssemblyVersion=$assemblyVersion `
    /p:FileVersion=$assemblyVersion

Copy-Item -LiteralPath (Join-Path $root "README.md") -Destination (Join-Path $publishDir "README.md") -Force
Copy-Item -LiteralPath (Join-Path $root "installer\Install-VirtualDJBridge.ps1") -Destination (Join-Path $publishDir "Install-VirtualDJBridge.ps1") -Force

if (-not $SkipBridge) {
    $msbuild = Find-MSBuild
    if ($msbuild) {
        $bridgeProject = Join-Path $root "bridge\LyricsSync.VirtualDjBridge\LyricsSync.VirtualDjBridge.vcxproj"
        & $msbuild $bridgeProject /p:Configuration=Release /p:Platform=x64
        if ($LASTEXITCODE -ne 0) {
            exit $LASTEXITCODE
        }

        $bridgeDll = Join-Path $root "bridge\LyricsSync.VirtualDjBridge\bin\x64\Release\LyricsSyncBridge.dll"
        if (Test-Path -LiteralPath $bridgeDll) {
            $bridgeTarget = Join-Path $publishDir "VirtualDJBridge"
            New-Item -ItemType Directory -Path $bridgeTarget -Force | Out-Null
            Copy-Item -LiteralPath $bridgeDll -Destination (Join-Path $bridgeTarget "LyricsSyncBridge.dll") -Force
        }
    }
    else {
        Write-Warning "MSBuild was not found. Portable package will be created without the VirtualDJ bridge DLL."
    }
}

if (Test-Path -LiteralPath $zipPath) {
    Remove-Item -LiteralPath $zipPath -Force
}

Compress-Archive -Path (Join-Path $publishDir "*") -DestinationPath $zipPath -Force
Write-Host "Created $zipPath"
Write-Host "Publish folder: $publishDir"
