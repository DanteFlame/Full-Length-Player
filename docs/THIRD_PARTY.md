# Bundled playback engine

libmpv is from https://github.com/shinchiro/mpv-winbuild-cmake/releases/tag/20261210
Asset: mpv-dev-x86_64-20261210-git-afd386480c.7z
SHA-256: 9f7cb0c52e4e1297aa5ab2e33fe59273b81646a8d93b9361042d8d4c875d3af5

MPV source: https://github.com/mpv-player/mpv/tree/afd386480c
Build recipes and dependency definitions: https://github.com/shinchiro/mpv-winbuild-cmake/tree/75033c1e5b207aee88d0c44a5839331ba64dfb5d
MPV licensing: https://github.com/mpv-player/mpv/blob/afd386480c/Copyright
MPV documentation: https://mpv.io/manual/master/
Client API: https://github.com/mpv-player/mpv/blob/afd386480c/include/mpv/client.h

The package places the unmodified libmpv-2.dll beside FullLengthPlayer.exe.
The mpv-distribution folder retains every other file from the development archive,
including upstream headers and notices. MPV and its dependencies retain their
respective upstream licenses. Bundling them does not relicense them as application code. Consult upstream Copyright and the
pinned build recipes for the GPL/LGPL and other component terms and source locations.

CI fixture generation uses ffmpeg-x86_64-git-a08586ab6.7z from the same release.
SHA-256: 88538a10a86184e29afbeae821af0939fef3bcbd4e704c018876a3c2d24a8cee
FFmpeg source: https://github.com/FFmpeg/FFmpeg/tree/a08586ab61540afbf523538f6896af8969a22483
Upstream build run for both archives: https://github.com/shinchiro/mpv-winbuild-cmake/actions/runs/48435676886
FFmpeg is a test tool and is not included in the application artifact.

Vulkan loader: official LunarG runtime components 1.4.357.0, downloaded from
https://sdk.lunarg.com/sdk/download/1.4.357.0/windows/vulkan-runtime-components.zip
Archive SHA-256: A14672EFED15AAFC7F5A16572D35CD3A3416EADF670AEEE3CDF50EE32D5FBF83
The archive hash and the x64 loader's Authenticode signature are verified before bundling. Its original
distribution/notices are retained in vulkan-distribution. Source and licensing:
https://github.com/KhronosGroup/Vulkan-Loader/tree/v1.4.357
The loader is an imported dependency of libmpv, even when using D3D11 output.


## YouTube resolver

The `youtube` folder bundles yt-dlp 2026.08.19 and Deno 2.9.6 for Windows x64.
Both are downloaded from their official GitHub releases with SHA-256 checks pinned
in `scripts/fetch-youtube.ps1`. No runtime auto-update is performed.

- yt-dlp: https://github.com/yt-dlp/yt-dlp/releases/tag/2026.08.19
  Includes its LICENSE and THIRD_PARTY_LICENSES.txt. The official executable also
  bundles the EJS challenge solver and third-party dependencies covered by those notices.
- Deno: https://github.com/denoland/deno/releases/tag/v2.9.6
  Includes upstream LICENSE.md; use the upstream source tag for source and notices.

MPV remains the decoder/player; yt-dlp only resolves the selected video's stream
metadata. Deno supplies yt-dlp's supported JavaScript runtime.
