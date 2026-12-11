using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Notchyyyy.Motion;
using Notchyyyy.Theme;

namespace Notchyyyy.Notch;

/// <summary>
/// What the closed pill shows: a live activity either side of its centre (for now the music one: art on the
/// left, bars in the artwork's colour on the right). With Sprout on, Sprout takes the left slot (it wears headphones while music plays)
/// and the art isn't shown, as on the Mac.
/// </summary>
public sealed class CollapsedBar : Control
{
    private readonly NotchModel _m;
    private readonly IClock _clock;
    private bool _live, _ticking;
    // the timer's countdown, rolling down a figure at a time (the Mac's NotchCountdown: 12 pt semibold)
    private readonly RollText _count = new(12, FontWeight.SemiBold);
    // on a side the pill is only 30 deep: the countdown is a little smaller, and smaller still for a long time
    private readonly RollText _countSide = new(10.5, FontWeight.SemiBold), _countSideSmall = new(9, FontWeight.SemiBold);

    /// The pill runs down a side of the screen (its content stacks: Sprout first, the live activity at the end).
    private bool Vertical => _m.Edge != NotchEdge.Top;
    private const double Inset = 6 + 12;   // the bar's padding, then inset from the rounded ends
    /// The centre of the start slot (Sprout, or the artwork) and of the end slot (the live activity).
    private Point Lead => Vertical ? new Point(Bounds.Width / 2, Inset + 12) : new Point(Inset + 12, Bounds.Height / 2);
    private Point Trail => Vertical ? new Point(Bounds.Width / 2, Bounds.Height - Inset - 12) : new Point(Bounds.Width - Inset - 12, Bounds.Height / 2);
    private double _countSince = double.NegativeInfinity;
    private bool _counting;

    // "Zz" while Sprout sleeps in the pill: fading and growing in (or out) over 0.6 s
    private bool _zzOn;
    private double _zzFrom, _zzAt = double.NegativeInfinity;

    public CollapsedBar(NotchModel m, IClock clock)
    {
        _m = m; _clock = clock;
        // falling asleep (stepping away, night) isn't an event the bar hears: look twice a second
        Avalonia.Threading.DispatcherTimer.Run(() => { CheckSleep(); return true; }, TimeSpan.FromSeconds(0.5));
    }

    /// Sprout asleep in the pill with nothing else on the right: the Zz show (the Mac's SleepingZz, the right slot's
    /// last choice: the water ring, music bars, the timer and the stopwatch all come first).
    public bool Asleep(double now) => Prefs.Shared.Buddy && !_m.LiveActivity && !_m.Water.DueSoon && _m.BuddyMood(now) == Sprout.SproutMood.Sleepy;

    /// How much of the Zz shows (0…1, eased).
    public double ZzAmount(double now)
    {
        double u = Math.Clamp((now - _zzAt) / 0.6, 0, 1), e = u < 0.5 ? 2 * u * u : 1 - Math.Pow(-2 * u + 2, 2) / 2;   // ease in-out
        return _zzFrom + ((_zzOn ? 1 : 0) - _zzFrom) * e;
    }

    /// Starts the Zz fading in or out when sleep starts or ends (the shell checks twice a second; tests call it).
    public void CheckSleep()
    {
        double now = _clock.Now;
        bool asleep = Asleep(now);
        if (asleep == _zzOn) return;
        _zzFrom = ZzAmount(now);
        _zzOn = asleep; _zzAt = now;
        Refresh();
    }

    /// Set by the stage while the bar can be seen; the bars only animate then.
    public bool Live
    {
        get => _live;
        set { if (_live == value) return; _live = value; if (value) Tick(); }
    }

    /// Music started or stopped (or Sprout was switched): redraw now and (re)start the bars.
    public void Refresh() { InvalidateVisual(); Tick(); }

    private void Tick()
    {
        bool zz = _zzOn || _clock.Now - _zzAt < 0.6;
        if (_ticking || !_live || !(zz || _m.MusicPlaying || _m.Timing || (_m.CountingDown && (_m.Countdown.State == Today.TimerState.Running || _count.Rolling(_clock.Now) || _clock.Now - _countSince < 0.3)))) return;
        var top = TopLevel.GetTopLevel(this);
        if (top is null) return;
        _ticking = true;
        top.RequestAnimationFrame(_ =>
        {
            _ticking = false;
            InvalidateVisual();
            Tick();
        });
    }

