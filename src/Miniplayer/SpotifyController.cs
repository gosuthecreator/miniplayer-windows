using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Windows.Media.Control;

namespace Miniplayer;

public sealed record Track(string Name, string Artist, string Album, double Duration);

public enum PlayerStatus { Connecting, NotRunning, Stopped, Playing, Paused }

/// <summary>
/// Reads and controls Spotify through the Windows system media controls (SMTC),
/// the same source the volume flyout on Windows uses. No login, no API key, and
/// unlike AppleScript on the Mac there is no permission prompt.
///
/// Gaps compared to the Mac version (see PORTING.md):
/// - SMTC has no track id or Spotify URL, so Copy Song Link needs another source.
/// - SMTC has no volume; volume is Spotify's level in the Windows volume mixer (SpotifyVolume).
/// </summary>
public sealed class SpotifyController
{
    private readonly Dispatcher dispatcher;
    private GlobalSystemMediaTransportControlsSessionManager? manager;
    private GlobalSystemMediaTransportControlsSession? session;

    public PlayerStatus Status { get; private set; } = PlayerStatus.Connecting;
    public Track? Track { get; private set; }
    public BitmapImage? Artwork { get; private set; }
    public bool Shuffling { get; private set; }
    public bool Repeating { get; private set; }

    /// <summary>0–100: Spotify's level in the Windows volume mixer.</summary>
    public int Volume { get; private set; } = 50;
    /// <summary>False until Spotify has played sound and so has a mixer entry.</summary>
    public bool HasVolume { get; private set; }

    private double position;
    private DateTime positionDate = DateTime.Now;
    private readonly SpotifyVolume mixer = new();
    private readonly DispatcherTimer poll;
    private DateTime ignoreVolumeUntil = DateTime.MinValue;

    /// <summary>Raised on the UI thread whenever anything above changes.</summary>
    public event Action? Changed;

    public SpotifyController(Dispatcher dispatcher)
    {
        this.dispatcher = dispatcher;
        // SMTC events cover the song; this catches what has no event: the mixer level,
        // and Spotify opening or quitting while it has no media session.
        poll = new DispatcherTimer(TimeSpan.FromSeconds(1), DispatcherPriority.Background, (_, _) => Poll(), dispatcher);
    }

    public async Task StartAsync()
    {
        manager = await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
        manager.SessionsChanged += (_, _) => Post(AttachToSpotify);
        AttachToSpotify();
        poll.Start();
    }

    public static bool IsRunning => System.Diagnostics.Process.GetProcessesByName("Spotify").Length > 0;

    /// <summary>The position right now, extrapolated locally between updates.</summary>
    public double PositionAt(DateTime now)
    {
        if (Status != PlayerStatus.Playing) return position;
        var moved = position + (now - positionDate).TotalSeconds;
        return Math.Min(moved, Track?.Duration ?? moved);
    }

    // MARK: Commands

    public async void PlayPause()
    {
        if (session is null) { OpenSpotify(); return; }
        await session.TryTogglePlayPauseAsync();
    }

    public async void NextTrack()
    {
        if (session is not null) await session.TrySkipNextAsync();
    }

    public async void PreviousTrack()
    {
        if (session is not null) await session.TrySkipPreviousAsync();
    }

    public async void Seek(double seconds)
    {
        if (session is null) return;
        var clamped = Math.Clamp(seconds, 0, Track?.Duration ?? seconds);
        position = clamped;
        positionDate = DateTime.Now;
        Changed?.Invoke();
        await session.TryChangePlaybackPositionAsync(TimeSpan.FromSeconds(clamped).Ticks);
    }

    public async void ToggleShuffle()
    {
        if (session is not null) await session.TryChangeShuffleActiveAsync(!Shuffling);
    }

    public async void ToggleRepeat()
    {
        if (session is null) return;
        var next = Repeating ? Windows.Media.MediaPlaybackAutoRepeatMode.None : Windows.Media.MediaPlaybackAutoRepeatMode.List;
        await session.TryChangeAutoRepeatModeAsync(next);
    }

    /// <summary>Changes the level at once; the poll leaves it alone for a moment so it doesn't jump back.</summary>
    public void SetVolume(int value)
    {
        if (Track is null) return;
        var clamped = Math.Clamp(value, 0, 100);
        mixer.Set(clamped);
        HasVolume = mixer.IsAvailable;
        // Without a mixer entry nothing changed, so the bar shouldn't pretend it did.
        if (HasVolume)
        {
            Volume = clamped;
            ignoreVolumeUntil = DateTime.Now.AddSeconds(1.5);
        }
        Changed?.Invoke();
    }

