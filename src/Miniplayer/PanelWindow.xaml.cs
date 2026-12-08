using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

namespace Miniplayer;

/// <summary>
/// The borderless panel. Like MiniPanel on the Mac it never takes focus from the app
/// you are working in, and it can either float above windows or sit on the desktop.
/// It holds both sizes, small and large, and shows the one the settings ask for.
/// </summary>
public partial class PanelWindow : Window
{
    private const string Play = "";
    private const string Pause = "";
    private const string Mute = "";
    private const string QuietSpeaker = "";
    /// <summary>Mouse wheel units per volume step. One notch (120) is 3 steps, as on the Mac.</summary>
    private const int WheelUnitsPerStep = 40;

    private readonly SpotifyController spotify;
    private readonly Settings settings;
    private readonly Func<ContextMenu, ContextMenu> buildMenu;
    private readonly DispatcherTimer ticker;
    /// <summary>Switches the small layout back from the volume bar to progress after three quiet seconds.</summary>
    private readonly DispatcherTimer volumeModeTimer;
    private bool volumeMode;
    private int wheelRemainder;
    private int volumeBeforeMute = 50;
    private bool artworkPressed;

    public PanelWindow(SpotifyController spotify, Settings settings, Func<ContextMenu, ContextMenu> buildMenu)
    {
        InitializeComponent();
        this.spotify = spotify;
        this.settings = settings;
        this.buildMenu = buildMenu;

        StyleBars();
        WireBars();

        if (settings.Left is double left && settings.Top is double top)
        {
            WindowStartupLocation = WindowStartupLocation.Manual;
            Left = left;
            Top = top;
        }
        else
        {
            // First launch: bottom right of the work area, above the taskbar.
            Loaded += (_, _) =>
            {
                Left = SystemParameters.WorkArea.Right - ActualWidth - 24;
                Top = SystemParameters.WorkArea.Bottom - ActualHeight - 24;
            };
        }

        LocationChanged += (_, _) => { settings.Left = Left; settings.Top = Top; };
        spotify.Changed += Render;

        // Moves the progress bar smoothly between SMTC updates.
        ticker = new DispatcherTimer(TimeSpan.FromMilliseconds(250), DispatcherPriority.Background, (_, _) => RenderProgress(), Dispatcher);
        ticker.Start();
        volumeModeTimer = new DispatcherTimer(TimeSpan.FromSeconds(3), DispatcherPriority.Normal, (_, _) => SetVolumeMode(false), Dispatcher);
        volumeModeTimer.Stop();

        Render();
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        var handle = new WindowInteropHelper(this).Handle;
        var style = NativeMethods.GetWindowLong(handle, NativeMethods.GWL_EXSTYLE);
        NativeMethods.SetWindowLong(handle, NativeMethods.GWL_EXSTYLE,
            style | NativeMethods.WS_EX_NOACTIVATE | NativeMethods.WS_EX_TOOLWINDOW);
        HwndSource.FromHwnd(handle)?.AddHook(WindowProc);
        ApplyPlacement();
    }

    public void ApplyPlacement()
    {
        Topmost = settings.Placement == Placement.Floating;
        if (settings.Placement == Placement.Desktop)
        {
            var handle = new WindowInteropHelper(this).Handle;
            NativeMethods.SetWindowPos(handle, NativeMethods.HWND_BOTTOM, 0, 0, 0, 0,
                NativeMethods.SWP_NOMOVE | NativeMethods.SWP_NOSIZE | NativeMethods.SWP_NOACTIVATE);
        }
    }

    /// <summary>Switches between small and large, keeping the top-left corner, and stays on screen.</summary>
    public void ApplyLayout()
    {
        SetVolumeMode(false);
        Render();
        Dispatcher.BeginInvoke(KeepOnScreen, DispatcherPriority.Loaded);
    }

    /// <summary>In Desktop placement, keeps the panel at the bottom of the z-order whatever happens.</summary>
    private IntPtr WindowProc(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (message == NativeMethods.WM_WINDOWPOSCHANGING && settings.Placement == Placement.Desktop)
        {
            var position = Marshal.PtrToStructure<NativeMethods.WINDOWPOS>(lParam);
            if ((position.flags & NativeMethods.SWP_NOZORDER) == 0)
            {
                position.hwndInsertAfter = NativeMethods.HWND_BOTTOM;
                Marshal.StructureToPtr(position, lParam, false);
            }
        }
        return IntPtr.Zero;
    }

