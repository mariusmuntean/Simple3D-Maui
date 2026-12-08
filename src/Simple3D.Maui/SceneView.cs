using System.Diagnostics;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Graphics;
using Simple3D.Core;
using SkiaSharp;
using SkiaSharp.Views.Maui;
using SkiaSharp.Views.Maui.Controls;
#if MACCATALYST
using UIKit;
#endif

namespace Simple3D.Maui;

/// <summary>A touch-enabled surface with selectable software and native GPU rendering for small opaque scenes. Mutate its scene and camera on the UI thread.</summary>
public sealed partial class SceneView : ContentView
{
    private DepthRenderer _renderer = new();
    private RenderFrame? _frame;
    private readonly SoftwarePresenter _presenter;
    private readonly LabelLayout _labels = new();
    private bool _dirty = true;
    private bool _subscriptionsActive;
    /// <summary>The scene displayed by this view.</summary>
    public static readonly BindableProperty SceneProperty = BindableProperty.Create(nameof(Scene), typeof(Scene), typeof(SceneView),
        defaultValueCreator: _ => new Scene(), propertyChanged: (bindable, oldValue, newValue) =>
            ((SceneView)bindable).ReplaceScene((Scene?)oldValue, (Scene?)newValue));
    /// <summary>The camera used by this view.</summary>
    public static readonly BindableProperty CameraProperty = BindableProperty.Create(nameof(Camera), typeof(Camera), typeof(SceneView),
        defaultValueCreator: _ => new Camera(), propertyChanged: (bindable, oldValue, newValue) =>
            ((SceneView)bindable).ReplaceCamera((Camera?)oldValue, (Camera?)newValue));
    /// <summary>The opaque clear color, expressed as a MAUI color.</summary>
    public static readonly BindableProperty SceneBackgroundColorProperty = BindableProperty.Create(nameof(SceneBackgroundColor), typeof(Color), typeof(SceneView),
        Color.FromArgb("#F4F6FA"), validateValue: (_, value) => value is Color { Alpha: >= 1 },
        propertyChanged: (bindable, _, _) => ((SceneView)bindable).Refresh());
    /// <summary>Whether the view installs orbit, zoom and picking gestures. Application gestures are preserved.</summary>
    public static readonly BindableProperty IsInteractiveProperty = BindableProperty.Create(nameof(IsInteractive), typeof(bool), typeof(SceneView),
        true, propertyChanged: (bindable, _, _) => ((SceneView)bindable).UpdateInteraction());
    /// <summary>Whether software painting softens high-contrast diagonal pixel steps.</summary>
    public static readonly BindableProperty IsAntialiasEnabledProperty = BindableProperty.Create(nameof(IsAntialiasEnabled), typeof(bool), typeof(SceneView),
        true, propertyChanged: (bindable, _, _) =>
        {
            var view = (SceneView)bindable;
            view._presenter.InvalidateBitmap();
            view.InvalidateSurface();
        });
    /// <summary>Maximum physical width or height used for native painting.</summary>
    public static readonly BindableProperty MaximumRenderDimensionProperty = BindableProperty.Create(nameof(MaximumRenderDimension), typeof(int), typeof(SceneView),
        DepthRenderer.MaximumDimension, validateValue: (_, value) => value is int size && size >= 1 && size <= DepthRenderer.MaximumDimension,
        propertyChanged: (bindable, _, _) => ((SceneView)bindable).Refresh());

    private bool _panActive;
    private bool _pinchActive;
    private double _lastPanX, _lastPanY;
    private double _lastMacPinchScale = 1;
    private readonly List<IGestureRecognizer> _interactionGestures = new();
#if MACCATALYST
    private UIView? _macGestureView;
    private UIPanGestureRecognizer? _macPanRecognizer;
    private UIPinchGestureRecognizer? _macPinchRecognizer;
#endif

    /// <summary>Raised when the user taps a visible shape or the background.</summary>
    public event EventHandler<Shape?>? SelectionChanged;
    /// <summary>The last shape selected by a tap, or null for the background.</summary>
    public Shape? SelectedShape { get; private set; }

