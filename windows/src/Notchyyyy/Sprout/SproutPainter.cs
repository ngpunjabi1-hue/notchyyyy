using Avalonia;
using Notchyyyy.Theme;
using SkiaSharp;

namespace Notchyyyy.Sprout;

/// <summary>
/// Paints Sprout, a soft glowing gradient sphere resting on the bottom edge of its rectangle, in a 100×100 design
/// space. A line-by-line port of the Mac app's SproutPainter, drawn with Skia.
///
/// Smoothness: the Mac blurs four shapes every frame (glow, shadow, highlight, blush). Here none is blurred per frame:
/// the glow, a blurred circle, has a fixed profile that is computed once (an exact numerical blur) and drawn as a
/// radial gradient; the shadow, highlight and blush are blurred once into small alpha images and just drawn. Opacity
/// goes straight into colours instead of off-screen layers. A test checks the result against the live-blur original.
/// </summary>
public static class SproutPainter
{
    public static readonly SKColor Blush = new(255, 122, 128);
    public static readonly SKColor Water = new(107, 189, 255);

    public const double FloorY = 92, Radius = 36;
    public static readonly Point Center = new(50, 92 - 36);

    /// The body's gradient, core to rim, grown from the accent: a deep core, a lighter middle with the hue nudged
    /// along the wheel, and a pale glowing rim.
    public readonly record struct Palette(SKColor Core, SKColor Amber, SKColor Rim);
    private static readonly Dictionary<Accent, Palette> Cache = new();

    public static Palette PaletteFor(Accent accent)
    {
        if (Cache.TryGetValue(accent, out var p)) return p;
        var c = LT.AccentOf(accent);
        var (h, s, b) = Hsv.FromRgb(c.R / 255.0, c.G / 255.0, c.B / 255.0);
        SKColor Hsb(double dh, double ss, double bb) => Hsv.ToSk((h + dh + 1) % 1, Math.Clamp(ss, 0, 1), Math.Clamp(bb, 0, 1));
        p = new Palette(Hsb(-0.012, s * 1.05, b * 0.95), Hsb(0.03, s * 0.78, Math.Min(1, b * 1.1 + 0.04)), Hsb(0.06, s * 0.42, 1));
        Cache[accent] = p;
        return p;
    }

    // ---- soft shapes, worked out once ----

    private const double GlowSigma = 7, ShadowSigma = 3.5, HighlightSigma = 6, BlushSigma = 2.2;

    /// The glow: a disc of radius 36 blurred with σ = 7, as brightness against distance from the centre,
    /// integrated numerically once (it's the same for every size, in design units).
    private static readonly (float[] Pos, double[] Amount) Glow = BlurredDisc(Radius, GlowSigma);

    private static (float[], double[]) BlurredDisc(double r0, double sigma)
    {
        const int n = 40, nr = 140, nt = 160;
        double outer = r0 + 3 * sigma, norm = 1 / (2 * Math.PI * sigma * sigma);
        var pos = new float[n]; var amt = new double[n];
        for (int i = 0; i < n; i++)
        {
            double r = outer * i / (n - 1), sum = 0;
            for (int a = 0; a < nr; a++)
            {
                double rho = (a + 0.5) / nr * r0, dr = r0 / nr;
                for (int b = 0; b < nt; b++)
                {
                    double th = (b + 0.5) / nt * 2 * Math.PI, dx = r - rho * Math.Cos(th), dy = rho * Math.Sin(th);
                    sum += Math.Exp(-(dx * dx + dy * dy) / (2 * sigma * sigma)) * rho * dr * (2 * Math.PI / nt);
                }
            }
            pos[i] = (float)(r / outer); amt[i] = Math.Min(1, sum * norm);
        }
        return (pos, amt);
    }

    /// WideShadow: the cloud's (64 wide); stretching Sprout's 50-wide one would stretch its blur too.
    private enum Soft { Shadow, Highlight, Blush, WideShadow, NarrowShadow }
    private static readonly Dictionary<(Soft, int), SKImage> Sprites = new();

    /// An ellipse (in design units) blurred once into an alpha image at <paramref name="ppu"/> pixels per unit.
    private static (SKImage Image, double W, double H, double Sigma) Sprite(Soft kind, double ppu)
    {
        var (w, h, sg) = kind switch
        {
            Soft.Shadow => (50.0, 6.0, ShadowSigma), Soft.WideShadow => (64.0, 6.0, ShadowSigma), Soft.NarrowShadow => (46.0, 6.0, ShadowSigma),
            Soft.Highlight => (30.0, 16.0, HighlightSigma), _ => (11.0, 5.0, BlushSigma),
        };
        int q = (int)Math.Round(ppu * 8);
        if (!Sprites.TryGetValue((kind, q), out var img))
        {
            double u = q / 8.0, m = 3 * sg;
            int pw = (int)Math.Ceiling((w + 2 * m) * u), ph = (int)Math.Ceiling((h + 2 * m) * u);
            using var surface = SKSurface.Create(new SKImageInfo(pw, ph, SKColorType.Alpha8, SKAlphaType.Premul));
            var cv = surface.Canvas;
            cv.Clear(SKColors.Transparent);
            cv.Scale((float)u);
            using var paint = Fill(SKColors.White, sg);
            cv.DrawOval(new SKRect((float)m, (float)m, (float)(m + w), (float)(m + h)), paint);
            img = surface.Snapshot();
            Sprites[(kind, q)] = img;
        }
        return (img, w, h, sg);
    }

