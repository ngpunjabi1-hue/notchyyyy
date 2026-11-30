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

/// More life for Sprout (the Mac's 1.7.1): petting on Home, the battery (tired when low, a bolt when plugged in),
/// and "Zz" in the closed pill while it sleeps.
public class SproutLifeTests
{
    static string Out(string name)
    {
        var d = Path.Combine(Environment.GetEnvironmentVariable("NOTCHYYYY_FRAMES") ?? Path.GetTempPath(), name);
        Directory.CreateDirectory(d);
        return d;
    }

    // ---------------- the poses ----------------

    [Fact]
    public void TheNewPoses()
    {
        var petted = SproutPose.For(SproutMood.Petted, 1);
        Assert.Equal(0.95, petted.Blush);
        Assert.Equal(1, petted.Motion.Petted);
        Assert.Equal(new Point(0, -1.8), petted.Eyes[0].M);             // blissed arcs
        Assert.Contains(petted.Signs, s => s.Mood == SproutMood.Petted);

        var charging = SproutPose.For(SproutMood.Charging, 1);
        Assert.Equal(0.4, charging.Blush);
        Assert.Equal(1, charging.Motion.Happy);                          // the happy hop
        Assert.Equal(SproutPose.For(SproutMood.Happy, 1).Eyes[0], charging.Eyes[0]);   // ^ ^

        var tired = SproutPose.For(SproutMood.Tired, 1);
        Assert.Equal(1, tired.Pale);
        Assert.Equal(1, tired.Motion.Tired);
        // the eyes droop: / \ (each turned 16° the other way), 3.5 lower
        var (l, r) = (tired.Eyes[0], tired.Eyes[1]);
        Assert.Equal(3.5, l.M.Y, 6);
        Assert.True(l.A.X > l.B.X == r.A.X < r.B.X, "the eyes should lean opposite ways");
        // blending into and out of tired fades the pale wash
        Assert.Equal(0.5, SproutPose.Mix(SproutPose.For(SproutMood.Idle, 1), tired, 0.5).Pale, 6);
    }

    /// Each new mood drawn: the hearts are pink, the bolt yellow, the tired body paler than an idle one.
    [Fact]
    public void TheNewMoodsAsDrawn()
    {
        SKBitmap Draw(SproutMood mood, double t)
        {
            var bmp = new SKBitmap(200, 200);
            using var c = new SKCanvas(bmp);
            c.Clear(SKColors.Black);
            SproutPainter.Draw(c, new Rect(20, 30, 160, 160), SproutPose.For(mood, t), t, accent: Accent.Indigo, light: false, deviceScale: 1);
            using var data = SKImage.FromBitmap(bmp).Encode(SKEncodedImageFormat.Png, 100);
            File.WriteAllBytes(Path.Combine(Out("sprout-life"), $"{mood.ToString().ToLowerInvariant()}.png"), data.ToArray());
            return bmp;
        }
        int Count(SKBitmap b, Func<SKColor, bool> ok) { int n = 0; for (int y = 0; y < b.Height; y++) for (int x = 0; x < b.Width; x++) if (ok(b.GetPixel(x, y))) n++; return n; }

        var petted = Draw(SproutMood.Petted, 1.3);
        Assert.True(Count(petted, p => p.Red > 200 && p.Green < 150 && p.Blue > 90 && p.Blue < 170) > 30, "no pink hearts");
        var charging = Draw(SproutMood.Charging, Math.PI / 24 + 2 * Math.PI / 12 * 2);   // the flicker at its brightest
        Assert.True(Count(charging, p => p.Red > 200 && p.Green > 160 && p.Blue < 110) > 30, "no yellow bolt");
        var tired = Draw(SproutMood.Tired, 1.0);
        var idle = Draw(SproutMood.Idle, 1.0);
        // the middle of the body, below the eyes: lighter when tired (the pale wash)
        double L(SKBitmap b) { var p = b.GetPixel(100, 150); return p.Red + p.Green + p.Blue; }
        Assert.True(L(tired) > L(idle) + 40, $"tired isn't paler: {L(tired)} vs {L(idle)}");
        // the sweat drop sits on the right side of the head while it's showing (blue)
        var sweat = Draw(SproutMood.Tired, 0.5 / 0.55);
        Assert.True(Count(sweat, p => p.Blue > 200 && p.Red < 170 && p.Green > 150) > 8, "no sweat drop");
    }

