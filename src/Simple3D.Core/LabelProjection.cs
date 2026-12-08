using System.Numerics;

namespace Simple3D.Core;

// One label projection for the software renderer, GPU frames and the hardware label overlay, so labels land on the same pixels.
internal static class LabelProjection
{
    // Labels in front of the near plane and inside the viewport. Depth is the camera-space distance along the view direction.
    internal static void Project(Camera camera, IReadOnlyList<WorldLabel> labels, int width, int height, List<ProjectedLabel> into)
    {
        into.Clear();
        if (labels.Count == 0) return;
        var (eye, forward, right, up) = camera.Basis();
        var perspective = camera.Projection == CameraProjection.Perspective;
        // Double projection keeps tiny near planes and orthographic heights finite.
        var scale = perspective ? height / (2 * Math.Tan(camera.FieldOfView * .5)) : height / (double)camera.OrthographicHeight;
        for (var i = 0; i < labels.Count; i++)
        {
            var label = labels[i];
            var relative = label.Position - eye;
            var x = Vector3.Dot(relative, right);
            var y = Vector3.Dot(relative, up);
            var z = Vector3.Dot(relative, forward);
            if (!float.IsFinite(x) || !float.IsFinite(y) || !float.IsFinite(z) || z < camera.NearPlane) continue;
            var s = perspective ? scale / z : scale;
            var px = width * .5 + x * s;
            var py = height * .5 - y * s;
            if (px >= 0 && px < width && py >= 0 && py < height) into.Add(new(label, new((float)px, (float)py), z));
        }
    }
}
