using System.Diagnostics;
using Simple3D.Core;
namespace Simple3D.Maui;

internal static class GpuTextureData
{
    private static readonly Texture2D White = new(1, 1, new[] { 0xFFFFFFFFu });
    /// <summary>The item's texture, or a 1x1 white texture so every draw samples one.</summary>
    internal static Texture2D TextureOf(GpuItem item) => item.Shape.Material.Texture ?? White;
    /// <summary>Texture pixels (0xAARRGGBB) as opaque RGBA8 bytes for native upload.</summary>
    internal static byte[] Rgba8(Texture2D texture)
    {
        var pixels = texture.PixelSpan;
        var bytes = new byte[pixels.Length * 4];
        for (var i = 0; i < pixels.Length; i++)
        {
            var c = pixels[i];
            bytes[i * 4] = Argb.R(c); bytes[i * 4 + 1] = Argb.G(c); bytes[i * 4 + 2] = Argb.B(c); bytes[i * 4 + 3] = 255;
        }
        return bytes;
    }
}

// Native mesh/texture residency shared by both backends: bounded to the current scene (GpuScene
// enforces the 256 MiB budget) and pruned without per-frame allocation. Backends supply only
// native creation/deletion.
internal sealed class GpuResources<TMesh, TTexture>(Action<TMesh> deleteMesh, Action<TTexture> deleteTexture)
{
    private readonly HashSet<GpuGeometry> _usedMeshes = new();
    private readonly HashSet<Texture2D> _usedTextures = new();
    private readonly List<GpuGeometry> _staleMeshes = new();
    private readonly List<Texture2D> _staleTextures = new();
    internal Dictionary<GpuGeometry, TMesh> Meshes { get; } = new();
    internal Dictionary<Texture2D, TTexture> Textures { get; } = new();

    /// <summary>Frees resources the frame no longer uses, before anything new is uploaded.</summary>
    internal void Prepare(GpuFrame frame)
    {
        _usedMeshes.Clear(); _usedTextures.Clear();
        foreach (var item in frame.Geometry.Items)
        {
            _usedMeshes.Add(item.Geometry);
            _usedTextures.Add(GpuTextureData.TextureOf(item));
        }
        PruneUnused();
    }

    internal void Clear() { _usedMeshes.Clear(); _usedTextures.Clear(); PruneUnused(); }

    private void PruneUnused()
    {
        Prune(Meshes, _usedMeshes, _staleMeshes, deleteMesh);
        Prune(Textures, _usedTextures, _staleTextures, deleteTexture);
    }

    private static void Prune<TKey, TValue>(Dictionary<TKey, TValue> cache, HashSet<TKey> used, List<TKey> stale, Action<TValue> delete) where TKey : notnull
    {
        stale.Clear();
        foreach (var key in cache.Keys) if (!used.Contains(key)) stale.Add(key);
        foreach (var key in stale) { delete(cache[key]); cache.Remove(key); }
    }
}

/// <summary>Resource uploads of the last frame, as counted by <see cref="GpuUploadCounters"/>.</summary>
internal readonly record struct GpuUploadCounts(int Geometry, int Textures, int Palettes, int PaletteBytes,
    int Deltas, long DeltaBytes, int Morphs, int MorphBytes);

// Per-frame upload counters for the native GPU probes and tests. The counting calls compile away
// unless a probe or test symbol is defined, so release frames never pay for them.
internal sealed class GpuUploadCounters
{
    private GpuUploadCounts _counts;
    internal GpuUploadCounts Snapshot() => _counts;
    [Conditional("DEBUG"), Conditional("NATIVE_RENDER_PROBE"), Conditional("SIMPLE3D_GLES_TESTS")]
    internal void Reset() => _counts = default;
    [Conditional("DEBUG"), Conditional("NATIVE_RENDER_PROBE"), Conditional("SIMPLE3D_GLES_TESTS")]
    internal void CountGeometry() => _counts = _counts with { Geometry = _counts.Geometry + 1 };
    [Conditional("DEBUG"), Conditional("NATIVE_RENDER_PROBE"), Conditional("SIMPLE3D_GLES_TESTS")]
    internal void CountTexture() => _counts = _counts with { Textures = _counts.Textures + 1 };
    [Conditional("DEBUG"), Conditional("NATIVE_RENDER_PROBE"), Conditional("SIMPLE3D_GLES_TESTS")]
    internal void CountPalette(int bytes) => _counts = _counts with { Palettes = _counts.Palettes + 1, PaletteBytes = _counts.PaletteBytes + bytes };
    [Conditional("DEBUG"), Conditional("NATIVE_RENDER_PROBE"), Conditional("SIMPLE3D_GLES_TESTS")]
    internal void CountDeltas(long bytes) => _counts = _counts with { Deltas = _counts.Deltas + 1, DeltaBytes = _counts.DeltaBytes + bytes };
    [Conditional("DEBUG"), Conditional("NATIVE_RENDER_PROBE"), Conditional("SIMPLE3D_GLES_TESTS")]
    internal void CountMorph() => _counts = _counts with { Morphs = _counts.Morphs + 1, MorphBytes = _counts.MorphBytes + GpuMorphs.UniformBytes };
}
