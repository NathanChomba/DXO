using System;
using System.Diagnostics;
using System.IO;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using DXO.UI.Services;

namespace DXO.UI.Views;

public sealed partial class SettingsPage : Page
{
    private const string HidHideCli = SetupCheck.HidHideCli;

    private bool _loading;

    public SettingsPage()
    {
        _loading = true;
        InitializeComponent();
        CloseToggle.IsOn = App.Settings.CloseToTray;
        MinToggle.IsOn = App.Settings.MinimizeToTray;
        StartToggle.IsOn = Autostart.IsEnabled;
        GenericToggle.IsOn = App.Settings.IncludeGeneric;
        NavToggle.IsOn = App.Settings.ControllerNavigation;
        LiveHoldSlider.Value = Math.Clamp(App.Settings.LiveHoldSeconds, 0.5, 1.5);
        LiveHoldText.Text = $"{LiveHoldSlider.Value:0.0} s";
        ThemeBox.SelectedIndex = App.Settings.Theme switch { "light" => 1, "system" => 2, _ => 0 };
        ChordToggle.IsOn = App.Settings.SystemChords;
        BatteryToggle.IsOn = App.Settings.LowBatteryWarning;
        KeyboardToggle.IsOn = App.Settings.OnScreenKeyboard;
        OnlineToggle.IsOn = App.Settings.OnlineGameLookups;
        TileSizeSlider.Value = Math.Clamp(Math.Round(App.Settings.GameTileScale * 100), 75, 150);
        LivingToggle.IsOn = App.Settings.LivingBackdrop;
        AnimatedToggle.IsOn = App.Settings.AnimatedBackdrops;
        BackdropModeBox.SelectedIndex = App.Settings.BackdropMode == "Slideshow" ? 1 : 0;
        SgdbKeyBox.Password = App.Settings.SteamGridDbKey;
        RawgKeyBox.Password = App.Settings.RawgKey;
        WinKeyboardToggle.IsOn = App.Settings.UseWindowsKeyboard;
        // Windows 10 has no gamepad keyboard layout: don't offer it there.
        if (Environment.OSVersion.Version.Build >= 22000) WinKeyboardCard.Visibility = Visibility.Visible;
        KeyboardSizeSlider.Value = Math.Clamp(Math.Round(App.Settings.KeyboardScale * 100), 60, 150);
        KeyboardThemeBox.SelectedIndex = App.Settings.OverlayTheme switch { "Dark" => 1, "Light" => 2, _ => 0 };
        KeyboardBadgesBox.SelectedIndex = App.Settings.KeyboardBadges switch { "PlayStation" => 1, "Xbox" => 2, _ => 0 };
        KeyboardAutoToggle.IsOn = App.Settings.KeyboardAutoOpen;
        ShowQuickMenuSettings();
        UpdateSourceBox.Text = App.Settings.UpdateSource;
        UpdateToggle.IsOn = App.Settings.CheckUpdatesOnStart;
        UpdateCard.Description = $"You have DXO {App.Version}.";
        foreach (var box in new[] { WindowScaleBox, TransitionScaleBox, AnimatorScaleBox })
            box.ItemsSource = AppSettings.ScaleLabels;
        WindowScaleBox.SelectedIndex = ScaleIndex(App.Settings.WindowAnimationScale);
        TransitionScaleBox.SelectedIndex = ScaleIndex(App.Settings.TransitionAnimationScale);
        AnimatorScaleBox.SelectedIndex = ScaleIndex(App.Settings.AnimatorDurationScale);
        _loading = false;
        UpdateStartNote();
        // Cheap install checks: look for the files each driver ships.
        bool vigem = File.Exists(Path.Combine(Environment.SystemDirectory, "drivers", "ViGEmBus.sys"));
        bool hidhide = File.Exists(HidHideCli);
        VigemStatus.Text = vigem ? "Installed" : "Not found";
        HidHideStatus.Text = hidhide ? "Installed" : "Not found";
        VigemStatus.Foreground = (Microsoft.UI.Xaml.Media.Brush)Application.Current.Resources[vigem ? "DxoSuccess" : "DxoDanger"];
        HidHideStatus.Foreground = (Microsoft.UI.Xaml.Media.Brush)Application.Current.Resources[hidhide ? "DxoSuccess" : "DxoDanger"];

        // Sidebar order: keep the list in step when the sidebar itself is reordered.
        BuildNavOrderList();
        if (MainWindow.Instance is { } win)
        {
            win.NavOrderChanged += OnNavOrderChanged;
            Unloaded += (_, _) => win.NavOrderChanged -= OnNavOrderChanged;
        }
    }

