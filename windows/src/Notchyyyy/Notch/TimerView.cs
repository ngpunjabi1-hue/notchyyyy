using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Notchyyyy.Motion;
using Notchyyyy.Theme;
using Notchyyyy.Today;

namespace Notchyyyy.Notch;

/// <summary>
/// The Stopwatch tab (the Mac's ClockView, 1.7): a "Stopwatch | Timer" switch on top (remembered), and the chosen
/// one under it, cross-fading when it changes.
/// </summary>
public sealed class ClockView : Grid
{
    private readonly NotchModel _m;
    private readonly IClock _clock;
    private readonly Segmented<ClockMode> _switch;
    private readonly BlurSwap _content = new();
    private readonly StopwatchView _stopwatch;
    private readonly TimerView _timer;

    public ClockView(NotchModel m, IClock clock)
    {
        _m = m; _clock = clock;
        RowDefinitions = new RowDefinitions("Auto,14,*");
        _switch = new Segmented<ClockMode>(clock, new[] { ClockMode.Stopwatch, ClockMode.Timer },
            o => o == ClockMode.Stopwatch ? "Stopwatch" : "Timer", () => m.Countdown.Mode, v => m.Countdown.Mode = v)
        { HorizontalAlignment = HorizontalAlignment.Left };
        Children.Add(_switch);
        _stopwatch = new StopwatchView(m, clock);
        _timer = new TimerView(m, clock);
        SetRow(_content, 2);
        Children.Add(_content);
        _content.Show(m.Countdown.Mode == ClockMode.Timer ? _timer : _stopwatch, clock.Now, animate: false);
    }

    public Segmented<ClockMode> Switch => _switch;
    public StopwatchView Stopwatch => _stopwatch;
    public TimerView Timer => _timer;
    /// The half on show (the other may still be fading out).
    public Control? Current => _content.Current;

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _m.Countdown.Changed += OnChanged;
        // the mode may have changed while the tab was away (opening on a finished timer goes to Timer)
        Sync(animate: false);
    }
    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e) { base.OnDetachedFromVisualTree(e); _m.Countdown.Changed -= OnChanged; }

    private void OnChanged(string what) { if (what == "Mode") Sync(animate: true); }

    private void Sync(bool animate)
    {
        Control want = _m.Countdown.Mode == ClockMode.Timer ? _timer : _stopwatch;
        _switch.Refresh();
        if (!ReferenceEquals(_content.Current, want)) _content.Show(want, _clock.Now, animate);
    }

    public bool Animating(double now) => _content.Animating(now) || _timer.Animating(now);
    public void Update(double now) { _content.Update(now); _timer.Update(now); }

    /// Space, L, R (and ↑ ↓ for the timer) while the tab shows.
    public static bool HandleKey(NotchModel m, Key key) =>
        m.Countdown.Mode == ClockMode.Timer ? TimerView.HandleKey(m.Countdown, key) : StopwatchView.HandleKey(m.Stopwatch, key);
}

/// <summary>
/// The timer (the Mac's TimerView). Idle: the big MM:SS with a soft chevron above and below the minutes (±1 min)
/// and the seconds (±5 s), Start, and on the right the quick starts and "What's it for?". Running: a ring that empties
/// as time passes, the time left inside rolling down, Cancel and Pause / Resume (or +1 min and Done once it's run
/// out), and on the right the label, when it ends, and Add time.
/// </summary>
public sealed class TimerView : Grid
{
    private readonly Countdown _t;
    private readonly IClock _clock;
    private readonly BlurSwap _left = new(), _side = new();
    private readonly StackPanel _idle, _counting, _finished, _idleSide;
    private readonly Grid _countingSide;
    private readonly DurationPart _minutes, _seconds;
    private readonly RoundAction _start, _cancel, _pause, _more, _done;
    private readonly TimerRing _ring, _doneRing;
    private readonly TextBox _label;
    private readonly TextBlock _title, _status, _addTitle;
    private readonly StackPanel _addRow;
    private readonly List<PresetChip> _presets = new();