    /// A see-through heart is one even colour: where its circles and square overlap looks the same as a circle alone
    /// (drawn as three pieces, the fading hearts showed darker overlaps). The negative control draws it the old way.
    [Fact]
    public void ASeeThroughHeartIsOneShape()
    {
        (SKColor Overlap, SKColor Single) Probe(Action<SKCanvas, SKPoint, double, SKColor> draw)
        {
            using var bmp = new SKBitmap(120, 120);
            using var c = new SKCanvas(bmp);
            c.Clear(SKColors.Black);
            var hc = new SKPoint(60, 60); double s = 10;
            draw(c, hc, s, new SKColor(255, 255, 255, 128));
            return (bmp.GetPixel(60, (int)(60 - 1.5 * s)), bmp.GetPixel((int)(60 - 3.6 * s), (int)(60 - 3.0 * s)));
        }
        var (o, one) = Probe(SproutPainter.Heart);
        Assert.True(Math.Abs(o.Red - one.Red) <= 2, $"overlap {o.Red} vs single {one.Red}");
        // the old way: three separate fills
        var (o2, one2) = Probe((c, hc, s, col) =>
        {
            using var p = new SKPaint { Color = col, IsAntialias = true };
            c.DrawOval(new SKRect((float)(hc.X - 4.6 * s), (float)(hc.Y - 4.6 * s), (float)(hc.X + 1.0 * s), (float)(hc.Y + 1.0 * s)), p);
            c.DrawOval(new SKRect((float)(hc.X - 1 * s), (float)(hc.Y - 4.6 * s), (float)(hc.X + 4.6 * s), (float)(hc.Y + 1.0 * s)), p);
        });
        Assert.True(o2.Red - one2.Red > 20, "the check can't tell overlapping pieces apart");
    }

    // ---------------- petting ----------------

    [Fact]
    public void RubbingBackAndForthIsPetting()
    {
        var pet = new PetSense();
        double t = 0;
        // one slow sweep across: not petting
        for (int i = 0; i <= 40; i++) pet.Stroke(i * 2, t += 0.02);
        Assert.False(pet.Petting(t));
        // tiny jitters (under 10 pt each way): not petting
        for (int i = 0; i < 40; i++) pet.Stroke(80 + (i % 2 == 0 ? 4 : -4), t += 0.03);
        Assert.False(pet.Petting(t));
        // rubbing: 40 pt back and forth
        for (int i = 0; i < 40; i++) pet.Stroke(100 + Math.Sin(i * 0.45) * 40, t += 0.04);
        Assert.True(pet.Petting(t));
        // it lasts 1.4 s after the rubbing stops
        Assert.True(pet.Petting(t + 1.3));
        Assert.False(pet.Petting(t + 1.5));
        // three turns, but spread over more than 1.3 s: not petting
        var slow = new PetSense(); double u = 0;
        foreach (var x in new[] { 0.0, 30, 0, 30, 0 }) { slow.Stroke(x, u); slow.Stroke(x + (x == 0 ? 15 : -15), u + 0.01); u += 0.9; }
        Assert.False(slow.Petting(u));
    }

    sealed class HomeRig : IDisposable
    {
        public readonly NotchModel M = new();
        public readonly ManualClock Clock = new() { Now = 1 };
        public readonly NotchStage Stage;
        public readonly Window Win;
        public HomeRig()
        {
            M.Buddy.Hour = () => 14;
            M.Tab = Tab.Home;
            Stage = new NotchStage(M, Clock) { Width = 820, Height = 430 };
            Win = new Window { Width = 820, Height = 430, Content = new Grid { Background = new SolidColorBrush(Color.FromRgb(140, 160, 190)), Children = { Stage } } };
            Win.Show();
            Win.SetRenderScaling(2);
            // every step a fresh Sprout frame (Sprout limits itself to 60 a second of real time; tests run faster)
            Stage.Buddy.FpsOverride = 0;
            Clock.Now = 1.1; M.Expanded = true;
            Run(2.4);
            Big.FpsOverride = 0;
        }
        public SproutView Big => Stage.Body.CurrentHome!.Sprout;
        public WriteableBitmap Run(double until)
        {
            int i = 0;
            for (double t = Clock.Now; t <= until + 1e-9; t += 1 / 30.0)
            { Clock.Now = t; Stage.Update(t); Big.InvalidateVisual(); Dispatcher.UIThread.RunJobs(); if (++i % 4 == 0) Win.CaptureRenderedFrame(); }
            Dispatcher.UIThread.RunJobs();
            Win.CaptureRenderedFrame();
            return Win.CaptureRenderedFrame()!;
        }
        public void Dispose() => Win.Close();
    }

