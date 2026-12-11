using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Notchyyyy.Motion;
using Notchyyyy.Theme;

namespace Notchyyyy.Notch;

/// <summary>
/// The notch itself: a shape whose width and height ride separate springs (that offset is what makes it
/// feel poured, not scaled), and the content, which is laid out at its final size and revealed by the
/// growing shape, so nothing inside squeezes or slides. No shadow: the notch sits flat against the screen edge.
/// A port of NotchStage in the Mac app's NotchView.swift.
/// </summary>
public sealed class NotchStage : Panel
{
    private readonly NotchModel _m;
    private readonly IClock _clock;

    // the shape
    private readonly SpringValue _w, _h, _top, _bottom, _stroke, _activity;
    // fades
    private readonly TweenValue _bar = new(1), _pour = new(1);
    // closed is always black, open takes the theme's background: a quick ease of its own, so the light theme
    // never shows a muddy grey body or a grey pill lingering after it closes
    private readonly TweenValue _fill = new(0);

    private readonly ShapeLayer _shape;
    private readonly Panel _barHost = new() { ClipToBounds = false };
    private readonly Panel _bodyHost = new() { ClipToBounds = false };
    // the peek bubble's content: poured in like the open body, inside the swollen closed shape
    // no clicks until a bubble shows: its hidden buttons (Later, Drank…) sat over the open notch's top middle and took
    // clicks meant for it (found when Settings › Extras grew a wider Character picker)
    private readonly Panel _peekHost = new() { ClipToBounds = false, IsHitTestVisible = false };
    private readonly PeekBubble _peekView;
    private readonly TweenValue _peekPour = new(1);
    private bool _peekShown;
    public PeekBubble Peek => _peekView;
    private readonly CollapsedBar _barView;
    private readonly Sprout.SproutView _buddy;
    public Sprout.SproutView Buddy => _buddy;
    private ExpandedBody _bodyView;
    // the tab bar under the open notch: arrives a beat after the shape (dropping 18 pt and pouring in on its
    // own springy curve), leaves with a quick fade
    private readonly TabPill _pill;
    private readonly SpringValue _pillIn = new(1, 0.002);
    private readonly TweenValue _pillFade = new(0);

    private bool _frameRequested;
    // where the notch is (its edge, mapped onto this stage): refreshed as the stage lays out and when the edge changes
    private NotchGeometry _g;
    public NotchGeometry Geometry => _g;

    /// Called after every animation frame with (time, width, height, ms the update took): the frame log uses it.
    public Action<double, double, double, double>? FrameRendered { get; set; }

    public NotchStage(NotchModel model, IClock clock)
    {
        _m = model; _clock = clock;
        _g = model.Geometry;
        model.Media.Clock = clock;
        model.Stopwatch.Clock = clock;
        model.Countdown.Clock = clock;
        model.Battery.Clock = clock;
        var c = model.ClosedSize;
        _w = new SpringValue(c.Width); _h = new SpringValue(c.Height);
        _top = new SpringValue(6); _bottom = new SpringValue(10);
        _stroke = new SpringValue(0, 0.001);
        _activity = new SpringValue(model.Activity ? 1 : 0, 0.001);

        _barView = new CollapsedBar(model, clock);
        _bodyView = new ExpandedBody(model, clock);
        _pill = new TabPill(model, clock, () => Kick()) { Opacity = 0, IsHitTestVisible = false };
        _barHost.Children.Add(_barView);
        // the little Sprout in the leading slot (28 pt, the closed pill's height; 18 pt in from its end), at 60 fps like the Mac's
        // (30 fps measured visibly uneven on Windows: 32–50 ms between frames)
        _buddy = new Sprout.SproutView(clock, model.ClosedHeight)
        {
            Fps = 60, GazeFollowsMood = true, IsHitTestVisible = false,
            FpsOverride = double.TryParse(Debug.Value("--mini-fps"), System.Globalization.CultureInfo.InvariantCulture, out var mf) ? mf : null,
            IsVisible = model.ShowsBuddy,
            Source = t => (model.BuddyMood(t), model.Buddy.Gaze, model.MusicPlaying, model.Buddy.Pace),
        };
        PlaceBuddy();
        _barHost.Children.Add(_buddy);
        _bodyHost.Children.Add(_bodyView);
        _peekView = new PeekBubble(model, clock);
        _peekHost.Children.Add(_peekView);
        // Hosts are never hidden with IsVisible: switching that back on re-lays-out the whole body at the
        // moment it opens (a dropped frame, measured). Opacity 0 isn't drawn, and keeps the layout ready.
        ShowBody(false);
        _shape = new ShapeLayer(this);
        Children.Add(_shape);
        Children.Add(_barHost);
        Children.Add(_bodyHost);
        Children.Add(_peekHost);
        Children.Add(_pill);

        _m.Changed += OnChanged;
        Update(clock.Now);
    }