    /// Prepares the soft shapes for a Sprout <paramref name="boxSize"/> pt tall at <paramref name="scale"/>, so the
    /// first time it appears costs nothing extra (making them took 25 ms once, measured).
    public static void Warm(double boxSize, double scale)
    {
        double ppu = boxSize * 1.3 * 0.77 / 100 * scale;
        foreach (var kind in new[] { Soft.Shadow, Soft.Highlight, Soft.Blush, Soft.WideShadow, Soft.NarrowShadow }) Sprite(kind, ppu);
        _ = Glow.Pos.Length;
    }

    private static readonly SKSamplingOptions Smooth = new(SKFilterMode.Linear, SKMipmapMode.None);

    /// Draws a soft shape so that its unblurred ellipse would fill <paramref name="e"/> (device units), in <paramref name="color"/>.
    private static void DrawSoft(SKCanvas c, Soft kind, SKRect e, SKColor color, double ppu)
    {
        var (img, w, h, sg) = Sprite(kind, ppu);
        double fx = e.Width / w, fy = e.Height / h, m = 3 * sg;
        var dest = new SKRect((float)(e.Left - m * fx), (float)(e.Top - m * fy), (float)(e.Right + m * fx), (float)(e.Bottom + m * fy));
        using var paint = new SKPaint { Color = color, IsAntialias = true };
        c.DrawImage(img, dest, Smooth, paint);
    }

    /// A 2-D affine map, applied like CGAffineTransform: x' = a·x + c·y + tx, y' = b·x + d·y + ty.
    private readonly record struct Affine(double A, double B, double C, double D, double Tx, double Ty)
    {
        public static Affine Translate(double x, double y) => new(1, 0, 0, 1, x, y);
        public static Affine Scale(double x, double y) => new(x, 0, 0, y, 0, 0);
        public static Affine Rotate(double r) => new(Math.Cos(r), Math.Sin(r), -Math.Sin(r), Math.Cos(r), 0, 0);
        /// this, then <paramref name="n"/> (CGAffineTransform.concatenating)
        public Affine Then(Affine n) => new(A * n.A + B * n.C, A * n.B + B * n.D, C * n.A + D * n.C, C * n.B + D * n.D,
                                            Tx * n.A + Ty * n.C + n.Tx, Tx * n.B + Ty * n.D + n.Ty);
        public SKPoint Map(double x, double y) => new((float)(A * x + C * y + Tx), (float)(B * x + D * y + Ty));
        public SKMatrix Sk => new((float)A, (float)C, (float)Tx, (float)B, (float)D, (float)Ty, 0, 0, 1);
    }

