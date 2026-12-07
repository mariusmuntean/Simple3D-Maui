# AGENTS.md

Guidance for coding agents working in this repository. More specific guides: `src/AGENTS.md` (the libraries) and `samples/AGENTS.md` (gallery and Mirror). Contributor docs: `docs/DEVELOPMENT.md` (toolchain, native validation), `docs/PACKAGING.md` (packing, release), `docs/HANDOFF.md` (invariants), `docs/site/architecture.md` (rendering pipeline).

Simple3D is an MIT-licensed .NET 10 library for opaque 3D scenes in MAUI apps on iOS, Android and Mac Catalyst. It ships two NuGet packages, `Simple3D.Core` and `Simple3D.Maui`, plus a gallery app in `samples/`.

## Toolchain

`global.json` pins the SDK **and the workload set**; `.xcode-version` pins Xcode. Every build, even Core-only, needs that workload set installed. When a build fails, run `bash scripts/check-toolchain.sh`: it names the mismatch and the fix. Keep one workload-enabled `dotnet` (usually `~/.dotnet`) first on `PATH`. Change `global.json` and `.xcode-version` together.

## Tests

The test projects are console programs (`OutputType Exe`), not xUnit/NUnit. **`dotnet test` runs nothing; use `dotnet run`.** Each prints `PASS`/`FAIL` lines and `N/N passed`. There is no single-test filter: tests are `(name, action)` entries in each `Program.cs` plus `*Tests.Run()` classes it calls, so comment out the others to isolate one.

```bash
dotnet run --project tests/Simple3D.Core.Tests -c Release -- --tests-only   # skips trailing timing benchmarks
dotnet run --project tests/Simple3D.Maui.Tests -c Release
python3 -m unittest discover -s scripts -p 'test_*.py'                       # script tests
dotnet run --project tests/Simple3D.Maui.Tests -c Release -- --performance  # CPU medians, allocations, pixel hashes
dotnet run --project tests/Simple3D.Gpu.Tests -c Release                    # real GLES pipeline; Linux + Mesa EGL only
```

The test projects compile library and sample sources directly rather than only referencing packages; see `src/AGENTS.md` and `samples/AGENTS.md` for what that means when adding files. `tests/Shared/RegressionScenes.cs` keeps retired gallery scenes for renderer and allocation coverage; `tests/Shared/NativeGpuValidation.cs` is shared by the GLES tests and the on-device probes. `tests/Fixtures/*.jsonl.gz` are recorded pose/face landmarks replayed by the Mirror tests.

Portable tests and native builds are validated separately. Stop simulators, emulators and apps you started.

## Docs and releases

- Every change to library capabilities updates its `docs/site/*.md` page, the README capability table and `CHANGELOG.md` in the same commit. Regenerate doc images with `scripts/render-doc-images.py` (stills come from `dotnet run --project tests/Simple3D.Core.Tests -c Release -- --render-images --all <dir>`).
- The docs site is DocFX, published to `gh-pages`; that branch is generated output, not a development branch.
- Local builds are versioned `0.3.0-dev` (`Directory.Build.props`); release tags supply the real version.
- Release: commit a `## X.Y.Z · YYYY-MM-DD` changelog heading, then push tag `vX.Y.Z`. `release.yml` tests, packs, publishes to NuGet via trusted publishing (needs approval of the `release` environment), creates the GitHub Release and publishes the docs.
- `MauiMinimumVersion` in `Directory.Build.props` is the oldest MAUI the library supports, not the workload's version. CI builds `tests/PackageConsumer` against both.
