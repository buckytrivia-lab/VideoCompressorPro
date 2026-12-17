# Video Compressor Pro contributor instructions

## Resume safely
Read [Windows app standards](WINDOWS_APP_STANDARDS.md) and apply the relevant checks throughout development. The AI upscaler appendix is for a separate project and does not authorize changes here.

Read this file, README.md, ROADMAP.md and ARCHITECTURE.md. Recover the latest user authorization and manual test results. Verify the repository root, status including untracked files, staged and unstaged diffs, current branch, recent commits and remotes before editing. Preserve existing work. An unborn main is possible. If so, check for the ignored artifacts/M1-baseline snapshot and compare it with current files. Never stage the entire working tree as a baseline. Do not assume approval from documentation.

## Scope
Build an independent offline Windows desktop video compressor for the Microsoft Store. Work only on the explicitly authorized milestone. Keep the roadmap current. Report changes, risks, actual test counts, builds, manual checks and blockers. Stop for manual testing and explicit approval. Never start the next milestone automatically.

Use WinUI 3, XAML, C#, .NET, Windows App SDK and native Windows media APIs. Prefer MediaTranscoder and MediaEncodingProfile. Justify any direct Media Foundation work and any new package before adding it. Pin direct dependencies. No FFmpeg, Electron, web UI, Python runtime, cloud processing, external conversion, telemetry, paid SDKs, monetization or licensing gates.

Keep the existing solution, folder names and Video_Compressor_Pro namespace. Follow lightweight MVVM. Keep window integration in views, presentation state in view models and policies in testable services or models. Add components only for active requirements. Avoid speculative abstractions.

The sibling NativeVideoConverter repository is strictly read-only. Inspect relevant source only. Never edit, delete, restore, build, run tools or Git there, generate files there, link its source or reference its binaries. Keep package identity and data independent.

## Git
Use main for stable baselines and feature/m1-project-foundation for M1. Verify the intended base and remote before branching. Never join unrelated histories. Require explicit user approval for commits including the baseline, pushes, merges, branch deletion, tags, releases, force pushes, history edits, resets, discards and visibility changes. Review every staged file and the full staged diff before any authorized commit. Keep signing materials, secrets, personal data, media and generated output out of Git.

## Safety and verification
Keep all user data local. Avoid logging media names, paths or contents. Never overwrite or delete sources or unrelated outputs. Create unique temporary files exclusively, validate before publishing, handle collisions without replacement and clean up only files owned by the current job. Test failure, cancellation and low space when applicable.

Follow README build and test commands. Verify both x64 configurations, report every warning and error, and attempt startup when practical. Add meaningful regression checks for changed behavior. Use synthetic or authorized media only. Review the complete diff and untracked files. Distinguish executed checks from planned or blocked checks. Never claim exact sizes, lossless output or acceleration without evidence.