    /// Through the real pointer code: the pointer rubbing over Home's Sprout makes it petted (blissed eyes, blush,
    /// hearts); a tap still wins; leaving it be, it goes back to its own mood.
    [AvaloniaFact]
    public void PettingHomesSprout()
    {
        using var rig = new HomeRig();
        var big = rig.Big;
        var centre = big.TranslatePoint(new Point(big.BoxSize / 2, big.BoxSize * 0.45), rig.Win)!.Value;
        rig.Win.MouseMove(centre, RawInputModifiers.None);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(SproutMood.Happy, big.CurrentMood(rig.Clock.Now));   // just hovering
        for (int i = 0; i < 40; i++)
        {
            rig.Clock.Now += 0.04;
            rig.Win.MouseMove(new Point(centre.X + Math.Sin(i * 0.45) * 40, centre.Y), RawInputModifiers.None);
            Dispatcher.UIThread.RunJobs();
        }
        Assert.Equal(SproutMood.Petted, big.CurrentMood(rig.Clock.Now));
        var bmp = rig.Run(rig.Clock.Now + 0.6);
        bmp.Save(Path.Combine(Out("sprout-life"), "home-petted.png"), new PngBitmapEncoderOptions());
        Assert.Equal(SproutMood.Petted, big.Showing);
        // a tap wins over petting
        big.Poke();
        Assert.Equal(SproutMood.Cheer, big.CurrentMood(rig.Clock.Now));
        // still and away from it: back to its own mood once petting runs out
        rig.Win.MouseMove(new Point(10, 400), RawInputModifiers.None);
        Dispatcher.UIThread.RunJobs();
        rig.Run(rig.Clock.Now + 2);
        Assert.Equal(SproutMood.Idle, big.CurrentMood(rig.Clock.Now));
    }

    /// Home's Sprout feels the battery too: just plugged in beats music, music beats low battery.
    [AvaloniaFact]
    public void HomesSproutFeelsTheBattery()
    {
        using var rig = new HomeRig();
        var big = rig.Big;
        double now = rig.Clock.Now;
        rig.M.Battery.Set(0.12, false, now);
        rig.Run(now + 0.6);
        Assert.Equal(SproutMood.Tired, big.Showing);
        rig.Run(rig.Clock.Now + 0.4).Save(Path.Combine(Out("sprout-life"), "home-tired.png"), new PngBitmapEncoderOptions());
        rig.M.MusicPlaying = true;
        rig.Run(rig.Clock.Now + 0.3);
        Assert.Equal(SproutMood.Music, big.Showing);
        rig.M.Battery.Set(0.13, true, rig.Clock.Now);
        rig.Run(rig.Clock.Now + 0.6);
        Assert.Equal(SproutMood.Charging, big.Showing);
        rig.Run(rig.Clock.Now + 0.2).Save(Path.Combine(Out("sprout-life"), "home-charging.png"), new PngBitmapEncoderOptions());
        rig.Run(rig.Clock.Now + 5);
        Assert.Equal(SproutMood.Music, big.Showing);     // the charging moment is five seconds
    }

    // ---------------- the battery ----------------

    [Fact]
    public void BatteryRules()
    {
        var b = new Battery(new NoBattery(), new ManualClock());
        b.Set(0.5, true, 0);                        // the first reading on power isn't "plugging in"
        Assert.False(b.JustPlugged(1));
        b.Set(0.5, false, 2);
        Assert.False(b.Low);                       // 50 %
        b.Set(0.2, false, 3);
        Assert.True(b.Low);                        // unplugged at 20 %
        b.Set(0.2, true, 10);
        Assert.False(b.Low);                       // plugged in: not low
        Assert.True(b.JustPlugged(14.9));
        Assert.False(b.JustPlugged(15.1));
        // a desktop: no battery, never low, never "plugged in"
        var d = new Battery(new NoBattery(), new ManualClock());
        d.Set(null, false, 0); d.Set(null, true, 1);
        Assert.False(d.Low);
        Assert.False(d.JustPlugged(1.5));
    }