    private static SKPaint Fill(SKColor c, double blur = 0)
    {
        var p = new SKPaint { IsAntialias = true, Color = c, Style = SKPaintStyle.Fill };
        if (blur > 0) p.MaskFilter = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, (float)blur);
        return p;
    }
    private static SKPaint Stroke(SKColor c, double w) => new()
    {
        IsAntialias = true, Color = c, Style = SKPaintStyle.Stroke, StrokeWidth = (float)w,
        StrokeCap = SKStrokeCap.Round, StrokeJoin = SKStrokeJoin.Round,
    };
    private static SKColor Op(SKColor c, double a) => c.WithAlpha((byte)Math.Round(Math.Clamp(a, 0, 1) * c.Alpha));

    /// A stadium centred on <paramref name="c"/>, turned by <paramref name="deg"/> degrees: its ends are exact semicircles.
    private static SKPath Capsule(SKPoint c, double w, double h, double deg = 0)
    {
        double r = Math.Min(w, h) / 2;
        var p = new SKPath();
        p.AddRoundRect(new SKRect((float)(-w / 2), (float)(-h / 2), (float)(w / 2), (float)(h / 2)), (float)r, (float)r);
        p.Transform(SKMatrix.CreateRotationDegrees((float)deg).PostConcat(SKMatrix.CreateTranslation(c.X, c.Y)));
        return p;
    }

    /// <param name="gaze">where Sprout looks, each axis −1…1, y down</param>
    /// <param name="squash">&gt; 0 flattens, &lt; 0 stretches</param>
    /// <param name="headphones">0…1 slides them on</param>
    /// <param name="runPhase">drives the running steps (faster with faster typing)</param>
    public static void Draw(SKCanvas c, Rect rect, SproutPose pose, double t, Point gaze = default, double squash = 0,
                            bool drawShadow = true, double headphones = 0, double? runPhase = null, Accent? accent = null, bool? light = null,
                            double deviceScale = 1, Character character = Character.Sprout)
    {
        var pal = PaletteFor(accent ?? Prefs.Shared.Accent);
        bool isLight = light ?? LT.Light;
        double k = Math.Min(rect.Width, rect.Height) / 100;
        double ox = rect.Center.X - 50 * k, oy = rect.Bottom - 100 * k;

        // each motion runs on its own clock and is then weighted, so blending moods never jumps a phase
        var w = pose.Motion;
        double hop = Math.Abs(Math.Sin(t * 6)), jump = Math.Abs(Math.Sin(t * 7));
        // running: a quick step every half turn of the phase; music: a nod on the beat and a slow sway
        double phase = runPhase ?? t * 13;
        double step = Math.Abs(Math.Sin(phase)), beat = Math.Abs(Math.Sin(t * 6));
        bool cloud = character == Character.Cloud;
        // a cloud floats a little off the floor and drifts up and down, settling only when it naps or is worn out
        bool ghost = character == Character.Ghost;
        // a ghost floats higher still and never lands, only sinking lower when it dozes
        double floating = cloud ? Math.Max(0, 1 - w.Sleepy - w.Tired) * (3 + Math.Sin(t * 1.6) * 1.5)
                        : ghost ? (1 - 0.5 * Math.Min(1, w.Sleepy + w.Tired)) * (6 + Math.Sin(t * 1.4) * 2.5) : 0;
        double lift = w.Happy * hop * 4 + w.Cheer * jump * 10 + w.Love * jump * 4 + w.Running * step * 6 + w.Music * beat * 2.2 + floating;
        double sy = 1 + w.Idle * Math.Sin(t * 2.1) * 0.015 + w.Sleepy * Math.Sin(t * 1.1) * 0.02 + w.Surprised * 0.04
                    + (w.Cheer + w.Love) * 0.06 * (jump - 0.4) - w.Running * 0.07 * (1 - step) - w.Music * 0.025 * (1 - beat)
                    + w.Petted * 0.035 * Math.Sin(t * 16) - w.Tired * (0.04 - Math.Sin(t * 1.3) * 0.012);   // a happy squish; a slow, sagging breath
        sy -= squash;
        double sx = 1 / Math.Max(sy, 0.6);
        // leaning toward the pointer, swaying when dizzy or to music, leaning into a run; all pivot on the floor
        double calm = 1 - w.Dizzy, sway = Math.Sin(t * 4.6), groove = Math.Sin(t * 3), nuzzle = Math.Sin(t * 8);
        // a wide, flat-bottomed cloud tips like a box if it leans as far as a ball, so it leans about half as much
        double tip = cloud ? 0.5 : 1;
        double angle = (gaze.X * 7 * calm * (1 - w.Running) + sway * 10 * w.Dizzy + groove * 6 * w.Music + 9 * w.Running + nuzzle * 5 * w.Petted) * tip * Math.PI / 180;
        double shift = gaze.X * 3.5 * calm + sway * 3 * w.Dizzy + groove * 1.5 * w.Music + 2 * w.Running;
        double f = FloorY;
        var body = Affine.Translate(-50, -f).Then(Affine.Scale(sx, sy)).Then(Affine.Rotate(angle))
            .Then(Affine.Translate(50 + shift, f - lift)).Then(Affine.Scale(k, k)).Then(Affine.Translate(ox, oy));
        SKPoint P(double x, double y) => body.Map(x, y);
        // a design-space offset turned with the body (not scaled by squash)
        SKPoint Turn(Point v) => new((float)((v.X * Math.Cos(angle) - v.Y * Math.Sin(angle)) * k), (float)((v.X * Math.Sin(angle) + v.Y * Math.Cos(angle)) * k));
        var outline = new SKPath();
        outline.AddOval(new SKRect((float)(Center.X - Radius), (float)(Center.Y - Radius), (float)(Center.X + Radius), (float)(Center.Y + Radius)));
        // the cat (the Mac's 1.8): the same body with two ears in its outline, a tail, whiskers
        bool cat = character == Character.Cat;
        var parts = new CatParts(CatParts.Perk(w, pose.Hurt), w, t, phase, pose.Hurt);
        SKPath? catOutline = cat ? parts.Outline() : null;
        if (catOutline is not null) outline = new SKPath(catOutline);
        // the cloud (the Mac's 1.8): a flat-bottomed base with breathing puffs on top
        var puffs = new CloudParts(w, t, pose.Hurt);
        SKPath? liveOutline = cloud ? puffs.Outline() : ghost ? new GhostParts(w, t, pose.Hurt).Outline() : null;   // the ghost (1.8) too: its hem sways
        if (liveOutline is not null) outline = new SKPath(liveOutline);
        outline.Transform(body.Sk);

        // the cat's tail, behind everything: a soft glow along it, then the tail itself, amber into the rim
        if (cat)
        {
            var tail = parts.Tail();
            tail.Transform(body.Sk);
            using (var soft = Stroke(Op(pal.Rim, 0.35 * (isLight ? 0.7 : 1)), 10 * k))
            {
                soft.MaskFilter = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, (float)(2.5 * k));
                c.DrawPath(tail, soft);
            }
            using var stroke = Stroke(SKColors.White, 7 * k);
            stroke.Shader = SKShader.CreateLinearGradient(P(30, 84), P(6, 50), new[] { pal.Amber, pal.Rim }, null, SKShaderTileMode.Clamp);
            c.DrawPath(tail, stroke);
        }

        // speed lines streaming out behind a running Sprout
        if (w.Running > 0.01)
        {
            double[] ys = { 44, 58, 72 };
            for (int i = 0; i < 3; i++)
            {
                double u = (phase / (2 * Math.PI) * 0.9 + i / 3.0) % 1;
                if (u < 0) u += 1;
                double len = 8 + i % 2 * 5, x = (cloud ? 12 : 20) - u * 22;
                double a = (u < 0.15 ? u / 0.15 : 1 - (u - 0.15) / 0.85) * w.Running;
                using var paint = Fill(Op(pal.Rim, 0.85 * a));
                c.DrawPath(Capsule(new SKPoint((float)(ox + x * k), (float)(oy + (ys[i] - lift) * k)), len * k, 3 * k), paint);
            }
        }

        double ppu = k * deviceScale;
        if (drawShadow)
        {
            double swd = (cloud ? 64 : ghost ? 46 : 50) * sx * Math.Max(0.4, 1 - lift / 40);
            DrawSoft(c, cloud ? Soft.WideShadow : ghost ? Soft.NarrowShadow : Soft.Shadow, new SKRect((float)(ox + (50 + shift - swd / 2) * k), (float)(oy + (f - 3) * k),
                                                (float)(ox + (50 + shift + swd / 2) * k), (float)(oy + (f + 3) * k)), Op(pal.Core, 0.32), ppu);
        }

        // the glow: the outline blurred with σ = 7, drawn as its pre-computed profile in the body's own space
        double glowA = (0.5 - 0.2 * w.Sleepy) * (isLight ? 0.7 : 1), outer = Radius + 3 * GlowSigma;
        if (liveOutline is not null)
        {
            // the cloud's whole outline breathes (and the ghost's hem sways), so its glow is blurred live, at a third of the resolution (a σ 7 blur
            // is so soft that nothing is lost), in the body's own space
            c.Save();
            c.Concat(body.Sk);
            BlurredFill(c, liveOutline, Op(pal.Rim, glowA), GlowSigma, k * deviceScale);
            c.Restore();
        }
        else using (var glow = new SKPaint { IsAntialias = true })
        {
            glow.Shader = SKShader.CreateRadialGradient(new SKPoint((float)Center.X, (float)Center.Y), (float)outer,
                Glow.Amount.Select(a => Op(pal.Rim, glowA * a)).ToArray(), Glow.Pos, SKShaderTileMode.Clamp);
            c.Save();
            c.Concat(body.Sk);
            c.DrawCircle((float)Center.X, (float)Center.Y, (float)outer, glow);
            // the cat's ears glow too. Blurring is linear, so the glow of the whole outline is the circle's (worked out
            // once, above) plus that of the parts of the ears outside the circle, blurred live: two small shapes
            if (catOutline is not null)
            {
                using var circle = new SKPath();
                circle.AddCircle((float)Center.X, (float)Center.Y, (float)Radius);
                using var tips = catOutline.Op(circle, SKPathOp.Difference);
                if (tips is not null)
                {
                    using var ear = Fill(Op(pal.Rim, glowA), GlowSigma);
                    c.DrawPath(tips, ear);
                }
            }
            c.Restore();
        }

        // a sphere: warm core a little low, pale rim
        var gc = P(50, 62);
        using (var sphere = new SKPaint { IsAntialias = true })
        {
            sphere.Shader = SKShader.CreateRadialGradient(gc, (float)(40 * k * sx), new[] { pal.Core, pal.Amber, pal.Rim },
                                                          new[] { 0f, 0.55f, 1f }, SKShaderTileMode.Clamp);
            c.DrawPath(outline, sphere);
        }
        if (pose.Hurt > 0.01)
        {
            using var hurt = new SKPaint { IsAntialias = true };
            var red = new SKColor(235, 77, 71);
            hurt.Shader = SKShader.CreateRadialGradient(gc, (float)(34 * k), new[] { Op(red, 0.75 * pose.Hurt), red.WithAlpha(0) },
                                                        null, SKShaderTileMode.Clamp);
            c.DrawPath(outline, hurt);
        }
        if (pose.Pale > 0.01) PaleWash(c, outline, gc, k, pose.Pale);

        c.Save();
        c.ClipPath(outline, SKClipOperation.Intersect, true);
        {
            var o = cloud ? P(36, 35) : P(26, 24);
            DrawSoft(c, Soft.Highlight, new SKRect(o.X, o.Y, (float)(o.X + 30 * k * sx), (float)(o.Y + 16 * k * sy)), new SKColor(255, 255, 255, 97), ppu);
        }
        c.Restore();
        using (var spec = Fill(new SKColor(255, 255, 255, 153)))
        {
            var gp = cloud ? puffs.Gloss() : cat ? new SKPoint(34, 44) : new SKPoint(31, 36);   // the cat's clears its left ear; the cloud's rides its top puff
            c.DrawPath(Capsule(P(gp.X, gp.Y), 4.4 * k, 11 * k, 32 + angle * 180 / Math.PI), spec);
        }

        if (cat)
        {
            // pink inside the ears; fine whiskers (amber on the light theme, where white vanished)
            using (var inner = Fill(Op(Blush, 0.5)))
                foreach (var e in parts.InnerEars()) { e.Transform(body.Sk); c.DrawPath(e, inner); }
            var whiskers = new SKPath();
            foreach (var (a, b) in parts.Whiskers()) { whiskers.MoveTo(P(a.X, a.Y)); whiskers.LineTo(P(b.X, b.Y)); }
            using var wp = Stroke(isLight ? Op(pal.Amber, 0.8) : Op(SKColors.White, 0.5), 1.1 * k);
            c.DrawPath(whiskers, wp);
        }

        if (pose.Blush > 0.01)
        {
            foreach (var x in new[] { 32.0, 68 })
            {
                var p = P(x + gaze.X * 3, 67 + gaze.Y * 1.5);
                DrawSoft(c, Soft.Blush, new SKRect((float)(p.X - 5.5 * k), (float)(p.Y - 2.5 * k), (float)(p.X + 5.5 * k), (float)(p.Y + 2.5 * k)),
                         Op(Blush, pose.Blush), ppu);
            }
        }

        // Eyes: each is one round-capped line through three points, so a pill, a chevron, a dash and a dot
        // are all the same shape and any one can morph into another. They look where Sprout looks.
        var look = new Point(gaze.X * 5.5 * calm, gaze.Y * 4.5 * calm);
        for (int i = 0; i < 2; i++)
        {
            double side = i == 0 ? -1 : 1;
            var e = P(50 + side * 10.5 + look.X, 58 + look.Y);
            var l = pose.Eyes[i];
            var path = new SKPath();
            var pts = new[] { l.A, l.M, l.B };
            for (int j = 0; j < 3; j++)
            {
                var q = Turn(pts[j]);
                var pt = new SKPoint(e.X + q.X, e.Y + q.Y);
                if (j == 0) path.MoveTo(pt); else path.LineTo(pt);
            }
            using (var eye = Stroke(SKColors.White, l.W * k)) c.DrawPath(path, eye);

            // dizzy: a spinning spiral grows out of the shrunken eye
            if (w.Dizzy > 0.01)
            {
                var sp = new SKPath();
                double spin = t * 7;
                for (int s = 0; s <= 60; s++)
                {
                    double u = s / 60.0, a = spin + u * 2.6 * 2 * Math.PI, r = u * 7.4 * k * w.Dizzy;
                    var pt = new SKPoint((float)(e.X + Math.Cos(a) * r), (float)(e.Y + Math.Sin(a) * r));
                    if (s == 0) sp.MoveTo(pt); else sp.LineTo(pt);
                }
                using var paint = Stroke(Op(SKColors.White, w.Dizzy), 2.2 * k);
                c.DrawPath(sp, paint);
            }
        }

        // headphones: a band over the head and a cup on each side, in a deep shade of the accent
        if (headphones > 0.01)
        {
            double ha = Math.Clamp(headphones, 0, 1);     // their opacity goes into each colour (no off-screen layer)
            double down = (1 - headphones) * 14;     // they slide down onto the head
            SKPoint Q(double x, double y) { var p = P(x, y); return new SKPoint(p.X, (float)(p.Y - down * k)); }
            var ac = LT.AccentOf(accent ?? Prefs.Shared.Accent);
            var (ah, asat, ab) = Hsv.FromRgb(ac.R / 255.0, ac.G / 255.0, ac.B / 255.0);
            var deep = Op(Hsv.ToSk(ah, Math.Min(1, asat * 1.05 + 0.1), ab * 0.42), ha);
            var deeper = Op(Hsv.ToSk(ah, Math.Min(1, asat * 1.1 + 0.1), ab * 0.28), ha);
            // a round head takes a round band; the wider cloud an oval one that clears its top puff
            // …and the ghost a taller one for its dome
            double rx = cloud ? 42.5 : ghost ? 34 : Radius + 4.5, ry = cloud ? 35 : ghost ? 37.5 : Radius + 4.5, hcY = cloud ? 60 : ghost ? 52 : Center.Y;
            var band = new SKPath();
            for (int i = 0; i <= 32; i++)
            {
                double th = Math.PI + i / 32.0 * Math.PI;
                var p = Q(Center.X + Math.Cos(th) * rx, hcY + Math.Sin(th) * ry);
                if (i == 0) band.MoveTo(p); else band.LineTo(p);
            }
            using (var bp = Stroke(deep, 4.6 * k)) c.DrawPath(band, bp);
            using (var hl = Stroke(Op(new SKColor(255, 255, 255, 56), ha), 1.2 * k)) c.DrawPath(band, hl);
            foreach (var side in new[] { -1.0, 1 })
            {
                var cc = Q(Center.X + side * (cloud ? 42 : ghost ? 33.5 : Radius + 0.5), hcY + 2);
                double tilt = angle * 180 / Math.PI;
                using (var cup = new SKPaint { IsAntialias = true })
                {
                    cup.Shader = SKShader.CreateLinearGradient(new SKPoint(cc.X, (float)(cc.Y - 10 * k)), new SKPoint(cc.X, (float)(cc.Y + 10 * k)),
                                                               new[] { deep, deeper }, null, SKShaderTileMode.Clamp);
                    c.DrawPath(Capsule(cc, 10 * k, 20 * k, tilt), cup);
                }
                using var shine = Fill(Op(new SKColor(255, 255, 255, 77), ha));
                c.DrawPath(Capsule(new SKPoint((float)(cc.X + side * 2.2 * k), (float)(cc.Y - 2.5 * k)), 2.4 * k, 8 * k, tilt), shine);
            }
        }

        // signs above the head fade in and out with their mood (7 higher over the cat's ears)
        var top = P(50, Center.Y - Radius - (cat ? 7 : cloud ? -7 : 0));
        foreach (var (mood, a) in pose.Signs)
        {
            if (a <= 0.01) continue;
            Sign(c, mood, top, k, t, pal, Math.Clamp(a, 0, 1));
        }
    }

    private static void Sign(SKCanvas c, SproutMood mood, SKPoint top, double k, double t, Palette pal, double alpha)
    {
        SKColor A(SKColor col, double a = 1) => Op(col, a * alpha);
        float X(double v) => (float)v;
        switch (mood)
        {
            case SproutMood.Sleepy:      // three short lying pills drifting up
                for (int i = 0; i < 3; i++)
                {
                    double ph = (t * 0.35 + i / 3.0) % 1;
                    if (ph < 0) ph += 1;
                    double a = ph < 0.75 ? 1 - ph / 0.75 : 0;
                    var p = new SKPoint(X(top.X + (14 + ph * 10) * k), X(top.Y + (2 - ph * 20) * k));
                    using var paint = Fill(A(pal.Rim, a));
                    c.DrawPath(Capsule(p, (5 + ph * 4) * k, 2.6 * k), paint);
                }
                break;
            case SproutMood.Thirsty:
                Drop(c, new SKPoint(X(top.X + 17 * k), X(top.Y - (7 + Math.Sin(t * 3) * 3) * k)), 2.6 * k, alpha);
                break;
            case SproutMood.Love:        // a heart built from two circles and a turned square, beating
            {
                double s = (1 + 0.12 * Math.Sin(t * 8)) * k;
                Heart(c, new SKPoint(X(top.X + 17 * k), X(top.Y - 6 * k)), s, A(Blush));
                break;
            }
            case SproutMood.Surprised:   // !
            {
                using var paint = Fill(A(pal.Rim));
                c.DrawPath(Capsule(new SKPoint(X(top.X + 17 * k), X(top.Y - 9 * k)), 3.6 * k, 10 * k), paint);
                c.DrawOval(new SKRect(X(top.X + 15.2 * k), X(top.Y - 1.8 * k), X(top.X + 18.8 * k), X(top.Y + 1.8 * k)), paint);
                break;
            }
            case SproutMood.Dizzy:       // little stars circling the head; the ones behind are smaller and fainter
                for (int i = 0; i < 3; i++)
                {
                    double a = t * 4 + i * 2 * Math.PI / 3, depth = (Math.Sin(a) + 1) / 2;
                    var p = new SKPoint(X(top.X + Math.Cos(a) * 20 * k), X(top.Y + (-2 + Math.Sin(a) * 4) * k));
                    double r = (1.4 + depth * 1.6) * k;
                    var star = new SKPath();
                    star.MoveTo(X(p.X - r * 1.6), p.Y); star.LineTo(X(p.X + r * 1.6), p.Y);
                    star.MoveTo(p.X, X(p.Y - r * 1.6)); star.LineTo(p.X, X(p.Y + r * 1.6));
                    using var paint = Stroke(A(pal.Rim, 0.45 + 0.55 * depth), r * 0.9);
                    c.DrawPath(star, paint);
                }
                break;
            case SproutMood.Music:       // two little notes drifting up, one after the other
                for (int i = 0; i < 2; i++)
                {
                    double ph = (t * 0.45 + i * 0.5) % 1;
                    if (ph < 0) ph += 1;
                    double a = ph < 0.15 ? ph / 0.15 : ph < 0.7 ? 1 : 1 - (ph - 0.7) / 0.3;
                    var b = new SKPoint(X(top.X + (i == 0 ? 15 : -17) * k + Math.Sin(ph * 6) * 1.5 * k), X(top.Y + (-2 - ph * 16) * k));
                    Note(c, b, k * 0.9, A(pal.Rim, a));
                }
                break;
            case SproutMood.Petted or SproutMood.Charging or SproutMood.Tired:
                NewSign(c, mood, top, k, t, alpha);
                break;
            case SproutMood.Cheer:       // two little dots popping either side
            {
                double s = (0.5 + 0.5 * Math.Sin(t * 7)) * 2.4 * k;
                using var paint = Fill(A(pal.Rim));
                foreach (var p in new[] { new SKPoint(X(top.X - 20 * k), X(top.Y - 2 * k)), new SKPoint(X(top.X + 20 * k), X(top.Y - 5 * k)) })
                    c.DrawOval(new SKRect(X(p.X - s), X(p.Y - s), X(p.X + s), X(p.Y + s)), paint);
                break;
            }
        }
    }

    [ThreadStatic] private static SKSurface? _blurSurface;
    [ThreadStatic] private static int _blurW, _blurH;

    /// <paramref name="shape"/> (design units, drawn in the canvas's current space) filled and blurred with σ =
    /// <paramref name="sigma"/>, rendered at a third of <paramref name="ppu"/> pixels per unit into a reused buffer.
    public static void BlurredFill(SKCanvas c, SKPath shape, SKColor color, double sigma, double ppu)
    {
        var b = shape.TightBounds;
        float m = (float)(3 * sigma);
        var r = new SKRect(b.Left - m, b.Top - m, b.Right + m, b.Bottom + m);
        double s = Math.Max(0.35, ppu / 3);
        int pw = Math.Max(1, (int)Math.Ceiling(r.Width * s)), ph = Math.Max(1, (int)Math.Ceiling(r.Height * s));
        if (_blurSurface is null || _blurW < pw || _blurH < ph)
        {
            _blurSurface?.Dispose();
            _blurW = Math.Max(pw, _blurW); _blurH = Math.Max(ph, _blurH);
            _blurSurface = SKSurface.Create(new SKImageInfo(_blurW, _blurH, SKColorType.Alpha8, SKAlphaType.Premul));
        }
        var cv = _blurSurface.Canvas;
        cv.Clear(SKColors.Transparent);
        cv.Save();
        cv.Scale((float)s);
        cv.Translate(-r.Left, -r.Top);
        using (var paint = Fill(SKColors.White, sigma)) cv.DrawPath(shape, paint);
        cv.Restore();
        using var img = _blurSurface.Snapshot(new SKRectI(0, 0, pw, ph));
        using var tint = new SKPaint { Color = color, IsAntialias = true };
        c.DrawImage(img, new SKRect(r.Left, r.Top, (float)(r.Left + pw / s), (float)(r.Top + ph / s)), Smooth, tint);
    }

    /// Low battery: a pale wash over the body, white at the centre to a light grey at the rim.
    public static void PaleWash(SKCanvas c, SKPath outline, SKPoint centre, double k, double pale)
    {
        using var wash = new SKPaint { IsAntialias = true };
        wash.Shader = SKShader.CreateRadialGradient(centre, (float)(40 * k),
            new[] { Op(SKColors.White, 0.42 * pale), Op(new SKColor(217, 217, 217), 0.28 * pale) }, null, SKShaderTileMode.Clamp);
        c.DrawPath(outline, wash);
    }

    /// The signs that came with the Mac's 1.7.1: hearts floating up (petted), a flickering bolt (charging), a bead of
    /// sweat sliding down (tired).
    public static void NewSign(SKCanvas c, SproutMood mood, SKPoint top, double k, double t, double alpha)
    {
        float X(double v) => (float)v;
        switch (mood)
        {
            case SproutMood.Petted:      // little hearts floating up, one after another
                for (int i = 0; i < 3; i++)
                {
                    double ph = (t * 0.7 + i / 3.0) % 1;
                    if (ph < 0) ph += 1;
                    double a = ph < 0.2 ? ph / 0.2 : 1 - (ph - 0.2) / 0.8;
                    double x = top.X + new[] { -14.0, 16, 2 }[i] * k + Math.Sin(ph * 7 + i) * 2 * k;
                    Heart(c, new SKPoint(X(x), X(top.Y + (4 - ph * 22) * k)), (0.85 + ph * 0.45) * k, Op(new SKColor(255, 107, 128), a * alpha));
                }
                break;
            case SproutMood.Charging:    // a lightning bolt, flickering
            {
                var b = new SKPoint(X(top.X + 19 * k), X(top.Y - 8 * k));
                double s = k * 1.55;
                var bolt = new SKPath();
                bolt.MoveTo(X(b.X + 1.2 * s), X(b.Y - 6 * s));
                bolt.LineTo(X(b.X - 3.2 * s), X(b.Y + 0.8 * s));
                bolt.LineTo(X(b.X - 0.2 * s), X(b.Y + 0.8 * s));
                bolt.LineTo(X(b.X - 1.4 * s), X(b.Y + 6 * s));
                bolt.LineTo(X(b.X + 3.2 * s), X(b.Y - 1 * s));
                bolt.LineTo(X(b.X + 0.2 * s), X(b.Y - 1 * s));
                bolt.Close();
                using var paint = Fill(Op(Bolt, (0.7 + 0.3 * Math.Sin(t * 12)) * alpha));
                c.DrawPath(bolt, paint);
                break;
            }
            case SproutMood.Tired:       // a bead of sweat sliding down the side
            {
                double ph = (t * 0.55) % 1;
                if (ph < 0) ph += 1;
                double a = ph < 0.15 ? ph / 0.15 : ph < 0.75 ? 1 : 1 - (ph - 0.75) / 0.25;
                Drop(c, new SKPoint(X(top.X + 27 * k), X(top.Y + (12 + ph * 9) * k)), 1.7 * k, a * alpha);
                break;
            }
        }
    }
    public static readonly SKColor Bolt = new(255, 214, 56);

    /// a heart built from two circles and a turned square, filled as one shape (drawn as three, a see-through heart
    /// showed darker overlaps where its pieces met: seen in the fading hearts)
    public static void Heart(SKCanvas c, SKPoint hc, double s, SKColor color)
    {
        float X(double v) => (float)v;
        using var paint = Fill(color);
        var sq = new SKPath();
        sq.AddRect(new SKRect(X(-2.8 * s), X(-2.8 * s), X(2.8 * s), X(2.8 * s)));
        sq.Transform(SKMatrix.CreateRotation((float)(Math.PI / 4)).PostConcat(SKMatrix.CreateTranslation(hc.X, X(hc.Y + 0.4 * s))));
        var heart = new SKPath { FillType = SKPathFillType.Winding };
        heart.AddOval(new SKRect(X(hc.X - 4.6 * s), X(hc.Y - 4.6 * s), X(hc.X + 1.0 * s), X(hc.Y + 1.0 * s)));
        heart.AddOval(new SKRect(X(hc.X - 1 * s), X(hc.Y - 4.6 * s), X(hc.X + 4.6 * s), X(hc.Y + 1.0 * s)));
        heart.AddPath(sq);     // all three wind the same way: filled together, they're one shape
        c.DrawPath(heart, paint);
    }

    /// a quaver: a tilted oval head, a stem and a flag
    private static void Note(SKCanvas c, SKPoint p, double k, SKColor color)
    {
        var head = new SKPath();
        head.AddOval(new SKRect((float)(-3.2 * k), (float)(-2.3 * k), (float)(3.2 * k), (float)(2.3 * k)));
        head.Transform(SKMatrix.CreateRotation(-0.4f).PostConcat(SKMatrix.CreateTranslation(p.X, p.Y)));
        using (var fill = Fill(color)) c.DrawPath(head, fill);
        var stem = new SKPath();
        stem.MoveTo((float)(p.X + 2.6 * k), (float)(p.Y - 0.5 * k));
        stem.LineTo((float)(p.X + 2.6 * k), (float)(p.Y - 11 * k));
        stem.QuadTo((float)(p.X + 6.8 * k), (float)(p.Y - 9 * k), (float)(p.X + 6.4 * k), (float)(p.Y - 5 * k));
        using var paint = Stroke(color, 1.5 * k);
        c.DrawPath(stem, paint);
    }

    public static void Drop(SKCanvas c, SKPoint p, double s, double alpha = 1)
    {
        var d = new SKPath();
        float X(double v) => (float)v;
        d.MoveTo(p.X, X(p.Y - 2.6 * s));
        d.CubicTo(X(p.X + 2.3 * s), X(p.Y - 0.2 * s), X(p.X + 2 * s), X(p.Y + 1.9 * s), p.X, X(p.Y + 1.9 * s));
        d.CubicTo(X(p.X - 2 * s), X(p.Y + 1.9 * s), X(p.X - 2.3 * s), X(p.Y - 0.2 * s), p.X, X(p.Y - 2.6 * s));
        using var paint = Fill(Op(Water, alpha));
        c.DrawPath(d, paint);
    }
}

