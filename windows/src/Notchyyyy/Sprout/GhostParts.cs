using SkiaSharp;

namespace Notchyyyy.Sprout;

/// <summary>
/// The ghost's body (the Mac's GhostParts, 1.8), in the 100×100 design space: a round dome over straight sides and a
/// hem of three EQUAL rounded scallops that sway in one soft ripple, plus two little arms. Only the sway moves the hem:
/// the scallops never change size or depth (the user rejected a hem that did). Lively moods lift the arms (cheering
/// waves them); tired or sleepy ones let them hang and slow the hem. A line-by-line port.
/// </summary>
public readonly struct GhostParts
{
    private readonly SproutMotion _w;
    private readonly double _t, _hurt;

    public GhostParts(SproutMotion w, double t, double hurt) { _w = w; _t = t; _hurt = hurt; }

    public static readonly SKPoint Dome = new(50, 50);
    public const float DomeR = 30, HemY = 78, Depth = 12.5f;

    /// −1 (worn out) … 1 (lively)
    public double Lively => Math.Clamp(_w.Happy + _w.Cheer + _w.Surprised + _w.Love * 0.6 + _w.Petted * 0.5 + _w.Running * 0.4
                                       - _w.Sleepy - _w.Tired - _hurt * 0.6, -1, 1);

    /// how far each scallop sways sideways, right to left: one soft ripple along the hem; faster when running, slower
    /// when worn out; trailing back when running
    public double[] Sways()
    {
        var w = _w; double t = _t;
        double amp = 1.4 * (1 - 0.6 * Math.Min(1, w.Sleepy + w.Tired));
        double speed = 3.0 + 3 * w.Running + 1.5 * (w.Happy + w.Cheer);
        double trail = -w.Running * 2.5;
        return Enumerable.Range(0, 3).Select(i => amp * Math.Sin(t * speed - i * 1.1) + trail).ToArray();
    }

    /// each arm's direction in degrees (y down: 180 straight out left, 135 down-left, 225 up-left)
    public double ArmAngle(bool left)
    {
        double wave = Math.Sin(_t * 10) * 18 * _w.Cheer + Math.Sin(_t * 6) * 8 * (_w.Happy + _w.Love);
        double lively = Lively;
        double a = 145 + 52 * Math.Max(0, lively) + 20 * Math.Min(0, lively) + (left ? wave : -wave);
        return left ? a : 180 - a;
    }

    public SKPath Outline()
    {
        var c = Dome; float r = DomeR, hem = HemY;
        var p = new SKPath();
        p.MoveTo(c.X - r, c.Y);
        p.ArcTo(new SKRect(c.X - r, c.Y - r, c.X + r, c.Y + r), 180, 180, false);   // over the top
        p.LineTo(c.X + r, hem);
        // the hem, right to left: three equal rounded scallops meeting in neat points
        var sw = Sways();
        float x0 = c.X + r, width = 2 * r / 3;
        for (int i = 0; i < 3; i++)
        {
            float a = x0 - width * i, b = a - width, s = (float)sw[i];
            p.CubicTo(a + s, hem + Depth, b + s, hem + Depth, b, hem);
        }
        p.LineTo(c.X - r, c.Y);
        p.Close();

        // the arms: little rounded nubs on each side, merged into the body so the outline stays one shape
        var shape = p;
        foreach (var left in new[] { true, false })
        {
            double a = ArmAngle(left) * Math.PI / 180;
            var b = new SKPoint(left ? 21.5f : 78.5f, 64);
            var ac = new SKPoint((float)(b.X + Math.Cos(a) * 4.5), (float)(b.Y + Math.Sin(a) * 4.5));
            using var arm = new SKPath();
            arm.AddRoundRect(new SKRect(-6, -3.75f, 6, 3.75f), 3.75f, 3.75f);
            arm.Transform(SKMatrix.CreateRotation((float)a).PostConcat(SKMatrix.CreateTranslation(ac.X, ac.Y)));
            var next = shape.Op(arm, SKPathOp.Union);
            if (next is not null) { shape.Dispose(); shape = next; }
        }
        return shape;
    }
}
