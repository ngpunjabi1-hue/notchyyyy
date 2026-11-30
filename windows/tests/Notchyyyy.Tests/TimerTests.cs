using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Notchyyyy.Motion;
using Notchyyyy.Notch;
using Notchyyyy.Theme;
using Notchyyyy.Today;
using Xunit;
using Px = Notchyyyy.Tests.MediaTests.Px;

namespace Notchyyyy.Tests;

/// The timer beside the stopwatch (the Mac's 1.7): the model and its saving, the Timer screen, the countdown in the
/// closed pill, and the "Time's up" bubble.
public class TimerTests
{
    static string Out(string name)
    {
        var d = Path.Combine(Environment.GetEnvironmentVariable("NOTCHYYYY_FRAMES") ?? Path.GetTempPath(), name);
        Directory.CreateDirectory(d);
        return d;
    }

    // ---------------- the model ----------------

    [Fact]
    public void StartPauseResumeAddFinish()
    {
        var clock = new ManualClock { Now = 100 };
        var t = new Countdown(clock: clock);
        Assert.Equal(TimerState.Idle, t.State);
        Assert.Equal(300, t.Remaining());                  // five minutes until set otherwise
        t.Duration = 120; t.Start();
        Assert.Equal(TimerState.Running, t.State);
        clock.Now = 130;
        Assert.Equal(90, t.Remaining(), 6);
        Assert.Equal(0.25, t.Progress(), 6);
        t.Pause(); clock.Now = 500;
        Assert.Equal(90, t.Remaining(), 6);                // paused: the time left stands still
        t.Add(60);
        Assert.Equal(150, t.Remaining(), 6);
        Assert.Equal(180, t.Total, 6);
        t.Resume(); clock.Now = 600;
        Assert.Equal(50, t.Remaining(), 6);
        int finished = 0; t.Finished += () => finished++;
        t.Check(649.9); Assert.Equal(TimerState.Running, t.State);
        t.Check(650.0);
        Assert.Equal(TimerState.Finished, t.State);
        Assert.Equal(1, finished);
        t.Check(651); Assert.Equal(1, finished);           // says so once
        t.Add(60);                                         // +1 min on a finished timer runs it again for a minute
        Assert.Equal(TimerState.Running, t.State);
        Assert.Equal(60, t.Total);
        t.Reset();
        Assert.Equal(TimerState.Idle, t.State);
        Assert.Equal(120, t.Duration);                     // the setting stays
    }

    [Fact]
    public void SpaceAndTheSettingLimits()
    {
        var clock = new ManualClock { Now = 0 };
        var t = new Countdown(clock: clock) { Duration = 60 };
        t.Toggle(); Assert.Equal(TimerState.Running, t.State);
        t.Toggle(); Assert.Equal(TimerState.Paused, t.State);
        t.Toggle(); Assert.Equal(TimerState.Running, t.State);
        t.Reset();
        t.Add(-600); Assert.Equal(0, t.Duration);          // never below zero
        t.Start(); Assert.Equal(TimerState.Idle, t.State); // nothing to count down
        t.Add(4 * 3600); Assert.Equal(Countdown.MaxDuration, t.Duration);   // under three hours
        t.QuickStart(1500);
        Assert.Equal(TimerState.Running, t.State);
        Assert.Equal(1500, t.Total);
    }

    [Fact]
    public void Formats()
    {
        Assert.Equal("05:00", Countdown.ClockText(300));
        Assert.Equal("05:00", Countdown.ClockText(299.2));   // whole seconds round up: 05:00 until a full second has gone
        Assert.Equal("04:59", Countdown.ClockText(299.0));
        Assert.Equal("1:05:00", Countdown.ClockText(3900));
        Assert.Equal("4:59", Countdown.Compact(298.5));
        Assert.Equal("0:00", Countdown.Compact(0));
        Assert.Equal("1:05:00", Countdown.Compact(3900));
        Assert.Equal("5 min", Countdown.Spoken(300));
        Assert.Equal("1 h", Countdown.Spoken(3600));
        Assert.Equal("1 h 30 min", Countdown.Spoken(5400));
        Assert.Equal("45 s", Countdown.Spoken(45));
        Assert.Equal(new[] { "1 min", "3 min", "5 min", "10 min", "15 min", "25 min", "45 min", "1 h" }, Countdown.Presets.Select(Countdown.Spoken));
    }

