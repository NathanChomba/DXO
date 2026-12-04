using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Linq;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Automation.Provider;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Animation;
using Microsoft.UI.Composition;
using Microsoft.UI.Xaml.Hosting;
using System.Numerics;
using DXO.UI.Services;
using DXO.UI.ViewModels;
using DXO.UI.Views;
using Microsoft.UI.Windowing;

namespace DXO.UI;

public sealed partial class MainWindow : Window
{
    public DeviceViewModel Device => App.Device;

    private TrayIcon? _tray;
    private bool _exiting;

    public MainWindow()
    {
        InitializeComponent();
        Root.LayoutUpdated += (_, _) => PlaceRail(); // pad circles follow the Settings icon
        ExtendsContentIntoTitleBar = true;
        SetTitleBar(AppTitleBar);
        AppWindow.Resize(new Windows.Graphics.SizeInt32(1280, 800));

        string icon = System.IO.Path.Combine(AppContext.BaseDirectory, "dxo.ico");
        if (System.IO.File.Exists(icon)) AppWindow.SetIcon(icon);
        // White line art on Dark, a near-black copy on Light (Settings > Theme).
        string logo = System.IO.Path.Combine(AppContext.BaseDirectory,
            Application.Current.RequestedTheme == ApplicationTheme.Light ? "dxo-logo-dark.png" : "dxo-logo.png");
        if (System.IO.File.Exists(logo)) TitleLogo.Source = new Microsoft.UI.Xaml.Media.Imaging.BitmapImage(new Uri(logo));

        try
        {
            _tray = new TrayIcon(WinRT.Interop.WindowNative.GetWindowHandle(this), icon, "DXO");
            _tray.OpenRequested += ShowFromTray;
            _tray.ExitRequested += ExitApp;
        }
        catch (Exception ex) { App.LogCrash("Tray", ex); } // no tray: closing just closes

        AppWindow.Closing += OnClosing;
        AppWindow.Changed += OnWindowChanged;
        Closed += (_, _) => _tray?.Dispose();
    }

    // ================= tray =================

    private void OnClosing(AppWindow sender, AppWindowClosingEventArgs args)
    {
        if (_exiting || _tray is null || !App.Settings.CloseToTray) return;
        args.Cancel = true;
        HideToTray();
    }

    private void OnWindowChanged(AppWindow sender, AppWindowChangedEventArgs args)
    {
        if (_tray is not null && App.Settings.MinimizeToTray && sender.IsVisible &&
            sender.Presenter is OverlappedPresenter { State: OverlappedPresenterState.Minimized })
            HideToTray();

        // Pause the live-view polling whenever the window isn't actually on screen
        // (tray or minimised), including restores straight from the taskbar.
        bool onScreen = sender.IsVisible &&
            sender.Presenter is not OverlappedPresenter { State: OverlappedPresenterState.Minimized };
        if (App.Device is { } dev) dev.SetWindowVisible(onScreen);
    }

    private void HideToTray()
    {
        if (App.Device is { } dev) dev.SetWindowVisible(false);
        AppWindow.Hide();
        if (!App.Settings.TrayHintShown)
        {
            _tray?.ShowBalloon("DXO is still running", "Your controller keeps working. Click the DXO icon to open it, or right-click to exit.");
            App.Settings.TrayHintShown = true;
            App.Settings.Save();
        }
    }

    public void ShowFromTray()
    {
        if (AppWindow.Presenter is OverlappedPresenter { State: OverlappedPresenterState.Minimized } p) p.Restore();
        AppWindow.Show();
        Activate();
        if (App.Device is { } dev) dev.SetWindowVisible(true);
    }

    /// PS + L3 chord: pull DXO up from the tray, or tuck it back.
    public void ToggleWindow()
    {
        if (AppWindow.IsVisible) HideToTray();
        else ShowFromTray();
    }

    /// Really quit: close the window for good (App disposes the engine, which unhides the pad).
    public void ExitApp()
    {
        _exiting = true;
        Close();
    }

    public void SetTrayTip(string tip) => _tray?.SetTip(tip);

    /// Games > "Game profiles": which profile each game switches to.
    public void ShowGameProfiles() => NavigateFrame(typeof(GamesPage));
    /// ...and back to the library.
    public void ShowLibrary() => NavigateFrame(typeof(LibraryPage));

    /// A Windows notification from the tray icon (works while the window is hidden).
    public void ShowTrayMessage(string title, string text) => _tray?.ShowBalloon(title, text);

    /// Called by App once App.Device exists, so x:Bind sees a non-null source.
    public void Start()
    {
        Bindings.Update();
        Device.PropertyChanged += OnDeviceChanged;
        Device.PadsChanged += OnPadsChanged;
        Device.WindowToggleRequested += ToggleWindow;
        Device.LowBattery += OnLowBattery;
        InitNavOrder(); // the player's sidebar order (MainWindow.NavOrder.cs)
        Select("home");
        VersionText.Text = $"v{App.Version}";
        ShowDriverStatus();
        Root.Loaded += OnFirstShown;

        // Drive DXO with the controller while its window is in front.
        _nav = new ControllerNavigator(this, DispatcherQueue);
        Activated += (_, e) => _nav?.SetWindowActive(e.WindowActivationState != WindowActivationState.Deactivated);
    }

    private ControllerNavigator? _nav;

