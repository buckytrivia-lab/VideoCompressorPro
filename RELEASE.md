# Microsoft Store package 1.0.0.0

Build the solution and run both test configurations as described in README. From the repository root in a Visual Studio Developer PowerShell with the x64 MSBuild toolset, run the following after restore.

```powershell
MSBuild.exe 'Video Compressor Pro/Video Compressor Pro.csproj' -p:Configuration=Release -p:Platform=x64 -p:AppxSymbolPackageEnabled=false -p:GenerateAppxPackageOnBuild=true -p:AppxPackageSigningEnabled=false -p:AppxBundle=Never -p:UapAppxPackageBuildMode=StoreUpload -p:AppxPackageDir="$PWD\artifacts\Store/" -t:Rebuild -v:minimal
```

## Initial submission

Upload only `artifacts/Store/Video Compressor Pro_1.0.0.0_x64.msixupload` for product `9NP2WH41VS3H`. The older ReleaseCandidate directory contains the development identity. The upload is unsigned for Store processing. The package includes .NET and depends on Microsoft.WindowsAppRuntime.2 x64 2.7.2.0 or later.

The Release regression run passed 24 of 24 tests. MakeAppx unpacked the single x64 MSIX from the upload. The manifest matched the reserved identity in STORE.md, version 1.0.0.0, display name Video Compressor Pro and only the runFullTrust capability. MakePri confirmed the resource map name. SHA-256 block verification passed for all 246 files.

The full local Windows App Certification Kit run on the extracted Store payload returned overall PASS. All required tests passed. Of 24 checks, 23 passed and the optional Blocked executables check flagged process-launch references in the app host and runtime. Review the Partner Center report separately. The temporary development registration was removed.

## Earlier release candidate checks

- Both configurations passed 24 tests each, including silent and AAC input, native decoding, collisions, cancellation, corrupt media and recovery. HEVC discovery succeeded but validation selected H.264. Physical encoder use remains unverified.
- Release synthetic reduction from 810,414 bytes toward 486,248 produced 213,556 bytes in 624 ms with acceleration preferred and 589,727 bytes in 1,471 ms with acceleration disabled and one retry. These samples demonstrate size variability. See ARCHITECTURE for measurement limits.
- A separate Release harness restored theme, output folder, defaults, custom preset, history preference and history across processes. A mixed queue left one skipped file queued. Clearing the queue preserved the completed output and both original hashes.
- MakeAppx extracted both packages. The manifests and block maps matched. The unpacked upload payload started and responded under a temporary local development identity to avoid replacing the existing Debug registration.

- The fresh Windows App Certification Kit run on the isolated registration reported overall PASS with 22 passes and two optional failures. App resources flagged the temporary identity. MakePri confirmed the original resource map matches the development manifest. Blocked executables flagged launch API and command references in the app host and runtime binaries. Review both on the final associated package. The temporary registration was removed and the existing Debug registration remained healthy. This is a local check only.

## Before submission

- Confirm the upload is attached to product 9NP2WH41VS3H and review Partner Center validation results.
- Publish the reviewed PRIVACY.md policy with verified contact details and date. Complete STORE.md with approved screenshots, support URL, audience, age rating, capability justification and distribution declarations. Review applicable codec distribution terms.
- On a clean x64 test system verify trusted installation, dependency resolution, upgrade with settings retained and uninstall. Use a signed test package or private Store flight.
- Check keyboard navigation, screen reader labels, resizing, display scaling, Light, Dark, System and high contrast. Review real portrait footage, audio sync, long queues, low disk, unsupported inputs, cancellation and recovery. Confirm the saved settings on an installed build.
- Obtain separate authorization before submission.