    private void KeepOnScreen()
    {
        var handle = new WindowInteropHelper(this).Handle;
        var source = PresentationSource.FromVisual(this);
        if (handle == IntPtr.Zero || source?.CompositionTarget is null) return;
        var pixels = System.Windows.Forms.Screen.FromHandle(handle).WorkingArea;
        var fromDevice = source.CompositionTarget.TransformFromDevice;
        var topLeft = fromDevice.Transform(new Point(pixels.Left, pixels.Top));
        var bottomRight = fromDevice.Transform(new Point(pixels.Right, pixels.Bottom));
        Left = Math.Clamp(Left, topLeft.X, Math.Max(topLeft.X, bottomRight.X - ActualWidth));
        Top = Math.Clamp(Top, topLeft.Y, Math.Max(topLeft.Y, bottomRight.Y - ActualHeight));
        settings.Save();
    }

    // MARK: Rendering

    private void StyleBars()
    {
        var brass = (Brush)FindResource("Brass");
        var ink = (Brush)FindResource("Ink");
        var ink2 = (Brush)FindResource("Ink2");
        var rule2 = (Brush)FindResource("Rule2");
        foreach (var bar in new[] { CompactScrubber, LargeScrubber, CompactVolume, LargeVolume })
        {
            bar.TrackBrush = rule2;
            bar.KnobBrush = ink;
        }
        // Brass is kept for progress; volume is ink.
        CompactScrubber.FillBrush = LargeScrubber.FillBrush = brass;
        CompactVolume.FillBrush = LargeVolume.FillBrush = ink2;
    }

    private void WireBars()
    {
        foreach (var scrubber in new[] { CompactScrubber, LargeScrubber })
        {
            scrubber.Dragged += _ => RenderProgress();
            scrubber.Committed += fraction => spotify.Seek(fraction * (spotify.Track?.Duration ?? 0));
        }
        foreach (var volume in new[] { CompactVolume, LargeVolume })
            volume.Dragged += fraction => ChangeVolume((int)Math.Round(fraction * 100));
    }

    private void Render()
    {
        var large = settings.Layout == PlayerLayout.Large;
        CompactLayout.Visibility = large ? Visibility.Collapsed : Visibility.Visible;
        LargeLayout.Visibility = large ? Visibility.Visible : Visibility.Collapsed;

        var track = spotify.Track;
        var hasTrack = track is not null;
        CompactPlayer.Visibility = LargePlayer.Visibility = hasTrack ? Visibility.Visible : Visibility.Collapsed;
        CompactStatus.Visibility = LargeStatus.Visibility = hasTrack ? Visibility.Collapsed : Visibility.Visible;

        CompactTitle.Text = LargeTitle.Text = track?.Name ?? "";
        CompactArtist.Text = LargeArtist.Text = track?.Artist ?? "";
        CompactArt.Source = LargeArt.Source = spotify.Artwork;

        var (title, detail) = StatusMessage();
        CompactStatusTitle.Text = LargeStatusTitle.Text = title;
        CompactStatusDetail.Text = LargeStatusDetail.Text = detail;

        var playing = spotify.Status == PlayerStatus.Playing;
        foreach (var button in new[] { CompactPlay, LargePlay })
        {
            button.Content = playing ? Pause : Play;
            button.ToolTip = playing ? "Pause" : "Play";
        }

        RenderToggle(LargeShuffle, "Shuffle", spotify.Shuffling);
        RenderToggle(LargeRepeat, "Repeat", spotify.Repeating);
        RenderVolume();
        RenderProgress();
    }

    /// <summary>Shuffle and repeat: muted when off, brass when on.</summary>
    private void RenderToggle(Button button, string label, bool isOn)
    {
        button.Foreground = (Brush)FindResource(isOn ? "Brass" : "Muted");
        button.ToolTip = isOn ? $"{label} on" : $"{label} off";
    }

    private void RenderVolume()
    {
        var volume = spotify.Volume;
        CompactVolume.Fraction = LargeVolume.Fraction = volume / 100.0;
        CompactVolume.ToolTip = LargeVolume.ToolTip = spotify.HasVolume
            ? $"Volume {volume}"
            : "Volume shows up once Spotify plays sound";

        CompactSpeaker.Content = SpeakerGlyph(volume);
        CompactSpeaker.Foreground = (Brush)FindResource(volumeMode ? "Ink" : "Muted");
        LargeMute.Content = volume == 0 ? Mute : QuietSpeaker;
        LargeMute.ToolTip = volume == 0 ? "Unmute" : "Mute";

        CompactScrubber.Visibility = volumeMode ? Visibility.Collapsed : Visibility.Visible;
        CompactVolume.Visibility = volumeMode ? Visibility.Visible : Visibility.Collapsed;
    }

