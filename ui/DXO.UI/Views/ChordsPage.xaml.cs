using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Navigation;
using DXO.UI.Controls;
using DXO.UI.Native;
using DXO.UI.ViewModels;

namespace DXO.UI.Views;

/// Shortcuts (milestone 7, reworked in 11): what each PS + button chord does,
/// and what is in the quick menu. The controller sits in the middle with each
/// button's chord written around it; click a label, click the button on the
/// drawing, or hold PS and press it on the pad, to change it. A switch at the
/// top flips to the quick menu. Both tables live in the engine (chords.rs,
/// radial.rs); this page edits them as JSON and keeps a copy in settings.json
/// so they come back at the next start.
public sealed partial class ChordsPage : Page
{
    /// Buttons that can be chorded with PS: engine name, name on the pad, badge, state bit.
    private static readonly (string Name, string Label, string Badge, DxoButtons Bit)[] Buttons =
    {
        ("share", "Share", "SHARE", DxoButtons.Select), ("options", "Options", "OPTIONS", DxoButtons.Start),
        ("touchpad", "Touchpad", "PAD", DxoButtons.Touchpad),
        ("l3", "L3 (left stick click)", "L3", DxoButtons.L3), ("r3", "R3 (right stick click)", "R3", DxoButtons.R3),
        ("up", "D-pad Up", "\u2191", DxoButtons.Up), ("down", "D-pad Down", "\u2193", DxoButtons.Down),
        ("left", "D-pad Left", "\u2190", DxoButtons.Left), ("right", "D-pad Right", "\u2192", DxoButtons.Right),
        ("l1", "L1", "L1", DxoButtons.L1), ("r1", "R1", "R1", DxoButtons.R1), ("l2", "L2", "L2", DxoButtons.L2), ("r2", "R2", "R2", DxoButtons.R2),
        ("cross", "Cross", "\u2715", DxoButtons.South), ("circle", "Circle", "\u25CB", DxoButtons.East),
        ("square", "Square", "\u25A1", DxoButtons.West), ("triangle", "Triangle", "\u25B3", DxoButtons.North),
    };

    /// Where each label goes, as in the person's sketch: sides, under the pad, and five groups.
    private static readonly string[] LeftNames = { "l1", "l2", "share" }, RightNames = { "r1", "r2", "options" }, BelowNames = { "touchpad" };
    private static readonly (string Title, string[] Names)[] GroupDefs =
    {
        ("D-PAD", new[] { "up", "down", "left", "right" }),
        ("LEFT STICK", new[] { "l3" }),
        ("GYRO", Array.Empty<string>()),
        ("RIGHT STICK", new[] { "r3" }),
        ("FACE BUTTONS", new[] { "cross", "circle", "square", "triangle" }),
    };

    private const int MaxMenuItems = 12;

    private List<SysBindingModel> _chords = new();
    private List<RadialItemModel> _menu = new();
    private readonly Dictionary<string, (Button Entry, TextBlock Text)> _entries = new();
    private bool _loading;
    private bool _menuMode;
    private string? _picked;
    private uint _lastChord;

    private static Brush Res(string key) => (Brush)Application.Current.Resources[key];
    private static readonly Brush ClearBrush = new SolidColorBrush(Microsoft.UI.Colors.Transparent);

