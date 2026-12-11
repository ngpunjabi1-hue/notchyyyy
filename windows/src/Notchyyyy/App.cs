using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Themes.Fluent;
using Avalonia.Threading;
using Notchyyyy.Motion;
using Notchyyyy.Notch;
using Notchyyyy.Platform;
using Notchyyyy.Theme;

namespace Notchyyyy;

public static class Program
{
    [STAThread]
    public static void Main(string[] args)
    {
        Theme.Debug.Args = args;
        // first: Velopack's install / update / uninstall hooks (they may run and exit before any window)
        Updates.Updater.RunHooks(args);
        BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
    }

    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>().UsePlatformDetect().WithInterFont().LogToTrace();
}

public sealed class App : Application
{
    public override void Initialize()
    {
        Styles.Add(new FluentTheme());
        RequestedThemeVariant = LT.Light ? ThemeVariant.Light : ThemeVariant.Dark;
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime d)
            d.MainWindow = new Shell().Window;
        base.OnFrameworkInitializationCompleted();
    }
}

/// <summary>Builds the notch and its window, runs the hover tracker, and handles the debug flags.</summary>
public sealed class Shell
{
    /// The stage (the overlay's content) for the edge in use: room for the open body, the tab bar and hover zones.
    public Size StageSize => NotchGeometry.StageFor(Model.Edge);

    public NotchModel Model { get; } = new();
    public IClock Clock { get; } = new SystemClock();
    public NotchStage Stage { get; }
    public HoverTracker Tracker { get; }
    public Window Window { get; }
    /// When each pointer tick ran (self-tests read it to report timer health).
    public List<double> TickTimes { get; } = new();
    /// Set by self-tests: stands in for the real pointer, in the notch's own frame (along its edge, depth from it).
    public Point? FakePointer { get; set; }
    public bool UseFakePointer { get; set; }

    private readonly IPointerSource _pointer = PointerSources.ForThisOS();
    /// On this Mac the top of the screen is under the hardware notch, so the app shows itself in a framed
    /// stand-in for a Windows desktop instead (`--preview`, the default on macOS; `--overlay` forces the real thing).
    private readonly bool _preview = Theme.Debug.Has("--preview") || (!OperatingSystem.IsWindows() && !Theme.Debug.Has("--overlay"));