    public double CurrentWidth { get; private set; }
    public double CurrentHeight { get; private set; }
    // read-only probes for the frame-by-frame tests
    public double CurrentTop => CurTop;
    public double CurrentBottom => CurBottom;
    public Color CurrentFill => Lerp(Colors.Black, LT.Bg, Math.Clamp(_fill.Value(_now), 0, 1));
    public double CurrentPour => Math.Clamp(_pour.Value(_now), 0, 1);
    public TabPill Pill => _pill;
    public ExpandedBody Body => _bodyView;
    /// Where the tab bar is drawn this frame (stage coordinates, after its arrival offset), and how opaque.
    public Rect PillRect { get; private set; }
    public double PillOpacity => _pill.Opacity;


    /// True while anything is still moving.
    public bool Animating(double now) =>
        !(_w.IsSettled(now) && _h.IsSettled(now) && _top.IsSettled(now) && _bottom.IsSettled(now) && _fill.IsSettled(now)
          && _stroke.IsSettled(now) && _activity.IsSettled(now) && _bar.IsSettled(now) && _pour.IsSettled(now)
          && _pillIn.IsSettled(now) && _pillFade.IsSettled(now) && !_pill.Animating(now) && !_bodyView.Animating(now)
          && _peekPour.IsSettled(now));

    private void Go(SpringValue s, double target, SpringSpec spec, double now)
    {
        if (Math.Abs(s.Target - target) > 1e-9) s.AnimateTo(target, spec, now);
    }

