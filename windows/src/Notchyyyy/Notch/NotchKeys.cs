using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;

namespace Notchyyyy.Notch;

/// <summary>
/// The notch's keyboard, while it's open: Esc closes, Ctrl+1…9 switch to the visible tabs (⌘1…9 on the Mac), and the
/// Stopwatch tab's keys (Space, L, R; the timer's Space, R, ↑ ↓). The overlay only has the keyboard after a click
/// inside the open notch, as on the Mac.
/// </summary>
public static class NotchKeys
{
    /// Wires the keys to a window. The Stopwatch tab's keys are taken on the way in (tunnelling), before Avalonia's
    /// keyboard navigation: it used the arrows to move the focus, so ↑ ↓ never reached the timer (seen on Windows).
    /// Esc and Ctrl+1…9 come after the focused control has had its say (a search field clears itself on Esc first).
    public static void Attach(TopLevel w, NotchModel m, Action collapse)
    {
        bool Typing() => IsTyping(w.FocusManager?.GetFocusedElement());
        w.AddHandler(InputElement.KeyDownEvent, (_, e) => { if (HandleClock(m, e.Key, e.KeyModifiers, Typing())) e.Handled = true; }, RoutingStrategies.Tunnel);
        w.AddHandler(InputElement.KeyDownEvent, (_, e) => { if (Handle(m, collapse, e.Key, e.KeyModifiers)) e.Handled = true; }, RoutingStrategies.Bubble);
    }

    /// A text field has the keyboard and can be seen. One left focused on a tab that has gone away isn't typing: it
    /// kept the timer's Space, R and arrows from working (seen on Windows, after typing a task in Today).
    public static bool IsTyping(IInputElement? focused) =>
        focused is TextBox tb && tb.IsEffectivelyVisible && TopLevel.GetTopLevel(tb) is not null;

    /// Esc and Ctrl+1…9. True when the key was used.
    public static bool Handle(NotchModel m, Action collapse, Key key, KeyModifiers mods)
    {
        if (!m.Expanded) return false;
        if (key == Key.Escape) { collapse(); return true; }
        if (mods.HasFlag(KeyModifiers.Control) && key >= Key.D1 && key <= Key.D9)
        {
            int n = key - Key.D1;
            var tabs = m.VisibleTabs;
            if (n < tabs.Count) { m.Tab = tabs[n]; return true; }
        }
        return false;
    }

    /// The Stopwatch tab's keys: Space start / stop, L lap, R reset (the timer: Space, R, ↑ ↓). Not while a text field
    /// has the keyboard (<paramref name="typing"/>): then they're its.
    public static bool HandleClock(NotchModel m, Key key, KeyModifiers mods, bool typing) =>
        m.Expanded && m.Tab == Tab.Stopwatch && mods == KeyModifiers.None && !typing && ClockView.HandleKey(m, key);
}
