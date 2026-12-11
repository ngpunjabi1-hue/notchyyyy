using Avalonia;
using Notchyyyy.Theme;

namespace Notchyyyy.Notch;

/// <summary>
/// Where the notch is, in one place. The notch has its own frame: <b>along</b> the screen edge (u, from the notch's
/// centre; for the top, to the right; for a side, downwards) and its <b>depth</b> away from the edge (v, into the
/// screen). Its shape, the hover zones and the springs all work in that frame, exactly as they did at the top; this
/// maps the frame onto the stage (the overlay window's content) for the chosen edge. Content (the open body, the
/// bubble) always stays upright: on a side a landscape box W × H lies H along the edge and W deep.
/// </summary>
public sealed class NotchGeometry
{
    public NotchEdge Edge { get; }
    public Size Stage { get; }

    public NotchGeometry(NotchEdge edge, Size stage) { Edge = edge; Stage = stage; }

    public bool Side => Edge != NotchEdge.Top;

    /// The stage size each edge needs: room for the open body, the tab bar under it and the hover zones.
    public static Size StageFor(NotchEdge edge) => edge == NotchEdge.Top ? new Size(820, 430) : new Size(760, 460);

    /// Where the notch's frame starts: the middle of its edge of the stage.
    public Point Anchor => Edge switch
    {
        NotchEdge.Right => new Point(Stage.Width, Stage.Height / 2),
        NotchEdge.Left => new Point(0, Stage.Height / 2),
        _ => new Point(Stage.Width / 2, 0),
    };

    /// The notch's frame (u along, v depth) to the stage.
    public Point ToStage(double u, double v)
    {
        var a = Anchor;
        return Edge switch
        {
            NotchEdge.Right => new Point(a.X - v, a.Y + u),
            NotchEdge.Left => new Point(a.X + v, a.Y + u),
            _ => new Point(a.X + u, a.Y + v),
        };
    }

    /// A stage point in the notch's frame (u along, v depth): what the hover tracker works with.
    public Point ToNotch(Point p)
    {
        var a = Anchor;
        return Edge switch
        {
            NotchEdge.Right => new Point(p.Y - a.Y, a.X - p.X),
            NotchEdge.Left => new Point(p.Y - a.Y, p.X - a.X),
            _ => new Point(p.X - a.X, p.Y - a.Y),
        };
    }

    /// A direction in the notch's frame as a stage direction (Sprout's gaze).
    public Vector DirToStage(double du, double dv) => Edge switch
    {
        NotchEdge.Right => new Vector(-dv, du),
        NotchEdge.Left => new Vector(dv, du),
        _ => new Vector(du, dv),
    };

    /// The notch-frame → stage map as a matrix (for the shape, built in the notch's frame).
    public Matrix Map
    {
        get
        {
            var a = Anchor;
            return Edge switch
            {
                // (u, v) → (a.X − v, a.Y + u)
                NotchEdge.Right => new Matrix(0, 1, -1, 0, a.X, a.Y),
                // (u, v) → (a.X + v, a.Y + u)
                NotchEdge.Left => new Matrix(0, 1, 1, 0, a.X, a.Y),
                _ => new Matrix(1, 0, 0, 1, a.X, a.Y),
            };
        }
    }

    /// An upright content box's extent in the notch's frame: at the top W along and H deep; on a side H along, W deep.
    public (double Along, double Depth) Fit(Size content) => Side ? (content.Height, content.Width) : (content.Width, content.Height);

    /// The stage rectangle of a box <paramref name="along"/> long and <paramref name="depth"/> deep, centred on the
    /// notch along its edge and flush with the edge.
    public Rect Box(double along, double depth) => Edge switch
    {
        NotchEdge.Right => new Rect(Anchor.X - depth, Anchor.Y - along / 2, depth, along),
        NotchEdge.Left => new Rect(Anchor.X, Anchor.Y - along / 2, depth, along),
        _ => new Rect(Anchor.X - along / 2, Anchor.Y, along, depth),
    };

    /// Where upright content of this size sits (the open body, the bubble): exactly the shape when it's open.
    public Rect Place(Size content) { var (a, d) = Fit(content); return Box(a, d); }

    /// A stage rectangle in the notch's frame (the hover tracker's zones). Rotations keep rectangles rectangles.
    public Rect ToNotch(Rect r)
    {
        var p = ToNotch(r.TopLeft); var q = ToNotch(r.BottomRight);
        return new Rect(new Point(Math.Min(p.X, q.X), Math.Min(p.Y, q.Y)), new Point(Math.Max(p.X, q.X), Math.Max(p.Y, q.Y)));
    }

    /// A move of <paramref name="d"/> toward the screen edge, in the stage (content "pours" in from the edge).
    public Vector TowardEdge(double d) => Edge switch
    {
        NotchEdge.Right => new Vector(d, 0),
        NotchEdge.Left => new Vector(-d, 0),
        _ => new Vector(0, -d),
    };

    /// The point of a content box of size <paramref name="content"/> that touches the edge, in its own coordinates:
    /// where it scales from as it pours in.
    public Point EdgePoint(Size content) => Edge switch
    {
        NotchEdge.Right => new Point(content.Width, content.Height / 2),
        NotchEdge.Left => new Point(0, content.Height / 2),
        _ => new Point(content.Width / 2, 0),
    };

    /// The tab bar's resting place: centred under the open body, <paramref name="gap"/> below it.
    public Rect PillHome(Size body, double gap, double width, double height)
    {
        var b = Place(body);
        return new Rect(b.Center.X - width / 2, b.Bottom + gap, width, height);
    }
}
