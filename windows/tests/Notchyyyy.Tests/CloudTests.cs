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

/// The cloud (the Mac's 1.8): its shape, every mood and accent, the puffs moving frame by frame, the closed pill,
/// Home, and the third icon in the picker.
public class CloudTests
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
            SproutPainter.Draw(c, rect, SproutPose.For(m, t), t, default, 0, true, m == SproutMood.Music ? 1 : 0, null, accent, light, 1, Character.Cloud);
        }
        return bmp;
    }

    /// The shape: one outline (no pinholes where puffs meet), flat on the floor, its biggest puff just right of centre.
    [Fact]
    public void TheShape()
    {
        var parts = new CloudParts(default, 0, 0);
        using var o = parts.Outline();
        var b = o.TightBounds;
        Assert.Equal(CloudParts.Bottom, b.Bottom, 2);              // flat on the floor line
        Assert.InRange(b.Left, 6.5, 7.5); Assert.InRange(b.Right, 92.5, 93.5);
        // one piece: every point between the puffs' centres is inside it
        foreach (var (c, _) in CloudParts.Rest)
            for (double u = 0; u <= 1; u += 0.05)
                Assert.True(o.Contains((float)(c.X + (50 - c.X) * u), (float)(c.Y + (70 - c.Y) * u)));
        Assert.True(o.Contains(50, 60) && o.Contains(40, 58) && o.Contains(64, 60), "a pinhole where the puffs meet");
        // lively, it puffs up; worn out, it sinks
        double Fluff(SproutMood m) { var p = SproutPose.For(m, 1); return new CloudParts(p.Motion, 1, p.Hurt).Fluff; }
        Assert.True(Fluff(SproutMood.Cheer) > 0.9 && Fluff(SproutMood.Tired) < -0.9 && Math.Abs(Fluff(SproutMood.Idle)) < 1e-9);
        var tired = SproutPose.For(SproutMood.Tired, 1);
        Assert.True(new CloudParts(tired.Motion, 1, 0).Puffs()[1].C.Y > CloudParts.Rest[1].C.Y + 2, "the top puff doesn't sink when tired");
    }

    [Fact]
    public void FourteenMoodsInEveryAccent()
    {
        var dir = Out("cloud");
        foreach (var accent in Enum.GetValues<Accent>())
        foreach (var light in new[] { false, true })
        {
            using var data = SKImage.FromBitmap(DrawSheet(accent, light)).Encode(SKEncodedImageFormat.Png, 100);
            File.WriteAllBytes(Path.Combine(dir, $"moods-{accent.ToString().ToLowerInvariant()}-{(light ? "light" : "dark")}.png"), data.ToArray());
        }
        // wider than Sprout: body colour where Sprout's circle ends (idle, design x = 10, y = 80 → (52, 140))
        var cloud = DrawSheet(Accent.Orange, false);
        var p = cloud.GetPixel(52, 140);
        Assert.True(p.Red + p.Green + p.Blue > 300, $"no wide base: {p}");
    }

    /// Mood to mood through the real tween at 60 fps: the puffs never snap (no frame moves much more than its
    /// neighbours), and nothing jumps faster than the blend itself allows.
    [Theory]
    [InlineData(SproutMood.Running, SproutMood.Sleepy)]
    [InlineData(SproutMood.Surprised, SproutMood.Dizzy)]
    [InlineData(SproutMood.Dizzy, SproutMood.Love)]
    [InlineData(SproutMood.Idle, SproutMood.Tired)]
    [InlineData(SproutMood.Tired, SproutMood.Charging)]
    [InlineData(SproutMood.Idle, SproutMood.Music)]
    public void PuffsMoveSmoothly(SproutMood from, SproutMood to)
    {
        var tween = new SproutTween();
        (double X, double Y, double R)[]? prev = null;
        var d = new List<double>();
        for (int f = 0; f < 90; f++)
        {
            double t = 10 + f / 60.0;
            var (pose, _) = tween.Pose(f < 20 ? from : to, default, t);
            var puffs = new CloudParts(pose.Motion, t, pose.Hurt).Puffs().Select(p => (X: (double)p.C.X, Y: (double)p.C.Y, R: p.R)).ToArray();
            if (prev is not null) d.Add(puffs.Zip(prev, (a, b) => Math.Abs(a.X - b.X) + Math.Abs(a.Y - b.Y) + Math.Abs(a.R - b.R)).Max());
            prev = puffs;
        }
        File.WriteAllText(Path.Combine(Out("cloud-motion"), $"{from}-{to}.txt".ToLowerInvariant()), string.Join("\n", d.Select(x => x.ToString("0.000"))));
        for (int i = 0; i < d.Count; i++)
        {
            double around = Math.Max(i > 0 ? d[i - 1] : 0, i + 1 < d.Count ? d[i + 1] : 0);
            Assert.False(d[i] > 0.6 && d[i] > 2.2 * around, $"{from} → {to}: a snap at frame {i + 1}: {d[i]:0.00} (around {around:0.00})");
        }
    }

    /// The same, drawn: no frame changes much more than its neighbours (the float, the glow, the outline together).
    [Theory]
    [InlineData(SproutMood.Running, SproutMood.Sleepy)]
    [InlineData(SproutMood.Idle, SproutMood.Music)]
    [InlineData(SproutMood.Surprised, SproutMood.Dizzy)]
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
                SproutPainter.Draw(c, new Rect(30, 40, 180, 180), pose, t, default, 0, true, hp, phase, Accent.Blue, false, 1, Character.Cloud);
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
            Prefs.Shared.Character = Character.Cloud;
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
    public void TheCloudInTheClosedPill()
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
            bmp.Save(Path.Combine(Out("cloud"), $"pill-{name}.png"), new PngBitmapEncoderOptions());
            Assert.True(rig.Stage.Buddy.Showing == expect, $"{name}: {rig.Stage.Buddy.Showing}");
        }
    }

    [AvaloniaTheory]
    [InlineData(false, false)] [InlineData(true, false)] [InlineData(true, true)]
    public void HomesCloud(bool light, bool tired)
    {
        using var rig = new Rig(light, open: true);
        if (tired) rig.M.Battery.Set(0.12, false, rig.Clock.Now);
        var bmp = rig.Run(rig.Clock.Now + 1.2);
        bmp.Save(Path.Combine(Out("cloud"), $"home-{(light ? "light" : "dark")}{(tired ? "-tired" : "")}.png"), new PngBitmapEncoderOptions());
        var big = rig.Stage.Body.CurrentHome!.Sprout;
        Assert.Equal(tired ? SproutMood.Tired : SproutMood.Idle, big.Showing);
        rig.Win.MouseMove(rig.At(big, new Point(big.BoxSize / 2, big.BoxSize * 0.45)), RawInputModifiers.None);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("Poke the cloud, or pet it", ToolTip.GetTip(big));
    }

    /// The picker has three icons now; the cloud chosen, "Cloud in the notch".
    [AvaloniaTheory]
    [InlineData(false)] [InlineData(true)]
    public void ThePickerHasTheCloud(bool light)
    {
        Notch.SettingsView.LastPage = SettingsPage.Extras;
        using var rig = new Rig(light, open: true, tab: Tab.Settings);
        var settings = rig.Stage.Body.CurrentSettings!;
        var picker = settings.CharacterPickerShown!;
        var bmp = rig.Run(rig.Clock.Now + 0.5);
        bmp.Save(Path.Combine(Out("cloud"), $"picker-{(light ? "light" : "dark")}.png"), new PngBitmapEncoderOptions());
        Assert.Equal(3 + 4 * 34 + 3 * 2 + 3, picker.Width);      // four icons now (the ghost too)
        Assert.Contains("Cloud in the notch", settings.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text));
        var px = new Px(bmp, 2);
        Color Icon(int i) { var q = rig.At(picker, picker.OptionCentre(i)); return px.At(q.X, q.Y + 1); }
        Assert.True(Px.Dist(Icon(2), LT.AccentColor) < 60, $"cloud icon not accent: {Icon(2)}");
        Assert.True(Px.Dist(Icon(1), LT.Muted) < 60, $"cat icon not muted: {Icon(1)}");
        rig.Click(rig.At(picker, picker.OptionCentre(1)));
        Assert.Equal(Character.Cat, Prefs.Shared.Character);
        Assert.Contains("Cat in the notch", settings.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text));
    }
}