    /// Status bar: the two drivers DXO needs. Green only when really installed.
    public void ShowDriverStatus()
    {
        var ok = (Microsoft.UI.Xaml.Media.Brush)Application.Current.Resources["DxoSuccess"];
        var warn = (Microsoft.UI.Xaml.Media.Brush)Application.Current.Resources["DxoWarning"];
        bool vigem = SetupCheck.VigemInstalled, hidhide = SetupCheck.HidHideInstalled;
        VigemDot.Fill = vigem ? ok : warn;
        VigemStatus.Text = vigem ? "ViGEmBus ready" : "ViGEmBus missing";
        HidHideDot.Fill = hidhide ? ok : warn;
        HidHideStatus.Text = hidhide ? "HidHide ready" : "HidHide missing";
        EngineStatus.Text = App.Engine is null ? "Engine not running" : "Engine running";
    }

    /// Once the window is on screen: first-run setup, then the update check.
    private async void OnFirstShown(object sender, RoutedEventArgs e)
    {
        Root.Loaded -= OnFirstShown;
        try
        {
            if (!App.Settings.SetupDone)
            {
                await System.Threading.Tasks.Task.Delay(1500); // give a plugged-in controller time to show up
                await SetupCheck.ShowAsync(Root.XamlRoot);
            }
            if (App.Settings.CheckUpdatesOnStart && App.Settings.UpdateSource.Length > 0)
            {
                var (rel, _) = await Updater.CheckAsync(App.Settings.UpdateSource);
                if (rel is not null && rel.Version != App.Settings.UpdateDismissed) await OfferUpdate(rel);
            }
        }
        catch (Exception ex) { App.LogCrash("OnFirstShown", ex); }
    }

    /// "DXO 0.3.0 is out": Download opens the link in the browser; Later skips this version.
    public async System.Threading.Tasks.Task OfferUpdate(Updater.Release rel)
    {
        var d = new ContentDialog
        {
            XamlRoot = Root.XamlRoot,
            Title = $"DXO {rel.Version} is available",
            Content = new ScrollViewer
            {
                MaxHeight = 320,
                Content = new TextBlock
                {
                    Text = $"You have {App.Version}." + (rel.Notes.Length > 0 ? "\n\n" + rel.Notes : ""),
                    TextWrapping = TextWrapping.Wrap,
                },
            },
            PrimaryButtonText = rel.Url.Length > 0 ? "Download" : "",
            CloseButtonText = "Later",
            DefaultButton = ContentDialogButton.Primary,
        };
        if (await d.ShowAsync() == ContentDialogResult.Primary) SetupCheck.Open(rel.Url);
        else { App.Settings.UpdateDismissed = rel.Version; App.Settings.Save(); }
    }

    /// A Windows notification (from the tray icon) before a controller dies mid-game.
    private void OnLowBattery(string name, int percent, bool veryLow)
    {
        if (!App.Settings.LowBatteryWarning) return;
        _tray?.ShowBalloon(
            veryLow ? $"{name}: battery very low ({percent}%)" : $"{name}: battery low ({percent}%)",
            veryLow ? "It will switch off soon. Plug it in to keep playing." : "Plug it in when you get a moment.");
    }