    public void OpenSpotify()
    {
        // The spotify: protocol opens the app (desktop or Microsoft Store version) without starting playback.
        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("spotify:") { UseShellExecute = true });
    }

    // MARK: Reading

    private void AttachToSpotify()
    {
        if (manager is null) return;
        var found = manager.GetSessions().FirstOrDefault(IsSpotify);
        // The first call always goes through, so "Connecting…" turns into a real state even without Spotify.
        if (found == session && Status != PlayerStatus.Connecting) return;

        if (session is not null)
        {
            session.MediaPropertiesChanged -= OnMediaPropertiesChanged;
            session.PlaybackInfoChanged -= OnPlaybackInfoChanged;
            session.TimelinePropertiesChanged -= OnTimelineChanged;
        }

        session = found;
        if (session is null)
        {
            ClearTrack();
            return;
        }

        session.MediaPropertiesChanged += OnMediaPropertiesChanged;
        session.PlaybackInfoChanged += OnPlaybackInfoChanged;
        session.TimelinePropertiesChanged += OnTimelineChanged;
        ReadPlaybackInfo();
        ReadTimeline();
        _ = ReadMediaPropertiesAsync();
    }

    /// <summary>Spotify only registers a media session once it has played something, so open-but-idle counts as Stopped.</summary>
    private void ClearTrack()
    {
        var next = IsRunning ? PlayerStatus.Stopped : PlayerStatus.NotRunning;
        if (next == Status && Track is null) return;
        Status = next;
        Track = null;
        Artwork = null;
        position = 0;
        if (next == PlayerStatus.NotRunning) mixer.Clear();
        Changed?.Invoke();
    }

    private void Poll()
    {
        if (session is null) { ClearTrack(); return; }
        if (DateTime.Now < ignoreVolumeUntil) return;
        var level = mixer.Read();
        var available = level is not null;
        if (level is int read && read != Volume || available != HasVolume)
        {
            Volume = level ?? Volume;
            HasVolume = available;
            Changed?.Invoke();
        }
    }

    /// <summary>Spotify's desktop app reports "Spotify.exe"; the Microsoft Store version "SpotifyAB.SpotifyMusic_…!Spotify".</summary>
    private static bool IsSpotify(GlobalSystemMediaTransportControlsSession candidate) =>
        candidate.SourceAppUserModelId.Contains("Spotify", StringComparison.OrdinalIgnoreCase);

    private void OnMediaPropertiesChanged(GlobalSystemMediaTransportControlsSession sender, MediaPropertiesChangedEventArgs args) =>
        Post(() => _ = ReadMediaPropertiesAsync());

    private void OnPlaybackInfoChanged(GlobalSystemMediaTransportControlsSession sender, PlaybackInfoChangedEventArgs args) =>
        Post(ReadPlaybackInfo);

    private void OnTimelineChanged(GlobalSystemMediaTransportControlsSession sender, TimelinePropertiesChangedEventArgs args) =>
        Post(ReadTimeline);

    private async Task ReadMediaPropertiesAsync()
    {
        var current = session;
        if (current is null) return;
        var properties = await current.TryGetMediaPropertiesAsync();
        if (current != session || properties is null) return;

        var duration = current.GetTimelineProperties().EndTime.TotalSeconds;
        Track = new Track(properties.Title, properties.Artist, properties.AlbumTitle, duration);
        Artwork = properties.Thumbnail is null ? null : await LoadArtworkAsync(properties.Thumbnail);
        Changed?.Invoke();
    }

    private void ReadPlaybackInfo()
    {
        var info = session?.GetPlaybackInfo();
        if (info is null) return;
        Status = info.PlaybackStatus switch
        {
            GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing => PlayerStatus.Playing,
            GlobalSystemMediaTransportControlsSessionPlaybackStatus.Paused => PlayerStatus.Paused,
            _ => PlayerStatus.Stopped,
        };
        Shuffling = info.IsShuffleActive ?? false;
        Repeating = (info.AutoRepeatMode ?? Windows.Media.MediaPlaybackAutoRepeatMode.None) != Windows.Media.MediaPlaybackAutoRepeatMode.None;
        Changed?.Invoke();
    }

    private void ReadTimeline()
    {
        var timeline = session?.GetTimelineProperties();
        if (timeline is null) return;
        position = timeline.Position.TotalSeconds;
        // LastUpdatedTime is when Spotify reported this position, not when we read it.
        positionDate = timeline.LastUpdatedTime.LocalDateTime;
        if (Track is not null && timeline.EndTime.TotalSeconds > 0)
            Track = Track with { Duration = timeline.EndTime.TotalSeconds };
        Changed?.Invoke();
    }

    private static async Task<BitmapImage?> LoadArtworkAsync(Windows.Storage.Streams.IRandomAccessStreamReference reference)
    {
        try
        {
            using var stream = await reference.OpenReadAsync();
            using var source = stream.AsStreamForRead();
            var memory = new MemoryStream();
            await source.CopyToAsync(memory);
            memory.Position = 0;
            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.StreamSource = memory;
            image.EndInit();
            image.Freeze();
            return image;
        }
        catch (Exception error)
        {
            System.Diagnostics.Debug.WriteLine($"Miniplayer: could not load artwork: {error.Message}");
            return null;
        }
    }

    /// <summary>SMTC events arrive on background threads; everything here runs on the UI thread.</summary>
    private void Post(Action action) => dispatcher.BeginInvoke(action);
}
