using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.VisualTree;
using Notchyyyy.Notch;
using Notchyyyy.Theme;

namespace Notchyyyy.Platform;

/// <summary>
/// `--win-selftest --out DIR`: the overlay checked on real Windows (run on GitHub's Windows runners).
/// Moves the real cursor, asks Windows which window is under a point, captures the screen, and writes
/// PASS/FAIL lines to DIR/selftest.txt and screenshots to DIR/*.png. Exits 1 if anything failed.
/// </summary>
public static class WinSelfTest
{
    // ---- Win32 ----
    [StructLayout(LayoutKind.Sequential)] struct POINT { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] struct RECT { public int L, T, R, B; }
    [StructLayout(LayoutKind.Sequential)]
    struct BITMAPINFOHEADER { public int Size, Width, Height; public short Planes, BitCount; public int Compression, SizeImage, XPels, YPels, ClrUsed, ClrImportant; }

    [DllImport("user32.dll")] static extern bool SetCursorPos(int x, int y);
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll", SetLastError = true)] static extern uint SendInput(uint n, INPUT[] inputs, int size);
    [StructLayout(LayoutKind.Sequential)] struct MOUSEINPUT { public int dx, dy; public uint mouseData, dwFlags, time; public IntPtr extra; }
    [StructLayout(LayoutKind.Sequential)] struct KEYBDINPUT { public ushort vk, scan; public uint flags, time; public IntPtr extra; }
    [StructLayout(LayoutKind.Explicit)] struct INPUTUNION { [FieldOffset(0)] public MOUSEINPUT mi; [FieldOffset(0)] public KEYBDINPUT ki; }
    [StructLayout(LayoutKind.Sequential)] struct INPUT { public uint type; public INPUTUNION u; }

    /// A real left click where the cursor is (goes through Windows' input queue like a trackpad click).
    static void Click()
    {
        var down = new INPUT { type = 0, u = new INPUTUNION { mi = new MOUSEINPUT { dwFlags = 0x0002 } } };
        var up = new INPUT { type = 0, u = new INPUTUNION { mi = new MOUSEINPUT { dwFlags = 0x0004 } } };
        SendInput(2, new[] { down, up }, Marshal.SizeOf<INPUT>());
    }

    /// Types text as real Unicode key presses.
    static void Type(string text)
    {
        var list = new List<INPUT>();
        foreach (char ch in text)
        {
            list.Add(new INPUT { type = 1, u = new INPUTUNION { ki = new KEYBDINPUT { scan = ch, flags = 0x0004 } } });
            list.Add(new INPUT { type = 1, u = new INPUTUNION { ki = new KEYBDINPUT { scan = ch, flags = 0x0004 | 0x0002 } } });
        }
        SendInput((uint)list.Count, list.ToArray(), Marshal.SizeOf<INPUT>());
    }

