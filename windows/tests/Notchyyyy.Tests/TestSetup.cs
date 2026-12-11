using System.Runtime.CompilerServices;

namespace Notchyyyy.Tests;

static class TestSetup
{
    /// Before anything else: the app's own settings are never written by tests (--sample makes them read-only).
    [ModuleInitializer]
    internal static void Init()
    {
        // the notch at the top by default in tests: most were written for it (and it checks the top geometry still
        // holds); the side edges have their own tests, which set the model's edge themselves
        Theme.Debug.Args = new[] { "--sample", "--edge", "top" };
        // a fixed time of day, so the header clock can't tick over between two frames a test compares
        Theme.Wall.Now = () => new DateTime(2026, 11, 28, 13, 24, 0);
    }

    /// The shared settings back to their defaults, but with the notch at the top as the other tests expect (the app's
    /// own default edge on Windows is the right).
    internal static void ResetPrefs()
    {
        Theme.Prefs.Shared.Reset();
        Theme.Prefs.Shared.Edge = Theme.NotchEdge.Top;
    }
}
