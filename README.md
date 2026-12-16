# Video Compressor Pro

A native, offline Windows video compressor intended for Microsoft Store distribution.

**M1 is in progress.** The existing WinUI window, title bar and empty main page are the current application. The solution also contains a configuration test runner. There is no media import, encoding, progress UI or Store release yet. Manual startup, Git setup and milestone approval remain outstanding.

Planned work includes H.264 and optional HEVC, hardware preference and software fallback, quality presets, size and percentage targets, savings estimates and measurements, resolution, frame rate and audio controls, queues, cancellation, pause after a job, comparisons, custom presets, history and System, Light and Dark themes. See [the roadmap](ROADMAP.md) and [architecture](ARCHITECTURE.md).

## Development

Use Windows 11 x64, Visual Studio with WinUI and MSIX development tools, Windows SDK 10.0.26100.0, a .NET SDK supporting net10.0 and .slnx, and the .NET 10 runtime. The inspected machine has Visual Studio 18 and SDK 11.0.101. Restore requires NuGet access or previously cached packages. The application uses C#, XAML and Windows App SDK 2.7.2.

From PowerShell in the repository root run

```powershell
dotnet restore 'Video Compressor Pro.slnx' -p:Platform=x64
dotnet build 'Video Compressor Pro.slnx' -c Debug -p:Platform=x64 --no-restore
dotnet build 'Video Compressor Pro.slnx' -c Release -p:Platform=x64 --no-restore
```

Open the solution in Visual Studio, select Video Compressor Pro as the startup project, choose Debug x64 and the Package launch profile, then press F5. Enable Developer Mode if deployment requests it. Confirm the title, resize the empty window and close it. Repeat with Release x64 without debugging. A successful compile alone does not verify deployment.

## Automated checks

After building, run both commands from the repository root.

```powershell
dotnet Tests/bin/Debug/net10.0/VideoCompressorPro.Tests.dll
dotnet Tests/bin/Release/net10.0/VideoCompressorPro.Tests.dll
```

The dependency-free console runner returns a nonzero exit code on failure. It checks declared capabilities, packaged images, direct version pins and local project paths. It inspects source XML, so keep build outputs in the repository. It does not exercise the UI, prove network isolation or test codecs. No test adapter is required.
