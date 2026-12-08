namespace Simple3D.Demo;

// Gallery diagnostics that go where developers look: logcat on Android, the console elsewhere.
internal static class DemoLog
{
    internal static void Write(string line)
    {
#if ANDROID
        Android.Util.Log.Info("Simple3D", line);
#else
        Console.WriteLine(line);
#endif
    }
}
