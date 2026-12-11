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
using Xunit;
using Px = Notchyyyy.Tests.MediaTests.Px;

namespace Notchyyyy.Tests;

/// The notch on a side of the screen (Windows: the right edge by default, or the left): the geometry, the closed pill
/// running down the edge, opening and closing frame by frame, the open panel and its tab bar, hover zones, the bubble,
/// moving between edges, and the setting.
public class SideEdgeTests
{
    static string Out(string name)
    {
        var d = Path.Combine(Environment.GetEnvironmentVariable("NOTCHYYYY_FRAMES") ?? Path.GetTempPath(), name);
        Directory.CreateDirectory(d);
        return d;
    }

    // ---------------- the geometry ----------------

    [Theory]
    [InlineData(NotchEdge.Top)] [InlineData(NotchEdge.Right)] [InlineData(NotchEdge.Left)]
    public void TheMapsRoundTrip(NotchEdge edge)
    {
        var g = new NotchGeometry(edge, NotchGeometry.StageFor(edge));
        foreach (var (u, v) in new[] { (0.0, 0.0), (37, 12), (-120, 300), (150, 699) })
        {
            var s = g.ToStage(u, v);
            var back = g.ToNotch(s);
            Assert.Equal(u, back.X, 6); Assert.Equal(v, back.Y, 6);
            Assert.Equal(s, g.Map.Transform(new Point(u, v)));       // the matrix is the same map
        }
        // depth goes into the screen: one point of depth is one point away from the edge
        var e0 = g.ToStage(0, 0); var e1 = g.ToStage(0, 1);
        var away = e1 - e0;
        Assert.Equal(1, Math.Sqrt(away.X * away.X + away.Y * away.Y), 6);
        // content pours in toward the edge: the opposite way
        var toward = g.TowardEdge(1);
        Assert.Equal(-1, toward.X * away.X + toward.Y * away.Y, 6);
    }

    /// On the right: the open body lies flush with the right edge, centred top to bottom; the tab bar sits under it;
    /// the closed pill runs 224 down the edge, 30 deep.
    [Fact]
    public void WhereThingsAreOnTheRight()
    {
        var m = new NotchModel { Edge = NotchEdge.Right };
        var g = m.Geometry;
        Assert.Equal(new Size(760, 460), g.Stage);
        Assert.Equal(new Rect(60, 80, 700, 300), g.Place(m.BodySize));                  // flush right, centred
        Assert.Equal((300.0, 700.0), m.BodyExtent);                                     // 300 along the edge, 700 deep
        var pill = g.PillHome(m.BodySize, m.PillGap, 364, 42);
        Assert.Equal(new Rect(410 - 182, 390, 364, 42), pill);                         // centred under the body
        Assert.Equal(30, m.ClosedHeight);
        var len = m.ClosedSize.Width;                                                     // 132, or 224 with Sprout
        Assert.Contains(len, new[] { 132.0, 224.0 });
        Assert.Equal(30, m.ClosedSize.Height);
        Assert.Equal(new Rect(730, 230 - len / 2, 30, len), g.Box(len, m.ClosedSize.Height));   // flush right, centred
        // and on the left, the mirror image
        m.Edge = NotchEdge.Left;
        Assert.Equal(new Rect(0, 80, 700, 300), m.Geometry.Place(m.BodySize));
        Assert.Equal(new Rect(0, 164, 30, 132), m.Geometry.Box(132, 30));
    }

    /// Sprout's gaze: a pointer below Sprout on the right edge is "along" in the notch's frame, and down on screen.
    [Fact]
    public void DirectionsTurnWithTheEdge()
    {
        var right = new NotchGeometry(NotchEdge.Right, new Size(760, 460));
        Assert.Equal(new Vector(0, 1), right.DirToStage(1, 0));     // along = down the screen
        Assert.Equal(new Vector(-1, 0), right.DirToStage(0, 1));    // depth = to the left
        var left = new NotchGeometry(NotchEdge.Left, new Size(760, 460));
        Assert.Equal(new Vector(1, 0), left.DirToStage(0, 1));      // depth = to the right
    }

    // ---------------- the stage ----------------

