using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Notchyyyy.Motion;
using Notchyyyy.Theme;

namespace Notchyyyy.Notch;

/// <summary>
/// The peek bubble (the Mac's PeekBubble): the closed notch swells a little to say something. Sprout (thirsty, or
/// cheering) and the water ring on top; under them "Time for a sip, Alex · 3 of 8 glasses so far" with Later and
/// Drank, or after a glass "Nice, that's 4 today", or after an update "Updated to 0.2.0", or when a timer runs out
/// "Time's up" with a bouncing bell, +1 min and Done. Always dark: the closed notch is black in either theme.
/// </summary>
public sealed class PeekBubble : Panel
{
    public static readonly Color WaterBlue = Color.FromRgb(107, 189, 255);   // the Mac's SproutPainter.water
    private readonly NotchModel _m;
    private readonly IClock _clock;
    private readonly Sprout.SproutView _sprout;
    private readonly GlassRing _ring;
    private readonly IconView _done;
    private readonly TextBlock _title, _detail;
    private readonly PeekButton _later, _drank, _plusMinute, _timerDone;
    private readonly BellView _bell;
    private readonly Grid _corner;
    private readonly StackPanel _buttons, _words;
    private bool? _side;

    public PeekBubble(NotchModel m, IClock clock)
    {
        _m = m; _clock = clock;
        Width = m.PeekSize.Width; Height = m.PeekSize.Height;
        _sprout = new Sprout.SproutView(clock, 30)
        {
            Fps = 60, IsHitTestVisible = false, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center,
            Source = t => (_m.Peeking switch
            {
                Peek.Cheer or Peek.Updated => global::Notchyyyy.Sprout.SproutMood.Cheer,
                Peek.TimerDone => global::Notchyyyy.Sprout.SproutMood.Surprised,
                _ => global::Notchyyyy.Sprout.SproutMood.Thirsty,
            }, default, false, 1),
        };
        _ring = new GlassRing(clock) { HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
        _done = new IconView(IconKind.CheckCircle, 15, LT.Green) { Width = 16, Height = 16, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
        _bell = new BellView(clock) { HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
        _corner = new Grid { Children = { _ring, _done, _bell } };
        _title = new TextBlock { FontFamily = LT.Ui, FontSize = LT.TextSize(13), FontWeight = FontWeight.SemiBold, Foreground = Brushes.White };
        _detail = new TextBlock { FontFamily = LT.Ui, FontSize = LT.TextSize(11), Foreground = new SolidColorBrush(Color.FromRgb(148, 148, 148)) };
        _later = new PeekButton(clock, "Later", null, false, () => { _m.Water.Later(); _m.EndPeek(); });
        _drank = new PeekButton(clock, "Drank", IconKind.Drop, true, Drank);
        _plusMinute = new PeekButton(clock, "+1 min", null, false, () => { _m.Countdown.Add(60); _m.EndPeek(); });
        _timerDone = new PeekButton(clock, "Done", null, true, () => { _m.Countdown.Reset(); _m.EndPeek(); }) { Tint = LT.AccentOf(Prefs.Shared.Accent) };
        _buttons = new StackPanel { Spacing = 8 };
        _words = new StackPanel { Spacing = 2 };
        Children.Add(new Panel());
        Refresh();
    }

    /// Lays the bubble out for the edge the notch is on: at the top, a strip (Sprout and the ring along the notch,
    /// the words on the left, the buttons on the right); on a side, a portrait card (Sprout at the top with the ring
    /// in its corner, the words centred under it, the buttons stacked full width, the main one first).
    private void LayOut()
    {
        bool side = _m.Edge != NotchEdge.Top;
        if (_side == side) return;
        _side = side;
        foreach (var p in new Panel[] { _corner, _buttons, _words }) p.Children.Clear();
        if (_sprout.Parent is Panel sp) sp.Children.Remove(_sprout);
        if (_corner.Parent is Panel cp) cp.Children.Remove(_corner);
        _corner.Children.AddRange(new Control[] { _ring, _done, _bell });
        _words.Children.AddRange(new Control[] { _title, _detail });
        var align = side ? HorizontalAlignment.Stretch : HorizontalAlignment.Left;
        foreach (var b in new[] { _later, _drank, _plusMinute, _timerDone }) { b.HorizontalAlignment = align; b.Centred = side; }
        foreach (var t in new[] { _title, _detail })
        {
            t.TextAlignment = side ? TextAlignment.Center : TextAlignment.Left;
            t.TextWrapping = side ? TextWrapping.Wrap : TextWrapping.NoWrap;
            t.MaxLines = side ? 2 : 1;
            t.TextTrimming = TextTrimming.CharacterEllipsis;
        }
        _corner.HorizontalAlignment = HorizontalAlignment.Right;
        _corner.VerticalAlignment = side ? VerticalAlignment.Top : VerticalAlignment.Center;
        _sprout.HorizontalAlignment = side ? HorizontalAlignment.Center : HorizontalAlignment.Left;
        _sprout.VerticalAlignment = side ? VerticalAlignment.Top : VerticalAlignment.Center;
        Control root;
        if (!side)
        {
            _buttons.Orientation = Orientation.Horizontal;
            _buttons.HorizontalAlignment = HorizontalAlignment.Right; _buttons.VerticalAlignment = VerticalAlignment.Center;
            _buttons.Children.AddRange(new Control[] { _later, _drank, _plusMinute, _timerDone });
            _words.VerticalAlignment = VerticalAlignment.Center; _words.Margin = default;
            var top = new Grid { Height = _m.NotchSize.Height, Margin = new Thickness(16, 0), Children = { _sprout, _corner } };
            var row = new Grid { Margin = new Thickness(20, 0), Children = { _words, _buttons } };
            var grid = new Grid { RowDefinitions = new RowDefinitions($"{_m.NotchSize.Height},*"), Children = { top, row } };
            Grid.SetRow(row, 1);
            root = grid;
        }
        else
        {
            _buttons.Orientation = Orientation.Vertical;
            _buttons.HorizontalAlignment = HorizontalAlignment.Stretch; _buttons.VerticalAlignment = VerticalAlignment.Top;
            _buttons.Children.AddRange(new Control[] { _drank, _later, _timerDone, _plusMinute });
            _words.VerticalAlignment = VerticalAlignment.Top; _words.Margin = new Thickness(0, 10, 0, 0);
            _buttons.Margin = new Thickness(0, 16, 0, 0);
            var head = new Grid { Height = 30, Children = { _sprout, _corner } };
            root = new StackPanel { Margin = new Thickness(16, 16, 16, 16), VerticalAlignment = VerticalAlignment.Center, Children = { head, _words, _buttons } };
        }
        Children.Clear();
        Children.Add(root);
    }

    public PeekButton LaterButton => _later;
    public PeekButton DrankButton => _drank;
    public PeekButton PlusMinuteButton => _plusMinute;
    public PeekButton TimerDoneButton => _timerDone;
    public BellView Bell => _bell;
    public string Title => _title.Text ?? "";
    public string Detail => _detail.Text ?? "";
    public Sprout.SproutView Sprout => _sprout;

    private void Drank()
    {
        _m.Water.Drank();
        double now = _clock.Now;
        _m.Buddy.CheerUntil = now + 4;
        _m.ShowPeek(Peek.Cheer, now, 1.8);
    }

    /// Fills in the words for what the bubble says now.
    public void Refresh()
    {
        var w = _m.Water;
        bool cheer = _m.Peeking == Peek.Cheer, updated = _m.Peeking == Peek.Updated, timer = _m.Peeking == Peek.TimerDone;
        string first = _m.FirstName;
        LayOut();
        Width = _m.PeekSize.Width; Height = _m.PeekSize.Height;
        if (timer)
        {
            var cd = _m.Countdown;
            _title.Text = "Time's up";
            _detail.Text = cd.Label.Length == 0 ? $"Your {Today.Countdown.Spoken(cd.Total)} timer is done" : cd.Label;
        }
        else if (updated)
        {
            _title.Text = $"Updated to {AppVersion}";
            _detail.Text = "Notchyyyy keeps itself up to date";
        }
        else if (cheer)
        {
            _title.Text = $"Nice, that's {w.Count} today";
            _detail.Text = w.Count >= w.Goal ? $"Goal reached. {Prefs.Shared.Character.CalledCap()} is thriving" : $"{Math.Max(0, w.Goal - w.Count)} more to reach your goal";
        }
        else
        {
            _title.Text = "Time for a sip" + (first.Length > 0 ? $", {first}" : "");
            _detail.Text = $"{w.Count} of {w.Goal} glasses so far";
        }
        _later.IsVisible = _drank.IsVisible = !cheer && !updated && !timer;
        _plusMinute.IsVisible = _timerDone.IsVisible = timer;
        _buttons.IsVisible = !cheer && !updated;     // no empty row (and its margin) under a bubble that asks nothing
        _timerDone.Tint = LT.AccentOf(Prefs.Shared.Accent);
        _ring.IsVisible = !updated && !timer;
        _done.IsVisible = updated;
        _bell.IsVisible = timer;
        _bell.Ringing = timer;
        _ring.Set(w.Count, w.Goal);
    }

    public static string AppVersion => typeof(PeekBubble).Assembly.GetName().Version is { } v ? $"{v.Major}.{v.Minor}.{v.Build}" : "the latest";

    public bool Active { set => _sprout.Active = value; }
}

/// The water ring (the Mac's GlassRing): glasses today against the goal, with a drop in the middle.
public sealed class GlassRing : SpringControl
{
    private readonly SpringValue _f;
    private readonly double _size;
    public GlassRing(IClock clock, double size = 16) : base(clock) { _size = size; _f = Spring(0, 0.001); Width = size; Height = size; }
    public double Fraction => _f.Target;
    public void Set(int count, int goal) => Go(_f, Math.Min(1, count / (double)Math.Max(goal, 1)), new SpringSpec(0.5, 0.3));
    public override void Render(DrawingContext ctx)
    {
        double f = Math.Clamp(_f.Value(Now), 0, 1), r = _size / 2 - 1;
        var c = new Point(_size / 2, _size / 2);
        ctx.DrawEllipse(null, new Pen(new SolidColorBrush(Colors.White.WithOpacity(0.14)), 2), c, r, r);
        if (f > 0.001)
        {
            var arc = new StreamGeometry();
            using (var g = arc.Open())
            {
                double a = Math.Min(f, 0.9999) * 2 * Math.PI - Math.PI / 2;
                g.BeginFigure(new Point(c.X, c.Y - r), false);
                g.ArcTo(new Point(c.X + r * Math.Cos(a), c.Y + r * Math.Sin(a)), new Size(r, r), 0, f > 0.5, SweepDirection.Clockwise);
                g.EndFigure(false);
            }
            ctx.DrawGeometry(null, new Pen(new SolidColorBrush(PeekBubble.WaterBlue), 2, lineCap: PenLineCap.Round), arc);
        }
        Icons.Draw(ctx, IconKind.Drop, c, _size * 0.5, PeekBubble.WaterBlue);
    }
}

/// The bubble's buttons (the Mac's PeekButton): white on a soft wash, or water-blue with black text; a little
/// larger on hover.
public sealed class PeekButton : SpringControl
{
    private readonly string _title;
    private readonly IconKind? _icon;
    private readonly bool _prominent;
    private readonly Action _action;
    private readonly SpringValue _hover;
    public PeekButton(IClock clock, string title, IconKind? icon, bool prominent, Action action) : base(clock)
    {
        _title = title; _icon = icon; _prominent = prominent; _action = action; _hover = Spring(0);
        Height = 28; Cursor = new Cursor(StandardCursorType.Hand);
    }
    public int Presses { get; private set; }
    /// The prominent fill (water blue unless set; then the text is white, as on the Mac).
    public Color? Tint { get; set; }
    /// Its label centred in whatever width it's given (the stacked, full-width buttons on a side).
    public bool Centred { get; set; }
    private FormattedText T(Color c) => new(_title, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, new Typeface(LT.Ui, FontStyle.Normal, FontWeight.SemiBold), LT.TextSize(11.5), new SolidColorBrush(c));
    protected override Size MeasureOverride(Size available) => new(12 + (_icon is null ? 0 : 15) + T(Colors.White).Width + 12, 28);
    protected override void OnPointerEntered(PointerEventArgs e) { base.OnPointerEntered(e); Go(_hover, 1, LT.Hover); }
    protected override void OnPointerExited(PointerEventArgs e) { base.OnPointerExited(e); Go(_hover, 0, LT.Hover); }
    protected override void OnPointerPressed(PointerPressedEventArgs e) { base.OnPointerPressed(e); e.Handled = true; }
    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (new Rect(Bounds.Size).Contains(e.GetPosition(this))) Press();
    }
    public void Press() { Presses++; _action(); }
    public override void Render(DrawingContext ctx)
    {
        double h = V(_hover.Value(Now)), s = 1 + 0.04 * h, w = Bounds.Width;
        var r = new Rect(w / 2 - w * s / 2, 14 - 14 * s, w * s, 28 * s);
        var fill = _prominent ? (Tint ?? PeekBubble.WaterBlue).WithOpacity(0.9 + 0.1 * h) : Colors.White.WithOpacity(0.09 + 0.07 * h);
        ctx.DrawRectangle(new SolidColorBrush(fill), null, r, 14 * s, 14 * s);
        var ink = _prominent ? (Tint is null ? Colors.Black : Colors.White) : Colors.White.WithOpacity(0.8 + 0.2 * h);
        var t = T(ink);
        double x = Centred ? (w - ((_icon is null ? 0 : 15) + t.Width)) / 2 : 12;
        if (_icon is { } icon) { Icons.Draw(ctx, icon, new Point(x + 5, 14), 11, ink); x += 15; }
        ctx.DrawText(t, new Point(x, 14 - t.Height / 2));
    }
}

/// <summary>
/// The bell in the "Time's up" bubble (the Mac's bell.fill with a repeating bounce): in the accent, it hops and
/// swings about its top every 1.7 s, then rests.
/// </summary>
public sealed class BellView : Control
{
    private readonly IClock _clock;
    private bool _ringing, _ticking;
    private double _since;
    public const double Period = 1 / 0.6, Ring = 0.6;
    public BellView(IClock clock) { _clock = clock; Width = 16; Height = 16; }

    public bool Ringing
    {
        get => _ringing;
        set { if (_ringing == value) return; _ringing = value; _since = _clock.Now; InvalidateVisual(); Schedule(); }
    }

    /// How far it is lifted and turned at <paramref name="now"/> (0 at rest).
    public (double Lift, double Turn) Pose(double now)
    {
        if (!_ringing) return (0, 0);
        double u = ((now - _since) % Period) / Ring;
        if (u >= 1) return (0, 0);
        double env = Math.Sin(Math.PI * u);                    // up and back down, smoothly
        return (env * 2.2, Math.Sin(u * Math.PI * 3) * (1 - u) * 0.32);
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e) { base.OnAttachedToVisualTree(e); InvalidateVisual(); Schedule(); }

    private void Schedule()
    {
        if (_ticking || !_ringing || !IsVisible || TopLevel.GetTopLevel(this) is not { } top) return;
        _ticking = true;
        top.RequestAnimationFrame(_ => { _ticking = false; InvalidateVisual(); });
    }

    public override void Render(DrawingContext ctx)
    {
        var (lift, turn) = Pose(_clock.Now);
        // swing about the top of the bell (12, 3 on the icon's grid)
        var local = Matrix.CreateTranslation(-12, -3) * Matrix.CreateRotation(turn) * Matrix.CreateTranslation(12, 3);
        Icons.Draw(ctx, IconKind.Bell, new Point(Bounds.Width / 2, Bounds.Height / 2 - lift), 14, LT.AccentOf(Prefs.Shared.Accent), local);
        Schedule();
    }
}
