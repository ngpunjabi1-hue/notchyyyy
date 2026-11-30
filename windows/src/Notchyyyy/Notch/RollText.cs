using System.Globalization;
using Avalonia;
using Avalonia.Media;
using Notchyyyy.Theme;

namespace Notchyyyy.Notch;

/// <summary>
/// Figures that roll when they change (SwiftUI's numeric text transition): each figure that differs slides out
/// while the new one slides in from the other side and the two cross-fade, over 0.3 s. Counting down, new figures
/// come from above; counting up, from below. Figures sit in equal-width slots, so the text never shimmies.
/// Figures are drawn as outlines, not as text: text is snapped to whole pixels, so a figure sliding slowly at the end
/// of a roll moved in one-pixel steps (measured frame by frame); an outline sits wherever it is.
/// </summary>
public sealed class RollText
{
    private string _from = "", _to = "";
    private double _at = double.NegativeInfinity;
    private int _dir = -1;
    private readonly double _size;
    private readonly FontWeight _weight;
    public double Duration { get; init; } = 0.3;

    public RollText(double size, FontWeight weight) { _size = size; _weight = weight; }

    public string Text => _to;
    public bool Rolling(double now) => now - _at < Duration;

    /// The text to show from <paramref name="now"/>; <paramref name="dir"/> −1 counts down (new from above), +1 up.
    /// <paramref name="changedAt"/>: when it really changed (a countdown knows the moment its second turned), so the
    /// roll keeps time with the clock even if this frame came late.
    public void Set(string s, double now, int dir = -1, bool animate = true, double? changedAt = null)
    {
        if (s == _to) return;
        if (!animate || _to.Length == 0) { _from = _to = s; _at = double.NegativeInfinity; return; }
        // mid-roll, start from whatever is most visible now
        _from = Rolling(now) && (now - _at) / Duration < 0.5 ? _from : _to;
        _to = s; _at = Math.Min(now, changedAt ?? now); _dir = dir;
    }

    /// When a countdown showing whole seconds last changed its figures, <paramref name="left"/> seconds before the end.
    public static double SecondTurned(double now, double left) => now - (Math.Ceiling(left - 0.001) + 0.001 - left);

    private FormattedText F(string s, Color c) => new(s, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
        new Typeface(LT.Ui, FontStyle.Normal, _weight), _size, new SolidColorBrush(c));

    private double DigitW => _digitW ??= Enumerable.Range(0, 10).Max(d => F(d.ToString(), Colors.White).WidthIncludingTrailingWhitespace);
    private double? _digitW;
    private double SlotW(char ch) => char.IsDigit(ch) ? DigitW : F(ch.ToString(), Colors.White).WidthIncludingTrailingWhitespace;
    public double Width(string s) => s.Sum(SlotW);
    public double Height => F("0", Colors.White).Height;

    /// Draws the text with its left edge at <paramref name="x"/>, centred on <paramref name="cy"/>.
    public void Draw(DrawingContext ctx, double x, double cy, Color c, double now)
    {
        double t = Math.Clamp((now - _at) / Duration, 0, 1), p = 1 - Math.Pow(1 - t, 3);
        double h = Height, travel = h * 0.42;
        if (t >= 1 || _from == _to) { Line(ctx, _to, x, cy, c, 0, 1); return; }
        if (_from.Length != _to.Length)
        {
            // a different shape (10:00 → 9:59): the whole text cross-fades, with the same small slide
            Line(ctx, _from, x + (Width(_to) - Width(_from)), cy, c, -_dir * travel * p, 1 - p);
            Line(ctx, _to, x, cy, c, _dir * travel * (1 - p), p);
            return;
        }
        double px = x;
        for (int i = 0; i < _to.Length; i++)
        {
            char a = _from[i], b = _to[i];
            double w = SlotW(b);
            if (a == b) Glyph(ctx, b, px, w, cy, c, 0, 1);
            else
            {
                Glyph(ctx, a, px, w, cy, c, -_dir * travel * p, 1 - p);
                Glyph(ctx, b, px, w, cy, c, _dir * travel * (1 - p), p);
            }
            px += w;
        }
    }

    private void Line(DrawingContext ctx, string s, double x, double cy, Color c, double dy, double a)
    {
        foreach (var ch in s) { double w = SlotW(ch); Glyph(ctx, ch, x, w, cy, c, dy, a); x += w; }
    }

    private void Glyph(DrawingContext ctx, char ch, double x, double w, double cy, Color c, double dy, double a)
    {
        if (a <= 0.004 || char.IsWhiteSpace(ch)) return;
        var f = F(ch.ToString(), c);
        var g = f.BuildGeometry(new Point(x + (w - f.WidthIncludingTrailingWhitespace) / 2, cy - f.Height / 2 + dy));
        if (g is not null) ctx.DrawGeometry(new SolidColorBrush(c.WithOpacity(a)), null, g);
    }
}
