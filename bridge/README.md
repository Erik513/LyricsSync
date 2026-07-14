# LyricsSync VirtualDJ Bridge

This bridge is a small VirtualDJ AutoStart plugin. It queries VirtualDJ live deck state with VDJScript and writes snapshots to:

`%LOCALAPPDATA%\LyricsSync\VirtualDjBridge\state.json`

The WinForms app reads this file as the only source for live deck assignment and transport state. If the bridge is not available, the UI keeps the deck slots empty instead of guessing from VirtualDJ History.

The installer copies the DLL into both the official `Documents\VirtualDJ\Plugins64` plugin tree and the local-app-data plugin tree. It also writes `native_LyricsSync Bridge*.ini` files, because some VirtualDJ installations do not load plain AutoStart DLLs without a native plugin entry. Restart VirtualDJ after installing or rebuilding the bridge.
