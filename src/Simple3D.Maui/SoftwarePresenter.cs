using System.Diagnostics;
using System.Runtime.InteropServices;
using Simple3D.Core;
using SkiaSharp;

namespace Simple3D.Maui;

// Software presentation for one SceneView: the reusable Core paint target and its Skia bitmap copy,
// edge smoothing, the selection tint and outline, and the adaptive-resolution fallback policy.
internal sealed class SoftwarePresenter
{
    private const int DragPreviewMaximumDimension = 512;
    private readonly SceneView _owner;
    private RenderTarget? _paintTarget;
    private RenderTarget? _paintBitmapTarget;
    private SKBitmap? _paintBitmap;
    private Shape? _bitmapSelection;
    private long _paintVersion;
    private long _bitmapVersion;
    private int _paintSurfaceWidth, _paintSurfaceHeight;
    private int _paintRequestedWidth, _paintRequestedHeight;
    private (long Nodes, long Triangles) _fallbackGeometry;
    private float _fallbackDistance, _fallbackOrthographicHeight, _fallbackFieldOfView;
    private CameraProjection _fallbackProjection;
    private long _lastPaintTimestamp;
    private long _lastFailedProbeTimestamp;
    private long _failedProbeSamples;
    private bool _paintTargetDirty = true;
    private bool[] _selectionIds = [];

    internal SoftwarePresenter(SceneView owner) => _owner = owner;

    internal void InvalidateTarget() => _paintTargetDirty = true;
    // Edge quality changed: recopy the bitmap even when the target is unchanged.
    internal void InvalidateBitmap() => _bitmapVersion = -1;

    // Scene or camera instance replaced: forget the requested size and retry full-resolution probes.
    internal void Reset()
    {
        _paintRequestedWidth = _paintRequestedHeight = 0;
        _lastFailedProbeTimestamp = 0;
    }

    internal void Release()
    {
        ReleasePaintBitmap();
        _paintTarget = null;
        _selectionIds = [];
        _paintTargetDirty = true;
        _paintSurfaceWidth = _paintSurfaceHeight = 0;
        Reset();
        _lastPaintTimestamp = 0;
        _failedProbeSamples = 0;
    }

    // The cached paint target, repainted first when a repaint is pending. Null when nothing was painted yet.
    internal RenderTarget? PickTarget()
    {
        var target = _paintTarget;
        if (target is null) return null;
        return _paintTargetDirty ? CapturePaintTarget(_paintSurfaceWidth, _paintSurfaceHeight) : target;
    }

