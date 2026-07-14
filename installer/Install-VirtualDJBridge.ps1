$ErrorActionPreference = "Stop"

$bridgeDll = Join-Path $PSScriptRoot "VirtualDJBridge\LyricsSyncBridge.dll"
if (-not (Test-Path -LiteralPath $bridgeDll)) {
    Write-Host "VirtualDJ bridge DLL was not included in this package."
    exit 0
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

    Copy-Item -LiteralPath $bridgeDll -Destination (Join-Path $pluginsRoot "LyricsSyncBridge.dll") -Force
    Copy-Item -LiteralPath $bridgeDll -Destination (Join-Path $autoStartDir "LyricsSyncBridge.dll") -Force
    Copy-Item -LiteralPath $bridgeDll -Destination (Join-Path $otherDir "LyricsSyncBridge.dll") -Force
    Copy-Item -LiteralPath $bridgeDll -Destination (Join-Path $generalDir "LyricsSyncBridge.dll") -Force
    Copy-Item -LiteralPath $bridgeDll -Destination (Join-Path $soundEffectDir "LyricsSyncBridge.dll") -Force
    Copy-Item -LiteralPath $bridgeDll -Destination (Join-Path $soundEffectDir "VDJ DataBridge.dll") -Force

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

@"
[Plugin]
Name=VDJ DataBridge
Type=SoundEffect
File=SoundEffect\VDJ DataBridge.dll
"@ | Set-Content -Path (Join-Path $pluginsRoot "native_VDJ DataBridge.ini") -Encoding ASCII
}

$documentsPluginsRoot = Join-Path ([Environment]::GetFolderPath("MyDocuments")) "VirtualDJ\Plugins64"
$localAppDataPluginsRoot = Join-Path $env:LOCALAPPDATA "VirtualDJ\Plugins64"
Install-BridgeToRoot $documentsPluginsRoot
Install-BridgeToRoot $localAppDataPluginsRoot

Write-Host "VirtualDJ bridge installed. Restart VirtualDJ afterwards."
