# AGENTS.md: samples

`Simple3D.Shared` holds the gallery scene factories and the Mirror tracking/retargeting logic. `Simple3D.Demo` is the MAUI gallery app.

## Portability

Every test project compiles `Simple3D.Shared/**`, and `tests/Simple3D.Maui.Tests` also compiles several `Simple3D.Demo` files (see its csproj). Those files must build for plain `net10.0`; platform code goes in `Simple3D.Demo/Platforms` or `Mirror/Apple` / `Mirror/Android`. When retiring a gallery scene, move it to `tests/Shared/RegressionScenes.cs` to keep its coverage.

## Building and probing

Build one platform at a time:

```bash
dotnet build samples/Simple3D.Demo -f net10.0-android -c Debug -p:EmbedAssembliesIntoApk=true
dotnet build samples/Simple3D.Demo -f net10.0-ios -r iossimulator-arm64 -c Debug
dotnet build samples/Simple3D.Demo -f net10.0-maccatalyst -r maccatalyst-arm64 -c Debug
bash scripts/ios-simulator-smoke.sh --gpu-probe            # or --render-probe
bash scripts/android-emulator-smoke.sh --gpu-probe
DOTNET_COMMAND="$HOME/.dotnet/dotnet" bash scripts/mac-release-smoke.sh
```

Probe and test modes are switched by `SIMPLE3D_*` environment variables (lowercase intent extras on Android) and exist only in Debug or with `-p:EnableNativeRenderProbe=true`.

## Known traps

- After a targeted terminal build, run `dotnet restore samples/Simple3D.Demo` before building all platforms in an IDE.
- Edits to `Platforms/*/Info.plist` can be skipped by incremental builds: delete `obj/<Config>/<tfm>/<rid>/AppManifest.plist`. A missing `NSCameraUsageDescription` shows up as `PermissionException` when Mirror starts.
- A launch abort in `load_aot_module` means stale AOT output: delete that target's `bin` and `obj`.
- `adb install` of a Debug APK needs `-p:EmbedAssembliesIntoApk=true`. Start emulators with `-memory 4096` for Mirror.
- An iOS simulator launch failing with `HE0042`: restart that simulator and retry.

## Mirror

- The iOS simulator cannot run Apple's body-pose model; test there with recorded landmarks (`scripts/mirror-video-check.sh`). Full procedures: `docs/DEVELOPMENT.md#mirror-camera-pose-validation`.
- Never commit stock test clips (Mixkit license). Only extracted landmarks go in `tests/Fixtures`.
- When a bundled character changes, update its face table and regenerate its picker thumbnail in `Resources/Raw/mirror/`.
