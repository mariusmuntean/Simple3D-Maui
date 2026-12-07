# AGENTS.md: libraries

## Simple3D.Core

- No MAUI or SkiaSharp dependency, ever. Core must render and pick in a plain console app; native graphics types belong in Maui (`GpuScene` prepares data only).
- Shapes and meshes are immutable; animation replaces shapes with `Scene.Replace`. Keep logical child order stable across replacements, or selection is lost.
- Picking reads the per-pixel shape-ID buffer written by `DepthRenderer`; don't add a second geometry pass.
- Frames from `Render` stay valid after later renders. `RenderInto` reuses its target, and a failed `RenderInto` must invalidate picking. Renderer instances are not thread-safe.
- Keep work within the frame limits (2,048 px, 100k node visits, 1M triangles, 16M raster samples).
- `SceneRenderer` is a legacy API kept for compatibility; build new features on `DepthRenderer`.
- Opaque geometry only: transparency, PBR and shadows are out of scope.

## Simple3D.Maui

- `RenderingMode.Hardware` reports failure and never falls back silently. `Auto` falls back to software only on permanent failure; a transient one (backgrounded iOS submission, lost EGL context) keeps hardware.
- Labels are a SkiaSharp overlay drawn after geometry and must stay in sync with the GPU frame.
- `CaptureFrame` returns an owned software snapshot on every backend.
- Release native resources and subscriptions on handler disconnect.

## Tests compile these sources directly

- `tests/Simple3D.Maui.Tests` targets plain `net10.0` and includes `Simple3D.Maui/*.cs` and `Rendering/*.cs` by path, without `Platforms/`. New files there are picked up automatically and must compile without platform APIs.
- `tests/Simple3D.Gpu.Tests` includes `Rendering/GpuFrame.cs`, `Rendering/GpuResources.cs` and `Platforms/Android/Gles*.cs` and runs them on desktop EGL (`SIMPLE3D_GLES_TESTS`). Keep Android-only APIs in those files behind the existing guards.

## Probes

Probe counters and fault hooks compile only in Debug or with `-p:EnableNativeRenderProbe=true`. Never ship a Release build with that property. Before merging GPU changes, run the native probes on all three platforms; they must print `NATIVE_GPU_PROBE_PASS` and `NATIVE_GPU_VIEW_PROBE_PASS`, and an unavailable GPU counts as failure.