    public TimerView(NotchModel m, IClock clock)
    {
        _t = m.Countdown; _clock = clock;
        ColumnDefinitions = new ColumnDefinitions("*,28,196");
        Focusable = true;   // Enter / Esc in the label hand the keys back here
        FocusAdorner = null;   // no focus rectangle round the whole timer (Windows drew one)

        // ---- idle: the time to set, and Start ----
        _minutes = new DurationPart(clock, () => (int)_t.Duration / 60, () => _t.Add(60), () => _t.Add(-60));
        _seconds = new DurationPart(clock, () => (int)_t.Duration % 60,
            () => { int s = (int)_t.Duration % 60; _t.Add(s >= 55 ? 60 - s : 5); },
            () => { int s = (int)_t.Duration % 60; _t.Add(s >= 5 ? -5 : -s); });
        var colon = new TextBlock
        {
            Text = ":", FontFamily = LT.Ui, FontSize = LT.TextSize(50), FontWeight = FontWeight.Light, Foreground = new SolidColorBrush(LT.Faint),
            VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 0, 6),
        };
        var editor = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 2, HorizontalAlignment = HorizontalAlignment.Center, Children = { _minutes, colon, _seconds } };
        _start = new RoundAction(clock, "Start", LT.Green, () => _t.Start(), 84, 34);
        _idle = Column(editor, Buttons(_start));

        // ---- counting (running or paused) and finished: the ring, and its buttons ----
        _ring = new TimerRing(_t, clock);
        _cancel = new RoundAction(clock, "Cancel", null, () => _t.Reset(), 84, 34);
        _pause = new RoundAction(clock, "Pause", Orange, () => { if (_t.State == TimerState.Running) _t.Pause(); else _t.Resume(); }, 84, 34);
        _counting = Column(_ring, Buttons(_cancel, _pause));
        _doneRing = new TimerRing(_t, clock);
        _more = new RoundAction(clock, "+1 min", null, () => _t.Add(60), 84, 34);
        _done = new RoundAction(clock, "Done", LT.AccentColor, () => _t.Reset(), 84, 34);
        _finished = Column(_doneRing, Buttons(_more, _done));
        _left.HorizontalAlignment = HorizontalAlignment.Stretch;
        Children.Add(_left);

        // ---- the right column, idle: quick starts and the label ----
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,6,*"), RowDefinitions = new RowDefinitions("28,6,28,6,28,6,28") };
        for (int i = 0; i < Countdown.Presets.Length; i++)
        {
            double p = Countdown.Presets[i];
            var chip = new PresetChip(clock, Countdown.Spoken(p), () => _t.QuickStart(p));
            SetColumn(chip, i % 2 * 2); SetRow(chip, i / 2 * 2);
            grid.Children.Add(chip);
            _presets.Add(chip);
        }
        _label = Fields.Quiet(new TextBox
        {
            PlaceholderText = "What's it for?", Height = 30, MinHeight = 30, FontFamily = LT.Ui, FontSize = LT.TextSize(12),
            CornerRadius = new CornerRadius(8), Padding = new Thickness(10, 5, 10, 5), VerticalContentAlignment = VerticalAlignment.Center,
            Text = _t.Label, Margin = new Thickness(0, 2, 0, 0),
        });
        _label.TextChanged += (_, _) => _t.Label = _label.Text ?? "";
        // Enter or Esc while typing: done with the label, the keys go back to the timer
        _label.KeyDown += (_, e) => { if (e.Key is Key.Enter or Key.Escape) { Focus(); e.Handled = true; } };
        _idleSide = new StackPanel { Spacing = 10, Children = { Caption("Quick start"), grid, _label } };

        // ---- the right column while counting: what it's for, when it ends, Add time, the keys ----
        _title = new TextBlock { FontFamily = LT.Ui, FontSize = LT.TextSize(14), FontWeight = FontWeight.SemiBold, Foreground = new SolidColorBrush(LT.Text), TextTrimming = TextTrimming.CharacterEllipsis };
        _status = new TextBlock { FontFamily = LT.Ui, FontSize = LT.TextSize(11.5), Foreground = new SolidColorBrush(LT.Muted) };
        _addTitle = Caption("Add time");
        _addTitle.Margin = new Thickness(0, 8, 0, 0);
        var plus1 = new PresetChip(clock, "+1 min", () => _t.Add(60));
        var plus5 = new PresetChip(clock, "+5 min", () => _t.Add(300));
        var addGrid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,6,*"), Height = 28, Children = { plus1 } };
        SetColumn(plus5, 2); addGrid.Children.Add(plus5);
        _addRow = new StackPanel { Children = { addGrid } };
        var hint = new TextBlock { Text = "Space pause / resume · R reset", FontFamily = LT.Ui, FontSize = LT.TextSize(10.5), Foreground = new SolidColorBrush(LT.Faint) };
        var top = new StackPanel { Spacing = 10, Children = { new StackPanel { Spacing = 3, Children = { _title, _status } }, _addTitle, _addRow } };
        _countingSide = new Grid { RowDefinitions = new RowDefinitions("Auto,*,Auto"), Children = { top } };
        SetRow(hint, 2); _countingSide.Children.Add(hint);
        SetColumn(_side, 2);
        Children.Add(_side);

        Refresh(animate: false);
    }

    private static readonly Color Orange = Color.FromRgb(242, 158, 56);   // the Mac's Pause (0.95, 0.62, 0.22)

    private static StackPanel Column(Control top, Control buttons) => new()
    {
        Spacing = 16, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Children = { top, buttons },
    };
    private static StackPanel Buttons(params Control[] b)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12, HorizontalAlignment = HorizontalAlignment.Center };
        foreach (var c in b) row.Children.Add(c);
        return row;
    }
    private static TextBlock Caption(string s) => new() { Text = s, FontFamily = LT.Ui, FontSize = LT.TextSize(11), FontWeight = FontWeight.Medium, Foreground = new SolidColorBrush(LT.Faint) };

    // probes for the tests and the self-test
    public DurationPart Minutes => _minutes;
    public DurationPart Seconds => _seconds;
    public RoundAction StartButton => _start;
    public RoundAction CancelButton => _cancel;
    public RoundAction PauseButton => _pause;
    public RoundAction MoreButton => _more;
    public RoundAction DoneButton => _done;
    public TimerRing Ring => _t.State == TimerState.Finished ? _doneRing : _ring;
    public TextBox LabelBox => _label;
    public IReadOnlyList<PresetChip> Presets => _presets;
    public string TitleText => _title.Text ?? "";
    public string StatusText => _status.Text ?? "";
    public bool AddTimeShown => _addRow.IsVisible;
    /// What's on show: "Idle", "Counting" or "Finished".
    public string Showing => ReferenceEquals(_left.Current, _idle) ? "Idle" : ReferenceEquals(_left.Current, _finished) ? "Finished" : "Counting";

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e) { base.OnAttachedToVisualTree(e); _t.Changed += OnChanged; Refresh(animate: false); }
    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e) { base.OnDetachedFromVisualTree(e); _t.Changed -= OnChanged; }

    private void OnChanged(string what) { if (what is "State" or "Added" or "Duration" or "Label") Refresh(animate: what == "State"); }

    private void Refresh(bool animate)
    {
        double now = _clock.Now;
        var s = _t.State;
        Control left = s switch { TimerState.Idle => _idle, TimerState.Finished => _finished, _ => _counting };
        if (!ReferenceEquals(_left.Current, left)) _left.Show(left, now, animate);
        Control side = s == TimerState.Idle ? _idleSide : _countingSide;
        if (!ReferenceEquals(_side.Current, side)) _side.Show(side, now, animate);

        _start.Set("Start", LT.Green, _t.Duration >= 1);
        _pause.Set(s == TimerState.Paused ? "Resume" : "Pause", s == TimerState.Paused ? LT.Green : Orange, true);
        _minutes.Refresh(now); _seconds.Refresh(now);
        if ((_label.Text ?? "") != _t.Label) _label.Text = _t.Label;

        _title.Text = _t.Label.Length == 0 ? Countdown.Spoken(_t.Total) + " timer" : _t.Label;
        _status.Text = s switch
        {
            TimerState.Running => "Ends at " + (_t.EndsAt(now) ?? Wall.Now()).ToString("t", CultureInfo.CurrentCulture),
            TimerState.Paused => "Paused",
            _ => "Time's up",
        };
        _status.Foreground = new SolidColorBrush(s == TimerState.Finished ? LT.AccentColor : LT.Muted);
        _addTitle.IsVisible = _addRow.IsVisible = _t.Counting;
        _ring.Refresh(); _doneRing.Refresh();
    }

    public bool Animating(double now) => _left.Animating(now) || _side.Animating(now);
    public void Update(double now) { _left.Update(now); _side.Update(now); }

    /// Space start / pause / resume (or clear a finished timer), R reset, ↑ ↓ a minute more or less while setting.
    public static bool HandleKey(Countdown t, Key key)
    {
        switch (key)
        {
            case Key.Space: t.Toggle(); return true;
            case Key.R: t.Reset(); return true;
            case Key.Up: if (t.State == TimerState.Idle) t.Add(60); return true;
            case Key.Down: if (t.State == TimerState.Idle) t.Add(-60); return true;
            default: return false;
        }
    }
}