    /// A running timer survives a relaunch (an update restarts the app); one that ran out while closed comes back
    /// finished if that was within ten minutes; a paused one stays paused; the mode and label are remembered.
    [Theory]
    [InlineData(100, "Running", 200)]
    [InlineData(400, "Finished", 0)]       // ran out 100 s ago
    [InlineData(950, "Idle", 300)]         // ran out over ten minutes ago: forgotten (the setting stays)
    public void ARunningTimerSurvivesARelaunch(double later, string state, double left)
    {
        var dir = Path.Combine(Path.GetTempPath(), "notchyyyy-timer-" + Guid.NewGuid().ToString("N"));
        var file = Path.Combine(dir, "timer.json");
        try
        {
            var wall = new DateTime(2026, 11, 30, 9, 0, 0, DateTimeKind.Utc);
            var c1 = new ManualClock { Now = 10 };
            var a = new Countdown(file, readOnly: false, clock: c1, utc: () => wall) { Mode = ClockMode.Timer, Label = "Tea", Duration = 300 };
            a.Start();
            Assert.True(File.Exists(file));
            // the app quits; later it starts again, its own clock starting afresh
            var c2 = new ManualClock { Now = 0 };
            var b = new Countdown(file, readOnly: false, clock: c2, utc: () => wall.AddSeconds(later));
            Assert.Equal(state, b.State.ToString());
            Assert.Equal(left, b.Remaining(), 3);
            Assert.Equal(ClockMode.Timer, b.Mode);
            Assert.Equal("Tea", b.Label);
            Assert.Equal(300, b.Duration);
            if (state == "Running") { c2.Now = 200; b.Check(); Assert.Equal(TimerState.Finished, b.State); }
        }
        finally { try { Directory.Delete(dir, true); } catch { } }
    }

    [Fact]
    public void APausedTimerStaysPausedAndSampleNeverSaves()
    {
        var dir = Path.Combine(Path.GetTempPath(), "notchyyyy-timer-" + Guid.NewGuid().ToString("N"));
        var file = Path.Combine(dir, "timer.json");
        try
        {
            var clock = new ManualClock { Now = 0 };
            var a = new Countdown(file, readOnly: false, clock: clock) { Duration = 90 };
            a.Start(); clock.Now = 30; a.Pause();
            var b = new Countdown(file, readOnly: false, clock: new ManualClock { Now = 5 }, utc: () => DateTime.UtcNow.AddHours(5));
            Assert.Equal(TimerState.Paused, b.State);
            Assert.Equal(60, b.Remaining(), 3);
            Assert.Equal(90, b.Total, 3);

            // read-only (as with --sample and the test flags): nothing is written
            var ro = Path.Combine(dir, "ro.json");
            var c = new Countdown(ro, readOnly: true, clock: clock) { Duration = 42 };
            c.Start();
            Assert.False(File.Exists(ro));
            // and the tests themselves run with --sample: a model made the usual way never touches the real file
            Assert.True(Theme.Debug.Sample);
        }
        finally { try { Directory.Delete(dir, true); } catch { } }
    }

    /// The stage hands the timer its own clock: a running timer keeps its time left across the switch.
    [Fact]
    public void ChangingTheClockKeepsTheTimeLeft()
    {
        var a = new ManualClock { Now = 1000 };
        var t = new Countdown(clock: a) { Duration = 100 };
        t.Start(); a.Now = 1040;
        t.Clock = new ManualClock { Now = 3 };
        Assert.Equal(60, t.Remaining(), 6);
    }

    // ---------------- the notch ----------------

