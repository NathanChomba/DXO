using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Navigation;
using DXO.UI.Controls;
using DXO.UI.Services;
using DXO.UI.ViewModels;

namespace DXO.UI.Views;

/// Home: every connected controller as a card (drawing, link and report rate,
/// battery, profile, what games see), then Emulation, Active profile and Quick
/// actions. Cards bind to the same PadViewModel as the sidebar circles, so the
/// two can never show different numbers. Only the selected pad's drawing moves
/// live, from the engine's throttled UI snapshot, never the input path.
public sealed partial class HomePage : Page
{
    private DeviceViewModel Device => App.Device;
    private readonly Dictionary<ControllerVisualizer, PadViewModel> _drawings = new();
    /// The summary lines read several pads' live values: refresh them with the cards,
    /// so "Games see" on a card and the Emulation card can never disagree.
    private readonly DispatcherTimer _refresh = new() { Interval = TimeSpan.FromMilliseconds(500) };

    public HomePage()
    {
        InitializeComponent();
        _refresh.Tick += (_, _) => Refresh();
    }

    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        PadCards.ItemsSource = Device.Pads;
        Device.StateUpdated += OnState;
        Device.PadsChanged += Refresh;
        SwitchMenu.Opening += SwitchMenu_Opening;
        Refresh();
        _refresh.Start();
    }

    protected override void OnNavigatedFrom(NavigationEventArgs e)
    {
        Device.StateUpdated -= OnState;
        Device.PadsChanged -= Refresh;
        SwitchMenu.Opening -= SwitchMenu_Opening;
        _refresh.Stop();
    }

    private static Brush Res(string key) => (Brush)Application.Current.Resources[key];

    private PadViewModel? Selected => Device.Pads.FirstOrDefault(p => p.IsSelected) ?? Device.Pads.FirstOrDefault();

    // ---- drawings ----

    private void Visualizer_Loaded(object sender, RoutedEventArgs e)
    {
        if (sender is not ControllerVisualizer v || v.DataContext is not PadViewModel pad) return;
        _drawings[v] = pad;
        v.LoadSkin(ControllerVisualizer.SkinFor(pad.Kind));
    }

    private void Visualizer_Unloaded(object sender, RoutedEventArgs e)
    {
        if (sender is ControllerVisualizer v) _drawings.Remove(v);
    }

    private void OnState(Native.DxoState s)
    {
        var sel = Device.Pads.FirstOrDefault(p => p.IsSelected);
        foreach (var (v, pad) in _drawings)
        {
            if (pad != sel) continue;
            v.LoadSkin(ControllerVisualizer.SkinFor(s.Kind)); // no-op unless the pad changed
            v.Update(s.Buttons, s.LX, s.LY, s.RX, s.RY, s.L2, s.R2);
        }
    }

    // ---- summary, emulation, profile ----

    private void Refresh()
    {
        var pads = Device.Pads.ToList();
        foreach (var (v, pad) in _drawings) v.LoadSkin(ControllerVisualizer.SkinFor(pad.Kind));

        bool stoppedNow = App.Engine is { } en && !en.Emulation;
        var emulated = stoppedNow ? new List<PadViewModel>() : pads.Where(p => p.GamesSee != "Your real controller").ToList();
        string seeList = string.Join(", ", emulated.GroupBy(p => p.GamesSee).Select(g => g.Count() > 1 ? $"{g.Count()} × {g.Key}" : g.Key));

        Summary.Text = pads.Count switch
        {
            0 => "No controller connected. Plug one in over USB, or pair it over Bluetooth.",
            1 => emulated.Count > 0 ? $"1 controller connected. Games see a virtual {seeList}." : "1 controller connected. Games read it directly.",
            _ => emulated.Count > 0 ? $"{pads.Count} controllers connected. Games see {seeList}." : $"{pads.Count} controllers connected. Games read them directly.",
        };
        AddTitle.Text = pads.Count == 0 ? "Connect a controller" : "Add a controller";

        // Emulation: green only when it's really running; amber only on a real fault.
        bool stopped = App.Engine is { } eng && !eng.Emulation;
        EmuToggleText.Text = stopped ? "Start" : "Stop";
        EmuToggleIcon.Glyph = stopped ? "" : "";
        bool fault = !stopped && pads.Any(p => p.FaultVisibility == Visibility.Visible);
        (string text, string brush, string bg) chip =
            stopped ? ("Stopped", "DxoTextSecondary", "DxoSurfaceRaised")
            : pads.Count == 0 ? ("Idle", "DxoTextSecondary", "DxoSurfaceRaised")
            : fault ? ("Needs a look", "DxoWarning", "DxoSurfaceRaised")
            : emulated.Count > 0 ? ("Running", "DxoSuccess", "")
            : ("Native", "DxoTextSecondary", "DxoSurfaceRaised");
        EmuText.Text = chip.text;
        EmuText.Foreground = EmuDot.Fill = Res(chip.brush);
        EmuChip.Background = chip.bg.Length == 0 ? new SolidColorBrush(Windows.UI.Color.FromArgb(0x1F, 0x3D, 0xDC, 0x84)) : Res(chip.bg);
        EmuWhat.Text = stopped ? "Stopped: games read the real controllers"
                     : pads.Count == 0 ? "No virtual controllers yet"
                     : emulated.Count == 0 ? "Native: games and Steam Input read the real pads"
                     : $"{seeList} for {string.Join(", ", emulated.Select(p => "P" + p.Number))}";

        int hidden = pads.Count(p => p.Hidden);
        HideText.Text = pads.Count == 0 ? "Nothing to hide"
                      : hidden == pads.Count ? (pads.Count == 1 ? "Real pad hidden from games" : "Real pads hidden from games")
                      : hidden == 0 ? (pads.Count == 1 ? "Real pad visible to games" : "Real pads visible to games")
                      : $"{hidden} of {pads.Count} real pads hidden";
        bool hidhide = SetupCheck.HidHideInstalled, vigem = SetupCheck.VigemInstalled;
        HidHideText.Text = hidhide ? "HidHide ready" : "HidHide missing";
        HidHideText.Foreground = Res(hidhide ? "DxoSuccess" : "DxoWarning");
        VigemText.Text = vigem ? "ViGEmBus ready" : "ViGEmBus missing";
        VigemText.Foreground = Res(vigem ? "DxoSuccess" : "DxoWarning");

        var sel = Selected;
        ProfileName.Text = sel?.Profile ?? ProfileStore.Active()?.Name ?? "Default";
        ProfileFor.Text = sel is null ? "" : $"P{sel.Number} · {sel.KindText}";
        ProfileNote.Text = sel is null ? "Plug in a controller to use a profile."
                         : pads.Count > 1 ? "Press another controller's circle in the sidebar to see its profile."
                         : "Changes apply live, with Undo.";
        SwitchButton.IsEnabled = sel is not null;
    }

    /// Switch profile: every saved profile, the current one ticked. Applies to the selected pad.
    private void SwitchMenu_Opening(object? sender, object e)
    {
        SwitchMenu.Items.Clear();
        var sel = Selected;
        foreach (var entry in ProfileStore.All())
        {
            string name = entry.Model.Name;
            if (string.IsNullOrEmpty(name)) continue;
            var item = new ToggleMenuFlyoutItem { Text = name, IsChecked = sel?.Profile == name };
            item.Click += (_, _) => ApplyProfile(name);
            SwitchMenu.Items.Add(item);
        }
        if (SwitchMenu.Items.Count == 0) SwitchMenu.Items.Add(new MenuFlyoutItem { Text = "No saved profiles yet", IsEnabled = false });
    }

    private void ApplyProfile(string name)
    {
        var sel = Selected;
        if (sel is null || sel.Profile == name) return;
        var entry = ProfileStore.All().FirstOrDefault(p => p.Model.Name == name);
        if (entry.Model is null) return;
        Device.SelectPad(sel.Slot);
        if (App.Engine?.SetActiveProfileJson(entry.Model.ToJson()) == true)
        {
            sel.Profile = name;
            Refresh();
        }
    }

    // ---- actions ----

    /// A controller card: point every page at that pad and open its details.
    private void PadCard_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement el || el.DataContext is not PadViewModel pad) return;
        Device.SelectPad(pad.Slot);
        ControllersPage.LastTab = "overview";
        MainWindow.NavigateTo("controller");
    }

    /// Stop / Start: every controller goes native (or back) without touching its saved settings.
    private async void EmuToggle_Click(object sender, RoutedEventArgs e)
    {
        if (App.Engine is not { } eng) return;
        eng.Emulation = !eng.Emulation;
        Refresh();
        EmuToggle.IsEnabled = false;
        await System.Threading.Tasks.Task.Delay(2500); // controllers reconnect in their new setup
        EmuToggle.IsEnabled = true;
        if (App.Engine is { } e2) Device.RefreshPads(e2);
        Refresh();
    }

    private void Pair_Click(object sender, RoutedEventArgs e)
    {
        try { Process.Start(new ProcessStartInfo("ms-settings:bluetooth") { UseShellExecute = true }); }
        catch (Exception ex) { App.LogCrash("Open Bluetooth settings", ex); }
    }

    private void Tile_Click(object sender, RoutedEventArgs e)
    {
        var tag = (string)((FrameworkElement)sender).Tag;
        MainWindow.NavigateTo(tag);
    }
}
