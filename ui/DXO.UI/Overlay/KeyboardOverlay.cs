using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text.Json;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using Windows.Graphics;
using DXO.UI.Native;

namespace DXO.UI.Overlay;

/// DXO's on-screen keyboard: the picture only. The engine owns the keyboard
/// (crates/dxo-core/src/osk.rs): it reads the pad, moves the highlight and
/// types. This window asks the engine for the keys of the layer on show and
/// where the highlight is, and draws that, in the layout of Windows 11's
/// gamepad keyboard with DXO's own colours, icons and button badges
/// (OverlayTheme). Docked it spans the bottom of the screen; floating it is a
/// smaller panel the right stick moves.
public sealed class KeyboardOverlay : OverlayWindow
{
    // The keyboard is laid out once at this size and scaled to the window by a
    // Viewbox, so it looks the same at every size setting and screen scale.
    private const double KeysW = 1106, KeysH = 344;   // 4 rows of 80 plus the 6px gaps (3px round each key)
    private const double BarH = 40, TopPad = 3, BottomPad = 11;
    private const double DesignH = BarH + TopPad + KeysH + BottomPad;
    private const double FloatW = KeysW + 26;
    /// Design units per screen pixel at size 100%, on a 1920-wide screen.
    private const double ReferenceWidth = 1920;

    private sealed class KeyCell
    {
        public required Border Box;
        public required string Kind, Id;
        public TextBlock? Label, Hint, Top;
        public Path? IconPath;
        public required Border Bar;
        public int Row, Col, Span;
    }

    private readonly Grid _root = new();
    private readonly Grid _design = new() { Height = DesignH };
    private readonly Grid _keys = new() { Width = KeysW, Height = KeysH };
    private readonly Border _ring, _glow;
    private readonly List<List<KeyCell>> _rows = new();
    private TextBlock? _dockText;
    private Path? _dockIcon;

    private OverlayPalette _p;
    private string _themeName = "", _badgeSetting = "";
    private BadgeStyle _badges = BadgeStyle.PlayStation;
    private double _scale = 1;

    private int _layer = -1;
    private (int Row, int Key, bool Flash, int Shift, int Layer, int Mods, bool Numbers) _painted;
    private (bool Docked, float X, float Y, double Scale, int AreaW, int AreaH) _placed;
    private uint _presses;
    private DateTime _flashUntil;
    private string _lang = "ENG";

    public KeyboardOverlay()
    {
        Title = "DXO keyboard";
        _p = OverlayTheme.Dark();
        _ring = new Border { CornerRadius = new CornerRadius(OverlayTheme.KeyRadius + 2.5), IsHitTestVisible = false };
        _glow = new Border { CornerRadius = new CornerRadius(OverlayTheme.KeyRadius + 9), IsHitTestVisible = false };
        // The ring sits RingOffset outside the key; the glow just outside the ring.
        double ringOut = OverlayTheme.KeyGap / 2 - OverlayTheme.RingOffset - OverlayTheme.RingThickness;
        _ring.Margin = new Thickness(ringOut);
        _glow.Margin = new Thickness(ringOut - OverlayTheme.GlowSpread);

        _design.RowDefinitions.Add(new RowDefinition { Height = new GridLength(BarH) });
        _design.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        for (int c = 0; c < 128; c++)
            _keys.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        for (int r = 0; r < 4; r++)
            _keys.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        _keys.HorizontalAlignment = HorizontalAlignment.Center;
        _keys.VerticalAlignment = VerticalAlignment.Top;
        _keys.Margin = new Thickness(0, TopPad, 0, BottomPad);
        Grid.SetRow(_keys, 1);

        _root.Children.Add(new Viewbox { Stretch = Stretch.Uniform, Child = _design });
        Content = _root;
        ApplyTheme(App.Settings.KeyboardTheme, App.Settings.KeyboardBadges, 0);
    }

    /// Colours and badges from Settings, and the controller typing (its kind
    /// picks the badges when Settings says Auto). Rebuilds only on a change.
    public void ApplyTheme(string theme, string badges, byte padKind)
    {
        var style = OverlayTheme.StyleFor(padKind, badges);
        if (theme == _themeName && badges == _badgeSetting && style == _badges && _design.Children.Count > 0) return;
        _themeName = theme;
        _badgeSetting = badges;
        _badges = style;
        _p = OverlayTheme.For(theme);
        _root.Background = _p.Panel;
        _root.BorderBrush = _p.Edge;
        _ring.BorderBrush = _p.Ring;
        _ring.BorderThickness = new Thickness(OverlayTheme.RingThickness);
        _glow.BorderBrush = _p.Glow;
        _glow.BorderThickness = new Thickness(OverlayTheme.GlowSpread);

        _design.Children.Clear();
        _design.Children.Add(BuildTopBar());
        _design.Children.Add(_keys);
        _rows.Clear();
        _layer = -1; // rebuild the keys on the next update
    }