/// <summary>
/// The minutes or the seconds while setting a timer (the Mac's DurationEditor.Part): two figures, 50 pt light, with
/// a soft chevron above (more) and below (less). The chevrons brighten when the pointer is over the part; the
/// figures roll up or down as the value changes.
/// </summary>
public sealed class DurationPart : SpringControl
{
    private readonly Func<int> _value;
    private readonly Action _up, _down;
    private readonly SpringValue _over, _overUp, _overDown;
    private readonly RollText _digits = new(LT.TextSize(50), FontWeight.Light);
    private int _shown = -1;
    private const double ChevronH = 18, ChevronW = 56;

    public DurationPart(IClock clock, Func<int> value, Action up, Action down) : base(clock)
    {
        _value = value; _up = up; _down = down;
        _over = Spring(0); _overUp = Spring(0); _overDown = Spring(0);
        Width = Math.Max(ChevronW, _digits.Width("00") + 4);
        Height = ChevronH + DigitsH + ChevronH;
        Cursor = new Cursor(StandardCursorType.Hand);
        Refresh(clock.Now, animate: false);
    }
    private double DigitsH => Math.Round(_digits.Height * 0.92);

    public string Text => _digits.Text;
    public Rect UpRect => new(Bounds.Width / 2 - ChevronW / 2, 0, ChevronW, ChevronH);
    public Rect DownRect => new(Bounds.Width / 2 - ChevronW / 2, Bounds.Height - ChevronH, ChevronW, ChevronH);
    public void Up() => _up();
    public void Down() => _down();

