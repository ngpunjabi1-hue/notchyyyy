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
using Notchyyyy.Sprout;
using Notchyyyy.Theme;
using SkiaSharp;
using Xunit;
using Px = Notchyyyy.Tests.MediaTests.Px;

namespace Notchyyyy.Tests;

/// The ghost (the Mac's 1.8): the hem above all (three equal scallops meeting in neat points; only a sideways sway
/// moves them), the float, the arms, every mood and accent, motion frame by frame, and the app.
public class GhostTests
{
    static string Out(string name)
    {
        var d = Path.Combine(Environment.GetEnvironmentVariable("NOTCHYYYY_FRAMES") ?? Path.GetTempPath(), name);
        Directory.CreateDirectory(d);
        return d;
    }

    static readonly SproutMood[] Sheet =
    {
        SproutMood.Idle, SproutMood.Happy, SproutMood.Love, SproutMood.Cheer, SproutMood.Petted, SproutMood.Surprised, SproutMood.Hurt,
        SproutMood.Sleepy, SproutMood.Tired, SproutMood.Thirsty, SproutMood.Charging, SproutMood.Running, SproutMood.Dizzy, SproutMood.Music,
    };

    /// The hem, in every mood and at many moments: the scallops meet in neat points at x 60 and 40 (just under the hem
    /// line is outside there), each scallop is as deep as the others and as deep as always (≈ 87.4: only the sideways
    /// sway changes), and the sides are straight (x 20 and 80 from the dome down to the hem).
    [Fact]
    public void TheHemIsThreeEqualScallops()
    {
        foreach (var mood in Sheet)
        for (double t = 0; t < 6; t += 0.37)
        {
            var p = SproutPose.For(mood, t);
            using var o = new GhostParts(p.Motion, t, p.Hurt).Outline();
            string at = $"{mood} t {t:0.00}";
            // neat points between the scallops: a notch under each meeting point. The scallops meet in a cusp (their
            // curves arrive and leave almost parallel), so the gap opens gradually below the point, leaning with the sway
            bool Notch(float x)
            {
                for (float y = 78.4f; y <= 84; y += 0.2f)
                    for (float dx = -3f; dx <= 3f; dx += 0.1f) if (!o.Contains(x + dx, y)) return true;
                return false;
            }
            Assert.True(Notch(60), $"{at}: no point between scallops 1 and 2");
            Assert.True(Notch(40), $"{at}: no point between scallops 2 and 3");
            Assert.True(o.Contains(60, 77.0f) && o.Contains(40, 77.0f), $"{at}: the hem line isn't at 78");
            // each scallop's depth: the lowest y inside it
            double Depth(float x0, float x1)
            {
                double best = 0;
                for (float y = 84; y < 90; y += 0.05f)
                    for (float x = x0; x <= x1; x += 0.25f)
                        if (o.Contains(x, y)) best = Math.Max(best, y);
                return best;
            }
            var d = new[] { Depth(61, 79), Depth(41, 59), Depth(21, 39) };
            foreach (var v in d) Assert.InRange(v, 87.375 - 0.15, 87.375 + 0.1);
            Assert.True(d.Max() - d.Min() < 0.15, $"{at}: scallops of different depths {string.Join(", ", d.Select(v => v.ToString("0.00")))}");
            // straight sides: just inside x 20 and 80 is the body, just outside isn't (clear of the arms at y 52 and 74)
            foreach (var y in new[] { 52f, 74f })
            {
                Assert.True(o.Contains(20.4f, y) && o.Contains(79.6f, y), $"{at}: sides not at 20 / 80 (y {y})");
                Assert.False(o.Contains(19.0f, y) || o.Contains(81.0f, y), $"{at}: sides bulge (y {y})");
            }
        }
    }

    /// The sway: it ripples (each scallop out of step with the next), it's gentle (≤ 1.4), slower and smaller when worn
    /// out, and running makes the scallops trail.
    [Fact]
    public void TheHemSways()
    {
        var idle = SproutPose.For(SproutMood.Idle, 1).Motion;
        double Max(SproutMotion w) => Enumerable.Range(0, 200).Max(i => new GhostParts(w, i * 0.05, 0).Sways().Max(Math.Abs));
        Assert.InRange(Max(idle), 1.3, 1.4001);
        Assert.InRange(Max(SproutPose.For(SproutMood.Tired, 1).Motion), 0.5, 0.57);
        var run = new GhostParts(SproutPose.For(SproutMood.Running, 1).Motion, 1, 0).Sways();
        Assert.All(run, s => Assert.True(s < -1.0, "running: the scallops should trail"));
        var s3 = new GhostParts(idle, 1, 0).Sways();
        Assert.False(s3[0] == s3[1] && s3[1] == s3[2], "the scallops sway in step (no ripple)");
    }

