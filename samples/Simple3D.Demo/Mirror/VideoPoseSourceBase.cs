namespace Simple3D.Demo.Mirror;

/// <summary>The shared start/stop/dispose lifecycle of a video pose source; subclasses decode frames in <see cref="PlayAsync"/>.</summary>
public abstract class VideoPoseSourceBase(string path, bool loop) : PoseSource
{
    private readonly SemaphoreSlim lifecycle = new(1, 1);
    private CancellationTokenSource? cancellation;
    private bool disposed;
    /// <summary>The video to play; the source verifies it exists on every start.</summary>
    protected readonly string path = path;
    /// <summary>Whether playback restarts from the beginning after the last frame.</summary>
    protected readonly bool loop = loop;
    public override bool IsMirrored => false;

    public override async Task StartAsync()
    {
        await lifecycle.WaitAsync().ConfigureAwait(false);
        try
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            if (!Completion.IsCompleted) return;
            if (!File.Exists(path))
            {
                var error = new FileNotFoundException("The pose video could not be found.", path);
                ReportError(error);
                throw error;
            }
            cancellation?.Dispose();
            cancellation = new CancellationTokenSource();
            Completion = Task.Run(() => PlayAsync(cancellation.Token));
        }
        finally { lifecycle.Release(); }
    }

    /// <summary>Plays and analyzes the video until it ends, playback fails or the token is cancelled; runs once per start.</summary>
    protected abstract Task PlayAsync(CancellationToken token);

    public override async Task StopAsync()
    {
        await lifecycle.WaitAsync().ConfigureAwait(false);
        try { await StopCoreAsync().ConfigureAwait(false); }
        finally { lifecycle.Release(); }
    }

    private async Task StopCoreAsync()
    {
        cancellation?.Cancel();
        try { await Completion.ConfigureAwait(false); }
        catch { /* Playback failures are exposed by Failed and Completion. */ }
        cancellation?.Dispose();
        cancellation = null;
    }

    public override async ValueTask DisposeAsync()
    {
        await lifecycle.WaitAsync().ConfigureAwait(false);
        try
        {
            if (disposed) return;
            disposed = true;
            await StopCoreAsync().ConfigureAwait(false);
            ReleasePreview();
        }
        finally { lifecycle.Release(); }
    }

    /// <summary>Clears the platform preview event's subscribers during disposal; the subclass owns the event.</summary>
    protected abstract void ReleasePreview();
}
