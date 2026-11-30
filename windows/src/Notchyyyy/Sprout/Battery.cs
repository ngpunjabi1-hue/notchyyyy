using System.Runtime.InteropServices;
using Notchyyyy.Motion;
using Notchyyyy.Theme;

namespace Notchyyyy.Sprout;

/// Where the battery reading comes from (Windows' power status; nothing on the Mac preview).
public interface IBatterySource
{
    /// The level 0…1 (null: no battery, as on a desktop) and whether it's on mains power.
    (double? Level, bool OnPower) Read();
}

/// A reading set by hand (the self-test pretends to be a laptop on a machine without a battery).
public sealed class FixedBattery : IBatterySource
{
    public double? Level { get; set; }
    public bool OnPower { get; set; } = true;
    public (double?, bool) Read() => (Level, OnPower);
}

/// No battery (the Mac preview, desktops): Sprout never feels it.
public sealed class NoBattery : IBatterySource { public (double?, bool) Read() => (null, true); }

/// <summary>
/// Windows' battery, read with GetSystemPowerStatus (no permission needed), checked every 2 s by the shell (a single
/// cheap call; a slower check could miss most of the five seconds after plugging in).
/// </summary>
public sealed class WinBattery : IBatterySource
{
    [StructLayout(LayoutKind.Sequential)]
    private struct SYSTEM_POWER_STATUS { public byte ACLineStatus, BatteryFlag, BatteryLifePercent, SystemStatusFlag; public int BatteryLifeTime, BatteryFullLifeTime; }
    [DllImport("kernel32.dll")] private static extern bool GetSystemPowerStatus(out SYSTEM_POWER_STATUS s);

    public (double?, bool) Read()
    {
        if (!OperatingSystem.IsWindows() || !GetSystemPowerStatus(out var s)) return (null, true);
        // 128: no system battery; 255: unknown. A percentage of 255 is unknown too.
        bool noBattery = s.BatteryFlag == 128 || s.BatteryFlag == 255 || s.BatteryLifePercent > 100;
        bool onPower = s.ACLineStatus != 0;          // 1 online, 255 unknown: treat unknown as plugged in
        return (noBattery ? null : s.BatteryLifePercent / 100.0, onPower);
    }
}

/// <summary>
/// What Sprout feels of the battery (the Mac's BatteryMonitor, 1.7.1): low means unplugged at 20 % or less (Sprout
/// goes pale and droopy); just plugged means the five seconds after the charger goes in (a lightning bolt).
/// `--fake-battery 0.12` pretends to be unplugged at that level; `--fake-plug` plugs in 2.5 s after launch.
/// </summary>
public sealed class Battery
{
    private bool _first = true;
    private readonly double? _fake;
    private double _fakePlugAt = double.NaN;

    public Battery(IBatterySource source, IClock clock)
    {
        Source = source; Clock = clock;
        if (double.TryParse(Debug.Value("--fake-battery"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var f))
        { _fake = f; Level = f; OnPower = false; _first = false; }
    }

    /// The shell hands over Windows' reading and the app's clock.
    public IBatterySource Source { get; set; }
    public IClock Clock { get; set; }

    /// 0…1, or null without a battery.
    public double? Level { get; private set; }
    public bool OnPower { get; private set; } = true;
    /// When the charger last went in (app-clock seconds).
    public double PluggedAt { get; private set; } = double.NegativeInfinity;

    public bool Low => Level is { } l && !OnPower && l <= 0.2;
    public bool JustPlugged(double now) => now - PluggedAt < 5;

    /// "Level", "Power" (plugged in or out).
    public event Action<string>? Changed;

    /// Reads the battery (the shell calls this every 2 s; tests call <see cref="Set"/>).
    public void Poll()
    {
        double now = Clock.Now;
        if (Debug.Has("--fake-plug") && double.IsNaN(_fakePlugAt)) _fakePlugAt = now + 2.5;   // from the first reading
        if (!double.IsNaN(_fakePlugAt) && now >= _fakePlugAt && !OnPower) { Set(Level, true, now); return; }
        if (_fake is not null) return;
        var (level, power) = Source.Read();
        Set(level, power, now);
    }

    /// A reading: plugging in (after the first reading) starts the charging moment.
    public void Set(double? level, bool onPower, double now)
    {
        bool plugged = onPower && !OnPower && !_first && level is not null;
        _first = false;
        if (plugged) PluggedAt = now;
        bool powerChanged = OnPower != onPower;
        bool levelChanged = Level != level;
        Level = level; OnPower = onPower;
        if (powerChanged) { Debug.Log($"battery: {(onPower ? "plugged in" : "unplugged")} at {level:P0}"); Changed?.Invoke("Power"); }
        else if (levelChanged) Changed?.Invoke("Level");
    }
}