    sealed class Rig : IDisposable
    {
        public readonly NotchModel M = new();
        public readonly ManualClock Clock = new() { Now = 1 };
        public readonly NotchStage Stage;
        public readonly Window Win;
        public Rig(bool open = true, bool light = false, ClockMode mode = ClockMode.Timer)
        {
            Prefs.Shared.Appearance = light ? Appearance.Light : Appearance.Dark;
            M.Buddy.Hour = () => 14;
            M.Tab = Tab.Stopwatch;
            M.Countdown.Mode = mode;
            Stage = new NotchStage(M, Clock) { Width = 820, Height = 430 };
            Win = new Window { Width = 820, Height = 430, Content = new Grid { Background = new SolidColorBrush(Color.FromRgb(140, 160, 190)), Children = { Stage } } };
            Win.Show();
            Win.SetRenderScaling(2);
            NotchKeys.Attach(Win, M, () => M.Expanded = false);   // the app's own key wiring
            if (open) { Clock.Now = 1.1; M.Expanded = true; }
            Run(2.2);
        }
        public WriteableBitmap Run(double until)
        {
            for (double t = Clock.Now; t <= until + 1e-9; t += 1 / 30.0) Step(t);
            return Frame();
        }
        public void Step(double t)
        {
            Clock.Now = t; M.Countdown.Check(t); M.TickPeek(t); Stage.Update(t);
            // the controls that redraw themselves every display frame (the pill's countdown, the ring, the figures,
            // the bell): here each step is a display frame (headless frame callbacks run on their own timer)
            foreach (var v in Stage.GetVisualDescendants().Where(v => v is CollapsedBar or TimerRing or DurationPart or BellView)) v.InvalidateVisual();
            Dispatcher.UIThread.RunJobs();
        }
        public WriteableBitmap Frame() { Dispatcher.UIThread.RunJobs(); return Win.CaptureRenderedFrame()!; }
        public ClockView ClockTab => Stage.Body.CurrentClock!;
        public TimerView Timer => Stage.Body.CurrentTimer!;
        public Point Centre(Control c, double dx = 0, double dy = 0) => c.TranslatePoint(new Point(c.Bounds.Width / 2 + dx, c.Bounds.Height / 2 + dy), Win)!.Value;
        public Point At(Control c, Point p) => c.TranslatePoint(p, Win)!.Value;
        public void Click(Point p) { Win.MouseMove(p, RawInputModifiers.None); Win.MouseDown(p, MouseButton.Left); Win.MouseUp(p, MouseButton.Left); Dispatcher.UIThread.RunJobs(); }
        /// A real key press through Avalonia's input (keyboard navigation included: it used to take the arrows).
        public void Key(Key k)
        {
            var pk = k switch { Avalonia.Input.Key.Up => PhysicalKey.ArrowUp, Avalonia.Input.Key.Down => PhysicalKey.ArrowDown,
                Avalonia.Input.Key.Space => PhysicalKey.Space, Avalonia.Input.Key.R => PhysicalKey.R, Avalonia.Input.Key.L => PhysicalKey.L, _ => PhysicalKey.None };
            Win.KeyPress(k, RawInputModifiers.None, pk, null);
            Win.KeyRelease(k, RawInputModifiers.None, pk, null);
            Dispatcher.UIThread.RunJobs();
        }
        public void Dispose() { Win.Close(); Prefs.Shared.Appearance = Appearance.Dark; }
    }

    static string Look(bool light) => light ? "light" : "dark";

    [AvaloniaTheory]
    [InlineData(false)] [InlineData(true)]
    public void TheTimerWhileSettingIt(bool light)
    {
        using var rig = new Rig(light: light);
        var bmp = rig.Frame();
        bmp.Save(Path.Combine(Out("timer"), $"idle-{Look(light)}.png"), new PngBitmapEncoderOptions());
        Assert.Equal("Idle", rig.Timer.Showing);
        Assert.Equal("05", rig.Timer.Minutes.Text);
        Assert.Equal("00", rig.Timer.Seconds.Text);
        Assert.True(rig.Timer.StartButton.Enabled);
        Assert.Equal(new[] { "1 min", "3 min", "5 min", "10 min", "15 min", "25 min", "45 min", "1 h" }, rig.Timer.Presets.Select(p => p.Title));
        Assert.Equal("What's it for?", rig.Timer.LabelBox.PlaceholderText);
        // the switch shows Timer chosen; the right column is 196 wide
        Assert.Equal(ClockMode.Timer, rig.M.Countdown.Mode);
        Assert.Equal(196, rig.Timer.ColumnDefinitions[2].Width.Value);
        // the Start button is green
        var px = new Px(bmp, 2);
        var sc = rig.Centre(rig.Timer.StartButton, -30, 0);
        var fill = px.At(sc.X, sc.Y);
        Assert.True(fill.G > fill.R + 8, $"Start isn't green: {fill}");
    }