    // ===== category chips =====

    /// A chip at the top: scroll its category to the top and put focus on its
    /// first setting, so a controller lands there too.
    private void Jump_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string name } chip || FindName(name) is not FrameworkElement cat) return;
        cat.StartBringIntoView(new BringIntoViewOptions { VerticalAlignmentRatio = 0, AnimationDesired = true });
        if (FocusManager.FindFirstFocusableElement(cat) is Control first)
            first.Focus(chip.FocusState == FocusState.Pointer ? FocusState.Programmatic : FocusState.Keyboard);
    }

    // ===== Appearance > Sidebar order =====

    private bool _navMoving; // our own Up / Down: we rebuild the list ourselves

    private void OnNavOrderChanged()
    {
        if (!_navMoving) BuildNavOrderList();
    }

    /// One row per sidebar page: icon, name, position, Up and Down buttons.
    /// focusTag / focusUp put focus back on the button just pressed (now on its
    /// new row), so a controller can keep pressing Cross to keep moving.
    private void BuildNavOrderList(string? focusTag = null, bool focusUp = false)
    {
        NavOrderList.Children.Clear();
        if (MainWindow.Instance is not { } win) return;
        var res = Application.Current.Resources;
        var entries = win.NavEntries;
        ResetNavButton.IsEnabled = !win.NavOrderIsDefault;
        Control? toFocus = null;

        for (int i = 0; i < entries.Count; i++)
        {
            var entry = entries[i];
            var row = new Grid
            {
                ColumnSpacing = 12,
                Padding = new Thickness(14, 6, 8, 6),
                CornerRadius = (CornerRadius)res["DxoRowRadius"],
                Background = (Brush)res["DxoSurface"],
            };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(24) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var pos = new TextBlock { Text = (i + 1).ToString(), Style = (Style)res["DxoMono"], Foreground = (Brush)res["DxoTextMuted"], VerticalAlignment = VerticalAlignment.Center };
            var icon = new FontIcon { Glyph = entry.Glyph, FontSize = 16 };
            var name = new TextBlock { Text = entry.Label, VerticalAlignment = VerticalAlignment.Center };
            Grid.SetColumn(icon, 1);
            Grid.SetColumn(name, 2);

            var up = MoveButton("\uE74A", "Up", $"Move {entry.Label} up", i > 0);
            var down = MoveButton("\uE74B", "Down", $"Move {entry.Label} down", i < entries.Count - 1);
            up.Click += (_, _) => MoveNav(entry.Tag, -1);
            down.Click += (_, _) => MoveNav(entry.Tag, +1);
            Grid.SetColumn(up, 3);
            Grid.SetColumn(down, 4);

            row.Children.Add(pos);
            row.Children.Add(icon);
            row.Children.Add(name);
            row.Children.Add(up);
            row.Children.Add(down);
            NavOrderList.Children.Add(row);

            if (entry.Tag == focusTag)
                toFocus = (focusUp ? up : down).IsEnabled ? (focusUp ? up : down) : (focusUp ? down : up);
        }
        toFocus?.Focus(FocusState.Keyboard);
    }

    private static Button MoveButton(string glyph, string text, string name, bool enabled)
    {
        var b = new Button
        {
            IsEnabled = enabled,
            Padding = new Thickness(10, 4, 12, 4),
            Content = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 6,
                Children =
                {
                    new FontIcon { Glyph = glyph, FontSize = 12 },
                    new TextBlock { Text = text, FontSize = 12.5 },
                },
            },
        };
        AutomationProperties.SetName(b, name);
        ToolTipService.SetToolTip(b, name);
        return b;
    }

    private void MoveNav(string tag, int delta)
    {
        if (MainWindow.Instance is not { } win) return;
        _navMoving = true;
        try { win.MoveNavItem(tag, delta); }
        finally { _navMoving = false; }
        BuildNavOrderList(tag, delta < 0);
    }

    private void ResetNav_Click(object sender, RoutedEventArgs e)
    {
        bool byPointer = ((Button)sender).FocusState == FocusState.Pointer;
        MainWindow.Instance?.ResetNavOrder(); // raises NavOrderChanged, which rebuilds the list
        // The reset button is now disabled: hand focus to the list so a controller isn't left nowhere.
        if (FocusManager.FindFirstFocusableElement(NavOrderList) is Control c)
            c.Focus(byPointer ? FocusState.Programmatic : FocusState.Keyboard);
    }

    private async void UnhideAll_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new ContentDialog
        {
            XamlRoot = XamlRoot,
            Title = "Unhide all controllers?",
            Content = "Games may see your controller twice while DXO is running until it hides it again.",
            PrimaryButtonText = "Unhide all",
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Close,
        };
        if (await dlg.ShowAsync() != ContentDialogResult.Primary) return;
        if (!File.Exists(HidHideCli)) return;
        // Turning cloaking off is the "unhide everything" switch; DXO turns it back on at next connect.
        Process.Start(new ProcessStartInfo(HidHideCli, "--cloak-off") { CreateNoWindow = true, UseShellExecute = false });
    }

    private void Tray_Toggled(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        App.Settings.CloseToTray = CloseToggle.IsOn;
        App.Settings.MinimizeToTray = MinToggle.IsOn;
        App.Settings.Save();
    }

    /// Closest offered choice to a saved value.
    private static int ScaleIndex(double v)
    {
        int best = 0;
        for (int i = 1; i < AppSettings.ScaleChoices.Length; i++)
            if (Math.Abs(AppSettings.ScaleChoices[i] - v) < Math.Abs(AppSettings.ScaleChoices[best] - v)) best = i;
        return best;
    }

    private void Scale_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_loading) return;
        double Pick(ComboBox b) => AppSettings.ScaleChoices[Math.Max(0, b.SelectedIndex)];
        App.Settings.WindowAnimationScale = Pick(WindowScaleBox);
        App.Settings.TransitionAnimationScale = Pick(TransitionScaleBox);
        App.Settings.AnimatorDurationScale = Pick(AnimatorScaleBox);
        App.Settings.Save();
    }

    private void Generic_Toggled(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        App.Settings.IncludeGeneric = GenericToggle.IsOn;
        App.Settings.Save();
        App.Engine?.SetIncludeGeneric(GenericToggle.IsOn);
    }

    private void LiveHold_Changed(object sender, Microsoft.UI.Xaml.Controls.Primitives.RangeBaseValueChangedEventArgs e)
    {
        if (LiveHoldText is null) return;
        LiveHoldText.Text = $"{LiveHoldSlider.Value:0.0} s";
        if (_loading) return;
        App.Settings.LiveHoldSeconds = Math.Round(LiveHoldSlider.Value, 1);
        App.Settings.Save();
    }

    private void Theme_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_loading || ThemeBox.SelectedIndex < 0) return;
        string theme = ThemeBox.SelectedIndex switch { 1 => "light", 2 => "system", _ => "dark" };
        if (theme == App.Settings.Theme) return;
        App.Settings.Theme = theme;
        App.Settings.Save();
        ThemeRestart.Visibility = Visibility.Visible; // a theme is applied when DXO starts
    }

    /// Start a fresh DXO, then close this one.
    private void ThemeRestart_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var exe = System.Environment.ProcessPath;
            if (exe is not null) System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(exe) { UseShellExecute = true, Arguments = "--restarted" });
        }
        catch (Exception ex) { App.LogCrash("Theme restart", ex); return; }
        (((App)Application.Current).MainWindowRef as MainWindow)?.ExitApp();
    }

    private void Nav_Toggled(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        App.Settings.ControllerNavigation = NavToggle.IsOn;
        App.Settings.Save();
    }

    private void Chord_Toggled(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        App.Settings.SystemChords = ChordToggle.IsOn;
        App.Settings.Save();
        App.Engine?.SetChords(ChordToggle.IsOn);
    }

    private void Keyboard_Toggled(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        App.Settings.OnScreenKeyboard = KeyboardToggle.IsOn;
        App.Settings.Save();
        App.Engine?.SetOskEnabled(KeyboardToggle.IsOn);
    }

    // Games page settings take effect the next time the Games page opens.
    private void TileSize_Changed(object sender, Microsoft.UI.Xaml.Controls.Primitives.RangeBaseValueChangedEventArgs e)
    {
        if (_loading) return;
        App.Settings.GameTileScale = e.NewValue / 100.0;
        App.Settings.Save();
    }

    private void GamesPage_Toggled(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        App.Settings.LivingBackdrop = LivingToggle.IsOn;
        App.Settings.AnimatedBackdrops = AnimatedToggle.IsOn;
        App.Settings.Save();
    }

    private void BackdropMode_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_loading) return;
        App.Settings.BackdropMode = (BackdropModeBox.SelectedItem as ComboBoxItem)?.Tag as string ?? "Pick";
        App.Settings.Save();
    }

    private void Online_Toggled(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        App.Settings.OnlineGameLookups = OnlineToggle.IsOn;
        App.Settings.Save();
    }

    private void Keys_LostFocus(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        string sgdb = SgdbKeyBox.Password.Trim(), rawg = RawgKeyBox.Password.Trim();
        if (sgdb == App.Settings.SteamGridDbKey && rawg == App.Settings.RawgKey) return;
        App.Settings.SteamGridDbKey = sgdb;
        App.Settings.RawgKey = rawg;
        App.Settings.Save();
    }

    private void WinKeyboard_Toggled(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        App.Settings.UseWindowsKeyboard = WinKeyboardToggle.IsOn;
        App.Settings.Save();
        App.Engine?.SetOskExternal(WinKeyboardToggle.IsOn);
    }

    private void KeyboardSize_Changed(object sender, Microsoft.UI.Xaml.Controls.Primitives.RangeBaseValueChangedEventArgs e)
    {
        if (_loading) return;
        App.Settings.KeyboardScale = e.NewValue / 100.0;
        App.Settings.Save(); // an open keyboard resizes on its next refresh
    }

    // Colours and badges: an open keyboard picks them up the next time it opens.
    private void KeyboardLook_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_loading) return;
        App.Settings.OverlayTheme = (KeyboardThemeBox.SelectedItem as ComboBoxItem)?.Tag as string ?? "App";
        App.Settings.KeyboardBadges = (KeyboardBadgesBox.SelectedItem as ComboBoxItem)?.Tag as string ?? "Auto";
        App.Settings.Save();
    }

    private void KeyboardAuto_Toggled(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        App.Settings.KeyboardAutoOpen = KeyboardAutoToggle.IsOn;
        App.Settings.Save(); // the keyboard watcher starts or stops on its next tick
    }

    // Quick menu size and position: an open menu moves on its next refresh.
    private void ShowQuickMenuSettings()
    {
        QuickMenuSizeSlider.Value = Math.Round(App.Settings.QuickMenuScale * 100);
        QuickMenuXSlider.Value = Math.Round(App.Settings.QuickMenuOffsetX * 100);
        QuickMenuYSlider.Value = Math.Round(App.Settings.QuickMenuOffsetY * 100);
    }

    private void QuickMenu_Changed(object sender, Microsoft.UI.Xaml.Controls.Primitives.RangeBaseValueChangedEventArgs e)
    {
        if (_loading) return;
        App.Settings.QuickMenuScale = QuickMenuSizeSlider.Value / 100.0;
        App.Settings.QuickMenuOffsetX = QuickMenuXSlider.Value / 100.0;
        App.Settings.QuickMenuOffsetY = QuickMenuYSlider.Value / 100.0;
        App.Settings.Save();
    }

    private void QuickMenuReset_Click(object sender, RoutedEventArgs e)
    {
        App.Settings.QuickMenuScale = 0.7;
        App.Settings.QuickMenuOffsetX = App.Settings.QuickMenuOffsetY = 0;
        App.Settings.Save();
        _loading = true;
        ShowQuickMenuSettings();
        _loading = false;
    }

    private void QuickMenuShow_Click(object sender, RoutedEventArgs e)
    {
        bool ok = App.Engine?.SetRadialOpen(true) ?? false;
        QuickMenuShowCard.Description = ok
            ? "The menu is open: point with a stick, Circle/B closes it."
            : "Connect a controller first.";
    }

    private void Battery_Toggled(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        App.Settings.LowBatteryWarning = BatteryToggle.IsOn;
        App.Settings.Save();
    }

    private void Start_Toggled(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        var err = Autostart.Set(StartToggle.IsOn);
        if (err is not null)
        {
            _loading = true;
            StartToggle.IsOn = Autostart.IsEnabled;
            _loading = false;
        }
        UpdateStartNote(err);
    }

    private void UpdateStartNote(string? error = null)
    {
        var res = Application.Current.Resources;
        if (error is not null)
        {
            StartNote.Text = "Couldn't change it: " + error;
            StartNote.Foreground = (Microsoft.UI.Xaml.Media.Brush)res["DxoDanger"];
            return;
        }
        StartNote.Foreground = (Microsoft.UI.Xaml.Media.Brush)res["DxoTextSecondary"];
        if (Autostart.HasTask) StartNote.Text = "Starts as administrator, so it can hide your controller from games.";
        else if (Autostart.HasRunKey) StartNote.Text = Autostart.IsElevated
            ? "Turn this off and on again to switch to the administrator startup (needed to hide your controller)."
            : "Starts without administrator rights, so your controller won't be hidden at sign-in. Turn this on while DXO runs as administrator to fix that.";
        else StartNote.Text = Autostart.IsElevated ? "" : "Tip: turn this on while DXO runs as administrator, so it can also hide your controller at sign-in.";
    }

    private async void RunSetup_Click(object sender, RoutedEventArgs e)
    {
        try { await SetupCheck.ShowAsync(XamlRoot); }
        catch (Exception ex) { App.LogCrash("RunSetup", ex); }
    }

    private void UpdateSource_LostFocus(object sender, RoutedEventArgs e)
    {
        App.Settings.UpdateSource = UpdateSourceBox.Text.Trim();
        App.Settings.Save();
    }

    private void UpdateToggle_Toggled(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        App.Settings.CheckUpdatesOnStart = UpdateToggle.IsOn;
        App.Settings.Save();
    }

    private async void CheckUpdates_Click(object sender, RoutedEventArgs e)
    {
        UpdateSource_LostFocus(sender, e);
        CheckButton.IsEnabled = false;
        UpdateCard.Description = "Checking...";
        try
        {
            var (rel, err) = await Updater.CheckAsync(App.Settings.UpdateSource);
            if (err is not null) UpdateCard.Description = err;
            else if (rel is null) UpdateCard.Description = $"You have the latest version ({App.Version}).";
            else
            {
                UpdateCard.Description = $"DXO {rel.Version} is available.";
                if (((App)Application.Current).MainWindowRef is MainWindow w) await w.OfferUpdate(rel);
            }
        }
        catch (Exception ex) { App.LogCrash("CheckUpdates", ex); UpdateCard.Description = "Couldn't check."; }
        finally { CheckButton.IsEnabled = true; }
    }

    private void OpenProfiles_Click(object sender, RoutedEventArgs e)
    {
        var dir = App.ProfilesDir;
        Directory.CreateDirectory(dir);
        Process.Start(new ProcessStartInfo("explorer.exe", $"\"{dir}\"") { UseShellExecute = true });
    }

    private void About_Click(object sender, RoutedEventArgs e) => MainWindow.NavigateTo("about");
}
