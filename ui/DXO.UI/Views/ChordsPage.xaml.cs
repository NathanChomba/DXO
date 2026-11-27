using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Navigation;
using DXO.UI.Controls;
using DXO.UI.Native;
using DXO.UI.ViewModels;

namespace DXO.UI.Views;

/// Shortcuts (milestone 7, reworked in 11): choose what each PS + button chord
/// does, and what is in the quick menu. A switch at the top picks which one
/// you're editing; the controller sits beside the editor as the guide (click a
/// button or press PS + it on the pad to jump to its chord). Both tables live
/// in the engine (chords.rs, radial.rs); this page edits them as JSON and keeps
/// a copy in settings.json so they come back at the next start.
public sealed partial class ChordsPage : Page
{
    /// Buttons that can be chorded with PS: the engine's name, the name printed on the pad, its state bit.
    private static readonly (string Name, string Label, DxoButtons Bit)[] Buttons =
    {
        ("share", "Share", DxoButtons.Select), ("options", "Options", DxoButtons.Start), ("touchpad", "Touchpad", DxoButtons.Touchpad),
        ("l3", "L3 (left stick click)", DxoButtons.L3), ("r3", "R3 (right stick click)", DxoButtons.R3),
        ("up", "D-pad Up", DxoButtons.Up), ("down", "D-pad Down", DxoButtons.Down), ("left", "D-pad Left", DxoButtons.Left), ("right", "D-pad Right", DxoButtons.Right),
        ("l1", "L1", DxoButtons.L1), ("r1", "R1", DxoButtons.R1), ("l2", "L2", DxoButtons.L2), ("r2", "R2", DxoButtons.R2),
        ("cross", "Cross", DxoButtons.South), ("circle", "Circle", DxoButtons.East), ("square", "Square", DxoButtons.West), ("triangle", "Triangle", DxoButtons.North),
    };

    private const int MaxMenuItems = 12;

    private List<SysBindingModel> _chords = new();
    private List<RadialItemModel> _menu = new();
    private readonly List<Grid> _chordRowEls = new();
    private bool _loading;
    private bool _menuMode;
    private int _pickedRow = -1;
    private uint _lastChord;

    private static readonly Brush PickedBrush = (Brush)Application.Current.Resources["DxoSurface"];
    private static readonly Brush ClearBrush = new SolidColorBrush(Microsoft.UI.Colors.Transparent);