    private void OnDeviceChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(DeviceViewModel.Connected) or nameof(DeviceViewModel.DeviceName) or nameof(DeviceViewModel.ProfileName))
            SetTrayTip(Device.Connected ? $"DXO: {Device.DeviceName} ({Device.ProfileName})" : "DXO: no controller");
    }

    // ================= sidebar pad circles + their panel =================

    private PadViewModel? _cardPad;
    private FrameworkElement? _cardPill;
    private Storyboard? _cardAnim;
    private bool _cardOpen, _cardLoading;

    /// Line the pad circles up with the Settings icon: just above it, same column.
    private void PlaceRail()
    {
        if (Nav.SettingsItem is not FrameworkElement s || s.ActualHeight <= 0 || Root.ActualHeight <= 0) return;
        var at = s.TransformToVisual(Root).TransformPoint(new Windows.Foundation.Point(0, 0));
        double bottom = Math.Max(0, Math.Round(Root.ActualHeight - at.Y + 4));
        // The rail is 56 wide (circles plus their badges), centred on the Settings icon.
        var m = new Thickness(Math.Max(0, Math.Round(at.X + s.ActualWidth / 2 - PadRail.Width / 2)), 0, 0, bottom);
        if (PadRail.Margin != m) PadRail.Margin = m; // only on a real change: this runs from LayoutUpdated
    }

    /// The selected controller changed (or one came or went): pages show
    /// per-controller data, so reload the one on screen.
    private int _shownSlot = -1;

    private void OnPadsChanged()
    {
        if (_cardOpen && _cardPad is not null && !Device.Pads.Contains(_cardPad)) CloseCard(); // unplugged
        // Only reload when the controller the pages show actually changed.
        int slot = App.Engine?.SelectedPad ?? -1;
        if (slot == _shownSlot) return;
        _shownSlot = slot;
        ReloadPage();
    }

    private void ReloadPage()
    {
        if (ContentFrame.Content is ProfileEditorPage editor) { editor.ReloadInner(); return; }
        if (ContentFrame.Content is ControllersPage hub) { hub.ReloadInner(); return; }
        if (ContentFrame.CurrentSourcePageType is Type t && t != typeof(HomePage) && t != typeof(SettingsPage) && t != typeof(ControllersPage) &&
            t != typeof(AboutPage) && t != typeof(GamesPage) && t != typeof(ProfilesPage) &&
            t != typeof(LibraryPage) && t != typeof(ChordsPage))
        {
            NavigateFrame(t);
            ContentFrame.BackStack.Clear();
        }
    }

    private void Circle_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement pill || pill.DataContext is not PadViewModel pad) return;
        if (_cardOpen && _cardPad == pad) { CloseCard(); return; }
        Device.SelectPad(pad.Slot); // pages now follow this controller
        OpenCard(pad, pill);
    }

    private void Pair_Click(object sender, RoutedEventArgs e)
    {
        try { Process.Start(new ProcessStartInfo("ms-settings:bluetooth") { UseShellExecute = true }); }
        catch (Exception ex) { App.LogCrash("Open Bluetooth settings", ex); }
    }

    private void FillCard(PadViewModel pad)
    {
        _cardLoading = true;
        CardName.Text = pad.Name;
        CardPlayer.Text = $"{pad.PlayerText} · {pad.KindText}";
        CardBattery.Text = pad.BatteryPercentText;
        CardBatteryNote.Text = pad.BatteryNote;
        CardBattery.Foreground = CardBatteryNote.Foreground = CardBatteryIcon.Foreground = pad.BatteryBrush;
        CardBatteryIcon.Glyph = pad.Charging ? "\uE83E" : pad.BatteryLow ? "\uE851" : "\uE83F";
        CardSlotBox.SelectedIndex = Math.Clamp(pad.Slot, 0, 3);
        CardPowerOff.IsEnabled = pad.Bluetooth;
        CardPowerNote.Text = pad.Bluetooth ? "Switches the controller off now" : "Bluetooth only: unplug a USB pad";
        CardHideNote.Text = SetupCheck.HidHideInstalled ? "HidHide ready" : "HidHide isn't installed";
        CardHideNote.Foreground = (Microsoft.UI.Xaml.Media.Brush)Application.Current.Resources[SetupCheck.HidHideInstalled ? "DxoSuccess" : "DxoWarning"];
        CardLinkIcon.Glyph = pad.TransportGlyph;
        CardLink.Text = pad.TransportText;
        CardRate.Text = pad.RateText;
        CardTarget.Text = pad.GamesSee;
        var ctl = App.Engine is { } eng ? ControllerModel.FromJson(eng.ControllerJson(pad.Slot)) : null;
        CardNameBox.Text = string.IsNullOrEmpty(ctl?.Name) ? pad.Name : ctl.Name;
        CardTargetBox.SelectedIndex = ctl is null ? (pad.Target switch { 2 => 1, 0 => 2, _ => 0 }) : ControllerModel.TargetIndex(ctl.Target);
        CardHide.IsOn = ctl?.HidePhysical ?? pad.Hidden;
        CardHide.IsEnabled = CardTargetBox.SelectedIndex != 2; // hiding only matters with a virtual pad
        var names = ProfileStore.All().Select(p => p.Model.Name).ToList();
        if (!names.Contains(pad.Profile)) names.Insert(0, pad.Profile);
        CardProfile.ItemsSource = names;
        CardProfile.SelectedItem = pad.Profile;
        CardReconnectText.Text = "Reconnect";
        CardReconnect.IsEnabled = true;
        string lb = ctl?.Lightbar ?? "";
        CardLightBox.SelectedIndex = lb.Length == 0 ? 0 : lb.Equals("profile", StringComparison.OrdinalIgnoreCase) ? 1 : 2;
        int idle = Array.IndexOf(IdleMinutes, ctl?.IdleDisconnectMin ?? 0u);
        CardIdleBox.SelectedIndex = idle < 0 ? 0 : idle;
        ShowCardLight(ctl, pad);
        _cardLoading = false;
    }

    private static readonly uint[] IdleMinutes = { 0, 5, 10, 15, 30, 60 };
    private Windows.UI.Color _cardShownLight;

    private void ShowCardLight(ControllerModel? ctl, PadViewModel pad)
    {
        var colour = ControllerModel.LightColour(ctl, pad.Slot, pad.Profile);
        _cardShownLight = colour;
        CardColorSwatch.Background = new SolidColorBrush(colour);
        CardDot.Fill = new SolidColorBrush(colour);
        CardColorPicker.Color = colour;
    }

    private void CardLight_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_cardLoading || _cardPad is null) return;
        string value = CardLightBox.SelectedIndex switch
        {
            1 => "profile",
            2 => ControllerModel.Hex(CardColorPicker.Color),
            _ => "",
        };
        UpdateController(c => c.Lightbar = value);
        RefreshCardLight();
    }

    /// A colour picked in the flyout becomes this controller's own colour.
    private void CardColorFlyout_Closed(object? sender, object e)
    {
        if (_cardPad is null || CardColorPicker.Color == _cardShownLight) return; // opened and closed without picking
        var hex = ControllerModel.Hex(CardColorPicker.Color);
        UpdateController(c => c.Lightbar = hex);
        _cardLoading = true;
        CardLightBox.SelectedIndex = 2;
        _cardLoading = false;
        RefreshCardLight();
    }

    private void RefreshCardLight()
    {
        if (_cardPad is null || App.Engine is not { } eng) return;
        _cardLoading = true;
        ShowCardLight(ControllerModel.FromJson(eng.ControllerJson(_cardPad.Slot)), _cardPad);
        _cardLoading = false;
    }

    private void CardIdle_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_cardLoading || _cardPad is null || CardIdleBox.SelectedIndex < 0) return;
        uint min = IdleMinutes[CardIdleBox.SelectedIndex];
        UpdateController(c => c.IdleDisconnectMin = min);
    }

    private RectangleClip? _clip;
    private Rect4 _pillRect;   // the pill's box inside the card, where the reveal starts and ends

    private readonly record struct Rect4(float L, float T, float R, float B);

    private Rect4 Full() => new(0, 0, (float)Island.ActualWidth, (float)Island.ActualHeight);

    /// Circle and panel share one corner radius: Windows can animate a
    /// clip's edges but not its corner rounding.
    private const float CornerR = 16;

    private void OpenCard(PadViewModel pad, FrameworkElement pill)
    {
        _cardPad?.SetOpen(false);
        _cardPad = pad;
        _cardPill = pill;
        pad.SetOpen(true);
        FillCard(pad);
        CardMore.IsExpanded = false;

        // Clip down to the circle BEFORE showing the layer, so the first frame is the circle.
        var visual = ElementCompositionPreview.GetElementVisual(Island);
        _clip ??= visual.Compositor.CreateRectangleClip();
        visual.Clip = _clip;
        SetClip(new Rect4(0, 0, 1, 1), CornerR);
        IslandContent.Opacity = 0;
        IslandScrim.Opacity = 0;

        IslandLayer.Visibility = Visibility.Visible;
        Island.UpdateLayout(); // now its height is known
        PlaceCard();
        SetClip(_pillRect, CornerR);
        _cardOpen = true;
        Animate(open: true);
        CardProfile.Focus(FocusState.Programmatic);
    }

    /// Panel to the right of its circle, bottom edges roughly level, kept on screen.
    /// From a wider anchor (the Profiles strip) with no room on the right, it drops below instead.
    private void PlaceCard()
    {
        if (_cardPill is null) return;
        var at = _cardPill.TransformToVisual(Root).TransformPoint(new Windows.Foundation.Point(0, 0));
        double w = Island.ActualWidth, h = Island.ActualHeight;
        double aw = _cardPill.ActualWidth, ah = _cardPill.ActualHeight;
        double left, top;
        if (at.X + aw + 14 + w <= Root.ActualWidth - 8)
        {
            left = at.X + aw + 14;
            top = at.Y + ah + 8 - h;
        }
        else
        {
            left = Math.Max(8, Math.Min(at.X, Root.ActualWidth - w - 8));
            top = at.Y + ah + 8;
        }
        top = Math.Max(40, Math.Min(top, Root.ActualHeight - h - 8));
        Canvas.SetLeft(Island, left);
        Canvas.SetTop(Island, top);
        _pillRect = new Rect4((float)(at.X - left), (float)(at.Y - top), (float)(at.X - left + aw), (float)(at.Y - top + ah));
    }

    /// "More" opened or closed: keep the panel on screen and level with its circle.
    private void Island_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (_cardOpen) PlaceCard();
    }

    private void CardClose_Click(object sender, RoutedEventArgs e) => CloseCard();

    /// Player slot: move this pad there; a pad already in it takes this one's place.
    private void CardSlot_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_cardLoading || _cardPad is null || CardSlotBox.SelectedIndex < 0 || CardSlotBox.SelectedIndex == _cardPad.Slot) return;
        App.Engine?.MoveToSlot(_cardPad.Slot, CardSlotBox.SelectedIndex);
        CloseCard(); // both pads reconnect into their new slots; their circles move
    }

    private void CardPowerOff_Click(object sender, RoutedEventArgs e)
    {
        if (_cardPad is null || !_cardPad.Bluetooth) return;
        App.Engine?.PowerOff(_cardPad.Slot);
        CloseCard();
    }

    /// Which one is this? A short rumble and two light flashes on that pad only.
    private async void CardIdentify_Click(object sender, RoutedEventArgs e)
    {
        if (_cardPad is null) return;
        try
        {
            Device.SelectPad(_cardPad.Slot);
            Device.SetLightbar(Microsoft.UI.Colors.White);
            Device.SetRumble(160, 160);
            await System.Threading.Tasks.Task.Delay(220);
            Device.SetRumble(0, 0);
            Device.SetLightbar(Microsoft.UI.Colors.Black);
            await System.Threading.Tasks.Task.Delay(160);
            Device.SetLightbar(Microsoft.UI.Colors.White);
            await System.Threading.Tasks.Task.Delay(220);
        }
        finally { Device.UseProfileOutput(); } // back to the profile's own light and rumble
    }

    private void CloseCard()
    {
        if (!_cardOpen) return;
        _cardOpen = false;
        _cardPad?.SetOpen(false);
        // Clip back on (it comes off once the panel is open, so "More" can grow freely).
        var visual = ElementCompositionPreview.GetElementVisual(Island);
        if (_clip is not null) { visual.Clip = _clip; SetClip(Full(), CornerR); }
        Animate(open: false);
        _cardPill?.Focus(FocusState.Programmatic);
    }

    private void SetClip(Rect4 r, float radius)
    {
        if (_clip is null) return;
        (_clip.Left, _clip.Top, _clip.Right, _clip.Bottom) = (r.L, r.T, r.R, r.B);
        var v = new Vector2(radius, radius);
        _clip.TopLeftRadius = _clip.TopRightRadius = _clip.BottomRightRadius = _clip.BottomLeftRadius = v;
    }

    /// Opening: a rounded window grows from the pill's exact shape to the full
    /// card (the card itself never stretches, so text stays crisp), then the
    /// contents fade up. Closing: contents go first, then it shrinks back.
    private void Animate(bool open)
    {
        if (_clip is null) return;
        var comp = _clip.Compositor;
        var full = Full();
        var (from, to) = open ? (_pillRect, full) : (full, _pillRect);
        var ease = open
            ? comp.CreateCubicBezierEasingFunction(new Vector2(0.16f, 1f), new Vector2(0.3f, 1f))   // fast start, soft landing
            : comp.CreateCubicBezierEasingFunction(new Vector2(0.5f, 0f), new Vector2(0.75f, 0.2f)); // gentle pull-in
        double kWin = App.Settings.WindowAnimationScale, kFade = App.Settings.AnimatorDurationScale;
        if (kWin <= 0)
        {
            // Animations off: jump straight to the end state.
            SetClip(to, CornerR);
            IslandScrim.Opacity = IslandContent.Opacity = open ? 1 : 0;
            if (!open) IslandLayer.Visibility = Visibility.Collapsed;
            else ElementCompositionPreview.GetElementVisual(Island).Clip = null;
            return;
        }
        var dur = TimeSpan.FromMilliseconds(Math.Max(1, (open ? 460 : 240) * kWin));
        var delay = TimeSpan.FromMilliseconds((open ? 0 : 70) * kWin);

        ScalarKeyFrameAnimation Scalar(float a, float b)
        {
            var an = comp.CreateScalarKeyFrameAnimation();
            an.InsertKeyFrame(0f, a);
            an.InsertKeyFrame(1f, b, ease);
            an.Duration = dur;
            an.DelayTime = delay;
            an.DelayBehavior = AnimationDelayBehavior.SetInitialValueBeforeDelay;
            return an;
        }

        var batch = comp.CreateScopedBatch(CompositionBatchTypes.Animation);
        _clip.StartAnimation("Left", Scalar(from.L, to.L));
        _clip.StartAnimation("Top", Scalar(from.T, to.T));
        _clip.StartAnimation("Right", Scalar(from.R, to.R));
        _clip.StartAnimation("Bottom", Scalar(from.B, to.B));
        batch.End();
        batch.Completed += (_, _) =>
        {
            DispatcherQueue.TryEnqueue(() =>
            {
                if (!_cardOpen) IslandLayer.Visibility = Visibility.Collapsed;
                else ElementCompositionPreview.GetElementVisual(Island).Clip = null; // open: let "More" grow
            });
        };

        // Scrim and contents: plain XAML opacity fades.
        _cardAnim?.Stop();
        var sb = new Storyboard();
        void Fade(UIElement target, double to, int ms, int beginMs)
        {
            if (kFade <= 0) { target.Opacity = to; return; }
            var a = new DoubleAnimation
            {
                // Length follows the animator scale; the start waits for the card (window scale).
                From = target.Opacity, To = to, Duration = TimeSpan.FromMilliseconds(Math.Max(1, ms * kFade)),
                BeginTime = TimeSpan.FromMilliseconds(beginMs * kWin), EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
            };
            Storyboard.SetTarget(a, target);
            Storyboard.SetTargetProperty(a, "Opacity");
            sb.Children.Add(a);
        }
        Fade(IslandScrim, open ? 1 : 0, open ? 280 : 220, 0);
        Fade(IslandContent, open ? 1 : 0, open ? 220 : 80, open ? 200 : 0);
        _cardAnim = sb;
        sb.Begin();
    }

    private void Scrim_Tapped(object sender, TappedRoutedEventArgs e) => CloseCard();

    private void Root_KeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key == Windows.System.VirtualKey.Escape && Services.LiveInput.IsLive) { Services.LiveInput.Stop(); e.Handled = true; return; }
        if (e.Key == Windows.System.VirtualKey.Escape && _cardOpen) { CloseCard(); e.Handled = true; }
    }

    /// Read-modify-write this controller's saved settings.
    private void UpdateController(Action<ControllerModel> change)
    {
        if (_cardPad is null || App.Engine is not { } eng) return;
        var c = ControllerModel.FromJson(eng.ControllerJson(_cardPad.Slot));
        if (c is null) return;
        change(c);
        eng.SetControllerJson(_cardPad.Slot, c.ToJson());
        _cardPad.LightStale = true;
        Device.RefreshPads(eng);
    }

    private void CommitName()
    {
        if (_cardLoading || _cardPad is null) return;
        var name = CardNameBox.Text.Trim();
        if (name.Length == 0 || name == _cardPad.Name) return;
        UpdateController(c => c.Name = name);
        CardName.Text = name;
    }

    private void CardNameBox_KeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key != Windows.System.VirtualKey.Enter) return;
        CommitName();
        e.Handled = true;
    }

    private void CardNameBox_LostFocus(object sender, RoutedEventArgs e) => CommitName();

    private void CardTarget_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_cardLoading || _cardPad is null || CardTargetBox.SelectedIndex < 0) return;
        var target = ControllerModel.TargetName(CardTargetBox.SelectedIndex);
        UpdateController(c => c.Target = target); // that pad reconnects as the new device
        CardHide.IsEnabled = CardTargetBox.SelectedIndex != 2;
        CardTarget.Text = CardTargetBox.SelectedIndex switch { 1 => "DualShock 4", 2 => "Your real controller", _ => "Xbox 360" };
    }

    private void CardHide_Toggled(object sender, RoutedEventArgs e)
    {
        if (_cardLoading || _cardPad is null) return;
        Device.SelectPad(_cardPad.Slot);
        UpdateController(c => c.HidePhysical = CardHide.IsOn); // reconnects that pad with the new setup
    }

    private void CardProfile_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_cardLoading || _cardPad is null || CardProfile.SelectedItem is not string name || name == _cardPad.Profile) return;
        var entry = ProfileStore.All().FirstOrDefault(p => p.Model.Name == name);
        if (entry.Model is null) return;
        Device.SelectPad(_cardPad.Slot);
        if (App.Engine?.SetActiveProfileJson(entry.Model.ToJson()) == true)
        {
            _cardPad.Profile = name;
            ReloadPage(); // the page on screen shows this pad's settings
        }
    }

    private async void CardReconnect_Click(object sender, RoutedEventArgs e)
    {
        if (_cardPad is null) return;
        Device.SelectPad(_cardPad.Slot);
        App.Engine?.Reconnect();
        CardReconnect.IsEnabled = false;
        CardReconnectText.Text = "Reconnecting...";
        await System.Threading.Tasks.Task.Delay(2500); // unhide, restart, hide again
        CardReconnectText.Text = "Reconnect";
        CardReconnect.IsEnabled = true;
    }

    private void CardOpen_Click(object sender, RoutedEventArgs e)
    {
        if (_cardPad is not null) Device.SelectPad(_cardPad.Slot);
        CloseCard();
        ControllersPage.LastTab = "overview";
        Select("controller");
        if (ContentFrame.Content is ControllersPage hub) hub.ShowTab("overview"); // already there: show the overview
    }

    /// Lets pages jump to another page by nav tag, e.g. Home's quick-action tiles.
    public static void NavigateTo(string tag) =>
        ((MainWindow?)((App)Application.Current).MainWindowRef)?.Select(tag);

    public void OpenSettings() => Nav.SelectedItem = Nav.SettingsItem;

    // ===== Profiles page: its own controller strip replaces the top bar =====

    private bool _topHidden;

    /// Profiles draws its own controller strip, so the global bar is removed
    /// while it's on screen. Done instantly at the page switch — hidden under
    /// the page transition — so there's no mid-animation layout jump.
    public void SetTopBarHidden(bool hidden)
    {
        if (_topHidden == hidden) return;
        _topHidden = hidden;
        TopBar.Opacity = 1;
        TopBar.Visibility = hidden ? Visibility.Collapsed : Visibility.Visible;
    }

    /// Open the controller card anchored to a pill in the Profiles strip
    /// (double-click). Mirrors clicking a pill in the top bar.
    public void OpenControllerCard(PadViewModel pad, FrameworkElement anchor)
    {
        if (_cardOpen && _cardPad == pad) { CloseCard(); return; }
        Device.SelectPad(pad.Slot);
        OpenCard(pad, anchor);
    }

    // ===== controller navigation: actions the ControllerNavigator calls =====

    /// Move keyboard/gamepad focus. The first press with nothing focused just
    /// grabs focus so you can see where you are.
    public void NavDirection(FocusNavigationDirection dir)
    {
        if (NavMoveDirection(dir)) return; // moving a sidebar icon
        if (EnsureFocus()) return;
        // A focused slider or number box eats the along-axis direction to change
        // its value; the cross-axis direction falls through and moves focus off it.
        var focused = FocusManager.GetFocusedElement(Root.XamlRoot);
        if (focused is Slider s && AdjustSlider(s, dir)) return;
        if (focused is DependencyObject d && FindParent<NumberBox>(d) is NumberBox nb && AdjustNumberBox(nb, dir)) return;
        FocusManager.TryMoveFocus(dir, new FindNextElementOptions { SearchRoot = Root });
    }

    /// Nudge a focused slider. Returns true if it handled this direction (so
    /// focus stays put); false lets the press move focus away instead.
    private static bool AdjustSlider(Slider s, FocusNavigationDirection dir)
    {
        bool along = s.Orientation == Orientation.Horizontal
            ? dir is FocusNavigationDirection.Left or FocusNavigationDirection.Right
            : dir is FocusNavigationDirection.Up or FocusNavigationDirection.Down;
        if (!along) return false;

        double range = s.Maximum - s.Minimum;
        if (range <= 0) return true;
        bool up = dir is FocusNavigationDirection.Right or FocusNavigationDirection.Up;
        double sf = s.StepFrequency > 0 ? s.StepFrequency : range / 100;
        double step = Math.Max(sf, range / 20); // ~20 presses end to end feels right on a pad
        double v = s.Value + (up ? step : -step);
        v = s.Minimum + Math.Round((v - s.Minimum) / sf) * sf; // snap to the slider's own increments
        s.Value = Math.Clamp(v, s.Minimum, s.Maximum);
        return true;
    }

    /// Left/Right on a number box (macro timings, the CemuHook port) steps its
    /// value like a slider; holding the direction repeats. Up/Down move on.
    private static bool AdjustNumberBox(NumberBox nb, FocusNavigationDirection dir)
    {
        if (dir is not (FocusNavigationDirection.Left or FocusNavigationDirection.Right)) return false;
        if (!nb.IsEnabled) return true;
        double step = nb.SmallChange > 0 ? nb.SmallChange : 1;
        double v = double.IsNaN(nb.Value) ? (double.IsInfinity(nb.Minimum) ? 0 : nb.Minimum) : nb.Value;
        v += dir == FocusNavigationDirection.Right ? step : -step;
        nb.Value = Math.Clamp(v, nb.Minimum, nb.Maximum);
        return true;
    }

    private static T? FindParent<T>(DependencyObject? d) where T : DependencyObject
    {
        while (d is not null and not T) d = VisualTreeHelper.GetParent(d);
        return d as T;
    }

    private static bool IsInside(DependencyObject? d, DependencyObject ancestor)
    {
        while (d is not null && !ReferenceEquals(d, ancestor)) d = VisualTreeHelper.GetParent(d);
        return d is not null;
    }

    /// Nothing highlighted yet: grab focus (where you last were on this page,
    /// else the first control) so the player can see where they are.
    private bool EnsureFocus()
    {
        if (FocusManager.GetFocusedElement(Root.XamlRoot) is Control) return false;
        if (FocusContent()) return true;
        if (FocusManager.FindFirstFocusableElement(Root) is Control c) { c.Focus(FocusState.Keyboard); return true; }
        return false;
    }

    // ===== focus memory: each page remembers where you were =====

    private readonly Dictionary<string, (string Name, int Index)> _focusMemory = new();

    /// Page (and Profiles tab) on screen, as a key for the focus memory.
    private string FocusKey() =>
        (ContentFrame.CurrentSourcePageType?.Name ?? "") +
        (ContentFrame.Content is ProfileEditorPage ? ":" + ProfileEditorPage.LastTab :
         ContentFrame.Content is ControllersPage ? ":" + ControllersPage.LastTab : "");

    /// Every control in the page that focus can land on, in visual-tree order.
    private static void CollectFocusable(DependencyObject root, List<Control> into)
    {
        int n = VisualTreeHelper.GetChildrenCount(root);
        for (int i = 0; i < n; i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is UIElement { Visibility: Visibility.Collapsed }) continue;
            if (child is Control c && c.IsTabStop && c.IsEnabled && c.ActualWidth > 0 && c is not (Page or Frame or ScrollViewer))
                into.Add(c);
            CollectFocusable(child, into);
        }
    }

    /// Note where focus is on the page that's about to go away.
    public void RememberFocus()
    {
        if (Root.XamlRoot is null) return;
        if (FocusManager.GetFocusedElement(Root.XamlRoot) is not Control c || !IsInside(c, ContentFrame)) return;
        var all = new List<Control>();
        CollectFocusable(ContentFrame, all);
        _focusMemory[FocusKey()] = (c.Name ?? "", all.IndexOf(c));
    }

    /// Put focus back where it was on this page, else on its first control.
    private bool FocusContent()
    {
        var all = new List<Control>();
        CollectFocusable(ContentFrame, all);
        if (all.Count == 0) return false;
        Control? target = null;
        if (_focusMemory.TryGetValue(FocusKey(), out var m))
        {
            if (m.Name.Length > 0) target = all.FirstOrDefault(x => x.Name == m.Name);
            if (target is null && m.Index >= 0 && m.Index < all.Count) target = all[m.Index];
        }
        return (target ?? all[0]).Focus(FocusState.Keyboard);
    }

    /// A page (or Profiles tab) just came on screen. If the player is driving
    /// with the controller and focus was on the page that went away, land on
    /// the new page instead of nowhere. Focus sitting in the menu is left alone.
    public void RestoreFocusWhenLoaded(FrameworkElement page)
    {
        if (_nav?.UsingPad != true) return;
        void go()
        {
            DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () =>
            {
                if (Root.XamlRoot is null || _nav is not { UsingPad: true }) return;
                if (FocusManager.GetFocusedElement(Root.XamlRoot) is Control cur && cur.FocusState != FocusState.Unfocused) return;
                FocusContent();
            });
        }
        if (page.IsLoaded) { go(); return; }
        RoutedEventHandler? once = null;
        once = (_, _) => { page.Loaded -= once; go(); };
        page.Loaded += once;
    }

    /// Is any control highlighted right now?
    public bool NavHasFocus => Root.XamlRoot is not null && FocusManager.GetFocusedElement(Root.XamlRoot) is Control;

    /// Show or hide the "press a direction to start" cue.
    public void NavSetCue(bool show)
    {
        var v = show ? Visibility.Visible : Visibility.Collapsed;
        if (NavCue.Visibility != v) NavCue.Visibility = v;
    }

    /// Cross / A: activate the focused control (button, toggle, list item, combo).
    public void NavActivate()
    {
        if (EndNavMove()) return; // Cross: done moving a sidebar icon
        if (FocusManager.GetFocusedElement(Root.XamlRoot) is not FrameworkElement el) return;
        // Cross on a game tile opens its details.
        if (ContentFrame.Content is LibraryPage games && games.ActivateFocused(el)) return;
        // Cross on a text box: bring up the on-screen keyboard to type into it.
        if (el is TextBox or PasswordBox or RichEditBox)
        {
            if (App.Settings.OnScreenKeyboard) App.Engine?.SetOskOpen(true);
            return;
        }
        var peer = FrameworkElementAutomationPeer.FromElement(el) ?? FrameworkElementAutomationPeer.CreatePeerForElement(el);
        if (peer is null) return;
        if (peer.GetPattern(PatternInterface.Invoke) is IInvokeProvider inv) inv.Invoke();
        else if (peer.GetPattern(PatternInterface.Toggle) is IToggleProvider tog) tog.Toggle();
        else if (peer.GetPattern(PatternInterface.SelectionItem) is ISelectionItemProvider sel) sel.Select();
        else if (peer.GetPattern(PatternInterface.ExpandCollapse) is IExpandCollapseProvider ec)
        {
            if (ec.ExpandCollapseState == ExpandCollapseState.Expanded) ec.Collapse(); else ec.Expand();
        }
    }

    /// Circle / B: close the controller card, else bounce focus to the menu.
    public void NavBack()
    {
        if (EndNavMove()) return; // Circle: done moving a sidebar icon
        if (_cardOpen) { CloseCard(); return; }
        if (ContentFrame.Content is LibraryPage games && games.CloseDetails()) return; // back out of a game's details
        // One level up each time: a page's tabs first, then the sidebar.
        if (ContentFrame.Content is Services.ITabbedPage tabbed && tabbed.FocusTabs()) return;
        if (Nav.SelectedItem is Control sc) sc.Focus(FocusState.Keyboard);
    }

    /// Bumpers: previous/next tab on Profiles, otherwise previous/next page.
    public void NavCycle(int step)
    {
        if (_moveTag is not null) { MoveNavItem(_moveTag, step, focus: true); return; } // bumpers move the icon too
        if (ContentFrame.Content is ProfileEditorPage editor) { editor.CycleTab(step); return; }
        if (ContentFrame.Content is ControllersPage hub) { hub.CycleTab(step); return; }
        if (ContentFrame.Content is ChordsPage shortcuts) { shortcuts.CycleMode(); return; }
        if (ContentFrame.Content is LibraryPage games) { games.CycleSection(step); return; }
        var items = Nav.MenuItems.OfType<NavigationViewItem>().ToList();
        if (items.Count == 0) return;
        int i = Nav.SelectedItem is NavigationViewItem cur ? items.IndexOf(cur) : -1;
        if (i < 0) i = 0;
        Nav.SelectedItem = items[((i + step) % items.Count + items.Count) % items.Count];
    }

    /// Options / Menu. On a highlighted sidebar icon it starts (or finishes)
    /// moving that icon. Otherwise the button belongs to the page: on Games it
    /// opens the highlighted game's details.
    public void NavTogglePane()
    {
        if (ToggleNavMove()) return;
        if (ContentFrame.Content is LibraryPage games) games.ToggleDetails();
    }

    public void NavHome()
    {
        EndNavMove();
        Select("home");
    }

    /// Right stick: scroll the focused list.
    public void NavScroll(double dy)
    {
        if (FocusManager.GetFocusedElement(Root.XamlRoot) is DependencyObject d && FindScroll(d) is ScrollViewer sv)
            sv.ChangeView(null, sv.VerticalOffset + dy, null, true);
    }

    private static ScrollViewer? FindScroll(DependencyObject? d)
    {
        while (d is not null and not ScrollViewer) d = VisualTreeHelper.GetParent(d);
        return d as ScrollViewer;
    }

    /// Old page tags that are now tabs of the Profiles page.
    private static readonly Dictionary<string, string> EditorTabs = new()
    {
        ["mappings"] = "buttons", ["sticks"] = "sticks", ["mouse"] = "mouse", ["motion"] = "motion",
        ["haptics"] = "rumble", ["triggers"] = "triggers", ["lighting"] = "lighting",
        ["community"] = "community", ["library"] = "library",
    };

    /// Old page tags that are now tabs of the Controllers page.
    private static readonly Dictionary<string, string> ControllerTabs = new()
    {
        ["virtual"] = "virtual", ["diagnostics"] = "monitor", ["monitor"] = "monitor",
    };

    private void Select(string tag)
    {
        if (EditorTabs.TryGetValue(tag, out var tab))
        {
            ProfileEditorPage.LastTab = tab;
            if (ContentFrame.Content is ProfileEditorPage editor) { editor.ShowTab(tab); return; }
            tag = "profiles";
        }
        if (ControllerTabs.TryGetValue(tag, out var ctab))
        {
            ControllersPage.LastTab = ctab;
            if (ContentFrame.Content is ControllersPage hub) { hub.ShowTab(ctab); return; }
            tag = "controller";
        }
        if (tag == "settings") { OpenSettings(); return; }
        if (tag == "gameprofiles") { Select("games"); ShowGameProfiles(); return; }
        if (tag == "about")
        {
            // About lives under Settings now.
            if (Nav.SelectedItem != Nav.SettingsItem) Nav.SelectedItem = Nav.SettingsItem;
            NavigateFrame(typeof(AboutPage));
            return;
        }
        foreach (var item in Nav.MenuItems)
            if (item is NavigationViewItem n && (string)n.Tag == tag) { Nav.SelectedItem = n; return; }
    }

    private void Nav_SelectionChanged(NavigationView sender, NavigationViewSelectionChangedEventArgs args)
    {
        if (_reorderingNav) return; // the sidebar was reordered: same page, nothing to load
        EndNavMove();
        if (args.IsSettingsSelected) { Go(typeof(SettingsPage)); return; }

        switch (args.SelectedItemContainer?.Tag as string)
        {
            case "home": Go(typeof(HomePage)); break;
            case "controller": Go(typeof(ControllersPage)); break;
            case "profiles": Go(typeof(ProfileEditorPage)); break;
            case "games": Go(typeof(LibraryPage)); break;
            case "chords": Go(typeof(ChordsPage)); break;
        }
    }

    private void Go(Type page)
    {
        if (ContentFrame.CurrentSourcePageType != page)
            NavigateFrame(page);
    }

    /// Page change with DXO's own entrance (fade + short slide up), scaled by
    /// Settings > Animations > Transition animation scale. The built-in Windows
    /// transition can't be sped up, so it's switched off.
    private void NavigateFrame(Type page, object? parameter = null)
    {
        RememberFocus();
        ContentFrame.Navigate(page, parameter, new SuppressNavigationTransitionInfo());
        CycleHint.Text = page == typeof(ProfileEditorPage) || page == typeof(ControllersPage) || page == typeof(ChordsPage) ? "Switch tab" : page == typeof(LibraryPage) ? "Switch section" : "Switch page";
        if (ContentFrame.Content is FrameworkElement shown) RestoreFocusWhenLoaded(shown);
        double k = App.Settings.TransitionAnimationScale;
        if (k <= 0 || ContentFrame.Content is not UIElement el) return;

        // Profiles has its own strip drop (and in the opposite direction), so it
        // gets a fade only — no page slide fighting the strip.
        bool slidePage = page != typeof(ProfileEditorPage);
        var slide = new TranslateTransform { Y = slidePage ? 14 : 0 };
        el.RenderTransform = slide;
        el.Opacity = 0;
        var sb = new Storyboard();
        var fade = new DoubleAnimation
        {
            From = 0, To = 1, Duration = TimeSpan.FromMilliseconds(240 * k),
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
        };
        Storyboard.SetTarget(fade, el);
        Storyboard.SetTargetProperty(fade, "Opacity");
        sb.Children.Add(fade);
        if (slidePage)
        {
            var move = new DoubleAnimation
            {
                From = 14, To = 0, Duration = TimeSpan.FromMilliseconds(320 * k),
                EasingFunction = new ExponentialEase { EasingMode = EasingMode.EaseOut, Exponent = 5 },
            };
            Storyboard.SetTarget(move, slide);
            Storyboard.SetTargetProperty(move, "Y");
            sb.Children.Add(move);
        }
        sb.Begin();
    }

    private void Soon(string title, string what, string when) =>
        NavigateFrame(typeof(PlaceholderPage), new PlaceholderInfo(title, what, when));
}
