using Simple3D.Shared.Mirror;

namespace Simple3D.Demo.Mirror;

public static class PoseSources
{
    /// <summary>The front camera, or the back one; either falls back to any available camera.</summary>
    public static IPoseSource CreateCamera(bool front = true) => new CameraPoseSource(front);
    /// <summary>A looping video; with <paramref name="landmarksPath"/>, recorded landmarks replace live detection (for simulators without a body-pose model).</summary>
    public static IPoseSource CreateVideo(string path, string? landmarksPath = null)
    {
        if (landmarksPath is null) return new VideoPoseSource(path, loop: true);
        using var reader = new StreamReader(landmarksPath);
        return new VideoPoseSource(path, loop: true, PoseRecording.Read(reader));
    }
}
