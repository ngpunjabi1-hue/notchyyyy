# Notchyyyy for Windows: build plan

Stack: C# / .NET 8 + Avalonia 12.1.6 (Skia). The Mac app in `../NotchShelf` is the spec and is never edited.
Windows-only services sit behind interfaces with Mac or stand-in versions, so every screen runs and is checked on the Mac.

Each step ends with: build, run, screenshots in dark and light, automated checks where possible, and your OK before the next step.

## Release 1

| # | Step | How it is verified |
|---|------|--------------------|
| 1 ✅ | **Scaffold + closed pill + hover open/close motion.** Transparent always-on-top overlay at top centre, the notch shape, the paired open/close springs, the content fade, hover tracking (open after the hover delay, close 0.35 s after leaving, no bounce-back). No shadow. | Spring maths unit-tested against the SwiftUI formulas; frame-by-frame renders at 60 fps measured from the pixels; a real-time recording on this Mac split into frames; screenshots in both themes. |
| 2 ✅ | **GitHub Actions on Windows.** Build, tests, and a runner that launches the app, hovers it open and takes screenshots. Click-through and always-on-top checked on real Windows. | Green run, screenshots from the runner. |
| 3 ✅ | **Glass tab bar + close button**, tab switching with a cross-fade, Esc and Ctrl+1…9. | Screenshots, UI self-test clicks every tab. |
| 4 ✅ | **Sprout** (the painter, poses and morphing, gaze, states) in the closed pill and on Home; **Home** (one-line greeting, icon quick actions). | Frame strips of every mood and each transition. |
| 5 ✅ | **Settings** (Appearance, Behaviour, Extras, Tabs, About), prefs saved to `%APPDATA%`, page anchored at the top and kept across theme rebuilds. | Every page in both themes; settings survive a restart. |
| 6 ✅ | **Media**: SMTC on Windows, a demo source on the Mac; music bars in the closed pill. | `--demo` on the Mac; real SMTC on the runner and your laptop. |
| 7 ✅ | **Clipboard** (text, images, colours with HEX/RGB/HSL, SVG, kept on disk). | Sample data screenshots; persistence test. |
| 8 ✅ | **Apps** (Start-menu apps, favourites, picker, edit mode). | Screenshots; Start-menu scan on the runner. |
| 9 ✅ | **Today** (tasks, times, reminders) and **Stopwatch** (laps, keys, time in the closed pill). | UI self-test; screenshots. |
| 10 ✅ | **System** (CPU, GPU, RAM, disk via performance counters). | Runner reading real counters; stand-in values on the Mac. |
| 11 ✅ | **Onboarding** (five steps), **hydration reminders + peek bubble**, idle time and typing pace (counts only, never which keys). | Onboarding self-test; `--peek`, `--fake-typing`, `--fake-away`. |
| 12 ✅ | **Installer + auto-updates**: Velopack releases, one-line PowerShell installer (`irm … | iex`), data kept across updates. | Install, update and uninstall on the runner; final check on your laptop. Nothing is published until you say so, and I'll ask which repo first. |

## Release 2
Voice notes (on-device Whisper, English and Hinglish), the Agent tab (Claude, Codex, Gemini CLIs), the games Hop and Drop (original designs), screenshot and screen recording.

## Debug flags (same idea as the Mac app)
`--preview` (a framed stand-in for a Windows desktop, for this Mac), `--open <tab>`, `--light`, `--sample`, `--anim-test`, `--frames <dir>`; more added per step.

