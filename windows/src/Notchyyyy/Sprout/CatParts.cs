using SkiaSharp;

namespace Notchyyyy.Sprout;

/// <summary>
/// The cat's extra parts (the Mac's CatParts, 1.8), in Sprout's 100×100 design space; the painter applies the body
/// transform. A line-by-line port: angles in degrees, y down, 0° = right, 270° = straight up.
/// </summary>
public readonly struct CatParts
{
    private readonly double _perk, _t, _phase, _hurt;
    private readonly SproutMotion _w;
    private const double R = SproutPainter.Radius;
    private static readonly SKPoint C = new((float)SproutPainter.Center.X, (float)SproutPainter.Center.Y);

    public CatParts(double perk, SproutMotion w, double t, double phase, double hurt)
    { _perk = perk; _w = w; _t = t; _phase = phase; _hurt = hurt; }

    /// How the ears stand, from the blended moods (clamped −1.2…1.2): up when happy or startled, flat when sleepy,
    /// tired or hurt. The ears ease with the mood blend because the weights do.
    public static double Perk(SproutMotion w, double hurt) => Math.Clamp(
        w.Happy + w.Cheer + w.Surprised * 1.2 + w.Love * 0.8 + w.Petted * 0.5 + w.Running * 0.3
        - w.Sleepy - w.Tired * 1.2 - hurt * 0.8 - w.Dizzy * 0.3, -1.2, 1.2);

    private static SKPoint OnCircle(double deg, double? r = null)
    {
        double a = deg * Math.PI / 180, rr = r ?? R;
        return new SKPoint((float)(C.X + Math.Cos(a) * rr), (float)(C.Y + Math.Sin(a) * rr));
    }

    /// a quick flick of the left ear now and then
    private double Flick
    {
        get
        {
            double ph = _t % 5.3;
            if (ph < 0) ph += 5.3;
            return ph < 0.22 ? Math.Sin(ph / 0.22 * Math.PI) * 9 : 0;
        }
    }

    /// each ear: where its base starts and ends on the head, and its tip
    private (SKPoint B1, SKPoint Tip, SKPoint B2) Ear(bool left)
    {
        double b1 = left ? 206 : 292, b2 = left ? 248 : 334, mid = (b1 + b2) / 2;
        double tilt = (left ? 1 : -1) * 11 * _perk + (left ? Flick : 0);
        return (OnCircle(b1), OnCircle(mid + tilt, R + 17 + 3.5 * _perk), OnCircle(b2));
    }

    private static SKPoint Toward(SKPoint a, SKPoint b, double f) => new((float)(a.X + (b.X - a.X) * f), (float)(a.Y + (b.Y - a.Y) * f));

    /// The head with two ears: one outline walking round the circle in 4° steps, stepping out to each rounded ear tip.
    public SKPath Outline()
    {
        var p = new SKPath();
        var ears = new[] { Ear(true), Ear(false) };
        double[] starts = { 206, 292 }, ends = { 248, 334 };
        double deg = 0;
        p.MoveTo(OnCircle(0));
        while (deg < 360)
        {
            int i = Array.FindIndex(starts, s => Math.Abs(s - deg) < 0.01 || (deg < s && deg + 4 > s));
            if (i >= 0)
            {
                var (b1, tip, b2) = ears[i];
                p.LineTo(b1);
                // straight-ish sides, softly rounded tip
                var s1 = Toward(tip, b1, 0.12); var s2 = Toward(tip, b2, 0.12);
                var side1 = new SKPoint((float)((b1.X + s1.X) / 2 + (tip.X - C.X) * 0.03), (float)((b1.Y + s1.Y) / 2 + (tip.Y - C.Y) * 0.03));
                p.QuadTo(side1, s1);
                p.QuadTo(tip, s2);
                var side2 = new SKPoint((float)((b2.X + s2.X) / 2 + (tip.X - C.X) * 0.03), (float)((b2.Y + s2.Y) / 2 + (tip.Y - C.Y) * 0.03));
                p.QuadTo(side2, b2);
                deg = ends[i];
                continue;
            }
            deg += 4;
            p.LineTo(OnCircle(Math.Min(deg, 360)));
        }
        p.Close();
        return p;
    }

    /// pink inside each ear: a smaller, softly curved copy of the ear, centred in it
    public SKPath[] InnerEars()
    {
        var self = this;
        return new[] { true, false }.Select(left => self.InnerEar(left)).ToArray();
    }

    private SKPath InnerEar(bool left)
    {
        var (b1, tip, b2) = Ear(left);
        var m = new SKPoint((b1.X + b2.X) / 2, (b1.Y + b2.Y) / 2);
        var h = new SKPoint(tip.X - m.X, tip.Y - m.Y);
        SKPoint At(double u, double v) => new((float)(b1.X + (b2.X - b1.X) * u + h.X * v), (float)(b1.Y + (b2.Y - b1.Y) * u + h.Y * v));
        var p = new SKPath();
        p.MoveTo(At(0.3, 0.3));
        p.QuadTo(At(0.33, 0.6), At(0.5, 0.8));
        p.QuadTo(At(0.67, 0.6), At(0.7, 0.3));
        p.QuadTo(At(0.5, 0.24), At(0.3, 0.3));
        p.Close();
        return p;
    }

    /// The tail, from the back-left of the body: a lazy sway when idle, a quick wag when happy, streaming back when
    /// running, curled round in front along the floor when sleepy, lying flat when tired.
    public SKPath Tail()
    {
        var w = _w;
        var basePt = new SKPoint(30, 84);
        double wag = Math.Sin(_t * 1.6) * 4 * (w.Idle + w.Surprised + w.Dizzy)
                     + Math.Sin(_t * 6) * 7 * (w.Happy + w.Cheer + w.Love + w.Petted)
                     + Math.Sin(_t * 6) * 5 * w.Music;
        double curl = Math.Min(1, w.Sleepy);
        double droop = Math.Min(1 - curl, w.Tired);            // worn out: the tail lies flat on the ground
        double run = Math.Min(1 - curl - droop, w.Running);
        double streamWave = Math.Sin(_phase) * 3;
        // where the tip and the curve's handles go for each pose, blended
        SKPoint Mix((double X, double Y) up, (double X, double Y) curled, (double X, double Y) flat, (double X, double Y) streamed)
        {
            double u = Math.Max(0, 1 - curl - droop - run);
            return new SKPoint((float)(up.X * u + curled.X * curl + flat.X * droop + streamed.X * run),
                               (float)(up.Y * u + curled.Y * curl + flat.Y * droop + streamed.Y * run));
        }
        var tip = Mix((8 + wag, 48 - Math.Abs(wag) * 0.2), (64, 93), (2, 97), (0, 70 + streamWave));
        var c1 = Mix((14, 88), (30, 99), (20, 93), (18, 84));
        var c2 = Mix((0 + wag * 0.4, 66), (50, 100), (10, 98), (8, 76 - streamWave));
        var p = new SKPath();
        p.MoveTo(basePt);
        p.CubicTo(c1, c2, tip);
        return p;
    }

    /// two fine whiskers each side, beside the cheeks (drooping with hurt and with flattened ears)
    public (SKPoint A, SKPoint B)[] Whiskers()
    {
        float droop = (float)(_hurt * 2 + Math.Max(0, -_perk) * 1.5);
        return new[]
        {
            (new SKPoint(22, 66), new SKPoint(10, 63.5f + droop)), (new SKPoint(22, 70), new SKPoint(10, 71.5f + droop)),
            (new SKPoint(78, 66), new SKPoint(90, 63.5f + droop)), (new SKPoint(78, 70), new SKPoint(90, 71.5f + droop)),
        };
    }
}