    public void Refresh(double now, bool animate = true)
    {
        int v = _value();
        if (v == _shown) return;
        int dir = _shown < 0 || v > _shown ? 1 : -1;
        _shown = v;
        _digits.Set(v.ToString("00"), now, dir, animate);
        Animate();
        RollOn();
    }
    // keep drawing while the figures roll (they aren't springs)
    private void RollOn()
    {
        if (TopLevel.GetTopLevel(this) is not { } top) return;
        top.RequestAnimationFrame(_ => { InvalidateVisual(); if (_digits.Rolling(Now)) RollOn(); });
    }

    protected override void OnPointerEntered(PointerEventArgs e) { base.OnPointerEntered(e); Go(_over, 1, LT.Hover); }
    protected override void OnPointerExited(PointerEventArgs e) { base.OnPointerExited(e); Go(_over, 0, LT.Hover); Go(_overUp, 0, LT.Hover); Go(_overDown, 0, LT.Hover); }
    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        var p = e.GetPosition(this);
        Go(_overUp, UpRect.Contains(p) ? 1 : 0, LT.Hover);
        Go(_overDown, DownRect.Contains(p) ? 1 : 0, LT.Hover);
    }
    protected override void OnPointerPressed(PointerPressedEventArgs e) { base.OnPointerPressed(e); e.Handled = true; }
    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        var p = e.GetPosition(this);
        if (UpRect.Inflate(2).Contains(p)) _up();
        else if (DownRect.Inflate(2).Contains(p)) _down();
    }

    public override void Render(DrawingContext ctx)
    {
        double over = V(_over.Value(Now)), a = 0.35 + 0.65 * over;
        Chevron(ctx, UpRect, IconKind.ChevronUp, V(_overUp.Value(Now)), a);
        Chevron(ctx, DownRect, IconKind.ChevronDown, V(_overDown.Value(Now)), a);
        _digits.Draw(ctx, Bounds.Width / 2 - _digits.Width(_digits.Text) / 2, ChevronH + DigitsH / 2, LT.Text, Now);
    }

    private static void Chevron(DrawingContext ctx, Rect r, IconKind kind, double hot, double a)
    {
        if (hot > 0.004) ctx.DrawRectangle(new SolidColorBrush(LT.Wash.WithOpacity(0.07 * hot * a)), null, r, r.Height / 2, r.Height / 2);
        var c = Mix(LT.Muted, LT.Text, hot).WithOpacity(a);
        Icons.Draw(ctx, kind, r.Center, 13, c);
    }
}

