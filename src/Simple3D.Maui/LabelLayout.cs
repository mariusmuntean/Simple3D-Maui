using Simple3D.Core;
using SkiaSharp;

namespace Simple3D.Maui;

// Label placement for one SceneView: density-aware font size, ellipsized fitting and nearby-row search.
internal sealed class LabelLayout
{
    private readonly List<PaintedLabel> _labels = new();

    internal static float FontSize(int surfaceWidth, double layoutWidth) =>
        layoutWidth > 0 ? 14f * (float)(surfaceWidth / layoutWidth) : 14f;

    internal void Clear() => _labels.Clear();

    internal IReadOnlyList<PaintedLabel> Layout(IReadOnlyList<ProjectedLabel> labels, SKFont font,
        int width, int height, int renderWidth, int renderHeight)
    {
        _labels.Clear();
        var margin = font.Size * .25f;
        if (width <= margin * 2 || height <= margin * 2) return _labels;
        foreach (var label in labels)
        {
            var text = FitText(label.Label.Text, font, width - margin * 2);
            font.MeasureText(text, out var bounds);
            if (bounds.IsEmpty || bounds.Height > height - margin * 2) continue;
            var x = Math.Clamp(label.Position.X * width / renderWidth, margin - bounds.Left, width - margin - bounds.Right);
            var y = Math.Clamp(label.Position.Y * height / renderHeight, margin - bounds.Top, height - margin - bounds.Bottom);
            var rowHeight = bounds.Height + margin;
            // Search at most eight rows in either direction; dense labels must not stall a frame.
            var rows = Math.Min(17, (int)(height / rowHeight) * 2 + 1);
            for (var row = 0; row < rows; row++)
            {
                var rowY = y + ((row + 1) / 2) * rowHeight * (row % 2 == 0 ? -1 : 1);
                var candidate = bounds;
                candidate.Offset(x, rowY);
                if (candidate.Top < margin || candidate.Bottom > height - margin) continue;
                var padded = candidate;
                padded.Inflate(margin, margin);
                var overlaps = false;
                foreach (var existing in _labels)
                    if (padded.IntersectsWith(existing.Bounds)) { overlaps = true; break; }
                if (overlaps) continue;
                _labels.Add(new(text, new(x, rowY), candidate, label.Label.Color));
                break;
            }
        }
        return _labels;
    }

    private static string FitText(string text, SKFont font, float width)
    {
        font.MeasureText(text, out var bounds);
        if (bounds.Width <= width) return text;
        const string ellipsis = "…";
        font.MeasureText(ellipsis, out bounds);
        if (bounds.Width > width) return "";
        var elements = System.Globalization.StringInfo.ParseCombiningCharacters(text);
        var low = 0;
        var high = elements.Length;
        while (low < high)
        {
            var middle = (low + high + 1) / 2;
            var end = middle == elements.Length ? text.Length : elements[middle];
            font.MeasureText(text[..end] + ellipsis, out bounds);
            if (bounds.Width <= width) low = middle;
            else high = middle - 1;
        }
        return text[..(low == elements.Length ? text.Length : elements[low])] + ellipsis;
    }
}

internal readonly record struct PaintedLabel(string Text, SKPoint Position, SKRect Bounds, uint Color);