    private void OnChanged(string what)
    {
        double now = _clock.Now;
        bool e = _m.Expanded, pk = _m.PeekShown;
        var closed = _m.ClosedSize;
        // open, the body; a bubble, the peek size (rounder: 10 and 24, as on the Mac); otherwise the closed pill
        // (in the notch's frame: w along its edge, h its depth; on a side the landscape body lies turned)
        var (bodyAlong, bodyDepth) = _g.Fit(_m.BodySize);
        var (peekAlong, peekDepth) = _g.Fit(_m.PeekSize);
        double t = e ? 14 : pk ? 10 : 6;
        // on a side the flares where the shape meets the edge sit at the content's top and bottom, so the shape runs
        // one flare further each way: its straight sides then hold the whole upright body (at the top, the flares
        // only take the body's outer 14 pt columns, which are padding)
        double flares = _g.Side ? 2 * t : 0;
        double w = e ? bodyAlong + flares : pk ? peekAlong + flares : closed.Width;
        double h = e ? bodyDepth : pk ? peekDepth : closed.Height;
        double b = e ? 34 : pk ? 24 : (_m.Hovering ? 14 : 10);

        switch (what)
        {
            case nameof(NotchModel.Expanded):
                var wide = e ? LT.OpenWide : LT.CloseWide;
                var tall = e ? LT.OpenTall : LT.CloseTall;
                Go(_w, w, wide, now);
                Go(_h, h, tall, now);
                Go(_top, t, tall, now);
                Go(_bottom, b, tall, now);
                _fill.AnimateTo(e ? 1 : 0, e ? 0.24 : 0.20, Ease.Out, now);
                Go(_stroke, e ? 1 : 0, wide, now);
                if (e)
                {
                    // the content arrives a beat after the shape starts to open
                    if (!_bodyShown) _pour.Snap(1);
                    _pour.AnimateTo(0, 0.32, Ease.Out, now, 0.1);
                    _bar.AnimateTo(0, 0.10, Ease.Out, now);   // gone by the time the body starts to arrive
                    if (_m.Onboarded)
                    {
                        if (_pill.Opacity < 0.001) _pillIn.Snap(1);
                        _pillIn.AnimateTo(0, new SpringSpec(0.45, 0.2, 0.14), now);
                        _pillFade.Snap(1);
                    }
                }
                else
                {
                    // leaving: everything goes at once and quickly
                    _pour.AnimateTo(1, 0.12, Ease.In, now);
                    // the pill's own content waits until the body's header has all but gone, so the two
                    // never sit on screen together (a clean hand-off rather than a cross-fade)
                    _bar.AnimateTo(1, 0.18, Ease.Out, now, 0.12);   // starts as the body finishes leaving (0.12 s)
                    _pillFade.AnimateTo(0, 0.10, Ease.In, now);
                }
                _pill.IsHitTestVisible = e && _m.Onboarded;
                break;
            case nameof(NotchModel.Peeking):
                _peekView.Refresh();
                if (!e)
                {
                    var swell = pk ? LT.OpenWide : LT.CloseWide;
                    var drop = pk ? LT.OpenTall : LT.CloseTall;
                    Go(_w, w, swell, now);
                    Go(_h, h, drop, now);
                    Go(_top, t, drop, now);
                    Go(_bottom, b, drop, now);
                    if (pk)
                    {
                        if (!_peekShown) _peekPour.Snap(1);
                        if (_peekPour.Target > 0.5) _peekPour.AnimateTo(0, 0.32, Ease.Out, now, 0.1);   // a bubble already up only changes its words
                        _bar.AnimateTo(0, 0.10, Ease.Out, now);
                    }
                    else
                    {
                        _peekPour.AnimateTo(1, 0.12, Ease.In, now);
                        _bar.AnimateTo(1, 0.18, Ease.Out, now, 0.12);
                    }
                }
                else _peekPour.AnimateTo(1, 0.12, Ease.In, now);
                _peekHost.IsHitTestVisible = pk;
                InvalidateMeasure(); InvalidateArrange();   // on a side the card is taller when it asks something
                break;
            case nameof(NotchModel.Onboarded):
                _bodyView.SetupChanged(now, animate: _bodyShown);
                if (_m.Onboarded && e)
                {
                    // setup done: the tab bar arrives under the open notch, as it does on every open
                    if (_pill.Opacity < 0.001) _pillIn.Snap(1);
                    _pillIn.AnimateTo(0, new SpringSpec(0.45, 0.2, 0.14), now);
                    _pillFade.Snap(1);
                }
                else if (!_m.Onboarded) _pillFade.AnimateTo(0, 0.10, Ease.In, now);
                _pill.IsHitTestVisible = e && _m.Onboarded;
                break;
            case "Update":   // an update is waiting (or not): the header chip
                _bodyView.RefreshUpdate();
                break;
            case "Water":   // the heads-up ring before a reminder came or went
                _barView.Refresh();
                break;
            case nameof(NotchModel.Edge):
                // another edge: the geometry, Sprout's slot and the closed pill follow at once (the shell moves the
                // window; the notch is closed by then)
                _g = _m.Geometry;
                PlaceBuddy();
                _w.Snap(closed.Width); _h.Snap(closed.Height);
                _top.Snap(t); _bottom.Snap(b);
                _barView.InvalidateVisual();
                InvalidateMeasure(); InvalidateArrange();
                break;
            case nameof(NotchModel.Hovering):
                Go(_w, w, LT.Hover, now);
                Go(_h, h, LT.Hover, now);
                Go(_bottom, b, LT.Hover, now);
                break;
            case nameof(NotchModel.Tab):
                _bodyView.SwitchTo(_m.Tab, now, animate: _bodyShown);
                _pill.Select(_m.Tab, now);
                break;
            case "MediaArt":   // new artwork or track: the pill's art and bar colour
                _barView.Refresh();
                break;
            default:   // live activity came or went (music, the stopwatch, Sprout switched)
                _buddy.IsVisible = _m.ShowsBuddy;
                _barView.Refresh();
                Go(_w, w, LT.OpenWide, now);
                Go(_activity, _m.Activity ? 1 : 0, LT.OpenWide, now);
                break;
        }
        Kick();
    }