    public override void Render(DrawingContext ctx)
    {
        if (_counting != _m.CountingDown) { _counting = _m.CountingDown; _countSince = _counting ? _clock.Now : double.NegativeInfinity; }
        if (!_m.LiveActivity)
        {
            // only in the minute before a water reminder, as a heads-up (with Sprout on the left)
            if (Prefs.Shared.Buddy && _m.Water.DueSoon)
            {
                var c = Trail;
                double f = Math.Min(1, _m.Water.Count / (double)Math.Max(1, _m.Water.Goal)), r = 7;
                ctx.DrawEllipse(null, new Pen(new SolidColorBrush(Colors.White.WithOpacity(0.14)), 2), c, r, r);
                if (f > 0.001)
                {
                    var arc = new StreamGeometry();
                    using (var g = arc.Open())
                    {
                        double end = Math.Min(f, 0.9999) * 2 * Math.PI - Math.PI / 2;
                        g.BeginFigure(new Point(c.X, c.Y - r), false);
                        g.ArcTo(new Point(c.X + r * Math.Cos(end), c.Y + r * Math.Sin(end)), new Size(r, r), 0, f > 0.5, SweepDirection.Clockwise);
                        g.EndFigure(false);
                    }
                    ctx.DrawGeometry(null, new Pen(new SolidColorBrush(PeekBubble.WaterBlue), 2, lineCap: PenLineCap.Round), arc);
                }
                Icons.Draw(ctx, IconKind.Drop, c, 8, PeekBubble.WaterBlue);
            }
            else DrawZz(ctx, _clock.Now);
            return;
        }
        double h = Bounds.Height, inset = Inset;
        double now = _clock.Now;

        if (_m.CountingDown)
        {
            // a timer: Sprout stays on the left (the art, if Sprout is off and music plays); the countdown on the
            // right, in the accent for the last ten seconds, dimmed while paused
            if (!Prefs.Shared.Buddy && _m.MusicPlaying) DrawArt(ctx);
            var cd = _m.Countdown;
            double left = cd.Remaining(now);
            // on a side an hour or more reads "1h59" (the pill is only 30 deep), seconds again in the last hour
            string shown = Vertical ? Today.Countdown.Narrow(left) : Today.Countdown.Compact(left);
            // on a side: centred in the end slot, at a size that fits the pill's depth
            var roll = !Vertical ? _count : _countSide.Width(shown) <= Bounds.Width - 4 ? _countSide : _countSideSmall;
            roll.Set(shown, now, -1, changedAt: cd.State == Today.TimerState.Running ? RollText.SecondTurned(now, left) : null);
            if (Vertical) _count.Set(shown, now, -1, animate: false);   // CountdownText reads the same text
            var ink = cd.State == Today.TimerState.Running && left <= 10 ? LT.AccentOf(Prefs.Shared.Accent) : Color.FromRgb(235, 235, 235);
            if (cd.State == Today.TimerState.Paused) ink = ink.WithOpacity(0.45);
            // it fades in as it arrives (0.25 s)
            ink = ink.WithOpacity(1 - Math.Pow(1 - Math.Clamp((now - _countSince) / 0.25, 0, 1), 3));
            double tw = roll.Width(roll.Text);
            CountdownRect = Vertical
                ? new Rect(Trail.X - tw / 2, Trail.Y - roll.Height / 2, tw, roll.Height)
                : new Rect(Bounds.Width - inset - tw, 0, tw, h);
            roll.Draw(ctx, CountdownRect.X, Vertical ? Trail.Y : h / 2, ink, now);
            Tick();
            return;
        }
        if (_m.Timing)
        {
            // the stopwatch: its icon on the left, the time ("2:05") on the right
            Icons.Draw(ctx, IconKind.Stopwatch, Lead, 13, LT.AccentOf(Prefs.Shared.Accent));
            string time = Today.StopwatchModel.Format(_m.Stopwatch.Elapsed(now), centis: false);
            FormattedText T(double size) => new(time, System.Globalization.CultureInfo.InvariantCulture,
                FlowDirection.LeftToRight, new Typeface(LT.Ui, FontStyle.Normal, FontWeight.SemiBold), size, new SolidColorBrush(Color.FromRgb(235, 235, 235)));
            var t = T(Vertical ? 10.5 : 11.5);
            if (Vertical && t.Width > Bounds.Width - 4) t = T(9);
            ctx.DrawText(t, Vertical ? new Point(Trail.X - t.Width / 2, Trail.Y - t.Height / 2) : new Point(Bounds.Width - inset - t.Width, h / 2 - t.Height / 2));
            Tick();
            return;
        }
        var media = _m.Media;
        var a = media.HasTrack ? media.Tint : LT.AccentOf(Prefs.Shared.Accent);
        // leading: the artwork (or a note without one), unless Sprout sits there
        if (!Prefs.Shared.Buddy) DrawArt(ctx);

        // trailing: four bars, each on its own beat (MusicBars, scaled 0.85)
        double cx = Trail.X, cy = Trail.Y, k = 0.85;
        double total = 4 * 2.5 + 3 * 2;
        for (int i = 0; i < 4; i++)
        {
            double v = Math.Abs(Math.Sin(now * (2.6 + i * 0.85) + i * 1.3));
            double bh = (4 + 9 * v) * k, bw = 2.5 * k;
            double x = cx - total * k / 2 + i * (2.5 + 2) * k;
            ctx.DrawRectangle(new SolidColorBrush(a), null, new Rect(x, cy - bh / 2, bw, bh), bw / 2, bw / 2);
        }
        Tick();
    }