    internal RenderTarget CapturePaintTarget(int surfaceWidth, int surfaceHeight)
    {
        _paintSurfaceWidth = surfaceWidth;
        _paintSurfaceHeight = surfaceHeight;
        var (width, height) = SceneView.RenderSize(surfaceWidth, surfaceHeight,
            _owner.DragPreview ? Math.Min(DragPreviewMaximumDimension, _owner.MaximumRenderDimension) : _owner.MaximumRenderDimension);
        var requestedWidth = width;
        var requestedHeight = height;
        if (_paintTarget is not null && !_paintTargetDirty &&
            _paintRequestedWidth == width && _paintRequestedHeight == height) return _paintTarget;
        var retryAfterIdle = _paintTargetDirty && _lastPaintTimestamp != 0 &&
            Stopwatch.GetElapsedTime(_lastPaintTimestamp) >= TimeSpan.FromMilliseconds(500);
        var probeCooldown = _paintTarget is not null && _lastFailedProbeTimestamp != 0 &&
            Stopwatch.GetElapsedTime(_lastFailedProbeTimestamp) < TimeSpan.FromSeconds(2) &&
            _paintTarget.RasterSamples >= _failedProbeSamples * .5;
        if (_paintTarget is not null && _paintRequestedWidth == width && _paintRequestedHeight == height &&
            (_paintTarget.Width < width || _paintTarget.Height < height) &&
            _owner.Camera.Projection == _fallbackProjection &&
            _owner.Camera.Distance < _fallbackDistance * 1.25f &&
            _owner.Camera.OrthographicHeight < _fallbackOrthographicHeight * 1.25f &&
            _owner.Camera.FieldOfView < _fallbackFieldOfView * 1.15f &&
            (probeCooldown || EstimatedFullResolutionWork(_paintTarget, width, height) >= DepthRenderer.MaximumRasterSamples * .75) &&
            SceneView.SceneGeometry(_owner.Scene) == _fallbackGeometry && (!retryAfterIdle || probeCooldown))
        {
            width = _paintTarget.Width;
            height = _paintTarget.Height;
        }
        var attemptedRequestedSize = width == requestedWidth && height == requestedHeight;
        var previousTarget = _paintTarget;
        while (true)
        {
            if (_paintTarget is null || _paintTarget.Width != width || _paintTarget.Height != height)
            {
                _paintTarget = new RenderTarget(width, height);
                _paintTargetDirty = true;
            }
            if (!_paintTargetDirty) return _paintTarget;
            try
            {
                _owner.Renderer.RenderInto(_owner.Scene, _owner.Camera, _paintTarget, _owner.BackgroundPixel());
                _paintTargetDirty = false;
                _paintRequestedWidth = requestedWidth;
                _paintRequestedHeight = requestedHeight;
                if (attemptedRequestedSize && (width < requestedWidth || height < requestedHeight))
                {
                    _fallbackDistance = _owner.Camera.Distance;
                    _fallbackOrthographicHeight = _owner.Camera.OrthographicHeight;
                    _fallbackFieldOfView = _owner.Camera.FieldOfView;
                    _fallbackProjection = _owner.Camera.Projection;
                    _fallbackGeometry = SceneView.SceneGeometry(_owner.Scene);
                }
                else if (width == requestedWidth && height == requestedHeight)
                    _lastFailedProbeTimestamp = 0;
                _lastPaintTimestamp = Stopwatch.GetTimestamp();
                _paintVersion++;
                return _paintTarget;
            }
            catch (RasterBudgetExceededException) when (width > 1 || height > 1)
            {
                if (attemptedRequestedSize && width == requestedWidth && height == requestedHeight &&
                    previousTarget is not null &&
                    (previousTarget.Width < requestedWidth || previousTarget.Height < requestedHeight))
                {
                    _lastFailedProbeTimestamp = Stopwatch.GetTimestamp();
                    _failedProbeSamples = previousTarget.RasterSamples;
                }
                width = Math.Max(1, width / 2);
                height = Math.Max(1, height / 2);
            }
        }
    }

    private static double EstimatedFullResolutionWork(RenderTarget target, int requestedWidth, int requestedHeight) =>
        target.RasterSamples * ((double)requestedWidth / target.Width) * ((double)requestedHeight / target.Height);