    /// <summary>Creates a view and installs orbit, pinch and picking gestures.</summary>
    public SceneView()
    {
        _presenter = new SoftwarePresenter(this);
        InitializeSurfaces();
        SetSubscriptions(true);
#if !MACCATALYST
        var pan = new PanGestureRecognizer();
        pan.PanUpdated += (_, args) => ApplyPan(args.StatusType, args.TotalX, args.TotalY);
        _interactionGestures.Add(pan);
        var pinch = new PinchGestureRecognizer();
        pinch.PinchUpdated += (_, args) =>
        {
            _pinchActive = args.Status is GestureStatus.Started or GestureStatus.Running;
            if (args.Status == GestureStatus.Running) Zoom((float)args.Scale);
            else if (!_pinchActive) Refresh();
        };
        _interactionGestures.Add(pinch);
#endif
        var tap = new TapGestureRecognizer();
        tap.Tapped += (_, args) =>
        {
            var point = args.GetPosition(this);
            if (point is null) return;
            SelectAt(point.Value.X, point.Value.Y, Width, Height);
        };
        _interactionGestures.Add(tap);
        UpdateInteraction();
    }

    /// <summary>Scene instance. Changes to this scene invalidate the cached frame.</summary>
    public Scene Scene
    {
        get => (Scene)GetValue(SceneProperty);
        set => SetValue(SceneProperty, value ?? throw new ArgumentNullException(nameof(value)));
    }
    /// <summary>Camera instance. Changes to this camera invalidate the cached frame.</summary>
    public Camera Camera
    {
        get => (Camera)GetValue(CameraProperty);
        set => SetValue(CameraProperty, value ?? throw new ArgumentNullException(nameof(value)));
    }
    /// <summary>Opaque MAUI color behind the scene.</summary>
    public Color SceneBackgroundColor
    {
        get => (Color)GetValue(SceneBackgroundColorProperty);
        set
        {
            ArgumentNullException.ThrowIfNull(value);
            if (value.Alpha < 1) throw new ArgumentException("Scene background must be opaque.", nameof(value));
            SetValue(SceneBackgroundColorProperty, value);
        }
    }
    /// <summary>Enable orbit, zoom and tap selection. Set false for a display only scene. Application gestures are preserved.</summary>
    public bool IsInteractive
    {
        get => (bool)GetValue(IsInteractiveProperty);
        set => SetValue(IsInteractiveProperty, value);
    }
    /// <summary>Soften diagonal edges during software painting. GPU rendering, Core captures and picking remain unchanged.</summary>
    public bool IsAntialiasEnabled
    {
        get => (bool)GetValue(IsAntialiasEnabledProperty);
        set => SetValue(IsAntialiasEnabledProperty, value);
    }
    /// <summary>Maximum physical render dimension for native paints. Lower values reduce per-frame work during animation.</summary>
    public int MaximumRenderDimension
    {
        get => (int)GetValue(MaximumRenderDimensionProperty);
        set => SetValue(MaximumRenderDimensionProperty, value);
    }

    /// <summary>Orbit the camera by radians.</summary>
    public void Orbit(float yawDelta, float pitchDelta) => Camera.Orbit(yawDelta, pitchDelta);
    /// <summary>Zoom by an incremental factor.</summary>
    public void Zoom(float factor) => Camera.Zoom(factor);
    internal void ApplyPan(GestureStatus status, double totalX, double totalY)
    {
        if (!IsInteractive) return;
        if (status == GestureStatus.Started)
        {
            _lastPanX = _lastPanY = 0;
            _panActive = true;
            return;
        }
        if (status == GestureStatus.Running)
        {
            if (!_panActive || !double.IsFinite(totalX) || !double.IsFinite(totalY)) return;
            Orbit((float)((totalX - _lastPanX) * .012), (float)(-(totalY - _lastPanY) * .012));
            _lastPanX = totalX;
            _lastPanY = totalY;
            return;
        }
        _panActive = false;
        Refresh();
    }

    internal void ApplyMacPan(GestureStatus status, double totalX, double totalY)
    {
        if (status == GestureStatus.Started)
        {
            ApplyPan(status, 0, 0);
            ApplyPan(GestureStatus.Running, totalX, totalY);
        }
        else if (status == GestureStatus.Completed)
        {
            ApplyPan(GestureStatus.Running, totalX, totalY);
            ApplyPan(status, totalX, totalY);
        }
        else ApplyPan(status, totalX, totalY);
    }

    internal void ApplyMacPinch(GestureStatus status, double scale)
    {
        if (!IsInteractive) return;
        if (status == GestureStatus.Started) { _lastMacPinchScale = 1; _pinchActive = true; return; }
        if (status != GestureStatus.Running)
        {
            _lastMacPinchScale = 1;
            _pinchActive = false;
            Refresh();
            return;
        }
        _pinchActive = true;
        if (!double.IsFinite(scale) || scale <= 0) return;
        Zoom((float)(scale / _lastMacPinchScale));
        _lastMacPinchScale = scale;
    }
    /// <summary>Restore the default camera for this view.</summary>
    public void ResetCamera() => Camera = new Camera();
    /// <summary>Invalidate the frame after external changes that do not raise scene or camera notifications.</summary>
    public void Refresh()
    {
        _dirty = true;
        _presenter.InvalidateTarget();
        InvalidateSurface();
    }