    public Shell()
    {
        // what's playing: Windows' media sessions; the demo track with `--demo` (and nothing on the Mac preview otherwise)
        Media.IMediaSource source = Theme.Debug.Has("--demo") ? new Media.DemoMediaSource()
            : Theme.Debug.Has("--no-media") ? new Media.NoMediaSource()
#if WINDOWS
            : new Platform.SmtcSource();
#else
            : new Media.NoMediaSource();
#endif
        Stage = new NotchStage(Model, Clock) { Width = StageSize.Width, Height = StageSize.Height };
        Model.Media.Start(source);
        // the clipboard: Windows' own (copies are watched from launch); on the Mac preview, samples with --sample
        Model.Clips.Start(OperatingSystem.IsWindows()
            ? new Platform.WinClipboard(() => Window?.TryGetPlatformHandle()?.Handle ?? IntPtr.Zero)
            : new Clipboard.MemoryClipboard());
        // apps: the Start menu on Windows; a stand-in list on the Mac preview
        Model.Apps.Start(OperatingSystem.IsWindows() ? new Platform.WinApps() : new Apps.SampleCatalog());
        // CPU, GPU, memory, storage: Windows' own counters (a calm stand-in on the Mac preview)
        Model.System.Start(OperatingSystem.IsWindows() ? new Platform.WinSystem() : new SystemInfo.SampleSystem());
        // task reminders: Windows notifications (remembered only, on the Mac preview)
#if WINDOWS
        Model.Tasks.Start(new Platform.WinReminders());
#else
        Model.Tasks.Start(new Today.MemoryReminders());
#endif
        // Grayscale text smoothing, as on the Mac: Windows' default sub-pixel (ClearType) smoothing left red/blue
        // fringes on the text (seen on the Windows runner), and fringes turn into halos when text fades over a transparent window.
        TextOptions.SetTextRenderingMode(Stage, TextRenderingMode.Antialias);
        Tracker = new HoverTracker(Model, Clock);
        Window = _preview ? MakePreview() : MakeOverlay();
        Tracker.SetInteractive = on =>
        {
            if (_preview) return;
            Overlay.SetClickThrough(Window, !on);
            if (on) Overlay.RememberForeground(Window);
            // once the close has finished (re-activating mid-animation caused ghosting on the Mac)
            else DispatcherTimer.RunOnce(() => { if (!Model.Expanded) Overlay.ReturnForeground(Window); }, TimeSpan.FromSeconds(0.45));
        };

        Stage.Pill.Close = Tracker.Collapse;
        AppsView.Collapse = Tracker.Collapse;
        Prefs.Shared.Changed += name =>
        {
            if (name == nameof(Prefs.Appearance) && Application.Current is { } app)
                app.RequestedThemeVariant = LT.Light ? ThemeVariant.Light : ThemeVariant.Dark;
            if (name == nameof(Prefs.UserName)) Model.UserName = Prefs.Shared.UserName;
            if (name == nameof(Prefs.Edge)) ChangeEdge();
            Stage.ApplySetting(name);
        };
        // Screenshot / Record on Home: close the notch so it isn't in the shot, then open Windows' own Snipping Tool
        HomeView.Capture = video =>
        {
            Tracker.Collapse();
            DispatcherTimer.RunOnce(() => Platform.Capture.Start(video), TimeSpan.FromSeconds(0.4));
        };
        NotchKeys.Attach(Window, Model, Tracker.Collapse);
        Window.Opened += (_, _) =>
        {
            DispatcherTimer.Run(() =>
            {
                if (UseFakePointer && TickTimes.Count < 4000) TickTimes.Add(Clock.Now);
                // the pointer on the stage, and in the notch's own frame (what the hover zones are made of)
                var onStage = UseFakePointer ? (FakePointer is { } f ? Stage.Geometry.ToStage(f.X, f.Y) : null) : _pointer.Read(Stage);
                var p = UseFakePointer ? FakePointer : onStage is { } sp ? Stage.Geometry.ToNotch(sp) : null;
                Model.Countdown.Check(Clock.Now);   // a timer that has run out finishes (and says so)
                Model.TickPeek(Clock.Now);      // a bubble left alone tucks itself away
                Tracker.Tick(p);
                LookAt(onStage, p);
                return true;
            }, TimeSpan.FromMilliseconds(16), DispatcherPriority.Input);
            StartStep11();
            DebugHarness.Start(this);
        };
    }

    public Sprout.Senses? Senses { get; private set; }

    /// Sprout's senses, water reminders and the first-run setup.
    private void StartStep11()
    {
        // Sprout's senses (typing pace, stepping away) run only while it lives in the notch
#if WINDOWS
        Sprout.ISenseSource src = new Platform.WinSenses();
#else
        Sprout.ISenseSource src = new Sprout.NoSenses();
#endif
        Senses = new Sprout.Senses(Model.Buddy, Clock, src);
        if (Prefs.Shared.Buddy) Senses.Start();
        Prefs.Shared.Changed += name => { if (name == nameof(Prefs.Buddy)) { if (Prefs.Shared.Buddy) Senses.Start(); else Senses.Stop(); } };

        // the battery, as Sprout feels it (low: tired; just plugged in: a bolt): Windows' power status every 2 s
#if WINDOWS
        Model.Battery.Source = new Sprout.WinBattery();
#endif
        Model.Battery.Clock = Clock;
        Model.Battery.Poll();
        Theme.Debug.Log($"battery: {(Model.Battery.Level is { } lv ? $"{lv:P0}, {(Model.Battery.OnPower ? "on power" : "on battery")}" : "none")}");
        DispatcherTimer.Run(() => { Model.Battery.Poll(); return true; }, TimeSpan.FromSeconds(2));

        // water: checked three times a minute; the bubble shows only while the notch is closed
        DispatcherTimer.Run(() => { MaybeRemind(); return true; }, TimeSpan.FromSeconds(20));
        // the heads-up ring in the minute before a reminder
        bool soon = Model.Water.DueSoon;
        DispatcherTimer.Run(() => { if (Model.Water.DueSoon != soon) { soon = !soon; Model.Notify("Water"); } return true; }, TimeSpan.FromSeconds(2));
        Model.Water.Changed += _ => Model.Notify("Water");
        if (Theme.Debug.Has("--peek")) DispatcherTimer.RunOnce(Remind, TimeSpan.FromSeconds(1.5));

        // updates: install only when nobody is using the notch
        var updater = new Updates.Updater
        {
            IsIdle = () => !Model.Expanded && !Model.Hovering && Model.Peeking == Notch.Peek.None && !Model.Stopwatch.Running,
        };
        Model.Updater = updater;
        updater.Changed += _ => Model.Notify("Update");
        bool wasAway = false;
        Senses.Changed += () => { if (Model.Buddy.Away && !wasAway) updater.SteppedAway(); wasAway = Model.Buddy.Away; };
        updater.Start();
        // after an update: a small bubble says so (once)
        var from = Updates.Updater.UpdatedFrom();
        if ((from is not null && Model.Onboarded && !Theme.Debug.Sample) || Theme.Debug.Has("--peek-updated"))
            DispatcherTimer.RunOnce(() => Model.ShowPeek(Notch.Peek.Updated, Clock.Now, 4), TimeSpan.FromSeconds(1.5));
        if (from is not null && Theme.Debug.Value("--update-log") is { } ul)
            try { File.AppendAllText(ul, $"{DateTime.Now:HH:mm:ss} running {Updates.Updater.CurrentVersion} after an update from {from}{Environment.NewLine}"); } catch { }

        // timers: a soft chime, up to three times 1.5 s apart, unless it's dealt with first (the bubble is the
        // model's). One that ran out while Notchyyyy was closed says so shortly after launch.
        Model.Countdown.Finished += ChimeTimer;
        if (Model.Countdown.State == Today.TimerState.Finished)
            DispatcherTimer.RunOnce(() => { ChimeTimer(); Model.ShowTimerDone(Clock.Now); }, TimeSpan.FromSeconds(1.5));

        // first launch: open on the setup, and stay open until it's finished
        if (!Model.Onboarded && !Theme.Debug.Has("--open"))
        {
            Model.Tab = Tab.Home;
            Model.Pinned = true;
            DispatcherTimer.RunOnce(Tracker.Expand, TimeSpan.FromSeconds(1.2));
        }
    }

