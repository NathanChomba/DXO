using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Windows.ApplicationModel.DataTransfer;
using Windows.System;
using Windows.UI.Core;

namespace DXO.UI;

/// The sidebar's page icons, in the order the player chose.
///
/// The NavigationViewItems in MainWindow.xaml stay where they are: reordering
/// rewrites what each slot shows (tag, name, icon), so nothing is removed from
/// the NavigationView and no page is reloaded. The order is saved as a list of
/// tags in settings.json (local only) and applied at start.
///
/// Ways to move an icon:
///   mouse    - drag it, or right-click it for Move up / Move down / Reset
///   keyboard - Alt+Up / Alt+Down on a focused icon
///   pad      - highlight it and press Options: the D-pad (or L1/R1) moves it,
///              Cross / Circle / Options finishes
///   Settings - Appearance > Sidebar order lists them with Up / Down buttons
public sealed partial class MainWindow
{
    public sealed record NavEntry(string Tag, string Label, string Glyph);

    /// DXO's own order, read from the XAML at start.
    private readonly List<NavEntry> _navDefault = new();
    /// The order on screen, as tags.
    private List<string> _navOrder = new();
    private bool _reorderingNav;   // our own selection fix-up: don't navigate
    private string? _moveTag;      // the icon being moved with the pad / keys
    private string? _dragTag;      // the icon being dragged with the mouse

    /// Raised after any change to the order (Settings keeps its list in step).
    public event Action? NavOrderChanged;

    public static MainWindow? Instance => ((App)Application.Current).MainWindowRef as MainWindow;

    /// The sidebar's pages, top to bottom.
    public IReadOnlyList<NavEntry> NavEntries =>
        _navOrder.Select(t => _navDefault.First(e => e.Tag == t)).ToList();

    public bool NavOrderIsDefault => _navOrder.SequenceEqual(_navDefault.Select(e => e.Tag));

    private List<NavigationViewItem> MenuNavItems => Nav.MenuItems.OfType<NavigationViewItem>().ToList();

    private NavEntry EntryFor(string tag) => _navDefault.First(e => e.Tag == tag);

    /// Called once from Start(), before the first page is selected.
    private void InitNavOrder()
    {
        foreach (var item in MenuNavItems)
        {
            string glyph = (item.Icon as FontIcon)?.Glyph ?? "";
            _navDefault.Add(new NavEntry((string)item.Tag, item.Content as string ?? "", glyph));

            item.CanDrag = true;
            item.AllowDrop = true;
            item.DragStarting += NavItem_DragStarting;
            item.DragOver += NavItem_DragOver;
            item.Drop += NavItem_Drop;
            item.DropCompleted += (_, _) => _dragTag = null;
            item.ContextFlyout = BuildNavFlyout(item);
        }
        _navOrder = Normalize(App.Settings.NavOrder);
        ApplyNavOrder(null);
    }

    /// A saved order with unknown tags dropped and new pages (added in a later
    /// DXO) slotted in at their default spot.
    private List<string> Normalize(IEnumerable<string>? saved)
    {
        var known = _navDefault.Select(e => e.Tag).ToList();
        var order = (saved ?? Enumerable.Empty<string>()).Where(known.Contains).Distinct().ToList();
        for (int i = 0; i < known.Count; i++)
            if (!order.Contains(known[i])) order.Insert(Math.Min(i, order.Count), known[i]);
        return order;
    }