## Changes from the Mac app (deliberate)
- **No shadow** under the open notch (your call: notch apps don't need one). Tests fail on any pixel outside the shape.
- **Light theme fill** has its own quick ease (0.24 s open, 0.20 s close) instead of riding the width spring, so the
  closed pill is black again ~0.2 s after closing instead of lingering grey.
- **Clean content hand-off**: the closed pill's art and bars leave in 0.10 s on open and come back only after the body
  has left (0.12 s) on close, so the two layouts never overlap (the Mac cross-fades them for ~0.1 s).
- **Launch warm-up**: the open body is drawn invisibly for 3 frames at launch so the first open doesn't drop frames.
- **Grayscale text smoothing** on Windows (as on the Mac): ClearType's red/blue fringes showed on the runner.
- **Icons**: Notchyyyy's own vector set (SF Symbols can't ship on Windows), drawn without pushed transforms
  (Avalonia's off-screen renderer mis-composed them at 2x, dropping icons).
- **Glass without blur**: the tab bar is opaque with a hairline edge and a top highlight. A transparent overlay
  window can't blur the desktop behind part of itself, and a 90 % tint let text behind it show through (seen on Windows).
- **Keyboard returns** to the app you were in when the notch closes (Windows needs this explicitly).
- **Sprout without per-frame blurs**: the glow is an exactly computed blurred-disc gradient; shadow, highlight and blush
  are blurred once. Matches the live-blur original within 7/255 per pixel (tested).
- **Sprout is animated by the render thread** (a composition visual): steady 60 fps on the Mac (worst frame 18.7 ms);
  UI-thread redraws were uneven (16–25 ms). The little Sprout runs at 60 fps like the Mac's (30 was uneven on Windows).
- **Home's third row is Clipboard** (the Mac's Agent row returns with the Agent tab in release 2).
- **Screenshot / Record** press Windows' own Snipping Tool shortcuts (Win+Shift+S / Win+Shift+R) after the notch closes.
- **Tab switches cross-fade without blur** (the Mac's blurFade blurs too). At 125 % scaling and up, Avalonia's
  BlurEffect softens text by the same amount at any radius from 0.05 to 0.5 pt (measured), so a view could never
  sharpen smoothly: it snapped from soft to crisp in one frame. `--blur-swap` brings the blur back for comparison;
  a test proves the pop check catches that snap.
- **Media on Windows** reads the system's media sessions (SMTC: Spotify, Media Player, browsers…). Shuffle and repeat
  show only when the playing app supports them; with nothing playing the button opens Media Player. No app icon in
  the "Playing from" chip (the Mac shows one).
- **Clipboard on Windows** watches the clipboard's sequence number (twice a second, like the Mac's pasteboard check)
  and never keeps copies marked private (password managers; the same marks Windows' own clipboard history honours).
  Not yet: dragging a card out into another app (the Mac allows it) — a follow-up.
- **Apps on Windows** come from the Start menu's Apps folder (desktop programs and Store apps alike), open through
  shell:AppsFolder, and show the shell's own icons. Default pins are Windows' counterparts of the Mac's (File
  Explorer, Edge, Media Player, Notepad, Terminal, Settings — whichever exist). Pins are kept in
  %APPDATA%\Notchyyyy\apps.json. Not yet: dropping a shortcut onto the shelf, and the right-click menu — follow-ups.
- **Today on Windows**: reminders are Windows notifications. Notchyyyy registers its own notification identity in the
  user's registry (as unpackaged apps do), so they work before the installer exists. Times in a task's title are
  found by Notchyyyy's own reader ("5pm", "5:30 pm", "17:00", "at 5", "noon"; the Mac uses its date detector); the
  time field is a compact HH:mm field (click the hours or minutes, then arrows, the wheel or digits).
- **System on Windows** reads what Task Manager reads, without administrator rights: CPU per core from the kernel's
  processor times, GPU from the "GPU Engine" counters (3D engines, the busiest graphics chip), memory in use, and the
  system drive. A machine without GPU counters says so instead of showing 0 %.
- **Sprout's senses on Windows**: Windows has no "seconds since the last key" counter, so key presses are counted from
  raw keyboard input sent to a small message-only window of Notchyyyy's own (no keyboard hook, no permission; only a
  count is kept, never which key), and idle time comes from GetLastInputInfo. Same rules as the Mac: four keys in a
  second is typing, a minute without input is away.
- **The setup's last tip** is "Ctrl+1…9 switch tabs, Esc closes" (the Mac's voice-note shortcut arrives with voice
  notes in release 2).