    // ---------------- Zz ----------------

    sealed class PillRig : IDisposable
    {
        public readonly NotchModel M = new();
        public readonly ManualClock Clock = new() { Now = 1 };
        public readonly NotchStage Stage;
        public readonly Window Win;
        public CollapsedBar Bar => Stage.GetVisualDescendants().OfType<CollapsedBar>().First();
        public PillRig()
        {
            M.Buddy.Hour = () => 14;
            Stage = new NotchStage(M, Clock) { Width = 820, Height = 430 };
            Win = new Window { Width = 820, Height = 430, Content = new Grid { Background = new SolidColorBrush(Color.FromRgb(140, 160, 190)), Children = { Stage } } };
            Win.Show();
            Win.SetRenderScaling(2);
            Stage.Buddy.FpsOverride = 0;   // every step a fresh Sprout frame (it limits itself in real time)
            Run(1.6);
        }
        public void Step(double t)
        {
            Clock.Now = t; Stage.Update(t); Bar.CheckSleep(); Bar.InvalidateVisual(); Stage.Buddy.InvalidateVisual();
            Dispatcher.UIThread.RunJobs();
        }
        /// Sprout draws on the render thread, and in these tests its frames only advance when one is captured: every
        /// fourth step is (enough for its 0.45 s mood blends to play), then two more at the end, so the last is current.
        public WriteableBitmap Run(double until)
        {
            int i = 0;
            for (double t = Clock.Now; t <= until + 1e-9; t += 1 / 30.0) { Step(t); if (++i % 4 == 0) Frame(); }
            Frame();
            return Frame();
        }
        public WriteableBitmap Frame() { Dispatcher.UIThread.RunJobs(); return Win.CaptureRenderedFrame()!; }
        /// The brightest pixel in the right slot of the closed pill.
        public Color RightSlot(WriteableBitmap bmp)
        {
            var px = new Px(bmp, 2);
            double right = 410 + M.ClosedSize.Width / 2 - 18 - 12;
            Color best = Colors.Black;
            for (double y = 2; y < M.ClosedHeight - 2; y += 0.5)
                for (double x = right - 12; x < right + 12; x += 0.5)
                { var c = px.At(x, y); if (c.R + c.G + c.B > best.R + best.G + best.B) best = c; }
            return best;
        }
        public void Dispose() => Win.Close();
    }

    /// Away or at night, Sprout sleeps and a soft "Zz" shows on the right; awake, it fades away. Music, the timer, the
    /// stopwatch and the water ring all take the slot first.
    [AvaloniaFact]
    public void ZzWhileSproutSleeps()
    {
        using var rig = new PillRig();
        var awake = rig.Frame();
        awake.Save(Path.Combine(Out("sprout-life"), "pill-awake.png"), new PngBitmapEncoderOptions());
        Assert.False(rig.Bar.Asleep(rig.Clock.Now));
        Assert.True(rig.RightSlot(awake).R < 40, "something drawn on the right while awake");

        rig.M.Buddy.Away = true;
        var asleep = rig.Run(rig.Clock.Now + 1.2);
        asleep.Save(Path.Combine(Out("sprout-life"), "pill-away-zz.png"), new PngBitmapEncoderOptions());
        Assert.True(rig.Bar.Asleep(rig.Clock.Now));
        Assert.Equal(SproutMood.Sleepy, rig.Stage.Buddy.Showing);
        Assert.Equal(1, rig.Bar.ZzAmount(rig.Clock.Now), 3);
        var zz = rig.RightSlot(asleep);
        Assert.True(zz.R > 110 && Math.Abs(zz.R - zz.B) < 25, $"no light-grey Zz: {zz}");

        // back: it fades out
        rig.M.Buddy.Away = false;
        rig.Run(rig.Clock.Now + 0.3);
        double mid = rig.Bar.ZzAmount(rig.Clock.Now);
        Assert.InRange(mid, 0.05, 0.95);
        var gone = rig.Run(rig.Clock.Now + 0.6);
        Assert.Equal(0, rig.Bar.ZzAmount(rig.Clock.Now), 3);
        Assert.True(rig.RightSlot(gone).R < 40);

        // night: asleep again
        rig.M.Buddy.Hour = () => 23;
        rig.Run(rig.Clock.Now + 1.0).Save(Path.Combine(Out("sprout-life"), "pill-night-zz.png"), new PngBitmapEncoderOptions());
        Assert.True(rig.Bar.Asleep(rig.Clock.Now));
        Assert.Equal(SproutMood.Sleepy, rig.Stage.Buddy.Showing);   // the Zz and the sleeping Sprout together
        // music takes the slot (and Sprout listens instead of sleeping at night)
        rig.M.MusicPlaying = true;
        Assert.False(rig.Bar.Asleep(rig.Clock.Now));
        rig.M.MusicPlaying = false;
        // a timer counting down takes it too
        rig.M.Countdown.Duration = 60; rig.M.Countdown.Start();
        Assert.False(rig.Bar.Asleep(rig.Clock.Now));
        rig.M.Countdown.Reset();
        Assert.True(rig.Bar.Asleep(rig.Clock.Now));
        // hovering wakes it (happy)
        rig.M.Hovering = true;
        Assert.False(rig.Bar.Asleep(rig.Clock.Now));
    }

