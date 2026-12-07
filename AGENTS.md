# AGENTS.md

Simple3D: an MIT-licensed .NET 10 library for opaque 3D scenes in MAUI apps (iOS, Android, Mac Catalyst), shipped as the `Simple3D.Core` and `Simple3D.Maui` NuGet packages, with a gallery app in `samples/`. Folder-specific guides: `src/AGENTS.md`, `samples/AGENTS.md`. Background: `docs/DEVELOPMENT.md`, `docs/PACKAGING.md`, `docs/site/architecture.md`.

## Toolchain

`global.json` pins the SDK and the workload set; `.xcode-version` pins Xcode. Every build, even Core-only, needs that workload set. When a build fails, run `bash scripts/check-toolchain.sh` first: it names the mismatch and the fix. Keep one workload-enabled `dotnet` (usually `~/.dotnet`) first on `PATH`. Change `global.json` and `.xcode-version` together.

## Tests

Test projects are console programs, not xUnit/NUnit/MSTest. `dotnet test` runs nothing and still reports success; use `dotnet run`. Each runner prints `PASS`/`FAIL` lines and `N/N passed`. There is no filter: to isolate a test, comment out the others in that runner's `Program.cs`. Add tests in the same style (named lambdas or a `*Tests.Run()` class), not with a test framework.

```bash
dotnet run --project tests/Simple3D.Core.Tests -c Release -- --tests-only   # without trailing timing benchmarks
dotnet run --project tests/Simple3D.Maui.Tests -c Release
python3 -m unittest discover -s scripts -p 'test_*.py'
dotnet run --project tests/Simple3D.Gpu.Tests -c Release                    # Linux + Mesa EGL only
```

Which checks a change needs:
- Core, samples, scripts: the commands above.
- Maui rendering or platform code: also build the gallery for Android, iOS simulator and Mac Catalyst and run the native probes (`samples/AGENTS.md`).
- Performance work: compare `dotnet run --project tests/Simple3D.Maui.Tests -c Release -- --performance` before and after. CPU timings are not displayed FPS.

Stop simulators, emulators and apps you started.

## Code conventions

- Library projects set `Nullable`, `TreatWarningsAsErrors` and `GenerateDocumentationFile`: a public member without an XML doc comment breaks the build.
- File-scoped namespaces; match the compact style of the surrounding code rather than reformatting.

## Workflow

- Branch from `main` and open a PR; CI runs on PRs to `main`. `gh-pages` is generated docs output, never a development branch.
- A change to library capabilities updates its `docs/site/*.md` page, the README capability table and `CHANGELOG.md` in the same commit.
- Local builds are versioned `0.3.0-dev`. Releases come from a `CHANGELOG.md` heading plus a `vX.Y.Z` tag; see `docs/PACKAGING.md#release`.
- `MauiMinimumVersion` (`Directory.Build.props`) is the oldest MAUI the library supports, not the workload's MAUI.