    /// The chevrons and the arrows set the time: minutes ±1, seconds ±5 (to the next minute past 55).
    [AvaloniaFact]
    public void ChevronsAndArrowsSetTheTime()
    {
        using var rig = new Rig();
        var t = rig.M.Countdown;
        rig.Click(rig.At(rig.Timer.Minutes, rig.Timer.Minutes.UpRect.Center));
        Assert.Equal(360, t.Duration);
        rig.Click(rig.At(rig.Timer.Minutes, rig.Timer.Minutes.DownRect.Center));
        rig.Click(rig.At(rig.Timer.Minutes, rig.Timer.Minutes.DownRect.Center));
        Assert.Equal(240, t.Duration);
        rig.Click(rig.At(rig.Timer.Seconds, rig.Timer.Seconds.UpRect.Center));
        Assert.Equal(245, t.Duration);
        rig.Click(rig.At(rig.Timer.Seconds, rig.Timer.Seconds.DownRect.Center));
        rig.Click(rig.At(rig.Timer.Seconds, rig.Timer.Seconds.DownRect.Center));
        Assert.Equal(240, t.Duration);                     // not below :00
        t.Duration = 297;
        rig.Click(rig.At(rig.Timer.Seconds, rig.Timer.Seconds.UpRect.Center));
        Assert.Equal(300, t.Duration);                     // 4:57 → 5:00
        rig.Key(Avalonia.Input.Key.Up); Assert.Equal(360, t.Duration);
        rig.Key(Avalonia.Input.Key.Down); Assert.Equal(300, t.Duration);
        rig.Run(rig.Clock.Now + 0.5);
        Assert.Equal("05", rig.Timer.Minutes.Text);
        // while typing a label, the keys are the text field's
        rig.Click(rig.Centre(rig.Timer.LabelBox));
        Assert.True(rig.Timer.LabelBox.IsFocused);
        rig.Key(Avalonia.Input.Key.Up);
        rig.Key(Avalonia.Input.Key.Space);
        Assert.Equal(300, t.Duration);
        Assert.Equal(TimerState.Idle, t.State);
    }

    /// Space starts it; the ring empties as the time passes; Space pauses, R resets.
    [AvaloniaTheory]
    [InlineData(false)] [InlineData(true)]
    public void TheRunningTimer(bool light)
    {
        using var rig = new Rig(light: light);
        var t = rig.M.Countdown;
        t.Label = "Tea";
        t.Duration = 120;
        rig.Key(Avalonia.Input.Key.Space);
        Assert.Equal(TimerState.Running, t.State);
        var bmp = rig.Run(rig.Clock.Now + 30.4);           // a quarter gone (and the cross-fade finished)
        bmp.Save(Path.Combine(Out("timer"), $"running-{Look(light)}.png"), new PngBitmapEncoderOptions());
        Assert.Equal("Counting", rig.Timer.Showing);
        Assert.Equal("01:30", rig.Timer.Ring.Shown);
        Assert.Equal("2 min", rig.Timer.Ring.Caption);
        Assert.Equal("Tea", rig.Timer.TitleText);
        Assert.Equal("Ends at " + Wall.Now().AddSeconds(120).ToString("t", System.Globalization.CultureInfo.CurrentCulture), rig.Timer.StatusText);
        Assert.True(rig.Timer.AddTimeShown);
        Assert.InRange(rig.Timer.Ring.Fraction, 0.73, 0.77);
        // the ring: accent at 12, 3 and 6 o'clock (still to come), the faint track at half past 10 (already gone:
        // with three quarters left the ring ends at 9)
        var px = new Px(bmp, 2);
        var ring = rig.Timer.Ring;
        Color P(double x, double y) { var q = rig.At(ring, new Point(x, y)); return px.At(q.X, q.Y); }
        Assert.True(Px.Dist(P(60, 3), LT.AccentColor) < 70, $"12 o'clock {P(60, 3)}");
        Assert.True(Px.Dist(P(117, 60), LT.AccentColor) < 70, $"3 o'clock {P(117, 60)}");
        Assert.True(Px.Dist(P(60, 117), LT.AccentColor) < 70, $"6 o'clock {P(60, 117)}");
        double d = 60 - 57 * Math.Sqrt(0.5);
        Assert.True(Px.Dist(P(d, d), LT.AccentColor) > 150, $"half past 10 should be the track {P(d, d)}");

        // Space pauses (the ring dims, Resume in green); R resets
        rig.Key(Avalonia.Input.Key.Space);
        rig.Run(rig.Clock.Now + 0.5);
        Assert.Equal(TimerState.Paused, t.State);
        Assert.Equal("Paused", rig.Timer.Ring.Caption);
        Assert.Equal("Resume", rig.Timer.PauseButton.Title);
        Assert.Equal(0.6, rig.Timer.Ring.Opacity, 3);
        rig.Frame().Save(Path.Combine(Out("timer"), $"paused-{Look(light)}.png"), new PngBitmapEncoderOptions());
        rig.Key(Avalonia.Input.Key.R);
        rig.Run(rig.Clock.Now + 0.6);
        Assert.Equal(TimerState.Idle, t.State);
        Assert.Equal("Idle", rig.Timer.Showing);
    }