    sealed class Rig : IDisposable
    {
        public readonly NotchModel M;
        public readonly ManualClock Clock = new() { Now = 1 };
        public readonly NotchStage Stage;
        public readonly Window Win;
        public Rig(NotchEdge edge = NotchEdge.Right, bool light = false, Tab tab = Tab.Home)
        {
            Prefs.Shared.Appearance = light ? Appearance.Light : Appearance.Dark;
            M = new NotchModel { Edge = edge };
            M.Buddy.Hour = () => 14;
            M.Tab = tab;
            var size = NotchGeometry.StageFor(edge);
            Stage = new NotchStage(M, Clock) { Width = size.Width, Height = size.Height };
            Win = new Window { Width = size.Width, Height = size.Height, Content = new Grid { Background = new SolidColorBrush(Color.FromRgb(140, 160, 190)), Children = { Stage } } };
            Win.Show();
            Win.SetRenderScaling(2);
            Stage.Buddy.FpsOverride = 0;
            Run(1.6);
        }
        public void Step(double t)
        {
            Clock.Now = t; M.TickPeek(t); Stage.Update(t);
            foreach (var v in Stage.GetVisualDescendants().OfType<Sprout.SproutView>()) { v.FpsOverride = 0; v.InvalidateVisual(); }
            Stage.GetVisualDescendants().OfType<CollapsedBar>().FirstOrDefault()?.InvalidateVisual();
            Dispatcher.UIThread.RunJobs();
        }
        public WriteableBitmap Run(double until)
        {
            int i = 0;
            for (double t = Clock.Now; t <= until + 1e-9; t += 1 / 30.0) { Step(t); if (++i % 4 == 0) Frame(); }
            Frame();
            return Frame();
        }
        public WriteableBitmap Frame() { Dispatcher.UIThread.RunJobs(); return Win.CaptureRenderedFrame()!; }
        public void Open() { Clock.Now += 0.05; M.Expanded = true; }
        public void Click(Point p) { Win.MouseMove(p, RawInputModifiers.None); Win.MouseDown(p, MouseButton.Left); Win.MouseUp(p, MouseButton.Left); Dispatcher.UIThread.RunJobs(); }
        public CollapsedBar Bar => Stage.GetVisualDescendants().OfType<CollapsedBar>().First();
        public void Dispose() { Win.Close(); Prefs.Shared.Appearance = Appearance.Dark; }
    }

    static bool Near(Rect a, Rect b, double tol) =>
        Math.Abs(a.X - b.X) <= tol && Math.Abs(a.Y - b.Y) <= tol && Math.Abs(a.Width - b.Width) <= tol && Math.Abs(a.Height - b.Height) <= tol;

    /// Closed, on the right: a slim black pill flush with the edge, halfway down, Sprout at its top; nothing drawn
    /// anywhere else. On the left, the same against the left edge.
    [AvaloniaTheory]
    [InlineData(NotchEdge.Right)] [InlineData(NotchEdge.Left)]
    public void TheClosedPillRunsDownTheEdge(NotchEdge edge)
    {
        using var rig = new Rig(edge);
        var bmp = rig.Frame();
        bmp.Save(Path.Combine(Out("side"), $"closed-{edge.ToString().ToLowerInvariant()}.png"), new PngBitmapEncoderOptions());
        var g = rig.Stage.Geometry;
        var want = g.Box(rig.M.ClosedSize.Width, rig.M.ClosedSize.Height);
        Assert.True(Near(rig.Stage.ShapeBounds, want, 7), $"closed shape {rig.Stage.ShapeBounds}, expected about {want}");   // the edge flares add up to 6
        var px = new Px(bmp, 2);
        // black at its middle, right against the edge
        var mid = g.ToStage(0, 3);
        var c = px.At(mid.X, mid.Y);
        Assert.True(c.R + c.G + c.B < 10, $"the pill isn't black at the edge: {c}");
        // the backdrop everywhere clear of the pill (its depth + 8, its length + 20)
        var bg = Color.FromRgb(140, 160, 190);
        foreach (var (u, v) in new[] { (0.0, 60.0), (150, 5), (-150, 5), (0, 300) })
        {
            var q = g.ToStage(u, v);
            Assert.True(Px.Dist(px.At(q.X, q.Y), bg) < 6, $"something drawn at ({u}, {v}): {px.At(q.X, q.Y)}");
        }
        // Sprout sits at the top of the pill, centred across it
        var sprout = rig.Stage.Buddy;
        var sb = sprout.TranslatePoint(new Point(sprout.Bounds.Width / 2, sprout.Bounds.Height / 2), rig.Stage)!.Value;
        Assert.InRange(sb.Y, want.Top + 18, want.Top + 18 + 30);
        Assert.Equal(want.Center.X, sb.X, 1);
    }

