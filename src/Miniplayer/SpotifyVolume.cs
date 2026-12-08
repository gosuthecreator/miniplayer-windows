using System;
using System.Collections.Generic;
using System.Diagnostics;
using NAudio.CoreAudioApi;

namespace Miniplayer;

/// <summary>
/// Spotify's level in the Windows volume mixer. The system media controls carry no volume,
/// and Spotify's own in-app slider is not reachable from outside, so this is the closest
/// Windows equivalent of AppleScript's "sound volume".
///
/// Spotify only gets an audio session once it has played sound, and it may play on any
/// output device, so the sessions are looked up across all active outputs and cached.
/// </summary>
public sealed class SpotifyVolume
{
    private readonly MMDeviceEnumerator enumerator = new();
    private readonly List<MMDevice> devices = new();
    private readonly List<SimpleAudioVolume> sessions = new();

    public bool IsAvailable => sessions.Count > 0;

    /// <summary>0–100, or null while Spotify has no audio session.</summary>
    public int? Read()
    {
        try
        {
            if (sessions.Count == 0) Find();
            if (sessions.Count == 0) return null;
            var first = sessions[0];
            return first.Mute ? 0 : (int)Math.Round(first.Volume * 100);
        }
        catch (Exception error)
        {
            // A session goes stale when Spotify quits or the output device changes.
            Debug.WriteLine($"Miniplayer: volume read failed, looking again: {error.Message}");
            Clear();
            return null;
        }
    }

    public void Set(int value)
    {
        var level = Math.Clamp(value, 0, 100) / 100f;
        try
        {
            if (sessions.Count == 0) Find();
            foreach (var session in sessions)
            {
                session.Volume = level;
                if (session.Mute && level > 0) session.Mute = false;
            }
        }
        catch (Exception error)
        {
            Debug.WriteLine($"Miniplayer: volume change failed: {error.Message}");
            Clear();
        }
    }

    /// <summary>Forget the cached sessions; the next read looks them up again.</summary>
    public void Clear()
    {
        sessions.Clear();
        foreach (var device in devices) device.Dispose();
        devices.Clear();
    }

    private void Find()
    {
        Clear();
        foreach (var device in enumerator.EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active))
        {
            devices.Add(device);
            var manager = device.AudioSessionManager;
            manager.RefreshSessions();
            var all = manager.Sessions;
            for (var index = 0; index < all.Count; index++)
            {
                var session = all[index];
                if (!session.IsSystemSoundsSession && IsSpotify(session.GetProcessID))
                    sessions.Add(session.SimpleAudioVolume);
            }
        }
    }

    private static bool IsSpotify(uint processId)
    {
        try
        {
            using var process = Process.GetProcessById((int)processId);
            return process.ProcessName.Equals("Spotify", StringComparison.OrdinalIgnoreCase);
        }
        catch (ArgumentException)
        {
            return false; // The process is gone.
        }
    }
}