    /// <summary>Render or retrieve an owned frame of the requested physical pixel dimensions.</summary>
    public RenderFrame CaptureFrame(int width, int height)
    {
        if (_dirty || _frame is null || _frame.Width != width || _frame.Height != height)
        {
            _frame = _renderer.Render(Scene, Camera, width, height, BackgroundPixel());
            _dirty = false;
        }
        return _frame;
    }

    /// <summary>Select a visible shape at layout coordinates, or clear selection on the background.</summary>
    public Shape? SelectAt(double x, double y, double viewWidth, double viewHeight)
        => ChangeSelection(PickAt(x, y, viewWidth, viewHeight));

    /// <summary>Clear selection and its highlight. Raises SelectionChanged only when a shape was selected.</summary>
    public void ClearSelection() => ChangeSelection(null);

    private Shape? ChangeSelection(Shape? selected)
    {
        if (ReferenceEquals(selected, SelectedShape)) return selected;
        SelectedShape = selected;
        InvalidateSurface();
        SelectionChanged?.Invoke(this, SelectedShape);
        return SelectedShape;
    }

    /// <summary>Pick at view coordinates measured from the top left. Uses the native paint target when available, otherwise the last owned frame.</summary>
    public Shape? PickAt(double x, double y, double viewWidth, double viewHeight)
    {
        if (!double.IsFinite(x) || !double.IsFinite(y) ||
            !double.IsFinite(viewWidth) || !double.IsFinite(viewHeight) || viewWidth <= 0 || viewHeight <= 0 || x < 0 || y < 0 || x >= viewWidth || y >= viewHeight) return null;
        if (ActiveRenderingBackend == RenderingBackend.Hardware)
        {
            // Geometric picking is CPU-only: a failure here is a scene problem, not a device failure.
            var size = PickSize(viewWidth, viewHeight);
            return PickHardware(x / viewWidth * size.Width, y / viewHeight * size.Height, size.Width, size.Height);
        }
        if (RenderingMode == RenderingMode.Hardware && Handler is not null) return null;
        if (_presenter.PickTarget() is { } target)
            return target.Pick((int)(x * target.Width / viewWidth), (int)(y * target.Height / viewHeight));
        if (_frame is null) return null;
        if (_dirty) CaptureFrame(_frame.Width, _frame.Height);
        return _frame.Pick((int)(x * _frame.Width / viewWidth), (int)(y * _frame.Height / viewHeight));
    }

    private static (int Width, int Height) PickSize(double width, double height)
    {
        var scale = 1024 / Math.Max(width, height);
        return (Math.Max(1, (int)Math.Round(width * scale)), Math.Max(1, (int)Math.Round(height * scale)));
    }

    internal uint BackgroundPixel()
    {
        var c = SceneBackgroundColor;
        return Argb.Pack((byte)Math.Round(c.Red * 255), (byte)Math.Round(c.Green * 255), (byte)Math.Round(c.Blue * 255));
    }

    // SoftwarePresenter reads these per paint; they stay in sync with SceneView state.
    internal DepthRenderer Renderer => _renderer;
    internal bool DragPreview => _panActive || _pinchActive;

    /// <summary>Attaches notifications when the native handler connects and releases them on disconnect.</summary>
    protected override void OnHandlerChanged()
    {
#if MACCATALYST
        ReleaseMacGestures();
#endif
        base.OnHandlerChanged();
        if (Handler is null)
        {
            _panActive = _pinchActive = false;
            ReleaseHardware();
            SetBackend(RenderingBackend.None, "Native surface disconnected.");
            ReleaseRenderResources();
            SetSubscriptions(false);
        }
        else
        {
            ConfigureRendering();
            SetSubscriptions(true);
            Refresh();
#if MACCATALYST
            if (Handler.PlatformView is UIView platformView)
            {
                // Mouse pans can report zero touches during Changed; use native translation directly.
                _macPanRecognizer = new UIPanGestureRecognizer(recognizer =>
                {
                    var translation = recognizer.TranslationInView(platformView);
                    ApplyMacPan(MacGestureStatus(recognizer.State), translation.X, translation.Y);
                });
                _macPanRecognizer.Enabled = IsInteractive;
                platformView.AddGestureRecognizer(_macPanRecognizer);
                // Trackpad pinches have zero UIKit touches; the MAUI bridge ends them after one update.
                _macPinchRecognizer = new UIPinchGestureRecognizer(recognizer =>
                {
                    ApplyMacPinch(MacGestureStatus(recognizer.State), recognizer.Scale);
                });
                _macPinchRecognizer.Enabled = IsInteractive;
                platformView.AddGestureRecognizer(_macPinchRecognizer);
                _macGestureView = platformView;
            }
#endif
        }
    }

#if MACCATALYST
    private void ReleaseMacGestures()
    {
        foreach (var recognizer in new UIGestureRecognizer?[] { _macPanRecognizer, _macPinchRecognizer })
        {
            if (recognizer is null) continue;
            _macGestureView?.RemoveGestureRecognizer(recognizer);
            recognizer.Dispose();
        }
        _macPanRecognizer = null;
        _macPinchRecognizer = null;
        _macGestureView = null;
    }