    /// A quick start sets and starts; +1 / +5 min add time; one that runs out shows Done, +1 min and Done.
    [AvaloniaFact]
    public void QuickStartAddTimeAndRunningOut()
    {
        using var rig = new Rig();
        var t = rig.M.Countdown;
        rig.Click(rig.Centre(rig.Timer.Presets[0]));       // 1 min
        Assert.Equal(TimerState.Running, t.State);
        Assert.Equal(60, t.Total);
        rig.Run(rig.Clock.Now + 0.6);
        Assert.Equal("1 min timer", rig.Timer.TitleText);
        var plus5 = rig.Timer.GetVisualDescendants().OfType<PresetChip>().First(c => c.Title == "+5 min");
        rig.Click(rig.Centre(plus5));
        Assert.Equal(360, t.Total);
        Assert.Equal("6 min timer", rig.Timer.TitleText);
        rig.Run(rig.Clock.Now + 360.2);
        Assert.Equal(TimerState.Finished, t.State);
        var bmp = rig.Run(rig.Clock.Now + 0.6);
        bmp.Save(Path.Combine(Out("timer"), "finished.png"), new PngBitmapEncoderOptions());
        Assert.Equal("Finished", rig.Timer.Showing);
        Assert.Equal("Done", rig.Timer.Ring.Caption);
        Assert.Equal("Time's up", rig.Timer.StatusText);
        Assert.False(rig.Timer.AddTimeShown);
        Assert.Equal(1, rig.Timer.Ring.Fraction);
        Assert.Equal(Peek.None, rig.M.Peeking);            // open: no bubble yet
        rig.Click(rig.Centre(rig.Timer.MoreButton));      // +1 min runs it again
        Assert.Equal(TimerState.Running, t.State);
        Assert.Equal(60, t.Total);
    }

    /// The switch on top: Timer ↔ Stopwatch, remembered, cross-fading.
    [AvaloniaFact]
    public void TheSwitchChangesHalves()
    {
        using var rig = new Rig(mode: ClockMode.Stopwatch);
        Assert.IsType<StopwatchView>(rig.ClockTab.Current);
        var sw = rig.ClockTab.Switch;
        rig.Click(rig.At(sw, sw.OptionCentre(1)));
        Assert.Equal(ClockMode.Timer, rig.M.Countdown.Mode);
        rig.Run(rig.Clock.Now + 0.8);
        Assert.IsType<TimerView>(rig.ClockTab.Current);
        rig.Frame().Save(Path.Combine(Out("timer"), "switch-timer.png"), new PngBitmapEncoderOptions());
        // straight after clicking the switch, ↑ reaches the timer (keyboard navigation took it: seen on Windows)
        rig.Key(Avalonia.Input.Key.Up);
        Assert.Equal(360, rig.M.Countdown.Duration);
        // in Timer, Space is the timer's; in Stopwatch, the stopwatch's
        rig.Key(Avalonia.Input.Key.Space);
        Assert.Equal(TimerState.Running, rig.M.Countdown.State);
        Assert.False(rig.M.Stopwatch.Running);
        rig.Click(rig.At(sw, sw.OptionCentre(0)));
        rig.Run(rig.Clock.Now + 0.8);
        Assert.IsType<StopwatchView>(rig.ClockTab.Current);
        rig.Key(Avalonia.Input.Key.Space);
        Assert.True(rig.M.Stopwatch.Running);
    }

    /// Changing Stopwatch ↔ Timer tells the stage (which runs its frames only when told): without it, on Windows the
    /// switch changed but the old half stayed on screen (these tests drive every frame, which hid it).
    [Fact]
    public void ChangingTheModeWakesTheStage()
    {
        var m = new NotchModel();
        var heard = new List<string>();
        m.Changed += w => heard.Add(w);
        m.Countdown.Mode = ClockMode.Timer;
        Assert.Contains("Countdown", heard);
    }

