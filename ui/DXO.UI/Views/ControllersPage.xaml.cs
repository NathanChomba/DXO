using System;
using System.Linq;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media.Animation;
using Microsoft.UI.Xaml.Navigation;

namespace DXO.UI.Views;

/// Controllers: Overview, What games see and Input monitor as tabs, all for
/// the controller picked in the top bar.
public sealed partial class ControllersPage : Page, DXO.UI.Services.ITabbedPage
{
    /// Tab shown next time (remembered while the app runs).
    public static string LastTab = "overview";

    private bool _loading;

    public ControllersPage()
    {
        _loading = true;
        InitializeComponent();
        _loading = false;
    }

    private static MainWindow? Main => ((App)Application.Current).MainWindowRef as MainWindow;

    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        if (e.Parameter is string tab) LastTab = tab;
        ShowTab(LastTab);
        App.Device.PadsChanged += UpdateHeader;
        UpdateHeader();
    }

    /// The tab's page must get its OnNavigatedFrom too, or its timers keep running.
    protected override void OnNavigatedFrom(NavigationEventArgs e)
    {
        App.Device.PadsChanged -= UpdateHeader;
        Inner.Navigate(typeof(Page), null, new SuppressNavigationTransitionInfo());
        Inner.BackStack.Clear();
    }

    public void ShowTab(string tag)
    {
        var item = Tabs.Items.FirstOrDefault(i => (string)i.Tag == tag) ?? Tabs.Items[0];
        if (Tabs.SelectedItem == item) { Open((string)item.Tag); return; }
        Tabs.SelectedItem = item; // fires Tabs_SelectionChanged -> Open
    }

    /// Bumper flip between tabs (controller navigation).
    public void CycleTab(int step)
    {
        int n = Tabs.Items.Count;
        if (n == 0) return;
        int i = Tabs.Items.IndexOf(Tabs.SelectedItem);
        if (i < 0) i = 0;
        Tabs.SelectedItem = Tabs.Items[((i + step) % n + n) % n];
    }

    /// The selected controller changed: show the new one.
    public void ReloadInner()
    {
        Open(LastTab);
    }

    private void Tabs_SelectionChanged(SelectorBar sender, SelectorBarSelectionChangedEventArgs args)
    {
        if (_loading || sender.SelectedItem?.Tag is not string tag) return;
        Main?.RememberFocus();
        LastTab = tag;
        Open(tag);
    }

    private void Open(string tag)
    {
        Type page = tag switch
        {
            "virtual" => typeof(VirtualDevicePage),
            "monitor" => typeof(DiagnosticsPage),
            _ => typeof(MyControllerPage),
        };
        Inner.Navigate(page, "embedded", new SuppressNavigationTransitionInfo());
        Inner.BackStack.Clear();
        if (Inner.Content is Page p)
        {
            ProfileEditorPage.Embed(p);
            Main?.RestoreFocusWhenLoaded(p);
        }
        UpdateHeader();
    }

    private void UpdateHeader()
    {
        var pad = App.Device.Pads.FirstOrDefault(p => p.IsSelected) ?? App.Device.Pads.FirstOrDefault();
        if (pad is null)
        {
            TitleText.Text = "Controllers";
            SubtitleText.Text = "No controller connected. Plug one in over USB, or pair it over Bluetooth.";
            return;
        }
        TitleText.Text = pad.Name;
        SubtitleText.Text = LastTab switch
        {
            "virtual" => $"{pad.PlayerText}. What games see from this controller. Saved for this controller; profiles never change it.",
            "monitor" => $"{pad.PlayerText}. Raw input as DXO reads it, before any profile.",
            _ => $"{pad.PlayerText}. Pick another controller with the pills above.",
        };
    }

    /// Back: land on the tabs first (then the sidebar, see MainWindow.NavBack).
    public bool FocusTabs()
    {
        if (Tabs.FocusState != FocusState.Unfocused || IsInside(Microsoft.UI.Xaml.Input.FocusManager.GetFocusedElement(XamlRoot) as DependencyObject, Tabs))
            return false;
        var item = Tabs.SelectedItem ?? (Tabs.Items.Count > 0 ? Tabs.Items[0] : null);
        return item?.Focus(FocusState.Keyboard) == true || Tabs.Focus(FocusState.Keyboard);
    }

    private static bool IsInside(DependencyObject? d, DependencyObject root)
    {
        for (; d is not null; d = Microsoft.UI.Xaml.Media.VisualTreeHelper.GetParent(d))
            if (ReferenceEquals(d, root)) return true;
        return false;
    }
}
