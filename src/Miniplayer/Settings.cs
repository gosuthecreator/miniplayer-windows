using System;
using System.IO;
using System.Text.Json;
using Microsoft.Win32;

namespace Miniplayer;

public enum PlayerLayout { Compact, Large }

public enum Placement
{
    /// <summary>Floats above all other windows.</summary>
    Floating,
    /// <summary>Sits on the desktop, behind your windows, like a widget.</summary>
    Desktop,
}

/// <summary>
/// Stored as JSON in %APPDATA%\Miniplayer\settings.json (the Mac version uses UserDefaults).
/// </summary>
public sealed class Settings
{
    public PlayerLayout Layout { get; set; } = PlayerLayout.Compact;
    public Placement Placement { get; set; } = Placement.Floating;
    public bool Locked { get; set; }
    public bool HidesWhenSpotifyCloses { get; set; }
    public double? Left { get; set; }
    public double? Top { get; set; }

    private static readonly string Folder =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Miniplayer");
    private static readonly string FilePath = Path.Combine(Folder, "settings.json");

    public static Settings Load()
    {
        try
        {
            if (File.Exists(FilePath))
                return JsonSerializer.Deserialize<Settings>(File.ReadAllText(FilePath)) ?? new Settings();
        }
        catch (Exception error)
        {
            System.Diagnostics.Debug.WriteLine($"Miniplayer: could not read settings: {error.Message}");
        }
        return new Settings();
    }

    public void Save()
    {
        Directory.CreateDirectory(Folder);
        File.WriteAllText(FilePath, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
    }

    // Open at Login: the per-user Run key replaces SMAppService on the Mac.
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string RunValue = "Miniplayer";

    public static bool OpensAtLogin
    {
        get
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKey);
            return key?.GetValue(RunValue) is string;
        }
    }

    public static void SetOpensAtLogin(bool enabled)
    {
        using var key = Registry.CurrentUser.CreateSubKey(RunKey);
        if (enabled)
            key.SetValue(RunValue, $"\"{Environment.ProcessPath}\"");
        else
            key.DeleteValue(RunValue, throwOnMissingValue: false);
    }
}