    private void ChimeTimer()
    {
        for (int i = 0; i < 3; i++)
            DispatcherTimer.RunOnce(() => { if (Model.Countdown.State == Today.TimerState.Finished) Platform.Chime.Play(); },
                TimeSpan.FromSeconds(0.01 + i * 1.5));
    }

    private void MaybeRemind()
    {
        if (Model.Expanded || Model.Peeking != Notch.Peek.None || !Model.Water.IsDue()) return;
        Remind();
    }

    /// Time for water: the bubble for 40 s; left alone, it asks again 15 minutes later.
    public void Remind()
    {
        Model.Water.Reminded();
        Model.ShowPeek(Notch.Peek.Hydrate, Clock.Now, 40, () => Model.Water.Later(15));
    }

    /// The little Sprout's eyes follow the pointer when it's near the top of the screen (the Mac's track()):
    /// a direction from Sprout, stronger up to 160 pt away, in steps of 1/6 so it doesn't redraw for every pixel.
    private void LookAt(Point? onStage, Point? pointer)
    {
        // the big Sprout on Home follows the pointer anywhere on screen: a direction from between its eyes,
        // stronger the farther away (up to 0.9 × its size)
        if (Model.Expanded && onStage is { } q && Stage.Body.CurrentHome is { } home)
        {
            var e = home.EyesInBody();
            var bodyAt = Stage.Geometry.Place(Model.BodySize).TopLeft;
            double ex = q.X - bodyAt.X, ey = q.Y - bodyAt.Y;     // the pointer in open-body coordinates
            double gx = ex - e.X, gy = ey - e.Y, l = Math.Max(1, Math.Sqrt(gx * gx + gy * gy)), r = Math.Min(1, l / (HomeView.SproutSize * 0.9));
            HomeView.HomeGaze = new Point(gx / l * r, gy / l * r);
        }
        if (Model.Expanded || !Prefs.Shared.Buddy || pointer is not { } p) return;
        // Sprout's centre in the notch's frame (its slot at the start of the pill), and the pointer's direction from
        // it turned back onto the screen (on a side, "along" is down the screen)
        double bx = -(Model.ClosedCore + 12 + Model.Extra) / 2 + 18 + Model.ClosedHeight / 2, by = Model.ClosedHeight / 2;
        var d = Stage.Geometry.DirToStage(p.X - bx, p.Y - by);
        double dx = d.X, dy = d.Y, len = Math.Max(1, Math.Sqrt(dx * dx + dy * dy)), reach = Math.Min(1, len / 160);
        var g = new Point(Math.Round(dx / len * reach * 6) / 6, Math.Round(dy / len * reach * 6) / 6);
        if (g != Model.Buddy.Gaze) { Model.Buddy.Gaze = g; Stage.Kick(); }
    }