    /// Size (1.0 = 100%). The window is placed on the next update.
    public void Place(double scale)
    {
        _scale = Math.Clamp(scale, 0.5, 1.6);
        _placed = default;
    }

    /// Draw the engine's current state. Cheap when nothing changed.
    public void Update(DxoOsk o, DxoEngine engine)
    {
        if (o.Layer != _layer || _rows.Count == 0)
        {
            _lang = InputLanguage();
            BuildKeys(engine.OskLayoutJson);
            _layer = o.Layer;
        }
        PlaceWindow(o);

        var now = DateTime.UtcNow;
        if (o.Presses != _presses)
        {
            _presses = o.Presses;
            _flashUntil = now.Add(OverlayTheme.FlashTime);
            string lang = InputLanguage(); // the language key may have switched it
            if (lang != _lang)
            {
                _lang = lang;
                foreach (var row in _rows) foreach (var c in row) if (c.Id == "lang" && c.Label is not null) c.Label.Text = lang;
            }
        }
        var state = (Row: (int)o.Row, Key: (int)o.Key, Flash: now < _flashUntil, Shift: (int)o.Shift, Layer: (int)o.Layer,
            Mods: (int)o.Mods, Numbers: o.Numbers);
        if (state == _painted) return;
        _painted = state;

        for (int r = 0; r < _rows.Count; r++)
        {
            for (int k = 0; k < _rows[r].Count; k++)
            {
                var cell = _rows[r][k];
                bool highlighted = r == state.Row && k == state.Key;
                // 0 off, 1 on for the next key (bar), 2 locked (inverted)
                int toggle = cell.Id switch
                {
                    "shift" when state.Layer < 2 => state.Shift,
                    "symbols" => state.Layer >= 2 ? 1 : 0,
                    "ctrl" => o.Mod(0),
                    "win" => o.Mod(1),
                    "alt" => o.Mod(2),
                    _ => 0,
                };
                Brush fill = toggle == 2 ? _p.Text : cell.Kind == "char" ? _p.Key : _p.Action;
                if (highlighted && state.Flash) fill = _p.Flash;
                cell.Box.Background = fill;
                Brush ink = toggle == 2 ? _p.Panel : _p.Text;
                if (cell.Label is not null) cell.Label.Foreground = state.Numbers && cell.Hint is not null ? _p.Muted : ink;
                if (cell.IconPath is not null) cell.IconPath.Stroke = ink;
                cell.Bar.Visibility = toggle == 1 ? Visibility.Visible : Visibility.Collapsed;
                if (cell.Hint is not null)
                {
                    cell.Hint.Foreground = state.Numbers ? _p.Text : _p.Muted;
                    cell.Hint.FontWeight = state.Numbers ? Microsoft.UI.Text.FontWeights.SemiBold : Microsoft.UI.Text.FontWeights.Normal;
                }
                if (highlighted)
                {
                    foreach (var ring in new[] { _ring, _glow })
                    {
                        Grid.SetRow(ring, cell.Row);
                        Grid.SetColumn(ring, cell.Col);
                        Grid.SetColumnSpan(ring, cell.Span);
                    }
                }
            }
        }
    }

    // ---- placement ----

    private void PlaceWindow(DxoOsk o)
    {
        RectInt32 area = ForegroundWorkArea();
        var want = (o.Docked, o.PosX, o.PosY, _scale, area.Width, area.Height);
        if (want == _placed) return;
        bool dockChanged = want.Docked != _placed.Docked || _placed.Scale == 0;
        _placed = want;

        // Pixels per design unit: keys about as big as Windows' gamepad keyboard at 100%.
        double s = area.Width / ReferenceWidth * _scale;
        s = Math.Min(s, area.Height * 0.5 / DesignH);
        if (!o.Docked) s = Math.Min(s, area.Width / FloatW);
        int h = (int)Math.Round(DesignH * s);
        int x, y, w;
        if (o.Docked)
        {
            w = area.Width;
            x = area.X;
            y = area.Y + area.Height - h;
            _design.Width = w / s;
        }
        else
        {
            w = (int)Math.Round(FloatW * s);
            x = area.X + (int)Math.Round(Math.Clamp(o.PosX, 0, 1) * (area.Width - w));
            y = area.Y + (int)Math.Round(Math.Clamp(o.PosY, 0, 1) * (area.Height - h));
            _design.Width = FloatW;
        }
        if (dockChanged)
        {
            SetRoundCorners(!o.Docked);
            _root.BorderThickness = o.Docked ? new Thickness(0, 1, 0, 0) : new Thickness(1);
            if (_dockText is not null) _dockText.Text = o.Docked ? "Undock" : "Dock";
            if (_dockIcon is not null) _dockIcon.Data = OverlayTheme.Geo(o.Docked ? OverlayTheme.IconUndock : OverlayTheme.IconDock);
            foreach (var row in _rows)
                foreach (var c in row)
                    if (c.Id == "dock" && c.IconPath is not null)
                        c.IconPath.Data = OverlayTheme.Geo(o.Docked ? OverlayTheme.IconUndock : OverlayTheme.IconDock);
        }
        AppWindow.MoveAndResize(new RectInt32(x, y, w, h));
    }