/// HSB/HSV, as AppKit's getHue(_:saturation:brightness:alpha:).
public static class Hsv
{
    public static (double H, double S, double V) FromRgb(double r, double g, double b)
    {
        double max = Math.Max(r, Math.Max(g, b)), min = Math.Min(r, Math.Min(g, b)), d = max - min;
        double h = 0;
        if (d > 1e-9)
        {
            if (max == r) h = ((g - b) / d) % 6;
            else if (max == g) h = (b - r) / d + 2;
            else h = (r - g) / d + 4;
            h /= 6;
            if (h < 0) h += 1;
        }
        return (h, max <= 0 ? 0 : d / max, max);
    }

    public static SKColor ToSk(double h, double s, double v)
    {
        double c = v * s, x = c * (1 - Math.Abs(h * 6 % 2 - 1)), m = v - c;
        (double r, double g, double b) = (h * 6) switch
        {
            < 1 => (c, x, 0.0), < 2 => (x, c, 0.0), < 3 => (0.0, c, x), < 4 => (0.0, x, c), < 5 => (x, 0.0, c), _ => (c, 0.0, x),
        };
        byte B(double u) => (byte)Math.Round(Math.Clamp(u + m, 0, 1) * 255);
        return new SKColor(B(r), B(g), B(b));
    }
}
