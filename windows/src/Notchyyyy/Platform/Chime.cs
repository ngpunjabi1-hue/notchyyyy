using System.Runtime.InteropServices;

namespace Notchyyyy.Platform;

/// <summary>
/// The soft chime when a timer runs out (the Mac plays "Glass"): Windows' own calendar-reminder sound, played
/// without waiting. On the Mac preview it only counts. Every play is counted, so the self-test can check it rang.
/// </summary>
public static class Chime
{
    public static int Played { get; private set; }

    public static void Play()
    {
        Played++;
        Theme.Debug.Log($"timer: chime {Played}");
        if (!OperatingSystem.IsWindows() || Theme.Debug.Has("--mute")) return;
        try
        {
            var media = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Media");
            foreach (var name in new[] { "Windows Notify Calendar.wav", "Windows Notify System Generic.wav", "notify.wav" })
            {
                var f = Path.Combine(media, name);
                if (File.Exists(f) && PlaySound(f, IntPtr.Zero, SND_FILENAME | SND_ASYNC | SND_NODEFAULT)) return;
            }
            PlaySound("SystemNotification", IntPtr.Zero, SND_ALIAS | SND_ASYNC | SND_NODEFAULT);
        }
        catch (Exception e) { Theme.Debug.Log($"timer: chime failed: {e.Message}"); }
    }

    private const uint SND_ASYNC = 0x0001, SND_NODEFAULT = 0x0002, SND_ALIAS = 0x00010000, SND_FILENAME = 0x00020000;
    [DllImport("winmm.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool PlaySound(string sound, IntPtr module, uint flags);
}
