param(
    [string]$Configuration = "Release",
    [string]$Platform = "x64",
    [switch]$EnableInVirtualDjSettings
)

$ErrorActionPreference = "Stop"

$root = Split-Path -Parent $PSScriptRoot
$project = Join-Path $PSScriptRoot "LyricsSync.VirtualDjBridge\LyricsSync.VirtualDjBridge.vcxproj"
$msBuild = "C:\Program Files\Microsoft Visual Studio\2022\Community\MSBuild\Current\Bin\amd64\MSBuild.exe"

if (-not (Test-Path $msBuild)) {
    $msBuild = "C:\Program Files\Microsoft Visual Studio\18\Community\MSBuild\Current\Bin\amd64\MSBuild.exe"
}

if (-not (Test-Path $msBuild)) {
    throw "MSBuild.exe was not found."
}

$pathValue = [System.Environment]::GetEnvironmentVariable("Path", "Process")
[System.Environment]::SetEnvironmentVariable("PATH", $null, "Process")
[System.Environment]::SetEnvironmentVariable("Path", $pathValue, "Process")

& $msBuild $project /p:Configuration=$Configuration /p:Platform=$Platform
if ($LASTEXITCODE -ne 0) {
    exit $LASTEXITCODE
}

$dll = Join-Path $PSScriptRoot "LyricsSync.VirtualDjBridge\bin\$Platform\$Configuration\LyricsSyncBridge.dll"
if (-not (Test-Path $dll)) {
    throw "Bridge DLL was not found: $dll"
}

function Install-BridgeToRoot([string]$pluginsRoot) {
    New-Item -ItemType Directory -Path $pluginsRoot -Force | Out-Null
    $autoStartDir = Join-Path $pluginsRoot "AutoStart"
    $otherDir = Join-Path $pluginsRoot "Other"
    $generalDir = Join-Path $pluginsRoot "General"
    $soundEffectDir = Join-Path $pluginsRoot "SoundEffect"
    New-Item -ItemType Directory -Path $autoStartDir -Force | Out-Null
    New-Item -ItemType Directory -Path $otherDir -Force | Out-Null
    New-Item -ItemType Directory -Path $generalDir -Force | Out-Null
    New-Item -ItemType Directory -Path $soundEffectDir -Force | Out-Null

    Copy-Item -Path $dll -Destination (Join-Path $pluginsRoot "LyricsSyncBridge.dll") -Force
    Copy-Item -Path $dll -Destination (Join-Path $autoStartDir "LyricsSyncBridge.dll") -Force
    Copy-Item -Path $dll -Destination (Join-Path $otherDir "LyricsSyncBridge.dll") -Force
    Copy-Item -Path $dll -Destination (Join-Path $generalDir "LyricsSyncBridge.dll") -Force
    Copy-Item -Path $dll -Destination (Join-Path $soundEffectDir "LyricsSyncBridge.dll") -Force
    Copy-Item -Path $dll -Destination (Join-Path $soundEffectDir "VDJ DataBridge.dll") -Force

@"
[Plugin]
Name=LyricsSync Bridge
Type=SoundEffect
File=SoundEffect\LyricsSyncBridge.dll
"@ | Set-Content -Path (Join-Path $pluginsRoot "native_LyricsSync Bridge.ini") -Encoding ASCII

@"
[Plugin]
Name=LyricsSync Bridge
Type=Other
File=Other\LyricsSyncBridge.dll
"@ | Set-Content -Path (Join-Path $pluginsRoot "native_LyricsSync Bridge General.ini") -Encoding ASCII

    Remove-Item -LiteralPath (Join-Path $pluginsRoot "native_LyricsSync Bridge FX.ini") -Force -ErrorAction SilentlyContinue

@"
[Plugin]
Name=VDJ DataBridge
Type=SoundEffect
File=SoundEffect\VDJ DataBridge.dll
"@ | Set-Content -Path (Join-Path $pluginsRoot "native_VDJ DataBridge.ini") -Encoding ASCII

    Write-Host "LyricsSyncBridge.dll was installed to: $pluginsRoot, $autoStartDir, $otherDir, $generalDir, and $soundEffectDir"
}

function Enable-BridgeInSettings([string]$virtualDjRoot) {
    $settingsPath = Join-Path $virtualDjRoot "settings.xml"
    if (-not (Test-Path $settingsPath)) {
        Write-Host "VirtualDJ settings.xml was not found: $settingsPath"
        return
    }

    if (Get-Process -Name "virtualdj" -ErrorAction SilentlyContinue) {
        throw "VirtualDJ is still open. Please close VirtualDJ, then run the script again with -EnableInVirtualDjSettings."
    }

    $backupPath = "$settingsPath.lyricssync-backup-$(Get-Date -Format 'yyyyMMdd-HHmmss')"
    Copy-Item -Path $settingsPath -Destination $backupPath -Force

    [xml]$settings = Get-Content -Path $settingsPath -Encoding UTF8
    $controls = $settings.settings.controls
    if ($null -eq $controls) {
        throw "settings.xml does not contain a controls node."
    }

    $masterEffects = $controls.SelectSingleNode("masterEffects")
    if ($null -eq $masterEffects) {
        $masterEffects = $settings.CreateElement("masterEffects")
        [void]$controls.AppendChild($masterEffects)
    }

    $effects = @()
    if (-not [string]::IsNullOrWhiteSpace($masterEffects.InnerText)) {
        $effects = $masterEffects.InnerText.Split(",") | ForEach-Object { $_.Trim() } | Where-Object { $_ }
    }

    foreach ($effectName in @("LyricsSync Bridge", "VDJ DataBridge")) {
        if ($effects -notcontains $effectName) {
            $effects += $effectName
        }
    }

    $masterEffects.InnerText = ($effects -join ",")
    $settings.Save($settingsPath)
    Write-Host "VirtualDJ Master-Effekte aktualisiert. Backup: $backupPath"
}

$documentsPluginsRoot = Join-Path ([Environment]::GetFolderPath("MyDocuments")) "VirtualDJ\Plugins64"
$localAppDataPluginsRoot = Join-Path $env:LOCALAPPDATA "VirtualDJ\Plugins64"
Install-BridgeToRoot $documentsPluginsRoot
Install-BridgeToRoot $localAppDataPluginsRoot
if ($EnableInVirtualDjSettings) {
    Enable-BridgeInSettings (Split-Path -Parent $localAppDataPluginsRoot)
}

Write-Host "VirtualDJ must be restarted afterwards so the bridge can be loaded."