    private static GestureStatus MacGestureStatus(UIGestureRecognizerState state) => state switch
    {
        UIGestureRecognizerState.Began => GestureStatus.Started,
        UIGestureRecognizerState.Changed => GestureStatus.Running,
        UIGestureRecognizerState.Ended => GestureStatus.Completed,
        _ => GestureStatus.Canceled
    };
#endif

    private void SetSubscriptions(bool active)
    {
        if (active == _subscriptionsActive) return;
        if (active) { Scene.Changed += SourceChanged; Camera.Changed += SourceChanged; }
        else { Scene.Changed -= SourceChanged; Camera.Changed -= SourceChanged; }
        _subscriptionsActive = active;
    }
    private void ReplaceScene(Scene? previous, Scene? current)
    {
        if (_subscriptionsActive)
        {
            if (previous is not null) previous.Changed -= SourceChanged;
            if (current is not null) current.Changed += SourceChanged;
        }
        var hadSelection = SelectedShape is not null;
        SelectedShape = null;
        SourceReplaced();
        if (hadSelection) SelectionChanged?.Invoke(this, null);
    }
    private void ReplaceCamera(Camera? previous, Camera? current)
    {
        if (_subscriptionsActive)
        {
            if (previous is not null) previous.Changed -= SourceChanged;
            if (current is not null) current.Changed += SourceChanged;
        }
        SourceReplaced();
    }
    private void SourceReplaced()
    {
        _presenter.Reset();
        Refresh();
    }
    private void SourceChanged(object? sender, EventArgs args)
    {
        var previous = SelectedShape;
        if (ReferenceEquals(sender, Scene) && previous is not null)
        {
            if (args is ShapeReplacementEventArgs replacement)
            {
                var remaining = Scene.MaximumNodes;
                var mapped = MapSelection(replacement.OldShape, replacement.NewShape, previous, ref remaining);
                if (mapped.Found) SelectedShape = mapped.Shape;
            }
            else
            {
                var remaining = Scene.MaximumNodes;
                var present = false;
                foreach (var root in Scene.Shapes)
                    if (MapSelection(root, root, previous, ref remaining).Found) { present = true; break; }
                if (!present) SelectedShape = null;
            }
        }
        Refresh();
        if (!ReferenceEquals(previous, SelectedShape)) SelectionChanged?.Invoke(this, SelectedShape);
    }

    private static (bool Found, Shape? Shape) MapSelection(Shape oldShape, Shape? newShape, Shape selected, ref int remaining)
    {
        if (--remaining < 0) throw new ArgumentException("Scene exceeds node visit budget.");
        if (ReferenceEquals(oldShape, selected)) return (true, newShape);
        for (var i = 0; i < oldShape.Children.Count; i++)
        {
            var next = newShape is not null && i < newShape.Children.Count ? newShape.Children[i] : null;
            var result = MapSelection(oldShape.Children[i], next, selected, ref remaining);
            if (result.Found) return result;
        }
        return (false, null);
    }

    private void UpdateInteraction()
    {
        _panActive = _pinchActive = false;
        foreach (var gesture in _interactionGestures)
        {
            if (IsInteractive)
            {
                if (!GestureRecognizers.Contains(gesture)) GestureRecognizers.Add(gesture);
            }
            else GestureRecognizers.Remove(gesture);
        }
#if MACCATALYST
        if (_macPinchRecognizer is not null) _macPinchRecognizer.Enabled = IsInteractive;
        if (_macPanRecognizer is not null) _macPanRecognizer.Enabled = IsInteractive;
#endif
        Refresh();
    }

    internal static (int Width, int Height) RenderSize(int width, int height, int maximumDimension = DepthRenderer.MaximumDimension)
    {
        if (width <= 0 || height <= 0) return (0, 0);
        var scale = Math.Min(1.0, (double)maximumDimension / Math.Max(width, height));
        return (Math.Max(1, (int)Math.Round(width * scale)), Math.Max(1, (int)Math.Round(height * scale)));
    }