    /// The low-battery and just-plugged-in pills, as the Mac's --fake-battery and --fake-plug show them.
    [AvaloniaFact]
    public void PillOnBattery()
    {
        using var rig = new PillRig();
        rig.M.Battery.Set(0.12, false, rig.Clock.Now);
        rig.Run(rig.Clock.Now + 1.0).Save(Path.Combine(Out("sprout-life"), "pill-low-battery.png"), new PngBitmapEncoderOptions());
        Assert.Equal(SproutMood.Tired, rig.Stage.Buddy.Showing);
        Assert.False(rig.Bar.Asleep(rig.Clock.Now));     // tired isn't asleep: no Zz
        rig.M.Battery.Set(0.13, true, rig.Clock.Now);
        rig.Run(rig.Clock.Now + 0.8).Save(Path.Combine(Out("sprout-life"), "pill-plugged-in.png"), new PngBitmapEncoderOptions());
        Assert.Equal(SproutMood.Charging, rig.Stage.Buddy.Showing);
    }

    /// The Zz fading in and breathing, compared at 30 Hz (every fourth 120 Hz frame): this slow, the change from one
    /// 120 Hz frame to the next is under one colour level per pixel, so rounding alone makes the sums flicker. No pops.
    [AvaloniaFact]
    public void ZzFadesInWithoutPops()
    {
        using var rig = new PillRig();
        rig.M.Buddy.Away = true;
        double right = 410 + rig.M.ClosedSize.Width / 2 - 18 - 12;
        var area = new Rect(right - 12, 2, 24, rig.M.ClosedHeight - 4);
        Px? prev = null;
        var jumps = new List<double>();
        for (int i = 0; i < 160; i++)
        {
            rig.Step(rig.Clock.Now + 1 / 120.0);
            if (i % 4 != 3) continue;
            var px = new Px(rig.Frame(), 2);
            if (prev is not null)
            {
                double changed = 0; int n = 0;
                for (double y = area.Y; y < area.Bottom; y += 0.5) for (double x = area.X; x < area.Right; x += 0.5) { n++; changed += Px.Dist(px.At(x, y), prev.At(x, y)) / 765.0; }
                jumps.Add(changed / n);
            }
            prev = px;
        }
        File.WriteAllText(Path.Combine(Out("sprout-life"), "zz-motion.txt"), string.Join("\n", jumps.Select(j => j.ToString("0.00000"))));
        Assert.True(jumps.Sum() > 0.002, "nothing moved");
        double floor = 0.25 * jumps.Max();
        for (int i = 0; i < jumps.Count; i++)
        {
            double around = Math.Max(i > 0 ? jumps[i - 1] : 0, i + 1 < jumps.Count ? jumps[i + 1] : 0);
            Assert.False(jumps[i] > floor && jumps[i] > 2.5 * around, $"a pop at frame {i + 2}: {jumps[i]:P3} (around {around:P3})");
        }
    }
}
