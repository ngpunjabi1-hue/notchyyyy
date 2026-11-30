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

/// The cat (the Mac's 1.8): the setting, the drawing in every mood and accent, its moves frame by frame, the closed
/// pill, Home, and the icon-only picker in Settings › Extras.
public class CatTests
{
    static string Out(string name)
    {
        var d = Path.Combine(Environment.GetEnvironmentVariable("NOTCHYYYY_FRAMES") ?? Path.GetTempPath(), name);
        Directory.CreateDirectory(d);
        return d;
    }

    /// The Mac's reference sheet order: row 1 idle, happy, love, cheer, petted, surprised, hurt; row 2 sleepy, tired,
    /// thirsty, charging, running, dizzy, music.
    static readonly SproutMood[] Sheet =
    {
        SproutMood.Idle, SproutMood.Happy, SproutMood.Love, SproutMood.Cheer, SproutMood.Petted, SproutMood.Surprised, SproutMood.Hurt,
        SproutMood.Sleepy, SproutMood.Tired, SproutMood.Thirsty, SproutMood.Charging, SproutMood.Running, SproutMood.Dizzy, SproutMood.Music,
    };

    static SKBitmap DrawSheet(Accent accent, bool light, Character character, double t = 1.0)
    {
        const int cell = 200;
        var bmp = new SKBitmap(cell * 7, cell * 2);
        using var c = new SKCanvas(bmp);
        c.Clear(light ? new SKColor(249, 249, 250) : new SKColor(13, 14, 17));
        for (int i = 0; i < Sheet.Length; i++)
        {
            var m = Sheet[i];
            var rect = new Rect((i % 7) * cell + cell * 0.2, (i / 7) * cell + cell * 0.22, cell * 0.6, cell * 0.6);
            SproutPainter.Draw(c, rect, SproutPose.For(m, t), t, default, 0, true, m == SproutMood.Music ? 1 : 0, null, accent, light, 1, character);
        }
        return bmp;
    }

    static void Save(SKBitmap b, string path)
    {
        using var data = SKImage.FromBitmap(b).Encode(SKEncodedImageFormat.Png, 100);
        File.WriteAllBytes(path, data.ToArray());
    }

    /// All 14 moods (compare with the Mac's ref-cat-14-moods.png), in all 8 accents, dark and light.
    [Fact]
    public void FourteenMoodsInEveryAccent()
    {
        var dir = Out("cat");
        foreach (var accent in Enum.GetValues<Accent>())
        foreach (var light in new[] { false, true })
            Save(DrawSheet(accent, light, Character.Cat), Path.Combine(dir, $"moods-{accent.ToString().ToLowerInvariant()}-{(light ? "light" : "dark")}.png"));
        // the ears really are there: above the circle, left and right of the top, there's body colour for the cat
        // and only background for Sprout
        var cat = DrawSheet(Accent.Orange, false, Character.Cat);
        var sprout = DrawSheet(Accent.Orange, false, Character.Sprout);
        // idle (cell 0): rect 40,44 120×120 → k = 1.2, design (0, 0) at (40, 44); inside the left ear, design (19, 22)
        // (its tip is at about (14, 17)) → (63, 70)
        int Lum(SKBitmap b, int x, int y) { var p = b.GetPixel(x, y); return p.Red + p.Green + p.Blue; }
        Assert.True(Lum(cat, 63, 70) > 300, $"no left ear: {Lum(cat, 63, 70)}");
        Assert.True(Lum(sprout, 63, 70) < 200, $"Sprout has something there: {Lum(sprout, 63, 70)}");
        // the tail, left of the body (design x ≈ 4…14, y ≈ 60) → (45…57, 116)
        int tail = 0;
        for (int x = 42; x < 60; x++) for (int y = 100; y < 130; y++) if (Lum(cat, x, y) > 300) tail++;
        Assert.True(tail > 20, $"no tail ({tail} bright pixels)");
    }