    /// <summary>
    /// Applies a settings change. Theme, accent and text or icon size change colours and sizes everywhere, so the open
    /// body is rebuilt in place (Settings remembers its page); everything else applies in place without a rebuild, so
    /// switches keep animating smoothly.
    /// </summary>
    public void ApplySetting(string name)
    {
        double now = _clock.Now;
        switch (name)
        {
            case nameof(Prefs.Accent) or nameof(Prefs.Appearance) or nameof(Prefs.TextScale) or nameof(Prefs.IconScale):
                _bodyHost.Children.Remove(_bodyView);
                _bodyView = new ExpandedBody(_m, _clock);
                _bodyHost.Children.Add(_bodyView);
                _pill.Refresh(now);
                break;
            case nameof(Prefs.Buddy):
                _buddy.IsVisible = _m.ShowsBuddy;
                OnChanged("Activity");
                break;
            case nameof(Prefs.LiveActivity):
                OnChanged("Activity");
                break;
            case nameof(Prefs.HiddenTabs):
                _pill.Refresh(now);
                InvalidateArrange();
                break;
            case nameof(Prefs.UserName):
                _bodyView.CurrentHome?.Refresh();
                break;
        }
        _shape.InvalidateVisual();
        _barView.Refresh();
        Update(now);
        Kick();
    }

    /// Ask for animation frames until everything settles.
    public void Kick()
    {
        if (_frameRequested) return;
        var top = TopLevel.GetTopLevel(this);
        if (top is null) return;
        _frameRequested = true;
        top.RequestAnimationFrame(_ =>
        {
            _frameRequested = false;
            double now = _clock.Now;
            Update(now);
            if (Animating(now)) Kick();
        });
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        Update(_clock.Now);
        Kick();
        WarmUp();
    }

    private bool _warm;
    private int _warmFrames;

    /// <summary>
    /// The first open used to stall (up to 46 ms measured): the body's code ran for the first time and the
    /// renderer drew its text for the first time. So right after launch the springs run once on throwaway
    /// values and the body is drawn for a few real frames at 0.2 % opacity, inside the black closed pill
    /// (under half a colour level, so nothing shows); the first real open then costs no more than later ones.
    /// </summary>
    private void WarmUp()
    {
        if (_warm || TopLevel.GetTopLevel(this) is null) return;
        _warm = true;
        var s = new SpringValue(0);
        foreach (var spec in new[] { LT.OpenWide, LT.OpenTall, LT.CloseTall, LT.CloseWide, LT.Hover })
        { s.AnimateTo(1, spec, 0); s.Value(0.1); s.Velocity(0.1); s.IsSettled(0.1); }
        _ = new TweenValue(0).Value(0);
        _ = Ease.Out.At(0.5) + Ease.In.At(0.5);
        _warmFrames = 3;
        ForceFrames(_warmFrames + 1);
        double scale = TopLevel.GetTopLevel(this)?.RenderScaling ?? 1;
        Sprout.SproutPainter.Warm(30, scale);
        Sprout.SproutPainter.Warm(Notch.HomeView.SproutSize, scale);
    }

    private void WarmFrame()
    {
        ShowBody(true);
        Pour(0.5);
        _bodyView.Opacity = 0.002;
        _bodyHost.Clip = ShapeIn(_bodyHost);
    }

    private void ForceFrames(int n)
    {
        if (n <= 0 || TopLevel.GetTopLevel(this) is not { } top) return;
        top.RequestAnimationFrame(_ => { Update(_clock.Now); ForceFrames(n - 1); });
    }