    public ChordsPage()
    {
        InitializeComponent();
        OffInfo.IsOpen = !App.Settings.SystemChords;
        Pad.ZoneClicked += key => { if (!_menuMode) OpenEditor(key); };
        LoadChords();
        LoadMenu();
        ShowMode();
    }

    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        Pad.LoadSkin(ControllerVisualizer.SkinFor(App.Device.Kind));
        App.Device.StateUpdated += OnState;
    }

    protected override void OnNavigatedFrom(NavigationEventArgs e) => App.Device.StateUpdated -= OnState;

    private void OnState(DxoState s)
    {
        Pad.LoadSkin(ControllerVisualizer.SkinFor(s.Kind)); // no-op unless the pad changed
        Pad.Update(s.Buttons, s.LX, s.LY, s.RX, s.RY, s.L2, s.R2);
        if (_menuMode) return;
        // PS held + another button: point at that chord (once per press)
        uint chord = (s.Buttons & (uint)DxoButtons.Home) != 0 ? s.Buttons & ~(uint)DxoButtons.Home : 0;
        if (chord != 0 && chord != _lastChord)
        {
            int i = Array.FindIndex(Buttons, b => (chord & (uint)b.Bit) != 0);
            if (i >= 0) Pick(Buttons[i].Name, bringIntoView: true);
        }
        _lastChord = chord;
    }

    // ================= the switch =================

    private void ModeBar_SelectionChanged(SelectorBar sender, SelectorBarSelectionChangedEventArgs args) => ShowMode();

    /// L1 / R1 on the pad flips between the two.
    public void CycleMode() => ModeBar.SelectedItem = _menuMode ? ChordsTab : MenuTab;

    private void ShowMode()
    {
        _menuMode = ModeBar.SelectedItem == MenuTab;
        var chordsOnly = _menuMode ? Visibility.Collapsed : Visibility.Visible;
        ChordsPanel.Visibility = LeftSide.Visibility = RightSide.Visibility = CenterBelow.Visibility = chordsOnly;
        MenuPanel.Visibility = _menuMode ? Visibility.Visible : Visibility.Collapsed;
        StatusText.Text = "";
        if (_menuMode)
        {
            ModeCaption.Text = "A ring of actions in the middle of the screen, opened with a chord. Point at an item with a stick to use it.";
            var opener = _chords.FirstOrDefault(c => c.Action.Type == "radial_menu");
            Pad.SetSelected(opener?.Button);
            MenuChordText.Text = opener is null
                ? "No chord opens the menu yet. Set one to \"Quick menu\" on the Chords side."
                : $"Opens with PS + {Buttons.First(b => b.Name == opener.Button).Label}, lit on the controller.";
            DrawRing();
        }
        else
        {
            ModeCaption.Text = "Hold PS and press another button to do something on the PC without leaving your game. The game never sees the button, and a quick PS tap on its own still works. Changes apply straight away, for every controller.";
            PadHint.Text = "Click a label or a button on the controller, or hold PS and press the button on your pad.";
            Pad.SetSelected(_picked);
        }
    }

    // ================= chords =================

    private void LoadChords()
    {
        var saved = SysBindingModel.ListFromJson(App.Engine?.ChordsJson ?? "");
        // One entry per button, whether or not it has an action yet.
        _chords = Buttons.Select(b => new SysBindingModel
        {
            Button = b.Name,
            Action = saved.FirstOrDefault(s => s.Button.Equals(b.Name, StringComparison.OrdinalIgnoreCase))?.Action ?? new SysActionModel(),
        }).ToList();
        BuildMap();
    }

    /// Lay the labels out round the controller.
    private void BuildMap()
    {
        _entries.Clear();
        LeftSide.Children.Clear();
        RightSide.Children.Clear();
        CenterBelow.Children.Clear();
        Groups.Children.Clear();

        foreach (var n in LeftNames) LeftSide.Children.Add(MakeEntry(n, badgeFirst: false));
        foreach (var n in RightNames) RightSide.Children.Add(MakeEntry(n, badgeFirst: true));
        foreach (var n in BelowNames) CenterBelow.Children.Add(MakeEntry(n, badgeFirst: true));
        CenterBelow.Children.Add(new TextBlock
        {
            Text = "PS: hold it, then press a button", Style = (Style)Application.Current.Resources["DxoCaption"],
            HorizontalAlignment = HorizontalAlignment.Center,
        });

        for (int g = 0; g < GroupDefs.Length; g++)
        {
            var col = new StackPanel { Spacing = 4 };
            col.Children.Add(new TextBlock
            {
                Text = GroupDefs[g].Title, FontSize = 12, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
                CharacterSpacing = 80, Foreground = Res("DxoTextSecondary"), Margin = new Thickness(8, 0, 0, 4),
            });
            foreach (var n in GroupDefs[g].Names) col.Children.Add(MakeEntry(n, badgeFirst: true, stretch: true));
            if (GroupDefs[g].Names.Length == 0)
                col.Children.Add(new TextBlock
                {
                    Text = "Not used by chords", Style = (Style)Application.Current.Resources["DxoCaption"], Margin = new Thickness(8, 4, 0, 0),
                });
            Grid.SetColumn(col, g);
            Groups.Children.Add(col);
        }
        if (_picked is not null) Pick(_picked, bringIntoView: false);
    }

    /// One label: the button's badge and what PS + it does. Click to change it.
    private Button MakeEntry(string name, bool badgeFirst, bool stretch = false)
    {
        int i = Array.FindIndex(Buttons, b => b.Name == name);
        var badge = new Border
        {
            MinWidth = 28, Height = 22, Padding = new Thickness(6, 0, 6, 0), CornerRadius = new CornerRadius(5),
            Background = Res("DxoSurface"), BorderBrush = Res("DxoStroke"), BorderThickness = new Thickness(1),
            VerticalAlignment = VerticalAlignment.Center,
            Child = new TextBlock
            {
                Text = Buttons[i].Badge, FontSize = Buttons[i].Badge.Length > 3 ? 9.5 : 12, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
            },
        };
        var text = new TextBlock { VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = 220 };
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10 };
        if (badgeFirst) { row.Children.Add(badge); row.Children.Add(text); }
        else { row.Children.Add(text); row.Children.Add(badge); }

        var entry = new Button
        {
            Content = row, Padding = new Thickness(8, 5, 8, 5), CornerRadius = new CornerRadius(6),
            Background = ClearBrush, BorderThickness = new Thickness(0),
            HorizontalAlignment = stretch ? HorizontalAlignment.Stretch : badgeFirst ? HorizontalAlignment.Left : HorizontalAlignment.Right,
            HorizontalContentAlignment = stretch ? HorizontalAlignment.Left : HorizontalAlignment.Center,
        };
        AutomationProperties_SetName(entry, "PS + " + Buttons[i].Label);
        ToolTipService.SetToolTip(entry, "PS + " + Buttons[i].Label);
        entry.Click += (_, _) => OpenEditor(name);
        entry.GotFocus += (_, _) => Pick(name, bringIntoView: false);
        entry.PointerEntered += (_, _) => Pad.SetSelected(name);
        entry.PointerExited += (_, _) => Pad.SetSelected(_picked);
        _entries[name] = (entry, text);
        ShowEntry(name);
        return entry;
    }

    private static void AutomationProperties_SetName(DependencyObject o, string name) =>
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(o, name);

    /// The label's text: what the chord does, or a dash when nothing.
    private void ShowEntry(string name)
    {
        if (!_entries.TryGetValue(name, out var e)) return;
        var a = _chords.First(c => c.Button == name).Action;
        bool none = a.Type is "" or "none";
        e.Text.Text = none ? "\u2014" : Describe(a);
        e.Text.Foreground = Res(none ? "DxoTextMuted" : "DxoText");
    }

    private static string Describe(SysActionModel a)
    {
        if (a.Type == "keys" && a.Keys is { Count: > 0 }) return KeyNames.Format(a.Keys);
        if (a.Type == "launch" && !string.IsNullOrWhiteSpace(a.Target))
            return "Open " + System.IO.Path.GetFileNameWithoutExtension(a.Target.TrimEnd('\\', '/'));
        return SysActionModel.Choices.FirstOrDefault(c => c.Type == a.Type).Label ?? a.Type;
    }

    /// Point at one chord: its button lit on the controller, its label marked.
    private void Pick(string name, bool bringIntoView)
    {
        if (_picked is not null && _entries.TryGetValue(_picked, out var old)) old.Entry.Background = ClearBrush;
        if (!_entries.TryGetValue(name, out var e)) return; // e.g. the PS button itself
        _picked = name;
        e.Entry.Background = Res("DxoSurface");
        Pad.SetSelected(name);
        if (bringIntoView) e.Entry.StartBringIntoView(new BringIntoViewOptions { VerticalAlignmentRatio = 0.5, AnimationDesired = true });
    }

    /// The editor for one chord, in a flyout on its label.
    private void OpenEditor(string name)
    {
        if (!_entries.TryGetValue(name, out var e)) return;
        Pick(name, bringIntoView: true);
        int i = Array.FindIndex(Buttons, b => b.Name == name);
        var binding = _chords.First(c => c.Button == name);
        _loading = true;
        var (box, param) = MakeEditor(binding.Action, () => { SaveChords(); ShowEntry(name); });
        _loading = false;
        box.HorizontalAlignment = HorizontalAlignment.Stretch;
        box.Width = double.NaN;
        var panel = new StackPanel { Spacing = 8, Width = 300 };
        panel.Children.Add(new TextBlock { Text = "PS + " + Buttons[i].Label, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold });
        panel.Children.Add(box);
        panel.Children.Add(param);
        var flyout = new Flyout { Content = panel, Placement = FlyoutPlacementMode.Bottom };
        flyout.Opened += (_, _) => box.Focus(FocusState.Programmatic);
        flyout.ShowAt(e.Entry);
    }

    private void SaveChords()
    {
        string json = SysBindingModel.ListToJson(_chords);
        bool ok = App.Engine?.SetChordsJson(json) ?? false;
        if (ok)
        {
            App.Settings.ChordsJson = json;
            App.Settings.Save();
        }
        StatusText.Text = ok ? "Chords saved." : "The engine didn't accept that. Nothing was changed.";
    }

    private void ResetChords_Click(object sender, RoutedEventArgs e)
    {
        App.Engine?.SetChordsJson(""); // "" = DXO's own table
        App.Settings.ChordsJson = "";
        App.Settings.Save();
        LoadChords();
        StatusText.Text = "DXO's chords are back.";
    }
    // ================= quick menu: preview =================

    /// The ring as it will appear: a label per item, the first at the top, then clockwise.
    private void DrawRing()
    {
        RingPreview.Children.Clear();
        const double C = 110, R = 82;
        var line = (Brush)Application.Current.Resources["DxoStroke"];
        var ring = new Microsoft.UI.Xaml.Shapes.Ellipse { Width = 2 * R + 40, Height = 2 * R + 40, Stroke = line, StrokeThickness = 1 };
        Canvas.SetLeft(ring, C - R - 20); Canvas.SetTop(ring, C - R - 20);
        RingPreview.Children.Add(ring);
        var hub = new Microsoft.UI.Xaml.Shapes.Ellipse { Width = 36, Height = 36, Stroke = line, StrokeThickness = 1 };
        Canvas.SetLeft(hub, C - 18); Canvas.SetTop(hub, C - 18);
        RingPreview.Children.Add(hub);
        int n = _menu.Count;
        if (n == 0)
        {
            var empty = new TextBlock { Text = "DXO's menu", Width = 120, TextAlignment = TextAlignment.Center, Style = (Style)Application.Current.Resources["DxoCaption"] };
            Canvas.SetLeft(empty, C - 60); Canvas.SetTop(empty, C + 26);
            RingPreview.Children.Add(empty);
            return;
        }
        for (int i = 0; i < n; i++)
        {
            double a = -Math.PI / 2 + i * 2 * Math.PI / n;
            var t = new TextBlock
            {
                Text = _menu[i].Label.Length > 0 ? _menu[i].Label : "(no name)",
                Width = 74, TextAlignment = TextAlignment.Center, FontSize = 11, TextTrimming = TextTrimming.CharacterEllipsis,
                Foreground = (Brush)Application.Current.Resources[i == 0 ? "DxoWhite" : "DxoTextSecondary"],
            };
            Canvas.SetLeft(t, C + R * Math.Cos(a) - 37);
            Canvas.SetTop(t, C + R * Math.Sin(a) - 8);
            RingPreview.Children.Add(t);
        }
    }
    // ================= quick menu =================

    private void LoadMenu()
    {
        _menu = RadialItemModel.ListFromJson(App.Engine?.RadialItemsJson ?? "");
        BuildMenuRows();
    }

    private void BuildMenuRows()
    {
        _loading = true;
        MenuRows.Children.Clear();
        foreach (var item in _menu)
        {
            var row = new Grid { ColumnSpacing = 12 };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(200) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var label = new TextBox { Text = item.Label, PlaceholderText = "Name shown in the menu", MaxLength = 24 };
            var mine = item;
            label.LostFocus += (_, _) =>
            {
                if (_loading || mine.Label == label.Text.Trim()) return;
                mine.Label = label.Text.Trim();
                SaveMenu();
            };
            row.Children.Add(label);

            var (box, param) = MakeEditor(item.Action, SaveMenu, forMenu: true);
            Grid.SetColumn(box, 1);
            Grid.SetColumn(param, 2);
            row.Children.Add(box);
            row.Children.Add(param);

            var remove = new Button { Content = new FontIcon { Glyph = "", FontSize = 14 } };
            ToolTipService.SetToolTip(remove, "Remove this item");
            remove.Click += (_, _) =>
            {
                _menu.Remove(mine);
                BuildMenuRows();
                SaveMenu();
            };
            Grid.SetColumn(remove, 3);
            row.Children.Add(remove);
            MenuRows.Children.Add(row);
        }
        _loading = false;
    }

    private void SaveMenu()
    {
        DrawRing();
        string json = RadialItemModel.ListToJson(_menu);
        bool ok = App.Engine?.SetRadialItemsJson(json) ?? false;
        if (ok)
        {
            App.Settings.QuickMenuJson = json == "[]" ? "" : json; // nothing left = DXO's menu again
            App.Settings.Save();
        }
        StatusText.Text = !ok ? "The engine didn't accept that. Nothing was changed."
            : json == "[]" ? "The menu has no finished items, so DXO's own menu is in use."
            : "Quick menu saved. Items without a name or an action are left out.";
    }

    private void AddItem_Click(object sender, RoutedEventArgs e)
    {
        if (_menu.Count >= MaxMenuItems)
        {
            StatusText.Text = $"The menu holds {MaxMenuItems} items at most.";
            return;
        }
        _menu.Add(new RadialItemModel());
        BuildMenuRows();
        DrawRing();
        StatusText.Text = "Give the new item a name and an action.";
    }

    private void ResetMenu_Click(object sender, RoutedEventArgs e)
    {
        App.Engine?.SetRadialItemsJson("[]"); // an empty list = DXO's own menu
        App.Settings.QuickMenuJson = "";
        App.Settings.Save();
        LoadMenu();
        DrawRing();
        StatusText.Text = "DXO's menu is back.";
    }

    private void TryMenu_Click(object sender, RoutedEventArgs e)
    {
        bool ok = App.Engine?.SetRadialOpen(true) ?? false;
        StatusText.Text = ok ? "The menu is open: point with a stick, Circle closes it." : "Connect a controller first.";
    }

    // ================= shared: the action picker =================

    /// A drop-down of actions plus a text box for the two that need one
    /// ("Press keys", "Open an app"). Edits `action` in place and calls `changed`.
    private (ComboBox Box, TextBox Param) MakeEditor(SysActionModel action, Action changed, bool forMenu = false)
    {
        // The quick menu can't contain itself.
        var choices = SysActionModel.Choices.Where(c => !forMenu || c.Type != "radial_menu").ToArray();
        var box = new ComboBox { Width = 250, VerticalAlignment = VerticalAlignment.Center };
        foreach (var (_, label) in choices) box.Items.Add(label);
        box.SelectedIndex = Math.Max(0, Array.FindIndex(choices, c => c.Type == action.Type));

        var param = new TextBox { VerticalAlignment = VerticalAlignment.Center };
        void ShowParam()
        {
            param.Visibility = action.Type is "keys" or "launch" ? Visibility.Visible : Visibility.Collapsed;
            param.PlaceholderText = action.Type == "keys" ? "For example Ctrl+Shift+Esc" : "A program, file, folder or web address";
            param.Text = action.Type == "keys" ? KeyNames.Format(action.Keys) : action.Type == "launch" ? action.Target ?? "" : "";
        }
        ShowParam();

        box.SelectionChanged += (_, _) =>
        {
            if (_loading) return;
            action.Type = choices[Math.Max(0, box.SelectedIndex)].Type;
            action.Normalize();
            bool was = _loading;
            _loading = true;
            ShowParam();
            _loading = was;
            changed();
        };
        param.LostFocus += (_, _) =>
        {
            if (_loading) return;
            if (action.Type == "keys")
            {
                action.Keys = KeyNames.Parse(param.Text);
                param.Text = KeyNames.Format(action.Keys); // show what was understood
            }
            else if (action.Type == "launch") action.Target = param.Text.Trim();
            else return;
            changed();
        };
        return (box, param);
    }
}