    /// The ears from the blended moods: up when happy or startled, flat when sleepy, tired or hurt.
    [Fact]
    public void EarsFollowTheMood()
    {
        double P(SproutMood m) { var p = SproutPose.For(m, 1); return CatParts.Perk(p.Motion, p.Hurt); }
        Assert.Equal(0, P(SproutMood.Idle), 6);
        Assert.Equal(1, P(SproutMood.Happy), 6);
        Assert.Equal(1.2, P(SproutMood.Surprised), 6);
        Assert.Equal(-1, P(SproutMood.Sleepy), 6);
        Assert.Equal(-1.2, P(SproutMood.Tired), 6);
        Assert.Equal(-0.8, P(SproutMood.Hurt), 6);
        Assert.Equal(-0.3, P(SproutMood.Dizzy), 6);
        // the ear flick: 0.22 s every 5.3 s, on the left ear only
        var w = SproutPose.For(SproutMood.Idle, 1).Motion;
        SKPoint[] Pts(double t) { using var o = new CatParts(0, w, t, 0, 0).Outline(); return o.Points; }
        double Moved(bool left) => Pts(1).Zip(Pts(5.3 + 0.11), (a, b) => (a.X < 50) == left ? Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y)) : 0).Max();
        Assert.True(Moved(left: true) > 5, $"the left ear doesn't flick ({Moved(true):0.0})");     // 9° at its tip, ~8 units
        Assert.True(Moved(left: false) < 0.01, "the right ear moved");
    }

    /// Mood to mood, frame by frame at 60 fps through the real tween: the ears and tail travel smoothly. They can move
    /// fast (the tail swings ~70 units in 0.45 s, up to ~7 a frame mid-blend), so the check is that no frame moves
    /// much more than the frames either side (a snap), and that it all settles. The pairs the Mac checked by eye, and more.
    [Theory]
    [InlineData(SproutMood.Running, SproutMood.Sleepy)]
    [InlineData(SproutMood.Surprised, SproutMood.Dizzy)]
    [InlineData(SproutMood.Dizzy, SproutMood.Love)]
    [InlineData(SproutMood.Idle, SproutMood.Tired)]
    [InlineData(SproutMood.Sleepy, SproutMood.Happy)]
    [InlineData(SproutMood.Tired, SproutMood.Charging)]
    [InlineData(SproutMood.Idle, SproutMood.Music)]
    public void TransitionsAreSmooth(SproutMood from, SproutMood to)
    {
        var tween = new SproutTween();
        SKPoint[]? prev = null;
        double worst = 0;
        var frames = new List<string>();
        for (int f = 0; f < 90; f++)
        {
            double t = 10 + f / 60.0;
            var (pose, _) = tween.Pose(f < 20 ? from : to, default, t);
            var (_, phase) = tween.Accessories(false, 1, t);
            var parts = new CatParts(CatParts.Perk(pose.Motion, pose.Hurt), pose.Motion, t, phase, pose.Hurt);
            using var o = parts.Outline();
            using var tail = parts.Tail();
            var pts = o.Points.Concat(tail.Points).ToArray();
            if (prev is not null && prev.Length == pts.Length)
            {
                double m = pts.Zip(prev, (a, b) => Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y))).Max();
                worst = Math.Max(worst, m);
                frames.Add($"{f}: {m:0.00}");
            }
            prev = pts;
        }
        File.WriteAllLines(Path.Combine(Out("cat-motion"), $"{from}-{to}.txt".ToLowerInvariant()), frames);
        var d = frames.Select(l => double.Parse(l[(l.IndexOf(':') + 2)..], System.Globalization.CultureInfo.InvariantCulture)).ToList();
        for (int i = 0; i < d.Count; i++)
        {
            double around = Math.Max(i > 0 ? d[i - 1] : 0, i + 1 < d.Count ? d[i + 1] : 0);
            Assert.False(d[i] > 1 && d[i] > 2.2 * around, $"{from} → {to}: a snap at frame {i + 1}: {d[i]:0.00} units (around {around:0.00})");
        }
        Assert.True(worst < 9, $"{from} → {to}: too fast, {worst:0.00} units in a frame");
    }

    /// The same mood change drawn and filmed at 60 fps: no frame changes much more than its neighbours (no snap).
    [Theory]
    [InlineData(SproutMood.Running, SproutMood.Sleepy)]
    [InlineData(SproutMood.Surprised, SproutMood.Dizzy)]
    [InlineData(SproutMood.Idle, SproutMood.Music)]
    public void TransitionsHaveNoPops(SproutMood from, SproutMood to)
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
                SproutPainter.Draw(c, new Rect(30, 40, 180, 180), pose, t, default, 0, true, hp, phase, Accent.Orange, false, 1, Character.Cat);
            }
            if (prev is not null)
            {
                double d = 0;
                for (int y = 0; y < 240; y += 2) for (int x = 0; x < 240; x += 2)
                { var a = bmp.GetPixel(x, y); var b = prev.GetPixel(x, y); d += Math.Abs(a.Red - b.Red) + Math.Abs(a.Green - b.Green) + Math.Abs(a.Blue - b.Blue); }
                jumps.Add(d / (120 * 120 * 765.0));
            }
            prev = bmp;
        }
        File.WriteAllText(Path.Combine(Out("cat-motion"), $"pixels-{from}-{to}.txt".ToLowerInvariant()), string.Join("\n", jumps.Select(j => j.ToString("0.00000"))));
        double floor = 0.25 * jumps.Max();
        for (int i = 0; i < jumps.Count; i++)
        {
            double around = Math.Max(i > 0 ? jumps[i - 1] : 0, i + 1 < jumps.Count ? jumps[i + 1] : 0);
            Assert.False(jumps[i] > floor && jumps[i] > 2.5 * around, $"{from} → {to}: a pop at frame {i + 1}: {jumps[i]:P3} (around {around:P3})");
        }
    }

    // ---------------- the setting ----------------

    [Fact]
    public void TheSetting()
    {
        var dir = Path.Combine(Path.GetTempPath(), "notchyyyy-character-" + Guid.NewGuid().ToString("N"));
        var file = Path.Combine(dir, "settings.json");
        try
        {
            Directory.CreateDirectory(dir);
            var p = Prefs.Load(file);
            Assert.Equal(Character.Sprout, p.Character);
            p.Character = Character.Cat;
            Assert.Contains("\"Character\": \"Cat\"", File.ReadAllText(file));
            Assert.Equal(Character.Cat, Prefs.Load(file).Character);
            p.Character = Character.Ghost;
            Assert.Equal(Character.Ghost, Prefs.Load(file).Character);
            // a name this version doesn't know reads as Sprout, and the rest of the settings survive
            p.UserName = "Robin";
            File.WriteAllText(file, File.ReadAllText(file).Replace("\"Ghost\"", "\"Dragon\""));
            var back = Prefs.Load(file);
            Assert.Equal(Character.Sprout, back.Character);
            Assert.Equal("Robin", back.UserName);
            p.Character = Character.Cat; p.Reset();
            Assert.Equal(Character.Sprout, p.Character);
        }
        finally { try { Directory.Delete(dir, true); } catch { } }
        Assert.Equal("Sprout", Character.Sprout.Called());
        Assert.Equal("the cat", Character.Cat.Called());
        Assert.Equal("The cat", Character.Cat.CalledCap());
        Assert.Equal(new[] { Character.Sprout, Character.Cat, Character.Cloud, Character.Ghost }, CharacterInfo.Available);
        Assert.Equal("The ghost", Character.Ghost.CalledCap());
        Assert.Equal("the cloud", Character.Cloud.Called());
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
            Prefs.Shared.Character = Character.Cat;
            M.Buddy.Hour = () => 14;
            M.Tab = tab;
            Stage = new NotchStage(M, Clock) { Width = 820, Height = 430 };
            Win = new Window { Width = 820, Height = 430, Content = new Grid { Background = new SolidColorBrush(Color.FromRgb(140, 160, 190)), Children = { Stage } } };
            Win.Show();
            Win.SetRenderScaling(2);
            Stage.Buddy.FpsOverride = 0;
            if (open) { Clock.Now = 1.1; M.Expanded = true; }
            Run(Clock.Now + 1.4);
        }
        /// Sprout (the cat) draws on the render thread; its frames advance when one is captured: every fourth step.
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
        public Point Centre(Control c, Point local) => c.TranslatePoint(local, Win)!.Value;
        public void Click(Point p) { Win.MouseMove(p, RawInputModifiers.None); Win.MouseDown(p, MouseButton.Left); Win.MouseUp(p, MouseButton.Left); Dispatcher.UIThread.RunJobs(); }
        public void Dispose()
        {
            Win.Close();
            Prefs.Shared.Appearance = Appearance.Dark; Prefs.Shared.Character = Character.Sprout;
            Notch.SettingsView.LastPage = SettingsPage.Appearance;
        }
    }

    /// The closed pill with the cat: idle, music (headphones), away (asleep, Zz), low battery (tired: flat tail, sweat),
    /// just plugged in (charging), as the Mac's ref-cat-closed-notch.png.
    [AvaloniaFact]
    public void TheCatInTheClosedPill()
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
            bmp.Save(Path.Combine(Out("cat"), $"pill-{name}.png"), new PngBitmapEncoderOptions());
            Assert.True(rig.Stage.Buddy.Showing == expect, $"{name}: {rig.Stage.Buddy.Showing}");
            // the pill's cat has ears: body colour above the circle's top-left, inside the pill (with music the
            // headphone band passes over that spot, as on the Mac)
            if (name == "music") continue;
            var px = new Px(bmp, 2);
            var b = rig.Stage.Buddy;
            double k = b.BoxSize * 1.3 * 0.77 / 100, ox = (b.BoxSize - b.BoxSize * 1.3) / 2 + b.BoxSize * 1.3 * 0.115;
            // the area up and left of the round head, outside the circle, where a raised or flattened left ear sits
            int bright = 0;
            for (double y = 14; y <= 36; y += 1.5)
            for (double x = 8; x <= 38; x += 1.5)
            {
                if ((x - 50) * (x - 50) + (y - 56) * (y - 56) <= 37 * 37) continue;
                var q = b.TranslatePoint(new Point(ox + x * k, ox + y * k), rig.Win)!.Value;
                if (q.Y < 0.5) continue;
                var c = px.At(q.X, q.Y);
                if (c.R + c.G + c.B > 300) bright++;
            }
            Assert.True(bright >= 3, $"{name}: no ear ({bright} bright samples)");
        }
    }

    /// Home's big cat, dark and light (light and tired as the Mac's ref-cat-home-light-tired.png: amber whiskers).
    [AvaloniaTheory]
    [InlineData(false, false)] [InlineData(true, false)] [InlineData(true, true)]
    public void HomesCat(bool light, bool tired)
    {
        using var rig = new Rig(light, open: true);
        if (tired) rig.M.Battery.Set(0.12, false, rig.Clock.Now);
        var bmp = rig.Run(rig.Clock.Now + 1.2);
        bmp.Save(Path.Combine(Out("cat"), $"home-{(light ? "light" : "dark")}{(tired ? "-tired" : "")}.png"), new PngBitmapEncoderOptions());
        var big = rig.Stage.Body.CurrentHome!.Sprout;
        Assert.Equal(tired ? SproutMood.Tired : SproutMood.Idle, big.Showing);
        // the hover help names it
        rig.Win.MouseMove(rig.Centre(big, new Point(big.BoxSize / 2, big.BoxSize * 0.45)), RawInputModifiers.None);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("Poke the cat, or pet it", ToolTip.GetTip(big));
    }

    /// Settings › Extras: the Character row first (icons only, no names, no tooltip), then "Cat in the notch". Clicking
    /// the circle brings Sprout back and the row says so.
    [AvaloniaTheory]
    [InlineData(false)] [InlineData(true)]
    public void ThePicker(bool light)
    {
        Notch.SettingsView.LastPage = SettingsPage.Extras;
        using var rig = new Rig(light, open: true, tab: Tab.Settings);
        var settings = rig.Stage.Body.CurrentSettings!;
        var picker = settings.CharacterPickerShown!;
        var bmp = rig.Run(rig.Clock.Now + 0.5);
        bmp.Save(Path.Combine(Out("cat"), $"picker-{(light ? "light" : "dark")}.png"), new PngBitmapEncoderOptions());
        Assert.Null(ToolTip.GetTip(picker));
        Assert.Equal("Character: Cat", Avalonia.Automation.AutomationProperties.GetName(picker));
        var texts = settings.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text).ToList();
        Assert.Contains("Character", texts);
        Assert.Contains("Who lives in your notch", texts);
        Assert.Contains("Cat in the notch", texts);
        Assert.DoesNotContain("Sprout", texts);                    // no names by the icons
        // the chosen icon (the cat) in the accent, the other (Sprout) muted
        var px = new Px(bmp, 2);
        Color At(int i) { var q = rig.Centre(picker, picker.OptionCentre(i)); return px.At(q.X, q.Y + 2); }
        Assert.True(Px.Dist(At(1), LT.AccentColor) < 60, $"cat icon not accent: {At(1)}");
        Assert.True(Px.Dist(At(0), LT.Muted) < 60, $"Sprout icon not muted: {At(0)}");
        // click Sprout: chosen, saved, and the row below follows
        rig.Click(rig.Centre(picker, picker.OptionCentre(0)));
        Assert.Equal(Character.Sprout, Prefs.Shared.Character);
        Assert.Contains("Sprout in the notch", settings.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text));
        rig.Run(rig.Clock.Now + 0.6).Save(Path.Combine(Out("cat"), $"picker-{(light ? "light" : "dark")}-sprout.png"), new PngBitmapEncoderOptions());
    }

    /// The water goal bubble names the cat; setup still says Sprout.
    [AvaloniaFact]
    public void TextFollowsTheCharacter()
    {
        using var rig = new Rig();
        for (int i = 0; i < rig.M.Water.Goal; i++) rig.M.Water.Drank();
        rig.M.ShowPeek(Peek.Cheer, rig.Clock.Now, 2);
        rig.Run(rig.Clock.Now + 0.4);
        Assert.Equal("Goal reached. The cat is thriving", rig.Stage.Peek.Detail);
        var setup = new OnboardingView(rig.M, rig.Clock);
        var sprout = (SproutView)typeof(OnboardingView).GetField("_sprout", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.GetValue(setup)!;
        Assert.Equal(Character.Sprout, sprout.Character);     // setup is always Sprout
    }
}
