using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using IOPath = System.IO.Path; // Microsoft.UI.Xaml.Shapes also has a Path
using System.Linq;
using System.Text.Json;
using Microsoft.UI;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Markup;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Microsoft.UI.Xaml.Shapes;
using Windows.UI;
using DXO.UI.Native;

namespace DXO.UI.Controls;

/// Draws a controller from Skins\<key>.json and lights up whatever is pressed.
///
/// A skin is a list of named vector parts in a 1600 x 1100 space (format
/// version 2): the body outline, seams and grilles, and one shape per button,
/// stick, trigger and the touchpad. Parts named after an engine zone
/// (btn_south, dpad_up, stick_l, trigger_l...) light up live; "zone.glyph"
/// parts flip colour with their button; "zone.x" stick parts move with it.
/// The drawings are traced from photos. Older skins (PNG + hit-zones) still load.
public sealed class ControllerVisualizer : UserControl
{
    private readonly Viewbox _box = new() { Stretch = Stretch.Uniform };
    private readonly Canvas _stage = new();
    private string? _loadedKey;

    private sealed class Zone
    {
        public readonly List<Shape> Shapes = new();      // fill when pressed
        public readonly List<Shape> Glyphs = new();      // stroke flips when pressed
        public readonly List<TextBlock> Texts = new();   // text flips when pressed
        public readonly List<TranslateTransform> Moves = new(); // stick caps
        public double Travel = 32;
    }
    private readonly Dictionary<string, Zone> _zones = new();

    // Line art follows the theme: light ink on Dark, dark ink on Light (Settings > Theme).
    private static readonly bool LightTheme = Application.Current.RequestedTheme == ApplicationTheme.Light;
    private static readonly byte InkV = LightTheme ? (byte)0x1A : (byte)0xEE;
    private static readonly byte BackV = LightTheme ? (byte)0xFF : (byte)0x08;
    private static readonly Brush InkBrush = new SolidColorBrush(ColorHelper.FromArgb(0xFF, InkV, InkV, LightTheme ? InkV : (byte)0xF2));
    private static readonly Brush DarkBrush = new SolidColorBrush(ColorHelper.FromArgb(0xFF, BackV, BackV, BackV));
    private static readonly Brush PressFill = new SolidColorBrush(ColorHelper.FromArgb(0xF0, InkV, InkV, InkV));
    private static readonly Brush SelectFill = new SolidColorBrush(ColorHelper.FromArgb(0x40, InkV, InkV, InkV));
    private static readonly Brush HitFill = new SolidColorBrush(Colors.Transparent);

    /// Zone -> engine button bit (state.rs `Buttons`).
    private static readonly Dictionary<string, DxoButtons> ZoneBits = new()
    {
        ["btn_south"] = DxoButtons.South, ["btn_east"] = DxoButtons.East,
        ["btn_west"] = DxoButtons.West, ["btn_north"] = DxoButtons.North,
        ["dpad_up"] = DxoButtons.Up, ["dpad_down"] = DxoButtons.Down,
        ["dpad_left"] = DxoButtons.Left, ["dpad_right"] = DxoButtons.Right,
        ["shoulder_l"] = DxoButtons.L1, ["shoulder_r"] = DxoButtons.R1,
        ["trigger_l"] = DxoButtons.L2, ["trigger_r"] = DxoButtons.R2,
        ["btn_select"] = DxoButtons.Select, ["btn_start"] = DxoButtons.Start,
        ["btn_home"] = DxoButtons.Home, ["touchpad"] = DxoButtons.Touchpad, ["btn_mute"] = DxoButtons.Mute,
        ["stick_l"] = DxoButtons.L3, ["stick_r"] = DxoButtons.R3,
        ["paddle_l"] = DxoButtons.PaddleL, ["paddle_r"] = DxoButtons.PaddleR,
        ["fn_l"] = DxoButtons.FnL, ["fn_r"] = DxoButtons.FnR,
    };

    /// Zone -> engine button key (mapping.rs `button_from_name`).
    public static readonly Dictionary<string, string> ZoneKeys = new()
    {
        ["btn_south"] = "cross", ["btn_east"] = "circle", ["btn_west"] = "square", ["btn_north"] = "triangle",
        ["dpad_up"] = "up", ["dpad_down"] = "down", ["dpad_left"] = "left", ["dpad_right"] = "right",
        ["shoulder_l"] = "l1", ["shoulder_r"] = "r1", ["trigger_l"] = "l2", ["trigger_r"] = "r2",
        ["btn_select"] = "share", ["btn_start"] = "options",
        ["btn_home"] = "ps", ["touchpad"] = "touchpad", ["stick_l"] = "l3", ["stick_r"] = "r3",
        ["paddle_l"] = "paddle_l", ["paddle_r"] = "paddle_r", ["fn_l"] = "fn_l", ["fn_r"] = "fn_r",
    };

