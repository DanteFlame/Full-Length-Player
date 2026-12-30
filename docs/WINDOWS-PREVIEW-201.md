# Full-Length Player · Windows x64 preview 201

**Start with .NET 8.** Both builds are self-contained. Keep the .NET 8 folder for rollback. The .NET 10 candidate is experimental. Windows 10 Pro 22H2 build 19045.6466 falls outside [Microsoft’s .NET 10 supported editions](https://github.com/dotnet/core/blob/main/release-notes/10.0/supported-os.md). Skip the candidate if it fails to start. No runtime installation or Windows upgrade is required to test the default package.

[Windows run #201](https://github.com/DanteFlame/Full-Length-Player/actions/runs/52827291024) built both packages from [`ad27b548125359c7f2597cbdf3e99fcea3cc586a`](https://github.com/DanteFlame/Full-Length-Player/commit/ad27b548125359c7f2597cbdf3e99fcea3cc586a). The project still carries the beta.8 version label. Identify these previews by the run number, runtime and checksums. Keep your existing stable and beta folders separate.

## Download and start

| Build | GitHub download | Inner application ZIP | Extracted files |
|---|---:|---:|---:|
| [.NET 8.0.34 · default](https://github.com/DanteFlame/Full-Length-Player/actions/runs/52827291024/artifacts/18273201042) | 202,901,897 bytes | 203,357,051 bytes | 486 |
| [.NET 10.0.16 · experimental](https://github.com/DanteFlame/Full-Length-Player/actions/runs/52827291024/artifacts/18272247109) | 182,306,990 bytes | 182,708,261 bytes | 293 |

1. Sign in to GitHub and download the artifacts before **6 January 2027 at 19:53 UTC**. These are temporary CI downloads.
2. Save your current session under a new name and close the player. Both builds share your Windows profile settings and last-session location. Keep the named original intact.
3. Use **Extract All** on the GitHub download. Extract the ZIP inside it into a separate empty folder for each runtime. The .NET 10 download and inner ZIP have the same name. Never combine their contents with another build.
4. Launch `FullLengthPlayer.exe` from the fully extracted folder. Test one build at a time. To roll back, close the candidate and open the .NET 8 EXE.

## Real-device checklist

Run these checks first on .NET 8, then repeat on .NET 10 if it launches. Use the same files, mix, playback speed and display settings for comparisons. Record pass, fail or skipped for each runtime.

- [ ] **Startup and window controls.** Start, close and reopen twice. Check drag, resize, snap, double-click maximize and restore, system menu, minimize and Alt+F4. Try normal and high DPI, move across monitors if available, and check labels, Tab focus and Setup visibility.
- [ ] **Paused loading.** Open an authorized local or Windows SMB file for Reaction A and another for Source B. Check that neither starts playing. Toggle Setup and Watch. Check 4:3, 16:9 and 16:10, all eight opposing anchors, corner resizing, crop, pan, zoom and reset.
- [ ] **Shared playback.** Space or K toggles playback. J/L and left/right jump five seconds. S/D change both rates by 0.25×. A toggles 1× and G toggles favorite speed. Test at 1× and 2×. Watch for stalls, audio drift and dropped frames, and note the current Ethernet link speed.
- [ ] **Independent controls and sync.** Try Shift+J/K/L over each video, F1/F2 selection away from video, and Shift+wheel volume. Relock after independent changes. Verify B = A + offset, comma/period nudges of 0.05 s, both offset signs and five-second seeks. Play through the overlap boundaries. The longer timeline should finish with the other picture held at its edge.
- [ ] **Audio and subtitles.** Listen to both streams, change tracks independently, test embedded and external ASS subtitles and adjust the mix. Press H after at least ten seconds. Confirm the rewind at 1× with A at 100% and B muted, followed by exact restoration. Cancel a second replay manually and check for stale speed or mute settings.
- [ ] **Solo.** In a fresh session Show Source B starts on. Switch it off, load only A and check aspect, duration, seek, speed, volume, H and fullscreen. With a pair loaded, disable B during playback, seeking or replay. B should be hidden, silent and paused. Re-enable it and check the pairing and offset without surprise playback. A single embedded soundtrack cannot be separated.
- [ ] **Moonlight on the 4:3 iPad.** Use F/F11 and Esc. Check the HUD over both videos, wake and auto-hide, timeline, volume, replay and exit. Tap the center, double-tap each side, hold left for 1× or right for favorite and release to restore. Check that controls receive taps once and the video remains correctly positioned.
- [ ] **Authorized HLS and interruption.** Pair an authorized direct stream with a local source. Verify paused opening and seeking. If buffering occurs while locked, both should hold and then recover together. Pausing or cancelling a wait must prevent automatic resume.
- [ ] **Save and repair.** Save paired and solo copies, reopen on the same PC and Windows account, and check paused restoration, tracks, mix, rate, mode, geometry, exact offset and position within 0.2 s. For an expired Reaction A link, use **Session → Repair session**. Try Cancel and an invalid link first. Retry with a fresh authorized URL for the same video and enter required HTTP settings again. Verify B and progress survive, then save to a new file and reopen it. Check a copy across runtimes in both directions.

For any failure, note runtime, Windows build, display scale, local or Moonlight, media type, steps, expected and actual results. Keep private URLs, headers, credentials and session files out of feedback.

## Evidence and limits

Both Windows Server 2022 jobs launched the extracted EXE twice, checked responsiveness, resizing and clean exit, and loaded CoreCLR, libmpv and Vulkan from the app folder. The packaged suite passed dual and solo playback, seek and offset checks, replay, fullscreen, loopback HLS interruption and repair, protected sessions and paused restore. CI used null audio output. Physical Windows 10 compatibility, audible mixing, GPU performance, high DPI, Moonlight and real CDN behavior remain open. The optional public YouTube probe encountered a sign-in/bot check. Live YouTube playback remains unverified.

On local CI fixtures, native property reads per locked UI refresh fell from 52 to 24 paused and 51 to 23 playing ([baseline #197](https://github.com/DanteFlame/Full-Length-Player/actions/runs/52781008074) and both #201 jobs, 16 refreshes per state). These counts do not establish lower overall CPU usage or faster playback. Each package contains one identical libmpv DLL and matching native dependencies and notices.

## SHA-256

Use PowerShell `Get-FileHash -Algorithm SHA256 -LiteralPath '.\filename.zip'` with the relevant path. Compare against the matching layer below. The executable hashes match each runtime’s Windows startup report.

### .NET 8

| File | SHA-256 |
|---|---|
| GitHub download `FullLengthPlayer-net8-win-x64.zip` | `0807bbe1f9a1b5a3dbc0c76e38bbd304121781fea85025fdc17e5a376bdc3c9f` |
| Inner `FullLengthPlayer-win-x64.zip` | `9f0d6a9f16d2e53844407b8e8032c344ce6d674c444c8b94510e18da12de25d1` |
| `FullLengthPlayer.exe` | `d53e839ad98c18c6f850676a902b751413995f86c9879b8a075ec30edba98d32` |

### .NET 10

| File | SHA-256 |
|---|---|
| GitHub download `FullLengthPlayer-net10-candidate-win-x64.zip` | `031a339d6b68c5aead7d65b4a7261b0384465bda17880f0cf62d6d306e948eee` |
| Inner `FullLengthPlayer-net10-candidate-win-x64.zip` | `31f2be65d261be259479f51a9c94b9c09bfbfb7022ca73e2f73ea143fd32339b` |
| `FullLengthPlayer.exe` | `8f0aa814f6981e29e685bd8929f8f84c4d293e9216423dc2e9e75548cad708a1` |