    /// Moves everything to time <paramref name="now"/>. Frame-by-frame renders call it directly.
    public void Update(double now)
    {
        long started = System.Diagnostics.Stopwatch.GetTimestamp();
        _now = now;
        CurrentWidth = _w.Value(now);
        CurrentHeight = Math.Max(1, _h.Value(now));

        double pour = Math.Clamp(_pour.Value(now), 0, 1);
        bool bodyAlive = _m.Expanded || pour < 0.999;
        if (_warmFrames > 0 && !bodyAlive) { _warmFrames--; WarmFrame(); }
        else
        {
            ShowBody(bodyAlive);
            if (bodyAlive) Pour(pour);
        }
        double barOpacity = Math.Clamp(_bar.Value(now), 0, 1) * Math.Clamp(_activity.Value(now), 0, 1);
        _barHost.Opacity = barOpacity;
        _barShown = barOpacity > 0.001;
        _barHost.IsHitTestVisible = _barShown;
        _barView.Live = _barShown;
        _buddy.Active = _barShown;
        // the big Sprout on Home draws only while the open body can be seen
        if (_bodyView.CurrentHome is { } home) home.Sprout.Active = _bodyShown;
        if (_bodyView.CurrentMedia is { } media) media.Active = _bodyShown;
        if (_bodyView.CurrentSystem is { } system) system.Active = _bodyShown;

        // the bubble's content
        double pp = Math.Clamp(_peekPour.Value(now), 0, 1);
        _peekShown = _m.PeekShown || pp < 0.999;
        _peekHost.Opacity = _peekShown ? 1 : 0;
        if (_peekShown)
        {
            double ps = 1 - pp * 0.04;
            _peekView.Opacity = 1 - pp;
            _peekView.RenderTransform = new MatrixTransform(PourMatrix(_m.PeekSize, ps, pp * 10));
        }
        _peekView.Active = _peekShown;

        UpdatePill(now);
        _bodyView.Update(now);
        UpdateClips();
        _shape.InvalidateVisual();
        FrameRendered?.Invoke(now, CurrentWidth, CurrentHeight, System.Diagnostics.Stopwatch.GetElapsedTime(started).TotalMilliseconds);
    }

    private bool _bodyShown, _barShown;

    private void ShowBody(bool on)
    {
        _bodyShown = on;
        _bodyHost.Opacity = on ? 1 : 0;
        _bodyHost.IsHitTestVisible = on;
    }

    /// The body arriving or leaving: fade, settle and drop a few points (GPU-cheap: no blur).
    private void Pour(double pour)
    {
        double s = 1 - pour * 0.04;
        _bodyView.Opacity = 1 - pour;
        _bodyView.RenderTransform = new MatrixTransform(PourMatrix(_m.BodySize, s, pour * 10));
    }

    /// Content pouring in from the edge: scaled by <paramref name="s"/> about the point where it meets the edge,
    /// and pulled <paramref name="pull"/> points toward the edge (at the top, up; on the right, to the right).
    private Matrix PourMatrix(Size content, double s, double pull)
    {
        var ep = _g.EdgePoint(content);
        var toward = _g.TowardEdge(pull);
        return Matrix.CreateTranslation(-ep.X, -ep.Y) * Matrix.CreateScale(s, s) * Matrix.CreateTranslation(ep.X + toward.X, ep.Y + toward.Y);
    }

    /// The little Sprout's slot in the closed pill: at the top, 18 pt in from the left end; on a side, 18 pt down
    /// from the top end (the pill runs down the edge, Sprout first).
    private void PlaceBuddy()
    {
        bool side = _g.Side;
        _buddy.HorizontalAlignment = side ? Avalonia.Layout.HorizontalAlignment.Center : Avalonia.Layout.HorizontalAlignment.Left;
        _buddy.VerticalAlignment = side ? Avalonia.Layout.VerticalAlignment.Top : Avalonia.Layout.VerticalAlignment.Center;
        _buddy.Margin = side ? new Thickness(0, 18, 0, 0) : new Thickness(18, 0, 0, 0);
    }

    /// The tab bar's resting place: centred, 10 pt below the open body (it doesn't ride the body's spring:
    /// like the Mac's VStack, it's laid out at the open size at once and animates on its own). On a side, under the
    /// body as it lies against the edge.
    private Rect PillHome() => _g.PillHome(_m.BodySize, _m.PillGap, _pill.TotalWidth, TabPill.RowHeight);

    private void UpdatePill(double now)
    {
        // Pour (fade, settle from 96 %, drop 10 pt) combined with an 18 pt drop, on one springy amount
        double a = _pillIn.Value(now);
        double opacity = Math.Clamp(1 - a, 0, 1) * Math.Clamp(_pillFade.Value(now), 0, 1);
        _pill.Opacity = opacity;
        double s = 1 - 0.04 * a, half = _pill.TotalWidth / 2, dy = -28 * a;
        _pill.RenderTransformOrigin = RelativePoint.TopLeft;
        _pill.RenderTransform = new MatrixTransform(Matrix.CreateTranslation(-half, 0) * Matrix.CreateScale(s, s) * Matrix.CreateTranslation(half, dy));
        var home = PillHome();
        PillRect = new Rect(home.X + half * (1 - s), home.Y + dy, home.Width * s, home.Height * s);
        _pill.Update(now);
    }