    internal RenderTarget CapturePaintTarget(int surfaceWidth, int surfaceHeight) =>
        _presenter.CapturePaintTarget(surfaceWidth, surfaceHeight);

    internal static (long Nodes, long Triangles) SceneGeometry(Scene scene)
    {
        if (scene.FlattenInto(null, new(), long.MaxValue, out var nodes, out var triangles) == Scene.FlattenStatus.NodeBudgetExceeded)
            throw new ArgumentException("Scene exceeds node visit budget.", nameof(scene));
        return (nodes, triangles);
    }

    internal static float LabelFontSize(int surfaceWidth, double layoutWidth) =>
        LabelLayout.FontSize(surfaceWidth, layoutWidth);

    internal SKBitmap PaintBitmap(RenderTarget target) => _presenter.PaintBitmap(target);

    internal static void SmoothDiagonalEdges(ReadOnlySpan<uint> source, Span<uint> destination, int width, int height) =>
        SoftwarePresenter.SmoothDiagonalEdges(source, destination, width, height);

    internal void ReleasePaintBitmap() => _presenter.ReleasePaintBitmap();

    internal void ReleaseRenderResources()
    {
        _presenter.Release();
        _frame = null;
        _labels.Clear();
        _renderer = new DepthRenderer();
        _dirty = true;
    }

    internal static void DrawSceneBitmap(SKCanvas canvas, SKBitmap bitmap, int width, int height)
    {
        using var shader = bitmap.ToShader(SKShaderTileMode.Clamp, SKShaderTileMode.Clamp,
            new SKSamplingOptions(SKFilterMode.Linear),
            SKMatrix.CreateScale((float)width / bitmap.Width, (float)height / bitmap.Height));
        using var paint = new SKPaint { Shader = shader };
        canvas.DrawRect(new SKRect(0, 0, width, height), paint);
    }

    internal IReadOnlyList<PaintedLabel> LayoutLabels(IReadOnlyList<ProjectedLabel> labels, SKFont font,
        int width, int height, int renderWidth, int renderHeight) =>
        _labels.Layout(labels, font, width, height, renderWidth, renderHeight);

    private void Paint(object? sender, SKPaintSurfaceEventArgs args)
    {
        var canvas = args.Surface.Canvas;
        if (args.Info.Width < 1 || args.Info.Height < 1) return;
        IReadOnlyList<ProjectedLabel> labels;
        int labelWidth, labelHeight;
        if (ActiveRenderingBackend == RenderingBackend.Hardware)
        {
            canvas.Clear(SKColors.Transparent);
#if DEBUG || NATIVE_RENDER_PROBE
            DebugCountOverlayPaint();
#endif
            if (HardwareOverlayLabels(args.Info.Width, args.Info.Height) is not { } overlay) return;
            (labels, labelWidth, labelHeight) = overlay;
#if DEBUG || NATIVE_RENDER_PROBE
            DebugLabelTrace?.Invoke(false, labels, labelWidth, labelHeight);
#endif
        }
        else if (RenderingMode == RenderingMode.Hardware || (RenderingMode == RenderingMode.Auto && !_hardwareFailed && Handler is not null))
        {
            // Opaque until the first hardware frame: the native view below has no content yet
            // and would otherwise show through as black.
            canvas.Clear(new SKColor(BackgroundPixel()));
            return;
        }
        else
        {
            var started = Stopwatch.GetTimestamp();
            var target = CapturePaintTarget(args.Info.Width, args.Info.Height);
            DrawSceneBitmap(canvas, PaintBitmap(target), args.Info.Width, args.Info.Height);
            labels = target.Labels; labelWidth = target.Width; labelHeight = target.Height;
            RecordFrame(Stopwatch.GetElapsedTime(started).TotalMilliseconds, target.Width, target.Height);
            RaiseFrameSubmitted();
        }
        if (labels.Count == 0) return;
        using var font = new SKFont(SKTypeface.Default, LabelFontSize(args.Info.Width, Width));
        using var paint = new SKPaint { IsAntialias = true };
        foreach (var label in LayoutLabels(labels, font, args.Info.Width, args.Info.Height, labelWidth, labelHeight))
        {
            paint.Color = new SKColor((byte)(label.Color >> 16), (byte)(label.Color >> 8), (byte)label.Color);
            canvas.DrawText(label.Text, label.Position.X, label.Position.Y, font, paint);
        }
    }
}