    /// Frame by frame at 120 Hz, opening and closing on the right and left: the shape stays flush with its edge and
    /// centred on it, opens to exactly the body's place, and nothing pops.
    [AvaloniaTheory]
    [InlineData(NotchEdge.Right)] [InlineData(NotchEdge.Left)]
    public void OpensAndClosesWithoutPops(NotchEdge edge)
    {
        using var rig = new Rig(edge);
        var g = rig.Stage.Geometry;
        double edgeX = edge == NotchEdge.Right ? g.Stage.Width : 0, cy = g.Stage.Height / 2;
        Px? prev = null;
        var jumps = new List<double>();
        var shapes = new List<string>();
        var area = g.Place(rig.M.BodySize).Inflate(8);
        for (int i = 0; i < 230; i++)
        {
            if (i == 10) rig.Open();
            if (i == 130) { rig.Clock.Now += 1 / 120.0; rig.M.Expanded = false; }
            rig.Step(rig.Clock.Now + 1 / 120.0);
            var sh = rig.Stage.ShapeBounds;
            shapes.Add($"{i}: {sh}");
            // flush with its edge, centred on it
            Assert.True(Math.Abs((edge == NotchEdge.Right ? sh.Right : sh.Left) - edgeX) < 0.6, $"frame {i}: not flush with the edge: {sh}");
            Assert.True(Math.Abs(sh.Center.Y - cy) < 0.6, $"frame {i}: not centred on the edge: {sh}");
            if (i % 2 == 0)
            {
                var px = new Px(rig.Frame(), 2);
                if (prev is not null)
                {
                    int changed = 0, n = 0;
                    for (double y = area.Y; y < area.Bottom; y += 6) for (double x = Math.Max(0, area.X); x < Math.Min(g.Stage.Width, area.Right); x += 6)
                    { n++; if (Px.Dist(px.At(x, y), prev.At(x, y)) > 40) changed++; }
                    jumps.Add((double)changed / n);
                }
                prev = px;
            }
            if (i == 125)
            {
                // fully open: the shape is the body's place
                var want = g.Place(rig.M.BodySize).Inflate(new Thickness(0, 14));
                Assert.True(Near(sh, want, 1), $"open shape {sh}, expected the body plus its flares {want}");
                rig.Frame().Save(Path.Combine(Out("side"), $"open-{edge.ToString().ToLowerInvariant()}.png"), new PngBitmapEncoderOptions());
            }
        }
        File.WriteAllLines(Path.Combine(Out("side-motion"), $"open-close-{edge}.txt".ToLowerInvariant()), jumps.Select(j => j.ToString("0.0000")).Concat(shapes));
        Assert.True(jumps.Sum() > 0.3, "nothing moved");
        for (int i = 0; i < jumps.Count; i++)
        {
            double around = Math.Max(i > 0 ? jumps[i - 1] : 0, i + 1 < jumps.Count ? jumps[i + 1] : 0);
            Assert.False(jumps[i] > 0.02 && jumps[i] > 2.5 * around, $"a pop at sampled frame {i + 1}: {jumps[i]:P1} (around {around:P1})");
        }
    }

