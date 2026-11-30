using Avalonia.Input;

namespace Notchyyyy.Notch;

/// <summary>
/// The notch's keyboard, while it's open: Esc closes, Ctrl+1…9 switch to the visible tabs (⌘1…9 on the Mac).
/// The overlay only has the keyboard after a click inside the open notch, as on the Mac.
/// </summary>
public static class NotchKeys
{
    /// True when the key was used.
    /// A text field has the keyboard and can be seen. One left focused on a tab that has gone away isn't typing: it
    /// kept the timer's Space, R and arrows from working (seen on Windows, after typing a task in Today).
    public static bool IsTyping(Avalonia.Input.IInputElement? focused) =>
        focused is Avalonia.Controls.TextBox tb && tb.IsEffectivelyVisible && Avalonia.Controls.TopLevel.GetTopLevel(tb) is not null;

    /// <paramref name="typing"/>: a text field has the keyboard (Space, R and the arrows are its, not the timer's).
    public static bool Handle(NotchModel m, Action collapse, Key key, KeyModifiers mods, bool typing = false)
    {
        if (!m.Expanded) return false;
        if (key == Key.Escape) { collapse(); return true; }
        if (mods.HasFlag(KeyModifiers.Control) && key >= Key.D1 && key <= Key.D9)
        {
            int n = key - Key.D1;
            var tabs = m.VisibleTabs;
            if (n < tabs.Count) { m.Tab = tabs[n]; return true; }
        }
        // the Stopwatch tab's keys: Space start / stop, L lap, R reset (the timer: Space, R, ↑ ↓)
        if (m.Tab == Tab.Stopwatch && mods == KeyModifiers.None && !typing && ClockView.HandleKey(m, key)) return true;
        return false;
    }
}