    private static string SpeakerGlyph(int volume) => volume switch
    {
        0 => Mute,
        < 34 => "",
        < 67 => "",
        _ => "",
    };

    private (string Title, string Detail) StatusMessage() => spotify.Status switch
    {
        PlayerStatus.Connecting => ("Connecting to Spotify", "One moment"),
        PlayerStatus.NotRunning => ("Spotify is closed", "Open Spotify and the song shows up here"),
        _ => ("Nothing playing", "Start a song in Spotify"),
    };

    private void RenderProgress()
    {
        var duration = spotify.Track?.Duration ?? 0;
        var live = spotify.PositionAt(DateTime.Now);
        CompactScrubber.Fraction = LargeScrubber.Fraction = duration > 0 ? live / duration : 0;

        // While dragging, the times follow the pointer.
        var dragged = CompactScrubber.IsDragging ? CompactScrubber.Fraction
            : LargeScrubber.IsDragging ? LargeScrubber.Fraction
            : (double?)null;
        var position = dragged is double fraction ? fraction * duration : live;

        CompactTime.Text = volumeMode ? $"Volume {spotify.Volume}" : Format(position);
        LargeElapsed.Text = Format(position);
        LargeRemaining.Text = "−" + Format(Math.Max(0, duration - position));
    }

    private static string Format(double seconds)
    {
        var total = (int)Math.Floor(Math.Max(0, seconds));
        int hours = total / 3600, minutes = total % 3600 / 60, secs = total % 60;
        return hours > 0 ? $"{hours}:{minutes:00}:{secs:00}" : $"{minutes}:{secs:00}";
    }

    // MARK: Volume

    private void ChangeVolume(int value)
    {
        spotify.SetVolume(value);
        if (settings.Layout == PlayerLayout.Compact) ShowVolumeBriefly();
    }

    private void ShowVolumeBriefly()
    {
        SetVolumeMode(true);
        volumeModeTimer.Stop();
        volumeModeTimer.Start();
    }

    private void SetVolumeMode(bool on)
    {
        // Don't switch back to progress under a finger that is still dragging the volume.
        if (!on && CompactVolume.IsDragging) { volumeModeTimer.Start(); return; }
        if (!on) volumeModeTimer.Stop();
        volumeMode = on;
        RenderVolume();
        RenderProgress();
    }

    private void OnSpeaker(object sender, RoutedEventArgs e)
    {
        if (volumeMode) SetVolumeMode(false);
        else ShowVolumeBriefly();
    }

    private void OnMute(object sender, RoutedEventArgs e)
    {
        if (spotify.Volume == 0)
        {
            spotify.SetVolume(Math.Max(volumeBeforeMute, 10));
        }
        else
        {
            volumeBeforeMute = spotify.Volume;
            spotify.SetVolume(0);
        }
    }

    private void OnMouseWheel(object sender, MouseWheelEventArgs e)
    {
        // Wheel up (or two fingers up on a touchpad) means louder.
        wheelRemainder += e.Delta;
        var steps = wheelRemainder / WheelUnitsPerStep;
        if (steps == 0) return;
        wheelRemainder -= steps * WheelUnitsPerStep;
        ChangeVolume(spotify.Volume + steps);
        e.Handled = true;
    }

    // MARK: Input

    private void OnDragStart(object sender, MouseButtonEventArgs e)
    {
        // Buttons, bars and the cover handle their own clicks and never get here.
        if (settings.Locked) return;
        DragMove();
        settings.Save();
    }

    private void OnArtworkDown(object sender, MouseButtonEventArgs e)
    {
        artworkPressed = true;
        e.Handled = true;
    }

    private void OnArtworkUp(object sender, MouseButtonEventArgs e)
    {
        if (!artworkPressed) return;
        artworkPressed = false;
        spotify.OpenSpotify();
    }

    private void OnOpenSpotify(object sender, RoutedEventArgs e) => spotify.OpenSpotify();
    private void OnPrevious(object sender, RoutedEventArgs e) => spotify.PreviousTrack();
    private void OnPlayPause(object sender, RoutedEventArgs e) => spotify.PlayPause();
    private void OnNext(object sender, RoutedEventArgs e) => spotify.NextTrack();
    private void OnShuffle(object sender, RoutedEventArgs e) => spotify.ToggleShuffle();
    private void OnRepeat(object sender, RoutedEventArgs e) => spotify.ToggleRepeat();

    private void OnMenuOpened(object sender, RoutedEventArgs e) => buildMenu(PanelMenu);
}