    // ---- building ----

    private FrameworkElement BuildTopBar()
    {
        var bar = new Grid { Padding = new Thickness(18, 0, 18, 0) };
        var left = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 18, HorizontalAlignment = HorizontalAlignment.Left };
        var right = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 18, HorizontalAlignment = HorizontalAlignment.Right };
        left.Children.Add(BarItem(OverlayTheme.IconGear, "Keyboard settings", null, () =>
        {
            if ((Application.Current as App)?.MainWindowRef is MainWindow mw)
            {
                mw.ShowFromTray();
                mw.OpenSettings();
            }
        }, out _, out _));
        left.Children.Add(BarItem(OverlayTheme.IconSize, "Size", null, () =>
        {
            // 80% -> 100% -> 120% -> 80%
            double next = App.Settings.KeyboardScale < 0.95 ? 1.0 : App.Settings.KeyboardScale < 1.15 ? 1.2 : 0.8;
            App.Settings.KeyboardScale = next;
            App.Settings.Save(); // the open keyboard resizes on its next refresh
        }, out _, out _));
        right.Children.Add(BarItem(OverlayTheme.IconUndock, "Undock", null, () => App.Engine?.ToggleOskDock(), out _dockText, out _dockIcon));
        right.Children.Add(BarItem(OverlayTheme.IconClose, "Close", PadButton.East, () => App.Engine?.SetOskOpen(false), out _, out _));
        bar.Children.Add(left);
        bar.Children.Add(right);
        return bar;
    }

    private FrameworkElement BarItem(string icon, string text, PadButton? badge, Action click, out TextBlock label, out Path iconPath)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 7, VerticalAlignment = VerticalAlignment.Center };
        var ic = OverlayTheme.Icon(icon, 16, _p.Muted);
        iconPath = (Path)((Viewbox)ic).Child;
        row.Children.Add(ic);
        label = new TextBlock
        {
            Text = text,
            FontFamily = OverlayTheme.Font,
            FontSize = OverlayTheme.BarSize,
            Foreground = _p.Muted,
            VerticalAlignment = VerticalAlignment.Center,
        };
        row.Children.Add(label);
        if (badge is { } b)
        {
            var bd = OverlayTheme.Badge(b, _badges, _p);
            bd.RenderTransform = new ScaleTransform { ScaleX = 0.8, ScaleY = 0.8, CenterY = 12 };
            row.Children.Add(bd);
        }
        // A transparent background so the whole item takes the click, not just the ink.
        var hit = new Border { Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent), Child = row, Padding = new Thickness(4, 6, 4, 6) };
        hit.PointerPressed += (_, e) =>
        {
            try { click(); } catch (Exception ex) { App.LogCrash("Keyboard.TopBar", ex); }
            e.Handled = true;
        };
        return hit;
    }

    /// Build the keys of a layer from the engine's JSON.
    private void BuildKeys(string json)
    {
        if (string.IsNullOrEmpty(json)) return;
        using var doc = JsonDocument.Parse(json);
        _keys.Children.Clear();
        _rows.Clear();
        int r = 0;
        foreach (var row in doc.RootElement.GetProperty("rows").EnumerateArray())
        {
            var cells = new List<KeyCell>();
            foreach (var key in row.EnumerateArray())
            {
                var cell = BuildKey(key, r, cells.Count);
                _keys.Children.Add(cell.Box);
                cells.Add(cell);
            }
            _rows.Add(cells);
            r++;
        }
        _keys.Children.Add(_glow);
        _keys.Children.Add(_ring);
        _painted = default;
        _painted.Row = -1; // repaint everything
    }

    private KeyCell BuildKey(JsonElement key, int row, int index)
    {
        string Str(string name) => key.TryGetProperty(name, out var v) ? v.GetString() ?? "" : "";
        string kind = Str("kind"), id = Str("id"), label = Str("label"), alt = Str("alt"), top = Str("top");
        int col = key.GetProperty("col").GetInt32(), span = Math.Max(1, key.GetProperty("span").GetInt32());

        var inner = new Grid();
        var bar = new Border
        {
            Width = 22, Height = 3, CornerRadius = new CornerRadius(1.5), Background = _p.Text,
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom,
            Margin = new Thickness(0, 0, 0, 9), Visibility = Visibility.Collapsed,
        };
        var box = new Border
        {
            CornerRadius = new CornerRadius(OverlayTheme.KeyRadius),
            Margin = new Thickness(OverlayTheme.KeyGap / 2),
            Background = kind == "char" ? _p.Key : _p.Action,
            Child = inner,
        };
        var cell = new KeyCell { Box = box, Kind = kind, Id = id, Bar = bar, Row = row, Col = col, Span = span };

        string? icon = id switch
        {
            "back" => OverlayTheme.IconBackspace,
            "enter" => OverlayTheme.IconEnter,
            "shift" when label == "Shift" => OverlayTheme.IconShift,
            "win" => OverlayTheme.IconWin,
            "left" => OverlayTheme.IconLeft,
            "right" => OverlayTheme.IconRight,
            "dock" => _placed.Docked || _placed.Scale == 0 ? OverlayTheme.IconUndock : OverlayTheme.IconDock,
            _ => null,
        };
        if (icon is not null)
        {
            var ic = OverlayTheme.Icon(icon, 30, _p.Text);
            ic.HorizontalAlignment = HorizontalAlignment.Center;
            ic.VerticalAlignment = VerticalAlignment.Center;
            cell.IconPath = (Path)((Viewbox)ic).Child;
            inner.Children.Add(ic);
        }
        else if (id != "space")
        {
            string text = id == "lang" ? _lang : label;
            var tb = new TextBlock
            {
                Text = text,
                FontFamily = OverlayTheme.Font,
                FontSize = kind == "char" ? (top.Length > 0 ? 26 : OverlayTheme.LetterSize) : OverlayTheme.ActionSize,
                Foreground = _p.Text,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
            };
            cell.Label = tb;
            if (top.Length > 0)
            {
                // ' with " above it: the shifted character drawn small on top
                var stack = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Spacing = 2 };
                cell.Top = new TextBlock { Text = top, FontFamily = OverlayTheme.Font, FontSize = 16, Foreground = _p.Muted, HorizontalAlignment = HorizontalAlignment.Center };
                stack.Children.Add(cell.Top);
                stack.Children.Add(tb);
                inner.Children.Add(stack);
            }
            else inner.Children.Add(tb);
        }
        if (alt.Length > 0)
        {
            cell.Hint = new TextBlock
            {
                Text = alt, FontFamily = OverlayTheme.Font, FontSize = OverlayTheme.HintSize, Foreground = _p.Muted,
                Margin = new Thickness(9, 5, 0, 0), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top,
            };
            inner.Children.Add(cell.Hint);
        }
        inner.Children.Add(bar);

        PadButton? badge = id switch
        {
            "back" => PadButton.West,
            "enter" => PadButton.Start,
            "shift" => PadButton.L3,
            "symbols" => PadButton.L2,
            "space" => PadButton.North,
            "dock" => PadButton.Select,
            "left" => PadButton.L1,
            "right" => PadButton.R1,
            _ => null,
        };
        if (badge is { } b)
        {
            var bd = OverlayTheme.Badge(b, _badges, _p);
            if (id == "space")
            {
                // on the space bar the badge sits inside, at the right end
                bd.HorizontalAlignment = HorizontalAlignment.Right;
                bd.VerticalAlignment = VerticalAlignment.Center;
                bd.Margin = new Thickness(0, 0, 14, 0);
            }
            else
            {
                bd.HorizontalAlignment = HorizontalAlignment.Right;
                bd.VerticalAlignment = VerticalAlignment.Top;
                bd.Margin = new Thickness(0, -OverlayTheme.BadgeOverhang - OverlayTheme.KeyGap / 2, -OverlayTheme.BadgeOverhang - OverlayTheme.KeyGap / 2, 0);
            }
            inner.Children.Add(bd);
        }

        // Mouse click or touch tap: the window never takes focus, so the key
        // still lands in the app behind it.
        box.PointerPressed += (_, e) =>
        {
            App.Engine?.OskClick(row, index);
            e.Handled = true;
        };
        Grid.SetRow(box, row);
        Grid.SetColumn(box, col);
        Grid.SetColumnSpan(box, span);
        return cell;
    }

    // ---- the language key's label ----

    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hwnd, IntPtr pid);
    [DllImport("user32.dll")] private static extern IntPtr GetKeyboardLayout(uint thread);

    /// The input language of the app in front, as three letters ("ENG").
    private static string InputLanguage()
    {
        try
        {
            uint thread = GetWindowThreadProcessId(GetForegroundWindow(), IntPtr.Zero);
            int langId = (int)((long)GetKeyboardLayout(thread) & 0xFFFF);
            return new CultureInfo(langId).ThreeLetterISOLanguageName.ToUpperInvariant();
        }
        catch { return "ENG"; }
    }
}
