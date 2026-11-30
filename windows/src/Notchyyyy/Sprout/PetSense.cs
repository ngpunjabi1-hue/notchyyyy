namespace Notchyyyy.Sprout;

/// <summary>
/// Petting (the Mac's PetSense, 1.7.1): the pointer rubbing back and forth over Home's Sprout. Moves under 1 pt are
/// ignored; a change of direction counts as a turn only after at least 10 pt of travel since the last one; three turns
/// within 1.3 s mean petting, which lasts 1.4 s and carries on while the rubbing does.
/// </summary>
public sealed class PetSense
{
    private double? _lastX;
    private int _dir;
    private double _travel;
    private readonly List<double> _turns = new();
    private double _until = double.NegativeInfinity;

    /// The pointer moved to <paramref name="x"/> (points, along Sprout) at <paramref name="now"/> (app-clock seconds).
    public void Stroke(double x, double now)
    {
        double? last = _lastX;
        _lastX = x;
        if (last is not { } l) return;
        double dx = x - l;
        if (Math.Abs(dx) <= 1) return;
        int d = dx > 0 ? 1 : -1;
        if (d != _dir)
        {
            if (_travel >= 10) _turns.Add(now);
            _dir = d; _travel = 0;
        }
        _travel += Math.Abs(dx);
        _turns.RemoveAll(t => now - t > 1.3);
        if (_turns.Count >= 3) _until = now + 1.4;
    }

    /// The pointer left: the next stroke starts afresh (petting itself still runs out on its own).
    public void Lift() { _lastX = null; _dir = 0; _travel = 0; }

    /// Read on the render thread (one double).
    public bool Petting(double now) => now < Volatile.Read(ref _until);
}