    /// The arms rise with lively moods (cheering waves them), and hang when worn out.
    [Fact]
    public void TheArms()
    {
        double A(SproutMood m, double t = 1) { var p = SproutPose.For(m, t); return new GhostParts(p.Motion, t, p.Hurt).ArmAngle(left: true); }
        Assert.Equal(145, A(SproutMood.Idle), 6);
        Assert.True(A(SproutMood.Happy) > 185, $"happy arms not raised: {A(SproutMood.Happy):0}");
        Assert.InRange(A(SproutMood.Tired), 124.9, 125.1);           // hanging
        var cheer = Enumerable.Range(0, 60).Select(i => A(SproutMood.Cheer, i / 60.0)).ToList();
        Assert.True(cheer.Max() - cheer.Min() > 30, "cheering doesn't wave");
        var p = SproutPose.For(SproutMood.Surprised, 1.3);          // lively, no wave
        var g = new GhostParts(p.Motion, 1.3, 0);
        Assert.Equal(180 - g.ArmAngle(true), g.ArmAngle(false), 6);   // the right mirrors the left
    }

    static SKBitmap DrawSheet(Accent accent, bool light, double t = 1.0)
    {
        const int cell = 200;
        var bmp = new SKBitmap(cell * 7, cell * 2);
        using var c = new SKCanvas(bmp);
        c.Clear(light ? new SKColor(249, 249, 250) : new SKColor(13, 14, 17));
        for (int i = 0; i < Sheet.Length; i++)
        {
            var m = Sheet[i];
            var rect = new Rect((i % 7) * cell + cell * 0.2, (i / 7) * cell + cell * 0.22, cell * 0.6, cell * 0.6);
            SproutPainter.Draw(c, rect, SproutPose.For(m, t), t, default, 0, true, m == SproutMood.Music ? 1 : 0, null, accent, light, 1, Character.Ghost);
        }
        return bmp;
    }

    /// All 14 moods (compare with the Mac's ref-ghost-14-moods.png) in all 8 accents; it floats (the hem never lands).
    [Fact]
    public void FourteenMoodsInEveryAccent()
    {
        var dir = Out("ghost");
        foreach (var accent in Enum.GetValues<Accent>())
        foreach (var light in new[] { false, true })
        {
            using var data = SKImage.FromBitmap(DrawSheet(accent, light)).Encode(SKEncodedImageFormat.Png, 100);
            File.WriteAllBytes(Path.Combine(dir, $"moods-{accent.ToString().ToLowerInvariant()}-{(light ? "light" : "dark")}.png"), data.ToArray());
        }
        // floating: in every mood, a row of pixels between the hem and the floor is just the faint shadow and glow
        var sheet = DrawSheet(Accent.Orange, false);
        for (int i = 0; i < Sheet.Length; i++)
        {
            // cell: rect 120 wide at (40, 44) → k 1.2; the floor (design 92) at y 154; just above it, design 90 → 152
            int ox = (i % 7) * 200 + 40, oy = (i / 7) * 200 + 44;
            int bright = 0;
            for (int x = ox + 24; x < ox + 96; x++) { var p = sheet.GetPixel(x, oy + (int)(90.6 * 1.2)); if (p.Red + p.Green + p.Blue > 420) bright++; }
            Assert.True(bright < 4, $"{Sheet[i]}: the ghost touches the floor ({bright} bright pixels just above it)");
        }
    }