    /// Real key presses: each virtual key down in order, then all up in reverse.
    static void Keys(params ushort[] vks)
    {
        var list = new List<INPUT>();
        foreach (var vk in vks) list.Add(new INPUT { type = 1, u = new INPUTUNION { ki = new KEYBDINPUT { vk = vk } } });
        foreach (var vk in Enumerable.Reverse(vks)) list.Add(new INPUT { type = 1, u = new INPUTUNION { ki = new KEYBDINPUT { vk = vk, flags = 0x0002 } } });
        SendInput((uint)list.Count, list.ToArray(), Marshal.SizeOf<INPUT>());
    }
    [DllImport("user32.dll")] static extern bool GetCursorPos(out POINT p);
    [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(POINT p);
    [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr h, uint flags);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] static extern IntPtr GetWindowLongPtr(IntPtr h, int i);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr h, int cmd);
    [DllImport("user32.dll")] static extern int GetSystemMetrics(int i);
    [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr h);
    [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr h, IntPtr dc);
    [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleBitmap(IntPtr dc, int w, int h);
    [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc, IntPtr o);
    [DllImport("gdi32.dll")] static extern bool BitBlt(IntPtr d, int x, int y, int w, int h, IntPtr s, int sx, int sy, uint rop);
    [DllImport("gdi32.dll")] static extern int GetDIBits(IntPtr dc, IntPtr bmp, uint start, uint lines, byte[] bits, ref BITMAPINFOHEADER bi, uint usage);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr o);
    [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);

    const int GWL_EXSTYLE = -20;
    const long WS_EX_TOPMOST = 0x8, WS_EX_TRANSPARENT = 0x20, WS_EX_TOOLWINDOW = 0x80, WS_EX_APPWINDOW = 0x40000, WS_EX_LAYERED = 0x80000;

    sealed record Shot(int W, int H, byte[] Bgra)
    {
        public (int r, int g, int b) At(int x, int y) { int i = (y * W + x) * 4; return (Bgra[i + 2], Bgra[i + 1], Bgra[i]); }
    }

    static Shot Capture()
    {
        int w = GetSystemMetrics(0), h = GetSystemMetrics(1);
        IntPtr screen = GetDC(IntPtr.Zero), mem = CreateCompatibleDC(screen), bmp = CreateCompatibleBitmap(screen, w, h);
        IntPtr old = SelectObject(mem, bmp);
        BitBlt(mem, 0, 0, w, h, screen, 0, 0, 0x00CC0020 | 0x40000000);   // SRCCOPY | CAPTUREBLT (includes layered windows)
        var bi = new BITMAPINFOHEADER { Size = 40, Width = w, Height = -h, Planes = 1, BitCount = 32 };
        var buf = new byte[w * h * 4];
        GetDIBits(mem, bmp, 0, (uint)h, buf, ref bi, 0);
        SelectObject(mem, old); DeleteObject(bmp); DeleteDC(mem); ReleaseDC(IntPtr.Zero, screen);
        return new Shot(w, h, buf);
    }

    static void Save(Shot s, string path)
    {
        using var wb = new WriteableBitmap(new PixelSize(s.W, s.H), new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Opaque);
        using (var fb = wb.Lock())
        {
            for (int y = 0; y < s.H; y++)
                Marshal.Copy(s.Bgra, y * s.W * 4, fb.Address + y * fb.RowBytes, s.W * 4);
        }
        wb.Save(path, new PngBitmapEncoderOptions());
    }

    public static async void Run(Shell sh)
    {
        var dir = Theme.Debug.Value("--out") ?? Path.Combine(Path.GetTempPath(), "notchyyyy-winselftest");
        Directory.CreateDirectory(dir);
        var theme = LT.Light ? "light" : "dark";
        var lines = new List<string>();
        void Log(string l) { lines.Add(l); File.WriteAllLines(Path.Combine(dir, $"selftest-{theme}.txt"), lines); Console.WriteLine(l); }
        void Check(string name, bool ok, string detail = "") => Log((ok ? "PASS " : "FAIL ") + name + (detail.Length > 0 ? $"  ({detail})" : ""));
        Task Wait(double s) => Task.Delay(TimeSpan.FromSeconds(s));

        try
        {
            if (!OperatingSystem.IsWindows()) { Log("SKIP not Windows"); return; }
            await Wait(1.5);
            var w = sh.Window;
            var hwnd = w.TryGetPlatformHandle()?.Handle ?? IntPtr.Zero;
            Check("has a window handle", hwnd != IntPtr.Zero);
            double s = w.RenderScaling;
            int sw = GetSystemMetrics(0), shh = GetSystemMetrics(1);
            GetWindowRect(hwnd, out var rc);
            Log($"INFO screen {sw}x{shh}, scaling {s}, window rect {rc.L},{rc.T} → {rc.R},{rc.B}");

            long ex = GetWindowLongPtr(hwnd, GWL_EXSTYLE).ToInt64();
            Check("always on top (WS_EX_TOPMOST)", (ex & WS_EX_TOPMOST) != 0);
            Check("off the taskbar and Alt+Tab (WS_EX_TOOLWINDOW, no WS_EX_APPWINDOW)", (ex & WS_EX_TOOLWINDOW) != 0 && (ex & WS_EX_APPWINDOW) == 0);
            Check("layered", (ex & WS_EX_LAYERED) != 0);
            Check("click-through while closed (WS_EX_TRANSPARENT)", (ex & WS_EX_TRANSPARENT) != 0);
            Check("visible", IsWindowVisible(hwnd));
            int cx = (rc.L + rc.R) / 2, cy = (rc.T + rc.B) / 2;
            var geo = sh.Stage.Geometry;
            Log($"INFO edge {geo.Edge}");
            if (geo.Edge == NotchEdge.Top)
            {
                Check("centred horizontally on the screen", Math.Abs(cx - sw / 2) <= 1, $"window centre {cx}, screen centre {sw / 2}");
                Check("flush with the top of the screen", rc.T == 0, $"top {rc.T}");
            }
            else
            {
                // flush with its side, centred top to bottom in the work area (clear of the taskbar)
                var wa = w.Screens.Primary!.WorkingArea;
                int waMid = wa.Y + wa.Height / 2;
                Check($"flush with the {geo.Edge.ToString().ToLowerInvariant()} edge of the screen", geo.Edge == NotchEdge.Right ? rc.R == sw : rc.L == 0, $"left {rc.L}, right {rc.R}, screen width {sw}");
                Check("centred top to bottom in the work area", Math.Abs(cy - waMid) <= 1, $"window centre {cy}, work area centre {waMid}");
            }

            int Px(double dip) => (int)Math.Round(dip * s);
            // a point on the stage (DIPs, from its top-left) on screen; and one in the notch's own frame (along its
            // edge from its middle, depth in from the edge), so the checks below follow whichever edge it's on
            POINT OnStage(Point p) => new() { X = rc.L + Px(p.X), Y = rc.T + Px(p.Y) };
            POINT InNotch(double u, double v) => OnStage(geo.ToStage(u, v));
            Point NotchAt(int x, int y) => geo.ToNotch(new Point((x - rc.L) / s, (y - rc.T) / s));
            var (ba, bd) = sh.Model.BodyExtent;
            var bodyAt = geo.Place(sh.Model.BodySize).TopLeft;     // the open body's top-left on the stage (its content is upright)
            var pill = InNotch(0, 12);
            var away = geo.Edge switch
            {
                NotchEdge.Right => new POINT { X = Px(120), Y = shh / 2 },
                NotchEdge.Left => new POINT { X = sw - Px(120), Y = shh / 2 },
                _ => new POINT { X = cx, Y = shh - Px(120) },
            };
            var body = InNotch(ba * 0.28, bd * 0.66);
            // a spot of plain background in the open body: below Home's cards, clear of the rounded corner
            var plain = OnStage(bodyAt + new Point(600, 288));

            // closed: the pill is drawn, and clicks pass straight through it
            SetCursorPos(away.X, away.Y);
            await Wait(0.8);
            Check("starts closed", !sh.Model.Expanded);
            var under = GetAncestor(WindowFromPoint(pill), 2);
            Check("closed: a click on the pill goes to the window behind", under != hwnd, $"hwnd under pill {under}, ours {hwnd}");
            var closed = Capture(); Save(closed, Path.Combine(dir, $"{theme}-1-closed.png"));
            var dot = InNotch(0, 3);
            var (pr, pg, pb) = closed.At(dot.X, dot.Y);
            Check("closed pill is drawn in black", pr + pg + pb <= 6, $"pixel {pr},{pg},{pb}");

            // transparency: with the window hidden, everything outside the pill must look exactly the same
            ShowWindow(hwnd, 0);
            await Wait(0.6);
            var hidden = Capture(); Save(hidden, Path.Combine(dir, $"{theme}-0-without-app.png"));
            ShowWindow(hwnd, 8);   // SW_SHOWNA: show without activating
            await Wait(0.6);
            var shown = Capture();
            int diff = 0, compared = 0;
            for (int y = rc.T; y < Math.Min(rc.B, shh); y += 2)
            for (int x = Math.Max(rc.L, 0); x < Math.Min(rc.R, sw); x += 2)
            {
                var n = NotchAt(x, y);
                bool inPill = Math.Abs(n.X) <= 160 && n.Y <= 40;
                if (inPill) continue;
                compared++;
                var a = shown.At(x, y); var b = hidden.At(x, y);
                if (Math.Abs(a.r - b.r) + Math.Abs(a.g - b.g) + Math.Abs(a.b - b.b) > 6) diff++;
            }
            Check("transparent: nothing drawn outside the pill (no box, no shadow)", diff == 0, $"{diff} of {compared} pixels differ");

            // real hover: the cursor onto the pill swells it, then it opens
            SetCursorPos(pill.X, pill.Y);
            await Wait(0.06);
            bool hovering = sh.Model.Hovering || sh.Model.Expanded;
            Check("real cursor on the pill is noticed (hover)", hovering);
            await Wait(0.6);
            Check("opens on hover", sh.Model.Expanded);
            await Wait(0.6);
            var open = Capture(); Save(open, Path.Combine(dir, $"{theme}-2-open.png"));
            long ex2 = GetWindowLongPtr(hwnd, GWL_EXSTYLE).ToInt64();
            Check("open: takes clicks (no WS_EX_TRANSPARENT)", (ex2 & WS_EX_TRANSPARENT) == 0);
            var underBody = GetAncestor(WindowFromPoint(body), 2);
            Check("open: a click on the body reaches the notch", underBody == hwnd, $"hwnd under body {underBody}");
            var (br, bg, bb) = open.At(plain.X, plain.Y);
            int expect = LT.Light ? 249 : 0;
            Check("open body drawn in the theme's background", Math.Abs(br - expect) <= 3 && Math.Abs(bg - expect) <= 3 && Math.Abs(bb - expect) <= 3, $"pixel {br},{bg},{bb}");

            // text is smoothed in grayscale: no red/blue sub-pixel fringes on the neutral "Home" label
            int fringe = 0;
            var label = OnStage(bodyAt + new Point(14 + 18 + 10, 8));
            for (int y = label.Y; y < label.Y + Px(16); y++)
            for (int x = label.X; x < label.X + Px(45); x++)
            {
                var (r, g, b) = open.At(x, y);
                fringe = Math.Max(fringe, Math.Max(r, Math.Max(g, b)) - Math.Min(r, Math.Min(g, b)));
            }
            Check("text has no colour fringes (grayscale smoothing)", fringe <= 16, $"largest channel spread in the Home label: {fringe}");

            // moving inside keeps it open; leaving closes it
            SetCursorPos(body.X, body.Y);
            await Wait(0.8);
            Check("stays open with the cursor inside", sh.Model.Expanded);
            SetCursorPos(away.X, away.Y);
            await Wait(0.25);
            Check("doesn't close the instant the cursor leaves", sh.Model.Expanded);
            await Wait(0.8);
            Check("closes after the cursor leaves", !sh.Model.Expanded);
            long ex3 = GetWindowLongPtr(hwnd, GWL_EXSTYLE).ToInt64();
            Check("closed again: click-through restored", (ex3 & WS_EX_TRANSPARENT) != 0);
            await Wait(0.5);
            var after = Capture(); Save(after, Path.Combine(dir, $"{theme}-3-closed-again.png"));
            int diff2 = 0;
            // the closed pill's own live content (Sprout breathing and blinking, a breathing Zz when the runner has been
            // idle a minute, music bars) is allowed to move: anything left behind by the open notch would be outside it
            var cs = sh.Model.ClosedSize;
            for (int y = rc.T; y < Math.Min(rc.B, shh); y += 2)
            for (int x = Math.Max(rc.L, 0); x < Math.Min(rc.R, sw); x += 2)
            {
                var n = NotchAt(x, y);
                if (n.Y < cs.Height + 4 && Math.Abs(n.X) <= cs.Width / 2 + 4) continue;
                var a = after.At(x, y); var b = closed.At(x, y);
                if (Math.Abs(a.r - b.r) + Math.Abs(a.g - b.g) + Math.Abs(a.b - b.b) > 30) diff2++;
            }
            Check("closed again looks like before it opened (nothing left behind)", diff2 < 20, $"{diff2} pixels differ outside the pill");

            // the cursor position is read correctly at the edge of the hot zone (DPI mapping): 56 pt either side of the
            // closed pill's middle, worked out from the model so the check follows the pill's size
            double edge = sh.Model.ClosedCore / 2 + 56;
            var inZone = InNotch(edge - 6, 10);
            SetCursorPos(inZone.X, inZone.Y);
            await Wait(0.06);
            Check($"hover zone reaches {edge - 6:0} pt from the pill's middle", sh.Model.Hovering || sh.Model.Expanded);
            SetCursorPos(away.X, away.Y);
            await Wait(1.2);
            var outZone = InNotch(edge + 6, 10);
            SetCursorPos(outZone.X, outZone.Y);
            await Wait(0.5);
            Check($"and stops before {edge + 6:0} pt (zone is ±{edge:0})", !sh.Model.Hovering && !sh.Model.Expanded);
            SetCursorPos(away.X, away.Y);
            await Wait(1.0);

            // ---- step 3: the tab bar with the real mouse and keyboard ----
            var before = GetForegroundWindow();
            Log($"INFO foreground before opening: {before}");
            SetCursorPos(pill.X, pill.Y);
            await Wait(0.8);
            Check("re-opens on hover", sh.Model.Expanded);
            await Wait(0.4);
            var st = sh.Stage;
            POINT Btn(double cxDip) => new() { X = rc.L + Px(st.PillRect.X + cxDip), Y = rc.T + Px(st.PillRect.Y + TabPill.RowHeight / 2) };
            var tabs = st.Pill.Tabs;
            var media = Btn(st.Pill.ButtonCentre(1));
            SetCursorPos(media.X, media.Y);
            await Wait(0.3);
            Check("the cursor on the tab bar keeps the notch open", sh.Model.Expanded);
            Click();
            await Wait(0.6);
            Check("clicking a tab selects it", sh.Model.Tab == tabs[1], $"tab {sh.Model.Tab}");
            Check("a click inside gives the notch the keyboard", GetForegroundWindow() == hwnd);
            var mediaShot = Capture(); Save(mediaShot, Path.Combine(dir, $"{theme}-4-tab-media.png"));
            // whatever is behind the tab bar (here the runner's terminal text) must not show through it
            int rowY = rc.T + Px(st.PillRect.Y + TabPill.RowHeight / 2 - TabPill.Button / 2 - 2.5);
            int lo = 255, hi = 0;
            for (int x = rc.L + Px(st.PillRect.X + 24); x < rc.L + Px(st.PillRect.X + st.Pill.GlassWidth - 24); x++)
            {
                var (r, _, _) = mediaShot.At(x, rowY);
                lo = Math.Min(lo, r); hi = Math.Max(hi, r);
            }
            Check("nothing behind the tab bar shows through it", hi - lo <= 2, $"{hi - lo} levels of variation along the capsule");
            Keys(0x11, 0x33);   // Ctrl+3
            await Wait(0.6);
            Check("Ctrl+3 switches to the third tab", sh.Model.Tab == tabs[2], $"tab {sh.Model.Tab}");
            var sel = Btn(st.Pill.ButtonCentre(7));
            SetCursorPos(sel.X, sel.Y);
            await Wait(0.2);
            Click();
            await Wait(0.6);
            Check("clicking the last tab selects it", sh.Model.Tab == tabs[7], $"tab {sh.Model.Tab}");
            var lastShot = Capture(); Save(lastShot, Path.Combine(dir, $"{theme}-5-tab-settings.png"));
            Keys(0x1B);         // Esc
            await Wait(0.3);
            Check("Esc closes", !sh.Model.Expanded);
            await Wait(0.6);
            Check("after closing, the keyboard goes back to the app you were in", GetForegroundWindow() == before, $"foreground {GetForegroundWindow()}, expected {before}");
            // the close button
            SetCursorPos(away.X, away.Y);
            await Wait(0.6);
            SetCursorPos(pill.X, pill.Y);
            await Wait(0.8);
            var close = Btn(st.Pill.CloseCentre);
            SetCursorPos(close.X, close.Y);
            await Wait(0.3);
            Click();
            await Wait(0.4);
            Check("the close button closes", !sh.Model.Expanded);
            SetCursorPos(away.X, away.Y);
            await Wait(0.8);

            // ---- step 5: Settings › About, typing your name with the real keyboard; launch at login ----
            sh.Model.Tab = Tab.Settings;
            SetCursorPos(pill.X, pill.Y);
            await Wait(0.9);
            Check("re-opens on Settings", sh.Model.Expanded && sh.Model.Tab == Tab.Settings);
            await Wait(0.5);
            // go to About the way a person would: click it in the sidebar
            if (sh.Stage.Body.CurrentSettings is { } settings)
            {
                var sp = settings.Sidebar.TranslatePoint(new Point(70, Notch.SettingsSidebar.Y((int)Notch.SettingsPage.About) + 16), sh.Window)!.Value;
                SetCursorPos(rc.L + Px(sp.X), rc.T + Px(sp.Y));
                await Wait(0.2);
                Click();
                await Wait(0.7);
                Check("clicking About in the sidebar opens it", Notch.SettingsView.LastPage == Notch.SettingsPage.About);
            }
            var box = sh.Stage.Body.CurrentSettings?.CurrentPage?.GetVisualDescendants().OfType<TextBox>().FirstOrDefault();
            Check("About shows the name field", box is not null);
            if (box is not null)
            {
                var bp = box.TranslatePoint(new Point(box.Bounds.Width / 2, box.Bounds.Height / 2), sh.Window)!.Value;
                SetCursorPos(rc.L + Px(bp.X), rc.T + Px(bp.Y));
                await Wait(0.2);
                Click();
                await Wait(0.4);
                Check("clicking the field gives it the keyboard", box.IsFocused && GetForegroundWindow() == hwnd);
                Keys(0x11, 0x41);           // Ctrl+A, then type over it
                Type("Robin");
                Keys(0x0D);                 // Enter
                await Wait(0.4);
                Check("typing a name and pressing Enter saves it", sh.Model.UserName == "Robin", $"name '{sh.Model.UserName}'");
                Save(Capture(), Path.Combine(dir, $"{theme}-6-settings-about.png"));
            }
            Keys(0x1B);
            await Wait(0.8);
            bool wasOn = Startup.IsOn;
            Startup.Set(true);
            Check("launch at login: on adds Notchyyyy to Windows' startup list", Startup.IsOn);
            using (var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run"))
                Check("launch at login: it starts this exe", (k?.GetValue("Notchyyyy") as string) == Startup.Command, $"{k?.GetValue("Notchyyyy")}");
            Startup.Set(false);
            Check("launch at login: off removes it", !Startup.IsOn);
            if (wasOn) Startup.Set(true);
#if WINDOWS
            // ---- step 6: a real media session, published the way Spotify or a browser does (SMTC) ----
            Windows.Media.Playback.MediaPlayer? mp = null;
            try { mp = new Windows.Media.Playback.MediaPlayer(); }
            catch (Exception e) { Log($"INFO can't make a media session on this machine: {e.Message}"); }
            if (sh.Model.Media.Unavailable is { } why) Log($"INFO media sessions unavailable here: {why}");
            else if (mp is not null)
            {
                const string Tune = "Notchyyyy self-test tune";
                mp.CommandManager.IsEnabled = false;
                var smtc = mp.SystemMediaTransportControls;
                smtc.IsEnabled = true; smtc.IsPlayEnabled = true; smtc.IsPauseEnabled = true;
                smtc.IsNextEnabled = true; smtc.IsPreviousEnabled = true;
                var presses = new System.Collections.Concurrent.ConcurrentQueue<string>();
                smtc.ButtonPressed += (_, a) => presses.Enqueue(a.Button.ToString());
                smtc.DisplayUpdater.Type = Windows.Media.MediaPlaybackType.Music;
                smtc.DisplayUpdater.MusicProperties.Title = Tune;
                smtc.DisplayUpdater.MusicProperties.Artist = "Sprout";
                smtc.DisplayUpdater.Update();
                smtc.PlaybackStatus = Windows.Media.MediaPlaybackStatus.Playing;
                var player = sh.Model.Media;
                for (int i = 0; i < 60 && !(player.Title == Tune && player.IsPlaying); i++) await Wait(0.1);
                Check("Media sees a playing media session", player.Title == Tune, $"title '{player.Title}', app '{player.AppName}' ({player.AppId})");
                Check("it shows as playing, with its artist", player.IsPlaying && player.Artist == "Sprout");
                Check("the closed pill shows music bars", sh.Model.LiveActivity);

                sh.Model.Tab = Tab.Media;
                SetCursorPos(pill.X, pill.Y);
                await Wait(1.2);
                var mv = sh.Stage.Body.CurrentMedia;
                Check("opens on the Media tab, showing the player", mv is { ShowingPlayer: true });
                Save(Capture(), Path.Combine(dir, $"{theme}-7-media-playing.png"));
                if (mv is not null)
                {
                    var pp = mv.Play.TranslatePoint(new Point(mv.Play.Bounds.Width / 2, mv.Play.Bounds.Height / 2), sh.Window)!.Value;
                    SetCursorPos(rc.L + Px(pp.X), rc.T + Px(pp.Y));
                    await Wait(0.3);
                    Click();
                    for (int i = 0; i < 30 && !presses.Contains("Pause"); i++) await Wait(0.1);
                    Check("clicking pause reaches the playing app", presses.Contains("Pause"), string.Join(",", presses));
                    // the app pauses: the notch follows
                    smtc.PlaybackStatus = Windows.Media.MediaPlaybackStatus.Paused;
                    for (int i = 0; i < 30 && player.IsPlaying; i++) await Wait(0.1);
                    await Wait(0.9);   // past the moment the click's own state is kept
                    Check("the app pausing shows as paused", !player.IsPlaying && !mv.Play.ShowsPause);
                    var np = mv.NextButton.TranslatePoint(new Point(mv.NextButton.Bounds.Width / 2, mv.NextButton.Bounds.Height / 2), sh.Window)!.Value;
                    SetCursorPos(rc.L + Px(np.X), rc.T + Px(np.Y));
                    await Wait(0.3);
                    Click();
                    for (int i = 0; i < 30 && !presses.Contains("Next"); i++) await Wait(0.1);
                    Check("clicking next reaches the playing app", presses.Contains("Next"), string.Join(",", presses));
                    Save(Capture(), Path.Combine(dir, $"{theme}-8-media-paused.png"));
                }
                // the app goes away: back to "Nothing playing"
                smtc.IsEnabled = false;
                mp.Dispose();
                for (int i = 0; i < 50 && player.HasTrack; i++) await Wait(0.1);
                Check("when the app's session ends, it shows 'Nothing playing'", !player.HasTrack);
                Keys(0x1B);
                await Wait(0.8);
            }
#endif
            // ---- step 7: the clipboard, copied to the way another app copies ----
            {
                var other = new WinClipboard(() => hwnd);   // another writer: the app only ignores its own copies
                var clips = sh.Model.Clips;
                async Task<bool> Until(Func<bool> ok) { for (int i = 0; i < 30 && !ok(); i++) await Wait(0.1); return ok(); }
                other.WriteText("Notchyyyy self-test text");
                Check("a copied text shows up first", await Until(() => clips.Items.FirstOrDefault()?.Text == "Notchyyyy self-test text"));
                other.WriteText("#E5484D");
                Check("a copied colour code becomes a colour card", await Until(() => clips.Items.FirstOrDefault()?.Color?.Hex == "#E5484D"));
                using (var surface = SkiaSharp.SKSurface.Create(new SkiaSharp.SKImageInfo(120, 80)))
                {
                    surface.Canvas.Clear(new SkiaSharp.SKColor(48, 164, 108));
                    using var snap = surface.Snapshot();
                    using var data = snap.Encode(SkiaSharp.SKEncodedImageFormat.Png, 100);
                    other.WritePng(data.ToArray());
                }
                Check("a copied image becomes an image card", await Until(() => clips.Items.FirstOrDefault()?.Kind == Clipboard.ClipKind.Image));
                int kept = clips.Items.Count;
                other.WritePrivateText("hunter2-password");
                await Wait(1.2);
                Check("a password manager's copy is never kept", clips.Items.Count == kept && !clips.Items.Any(c => c.Text.Contains("hunter2")));

                sh.Model.Tab = Tab.Clipboard;
                SetCursorPos(pill.X, pill.Y);
                await Wait(1.2);
                var cv = sh.Stage.Body.CurrentClipboard;
                Check("opens on the Clipboard tab with the cards", cv is not null && cv.Strip.Cards.Count() >= 3);
                Save(Capture(), Path.Combine(dir, $"{theme}-9-clipboard.png"));
                if (cv is not null && cv.Strip.Cards.FirstOrDefault(c => c.Item.Color is not null) is { } colour)
                {
                    // the RGB chip under the swatch
                    double cw = (Notch.ClipCard.W - 12 - 8) / 3;
                    var cp = colour.TranslatePoint(new Point(6 + cw + 4 + cw / 2, Notch.ClipCard.BodyH - 15), sh.Window)!.Value;
                    SetCursorPos(rc.L + Px(cp.X), rc.T + Px(cp.Y));
                    await Wait(0.3);
                    int count = clips.Items.Count;
                    Click();
                    await Wait(0.8);
                    Check("clicking RGB copies the colour as rgb()", WinClipboard.Read()?.Text == "rgb(229, 72, 77)", $"clipboard '{WinClipboard.Read()?.Text}'");
                    Check("copying back doesn't add a duplicate card", clips.Items.Count == count);
                    Save(Capture(), Path.Combine(dir, $"{theme}-10-clipboard-copied.png"));
                }
                Keys(0x1B);
                await Wait(0.8);
            }
            // ---- step 8: apps from the real Start menu ----
            {
                var apps = sh.Model.Apps;
                for (int i = 0; i < 150 && !apps.Scanned; i++) await Wait(0.1);
                Check("reads the Start menu's apps", apps.Scanned && apps.Installed.Count >= 5, $"{apps.Installed.Count} apps: {string.Join(", ", apps.Installed.Take(12).Select(a => a.Name))}");
                Check("pins some of Windows' own apps by default", apps.Ids.Count >= 2, string.Join(", ", apps.Ids.Select(apps.Name)));
                var catalog = new WinApps();
                var notepad = apps.Installed.FirstOrDefault(a => a.Name.Equals("Notepad", StringComparison.OrdinalIgnoreCase));
                if (notepad is not null)
                {
                    using var img = catalog.Icon(notepad.Id, 64);
                    int opaque = 0;
                    if (img is not null)
                    {
                        using var bmp = SkiaSharp.SKBitmap.FromImage(img);
                        for (int y = 0; y < bmp.Height; y += 2) for (int x = 0; x < bmp.Width; x += 2) if (bmp.GetPixel(x, y).Alpha > 128) opaque++;
                    }
                    Check("Notepad's icon comes from the shell, not blank", img is not null && opaque > 100, $"{img?.Width}x{img?.Height}, {opaque} opaque samples");
                    if (!apps.IsPinned(notepad.Id)) apps.Add(notepad.Id);
                }
                sh.Model.Tab = Tab.Apps;
                SetCursorPos(pill.X, pill.Y);
                await Wait(1.2);
                var av = sh.Stage.Body.CurrentApps;
                Check("opens on the Apps tab with the pinned apps", av is not null && av.Grid.Tiles.Any());
                for (int i = 0; i < 30 && av is not null && av.Grid.Tiles.Any(t => apps.Icon(t.Id!) is null); i++) await Wait(0.1);
                Save(Capture(), Path.Combine(dir, $"{theme}-11-apps.png"));
                if (av is not null && notepad is not null && av.Grid.TileFor(notepad.Id) is { } tile)
                {
                    var running = System.Diagnostics.Process.GetProcessesByName("Notepad").Select(p => p.Id).ToHashSet();
                    var tp = tile.TranslatePoint(new Point(tile.Bounds.Width / 2, tile.Bounds.Height / 2), sh.Window)!.Value;
                    SetCursorPos(rc.L + Px(tp.X), rc.T + Px(tp.Y));
                    await Wait(0.3);
                    Click();
                    System.Diagnostics.Process? opened = null;
                    for (int i = 0; i < 80 && opened is null; i++)
                    {
                        await Wait(0.1);
                        opened = System.Diagnostics.Process.GetProcessesByName("Notepad").FirstOrDefault(p => !running.Contains(p.Id));
                    }
                    Check("clicking Notepad opens it", opened is not null);
                    await Wait(0.6);
                    Check("and the notch closes", !sh.Model.Expanded);
                    try { opened?.Kill(); } catch { }
                }
                // the picker
                sh.Model.Tab = Tab.Apps;
                SetCursorPos(pill.X, pill.Y);
                await Wait(1.2);
                av = sh.Stage.Body.CurrentApps;
                if (av is not null)
                {
                    var ap = av.AddButton.TranslatePoint(new Point(av.AddButton.Bounds.Width / 2, 13), sh.Window)!.Value;
                    SetCursorPos(rc.L + Px(ap.X), rc.T + Px(ap.Y));
                    await Wait(0.3);
                    Click();
                    await Wait(1.0);
                    Check("Add apps opens the picker with every app", av.ShowingPicker && av.Picker.List.Visible == apps.Installed.Count, $"{av.Picker.List.Visible} rows");
                    Check("the search field has the keyboard", av.Picker.Search.IsFocused);
                    Type("note");
                    await Wait(0.5);
                    Check("typing filters the list", av.Picker.List.Visible >= 1 && av.Picker.List.Shown.All(r => r.App.Name.Contains("note", StringComparison.OrdinalIgnoreCase)), string.Join(", ", av.Picker.List.Shown.Select(r => r.App.Name)));
                    await Wait(0.5);
                    Save(Capture(), Path.Combine(dir, $"{theme}-12-apps-picker.png"));
                    av.ShowPicker(false);
                }
                Keys(0x1B);
                await Wait(0.8);
            }
            // ---- step 9: Today and the stopwatch ----
            {
                sh.Model.Tab = Tab.Today;
                SetCursorPos(pill.X, pill.Y);
                await Wait(1.2);
                var tv = sh.Stage.Body.CurrentToday;
                Check("opens on the Today tab", tv is not null);
                if (tv is not null)
                {
                    var ip = tv.Input.TranslatePoint(new Point(40, tv.Input.Bounds.Height / 2), sh.Window)!.Value;
                    SetCursorPos(rc.L + Px(ip.X), rc.T + Px(ip.Y));
                    await Wait(0.2);
                    Click();
                    await Wait(0.4);
                    Check("clicking the composer gives it the keyboard", tv.Input.IsFocused);
                    Type("Self-test call at 11:59pm");
                    Keys(0x0D);
                    await Wait(0.6);
                    var added = sh.Model.Tasks.Today.FirstOrDefault(t => t.Title == "Self-test call");
                    Check("typing a task with a time adds it, time understood", added?.Time is { Hour: 23, Minute: 59 }, $"{added?.Title} {added?.Time}");
                    Save(Capture(), Path.Combine(dir, $"{theme}-13-today.png"));
#if WINDOWS
                    // a real Windows notification, as a due reminder sends it
                    var reminders = new WinReminders();
                    Check("Windows notifications are available to Notchyyyy", reminders.Available);
                    if (added is not null && reminders.Available)
                    {
                        reminders.Show(added);
                        await Wait(1.0);
                        var history = WinReminders.History();
                        Check("a reminder reaches Windows' notification centre", history.Contains(added.Id.ToString("N")[..16]), string.Join(",", history));
                        Save(Capture(), Path.Combine(dir, $"{theme}-14-reminder.png"));
                    }
#endif
                    if (added is not null) sh.Model.Tasks.Delete(added);
                }
                // the stopwatch, by its keys
                sh.Model.Countdown.Mode = Today.ClockMode.Stopwatch;
                sh.Model.Tab = Tab.Stopwatch;
                await Wait(0.8);
                var sv = sh.Stage.Body.CurrentStopwatch;
                if (sv is not null)
                {
                    var bp = sv.RightButton.TranslatePoint(new Point(38, 18), sh.Window)!.Value;
                    SetCursorPos(rc.L + Px(bp.X), rc.T + Px(bp.Y));
                    await Wait(0.2);
                    Click();
                    await Wait(1.3);
                    Keys(0x4C);   // L
                    await Wait(0.7);
                    Keys(0x20);   // Space
                    await Wait(0.3);
                    var watch = sh.Model.Stopwatch;
                    Check("Start, L and Space run the stopwatch and take a lap", !watch.Running && watch.Laps.Count == 1 && watch.Elapsed() is > 1.6 and < 3.5, $"{watch.Elapsed():0.00} s, {watch.Laps.Count} laps");
                    Save(Capture(), Path.Combine(dir, $"{theme}-15-stopwatch.png"));
                    Keys(0x20);   // running again: the closed pill shows the time
                    Keys(0x1B);
                    await Wait(1.6);
                    Check("while it runs, the closed pill shows its time", watch.Running && sh.Model.Timing && !sh.Model.Expanded);
                    Save(Capture(), Path.Combine(dir, $"{theme}-16-pill-stopwatch.png"));
                    watch.Reset();
                }
                Keys(0x1B);
                await Wait(0.8);
            }
            // ---- step 10: the machine's own numbers ----
            {
                var sys = sh.Model.System;
                for (int i = 0; i < 40 && sys.Samples < 3; i++) await Wait(0.1);
                Check("reads CPU, memory and storage", sys.Samples >= 3 && sys.Cores.Length == Environment.ProcessorCount && sys.MemTotal > 1e9 && sys.DiskTotal > 1e9,
                    $"{sys.Samples} readings, {sys.Cores.Length} cores, CPU {sys.Cpu:P0}, memory {SystemInfo.SystemMonitor.Bytes(sys.MemUsed)} of {SystemInfo.SystemMonitor.Bytes(sys.MemTotal)}, " +
                    $"disk {SystemInfo.SystemMonitor.Bytes(sys.DiskUsed)} of {SystemInfo.SystemMonitor.Bytes(sys.DiskTotal)}, GPU {(sys.Gpu is { } g ? g.ToString("P0") : "none")} ({sys.GpuName}), chip '{sys.Chip}'");
                Log($"INFO chip '{sys.Chip}', graphics '{sys.GpuName}'");
                // busy every core for 3 s: the CPU reading must rise with it
                double calm = sys.Cpu;
                // (on threads of their own, below normal priority: busy work on the shared pool held up the reading's own
                // timer on a 4-core runner, so no new reading came — the test's fault, not the app's)
                using (var stop = new CancellationTokenSource())
                {
                    var spin = Enumerable.Range(0, Environment.ProcessorCount).Select(_ =>
                    {
                        var t = new Thread(() => { double x = 0; while (!stop.IsCancellationRequested) x += Math.Sqrt(x + 1); })
                            { IsBackground = true, Priority = ThreadPriority.BelowNormal };
                        t.Start();
                        return t;
                    }).ToList();
                    // a reading covers the last 1.5 s: wait for two after the busy work began, so the latest is all busy
                    // (one that started before it averaged to ~50 % on one run)
                    int readingsBefore = sys.Samples;
                    for (int i = 0; i < 60 && sys.Samples < readingsBefore + 2; i++) await Wait(0.1);
                    double busy = sys.Cpu;
                    Check("the CPU reading rises when the machine gets busy", busy > 0.7 && busy > calm, $"calm {calm:P0}, busy {busy:P0}, {sys.Samples - readingsBefore} readings meanwhile");
                    stop.Cancel();
                    foreach (var t in spin) t.Join();
                }
                sh.Model.Tab = Tab.System;
                SetCursorPos(pill.X, pill.Y);
                await Wait(1.5);
                Check("opens on the System tab", sh.Stage.Body.CurrentSystem is not null);
                Save(Capture(), Path.Combine(dir, $"{theme}-17-system.png"));
                Keys(0x1B);
                await Wait(0.8);
            }
            // ---- step 11: Sprout's senses, the water bubble, the setup ----
            {
                // typing: Shift tapped quickly (counted as key presses, and it types nothing anywhere)
                SetCursorPos(away.X, away.Y);
                await Wait(0.3);
                for (int i = 0; i < 10; i++) { Keys(0x10); await Wait(0.09); }
                await Wait(0.1);
                Check("quick key presses make Sprout run (typing sensed, no hook)", sh.Model.Buddy.Typing, $"senses running: {sh.Senses?.Running}");
                await Wait(1.3);
                Check("it stops once the keys stop", !sh.Model.Buddy.Typing);
#if WINDOWS
                var senses = new WinSenses();
                Check("raw keyboard input is available", senses.Available);
                double idle1 = senses.SecondsSinceInput;
                await Wait(1.6);
                double idle2 = senses.SecondsSinceInput;
                Check("idle time counts up without input", idle2 > idle1 + 1.2, $"{idle1:0.0} s → {idle2:0.0} s");
#endif
                // the water bubble
                sh.Remind();
                await Wait(1.2);
                // its size: a 420 strip under the notch at the top; on a side a portrait card along the edge (plus a
                // 10 pt flare at each end where it meets the edge)
                var (peekAlong, peekDepth) = sh.Model.PeekExtent;
                double wantAlong = peekAlong + (geo.Side ? 20 : 0);
                Check("a reminder swells the closed notch into a bubble", sh.Model.Peeking == Notch.Peek.Hydrate && !sh.Model.Expanded
                    && Math.Abs(sh.Stage.CurrentWidth - wantAlong) < 1 && Math.Abs(sh.Stage.CurrentHeight - peekDepth) < 1,
                    $"peek {sh.Model.Peeking}, {sh.Stage.CurrentWidth:0} along × {sh.Stage.CurrentHeight:0} deep, expected {wantAlong:0} × {peekDepth:0}");
                Save(Capture(), Path.Combine(dir, $"{theme}-18-water-bubble.png"));
                var dp = sh.Stage.Peek.DrankButton.TranslatePoint(new Point(sh.Stage.Peek.DrankButton.Bounds.Width / 2, 14), sh.Window)!.Value;
                SetCursorPos(rc.L + Px(dp.X), rc.T + Px(dp.Y));
                await Wait(0.3);
                Check("the bubble takes clicks (only inside itself)", (GetWindowLongPtr(hwnd, GWL_EXSTYLE).ToInt64() & WS_EX_TRANSPARENT) == 0);
                int glasses = sh.Model.Water.Count;
                Click();
                await Wait(0.5);
                Check("Drank counts a glass and Sprout cheers", sh.Model.Water.Count == glasses + 1 && sh.Model.Peeking == Notch.Peek.Cheer, $"{sh.Model.Water.Count} glasses, {sh.Model.Peeking}");
                Save(Capture(), Path.Combine(dir, $"{theme}-19-water-cheer.png"));
                await Wait(2.4);
                Check("the bubble tucks itself away, and the notch doesn't open under the pointer", sh.Model.Peeking == Notch.Peek.None && !sh.Model.Expanded);
                Check("clicks pass through again", (GetWindowLongPtr(hwnd, GWL_EXSTYLE).ToInt64() & WS_EX_TRANSPARENT) != 0);
                SetCursorPos(away.X, away.Y);
                await Wait(0.6);

                // the setup, as on a first launch: a typed name and real clicks on each button
                Notch.OnboardingView.Saved = Notch.SetupStep.Name;
                sh.Model.Tab = Tab.Home;
                sh.Model.Pinned = true;
                sh.Model.Onboarded = false;
                sh.Tracker.Expand();
                await Wait(1.4);
                var setup = sh.Stage.Body.CurrentSetup;
                Check("setup opens in the notch, without the tab bar", setup is not null && sh.Stage.PillOpacity < 0.01);
                if (setup is not null)
                {
                    var np = setup.NameBox.TranslatePoint(new Point(60, 21), sh.Window)!.Value;
                    SetCursorPos(rc.L + Px(np.X), rc.T + Px(np.Y));
                    await Wait(0.2);
                    Click();
                    await Wait(0.3);
                    Keys(0x11, 0x41);
                    Type("Sam");
                    await Wait(0.3);
                    Save(Capture(), Path.Combine(dir, $"{theme}-20-setup-name.png"));
                    Keys(0x0D);
                    await Wait(0.8);
                    Check("a typed name and Enter move on", setup.Step == Notch.SetupStep.Look && sh.Model.UserName == "Sam", $"step {setup.Step}, name '{sh.Model.UserName}'");
                    for (int i = 0; i < 3; i++)
                    {
                        setup = sh.Stage.Body.CurrentSetup!;
                        var pp = setup.Primary.TranslatePoint(new Point(setup.Primary.Bounds.Width / 2, 16), sh.Window)!.Value;
                        SetCursorPos(rc.L + Px(pp.X), rc.T + Px(pp.Y));
                        await Wait(0.25);
                        Click();
                        await Wait(0.8);
                    }
                    setup = sh.Stage.Body.CurrentSetup!;
                    Check("Continue goes through every step", setup.Step == Notch.SetupStep.Done, $"step {setup.Step}");
                    Save(Capture(), Path.Combine(dir, $"{theme}-21-setup-done.png"));
                    var sp = setup.Primary.TranslatePoint(new Point(setup.Primary.Bounds.Width / 2, 16), sh.Window)!.Value;
                    SetCursorPos(rc.L + Px(sp.X), rc.T + Px(sp.Y));
                    await Wait(0.25);
                    Click();
                    await Wait(1.2);
                    Check("Start using Notchyyyy finishes: Home and the tab bar", sh.Model.Onboarded && !sh.Model.Pinned && sh.Stage.Body.CurrentHome is not null && sh.Stage.PillOpacity > 0.99);
                }
                Keys(0x1B);
                await Wait(0.8);
            }
            // ---- the timer (Mac 1.7): set by keys, started, paused, reset; one runs out, chimes and says so ----
            {
                var t = sh.Model.Countdown;
                async Task ClickAt(Control c, Point local)
                {
                    var q = c.TranslatePoint(local, sh.Window)!.Value;
                    SetCursorPos(rc.L + Px(q.X), rc.T + Px(q.Y));
                    await Wait(0.25);
                    Click();
                    await Wait(0.35);
                }
                SetCursorPos(away.X, away.Y);
                await Wait(0.4);
                // the closed pill's depth: 28 at the top on Windows (the open header stays 32), 30 on a side
                Check($"the closed pill is {sh.Model.ClosedHeight:0} pt deep", Math.Abs(sh.Stage.CurrentHeight - sh.Model.ClosedHeight) < 0.6, $"{sh.Stage.CurrentHeight:0.0}");
                t.Reset();
                t.Duration = 120;
                sh.Model.Countdown.Mode = Today.ClockMode.Stopwatch;
                sh.Model.Tab = Tab.Stopwatch;
                // pinned open while the pointer travels (opened with the pointer away, it closed again before the
                // first click: seen on the runner)
                sh.Model.Pinned = true;
                sh.Tracker.Expand();
                await Wait(1.0);
                var clockTab = sh.Stage.Body.CurrentClock;
                if (clockTab is null) Check("the Stopwatch tab has the Stopwatch | Timer switch", false);
                else
                {
                    await ClickAt(clockTab.Switch, clockTab.Switch.OptionCentre(1));
                    await Wait(0.6);
                    Check("clicking Timer shows the timer", t.Mode == Today.ClockMode.Timer && clockTab.Current is TimerView, $"{t.Mode}, expanded {sh.Model.Expanded}");
                    // …and it's what's on screen: the stopwatch faded out, the timer in (it stayed hidden: seen on Windows)
                    Check("…and the cross-fade has played", clockTab.Timer.Opacity > 0.99 && (clockTab.Stopwatch.Parent is null || clockTab.Stopwatch.Opacity < 0.01),
                        $"timer {clockTab.Timer.Opacity:0.00}, stopwatch {clockTab.Stopwatch.Opacity:0.00} {(clockTab.Stopwatch.Parent is null ? "(gone)" : "")}");
                    if (clockTab.Current is not TimerView) t.Mode = Today.ClockMode.Timer;   // carry on with the rest
                    await Wait(0.6);
                    var tv = clockTab.Timer;
                    Save(Capture(), Path.Combine(dir, $"{theme}-22-timer-idle.png"));
                    Keys(0x26);   // ↑
                    await Wait(0.4);
                    Check("↑ adds a minute while setting", t.Duration == 180, $"{t.Duration}");
                    await ClickAt(tv.Seconds, tv.Seconds.UpRect.Center);
                    Check("the chevron over the seconds adds 5 s", t.Duration == 185, $"{t.Duration}");
                    Keys(0x20);   // Space
                    await Wait(1.3);
                    Check("Space starts it", t.State == Today.TimerState.Running && t.Remaining() < 184.5, $"{t.State}, {t.Remaining():0.0} s left");
                    Save(Capture(), Path.Combine(dir, $"{theme}-23-timer-running.png"));
                    Keys(0x20);
                    await Wait(0.4);
                    Check("Space pauses it", t.State == Today.TimerState.Paused);
                    Keys(0x52);   // R
                    await Wait(0.5);
                    Check("R resets it", t.State == Today.TimerState.Idle);
                    // typing a label: Space and R are the text's, not the timer's
                    await ClickAt(tv.LabelBox, new Point(40, 15));
                    Check("clicking the label field gives it the keyboard", tv.LabelBox.IsFocused,
                        $"focused: {TopLevel.GetTopLevel(sh.Window)?.FocusManager?.GetFocusedElement()?.GetType().Name ?? "nothing"}");
                    Type("Tea");
                    Keys(0x20); Keys(0x52);   // the real Space and R keys, not typed characters
                    await Wait(0.4);
                    Check("typing a label keeps Space and R for the text", t.Label == "Tea r" && t.State == Today.TimerState.Idle, $"'{t.Label}', {t.State}");
                    Keys(0x0D);   // Enter: done with the label
                    await Wait(0.3);
                    // a short one runs out while the notch is open: it chimes; the bubble waits until it closes
                    int chimes = Chime.Played;
                    t.QuickStart(2);
                    await Wait(2.8);
                    Check("a timer that runs out is finished, and chimes", t.State == Today.TimerState.Finished && Chime.Played > chimes, $"{t.State}, {Chime.Played - chimes} chimes");
                    Check("…with no bubble while the notch is open", sh.Model.Peeking == Notch.Peek.None);
                    Save(Capture(), Path.Combine(dir, $"{theme}-24-timer-done.png"));
                    sh.Model.Pinned = false;
                    Keys(0x1B);
                    await Wait(1.4);
                    Check("closing it shows the Time's up bubble", sh.Model.Peeking == Notch.Peek.TimerDone && !sh.Model.Expanded && sh.Stage.Peek.Title == "Time's up",
                        $"{sh.Model.Peeking}, '{sh.Stage.Peek.Title}' / '{sh.Stage.Peek.Detail}'");
                    Save(Capture(), Path.Combine(dir, $"{theme}-25-timer-bubble.png"));
                    var done = sh.Stage.Peek.TimerDoneButton;
                    await ClickAt(done, new Point(done.Bounds.Width / 2, 14));
                    await Wait(0.6);
                    Check("Done in the bubble clears it", t.State == Today.TimerState.Idle && sh.Model.Peeking == Notch.Peek.None, $"{t.State}, {sh.Model.Peeking}");
                    SetCursorPos(away.X, away.Y);
                    await Wait(0.8);
                    // running with the notch closed: Sprout on the left, the countdown on the right
                    t.Label = "";
                    t.QuickStart(65);
                    await Wait(1.6);
                    Check("the closed pill shows the countdown", sh.Model.CountingDown && sh.Model.ShowsBuddy && Math.Abs(sh.Stage.CurrentWidth - sh.Model.ClosedSize.Width) < 1,
                        $"width {sh.Stage.CurrentWidth:0} of {sh.Model.ClosedSize.Width:0}");
                    Save(Capture(), Path.Combine(dir, $"{theme}-26-pill-timer.png"));
                    t.Reset();
                    t.Mode = Today.ClockMode.Stopwatch;
                    await Wait(0.6);
                }
                sh.Model.Pinned = false;
            }
            // ---- Sprout (the Mac's 1.7.1): petting, the battery, Zz ----
            {
                SetCursorPos(away.X, away.Y);
                await Wait(0.6);
                var bat = sh.Model.Battery;
                bat.Poll();
                Log($"INFO battery: {(bat.Level is { } lv ? $"{lv:P0}, {(bat.OnPower ? "on power" : "on battery")}" : "none (no battery on this machine)")}");
                Check("the battery reads without trouble (none here: Sprout stays calm)", !bat.Low && !bat.JustPlugged(sh.Clock.Now),
                    $"level {bat.Level?.ToString("P0") ?? "none"}, power {bat.OnPower}");

                // petting: the real pointer rubbing back and forth over Home's Sprout
                sh.Model.Tab = Tab.Home;
                sh.Model.Pinned = true;
                sh.Tracker.Expand();
                await Wait(1.2);
                var home = sh.Stage.Body.CurrentHome;
                if (home is null) Check("Home is showing for petting", false);
                else
                {
                    var big = home.Sprout;
                    var sc = big.TranslatePoint(new Point(big.BoxSize / 2, big.BoxSize * 0.45), sh.Window)!.Value;
                    for (int i = 0; i < 48; i++)
                    {
                        SetCursorPos(rc.L + Px(sc.X + Math.Sin(i * 0.45) * 40), rc.T + Px(sc.Y));
                        await Wait(0.035);
                    }
                    Check("rubbing the pointer over Sprout pets it", big.CurrentMood(sh.Clock.Now) == Sprout.SproutMood.Petted, $"{big.CurrentMood(sh.Clock.Now)}");
                    await Wait(0.3);
                    Save(Capture(), Path.Combine(dir, $"{theme}-27-sprout-petted.png"));
                    Check("…and Sprout shows it", big.Showing == Sprout.SproutMood.Petted, $"{big.Showing}");
                }
                sh.Model.Pinned = false;
                Keys(0x1B);
                SetCursorPos(away.X, away.Y);
                await Wait(1.0);

                // Zz while Sprout sleeps in the closed pill (stepping away)
                var bar = sh.Stage.GetVisualDescendants().OfType<CollapsedBar>().First();
                sh.Senses?.Stop();          // the real senses would set "away" back from the real idle time
                var realHour = sh.Model.Buddy.Hour;
                sh.Model.Buddy.Hour = () => 14;   // the afternoon: at night Sprout sleeps anyway (a run at 05:00 UTC failed)
                sh.Model.Buddy.Away = true;
                await Wait(1.6);
                Check("away, Sprout sleeps and a Zz shows at the pill's end", bar.Asleep(sh.Clock.Now) && bar.ZzShown > 0.9 && sh.Stage.Buddy.Showing == Sprout.SproutMood.Sleepy,
                    $"asleep {bar.Asleep(sh.Clock.Now)}, Zz {bar.ZzShown:0.00}, Sprout {sh.Stage.Buddy.Showing}");
                Save(Capture(), Path.Combine(dir, $"{theme}-28-pill-zz.png"));
                sh.Model.Buddy.Away = false;
                await Wait(1.0);
                Check("back, the Zz fades away", !bar.Asleep(sh.Clock.Now) && bar.ZzAmount(sh.Clock.Now) < 0.01);
                sh.Model.Buddy.Hour = realHour;
                if (Prefs.Shared.Buddy) sh.Senses?.Start();

                // the battery moods, as a laptop would report them (a pretend source: the app reads it every 2 s)
                var realSource = bat.Source;
                var laptop = new Sprout.FixedBattery { Level = 0.12, OnPower = false };
                bat.Source = laptop;
                bat.Poll();
                await Wait(1.0);
                Check("low battery: Sprout is tired", sh.Stage.Buddy.Showing == Sprout.SproutMood.Tired, $"{sh.Stage.Buddy.Showing}");
                Save(Capture(), Path.Combine(dir, $"{theme}-29-pill-tired.png"));
                laptop.Level = 0.13; laptop.OnPower = true;
                bat.Poll();
                await Wait(0.8);
                Check("plugged in: a moment of charging", sh.Stage.Buddy.Showing == Sprout.SproutMood.Charging, $"{sh.Stage.Buddy.Showing}");
                Save(Capture(), Path.Combine(dir, $"{theme}-30-pill-charging.png"));
                bat.Source = realSource;
                bat.Poll();          // back to the machine's own reading
                await Wait(0.4);
            }
            // ---- the cat (the Mac's 1.8): chosen with a real click in Settings › Extras, then in the pill and on Home ----
            {
                SetCursorPos(away.X, away.Y);
                await Wait(2.0);                       // the charging moment above runs out
                Notch.SettingsView.LastPage = SettingsPage.Extras;
                sh.Model.Tab = Tab.Settings;
                sh.Model.Pinned = true;
                sh.Tracker.Expand();
                await Wait(1.2);
                var picker = sh.Stage.Body.CurrentSettings?.CharacterPickerShown;
                if (picker is null) Check("Settings › Extras shows the Character picker", false);
                else
                {
                    Check("the picker has no names and no tooltip", ToolTip.GetTip(picker) is null);
                    var q = picker.TranslatePoint(picker.OptionCentre(1), sh.Window)!.Value;
                    SetCursorPos(rc.L + Px(q.X), rc.T + Px(q.Y));
                    await Wait(0.25);
                    Click();
                    await Wait(0.6);
                    Check("clicking the cat chooses it", Prefs.Shared.Character == Character.Cat, $"{Prefs.Shared.Character}");
                    var texts = sh.Stage.Body.CurrentSettings!.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text).ToList();
                    Check("…and the row below says \"Cat in the notch\"", texts.Contains("Cat in the notch"));
                    Save(Capture(), Path.Combine(dir, $"{theme}-31-picker-cat.png"));
                    sh.Model.Tab = Tab.Home;
                    await Wait(1.0);
                    Save(Capture(), Path.Combine(dir, $"{theme}-32-home-cat.png"));
                    sh.Model.Pinned = false;
                    Keys(0x1B);
                    SetCursorPos(away.X, away.Y);
                    await Wait(1.2);
                    Check("the cat lives in the closed pill", sh.Stage.Buddy.Showing is Sprout.SproutMood.Idle or Sprout.SproutMood.Sleepy && Prefs.Shared.Character == Character.Cat,
                        $"{sh.Stage.Buddy.Showing}");
                    Save(Capture(), Path.Combine(dir, $"{theme}-33-pill-cat.png"));
                    // and back to Sprout, with a real click on the circle
                    sh.Model.Tab = Tab.Settings;
                    sh.Model.Pinned = true;
                    sh.Tracker.Expand();
                    await Wait(1.2);
                    picker = sh.Stage.Body.CurrentSettings?.CharacterPickerShown;
                    if (picker is not null)
                    {
                        // the cloud first: chosen, then seen in the closed pill
                        q = picker.TranslatePoint(picker.OptionCentre(2), sh.Window)!.Value;
                        SetCursorPos(rc.L + Px(q.X), rc.T + Px(q.Y));
                        await Wait(0.25);
                        Click();
                        await Wait(0.5);
                        Check("clicking the cloud chooses it", Prefs.Shared.Character == Character.Cloud, $"{Prefs.Shared.Character}");
                        Save(Capture(), Path.Combine(dir, $"{theme}-34-picker-cloud.png"));
                        sh.Model.Pinned = false;
                        Keys(0x1B);
                        SetCursorPos(away.X, away.Y);
                        await Wait(1.2);
                        Save(Capture(), Path.Combine(dir, $"{theme}-35-pill-cloud.png"));
                        // then the ghost
                        sh.Model.Pinned = true;
                        sh.Tracker.Expand();
                        await Wait(1.2);
                        picker = sh.Stage.Body.CurrentSettings?.CharacterPickerShown ?? picker;
                        q = picker.TranslatePoint(picker.OptionCentre(3), sh.Window)!.Value;
                        SetCursorPos(rc.L + Px(q.X), rc.T + Px(q.Y));
                        await Wait(0.25);
                        Click();
                        await Wait(0.5);
                        Check("clicking the ghost chooses it", Prefs.Shared.Character == Character.Ghost, $"{Prefs.Shared.Character}");
                        Save(Capture(), Path.Combine(dir, $"{theme}-36-picker-ghost.png"));
                        sh.Model.Pinned = false;
                        Keys(0x1B);
                        SetCursorPos(away.X, away.Y);
                        await Wait(1.2);
                        Save(Capture(), Path.Combine(dir, $"{theme}-37-pill-ghost.png"));
                        sh.Model.Pinned = true;
                        sh.Tracker.Expand();
                        await Wait(1.2);
                        picker = sh.Stage.Body.CurrentSettings?.CharacterPickerShown ?? picker;
                        q = picker.TranslatePoint(picker.OptionCentre(0), sh.Window)!.Value;
                        SetCursorPos(rc.L + Px(q.X), rc.T + Px(q.Y));
                        await Wait(0.25);
                        Click();
                        await Wait(0.5);
                    }
                    Check("clicking the circle brings Sprout back", Prefs.Shared.Character == Character.Sprout);
                }
                sh.Model.Pinned = false;
                Notch.SettingsView.LastPage = SettingsPage.Appearance;
                Keys(0x1B);
                await Wait(0.8);
            }
            SetCursorPos(away.X, away.Y);
        }
        catch (Exception e) { Log("FAIL exception: " + e); }
        finally
        {
            bool ok = lines.Count > 0 && !lines.Any(l => l.StartsWith("FAIL"));
            Log(ok ? "ALL PASS" : "SOME FAILED");
            await Task.Delay(300);
            Environment.Exit(ok ? 0 : 1);
        }
    }
}
