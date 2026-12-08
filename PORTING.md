# Porting Miniplayer from macOS to Windows

The Mac version lives in `../miniplayer` (clone of github.com/gosuthecreator/miniplayer).
It is the reference for behavior, look and copy. This file maps each Mac piece to its
Windows counterpart and tracks what is done.

Stack: **C# / .NET 10 / WPF**, target `net10.0-windows10.0.19041.0` (Windows 10 2004 and later).
That target gives direct access to the WinRT APIs we need. The one package is NAudio.Wasapi, for volume.

## Mapping

| Mac (Swift) | What it does | Windows (C#) | Status |
|---|---|---|---|
| `SpotifyController.swift` — AppleScript + `PlaybackStateChanged` notification + 2 s poll | Reads song, state, position, shuffle, repeat; sends commands | `SpotifyController.cs` — `GlobalSystemMediaTransportControlsSessionManager` (SMTC), session whose AUMID contains "Spotify". Event driven, no polling. | Done (basic) |
| Artwork from `artwork url` over HTTP | Cover | SMTC `Thumbnail` stream (no network needed) | Done |
| `set sound volume` | Volume (scroll, speaker button, volume bar) | `SpotifyVolume.cs`: Spotify's level in the Windows volume mixer (WASAPI via NAudio.Wasapi), across all active outputs. This is the mixer level, not Spotify's in-app slider, which is unreachable from outside. Spotify only gets a mixer entry once it has played sound; until then the bar stays put | Done (not yet tested while Spotify plays) |
| `spotify url of t` → Copy Song Link | Shareable link | SMTC gives no track id or URI. Options: Spotify Web API (needs login — goes against "no account"), or drop the item on Windows | Open question |
| Permission prompt (`-1743`, `notAuthorized`) | Automation access | Not needed on Windows; state removed | n/a |
| `Panel.swift` — non-activating `NSPanel` | Never steals focus | `PanelWindow` with `WS_EX_NOACTIVATE` + `WS_EX_TOOLWINDOW` | Done |
| Placement `.floating` / `.desktop` | Above windows / on the desktop | `Topmost`, or pinned to `HWND_BOTTOM` in `WM_WINDOWPOSCHANGING` | Done (verify on Win+D / Show desktop) |
| `BehindWindowBlur` (`NSVisualEffectView`) | Frosted background | Win11 Acrylic via `DwmSetWindowAttribute(DWMWA_SYSTEMBACKDROP_TYPE)`. Clashes with `AllowsTransparency`; needs a different window setup | TODO |
| Ambient tint from 6×6 cover | Panel follows the song | Downscale `Artwork` to 6×6, stretch with blur, 32 % opacity | TODO |
| `PlayerView.swift` small layout | Cover left, info right; progress turns into a volume bar for 3 s | `PanelWindow.xaml` (`CompactLayout`), bars in `SliderBar.cs` | Done |
| `PlayerView.swift` large layout | Cover on top, shuffle/repeat, volume bar, times | `PanelWindow.xaml` (`LargeLayout`) | Done |
| Menu bar item (`NSStatusItem`) | Menu, show/hide | Tray icon (`NotifyIcon`) + same menu as right-click | Done (placeholder icon) |
| `Settings.swift` (`UserDefaults`) | Preferences | `Settings.cs`, JSON in `%APPDATA%\Miniplayer\settings.json` | Done |
| `SMAppService` Open at Login | Autostart | `HKCU\Software\Microsoft\Windows\CurrentVersion\Run` | Done |
| `UpdateChecker.swift` | Daily GitHub release check | `HttpClient` against `api.github.com/repos/<owner>/<repo>/releases/latest` | TODO |
| `Motion.reduce` | Reduced motion | `SystemParameters.ClientAreaAnimation` | TODO (no animations yet) |
| `Typeface.title` (system serif) | Song title | Georgia (bundle a font later if wanted) | Done |
| SF Symbols | Icons | Segoe Fluent Icons (Win11) / Segoe MDL2 Assets (Win10) | Done |
| `AppIcon.icns`, `make-icon.swift` | App icon | `.ico` from `docs/icon.png` | TODO |
| `build.sh`, `release.sh` (.app, .dmg) | Build and release | `build.ps1` → `dotnet publish` single-file exe; installer (Inno Setup or MSIX) later | Build done, release TODO |

## Things to check on a real machine

- Spotify desktop (`Spotify.exe`) and the Microsoft Store version both show up as SMTC sessions.
- Spotify sometimes updates the SMTC timeline only every few seconds; the panel extrapolates
  from `LastUpdatedTime`. Check that the progress bar doesn't jump.
- Desktop placement survives Win+D ("Show desktop"). If it doesn't, the fallback is parenting
  the window to the desktop's `WorkerW` window.
- Context menus on a `WS_EX_NOACTIVATE` window close properly when you click elsewhere.