    /// The shape, in the notch's frame: centred on it along its edge, flush with the edge.
    private Rect ShapeRect => new(-CurrentWidth / 2, 0, CurrentWidth, CurrentHeight);

    /// The notch silhouette for this frame, mapped onto the stage, then moved into <paramref name="host"/>'s own
    /// coordinates (null: the stage's).
    private Geometry ShapeIn(Control? host, bool closed = true)
    {
        var g = NotchShape.Build(ShapeRect, CurTop, CurBottom, closed);
        var m = _g.Map;
        if (host is not null) m *= Matrix.CreateTranslation(-host.Bounds.X, -host.Bounds.Y);
        g.Transform = new MatrixTransform(m);
        return g;
    }
    /// Where the shape is on the stage this frame (tests read it).
    public Rect ShapeBounds => ShapeIn(null).Bounds;
    // everything drawn in one frame reads the same instant, so the clip and the fill never disagree
    private double _now;
    private double CurTop => _top.Value(_now);
    private double CurBottom => _bottom.Value(_now);

    private void UpdateClips()
    {
        if (_barShown) _barHost.Clip = ShapeIn(_barHost);
        if (_bodyShown) _bodyHost.Clip = ShapeIn(_bodyHost);
        if (_peekShown) _peekHost.Clip = ShapeIn(_peekHost);
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        _shape.Measure(availableSize);
        _barHost.Measure(BarRect.Size);
        _bodyHost.Measure(_m.BodySize);
        _peekHost.Measure(_m.PeekSize);
        _pill.Measure(availableSize);
        return availableSize;
    }

    /// The closed pill's content: its full length along the edge (the live activity's width) by its depth.
    private double BarLength => _m.ClosedCore + 12 + _m.Extra;
    private Rect BarRect => _g.Box(BarLength, _m.ClosedHeight);

    protected override Size ArrangeOverride(Size finalSize)
    {
        // the geometry follows the stage's real size (finalSize: Bounds isn't updated yet during arrange)
        if (_m.StageSize != finalSize || _g.Stage != finalSize)
        {
            _m.StageSize = finalSize;
            _g = _m.Geometry;
        }
        _shape.Arrange(new Rect(finalSize));
        _barHost.Arrange(BarRect);
        _bodyHost.Arrange(_g.Place(_m.BodySize));
        _peekHost.Arrange(_g.Place(_m.PeekSize));
        _pill.Arrange(PillHome());
        UpdateClips();
        return finalSize;
    }

    /// Draws the shape behind the content (Panel.Render is sealed in Avalonia 12).
    private sealed class ShapeLayer : Control
    {
        private readonly NotchStage _s;
        public ShapeLayer(NotchStage s) { _s = s; IsHitTestVisible = false; }
        public override void Render(DrawingContext ctx) => _s.Draw(ctx);
    }

    private void Draw(DrawingContext ctx)
    {
        double now = _now;
        var geom = ShapeIn(null);
        // closed, the pill is always black; open, it takes the theme's background
        ctx.DrawGeometry(new SolidColorBrush(CurrentFill), null, geom);
        double so = Math.Clamp(_stroke.Value(now), 0, 1);
        if (so > 0.001)
        {
            using (ctx.PushGeometryClip(geom))
                ctx.DrawGeometry(null, new Pen(new SolidColorBrush(LT.Wash.WithOpacity(0.08 * so)), 1), ShapeIn(null, closed: false));
        }
    }

    private static Color Lerp(Color a, Color b, double t) => Color.FromArgb(
        (byte)Math.Round(a.A + (b.A - a.A) * t), (byte)Math.Round(a.R + (b.R - a.R) * t),
        (byte)Math.Round(a.G + (b.G - a.G) * t), (byte)Math.Round(a.B + (b.B - a.B) * t));
}