    /// A text field counts as typing only while it can be seen; one left focused on a tab that has gone away doesn't
    /// (it kept the timer's keys from working on Windows). And the timer draws no focus rectangle.
    [AvaloniaFact]
    public void OnlyAVisibleTextFieldIsTyping()
    {
        using var rig = new Rig();
        var timer = rig.Timer;
        var box = timer.LabelBox;
        rig.Click(rig.Centre(box));
        Assert.True(box.IsFocused);
        Assert.True(NotchKeys.IsTyping(box));
        Assert.False(NotchKeys.IsTyping(new TextBox()));            // not on screen
        Assert.False(NotchKeys.IsTyping(rig.Timer.StartButton));     // not a text field
        rig.M.Tab = Tab.Home;                                         // the tab goes away with the field
        rig.Run(rig.Clock.Now + 1.0);
        Assert.False(NotchKeys.IsTyping(box));
        Assert.Null(timer.FocusAdorner);
    }

    // ---------------- the closed pill ----------------

    /// While a timer runs, Sprout stays on the left and the countdown sits on the right (wider pill), before the
    /// stopwatch; accent in the last ten seconds, dimmed when paused.
    [AvaloniaFact]
    public void TheCountdownInTheClosedPill()
    {
        using var rig = new Rig(open: false);
        var t = rig.M.Countdown;
        rig.M.Stopwatch.Toggle();                          // the stopwatch runs too: the timer comes first
        t.Duration = 300; t.Start();
        var bmp = rig.Run(rig.Clock.Now + 1.6);
        bmp.Save(Path.Combine(Out("timer"), "closed-countdown.png"), new PngBitmapEncoderOptions());
        Assert.True(rig.M.CountingDown);
        Assert.False(rig.M.Timing);
        Assert.True(rig.M.ShowsBuddy);
        Assert.Equal(124, rig.M.Extra);
        Assert.Equal(rig.M.ClosedSize.Width, rig.Stage.CurrentWidth, 0);
        var bar = rig.Stage.GetVisualDescendants().OfType<CollapsedBar>().First();
        Assert.Equal("4:59", bar.CountdownText);
        var px = new Px(bmp, 2);
        Color Brightest()
        {
            var r = bar.CountdownRect; Color best = Colors.Black;
            for (double y = r.Y + 8; y < r.Bottom - 8; y += 0.5)
                for (double x = r.X; x < r.Right; x += 0.5)
                {
                    var q = rig.At(bar, new Point(x, y)); var c = px.At(q.X, q.Y);
                    if (c.R + c.G + c.B > best.R + best.G + best.B) best = c;
                }
            return best;
        }
        var white = Brightest();
        Assert.True(white.R > 200 && white.G > 200 && white.B > 200, $"countdown not near-white: {white}");

        // the last ten seconds: the accent
        rig.Run(rig.Clock.Now + 290);
        bmp = rig.Run(rig.Clock.Now + 0.5);
        px = new Px(bmp, 2);
        bmp.Save(Path.Combine(Out("timer"), "closed-last-seconds.png"), new PngBitmapEncoderOptions());
        var warm = Brightest();
        Assert.True(Px.Dist(warm, LT.AccentOf(Prefs.Shared.Accent)) < 90, $"last seconds not the accent: {warm}");

        // paused: dimmed
        t.Pause();
        bmp = rig.Run(rig.Clock.Now + 0.5);
        px = new Px(bmp, 2);
        var dim = Brightest();
        Assert.True(dim.R < 140 && dim.G < 140, $"paused countdown not dimmed: {dim}");
        bmp.Save(Path.Combine(Out("timer"), "closed-paused.png"), new PngBitmapEncoderOptions());
        rig.M.Stopwatch.Reset();
    }

    // ---------------- the bubble ----------------