/// <summary>
/// The running timer (the Mac's TimerRing): a 120 pt ring in the accent that empties as the time passes, the time
/// left in the middle (rolling down) with "25 min", "Paused" or "Done" under it. Once it's run out the ring is full
/// and gently pulses.
/// </summary>
public sealed class TimerRing : Control
{
    private readonly Countdown _t;
    private readonly IClock _clock;
    private readonly RollText _big = new(LT.TextSize(30), FontWeight.Light), _hours = new(LT.TextSize(24), FontWeight.Light);
    private bool _ticking;

    public TimerRing(Countdown t, IClock clock) { _t = t; _clock = clock; Width = 120; Height = 120; }

    /// What the ring says this frame (for tests).
    public string Shown { get; private set; } = "";
    public string Caption { get; private set; } = "";
    /// How much of the ring is drawn (1 full, 0 empty).
    public double Fraction { get; private set; }

    public void Refresh() { Opacity = _t.State == TimerState.Paused ? 0.6 : 1; InvalidateVisual(); Schedule(); }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e) { base.OnAttachedToVisualTree(e); Refresh(); }

    /// The next frame, while anything moves (the ring, the pulse, rolling figures). Never invalidates from inside
    /// Render: the frame callback does.
    private void Schedule()
    {
        if (_ticking || TopLevel.GetTopLevel(this) is not { } top) return;
        bool moving = _t.State is TimerState.Running or TimerState.Finished || _big.Rolling(_clock.Now) || _hours.Rolling(_clock.Now);
        if (!moving) return;
        _ticking = true;
        top.RequestAnimationFrame(_ => { _ticking = false; InvalidateVisual(); });
    }

    public override void Render(DrawingContext ctx)
    {
        double now = _clock.Now, left = _t.Remaining(now);
        bool done = _t.State == TimerState.Finished;
        double pulse = done ? 0.5 + 0.5 * Math.Sin(now * 5) : 0;
        var c = new Point(60, 60);
        const double r = 57, w = 6;
        ctx.DrawEllipse(null, new Pen(new SolidColorBrush(LT.Wash.WithOpacity(0.08)), w), c, r, r);
        Fraction = done ? 1 : 1 - _t.Progress(now);
        var ink = done ? LT.AccentColor.WithOpacity(0.55 + 0.45 * pulse) : LT.AccentColor;
        var pen = new Pen(new SolidColorBrush(ink), w, lineCap: PenLineCap.Round);
        if (Fraction >= 0.9999) ctx.DrawEllipse(null, pen, c, r, r);
        else if (Fraction > 0.0005)
        {
            // from the top, clockwise, as far as the time left reaches
            var arc = new StreamGeometry();
            using (var g = arc.Open())
            {
                double end = Fraction * 2 * Math.PI - Math.PI / 2;
                g.BeginFigure(new Point(c.X, c.Y - r), false);
                g.ArcTo(new Point(c.X + r * Math.Cos(end), c.Y + r * Math.Sin(end)), new Size(r, r), 0, Fraction > 0.5, SweepDirection.Clockwise);
                g.EndFigure(false);
            }
            ctx.DrawGeometry(null, pen, arc);
        }

        Shown = Countdown.ClockText(left);
        var roll = left >= 3600 ? _hours : _big;
        roll.Set(Shown, now, -1, changedAt: _t.State == TimerState.Running ? RollText.SecondTurned(now, left) : null);
        Caption = done ? "Done" : _t.State == TimerState.Paused ? "Paused" : Countdown.Spoken(_t.Total);
        var cap = new FormattedText(Caption, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, new Typeface(LT.Ui, FontStyle.Normal, FontWeight.Medium),
            LT.TextSize(10.5), new SolidColorBrush(done ? LT.AccentColor : LT.Faint));
        double th = roll.Height, total = th + 2 + cap.Height, top = 60 - total / 2;
        roll.Draw(ctx, 60 - roll.Width(Shown) / 2, top + th / 2, LT.Text, now);
        ctx.DrawText(cap, new Point(60 - cap.Width / 2, top + th + 2));
        Schedule();
    }
}

