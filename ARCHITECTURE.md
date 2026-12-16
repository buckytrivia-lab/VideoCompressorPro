# Architecture

## Current boundaries

The existing Video Compressor Pro.slnx contains the packaged WinUI project in Video Compressor Pro/ and the Windows console project in Tests/. App activates MainWindow, which owns the title bar and navigates to MainPage. Keep these files at their original paths and retain Video_Compressor_Pro. The test runner reads solution and project files without loading WinUI. Neither project references the converter.

Use one application project until actual reuse or test isolation warrants a library. MainPage owns picker and progress UI. The runner links local service sources for native integration tests. Add folders and types only when implementing their first consumer. Prefer constructor parameters to a container. Introduce an interface when a real platform boundary needs a substitute for tests.

## M2 execution and planned responsibilities

Source.ReadAsync inspects the selected StorageFile. Compression.Profile preserves stored dimensions, pixel aspect and rational frame rate and requests stereo 128 kbps AAC for audio inputs. Compression.RunAsync forces re-encoding. A rejected hardware-preferred preparation can retry once with acceleration disabled. Execution failures and cancellation never trigger another encode. A GUID-named file is created exclusively, checked for streams, dimensions and duration, then renamed with Windows collision handling. Cancellation ends at publication. Window close requests cancellation and waits for cleanup. Abrupt termination or filesystem errors can leave a .vcp- temporary file.

| Location under the app | Responsibility |
|---|---|
| Existing shell and future Views/ | Window lifetime, pickers, accessible XAML and UI dispatch |
| ViewModels/ | Bindable state, commands, validation messages and progress presentation |
| Models/ | Immutable source metadata, requests, plans and results with explicit units |
| Services/Analysis/ | Read native metadata and distinguish unknown values from zero |
| Services/Compression/ | Keep pure bitrate planning separate from native profile creation, preparation, execution and cancellation |
| Services/Queue/ | Own job transitions, ordering and pause boundaries independent of window lifetime |
| Services/Files/ | Reserve unique temporary destinations, validate output and publish without replacement |
| Services/Settings/ and Services/History/ | Separate versioned preferences from clearable, minimal local records |
| Services/Diagnostics/ | Local, redacted failure details without media paths or telemetry |

A future view model submits a request. Analysis supplies source facts, a planner evaluates constraints and the native service executes the plan. Only validated output becomes a successful result. Keep long work off the UI thread and marshal display changes to the UI. Test pure decisions independently of device integration, then use synthetic clips for Windows-specific checks.

## M3 analysis

Source retains the Windows profile stream properties, stored dimensions, orientation, duration and byte count from import. The view requests one bounded Windows thumbnail and disposes the stream after decoding. An icon or unavailable image leaves the preview empty. Reimport externally changed files to refresh metadata.

Estimate.Calculate uses decimal tick arithmetic and rounds the nominal stream payload up to whole bytes. MP4 overhead and encoder drift are unknown. Missing size suppresses savings. Missing or invalid duration or selected rate suppresses estimation. Savings.Compare retains negative values for growth. The measured size comes from the validated file before the same-folder rename. Estimate changes never rewrite that result.

Warnings are advisory. Flag nonpositive estimated savings, a requested rate below 20% of the source video rate or below 0.035 bits per pixel per frame, and a possible already compressed source below 0.025 bits per pixel per frame. Density requires known dimensions and a plausible reported frame rate (1–240 fps). These initial thresholds cannot determine perceptual quality or detect prior encoding. Validate across real content in M9.

## Read-only reference findings

NativeVideoConverter separates MediaInfoService, EncodingPlan, OutputFile, WindowsTranscodingService, view models and history. Its native path requests hardware acceleration, forces re-encoding, creates an exclusive partial file and prepares the transcode. Adopt these safety boundaries after validation. Its file-based C# tests include selected sources. Here a solution console project preserves the lightweight command-line approach without importing converter files. No converter runtime, data, signing identity or build output is shared.

## Feasibility and validation plan

**Evidence in M1** covers the existing API usage in reference source, independent manifest identity and this solution's build and configuration checks. M2 tests exercise actual MP4 encoding and frame decoding. Perceptual quality, audio sync and hardware selection remain unverified.

M2 uses MediaTranscoder and MediaEncodingProfile for MP4/H.264. Check preparation results, validate actual decodability, duration and sync, and measure output. A hardware preference alone cannot establish which encoder ran. Compare hardware-preferred and software-requested runs on the GTX 1650 machine and other devices. Record driver, timing, bitrate and quality differences. Only consider direct Media Foundation work for a demonstrated API gap.

For a future target of B bytes and duration D seconds, estimate video bits per second as 8 × (B − reserved container bytes) / D − total retained audio bits per second. Reject invalid durations, overflow and budgets below tested limits. Define decimal MB and GB and distinguish percentage saved from percentage retained in the UI. Account for silent input, audio rounding and multiple tracks. Measure MP4 overhead by clip duration and sample count. Short clips can spend a disproportionate share on headers.

Requested rates may drift with driver, scene complexity and rate control. Measure absolute and relative size error before choosing tolerances. Consider at most one user-visible retry from the original when an overshoot exceeds tolerance and a lower rate remains viable. Respect cancellation and available space. Never promise exact size or lossless output. Already compressed inputs may grow. Warn about aggressive targets, compare quality and report negative savings honestly.

Treat HEVC decode and encode as separate capabilities. Validate installed components, hardware, playback compatibility and applicable distribution and licensing terms before offering it. Do not bundle codecs or assume entitlement. Keep H.264 available where supported and explain any proposed codec change. No licensing determination has been made.

## M4

Plan reserves 4,096 bytes plus 1.5% and 600 bytes per second for muxing, subtracts the AAC allocation and floors video kbps. Reject below 64 kbps, cap at 100,000. These are provisional safeguards. Compare measured deviation with zero and flag overshoots for optional correction. A valid under-budget retry wins, otherwise keep the closer overshoot. The 2% trigger is not a tolerance guarantee. Test on longer real clips, check free space, cancellation and target deviation manually.

## M5

Provisional responsive Fluent layout stacks cards below 860 effective pixels. Presets scale by pixel rate and cap against available source bitrate. Test keyboard navigation, drag and drop, resizing, high contrast and scaling manually before final visual approval.

## M6

Batch runs one asynchronous operation at a time on the captured context. Cancellation interrupts the pause gate. Import skips unreadable items. Each job has an isolated error result. Overall progress weights jobs equally and includes failures. Verify mixed input, folder permissions, disk full, pause, resume and close during cancellation on device.

## M7

Limits preserve smaller inputs, round scaled dimensions to even values and keep fractional rates below the cap. The same audio budget drives profile, estimate and target allocation. A 720p HEVC trial reported 1280×736 on this machine. Reject mismatched dimensions even when an encoder is advertised. No codec is redistributed. Runtime errors remain isolated job failures. Review distribution terms before release.

## M8

The packaged local folder holds a versioned UTF-8 JSON document using source-generated System.Text.Json metadata. Replace using an exclusive temporary file in the same directory. An unreadable schema disables writes to preserve existing data. No media paths, thumbnails or file names are recorded. Test interactive theme switching, restart, preset application and clear history. Concurrent windows can overwrite each other’s settings.
