using System.Text.Json;
using Notchyyyy.Motion;
using Notchyyyy.Theme;

namespace Notchyyyy.Today;

public enum TimerState { Idle, Running, Paused, Finished }
/// Which half of the Stopwatch tab shows.
public enum ClockMode { Stopwatch, Timer }

/// <summary>
/// A countdown timer beside the stopwatch (the Mac's CountdownTimer, 1.7). It keeps running across relaunches (an
/// update restarts the app): the end time is kept in %APPDATA%\Notchyyyy\timer.json, and a timer that ran out
/// while Notchyyyy was closed, within the last ten minutes, comes back finished and says so. `--sample` (and the
/// test flags) never read or write the file.
/// </summary>
public sealed class Countdown
{
    public static readonly double[] Presets = { 60, 180, 300, 600, 900, 1500, 2700, 3600 };
    public const double MaxDuration = 3 * 3600 - 1;

    private readonly string _file;
    private readonly bool _readOnly;
    private IClock _clock;
    private double? _end;          // app-clock seconds, while running
    private double? _pausedLeft;
    private ClockMode _mode;
    private double _duration = 300;
    private string _label = "";

    /// "Mode", "Duration", "Label", "State" (start, pause, resume, reset, finish), "Added".
    public event Action<string>? Changed;
    /// The timer ran out (or came back finished after a relaunch): the app chimes and shows the bubble.
    public event Action? Finished;

    public Countdown(string? file = null, bool? readOnly = null, IClock? clock = null, Func<DateTime>? utc = null)
    {
        _clock = clock ?? new SystemClock();
        if (utc is not null) Utc = utc;
        _file = file ?? Path.Combine(Prefs.Folder, "timer.json");
        _readOnly = readOnly ?? (Debug.Sample || Debug.Has("--perf") || Debug.Has("--light") || Debug.Has("--dark") || Debug.Has("--win-selftest"));
        if (!Debug.Sample || readOnly == false) Restore();
        if (Debug.Value("--clock-mode") is { } cm && Enum.TryParse<ClockMode>(cm, true, out var m)) _mode = m;
        // test-only: `--timer 90` starts a 90-second timer at launch (with an optional `--timer-label`)
        if (double.TryParse(Debug.Value("--timer"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var s))
        {
            _duration = Math.Clamp(s, 0, MaxDuration); _label = Debug.Value("--timer-label") ?? ""; Start();
        }
    }

    /// The app's clock (the stage hands over its own; a running timer keeps its time left across the switch).
    public IClock Clock
    {
        get => _clock;
        set
        {
            if (ReferenceEquals(value, _clock)) return;
            double? left = State == TimerState.Running ? Remaining() : null;
            _clock = value;
            if (left is { } l) _end = _clock.Now + l;
        }
    }
    /// The real time, for saving the end (tests give their own).
    public Func<DateTime> Utc { get; set; } = () => DateTime.UtcNow;

    public ClockMode Mode
    {
        get => _mode;
        set { if (_mode == value) return; _mode = value; Save(); Changed?.Invoke("Mode"); }
    }
    public TimerState State { get; private set; } = TimerState.Idle;
    /// What the timer is set to (used when it starts).
    public double Duration
    {
        get => _duration;
        set { value = Math.Clamp(Math.Round(value), 0, MaxDuration); if (_duration == value) return; _duration = value; Save(); Changed?.Invoke("Duration"); }
    }
    public string Label
    {
        get => _label;
        set { value ??= ""; if (_label == value) return; _label = value; Save(); Changed?.Invoke("Label"); }
    }
    /// The length of the current run (the ring's whole).
    public double Total { get; private set; }

    /// Running or paused: the closed pill shows the countdown.
    public bool Counting => State is TimerState.Running or TimerState.Paused;

    public double Remaining(double? now = null) => State switch
    {
        TimerState.Running => Math.Max(0, (_end ?? 0) - (now ?? _clock.Now)),
        TimerState.Paused => _pausedLeft ?? 0,
        TimerState.Finished => 0,
        _ => _duration,
    };
    /// 0 → 1 as the time passes.
    public double Progress(double? now = null) => Total <= 0 ? 0 : Math.Clamp(1 - Remaining(now) / Total, 0, 1);
    /// When a running timer ends, in the time of day (Wall time, so tests can pin it).
    public DateTime? EndsAt(double? now = null) => State == TimerState.Running ? Wall.Now().AddSeconds(Remaining(now)) : null;

    // ---- controls ----

    public void Start()
    {
        if (_duration < 1) return;
        Total = _duration;
        _end = _clock.Now + _duration; _pausedLeft = null;
        State = TimerState.Running;
        Save(); Changed?.Invoke("State");
    }
    public void Pause()
    {
        if (State != TimerState.Running) return;
        _pausedLeft = Remaining(); _end = null; State = TimerState.Paused;
        Save(); Changed?.Invoke("State");
    }
    public void Resume()
    {
        if (State != TimerState.Paused || _pausedLeft is not { } left) return;
        _end = _clock.Now + left; _pausedLeft = null; State = TimerState.Running;
        Save(); Changed?.Invoke("State");
    }
    /// Space: start, pause, resume, or clear a finished timer.
    public void Toggle()
    {
        switch (State)
        {
            case TimerState.Idle: Start(); break;
            case TimerState.Running: Pause(); break;
            case TimerState.Paused: Resume(); break;
            default: Reset(); break;
        }
    }
    public void Reset()
    {
        if (State == TimerState.Idle && Total == 0) return;
        _end = null; _pausedLeft = null; Total = 0; State = TimerState.Idle;
        Save(); Changed?.Invoke("State");
    }
    /// Adds time: to a running or paused timer, to the setting while idle, or restarts a finished one for that long.
    public void Add(double s)
    {
        switch (State)
        {
            case TimerState.Running: _end += s; Total += s; break;
            case TimerState.Paused: _pausedLeft = (_pausedLeft ?? 0) + s; Total += s; break;
            case TimerState.Idle: Duration = _duration + s; return;
            case TimerState.Finished:
                Total = s; _end = _clock.Now + s; State = TimerState.Running;
                Save(); Changed?.Invoke("State"); return;
        }
        Save(); Changed?.Invoke("Added");
    }
    /// Sets the time and starts at once (the quick starts).
    public void QuickStart(double s) { Duration = s; Start(); }

    /// Called often with the app's clock (the shell's 16 ms tick; tests call it by hand): a timer that has run out
    /// finishes.
    public void Check(double? now = null)
    {
        if (State != TimerState.Running || _end is not { } end || (now ?? _clock.Now) < end) return;
        _end = null; _pausedLeft = null; State = TimerState.Finished;
        Save();
        Changed?.Invoke("State");
        Finished?.Invoke();
    }

    // ---- saving ----

    private sealed class Saved
    {
        public string Mode { get; set; } = "Stopwatch";
        public double Duration { get; set; } = 300;
        public string Label { get; set; } = "";
        public string State { get; set; } = "Idle";
        public double Total { get; set; }
        public DateTime? EndUtc { get; set; }
        public double? PausedLeft { get; set; }
    }

    private void Save()
    {
        if (_readOnly) return;
        try
        {
            var s = new Saved
            {
                Mode = _mode.ToString(), Duration = _duration, Label = _label, State = State.ToString(), Total = Total,
                EndUtc = State == TimerState.Running ? Utc().AddSeconds(Remaining()) : null, PausedLeft = _pausedLeft,
            };
            Directory.CreateDirectory(Path.GetDirectoryName(_file)!);
            var tmp = _file + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(s, new JsonSerializerOptions { WriteIndented = true }));
            File.Move(tmp, _file, true);
        }
        catch (Exception e) { Debug.Log($"timer: couldn't save: {e.Message}"); }
    }

