<p align="center"><img src="docs/icon.png" width="128" alt="Miniplayer icon"></p>

# Miniplayer for Windows

A small player for the Spotify app on Windows. It shows the song that is playing in a panel you can
put anywhere: above your windows, or down on the desktop like a widget.

This is the Windows port of [Miniplayer for Mac](https://github.com/gosuthecreator/miniplayer).
It is work in progress: see [PORTING.md](PORTING.md) for what is done and what is left.

It talks to Spotify through the Windows media controls (the same ones the volume flyout uses),
so there is no login, no account and no API key.

## Build from source

You need the [.NET 10 SDK](https://dotnet.microsoft.com/download):

```powershell
winget install Microsoft.DotNet.SDK.10
```

Then, in this folder:

```powershell
./build.ps1          # builds and runs Miniplayer
./build.ps1 publish  # makes a single Miniplayer.exe in dist/
```

## Layout

- `src/Miniplayer/SpotifyController.cs` reads and controls Spotify through the system media controls.
- `src/Miniplayer/PanelWindow.xaml` is the borderless panel. It never takes focus from the app you are working in.
- `src/Miniplayer/App.xaml.cs` holds the tray icon and the menu.
- `src/Miniplayer/Settings.cs` stores preferences in `%APPDATA%\Miniplayer`.
- `src/Miniplayer/Theme.xaml` holds the colors and sizes, the same as the Mac version.

## License

MIT. See [LICENSE](LICENSE).

Miniplayer is an independent project. It is not made by, endorsed by or affiliated with Spotify.
Spotify is a trademark of Spotify AB.