    /// Mood to mood at 60 fps: the hem's sway and the arms move without snapping.
    [Theory]
    [InlineData(SproutMood.Idle, SproutMood.Cheer)]
    [InlineData(SproutMood.Running, SproutMood.Sleepy)]
    [InlineData(SproutMood.Happy, SproutMood.Tired)]
    [InlineData(SproutMood.Surprised, SproutMood.Dizzy)]
    public void MovesWithoutSnapping(SproutMood from, SproutMood to)
    {
        var tween = new SproutTween();
        double[]? prev = null;
        var d = new List<double>();
        for (int f = 0; f < 90; f++)
        {
            double t = 10 + f / 60.0;
            var (pose, _) = tween.Pose(f < 20 ? from : to, default, t);
            var g = new GhostParts(pose.Motion, t, pose.Hurt);
            var v = g.Sways().Concat(new[] { g.ArmAngle(true) / 10, g.ArmAngle(false) / 10 }).ToArray();
            if (prev is not null) d.Add(v.Zip(prev, (a, b) => Math.Abs(a - b)).Max());
            prev = v;
        }
        File.WriteAllText(Path.Combine(Out("ghost-motion"), $"{from}-{to}.txt".ToLowerInvariant()), string.Join("\n", d.Select(x => x.ToString("0.000"))));
        for (int i = 0; i < d.Count; i++)
        {
            double around = Math.Max(i > 0 ? d[i - 1] : 0, i + 1 < d.Count ? d[i + 1] : 0);
            Assert.False(d[i] > 0.5 && d[i] > 2.2 * around, $"{from} → {to}: a snap at frame {i + 1}: {d[i]:0.00} (around {around:0.00})");
        }
    }

    /// Drawn, frame by frame: no pops (the float, the glow, the hem and arms together).
    [Theory]
    [InlineData(SproutMood.Idle, SproutMood.Cheer)]
    [InlineData(SproutMood.Running, SproutMood.Sleepy)]
    [InlineData(SproutMood.Idle, SproutMood.Music)]
    public void NoPopsDrawn(SproutMood from, SproutMood to)
    {
        var tween = new SproutTween();
        SKBitmap? prev = null;
        var jumps = new List<double>();
        for (int f = 0; f < 70; f++)
        {
            double t = 20 + f / 60.0;
            var mood = f < 15 ? from : to;
            var (pose, _) = tween.Pose(mood, default, t);
            var (hp, phase) = tween.Accessories(mood == SproutMood.Music, 1, t);
            var bmp = new SKBitmap(240, 240);
            using (var c = new SKCanvas(bmp))
            {
                c.Clear(new SKColor(13, 14, 17));
                SproutPainter.Draw(c, new Rect(30, 40, 180, 180), pose, t, default, 0, true, hp, phase, Accent.Teal, false, 1, Character.Ghost);
            }
            if (prev is not null)
            {
                double s = 0;
                for (int y = 0; y < 240; y += 2) for (int x = 0; x < 240; x += 2)
                { var a = bmp.GetPixel(x, y); var b = prev.GetPixel(x, y); s += Math.Abs(a.Red - b.Red) + Math.Abs(a.Green - b.Green) + Math.Abs(a.Blue - b.Blue); }
                jumps.Add(s / (120 * 120 * 765.0));
            }
            prev = bmp;
        }
        double floor = 0.25 * jumps.Max();
        for (int i = 0; i < jumps.Count; i++)
        {
            double around = Math.Max(i > 0 ? jumps[i - 1] : 0, i + 1 < jumps.Count ? jumps[i + 1] : 0);
            Assert.False(jumps[i] > floor && jumps[i] > 2.5 * around, $"{from} → {to}: a pop at frame {i + 1}: {jumps[i]:P3} (around {around:P3})");
        }
    }

    // ---------------- in the app ----------------

    sealed class Rig : IDisposable
    {
        public readonly NotchModel M = new();
        public readonly ManualClock Clock = new() { Now = 1 };
        public readonly NotchStage Stage;
        public readonly Window Win;
        public Rig(bool light = false, bool open = false, Tab tab = Tab.Home)
        {
            Prefs.Shared.Appearance = light ? Appearance.Light : Appearance.Dark;
            Prefs.Shared.Character = Character.Ghost;
            M.Buddy.Hour = () => 14;
            M.Tab = tab;
            Stage = new NotchStage(M, Clock) { Width = 820, Height = 430 };
            Win = new Window { Width = 820, Height = 430, Content = new Grid { Background = new SolidColorBrush(Color.FromRgb(140, 160, 190)), Children = { Stage } } };
            Win.Show();
            Win.SetRenderScaling(2);
            if (open) { Clock.Now = 1.1; M.Expanded = true; }
            Run(Clock.Now + 1.4);
        }
        public WriteableBitmap Run(double until)
        {
            int i = 0;
            for (double t = Clock.Now; t <= until + 1e-9; t += 1 / 30.0)
            {
                Clock.Now = t; M.TickPeek(t); Stage.Update(t);
                foreach (var v in Stage.GetVisualDescendants().OfType<SproutView>()) { v.FpsOverride = 0; v.InvalidateVisual(); }
                Stage.GetVisualDescendants().OfType<CollapsedBar>().FirstOrDefault()?.CheckSleep();
                Dispatcher.UIThread.RunJobs();
                if (++i % 4 == 0) Win.CaptureRenderedFrame();
            }
            Win.CaptureRenderedFrame();
            return Win.CaptureRenderedFrame()!;
        }
        public Point At(Control c, Point local) => c.TranslatePoint(local, Win)!.Value;
        public void Click(Point p) { Win.MouseMove(p, RawInputModifiers.None); Win.MouseDown(p, MouseButton.Left); Win.MouseUp(p, MouseButton.Left); Dispatcher.UIThread.RunJobs(); }
        public void Dispose()
        {
            Win.Close();
            Prefs.Shared.Appearance = Appearance.Dark; Prefs.Shared.Character = Character.Sprout;
            Notch.SettingsView.LastPage = SettingsPage.Appearance;
        }
    }