    private Window MakeOverlay()
    {
        var w = new Window
        {
            Width = StageSize.Width, Height = StageSize.Height, CanResize = false, ShowInTaskbar = false, Topmost = true,
            WindowDecorations = WindowDecorations.None, ShowActivated = false,
            TransparencyLevelHint = new[] { WindowTransparencyLevel.Transparent },
            Background = Brushes.Transparent, Title = "Notchyyyy",
            WindowStartupLocation = WindowStartupLocation.Manual,
            Content = Stage,
        };
        w.Opened += (_, _) =>
        {
            Overlay.Prepare(w);
            Overlay.SetClickThrough(w, true);
            Place(w);
        };
        return w;
    }

    /// The overlay on its edge: at the top, centred on the screen's top; on a side, flush with that edge and centred
    /// in the work area (clear of the taskbar).
    private void Place(Window w)
    {
        if (w.Screens.Primary is not { } s) return;
        var size = StageSize;
        int pw = (int)Math.Round(size.Width * s.Scaling), ph = (int)Math.Round(size.Height * s.Scaling);
        var b = s.Bounds; var wa = s.WorkingArea;
        int cy = wa.Y + (wa.Height - ph) / 2;
        w.Position = Model.Edge switch
        {
            NotchEdge.Right => new PixelPoint(b.X + b.Width - pw, cy),
            NotchEdge.Left => new PixelPoint(b.X, cy),
            _ => new PixelPoint(b.X + (b.Width - pw) / 2, b.Y),
        };
    }

    /// Another edge chosen in Settings: the notch closes first (so the open panel never jumps away from under the
    /// pointer), then moves to the new edge.
    private void ChangeEdge()
    {
        bool open = Model.Expanded;
        if (open) { Model.Pinned = false; Tracker.Collapse(); }
        DispatcherTimer.RunOnce(() => { Model.Edge = Prefs.Shared.Edge; MoveToEdge(); }, TimeSpan.FromSeconds(open ? 0.45 : 0.01));
    }

    /// The window and the stage take the edge's size and place.
    private void MoveToEdge()
    {
        var size = StageSize;
        Stage.Width = size.Width; Stage.Height = size.Height;
        if (_preview) { PlaceStageInPreview(); return; }
        Window.Width = size.Width; Window.Height = size.Height;
        Place(Window);
    }

    /// The preview (Mac): the stage against the matching edge of the framed stand-in desktop.
    private void PlaceStageInPreview()
    {
        var e = Model.Edge;
        Stage.HorizontalAlignment = e == NotchEdge.Right ? Avalonia.Layout.HorizontalAlignment.Right
            : e == NotchEdge.Left ? Avalonia.Layout.HorizontalAlignment.Left : Avalonia.Layout.HorizontalAlignment.Center;
        Stage.VerticalAlignment = e == NotchEdge.Top ? Avalonia.Layout.VerticalAlignment.Top : Avalonia.Layout.VerticalAlignment.Center;
    }

    private Window MakePreview()
    {
        bool grey = Theme.Debug.Value("--backdrop") == "grey";
        Panel backdrop = new Panel
        {
            Background = grey
                ? new SolidColorBrush(Color.FromRgb(128, 128, 128))
                : new LinearGradientBrush
                {
                    StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
                    EndPoint = new RelativePoint(1, 1, RelativeUnit.Relative),
                    GradientStops =
                    {
                        new GradientStop(Color.FromRgb(0x9c, 0xb8, 0xd8), 0),
                        new GradientStop(Color.FromRgb(0x5a, 0x7f, 0xb4), 0.55),
                        new GradientStop(Color.FromRgb(0x2e, 0x4a, 0x7c), 1),
                    },
                },
        };
        PlaceStageInPreview();
        var root = new Grid { Children = { backdrop, Stage } };
        return new Window
        {
            Width = 1100, Height = 560, CanResize = false, Title = "Notchyyyy — Windows preview",
            WindowStartupLocation = WindowStartupLocation.CenterScreen,
            Background = Brushes.Black, Content = root,
        };
    }
}
