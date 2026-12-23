namespace Simple3D.Shared.Mirror;

// The point a detected face is matched against: the tracked body's nose, or the midpoint between its shoulders when
// the nose is not visible. Shared by the Apple and Android detectors to pick the face that belongs to the body.
internal static class FaceAnchor
{
    // The minimum confidence the detectors use elsewhere before trusting a landmark.
    private const float MinConfidence = .1f;

    /// <summary>The landmark to match a face against, or null when neither the nose nor both shoulders are confident.</summary>
    internal static Landmark? Of(Landmark[]? landmarks)
    {
        if (landmarks is null) return null;
        if (landmarks[(int)BodyJoint.Nose] is { Confidence: > MinConfidence } nose) return nose;
        if (landmarks[(int)BodyJoint.LeftShoulder] is { Confidence: > MinConfidence } left
            && landmarks[(int)BodyJoint.RightShoulder] is { Confidence: > MinConfidence } right)
            return new((left.X + right.X) / 2, (left.Y + right.Y) / 2, 1);
        // Without a confident anchor, the caller falls back to the largest face.
        return null;
    }
}