    /// Open on the right: the panel is drawn in the theme's background where the body is; the tab bar is under it and
    /// takes real clicks; Home's content takes clicks too (the clip and hit-testing follow the edge).
    [AvaloniaTheory]
    [InlineData(false)] [InlineData(true)]
    public void TheOpenPanelOnTheRight(bool light)
    {
        using var rig = new Rig(NotchEdge.Right, light);
        rig.Open();
        var bmp = rig.Run(rig.Clock.Now + 1.4);
        bmp.Save(Path.Combine(Out("side"), $"open-right-{(light ? "light" : "dark")}.png"), new PngBitmapEncoderOptions());
        var body = rig.Stage.Geometry.Place(rig.M.BodySize);
        var px = new Px(bmp, 2);
        var plain = px.At(body.Right - 40, body.Bottom - 12);    // a plain spot near the body's bottom right
        Assert.True(Px.Dist(plain, LT.Bg) < 12, $"the open body isn't the theme's background: {plain} vs {LT.Bg}");
        // the tab bar under the body, visible and clickable
        Assert.InRange(rig.Stage.PillRect.Y, body.Bottom + rig.M.PillGap - 1, body.Bottom + rig.M.PillGap + 1);
        Assert.Equal(body.Center.X, rig.Stage.PillRect.Center.X, 1);
        Assert.True(rig.Stage.PillOpacity > 0.99);
        int clip = rig.M.VisibleTabs.ToList().IndexOf(Tab.Clipboard);
        rig.Click(new Point(rig.Stage.PillRect.X + rig.Stage.Pill.ButtonCentre(clip), rig.Stage.PillRect.Y + TabPill.RowHeight / 2));
        Assert.Equal(Tab.Clipboard, rig.M.Tab);
        rig.Run(rig.Clock.Now + 0.8);
        // and Settings › Behaviour's position row takes a click (Left), which the shell would then carry out
        Notch.SettingsView.LastPage = SettingsPage.Behaviour;
        try
        {
            rig.M.Tab = Tab.Settings;
            rig.Run(rig.Clock.Now + 0.8);
            var seg = rig.Stage.Body.CurrentSettings!.GetVisualDescendants().OfType<Segmented<NotchEdge>>().First();
            Assert.Equal(NotchEdge.Right, Prefs.Shared.Edge == NotchEdge.Top ? NotchEdge.Right : Prefs.Shared.Edge);
            rig.Frame().Save(Path.Combine(Out("side"), $"settings-position-{(light ? "light" : "dark")}.png"), new PngBitmapEncoderOptions());
            rig.Click(seg.TranslatePoint(seg.OptionCentre(0), rig.Win)!.Value);
            Assert.Equal(NotchEdge.Left, Prefs.Shared.Edge);
        }
        finally { Prefs.Shared.Edge = NotchEdge.Top; Notch.SettingsView.LastPage = SettingsPage.Appearance; }
    }

    /// The hover zones, on the right, through the same tracker: on the pill it swells and opens; just off it nothing;
    /// open, the body and the tab bar under it keep it open, and leaving closes it.
    [Fact]
    public void HoverOnTheRight()
    {
        var m = new NotchModel { Edge = NotchEdge.Right };
        var clock = new ManualClock { Now = 0 };
        var tr = new HoverTracker(m, clock) { HoverDelay = () => 0.1 };
        var g = m.Geometry;
        void At(Point stage, double secs) { for (double t = 0; t <= secs; t += 1 / 60.0) { clock.Now += 1 / 60.0; tr.Tick(g.ToNotch(stage)); } }
        var far = new Point(100, 30);
        At(far, 0.2);
        // on the pill (right edge, halfway down, a few points in)
        At(new Point(755, 230), 0.05);
        Assert.True(m.Hovering);
        At(new Point(755, 230), 0.2);
        Assert.True(m.Expanded);
        // inside the open body and on the tab bar under it: stays open
        At(new Point(200, 200), 0.5); Assert.True(m.Expanded);
        At(g.PillHome(m.BodySize, m.PillGap, 364, 42).Center, 0.5); Assert.True(m.Expanded);
        // well above the body: closes after the delay
        At(new Point(400, 20), 0.5);
        Assert.False(m.Expanded);
        // the closed zone: 56 either side of the pill's middle along the edge, 40 deep (30 + 10)
        At(far, 0.3);
        At(new Point(760 - 39, 230 + 115), 0.03); Assert.True(m.Hovering);
        At(far, 0.3);
        At(new Point(760 - 41, 230), 0.03); Assert.False(m.Hovering);     // too far in from the edge
        At(far, 0.3);
        At(new Point(758, 230 + 118), 0.03); Assert.False(m.Hovering);    // past the end of the zone
    }

