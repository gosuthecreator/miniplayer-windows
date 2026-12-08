using System.Windows;
using System.Windows.Controls;

namespace Miniplayer;

/// <summary>
/// Like the Mac version, Miniplayer has no taskbar button: it lives in the notification
/// area (the tray), which stands in for the menu bar item.
/// </summary>
public partial class App : Application
{
    private Settings settings = new();
    private SpotifyController spotify = null!;
    private PanelWindow panel = null!;
    private System.Windows.Forms.NotifyIcon tray = null!;

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        settings = Settings.Load();
        spotify = new SpotifyController(Dispatcher);
        panel = new PanelWindow(spotify, settings, BuildMenu);
        spotify.Changed += UpdateVisibility;

        tray = new System.Windows.Forms.NotifyIcon
        {
            // TODO: a real .ico made from docs/icon.png.
            Icon = System.Drawing.SystemIcons.Application,
            Text = "Miniplayer",
            Visible = true,
        };
        tray.MouseUp += (_, args) =>
        {
            if (args.Button == System.Windows.Forms.MouseButtons.Left) ToggleVisible();
            else ShowTrayMenu();
        };

        panel.Show();
        await spotify.StartAsync();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        settings.Save();
        tray.Visible = false;
        tray.Dispose();
        base.OnExit(e);
    }

    private void UpdateVisibility()
    {
        if (!settings.HidesWhenSpotifyCloses) return;
        if (spotify.Status == PlayerStatus.NotRunning) panel.Hide();
        else if (!panel.IsVisible) panel.Show();
    }

    private void ToggleVisible()
    {
        if (panel.IsVisible) panel.Hide();
        else panel.Show();
    }

    private void ShowTrayMenu()
    {
        var menu = BuildMenu(new ContextMenu());
        menu.Placement = System.Windows.Controls.Primitives.PlacementMode.MousePoint;
        menu.IsOpen = true;
    }

    /// <summary>The same menu as the Mac version's right-click and menu bar menu.</summary>
    private ContextMenu BuildMenu(ContextMenu menu)
    {
        menu.Items.Clear();
        var hasTrack = spotify.Track is not null;

        menu.Items.Add(Item("Shuffle", spotify.ToggleShuffle, isChecked: spotify.Shuffling, enabled: hasTrack));
        menu.Items.Add(Item("Repeat", spotify.ToggleRepeat, isChecked: spotify.Repeating, enabled: hasTrack));
        // Copy Song Link: SMTC gives no Spotify URL. See PORTING.md.
        menu.Items.Add(new Separator());

        menu.Items.Add(Header("Size"));
        menu.Items.Add(Item("Small", () => SetLayout(PlayerLayout.Compact), isChecked: settings.Layout == PlayerLayout.Compact));
        menu.Items.Add(Item("Large", () => SetLayout(PlayerLayout.Large), isChecked: settings.Layout == PlayerLayout.Large));
        menu.Items.Add(new Separator());

        menu.Items.Add(Header("Position"));
        menu.Items.Add(Item("Above Other Windows", () => SetPlacement(Placement.Floating), isChecked: settings.Placement == Placement.Floating));
        menu.Items.Add(Item("On Desktop", () => SetPlacement(Placement.Desktop), isChecked: settings.Placement == Placement.Desktop));
        menu.Items.Add(new Separator());

        menu.Items.Add(Item("Lock Position", () => { settings.Locked = !settings.Locked; settings.Save(); }, isChecked: settings.Locked));
        menu.Items.Add(Item("Hide When Spotify Is Closed", () =>
        {
            settings.HidesWhenSpotifyCloses = !settings.HidesWhenSpotifyCloses;
            settings.Save();
            UpdateVisibility();
        }, isChecked: settings.HidesWhenSpotifyCloses));
        menu.Items.Add(Item("Open at Login", () => Settings.SetOpensAtLogin(!Settings.OpensAtLogin), isChecked: Settings.OpensAtLogin));
        menu.Items.Add(new Separator());

        menu.Items.Add(Item("Open Spotify", spotify.OpenSpotify));
        menu.Items.Add(Item("Quit Miniplayer", Shutdown));
        return menu;
    }

    private void SetLayout(PlayerLayout layout)
    {
        settings.Layout = layout;
        settings.Save();
        panel.ApplyLayout();
    }

    private void SetPlacement(Placement placement)
    {
        settings.Placement = placement;
        settings.Save();
        panel.ApplyPlacement();
    }

    private static MenuItem Header(string title) => new() { Header = title, IsEnabled = false };

    private static MenuItem Item(string title, System.Action action, bool isChecked = false, bool enabled = true)
    {
        var item = new MenuItem { Header = title, IsChecked = isChecked, IsEnabled = enabled };
        item.Click += (_, _) => action();
        return item;
    }
}