    /// Raised with the engine button key when a part is clicked (Buttons tab).
    public event Action<string>? ZoneClicked;

    private string? _selectedZone;
    private uint _lastButtons;
    private float _l2, _r2;

    public ControllerVisualizer()
    {
        _box.Child = _stage;
        Content = _box;
    }

    /// Outline one button (engine key, e.g. "cross"); null clears it.
    public void SetSelected(string? key)
    {
        _selectedZone = key is null ? null : ZoneKeys.FirstOrDefault(kv => kv.Value == key).Key;
        Paint();
    }

    /// Skin for an engine device kind (DxoState.Kind). No controller: the DualSense.
    public static string SkinFor(byte kind) => kind switch
    {
        1 => "ds4",
        2 => "dualsense",
        3 => "dualsense-edge",
        4 => "generic",
        5 => "switch-pro",
        _ => "dualsense",
    };

    public void LoadSkin(string key)
    {
        if (key == _loadedKey) return;
        _loadedKey = key;
        _zones.Clear();
        _stage.Children.Clear();

        string dir = IOPath.Combine(AppContext.BaseDirectory, "Skins");
        string json = IOPath.Combine(dir, key + ".json");
        if (!File.Exists(json)) json = IOPath.Combine(dir, "dualsense.json"); // unknown skin: a sensible shape
        if (!File.Exists(json)) return;
        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(json));
            var root = doc.RootElement;
            double w = root.GetProperty("width").GetDouble(), h = root.GetProperty("height").GetDouble();
            _stage.Width = w;
            _stage.Height = h;
            if (root.TryGetProperty("parts", out var parts)) BuildParts(parts);
            else BuildLegacy(root, dir, key, w, h);
        }
        catch (Exception ex)
        {
            App.LogCrash($"Skin {key}.json", ex); // bad file: draw nothing rather than crash the page
        }
        Paint();
    }

    private static string ZoneOf(string id) { int dot = id.IndexOf('.'); return dot < 0 ? id : id[..dot]; }

    private Zone ZoneFor(string id)
    {
        string z = ZoneOf(id);
        if (!_zones.TryGetValue(z, out var zone)) _zones[z] = zone = new Zone();
        return zone;
    }

    private void BuildParts(JsonElement parts)
    {
        foreach (var p in parts.EnumerateArray())
        {
            string id = p.GetProperty("id").GetString() ?? "";
            string role = p.GetProperty("role").GetString() ?? "detail";
            string zoneName = ZoneOf(id);
            bool live = ZoneBits.ContainsKey(zoneName);

            if (role == "text")
            {
                double size = p.GetProperty("size").GetDouble();
                var tb = new TextBlock
                {
                    Text = p.GetProperty("text").GetString(), FontSize = size, Foreground = InkBrush,
                    FontWeight = new Windows.UI.Text.FontWeight { Weight = (ushort)(p.TryGetProperty("weight", out var fw) ? fw.GetInt32() : 700) },
                    CharacterSpacing = 120, Width = 400, TextAlignment = TextAlignment.Center, IsHitTestVisible = false,
                };
                Canvas.SetLeft(tb, p.GetProperty("x").GetDouble() - 200);
                Canvas.SetTop(tb, p.GetProperty("y").GetDouble() - size * 0.98); // y is the baseline
                _stage.Children.Add(tb);
                if (live) ZoneFor(id).Texts.Add(tb);
                continue;
            }

            double sw = p.GetProperty("w").GetDouble();
            var path = new Microsoft.UI.Xaml.Shapes.Path
            {
                Data = (Geometry)XamlBindingHelper.ConvertValue(typeof(Geometry), p.GetProperty("d").GetString()),
                StrokeThickness = sw, Stroke = InkBrush,
                StrokeLineJoin = PenLineJoin.Round, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round,
                IsHitTestVisible = false,
            };
            if (p.TryGetProperty("fill", out _)) path.Fill = InkBrush; // solid shapes (logos, letters): filled, thin edge
            if (p.TryGetProperty("zone", out _)) { path.Stroke = null; path.StrokeThickness = 0; } // invisible until pressed
            if (p.TryGetProperty("dash", out var dash))
            {
                var dc = new DoubleCollection(); // XAML dashes are in multiples of the stroke width
                foreach (var v in (dash.GetString() ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries))
                    dc.Add(double.Parse(v, CultureInfo.InvariantCulture) / sw);
                path.StrokeDashArray = dc;
            }

            var group = new TransformGroup();
            if (p.TryGetProperty("rot", out var rot))
                group.Children.Add(new RotateTransform { Angle = rot[0].GetDouble(), CenterX = rot[1].GetDouble(), CenterY = rot[2].GetDouble() });
            if (role == "stick")
            {
                var move = new TranslateTransform();
                group.Children.Add(move);
                var z = ZoneFor(id);
                z.Moves.Add(move);
                if (p.TryGetProperty("travel", out var tr)) z.Travel = tr.GetDouble();
            }
            if (group.Children.Count > 0) path.RenderTransform = group;

            if (live)
            {
                var zone = ZoneFor(id);
                if (role == "glyph") zone.Glyphs.Add(path);
                else if (role is "button" or "stick" or "trigger" && id == zoneName)
                {
                    // the part that is the button itself: clickable, fills when pressed
                    path.Fill = HitFill;
                    path.IsHitTestVisible = true;
                    path.Tapped += (_, e) =>
                    {
                        if (ZoneKeys.TryGetValue(zoneName, out var k)) { ZoneClicked?.Invoke(k); e.Handled = true; }
                    };
                    zone.Shapes.Add(path);
                }
            }
            _stage.Children.Add(path);
        }
    }

    /// Version 1 skins: a line-art image with hit-zones on top.
    private void BuildLegacy(JsonElement root, string dir, string key, double w, double h)
    {
        string image = IOPath.Combine(dir, root.TryGetProperty("image", out var im) ? im.GetString() ?? key + ".png" : key + ".png");
        if (File.Exists(image))
            _stage.Children.Add(new Image { Source = new BitmapImage(new Uri(image)), Stretch = Stretch.Fill, Width = w, Height = h });
        if (!root.TryGetProperty("controls", out var controls)) return;
        foreach (var c in controls.EnumerateObject())
        {
            var v = c.Value;
            string shape = v.GetProperty("shape").GetString() ?? "circle";
            double x = v.GetProperty("x").GetDouble(), y = v.GetProperty("y").GetDouble();
            Shape s;
            if (shape == "rect")
            {
                double zw = v.GetProperty("w").GetDouble(), zh = v.GetProperty("h").GetDouble();
                double r = v.TryGetProperty("r", out var rr) ? rr.GetDouble() : 8;
                s = new Rectangle { Width = zw, Height = zh, RadiusX = r, RadiusY = r };
                Canvas.SetLeft(s, x - zw / 2); Canvas.SetTop(s, y - zh / 2);
            }
            else
            {
                double r = v.GetProperty("r").GetDouble();
                s = new Ellipse { Width = r * 2, Height = r * 2 };
                Canvas.SetLeft(s, x - r); Canvas.SetTop(s, y - r);
            }
            s.Fill = HitFill;
            string zoneName = c.Name;
            s.Tapped += (_, e) => { if (ZoneKeys.TryGetValue(zoneName, out var k)) { ZoneClicked?.Invoke(k); e.Handled = true; } };
            _stage.Children.Add(s);
            ZoneFor(zoneName).Shapes.Add(s);
        }
    }

    /// Call at UI rate with the latest engine state (the throttled snapshot, not the input path).
    public void Update(uint buttons, float lx, float ly, float rx, float ry, float l2 = 0, float r2 = 0)
    {
        _lastButtons = buttons;
        _l2 = l2; _r2 = r2;
        Paint();
        Move("stick_l", lx, ly);
        Move("stick_r", rx, ry);
    }

    private readonly Dictionary<int, Brush> _analog = new();

    private Brush AnalogFill(float v)
    {
        int a = 40 + (int)(200 * Math.Clamp(v, 0f, 1f));
        a -= a % 8; // a handful of shared brushes, not one per frame
        if (!_analog.TryGetValue(a, out var b)) _analog[a] = b = new SolidColorBrush(Color.FromArgb((byte)a, InkV, InkV, InkV));
        return b;
    }

    private void Paint()
    {
        foreach (var (name, zone) in _zones)
        {
            bool on = ZoneBits.TryGetValue(name, out var bit) && (_lastButtons & (uint)bit) != 0;
            float analog = name == "trigger_l" ? _l2 : name == "trigger_r" ? _r2 : 0;
            Brush fill = on ? PressFill : analog > 0.02f ? AnalogFill(analog) : name == _selectedZone ? SelectFill : HitFill;
            foreach (var s in zone.Shapes) if (!ReferenceEquals(s.Fill, fill)) s.Fill = fill;
            foreach (var g in zone.Glyphs)
            {
                var ink = on ? DarkBrush : InkBrush;
                g.Stroke = ink;
                if (g.Fill != null) g.Fill = ink;
            }
            foreach (var t in zone.Texts) t.Foreground = on ? DarkBrush : InkBrush;
        }
    }

    private void Move(string zone, float x, float y)
    {
        if (!_zones.TryGetValue(zone, out var z)) return;
        foreach (var m in z.Moves)
        {
            m.X = x * z.Travel;
            m.Y = -y * z.Travel; // engine: +Y is up; screen: +Y is down
        }
    }
}
