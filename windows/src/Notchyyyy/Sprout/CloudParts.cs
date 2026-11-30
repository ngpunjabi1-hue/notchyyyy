using SkiaSharp;

namespace Notchyyyy.Sprout;

/// <summary>
/// The cloud's body (the Mac's CloudParts), in Sprout's 100×100 design space: a flat-bottomed base with round puffs on
/// top, merged into one outline. The puffs breathe on their own slow clocks, swell when it's lively, sink when it's
/// worn out, wobble when dizzy, bounce to music and stream back when running. A line-by-line port.
/// </summary>
public readonly struct CloudParts
{
    private readonly SproutMotion _w;
    private readonly double _t, _hurt;

    public CloudParts(SproutMotion w, double t, double hurt) { _w = w; _t = t; _hurt = hurt; }

    /// how puffed up it is: positive when lively, negative when worn out
    public double Fluff => Math.Clamp(_w.Happy * 0.7 + _w.Cheer + _w.Surprised + _w.Love * 0.6 + _w.Petted * 0.5
                                      - _w.Sleepy * 0.6 - _w.Tired - _hurt * 0.6, -1, 1);

    /// the bottom of the base: always on the floor line
    public const double Bottom = 91;
    /// the resting puffs (centre, radius), left to right; the biggest sits just right of centre so it never looks stamped
    public static readonly (SKPoint C, double R)[] Rest = { (new SKPoint(30, 60), 14.5), (new SKPoint(54, 51), 19.5), (new SKPoint(75, 63), 12) };

    public (SKPoint C, double R)[] Puffs()
    {
        var w = _w; double t = _t, run = w.Running, fluff = Fluff;
        return Rest.Select((pr, i) =>
        {
            var (c, r) = pr;
            // each puff breathes on its own slow clock; dizzy makes them wobble fast
            double breathe = Math.Sin(t * 1.7 + i * 1.9) * 0.7 * (1 - w.Dizzy) + Math.Sin(t * 9 + i * 2.4) * 1.3 * w.Dizzy;
            // music: the puffs bounce one after another on the beat
            double bounce = Math.Abs(Math.Sin(t * 6 - i * 0.7)) * 1.4 * w.Music;
            double height = (c.Y - 51) / 12;                     // 0 for the top puff … ~1 for the low ones
            double rr = r * (1 + 0.07 * fluff) + breathe + bounce;
            // tired: the high puffs sink a little; running: the top streams back behind
            double sink = w.Tired * (1 - height) * 3 + w.Sleepy * (1 - height) * 1.5;
            double lean = -run * (1 - height) * 4;
            return (new SKPoint((float)(c.X + lean), (float)(c.Y + sink - bounce * 0.4)), rr);
        }).ToArray();
    }

    /// where the shine sits: up and to the left on the big top puff, riding along as it swells, sinks or bobs
    public SKPoint Gloss()
    {
        var (c, r) = Puffs()[1];
        return new SKPoint((float)(c.X - r * 0.5), (float)(c.Y - r * 0.52));
    }

    public SKPath Outline()
    {
        using var basePath = new SKPath();
        basePath.AddRoundRect(new SKRect(7, 64, 93, (float)Bottom), 13.5f, 13.5f);
        // a solid core under the puffs, so where three of them meet there's never a pinhole left in the outline
        using var core = new SKPath();
        core.AddOval(new SKRect(22, 52, 80, 84));
        var shape = basePath.Op(core, SKPathOp.Union) ?? new SKPath(basePath);
        foreach (var (c, r) in Puffs())
        {
            using var puff = new SKPath();
            puff.AddCircle(c.X, c.Y, (float)r);
            var next = shape.Op(puff, SKPathOp.Union);
            if (next is not null) { shape.Dispose(); shape = next; }
        }
        return shape;
    }
}
