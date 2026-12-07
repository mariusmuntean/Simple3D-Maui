# AGENTS.md — libraries

Applies to `src/Simple3D.Core` and `src/Simple3D.Maui`. See the root `AGENTS.md` for toolchain, tests and releases; `docs/site/architecture.md` and `docs/site/hardware-rendering.md` for the full pipeline.

## Simple3D.Core

Portable, depends only on .NET 10 / `System.Numerics`. **Never add a MAUI or SkiaSharp dependency here**; Core must render and pick in a plain console app.

- `Shape` and `Mesh` trees are immutable. Transforms return copies with absolute values; animation replaces shapes with `Scene.Replace` (on the UI thread when hosted in `SceneView`). Keep logical child order stable across replacements so selection carries over.
- `DepthRenderer` is the software rasterizer. Each pixel stores color and the winning leaf-shape ID; picking reads that ID buffer and never re-tests geometry, so hidden triangles can't win a tap.
- `Render` returns owned frames that stay valid after later renders. `RenderInto` reuses a `RenderTarget`'s arrays; a failed `RenderInto` invalidates picking. A renderer instance is not thread-safe.
- Work is bounded: 2,048 px max dimension, 100k node visits, 1M triangles, 16M raster samples per frame. Keep new features within these budgets.
- `GpuScene` prepares geometry for native GPUs (vertex layout, skinning data, morph-target packing) without any native types; device ownership belongs in Maui.
- `GltfReader`/`Skeleton` handle rigged glTF/VRM; `ObjReader` imports OBJ geometry.
- `SceneRenderer` is a legacy projected-triangle API kept for compatibility; new work goes through `DepthRenderer`.
- Scope: opaque geometry only. No transparency, PBR or shadows.

## Simple3D.Maui

- `SceneView` is a `ContentView`, split into `SceneView.cs` (software path, gestures, selection, label layout) and `SceneView.Hardware.cs` (backend selection and GPU surface).
- `RenderingMode.Auto` tries Metal (Apple) or OpenGL ES 3 (Android) and falls back to software with a diagnostic; `Hardware` reports failure (`RenderingFailed`) and never silently falls back. A transient failure must keep hardware; a permanent one in Auto falls back.
- `Rendering/` holds the shared `GpuSurface` view/handler, `GpuFrame` and the `GpuResources` cache. `Platforms/Apple` (Metal) and `Platforms/Android` (GLES) hold the renderers and shaders.
- Labels are always a SkiaSharp overlay drawn after geometry, without depth testing, and must stay in sync with the GPU frame.
- `CaptureFrame` always returns an owned software snapshot, whatever the backend.
- `FrameClock` drives animation at the display's refresh rate.
- On handler disconnect, release subscriptions and native resources.

## How tests compile this code

- `Simple3D.Maui.Tests` targets plain `net10.0` and compiles `Simple3D.Maui/*.cs` and `Rendering/*.cs` via `<Compile Include>`, without the `Platforms/` folders. Any new top-level or `Rendering/` file is picked up automatically and **must compile without platform APIs**.
- `Simple3D.Gpu.Tests` links `Rendering/GpuFrame.cs`, `Rendering/GpuResources.cs` and the Android `Gles*.cs` files directly (`SIMPLE3D_GLES_TESTS`) and runs them on desktop Mesa EGL. Keep those files free of Android-only APIs outside the existing guards.
- Probe counters and fault hooks compile only in Debug or with `-p:EnableNativeRenderProbe=true` (which also exposes internals to `Simple3D.Demo`). Never ship a Release build with that property.

## Before merging GPU changes

Run the native probes on all three targets (`samples/AGENTS.md` lists the scripts) and require their completion markers `NATIVE_GPU_PROBE_PASS` and `NATIVE_GPU_VIEW_PROBE_PASS`; GPU unavailability is a failure, not a skip. CPU timings never stand in for displayed FPS.