    public ChordsPage()
    {
        InitializeComponent();
        OffInfo.IsOpen = !App.Settings.SystemChords;
        Pad.Visualizer.ZoneClicked += key => { if (!_menuMode) PickChord(key, scroll: true); };
        LoadChords();
        LoadMenu();
        ShowMode();
    }

    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        // The 3D view only exists while this page is open (Settings can turn it off).
        Pad.Is3D = App.Settings.Controller3D;
        RecenterButton.Visibility = Pad.Is3D ? Visibility.Visible : Visibility.Collapsed;
        Pad.LoadSkin(ControllerVisualizer.SkinFor(App.Device.Kind));
        App.Device.StateUpdated += OnState;
    }

    protected override void OnNavigatedFrom(NavigationEventArgs e)
    {
        App.Device.StateUpdated -= OnState;
        Pad.Is3D = false; // drops the 3D slab
    }

    private void OnState(DxoState s)
    {
        Pad.LoadSkin(ControllerVisualizer.SkinFor(s.Kind)); // no-op unless the pad changed
        Pad.Update(s);
        if (_menuMode) return;
        // PS held + another button: jump to that chord (once per press)
        uint chord = (s.Buttons & (uint)DxoButtons.Home) != 0 ? s.Buttons & ~(uint)DxoButtons.Home : 0;
        if (chord != 0 && chord != _lastChord)
        {
            int i = Array.FindIndex(Buttons, b => (chord & (uint)b.Bit) != 0);
            if (i >= 0) PickChord(Buttons[i].Name, scroll: true);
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
        ChordsPanel.Visibility = _menuMode ? Visibility.Collapsed : Visibility.Visible;
        MenuPanel.Visibility = _menuMode ? Visibility.Visible : Visibility.Collapsed;
        StatusText.Text = "";
        if (_menuMode)
        {
            ModeCaption.Text = "A ring of actions in the middle of the screen, opened with a chord. Point at an item with a stick to use it.";
            var opener = _chords.FirstOrDefault(c => c.Action.Type == "radial_menu");
            Pad.Visualizer.SetSelected(opener?.Button);
            string which = opener is null ? "" : Buttons.First(b => b.Name == opener.Button).Label;
            MenuChordText.Text = opener is null
                ? "No chord opens the menu yet. Set one to \"Quick menu\" on the Chords side."
                : $"Opens with PS + {which} (highlighted on the controller).";
            PadHint.Text = opener is null ? "No chord opens the quick menu yet." : $"PS + {which} opens the menu.";
            DrawRing();
        }
        else
        {
            ModeCaption.Text = "Hold PS and press another button to do something on the PC without leaving your game. The game never sees the button, and a quick PS tap on its own still works. Changes apply straight away, for every controller.";
            PadHint.Text = "Click a button, or hold PS and press it on your controller, to jump to its chord.";
            Pad.Visualizer.SetSelected(_pickedRow >= 0 ? Buttons[_pickedRow].Name : null);
        }
    }

    private void Recenter_Click(object sender, RoutedEventArgs e) => Pad.Recenter();

    // ================= chords =================

    private void LoadChords()
    {
        var saved = SysBindingModel.ListFromJson(App.Engine?.ChordsJson ?? "");
        // One row per button, whether or not it has an action yet.
        _chords = Buttons.Select(b => new SysBindingModel
        {
            Button = b.Name,
            Action = saved.FirstOrDefault(s => s.Button.Equals(b.Name, StringComparison.OrdinalIgnoreCase))?.Action ?? new SysActionModel(),
        }).ToList();

        _loading = true;
        ChordRows.Children.Clear();
        _chordRowEls.Clear();
        for (int i = 0; i < _chords.Count; i++)
        {
            var row = new Grid { ColumnSpacing = 12, Padding = new Thickness(8, 4, 8, 4), CornerRadius = new CornerRadius(6) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(170) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.Children.Add(new TextBlock { Text = "PS + " + Buttons[i].Label, VerticalAlignment = VerticalAlignment.Center });
            var (box, param) = MakeEditor(_chords[i].Action, SaveChords);
            Grid.SetColumn(box, 1);
            Grid.SetColumn(param, 2);
            row.Children.Add(box);
            row.Children.Add(param);
            string name = Buttons[i].Name;
            box.GotFocus += (_, _) => PickChord(name, scroll: false);   // editing a row shows its button
            param.GotFocus += (_, _) => PickChord(name, scroll: false);
            ChordRows.Children.Add(row);
            _chordRowEls.Add(row);
        }
        _loading = false;
        if (_pickedRow >= 0) PickChord(Buttons[_pickedRow].Name, scroll: false);
    }

    /// Show one chord: its button lit on the controller, its row marked (and scrolled to).
    private void PickChord(string button, bool scroll)
    {
        int i = Array.FindIndex(Buttons, b => b.Name == button);
        if (i < 0) return; // e.g. the PS button itself
        if (_pickedRow >= 0 && _pickedRow < _chordRowEls.Count) _chordRowEls[_pickedRow].Background = ClearBrush;
        _pickedRow = i;
        _chordRowEls[i].Background = PickedBrush;
        Pad.Visualizer.SetSelected(button);
        if (scroll) _chordRowEls[i].StartBringIntoView(new BringIntoViewOptions { VerticalAlignmentRatio = 0.4, AnimationDesired = true });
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
