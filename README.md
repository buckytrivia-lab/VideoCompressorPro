# Video Compressor Pro

A native, offline Windows video compressor intended for Microsoft Store distribution.

Add videos, check the destination (Downloads/Compressed by default) and select Start compressing. Finished shows measured results for this session. Use × to remove one entry or Clear queue or Clear finished to clear the current list. Neither action deletes files or clears history. Removal is disabled during import and compression. Expand Advanced settings for per-file targets, custom bitrate (1 to 100,000 whole kbps), resolution limits, frame rate, hardware and audio options. The top-right gear opens Settings. The app defaults to a unique H.264 MP4 with stereo AAC when audio is present. Encoding may increase size. Windows codec support varies. Hardware use is unconfirmed.

Each video card shows stored dimensions, duration and an optional Windows thumbnail. Hover over the name for orientation and stream information. Changing the bitrate recalculates the estimated payload without decoding the video again. Compare the measured result with the source after encoding. Low-rate and quality warnings are heuristics. Metadata supplied by Windows can be absent or inaccurate, especially with variable frame rates. Missing essential stream information can prevent encoding.

Storage comparisons, presets, history and themes are available. The application uses independent compression artwork. See [the roadmap](ROADMAP.md) and [architecture](ARCHITECTURE.md).

## Microsoft Store package

See [release checks and packaging](RELEASE.md) for the x64 1.0.0.0 upload for Store ID 9NP2WH41VS3H, known limitations and remaining Store steps. The [privacy policy](PRIVACY.md) and [Store listing](STORE.md) are drafts.

## Development

Use Windows 11 x64, Visual Studio with WinUI and MSIX development tools, Windows SDK 10.0.26100.0, a .NET SDK supporting net10.0 and .slnx, and the .NET 10 runtime. The inspected machine has Visual Studio 18 and SDK 11.0.101. Restore requires NuGet access or previously cached packages. The application uses C#, XAML and Windows App SDK 2.7.2. Use the packaged launch profile for Windows App Runtime activation.

From PowerShell in the repository root run

```powershell
dotnet restore 'Video Compressor Pro.slnx' -p:Platform=x64
dotnet build 'Video Compressor Pro.slnx' -c Debug -p:Platform=x64 --no-restore
dotnet build 'Video Compressor Pro.slnx' -c Release -p:Platform=x64 --no-restore
```

Open the solution in Visual Studio, select Video Compressor Pro as the startup project, choose Debug x64 and the Package launch profile, then press F5. Enable Developer Mode if deployment requests it. Confirm the title, test import, resize, compress and cancel and close it. Repeat with Release x64 without debugging. A successful compile alone does not verify deployment.

## Automated checks

After building, run both commands from the repository root.

```powershell
dotnet Tests/bin/Debug/net10.0-windows10.0.26100.0/VideoCompressorPro.Tests.dll
dotnet Tests/bin/Release/net10.0-windows10.0.26100.0/VideoCompressorPro.Tests.dll
```

The dependency-free console runner returns a nonzero exit code on failure. It checks declared capabilities, packaged images, direct version pins and local project paths. It inspects source XML, so keep build outputs in the repository. It also generates temporary silent and tone clips, requests native encoding, decodes a frame, checks source hashes, collisions, corrupt input and cancellation. Windows media components are required. The suite also checks size arithmetic, signed savings, missing data and heuristic warnings. UI behavior and perceptual sync require manual testing. No test adapter is required.

## M4

Enter decimal MB or GB, or the percentage to remove. Targets are approximate. The optional second pass starts from the original for overshoots above 2% if a lower viable rate remains. Allow space for both attempts. A codec may still miss the budget substantially.

## M5

Choose Maximum, Balanced (default), Light or use Advanced settings for custom bitrate, size or reduction. Drop local videos or use Alt+O. Browse changes the destination. Alt+C starts compression. Compare original, estimated and measured bytes. Maximum prioritizes smaller files, Balanced suits everyday use and Light preserves more detail. When estimates suggest no savings, leave the skip option unchecked to proceed or select it to keep those files queued. Clear it to include them again. Presets are relative, not guaranteed quality levels.

## M6

Add files or drop a folder to append to the queue. Folder import reads the top level. Each row shows its own estimate. Settings apply to each file independently. Pause after current waits between files. Cancel stops remaining work and keeps completed outputs. Reselect failed files to retry.

## M7

Expand Video and audio for a short-edge limit, fps cap, AAC bitrate or audio removal. HEVC preference requires reported encoder and decoder availability. Rejected setup or failed output validation falls back to H.264 and identifies the codec in results. Check playback, aspect and audio sync on each device.

## M8

Open Settings (Alt+S) beside Open output folder. General previews System, Light or Dark and lets you select a default output folder. The Compression tab manages presets and can make the current settings the startup defaults. Save applies changes and Cancel discards them, including any theme preview. Add, apply or remove up to 20 named presets. History keeps up to 50 successful output filenames, times, codecs and byte counts locally. Turn off Remember successful compressions and save to stop adding new entries. Clear history removes those entries without touching videos.

## M9

The UI warns when a source already fits and reports per-file deviation. An optional correction discounts fixed audio and container costs. Reimport if file size changes. Targets can be missed by a wide margin. See ARCHITECTURE.md for the focused Release measurements and verification gaps.