    /// After a relaunch: a timer that's still running carries on; one that ran out while the app was closed comes
    /// back finished (if that was within the last ten minutes); a paused one stays paused.
    private void Restore()
    {
        Saved? s;
        try { s = File.Exists(_file) ? JsonSerializer.Deserialize<Saved>(File.ReadAllText(_file)) : null; }
        catch (Exception e) { Debug.Log($"timer: couldn't read {_file}: {e.Message}"); return; }
        if (s is null) return;
        if (Enum.TryParse<ClockMode>(s.Mode, out var mode)) _mode = mode;
        _duration = Math.Clamp(s.Duration, 0, MaxDuration);
        _label = s.Label ?? "";
        Total = s.Total;
        Enum.TryParse<TimerState>(s.State, out var state);
        switch (state)
        {
            case TimerState.Running when s.EndUtc is { } endUtc:
                double left = (endUtc - Utc()).TotalSeconds;
                if (left > 0) { _end = _clock.Now + left; State = TimerState.Running; Debug.Log($"timer: restored, running, {left:0} s left"); }
                else if (-left < 600) { State = TimerState.Finished; Debug.Log($"timer: restored, ran out {-left:0} s ago"); }
                else { State = TimerState.Idle; Total = 0; }
                break;
            case TimerState.Paused when s.PausedLeft is { } p:
                _pausedLeft = p; State = TimerState.Paused; Debug.Log($"timer: restored, paused, {p:0} s left");
                break;
            default:
                State = TimerState.Idle; Total = 0;
                break;
        }
    }

    // ---- formatting ----

    private static int Whole(double t) => (int)Math.Ceiling(Math.Max(0, t) - 0.001);
    /// 05:00 · 1:05:00 (the big display).
    public static string ClockText(double t)
    {
        int s = Whole(t);
        return s >= 3600 ? $"{s / 3600}:{s / 60 % 60:00}:{s % 60:00}" : $"{s / 60:00}:{s % 60:00}";
    }
    /// 4:59 · 1:05:00 (small, in the closed notch).
    public static string Compact(double t)
    {
        int s = Whole(t);
        return s >= 3600 ? $"{s / 3600}:{s / 60 % 60:00}:{s % 60:00}" : $"{s / 60}:{s % 60:00}";
    }
    /// 1h05 from an hour up, else 4:59 (the closed pill on a side of the screen, only 30 pt across).
    public static string Narrow(double t)
    {
        int s = Whole(t);
        return s >= 3600 ? $"{s / 3600}h{s / 60 % 60:00}" : Compact(t);
    }
    /// 5 min · 1 h · 1 h 30 min · 45 s.
    public static string Spoken(double t)
    {
        int s = (int)Math.Round(t);
        if (s < 60) return $"{s} s";
        int h = s / 3600, m = s / 60 % 60;
        if (h > 0) return m > 0 ? $"{h} h {m} min" : $"{h} h";
        return $"{m} min";
    }
}