    /// A small z then a bigger Z, bottom-aligned 1 pt apart, each breathing on its own beat (lifting up to 2 pt and
    /// brightening), the Z 3 pt higher; light grey. Drawn as outlines so the slow lift is smooth, not pixel steps.
    private void DrawZz(DrawingContext ctx, double now)
    {
        double amount = ZzAmount(now);
        if (amount <= 0.004) return;
        double cx = Trail.X, baseY = Trail.Y + 6;
        var face = new Typeface(LT.Ui, FontStyle.Normal, FontWeight.Heavy);
        var z = new FormattedText("z", System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight, face, 9, Brushes.White);
        var Z = new FormattedText("Z", System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight, face, 12.5, Brushes.White);
        double total = z.Width + 1 + Z.Width, left = cx - total / 2;
        // it grows from its bottom-left corner as it fades in (0.6 → 1)
        double sc = 0.6 + 0.4 * amount;
        Point Grow(Point p) => new(left + (p.X - left) * sc, baseY + (p.Y - baseY) * sc);
        ZzShown = amount;
        for (int i = 0; i < 2; i++)
        {
            var f = i == 0 ? z : Z;
            double ph = (now * 0.5 + i * 0.35) % 1, lift = Math.Sin(ph * Math.PI) * 2 + i * 3;
            double a = (0.45 + 0.45 * Math.Sin(ph * Math.PI)) * amount;
            double x = i == 0 ? left : left + z.Width + 1;
            var g = f.BuildGeometry(new Point(0, 0));
            if (g is null) continue;
            // bottom-aligned on the baseline of the pair, lifted, then grown with the pair
            var at = Grow(new Point(x, baseY - f.Baseline - lift));
            g.Transform = new MatrixTransform(Matrix.CreateScale(sc, sc) * Matrix.CreateTranslation(at.X, at.Y));
            ctx.DrawGeometry(new SolidColorBrush(Color.FromRgb(217, 217, 217), a), null, g);
        }
        Tick();
    }
    /// How much of the Zz was drawn last (for tests).
    public double ZzShown { get; private set; }

    /// The countdown's text this frame and where it sits (for tests).
    public string CountdownText => _count.Text;
    public Rect CountdownRect { get; private set; }

    private void DrawArt(DrawingContext ctx)
    {
        var media = _m.Media;
        {
            var box = new Rect(Lead.X - 11 + (Vertical ? 0 : 1), Lead.Y - 11, 22, 22);
            if (media.Art is { } art)
            {
                // aspect fill, clipped to a rounded square
                var src = art.Size;
                double fit = Math.Max(22 / src.Width, 22 / src.Height);
                var dst = new Rect(box.Center.X - src.Width * fit / 2, box.Center.Y - src.Height * fit / 2, src.Width * fit, src.Height * fit);
                using (ctx.PushClip(new RoundedRect(box, 6)))
                    ctx.DrawImage(art, new Rect(src), dst);
            }
            else Icons.Draw(ctx, IconKind.Note, box.Center, 13, Color.FromRgb(191, 191, 191));
        }
    }

}