/// A quick start or Add time chip (the Mac's PresetChip): quiet text on a faint wash with a hairline, a little
/// brighter under the pointer.
public sealed class PresetChip : SpringControl
{
    private readonly string _title;
    private readonly Action _action;
    private readonly SpringValue _hover;
    public PresetChip(IClock clock, string title, Action action) : base(clock)
    {
        _title = title; _action = action; _hover = Spring(0);
        Height = 28; MinWidth = 40; Cursor = new Cursor(StandardCursorType.Hand);
    }
    public string Title => _title;
    public void Press() => _action();
    protected override void OnPointerEntered(PointerEventArgs e) { base.OnPointerEntered(e); Go(_hover, 1, LT.Hover); }
    protected override void OnPointerExited(PointerEventArgs e) { base.OnPointerExited(e); Go(_hover, 0, LT.Hover); }
    protected override void OnPointerPressed(PointerPressedEventArgs e) { base.OnPointerPressed(e); e.Handled = true; }
    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (new Rect(Bounds.Size).Contains(e.GetPosition(this))) _action();
    }
    public override void Render(DrawingContext ctx)
    {
        double h = V(_hover.Value(Now));
        var r = new Rect(Bounds.Size);
        ctx.DrawRectangle(new SolidColorBrush(LT.Wash.WithOpacity(0.045 + 0.045 * h)), new Pen(new SolidColorBrush(LT.Border), 1), r.Deflate(0.5), 8, 8);
        var t = Text(_title, 11.5, Mix(LT.Muted, LT.Text, h), FontWeight.Medium);
        ctx.DrawText(t, new Point(r.Width / 2 - t.Width / 2, r.Height / 2 - t.Height / 2));
    }
}