    [AvaloniaFact]
    public void TheGhostInTheClosedPill()
    {
        var cases = new (string Name, Action<NotchModel, double> Set, SproutMood Expect)[]
        {
            ("idle", (m, t) => { }, SproutMood.Idle),
            ("music", (m, t) => m.MusicPlaying = true, SproutMood.Music),
            ("away", (m, t) => m.Buddy.Away = true, SproutMood.Sleepy),
            ("low-battery", (m, t) => m.Battery.Set(0.12, false, t), SproutMood.Tired),
            ("plugged-in", (m, t) => { m.Battery.Set(0.4, false, t - 1); m.Battery.Set(0.4, true, t); }, SproutMood.Charging),
        };
        foreach (var (name, set, expect) in cases)
        {
            using var rig = new Rig();
            set(rig.M, rig.Clock.Now);
            var bmp = rig.Run(rig.Clock.Now + 1.4);
            bmp.Save(Path.Combine(Out("ghost"), $"pill-{name}.png"), new PngBitmapEncoderOptions());
            Assert.True(rig.Stage.Buddy.Showing == expect, $"{name}: {rig.Stage.Buddy.Showing}");
        }
    }

    [AvaloniaTheory]
    [InlineData(false, false)] [InlineData(true, false)] [InlineData(true, true)]
    public void HomesGhost(bool light, bool tired)
    {
        using var rig = new Rig(light, open: true);
        if (tired) rig.M.Battery.Set(0.12, false, rig.Clock.Now);
        var bmp = rig.Run(rig.Clock.Now + 1.2);
        bmp.Save(Path.Combine(Out("ghost"), $"home-{(light ? "light" : "dark")}{(tired ? "-tired" : "")}.png"), new PngBitmapEncoderOptions());
        var big = rig.Stage.Body.CurrentHome!.Sprout;
        Assert.Equal(tired ? SproutMood.Tired : SproutMood.Idle, big.Showing);
        rig.Win.MouseMove(rig.At(big, new Point(big.BoxSize / 2, big.BoxSize * 0.45)), RawInputModifiers.None);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("Poke the ghost, or pet it", ToolTip.GetTip(big));
    }

    /// Four icons; the ghost chosen, "Ghost in the notch"; the others muted.
    [AvaloniaTheory]
    [InlineData(false)] [InlineData(true)]
    public void ThePickerHasAllFour(bool light)
    {
        Notch.SettingsView.LastPage = SettingsPage.Extras;
        using var rig = new Rig(light, open: true, tab: Tab.Settings);
        var settings = rig.Stage.Body.CurrentSettings!;
        var picker = settings.CharacterPickerShown!;
        var bmp = rig.Run(rig.Clock.Now + 0.5);
        bmp.Save(Path.Combine(Out("ghost"), $"picker-{(light ? "light" : "dark")}.png"), new PngBitmapEncoderOptions());
        Assert.Contains("Ghost in the notch", settings.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text));
        Assert.Null(ToolTip.GetTip(picker));
        var px = new Px(bmp, 2);
        Color Icon(int i) { var q = rig.At(picker, picker.OptionCentre(i)); return px.At(q.X, q.Y - 1); }
        Assert.True(Px.Dist(Icon(3), LT.AccentColor) < 60, $"ghost icon not accent: {Icon(3)}");
        for (int i = 0; i < 3; i++) Assert.True(Px.Dist(Icon(i), LT.Muted) < 60, $"icon {i} not muted: {Icon(i)}");
        rig.Click(rig.At(picker, picker.OptionCentre(0)));
        Assert.Equal(Character.Sprout, Prefs.Shared.Character);
    }
}