- **Installing and updating (Velopack, in place of the Mac's Sparkle)**: per-user, no administrator rights, into
  %LocalAppData%\Notchyyyy; a Start-menu shortcut (no desktop icon) and an entry in Settings › Apps. Windows 10 1809
  (build 17763) or later, 64-bit.
- **Windows releases never become the repo's "Latest"**: `/releases/latest` is the Mac app's (its Sparkle appcast,
  install.sh and Notchyyyy.zip), so every Windows release is made with `gh release create … --latest=false`: a
  versioned tag `win-vX.Y.Z`, and the moving tag `win-latest`, which always holds the newest Windows release's
  assets — `Notchyyyy-Windows-Setup.exe`, `install.ps1`, and Velopack's feed (`releases.win.json` and the
  `Notchyyyy-X.Y.Z-full.nupkg` / delta packages). The one-line install is
  `irm https://github.com/<repo>/releases/download/win-latest/install.ps1 | iex`; the update feed baked in when a
  release is built is `-p:NotchUpdateFeed=https://github.com/<repo>/releases/download/win-latest` (read as a plain
  web folder, so the app never asks GitHub which release is newest). Until a release it's empty and the app never
  looks. Updates follow the Mac's rhythm (launch, hourly, stepping away; install after 15 s idle; "Updated to …"
  bubble). Unsigned: nothing is code-signed yet, so a browser download of Setup.exe would show SmartScreen's
  warning; the PowerShell line doesn't (it doesn't mark the download as from the internet).
- **Timer (the Mac's 1.7)**: the Stopwatch tab has a "Stopwatch | Timer" switch (remembered). Set the time with the
  chevrons or ↑ ↓, or a quick start (1 min … 1 h), with an optional label; a ring empties as the time passes, with
  Pause / Resume, Cancel and +1 / +5 min (Space and R as on the Mac; while the label field has the keyboard they're
  its). While it runs, the closed pill keeps Sprout on the left and counts down on the right (accent in the last 10 s,
  dimmed when paused; it comes before the stopwatch and the music bars). When it runs out: Windows' calendar-reminder
  chime up to three times 1.5 s apart (no haptics on Windows laptops) and the "Time's up" bubble (+1 min, Done; 150 s).
  It survives a relaunch or an update (%APPDATA%\Notchyyyy\timer.json); one that ran out while Notchyyyy was closed,
  within ten minutes, comes back finished and says so. Rolling figures are drawn as outlines: text snaps to whole
  pixels, which made the slow end of each roll move in one-pixel steps (measured frame by frame).
- **More life for Sprout (the Mac's 1.7.1)**: rub the pointer back and forth over Home's Sprout to pet it (blissed
  eyes, a blush, a squishy wiggle, hearts floating up). The battery, read with GetSystemPowerStatus every 2 s (a
  slower check could miss most of the five seconds after plugging in; desktops have none and nothing changes):
  unplugged at 20 % or less Sprout goes pale and droopy with a bead of sweat; just plugged in, a flickering bolt. While
  the closed pill's Sprout sleeps (away, or at night) a soft "Zz" breathes on the right, the slot's last choice.
  Hearts are filled as one shape (drawn as three, the fading ones showed darker overlaps); the Zz are outlines so
  their slow breathing doesn't step a pixel at a time. `--fake-battery 0.12` and `--fake-plug` as on the Mac.
- **The cat (the Mac's 1.8)**: Settings › Extras › Character, an icon-only picker (a circle for Sprout, the cat's head;
  no names, no tooltip). The cat is Sprout's body with ears in its outline (perking up or flattening with the mood,
  the left one flicking now and then), pink inner ears, a tail (sways, wags, curls when asleep, lies flat when tired,
  streams back when running) and whiskers (amber on the light theme). Its glow is the circle's, worked out once, plus
  a live blur of just the ear tips: blurring is linear, so together they're the blur of the whole outline (checked
  against a live blur of it, as the Mac draws it). Setup stays Sprout; "Cat in the notch", "Goal reached. The cat is
  thriving" and "Poke the cat, or pet it" follow the choice. `--character cat`, `--accent orange` for renders.
