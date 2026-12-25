# GpuLog

GpuLog shows which programs are using the GPU, including the full path of each program. A miner usually looks like one program holding **Compute** near the top for a long time. Games usually show **3D**. Video playback shows **Video**.

The log stays on this PC. Nothing is sent anywhere.

## Install

You do not need to install .NET or any other runtime. Windows 10 x64, version 1809 or newer, is required. That is the version that reports GPU use per program.

1. Download [GpuLog-Setup.exe](https://github.com/raminelnunez/GpuLog/releases/latest/download/GpuLog-Setup.exe).
2. Double-click it and approve the Windows prompt.
3. Click **Install**.

The installer is not code-signed, so Windows may say **Windows protected your PC**. Click **More info**, then **Run anyway**.

Windows starts the watcher with the PC. You can close the window. Open **GpuLog** from the Start menu whenever you want to look.

The green **Code** button on GitHub downloads the source code, not the app. Use the link above.

## How to read it

The **Now** tab lists programs currently using the GPU. Click a column heading to sort. The path is the file on disk.

The sentence at the top is the part to read first:

- A program that has held **Compute** at or above 70% for 10 minutes is called out by name and path. Mining usually looks like that.
- A program that has held **3D** that hard is called out as heavy graphics. Games do this. Mining sometimes does too.
- Otherwise the window says that no program has held the GPU that hard.

Programs under 5% are hidden until you turn on **Show programs under 5%**. Select a row to see its command line and a chart. Blue is overall GPU use. Orange is Compute.

**History** lists each stretch of GPU use. **Settings** changes the 70% / 10 minute flag, how often the watcher checks, and how many days to keep. The defaults are already useful.

## Uninstall

Open **Settings > Apps** in Windows and uninstall **GpuLog**, or open GpuLog, go to **Settings**, and click **Uninstall**. The history stays in `C:\ProgramData\GpuLog` until you delete that folder.

## Build

The projects target .NET 10. From this folder:

```powershell
dotnet test
./build/publish.ps1
```

`build/publish.ps1` writes a self-contained `artifacts\win-x64` folder with `GpuLog.exe` (the window) and `GpuLogService.exe` (the watcher). With [NSIS](https://nsis.sourceforge.io) installed, it also writes `artifacts\GpuLog-Setup.exe`.

To publish a release, push a tag such as `v1.0.0`. GitHub Actions tests, builds and attaches `GpuLog-Setup.exe` to the release.

The GPU counters and the Windows service can only run on Windows. The tests cover the counter parsing, the session log, and the sentences the window shows.