    /// Show _navOrder in the sidebar, keep the current page selected, and
    /// optionally put keyboard focus on one icon.
    private void ApplyNavOrder(string? focusTag)
    {
        var items = MenuNavItems;
        string? selected = Nav.SelectedItem is NavigationViewItem sel && items.Contains(sel) ? sel.Tag as string : null;
        _reorderingNav = true;
        try
        {
            for (int i = 0; i < items.Count && i < _navOrder.Count; i++)
            {
                var e = EntryFor(_navOrder[i]);
                var it = items[i];
                if ((string)it.Tag == e.Tag) continue;
                it.Tag = e.Tag;
                it.Content = e.Label;
                it.Icon = new FontIcon { Glyph = e.Glyph };
                ToolTipService.SetToolTip(it, e.Label);
                AutomationProperties.SetName(it, e.Label);
            }
            if (selected is not null && items.FirstOrDefault(x => (string)x.Tag == selected) is { } now && !ReferenceEquals(Nav.SelectedItem, now))
                Nav.SelectedItem = now;
        }
        finally { _reorderingNav = false; }

        if (focusTag is not null && items.FirstOrDefault(x => (string)x.Tag == focusTag) is { } f)
            f.Focus(FocusState.Keyboard);
        UpdateMoveCue();
    }

    /// Move one icon up (-1) or down (+1). Returns false at the ends.
    public bool MoveNavItem(string tag, int delta, bool focus = false)
    {
        int from = _navOrder.IndexOf(tag);
        if (from < 0) return false;
        return MoveNavItemTo(tag, Math.Clamp(from + delta, 0, _navOrder.Count - 1), focus);
    }

    private bool MoveNavItemTo(string tag, int to, bool focus)
    {
        int from = _navOrder.IndexOf(tag);
        if (from < 0 || from == to) return false;
        _navOrder.RemoveAt(from);
        _navOrder.Insert(to, tag);
        SaveNavOrder();
        ApplyNavOrder(focus ? tag : null);
        return true;
    }

    public void ResetNavOrder()
    {
        EndNavMove();
        _navOrder = _navDefault.Select(e => e.Tag).ToList();
        SaveNavOrder();
        ApplyNavOrder(null);
    }

    private void SaveNavOrder()
    {
        // Saved empty while it matches the default, so a future DXO can improve the default.
        App.Settings.NavOrder = NavOrderIsDefault ? new() : new(_navOrder);
        App.Settings.Save();
        NavOrderChanged?.Invoke();
    }

    // ===== move mode: the controller and keyboard way =====

    /// Options on a highlighted sidebar icon: start (or finish) moving it.
    /// Returns false when focus isn't on a sidebar icon.
    private bool ToggleNavMove()
    {
        if (EndNavMove()) return true;
        if (Root.XamlRoot is not null &&
            FocusManager.GetFocusedElement(Root.XamlRoot) is NavigationViewItem it &&
            MenuNavItems.Contains(it) && it.Tag is string tag)
        {
            BeginNavMove(tag);
            return true;
        }
        return false;
    }

    public void BeginNavMove(string tag)
    {
        _moveTag = tag;
        if (MenuNavItems.FirstOrDefault(x => (string)x.Tag == tag) is { } it) it.Focus(FocusState.Keyboard);
        UpdateMoveCue();
    }

    /// Finish moving. Returns true if move mode was on.
    private bool EndNavMove()
    {
        if (_moveTag is null) return false;
        _moveTag = null;
        UpdateMoveCue();
        return true;
    }

    /// D-pad / stick while moving: up and down move the icon; left and right do nothing.
    private bool NavMoveDirection(FocusNavigationDirection dir)
    {
        if (_moveTag is null) return false;
        if (dir == FocusNavigationDirection.Up) MoveNavItem(_moveTag, -1, focus: true);
        else if (dir == FocusNavigationDirection.Down) MoveNavItem(_moveTag, +1, focus: true);
        return true;
    }

    private void UpdateMoveCue()
    {
        if (_moveTag is null) { MoveCue.Visibility = Visibility.Collapsed; return; }
        int pos = _navOrder.IndexOf(_moveTag) + 1;
        MoveCueText.Text = $"Moving {EntryFor(_moveTag).Label} ({pos} of {_navOrder.Count})  ·  Up / Down to move  ·  Cross or Enter when done";
        MoveCue.Visibility = Visibility.Visible;
    }