- **The cloud (the Mac's 1.8)**: the third character, from the Mac's CloudParts: a flat-bottomed base with three
  breathing puffs on top (swelling when lively, sinking when worn out, wobbling when dizzy, bouncing to music,
  streaming back when running). It floats a little off the floor, leans half as much as a ball would, wears an oval
  headphone band, and has a wider shadow. Its whole outline breathes, so its glow is blurred live at a third of the
  resolution (checked against a full-resolution live blur); its shadow has its own sprite (stretching Sprout's 50-wide
  one stretched its blur too). The picker's third icon is the cloud, fitted 1.2× larger as on the Mac.
- **The ghost (the Mac's 1.8)**: the fourth character, from the Mac's GhostParts (approved by the user): a dome over
  straight sides and a hem of three EQUAL scallops meeting in points; only a gentle sideways sway moves them (never
  their size or depth; checked in every mood at many moments). It floats higher than the cloud and never lands; its
  little arms rise with lively moods, wave when it cheers and hang when it's tired; a taller headphone band. Its glow
  is blurred live like the cloud's. All four characters can be chosen. A saved character this version doesn't know
  reads as Sprout without spoiling the rest of the settings.
- **The notch's bubble layer took clicks while no bubble showed**: its hidden buttons sat over the open notch's top
  middle until a first bubble had come and gone. It takes none now unless a bubble shows (found by the wider picker).
- **The closed pill is 28 pt tall on Windows** (32 before; the open header stays 32), so it covers less of the
  browser tabs and title bars under it. The hover area is unchanged, so it's no harder to open.
- **…and narrower**: its empty middle is 120 pt, not the Mac's 180 (which covers the camera notch Windows laptops
  don't have): 224 pt with Sprout, 256 with a timer or the stopwatch. The hover area keeps the same 56 pt either side.
- **The notch lives on a side of the screen on Windows** (right by default, or left: Settings › Behaviour › Notch
  position; the top isn't offered, since tabs and title bars live there). Closed, it's a slim pill 30 pt deep running
  224 pt down the edge, halfway down the work area: Sprout at its top, the music bars, timer, stopwatch or Zz at its
  bottom. Hovering slides the full notch out of the edge: the same 700×300 panel, upright, with the tab bar under it.
  One frame does it all (`Notch/NotchGeometry.cs`): the shape, its springs and the hover zones work along the edge
  and in from it, and a single matrix puts that on the screen for the edge in use. Changing edge closes the notch
  first, then moves it. On a side the bubble is a portrait card growing out of the pill along the edge (176 pt
  deep; 236 long when it asks something, 172 for a note): Sprout at its top with the ring, bell or tick in the
  corner, the words centred under it (two lines at most), the buttons stacked full width, the main one first.
  Tests: `SideEdgeTests` (geometry, pixels, frame-by-frame opening, hover, clicks, the bubble);
  the CI self-test runs on the real desktop with the right edge (dark runs) and the left (light runs).
- **Raw Skia drawing applies the current opacity itself** (Sprout, the record, the colour field): without it the big
  Sprout stayed fully opaque while Home cross-faded away (an old bug from step 4, found frame by frame in step 6).

## Where the code lives
`ngpunjabi1-hue/notchyyyy` (public), folder `windows/`, branch `windows-port` (`main` untouched).
CI: `.github/workflows/windows.yml` runs on every push to `windows-port` that touches `windows/`.
Releases: pushing a tag `win-vX.Y.Z` runs `.github/workflows/windows-release.yml`, which builds, installs once to check,
then publishes `win-vX.Y.Z` and moves `win-latest` (both `--latest=false`). **1.0.0 released 2026-11-29; 1.1.0 (the Timer, Sprout's petting, battery moods and Zz, the 28 pt closed pill) 2026-11-30; 1.2.0 (the cat, the cloud and the ghost) 2026-11-30; 1.2.1 (Check for Updates says what really happened; an update log) 2026-11-30; 1.2.2 (a narrower closed pill) 2026-12-01.**

## Display scaling
Verified on the Windows runner at 100 % (1024×768) and, switched live by `ci/display.ps1`, at 125 % and 150 % (1920×1080):
the full self-test passes at each (window size and centring, real-cursor hover and hot zone, clicks, keys, focus return).

## Smoothness on Windows
`--perf DIR` runs a scripted session and times every frame (src/Notchyyyy/PerfProbe.cs). The CI runner has no graphics
chip (it renders with Direct3D's software rasteriser, WARP), so its numbers are a floor, not the real experience.
Each CI run uploads **Notchyyyy-windows-test-build** (self-contained) with `measure-smoothness.cmd` for a real laptop.
