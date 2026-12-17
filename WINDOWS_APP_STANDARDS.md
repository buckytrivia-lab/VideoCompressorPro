# Windows app development standards

Use these checks from the first working screen onward. Apply them to features in the approved scope. Follow the project's technology, privacy and Git rules.

## Themes and controls

- Centralize colors in shared WinUI theme dictionaries. Use `ThemeResource` for values that change at runtime. Support Light, Dark, System and Windows high contrast.
- Test both mismatched combinations of Windows and app themes. Change themes while a dialog is open, cancel the preview, then save a different theme and restart.
- Check normal, pointer-over, pressed, selected, focused and disabled states. A background setter alone may be overridden by the control template. Keep primary actions visibly accented with legible text on hover and press.
- Check buttons, combo boxes and their flyouts, toggles, checkboxes, expanders, tabs, tooltips and dialogs. Use the workspace accent consistently in Settings.

## Window and layout

- For custom title bars, synchronize caption colors on load and when the root's actual theme changes. Check minimize, maximize, restore and close when active, inactive, hovered and pressed. Preserve dragging, resizing and Snap Layouts.
- Check narrow and maximized windows and 100%, 125%, 150% and 200% scaling where practical. Keep primary actions reachable. Set sensible minimum sizes, allow content to scroll when necessary and prevent clipping or overlap.
- Trim long filenames and paths with ellipses and expose full values in tooltips. Verify keyboard order, visible focus and accessible names for icon buttons.

## Queue and processing

- Support native pickers and drag-and-drop. Append new files, prevent duplicates and show thumbnails, type, size, dimensions and duration when available. Label unavailable metadata honestly.
- Offer individual removal, Clear queue and Clear finished. These actions only change lists. Recalculate counts, totals and estimates immediately.
- Separate estimates from measured results. Warn about likely size increases. Make skipping optional and keep skipped items queued.
- Cover empty, ready, processing, paused, completed, failed and cancelled states. Keep work asynchronous, disable conflicting actions and report per-file and overall progress.
- Support cancellation and pausing after the current job. Isolate batch failures, allow retry and explain recovery for corrupt, inaccessible or unsupported inputs without displaying raw exceptions.

## Settings and persistence

- Keep the Settings gear in the top-right toolbar. Use a native dialog with General, Processing, History and About sections as appropriate. Provide Save, Cancel and Reset to defaults. Revert previews on Cancel.
- Restart Debug and Release builds to verify appearance, destination, processing defaults, custom presets, history preference and history. Use source-generated System.Text.Json metadata for trimmed .NET builds.
- Distinguish missing settings from unreadable or incompatible data. Preserve unreadable data and disclose when changes cannot persist. Save atomically.
- Show output filenames, timestamps and relevant results in local history. Allow disabling recording and clearing history independently. Never delete media when clearing history.

## File safety and performance

- Preserve originals. Create exclusive temporary files, validate output before reporting success and publish with collision-safe unique names. Clean up only temporary files belonging to the current job.
- Test low disk space, missing destinations, filename collisions, cancellation, closing mid-job and recovery. Verify original files remain unchanged.
- Detect runtime capabilities, prefer supported acceleration and use controlled software fallback where feasible. Distinguish a hardware preference from verified GPU use.
- Bound concurrency and memory. Avoid repeated decoding and whole-video buffering. Dispose streams, images, media and GPU resources promptly.

## Microsoft Store

- Use an independent identity and replace all template artwork. Keep the short in-app name separate from the exact reserved product name.
- Match `Package/Properties/DisplayName` to Partner Center, including case, spaces, punctuation and Unicode characters. Preserve en dashes and XML-escape ampersands as `&amp;`. Check related visual display names.
- Use Visual Studio MSBuild for Release x64 packaging. Open the final MSIXUPLOAD, extract its MSIX and verify the actual manifest name, publisher, publisher display name, product display name, version, architecture and capabilities. Check the resource map against the package identity.
- Verify Release startup, resource loading and persistence. Run the Windows App Certification Kit against the intended package. Confirm the report identity and record optional failures even when the overall result passes.
- Never invent credentials, reuse another product's identity or weaken Windows security.

## Efficient development

- Read project instructions and relevant documentation first. Use one agent unless authorized otherwise. Reuse proven patterns, keep dependencies minimal and preserve approved UI and working features.
- Use focused checks during development and full regression tests plus Debug and Release builds at relevant milestone boundaries. Aim for zero errors and warnings. Repeat successful checks only when there is a technical reason.
- Keep progress reports concise. Record executed checks, limitations and remaining manual work separately. Keep handoff documentation current.

## Appendix for a future AI upscaler only

This section applies exclusively to a separate upscaler project. It adds no dependencies or requirements to Video Compressor Pro.

- Prove local inference on Windows 11, Ryzen 5 4600H, GTX 1650 and 16 GB RAM before investing in advanced UI. Evaluate ONNX Runtime and DirectML, CPU fallback and compatibility beyond CUDA. Avoid a mandatory Python runtime.
- Verify commercial redistribution rights for models and dependencies. Assess Store package size early and inform users before large model downloads.
- Use overlapping tiles sized to available memory. Recover gracefully from GPU memory exhaustion. Check tile seams, aspect ratio, transparency, EXIF orientation, color profiles, HDR and bit depth.
- Stream video through bounded buffers. Preserve timestamps, variable frame timing, audio and sync. Check temporal flicker and estimate disk requirements before large jobs.
- Show original and output dimensions with synchronized zoom, pan and comparison previews. Explain that generated detail may differ from the original scene.