    /// The closed pill's live content stacks down the side: music bars, the timer's countdown (fitting the pill's 30 pt
    /// depth, an hour or more included) and the sleeping Zz all sit in the end slot, under Sprout.
    [AvaloniaFact]
    public void LiveActivityStacksDownThePill()
    {
        using var rig = new Rig(NotchEdge.Right);
        var g = rig.Stage.Geometry;
        Rect PillNow() => g.Box(rig.M.ClosedSize.Width, rig.M.ClosedSize.Height);
        // music: bars lit in the lower part of the pill, under Sprout
        rig.M.MusicPlaying = true;
        var bmp = rig.Run(rig.Clock.Now + 1.0);
        bmp.Save(Path.Combine(Out("side"), "pill-music.png"), new PngBitmapEncoderOptions());
        var p = PillNow();
        var px = new Px(bmp, 2);
        int lit = 0;
        for (double y = p.Bottom - 40; y < p.Bottom - 8; y += 0.5) for (double x = p.X + 4; x < p.Right - 4; x += 0.5)
        { var c = px.At(x, y); if (c.R + c.G + c.B > 200) lit++; }
        Assert.True(lit > 20, $"no music bars at the bottom of the pill ({lit})");
        rig.M.MusicPlaying = false;
        // a timer: the countdown in the end slot, inside the pill's depth
        rig.M.Countdown.Duration = 300; rig.M.Countdown.Start();
        bmp = rig.Run(rig.Clock.Now + 1.6);
        bmp.Save(Path.Combine(Out("side"), "pill-timer.png"), new PngBitmapEncoderOptions());
        p = PillNow();
        var cr = rig.Bar.CountdownRect;
        var barAt = rig.Bar.TranslatePoint(new Point(0, 0), rig.Stage)!.Value;
        var onStage = new Rect(barAt.X + cr.X, barAt.Y + cr.Y, cr.Width, cr.Height);
        Assert.Equal("4:59", rig.Bar.CountdownText);
        Assert.True(onStage.Left >= p.Left + 2 && onStage.Right <= p.Right, $"the countdown {onStage} doesn't fit the pill {p}");
        Assert.True(onStage.Top > p.Center.Y, "the countdown isn't in the lower half");
        // an hour or more still fits
        rig.M.Countdown.Reset(); rig.M.Countdown.Duration = 2 * 3600; rig.M.Countdown.Start();
        bmp = rig.Run(rig.Clock.Now + 1.6);
        bmp.Save(Path.Combine(Out("side"), "pill-timer-hours.png"), new PngBitmapEncoderOptions());
        cr = rig.Bar.CountdownRect; p = PillNow();
        Assert.Equal("1h59", rig.Bar.CountdownText);
        Assert.True(cr.Width <= p.Width, $"a long countdown ({rig.Bar.CountdownText}, {cr.Width:0.0} wide) overflows the {p.Width:0} pill");
        rig.M.Countdown.Reset();
        // asleep: the Zz at the end
        rig.M.Buddy.Away = true;
        for (int i = 0; i < 40; i++) { rig.Bar.CheckSleep(); rig.Step(rig.Clock.Now + 1 / 30.0); }
        bmp = rig.Run(rig.Clock.Now + 0.4);
        bmp.Save(Path.Combine(Out("side"), "pill-zz.png"), new PngBitmapEncoderOptions());
        Assert.True(rig.Bar.ZzShown > 0.9);
    }

    /// The bubble on the right: the pill swells out of the edge into it (flush right, centred), and its button takes
    /// a real click.
    [AvaloniaFact]
    public void TheBubbleOnTheRight()
    {
        using var rig = new Rig(NotchEdge.Right);
        rig.M.ShowPeek(Peek.Hydrate, rig.Clock.Now, 40);
        var bmp = rig.Run(rig.Clock.Now + 1.2);
        bmp.Save(Path.Combine(Out("side"), "bubble-right.png"), new PngBitmapEncoderOptions());
        var g = rig.Stage.Geometry;
        var bubble = g.Place(rig.M.PeekSize).Inflate(new Thickness(0, 10));
        Assert.True(Near(rig.Stage.ShapeBounds, bubble, 1), $"bubble {rig.Stage.ShapeBounds}, expected {bubble}");
        var drank = rig.Stage.Peek.DrankButton;
        int glasses = rig.M.Water.Count;
        rig.Click(drank.TranslatePoint(new Point(drank.Bounds.Width / 2, 14), rig.Win)!.Value);
        Assert.Equal(glasses + 1, rig.M.Water.Count);
    }

    /// Moving to the other edge (the shell does it with the notch closed): the closed pill follows at once.
    [AvaloniaFact]
    public void MovingToTheOtherEdge()
    {
        using var rig = new Rig(NotchEdge.Right);
        rig.M.Edge = NotchEdge.Left;
        rig.Run(rig.Clock.Now + 0.5);
        var want = rig.Stage.Geometry.Box(rig.M.ClosedSize.Width, rig.M.ClosedSize.Height);
        Assert.Equal(NotchEdge.Left, rig.Stage.Geometry.Edge);
        Assert.True(Near(rig.Stage.ShapeBounds, want, 7), $"after moving: {rig.Stage.ShapeBounds}, expected about {want}");
        Assert.True(rig.Stage.ShapeBounds.Left < 1);
    }
}
