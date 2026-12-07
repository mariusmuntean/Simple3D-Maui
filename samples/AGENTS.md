# AGENTS.md — samples

Applies to `samples/`. See the root `AGENTS.md` for toolchain and tests, and `docs/DEVELOPMENT.md` for full native and Mirror validation.

## Layout

- `Simple3D.Shared` is plain portable code: the five gallery scene factories (Equipment, Telemetry, Surface, RobotArm, GantryCrane), one file per scene with its animation, and the Mirror logic under `Mirror/` (pose tracking, retargeting onto VRM humanoids, per-character face tables in `MirrorModels`/`MirrorFace`).
- `Simple3D.Demo` is the MAUI gallery app (`dev.simple3d.gallery`): gallery and viewer pages, renderer switching, native camera and pose sources under `Mirror/Apple` (Apple Vision) and `Mirror/Android` (ML Kit), and the probe pages.

## Shared code is tested headlessly

All three test projects compile `Simple3D.Shared/**`, and `Simple3D.Maui.Tests` also compiles several Demo files (`GalleryPage`, `SceneViewer`, `SceneCatalog`, `Renderer`, `Controls`). Code in those places must build for plain `net10.0`; keep platform-specific code in `Simple3D.Demo/Platforms` or `Mirror/Apple`/`Mirror/Android`. When retiring a gallery scene, move it to `tests/Shared/RegressionScenes.cs` rather than deleting its coverage.

## Building and probing the app

Build one target at a time:

```bash
dotnet build samples/Simple3D.Demo -f net10.0-android -c Debug -p:EmbedAssembliesIntoApk=true
dotnet build samples/Simple3D.Demo -f net10.0-ios -r iossimulator-arm64 -c Debug
dotnet build samples/Simple3D.Demo -f net10.0-maccatalyst -r maccatalyst-arm64 -c Debug
bash scripts/ios-simulator-smoke.sh --render-probe        # or --gpu-probe
bash scripts/android-emulator-smoke.sh --gpu-probe
DOTNET_COMMAND="$HOME/.dotnet/dotnet" bash scripts/mac-release-smoke.sh
```

The app switches into probe and test modes from `SIMPLE3D_*` environment variables, or the matching lowercase intent extras on Android (`SIMPLE3D_GPU_PROBE`, `SIMPLE3D_GPU_VIEW_PROBE`, `SIMPLE3D_RENDER_PROBE`, `SIMPLE3D_LABEL_SYNC_PROBE`, `SIMPLE3D_POSE_PROBE`, `SIMPLE3D_GALLERY_SCENE`, `SIMPLE3D_MIRROR_VIDEO`, `SIMPLE3D_MIRROR_LANDMARKS`, …). Probe code exists only in Debug or with `-p:EnableNativeRenderProbe=true`.

Known build traps:
- After a targeted terminal build, `dotnet restore samples/Simple3D.Demo` before building all platforms in an IDE.
- Edits to `Platforms/*/Info.plist` can be skipped incrementally: delete `obj/<Config>/<tfm>/<rid>/AppManifest.plist` and rebuild. A missing `NSCameraUsageDescription` surfaces as `PermissionException` when Mirror starts.
- A launch abort in `load_aot_module` means stale AOT output: delete that target's `bin`/`obj` and rebuild.
- Android Debug needs `-p:EmbedAssembliesIntoApk=true` for `adb install`, and emulators need `-memory 4096` for Mirror.

## Mirror

Mirror has no camera requirement for testing: `tests/Fixtures` landmark recordings replay through tracking and retargeting in the Core tests, and `scripts/pose-probe.sh` / `scripts/mirror-video-check.sh` drive the app from a video clip. The iOS simulator cannot run Apple's body-pose model, so use recorded landmarks there. Stock test clips (Mixkit) must never be committed.

Bundled characters (`Resources/Raw/*.vrm`) are CC0. Each needs a face table; tune it with `--face-report`, `--render-rest` and `--render-faces` in `Simple3D.Maui.Tests`. Picker thumbnails in `Resources/Raw/mirror/` are 168×168 `--render-rest` close-ups; regenerate them when a character changes. The README's `mirror.gif` comes from `--render-showcase` plus `scripts/mirror-showcase.py`.
