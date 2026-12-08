# Miniplayer for Windows

Windows port of the macOS app in `../miniplayer` (github.com/gosuthecreator/miniplayer).
That folder is the reference: match its behavior, look, menu wording and README tone.
Don't edit it from here.

- Stack: C# / .NET 10 / WPF, `net10.0-windows10.0.19041.0`. Spotify is read and controlled
  through SMTC (`Windows.Media.Control`), never by launching Spotify on its own.
- Build: `./build.ps1` (run), `./build.ps1 build`, `./build.ps1 publish`.
- Progress and open questions live in `PORTING.md`. Update its Status column when a piece is done.
- Colors and sizes live in `src/Miniplayer/Theme.xaml`, copied from the Mac `Theme.swift`.