    /// It runs out with the notch closed: the pill swells into "Time's up" (Sprout surprised, the bell), +1 min and
    /// Done; left alone 150 s it clears.
    [AvaloniaFact]
    public void TimesUpBubble()
    {
        using var rig = new Rig(open: false);
        var t = rig.M.Countdown;
        t.QuickStart(60);
        rig.Run(rig.Clock.Now + 60.1);
        Assert.Equal(TimerState.Finished, t.State);
        Assert.Equal(Peek.TimerDone, rig.M.Peeking);
        var bmp = rig.Run(rig.Clock.Now + 1.0);
        bmp.Save(Path.Combine(Out("timer"), "bubble.png"), new PngBitmapEncoderOptions());
        var peek = rig.Stage.Peek;
        Assert.Equal("Time's up", peek.Title);
        Assert.Equal("Your 1 min timer is done", peek.Detail);
        Assert.True(peek.Bell.IsVisible);
        Assert.True(peek.PlusMinuteButton.IsVisible && peek.TimerDoneButton.IsVisible);
        Assert.False(peek.DrankButton.IsVisible);
        Assert.Equal(Sprout.SproutMood.Surprised, peek.Sprout.Source!(rig.Clock.Now).Mood);
        Assert.Equal(rig.M.PeekSize.Width, rig.Stage.CurrentWidth, 0);
        // the bell swings (in its first 0.6 s of every 1.7 s), in the accent
        var (lift, turn) = peek.Bell.Pose(rig.Clock.Now - ((rig.Clock.Now) % BellView.Period) + 0.3);
        Assert.True(lift > 1 || Math.Abs(turn) > 0.05);

        // Done clears it
        peek.TimerDoneButton.Press();
        Assert.Equal(TimerState.Idle, t.State);
        Assert.Equal(Peek.None, rig.M.Peeking);

        // with a label, the bubble says it; left alone it clears after 150 s
        t.Label = "Tea is ready";
        t.QuickStart(60);
        rig.Run(rig.Clock.Now + 60.1);
        Assert.Equal("Tea is ready", rig.Stage.Peek.Detail);
        rig.Run(rig.Clock.Now + 151);
        Assert.Equal(Peek.None, rig.M.Peeking);
        Assert.Equal(TimerState.Idle, t.State);

        // +1 min restarts it for a minute
        t.QuickStart(60);
        rig.Run(rig.Clock.Now + 60.1);
        rig.Stage.Peek.PlusMinuteButton.Press();
        Assert.Equal(TimerState.Running, t.State);
        Assert.Equal(60, t.Total);
        Assert.Equal(Peek.None, rig.M.Peeking);
    }

    /// It ran out with the notch open: the bubble waits until the notch has closed; opening the notch on the bubble
    /// goes straight to the timer.
    [AvaloniaFact]
    public void FinishedWhileOpenThenOpeningGoesToTheTimer()
    {
        using var rig = new Rig(mode: ClockMode.Stopwatch);
        rig.M.Tab = Tab.Home;
        var t = rig.M.Countdown;
        t.QuickStart(60);
        rig.Run(rig.Clock.Now + 60.1);
        Assert.Equal(TimerState.Finished, t.State);
        Assert.Equal(Peek.None, rig.M.Peeking);
        rig.M.Expanded = false;
        rig.Run(rig.Clock.Now + 0.4);
        Assert.Equal(Peek.None, rig.M.Peeking);            // the close plays first
        rig.Run(rig.Clock.Now + 0.4);
        Assert.Equal(Peek.TimerDone, rig.M.Peeking);
        var tracker = new HoverTracker(rig.M, rig.Clock);
        tracker.Expand();
        Assert.True(rig.M.Expanded);
        Assert.Equal(Tab.Stopwatch, rig.M.Tab);
        Assert.Equal(ClockMode.Timer, t.Mode);
        rig.Run(rig.Clock.Now + 1.0);
        Assert.Equal("Finished", rig.Timer.Showing);
        rig.Frame().Save(Path.Combine(Out("timer"), "opened-on-finished.png"), new PngBitmapEncoderOptions());
    }

    // ---------------- motion ----------------