    /// Keyboard: Alt+Up / Alt+Down moves the focused icon; in move mode plain
    /// Up / Down move it and Enter, Space or Escape finish.
    private void Nav_PreviewKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (Root.XamlRoot is null) return;
        if (FocusManager.GetFocusedElement(Root.XamlRoot) is not NavigationViewItem it ||
            !MenuNavItems.Contains(it) || it.Tag is not string tag)
        {
            EndNavMove();
            return;
        }
        bool alt = (InputKeyboardSource.GetKeyStateForCurrentThread(VirtualKey.Menu) & CoreVirtualKeyStates.Down) != 0;
        switch (e.Key)
        {
            case VirtualKey.Up when _moveTag is not null || alt:
                MoveNavItem(tag, -1, focus: true); e.Handled = true; break;
            case VirtualKey.Down when _moveTag is not null || alt:
                MoveNavItem(tag, +1, focus: true); e.Handled = true; break;
            case VirtualKey.Enter or VirtualKey.Space or VirtualKey.Escape when _moveTag is not null:
                EndNavMove(); e.Handled = true; break;
        }
    }

    // ===== mouse: drag an icon onto another =====

    private void NavItem_DragStarting(UIElement sender, DragStartingEventArgs e)
    {
        EndNavMove();
        _dragTag = (sender as NavigationViewItem)?.Tag as string;
        if (_dragTag is null) { e.Cancel = true; return; }
        e.Data.SetText(_dragTag);
        e.Data.RequestedOperation = DataPackageOperation.Move;
    }

    private void NavItem_DragOver(object sender, DragEventArgs e)
    {
        if (_dragTag is null) return; // something dragged in from outside: not ours
        e.AcceptedOperation = DataPackageOperation.Move;
        if (e.DragUIOverride is { } ui)
        {
            ui.Caption = "Move here";
            ui.IsGlyphVisible = false;
        }
    }

    private void NavItem_Drop(object sender, DragEventArgs e)
    {
        if (_dragTag is null || sender is not NavigationViewItem target || target.Tag is not string to) return;
        MoveNavItemTo(_dragTag, _navOrder.IndexOf(to), focus: false);
        _dragTag = null;
    }

    // ===== right-click menu on an icon =====

    private MenuFlyout BuildNavFlyout(NavigationViewItem item)
    {
        var up = new MenuFlyoutItem { Text = "Move up", Icon = new FontIcon { Glyph = "" }, KeyboardAcceleratorTextOverride = "Alt+Up" };
        var down = new MenuFlyoutItem { Text = "Move down", Icon = new FontIcon { Glyph = "" }, KeyboardAcceleratorTextOverride = "Alt+Down" };
        var move = new MenuFlyoutItem { Text = "Move with keys or controller", Icon = new FontIcon { Glyph = "" } };
        var reset = new MenuFlyoutItem { Text = "Reset menu order", Icon = new FontIcon { Glyph = "" } };
        up.Click += (_, _) => { if (item.Tag is string t) MoveNavItem(t, -1, focus: true); };
        down.Click += (_, _) => { if (item.Tag is string t) MoveNavItem(t, +1, focus: true); };
        move.Click += (_, _) => { if (item.Tag is string t) BeginNavMove(t); };
        reset.Click += (_, _) => ResetNavOrder();

        var f = new MenuFlyout();
        f.Items.Add(up);
        f.Items.Add(down);
        f.Items.Add(move);
        f.Items.Add(new MenuFlyoutSeparator());
        f.Items.Add(reset);
        f.Opening += (_, _) =>
        {
            int i = item.Tag is string t ? _navOrder.IndexOf(t) : -1;
            up.IsEnabled = i > 0;
            down.IsEnabled = i >= 0 && i < _navOrder.Count - 1;
            reset.IsEnabled = !NavOrderIsDefault;
        };
        return f;
    }
}
