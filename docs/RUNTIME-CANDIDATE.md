# Windows runtime comparison

The default Windows x64 build remains self-contained on .NET 8. From a Windows checkout, run `./build.ps1` with the .NET 8 SDK for the fallback, or `./build.ps1 -Runtime 10` with the .NET 10 SDK for the candidate. The build prerequisites and pinned native dependencies are the same.

| Build | Publish folder |
| --- | --- |
| Default (.NET 8) | `publish/FullLengthPlayer-win-x64` |
| Candidate (.NET 10) | `publish/FullLengthPlayer-net10-candidate-win-x64` |

Use separate extraction folders. Launch `FullLengthPlayer.exe` from the selected folder. Both versions use the same Windows profile settings and last-session location. Save a named session before switching builds and close one player before opening the other. Keep the .NET 8 folder available for rollback.

The existing Windows workflow compares both targets on `feature/windows-preview-m16`. It checks the included runtime versions and loaded modules, launches each extracted EXE twice, and runs the packaged playback suite. Only the default target is eligible for the existing release path on its designated branches.

The hosted Windows Server runs cannot establish compatibility with Windows 10 Pro 22H2 build 19045.6466. This edition is outside the [official .NET 10 support list](https://github.com/dotnet/core/blob/main/release-notes/10.0/supported-os.md). Keep .NET 8 as the default pending an actual device test. Neither package requires installing a system-wide .NET runtime.