    /// Frame by frame at 120 Hz: Start (setting → ring), the switch (Stopwatch → Timer) and the closed countdown
    /// rolling over a second. No pops.
    [AvaloniaTheory]
    [InlineData("start")] [InlineData("switch")] [InlineData("roll")]
    public void TimerMovesWithoutPops(string what)
    {
        using var rig = new Rig(open: what != "roll", mode: what == "switch" ? ClockMode.Stopwatch : ClockMode.Timer);
        var t = rig.M.Countdown;
        Rect area;
        if (what == "roll")
        {
            t.Duration = 300; t.Start();
            rig.Run(rig.Clock.Now + 1.5);
            var bar = rig.Stage.GetVisualDescendants().OfType<CollapsedBar>().First();
            var r = bar.CountdownRect;
            var tl = rig.At(bar, r.TopLeft); area = new Rect(tl.X - 2, tl.Y, r.Width + 4, r.Height);
            // step to just before the next whole second
            double next = Math.Ceiling(rig.Clock.Now - 1.1) + 1.1 - 0.05;
            rig.Run(next);
        }
        else
        {
            area = new Rect(98, 46 + 46, 624, 184);
            if (what == "start") t.Start(); else rig.M.Countdown.Mode = ClockMode.Timer;
        }
        Px? prev = null;
        var jumps = new List<double>();
        for (int i = 0; i < 72; i++)
        {
            rig.Step(rig.Clock.Now + 1 / 120.0);
            var px = new Px(rig.Frame(), 2);
            if (prev is not null)
            {
                double changed = 0; int n = 0;
                double step = what == "roll" ? 0.5 : 3;
                // the roll's figures move less than a pixel a frame near its end: count how much the pixels change
                // (a count of pixels past a threshold flickers 0 / 5 % there from anti-aliasing alone)
                for (double y = area.Y; y < area.Bottom; y += step) for (double x = area.X; x < area.Right; x += step)
                {
                    n++; int d = Px.Dist(px.At(x, y), prev.At(x, y));
                    changed += what == "roll" ? d / 765.0 : d > 40 ? 1 : 0;
                }
                jumps.Add(changed / n);
            }
            prev = px;
        }
        File.WriteAllText(Path.Combine(Out("timer-motion"), what + ".txt"), string.Join("\n", jumps.Select(j => j.ToString("0.0000"))));
        Assert.True(jumps.Sum() > (what == "roll" ? 0.01 : 0.05), "nothing moved");
        double floor = what == "roll" ? 0.25 * jumps.Max() : 0.02;
        for (int i = 0; i < jumps.Count; i++)
        {
            double around = Math.Max(i > 0 ? jumps[i - 1] : 0, i + 1 < jumps.Count ? jumps[i + 1] : 0);
            Assert.False(jumps[i] > floor && jumps[i] > 2.5 * around, $"a pop at frame {i + 2}: {jumps[i]:P2} (around {around:P2})");
        }
    }
}

/// The pop check on the roll catches a real snap: the same figures changed with no roll jump in one frame.
public class TimerRollNegativeControl
{
    [AvaloniaFact]
    public void ASnapIsCaught()
    {
        var clock = new ManualClock { Now = 0 };
        var roll = new RollText(12, FontWeight.SemiBold);
        roll.Set("4:59", 0, animate: false);
        var jumps = new List<double>();
        Px? prev = null;
        for (int i = 0; i < 40; i++)
        {
            double now = i / 120.0;
            // frame 20: the text changes without animating (a snap)
            if (i == 20) roll.Set("4:58", now, animate: false);
            var c = new RollCanvas(roll, now) { Width = 60, Height = 28 };
            var w = new Window { Width = 60, Height = 28, Content = c, Background = Brushes.Black };
            w.Show(); w.SetRenderScaling(2);
            Dispatcher.UIThread.RunJobs();
            var px = new Px(w.CaptureRenderedFrame()!, 2);
            w.Close();
            if (prev is not null)
            {
                double changed = 0; int n = 0;
                for (double y = 0; y < 28; y += 0.5) for (double x = 0; x < 60; x += 0.5) { n++; changed += Px.Dist(px.At(x, y), prev.At(x, y)) / 765.0; }
                jumps.Add(changed / n);
            }
            prev = px;
        }
        double floor = 0.25 * jumps.Max();
        bool caught = Enumerable.Range(0, jumps.Count).Any(i =>
            jumps[i] > floor && jumps[i] > 2.5 * Math.Max(i > 0 ? jumps[i - 1] : 0, i + 1 < jumps.Count ? jumps[i + 1] : 0));
        Assert.True(caught, "a snap went unnoticed");
    }

    sealed class RollCanvas : Control
    {
        private readonly RollText _r; private readonly double _now;
        public RollCanvas(RollText r, double now) { _r = r; _now = now; }
        public override void Render(DrawingContext ctx) => _r.Draw(ctx, 10, 14, Colors.White, _now);
    }
}
