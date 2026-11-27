using System;
using System.ComponentModel;
using System.IO;
using System.Linq;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Microsoft.UI.Xaml.Navigation;
using DXO.UI.Services;
using DXO.UI.ViewModels;

namespace DXO.UI.Views;

/// One game on Home's "Recently played" row.
public sealed record RecentGame(string Name, string Initials, ImageSource? Cover);

/// Home: the controller workspace. Live view of the selected controller,
/// what games see, shortcuts into the profile, profiles and recent games.
/// Live drawing updates ride the engine's throttled UI snapshot, never the input path.
public sealed partial class HomePage : Page
{
    private DeviceViewModel Device => App.Device;

    public HomePage() => InitializeComponent();

    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        Device.StateUpdated += OnState;
        Device.PadsChanged += Refresh;
        Device.PropertyChanged += OnDeviceChanged;
        Visualizer.LoadSkin(Controls.ControllerVisualizer.SkinFor(Device.Kind));
        Refresh();
        FillProfiles();
        FillGames();
    }

    protected override void OnNavigatedFrom(NavigationEventArgs e)
    {
        Device.StateUpdated -= OnState;
        Device.PadsChanged -= Refresh;
        Device.PropertyChanged -= OnDeviceChanged;
    }

    private void OnState(Native.DxoState s)
    {
        Visualizer.LoadSkin(Controls.ControllerVisualizer.SkinFor(s.Kind)); // no-op unless the pad changed
        Visualizer.Update(s.Buttons, s.LX, s.LY, s.RX, s.RY, s.L2, s.R2);
    }

    private void OnDeviceChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(DeviceViewModel.Connected) or nameof(DeviceViewModel.ProfileName)
            or nameof(DeviceViewModel.BatteryText) or nameof(DeviceViewModel.RateText))
            Refresh();
    }

    private static Brush Res(string key) => (Brush)Application.Current.Resources[key];

    private void Refresh()
    {
        var pad = Device.Pads.FirstOrDefault(p => p.IsSelected) ?? Device.Pads.FirstOrDefault();
        bool hidhide = SetupCheck.HidHideInstalled;
        HidHideDot.Fill = Res(hidhide ? "DxoSuccess" : "DxoWarning");
        HidHideText.Text = hidhide ? "HidHide ready" : "HidHide is not installed";

        if (pad is null)
        {
            PadName.Text = "No controller connected";
            PadKind.Text = "Plug one in over USB, or pair it over Bluetooth.";
            StatusDot.Fill = Res("DxoTextMuted");
            StatusText.Text = "Waiting for a controller";
            Facts.Visibility = Visibility.Collapsed;
            GamesSeeText.Text = "Nothing yet";
            VirtualDot.Fill = Res("DxoTextMuted");
            VirtualText.Text = "No virtual controller";
            HideText.Text = "Nothing to hide";
            return;
        }

        PadName.Text = pad.Name;
        PadKind.Text = $"{pad.KindText} · {pad.PlayerText}";
        StatusDot.Fill = Res(pad.BatteryLow ? "DxoWarning" : "DxoSuccess");
        StatusText.Text = pad.BatteryLow ? $"Connected over {pad.TransportText} · battery low" : $"Connected over {pad.TransportText}";
        Facts.Visibility = Visibility.Visible;
        RateValue.Text = pad.RateText;
        BatteryValue.Text = pad.Charging ? $"{pad.BatteryText} · charging" : pad.BatteryText;
        ProfileValue.Text = pad.Profile;

        bool emulated = pad.Target != 0;
        GamesSeeText.Text = string.IsNullOrEmpty(pad.GamesSee) ? (emulated ? "A virtual controller" : "Your real controller") : pad.GamesSee;
        VirtualDot.Fill = Res(emulated ? "DxoSuccess" : "DxoTextMuted");
        VirtualText.Text = emulated ? "Virtual controller active" : "No virtual controller: games read the pad itself";
        HideText.Text = pad.Hidden ? "Real controller hidden from games" : "Real controller visible to games";
    }

    private void FillProfiles()
    {
        var names = ProfileStore.All().Select(p => p.Model.Name).Where(n => !string.IsNullOrEmpty(n)).ToList();
        string active = ProfileStore.Active()?.Name ?? "";
        if (names.Remove(active)) names.Insert(0, active); // the one in use first
        ProfileList.ItemsSource = names.Take(4).ToList();
        ProfileEmpty.Visibility = names.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void FillGames()
    {
        var games = GameLibrary.Load()
            .Where(g => !g.Hidden)
            .OrderByDescending(g => g.LastPlayed ?? DateTime.MinValue)
            .ThenBy(g => g.Name, StringComparer.OrdinalIgnoreCase)
            .Take(7)
            .Select(g => new RecentGame(g.Name, LibraryPage.InitialsOf(g.Name), LibraryPage.LoadPicture(g.Artwork, 192)))
            .ToList();
        RecentGames.ItemsSource = games;
        GamesEmpty.Visibility = games.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void Tile_Click(object sender, RoutedEventArgs e)
    {
        var tag = (string)((FrameworkElement)sender).Tag;
        MainWindow.NavigateTo(tag);
    }
}
