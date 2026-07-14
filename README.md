# LyricsSync

![LyricsSync logo](src/LyricsSync.WinForms/Assets/LyricsSync-logo.png)

LyricsSync is a Windows desktop application that follows VirtualDJ decks in real time and displays synchronized lyrics or a cover-focused song view.

## Architecture

- `LyricsSync.Application`: provider contracts, models, parsing, matching, deck selection and synchronization logic. It has no infrastructure or UI dependency.
- `LyricsSync.Data`: embedded-tag, local-file, LRCLIB and cache providers. It references only the application layer and has no VirtualDJ dependency.
- `LyricsSync.VirtualDJ`: the VirtualDJ Live Bridge adapter. It references only the application layer.
- `LyricsSync.WinForms`: composition root and presentation layer. This is the only project that references `CustomWFUI.dll` and it wires the other layers together.
- `LyricsSync.Tests`: unit and integration-style component tests for the application, data and VirtualDJ adapter layers.

The dependency direction is:

```text
WinForms -> Application
         -> Data -> Application
         -> VirtualDJ -> Application
Tests    -> Application, Data, VirtualDJ
```

Data sources and the VirtualDJ adapter can therefore be replaced independently through the interfaces in `LyricsSync.Application/Abstractions`.

## Development

Requirements:

- Visual Studio 2022 with .NET Framework 4.8.1 targeting pack
- .NET 8 SDK for CLI builds and tests
- The included `lib/CustomWFUI/CustomWFUI.dll`

Build and test the complete solution:

```powershell
dotnet restore .\LyricsSync.sln -p:NuGetAudit=false
dotnet build .\LyricsSync.sln --no-restore
dotnet test .\LyricsSync.sln --no-restore -p:NuGetAudit=false
```

The app receives deck count, metadata, play state and position from the bundled VirtualDJ Live Bridge. Lyrics lookup is performed independently per deck and prefers embedded synchronized lyrics, local LRC files, cached results and online providers.

## Release Build

Set the GitHub repository for update checks in:

`src/LyricsSync.WinForms/App.config`

```xml
<add key="LyricsSync.UpdateCheck.GitHubRepository" value="OWNER/REPOSITORY" />
```

Then create a portable release package:

```powershell
powershell -ExecutionPolicy Bypass -File .\build\Generate-AppIcon.ps1
powershell -ExecutionPolicy Bypass -File .\build\Publish-Release.ps1 -Version 0.1.0
```

The ZIP is written to:

`artifacts\release\LyricsSync-v0.1.0-portable.zip`

## Installer

The installer definition is:

`installer\LyricsSync.iss`

Build it with Inno Setup after creating the release folder:

```powershell
iscc .\installer\LyricsSync.iss /DMyAppVersion=0.1.0
```

The generated setup file is written to:

`artifacts\release\LyricsSync-Setup-v0.1.0.exe`

## GitHub Releases

The workflow `.github/workflows/release.yml` builds release assets automatically when a tag like `v0.1.0` is pushed. The app checks GitHub Releases on startup and opens the release page when a newer version is available.

The workflow restores and runs the complete Release test suite before creating or uploading an installer.