    internal SKBitmap PaintBitmap(RenderTarget target)
    {
        var selected = _owner.SelectedShape;
        if (_paintBitmap is null || _paintBitmap.Width != target.Width || _paintBitmap.Height != target.Height)
        {
            ReleasePaintBitmap();
            _paintBitmap = new SKBitmap(new SKImageInfo(target.Width, target.Height, SKColorType.Bgra8888, SKAlphaType.Opaque));
        }
        if (!ReferenceEquals(_paintBitmapTarget, target) || _bitmapVersion != _paintVersion ||
            !ReferenceEquals(_bitmapSelection, selected))
        {
            MemoryMarshal.AsBytes(target.Pixels.Span).CopyTo(_paintBitmap.GetPixelSpan());
            if (_owner.IsAntialiasEnabled)
                SmoothDiagonalEdges(target.Pixels.Span, MemoryMarshal.Cast<byte, uint>(_paintBitmap.GetPixelSpan()), target.Width, target.Height);
            if (selected is not null)
            {
                var pixels = MemoryMarshal.Cast<byte, uint>(_paintBitmap.GetPixelSpan());
                var ids = target.VisibleIds;
                var shapes = target.VisibleShapes;
                if (_selectionIds.Length < shapes.Length) _selectionIds = new bool[shapes.Length];
                for (var i = 0; i < shapes.Length; i++) _selectionIds[i] = ReferenceEquals(shapes[i], selected);
                var width = target.Width;
                var height = target.Height;
                for (var y = 0; y < height; y++)
                    for (var x = 0; x < width; x++)
                    {
                        var index = y * width + x;
                        if (index < ids.Length && ids[index] >= 0 && _selectionIds[ids[index]])
                        {
                            if (x < 2 || x + 2 >= width || y < 2 || y + 2 >= height ||
                                ids[index - 2] < 0 || !_selectionIds[ids[index - 2]] ||
                                ids[index + 2] < 0 || !_selectionIds[ids[index + 2]] ||
                                ids[index - 2 * width] < 0 || !_selectionIds[ids[index - 2 * width]] ||
                                ids[index + 2 * width] < 0 || !_selectionIds[ids[index + 2 * width]])
                            {
                                pixels[index] = SelectionPalette.Outline;
                                continue;
                            }
                            var pixel = pixels[index];
                            // A one-third mint tint preserves the underlying light and never changes scene materials.
                            const uint tint = SelectionPalette.Tint;
                            var red = (byte)((Argb.R(pixel) * 2 + Argb.R(tint)) / 3);
                            var green = (byte)((Argb.G(pixel) * 2 + Argb.G(tint)) / 3);
                            var blue = (byte)((Argb.B(pixel) * 2 + Argb.B(tint)) / 3);
                            pixels[index] = Argb.Pack(red, green, blue);
                        }
                    }
            }
            _bitmapSelection = selected;
            _paintBitmap.NotifyPixelsChanged();
            _paintBitmapTarget = target;
            _bitmapVersion = _paintVersion;
        }
        return _paintBitmap;
    }

    internal static void SmoothDiagonalEdges(ReadOnlySpan<uint> source, Span<uint> destination, int width, int height)
    {
        for (var y = 1; y < height - 1; y++)
            for (var x = 1; x < width - 1; x++)
            {
                var index = y * width + x;
                var center = source[index];
                var north = source[index - width];
                var south = source[index + width];
                var west = source[index - 1];
                var east = source[index + 1];
                if ((north == center && south == center) || (west == center && east == center)) continue;
                var c = Luma(center);
                var n = Luma(north);
                var s = Luma(south);
                var w = Luma(west);
                var e = Luma(east);
                var range = Math.Max(c, Math.Max(Math.Max(n, s), Math.Max(w, e))) -
                    Math.Min(c, Math.Min(Math.Min(n, s), Math.Min(w, e)));
                if (range < 24) continue;
                var threshold = Math.Max(24, range / 4);
                var northEdge = Math.Abs(n - c) >= threshold;
                var southEdge = Math.Abs(s - c) >= threshold;
                var westEdge = Math.Abs(w - c) >= threshold;
                var eastEdge = Math.Abs(e - c) >= threshold;
                // Two perpendicular transitions describe a staircase corner, unlike a straight edge or thin line.
                if (northEdge == southEdge || westEdge == eastEdge) continue;
                var a = northEdge ? north : south;
                var b = westEdge ? west : east;
                var redBlue = (((center & 0x00FF00FFu) * 6 + (a & 0x00FF00FFu) + (b & 0x00FF00FFu)) >> 3) & 0x00FF00FFu;
                var green = (((center & 0x0000FF00u) * 6 + (a & 0x0000FF00u) + (b & 0x0000FF00u)) >> 3) & 0x0000FF00u;
                destination[index] = 0xFF000000u | redBlue | green;
            }

        static int Luma(uint pixel) => (int)((((pixel >> 16) & 255) * 54 + ((pixel >> 8) & 255) * 183 + (pixel & 255) * 19) >> 8);
    }

    internal void ReleasePaintBitmap()
    {
        _paintBitmap?.Dispose();
        _paintBitmap = null;
        _paintBitmapTarget = null;
        _bitmapSelection = null;
        _bitmapVersion = 0;
    }
}
