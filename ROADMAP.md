# Roadmap

Development through M11 is authorized. Store submission requires separate approval. Target tolerances and performance budgets must be defined from measurements.

| Milestone and objective | Depends on | Acceptance criteria | Main risk | Status |
|---|---|---|---|---|
| M1 — Project foundation | Existing WinUI solution | Preserve identity and files, verify origin and baseline branch, create feature branch, document design, pin dependencies, pass x64 builds, tests and startup review | Git permissions and deployment | Complete (M1 main baseline confirmed) |
| M2 — Native compression engine | M1 | Transcode a synthetic clip to playable H.264 MP4, verify audio sync, progress, cancellation, safe output and software fallback behavior | Driver and profile support | Implemented, manual UI and A/V sync checks outstanding |
| M3 — Media analysis and compression estimation | M2 | Read duration, dimensions and stream properties, handle missing metadata and compare estimated savings with measured output | Variable rates and inaccurate metadata | Implemented, manual review outstanding |
| M4 — Target file size compression | M3 | Validate MB, GB and percentage targets, reject impossible budgets and report measured deviation and actual savings against agreed thresholds | Overhead and bitrate drift | Implemented, manual review outstanding |
| M5 — Compression presets and professional UI | M4 | Apply quality presets, preview estimates and compare before and after using accessible keyboard navigation | Misleading quality expectations | Implemented, manual review outstanding |
| M6 — Batch compression | M5 | Verify queue order, per-job errors, progress, cancellation and pause after the current job | Partial outputs and disk exhaustion | Implemented, manual review outstanding |
| M7 — Advanced compression and codecs | M6 | Validate resolution, frame rate and audio choices, gate HEVC by capability and explain fallback | Codec availability and licensing | Implemented, manual review outstanding |
| M8 — Settings, history and themes | M7 | Round-trip custom presets and preferences, clear local history and verify System, Light and Dark modes | Privacy and schema migration | Implemented, manual review outstanding |
| M9 — Quality and performance optimization | M8 | Benchmark speed, memory, quality and size deviation across hardware and software against agreed budgets | Hardware variability | Implemented, manual review outstanding |
| M10 — Branding and final UI polish | M9 | Verify independent icons, layout, scaling, keyboard access and contrast across supported themes | DPI and accessibility regressions | Implemented. Manual DPI, contrast and keyboard checks remain |
| M11 — Microsoft Store release preparation | M10 | Validate identity, privacy disclosures, package, clean install, upgrade, uninstall and certification checks before submission approval | Signing and Store requirements | Reserved Store identity applied and x64 upload validated. Signed deployment and submission checks remain in [RELEASE.md](RELEASE.md) |
