using System;
using System.Collections.Generic;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Animation;
using Microsoft.UI.Xaml.Shapes;
using Windows.Foundation;
using Windows.UI;

namespace DXO.UI.Overlay;

/// The quick-menu wheel itself, drawn in code on a 1000 x 1000 canvas: a
/// ring of key-like wedges (one per item, the first at the top, then
/// clockwise) round a hub that names the pointed-at item. The overlay window
/// and the Shortcuts page preview both use it, so they always match.
/// Colours, the focus ring and the badges come from OverlayTheme, the same
/// design language as the on-screen keyboard.
public sealed class RadialArt
{
    public const double Design = 1000, C = Design / 2;
    public const double HubRadius = 232, InnerRadius = 250, OuterRadius = 478, IconRadius = 368;
    public const double Gutter = 8, IconSize = 76, FocusScale = 1.06, IdleOpacity = 0.62;
    public const double SelectedOpacity = 0.78, HubOpacity = 0.55;
    private static readonly TimeSpan FocusTime = TimeSpan.FromMilliseconds(75);

    public Canvas Root { get; } = new() { Width = Design, Height = Design };

    private readonly OverlayPalette _p;
    private readonly SolidColorBrush _raised;
    private readonly List<Item> _items = new();
    private readonly Path _tracker;
    private readonly RotateTransform _trackerTurn = new() { CenterX = C, CenterY = C };
    private readonly TextBlock _title, _desc;
    private int _selected = -1;
    private bool _flash;

    private sealed class Item
    {
        public required string Label, Type;
        public required Path Fill, Ring, Glow;
        public required CompositeTransform IconScale;
        public required FrameworkElement Icon;
        public double Centre; // radians, clockwise from up
    }

    public RadialArt(OverlayPalette p, IReadOnlyList<(string Label, string Type)> items, BadgeStyle badges, bool hubPrompt = true)
    {
        _p = p;
        _raised = new SolidColorBrush(Mix(Colour(p.Key), Colour(p.Text), 0.05));

        // Hub: a disc in the keyboard's panel colour.
        var hub = new Ellipse { Width = 2 * HubRadius, Height = 2 * HubRadius, Fill = p.Panel, Opacity = HubOpacity };
        Canvas.SetLeft(hub, C - HubRadius);
        Canvas.SetTop(hub, C - HubRadius);
        Root.Children.Add(hub);

        int n = items.Count;
        double seg = n > 0 ? 2 * Math.PI / n : 0;
        for (int i = 0; i < n; i++)
        {
            double a0 = -seg / 2 + i * seg, a1 = a0 + seg;
            var shape = RoundedWedge(InnerRadius, OuterRadius, a0, a1, Gutter, OverlayTheme.KeyRadius, 0);
            double grow = OverlayTheme.RingOffset + OverlayTheme.RingThickness / 2;
            var glow = new Path
            {
                Data = RoundedWedge(InnerRadius, OuterRadius, a0, a1, Gutter, OverlayTheme.KeyRadius, grow + OverlayTheme.GlowSpread / 2),
                Stroke = p.Glow, StrokeThickness = OverlayTheme.GlowSpread + OverlayTheme.RingThickness, Visibility = Visibility.Collapsed,
            };
            var ring = new Path
            {
                Data = RoundedWedge(InnerRadius, OuterRadius, a0, a1, Gutter, OverlayTheme.KeyRadius, grow),
                Stroke = p.Ring, StrokeThickness = OverlayTheme.RingThickness, Visibility = Visibility.Collapsed,
            };
            var fill = new Path { Data = shape, Fill = p.Key, Opacity = IdleOpacity };
            Root.Children.Add(glow);
            Root.Children.Add(fill);
            Root.Children.Add(ring);

            double mid = (a0 + a1) / 2;
            var at = Pt(IconRadius, mid);
            var scale = new CompositeTransform { CenterX = 24, CenterY = 24, ScaleX = IconSize / 48, ScaleY = IconSize / 48 };
            var icon = new Path
            {
                Data = OverlayTheme.Geo(IconFor(items[i].Type)),
                Fill = p.Text, Opacity = 0.85, Width = 48, Height = 48, Stretch = Stretch.None,
                RenderTransform = scale,
            };
            Canvas.SetLeft(icon, at.X - 24);
            Canvas.SetTop(icon, at.Y - 24);
            Root.Children.Add(icon);
            _items.Add(new Item { Label = items[i].Label, Type = items[i].Type, Fill = fill, Ring = ring, Glow = glow, IconScale = scale, Icon = icon, Centre = mid });
        }

        // The stick pointer: a short bright arc on the hub's edge that follows
        // the stick's exact angle (the highlight snaps to the nearest item).
        _tracker = new Path
        {
            Data = ArcGeometry(HubRadius - 7, -18 * Math.PI / 180, 18 * Math.PI / 180),
            Stroke = p.Ring, StrokeThickness = 4,
            StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round,
            RenderTransform = _trackerTurn, Visibility = Visibility.Collapsed,
        };
        Root.Children.Add(_tracker);

        // Hub text: what this is, the pointed-at item, what it does, the prompt.
        var stack = new StackPanel { Width = 380, HorizontalAlignment = HorizontalAlignment.Center };
        stack.Children.Add(Text("Quick menu", 22, FontWeights.Medium, p.Muted));
        _title = Text("", 40, FontWeights.SemiBold, p.Text);
        _title.Margin = new Thickness(0, 64, 0, 0);
        stack.Children.Add(_title);
        _desc = Text("", 21, FontWeights.Normal, p.Muted);
        _desc.Margin = new Thickness(0, 4, 0, 0);
        stack.Children.Add(_desc);
        if (hubPrompt)
        {
            var use = Prompt(OverlayTheme.Badge(PadButton.South, badges, p), "Use", 22, p);
            use.Margin = new Thickness(0, 34, 0, 0);
            stack.Children.Add(use);
        }
        Canvas.SetLeft(stack, C - 190);
        Canvas.SetTop(stack, C - 142);
        Root.Children.Add(stack);
        Select(-1, false);
    }

    public int Count => _items.Count;

    /// The item's name and what it does, for the side card.
    public (string Label, string Description) Describe(int i) =>
        i >= 0 && i < _items.Count ? (_items[i].Label, Description(_items[i].Type)) : ("", "");

    /// Highlight item `i` (-1 = none); `flash` = it was just carried out.
    public void Select(int i, bool flash)
    {
        if (i == _selected && flash == _flash) return;
        int old = _selected;
        _selected = i;
        _flash = flash;
        for (int k = 0; k < _items.Count; k++)
        {
            var it = _items[k];
            bool on = k == i;
            it.Fill.Fill = on ? (flash ? _p.Flash : _raised) : _p.Key;
            it.Fill.Opacity = on ? SelectedOpacity : IdleOpacity;
            it.Ring.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
            it.Glow.Visibility = it.Ring.Visibility;
            it.Icon.Opacity = on ? 1 : 0.85;
        }
        if (old != i)
        {
            if (old >= 0 && old < _items.Count) ScaleIcon(_items[old], 1);
            if (i >= 0 && i < _items.Count) ScaleIcon(_items[i], FocusScale);
        }
        bool any = i >= 0 && i < _items.Count;
        _title.Text = any ? _items[i].Label : "";
        _desc.Text = any ? Description(_items[i].Type) : "Point with a stick";
    }

    /// Where the hub pointer points: the stick's angle in turns clockwise
    /// from up, or null to sit on the highlighted item (hidden if none).
    public void Point(double? turns)
    {
        double? deg = turns is >= 0 ? turns * 360
            : _selected >= 0 && _selected < _items.Count ? _items[_selected].Centre * 180 / Math.PI : null;
        _tracker.Visibility = deg is null ? Visibility.Collapsed : Visibility.Visible;
        if (deg is double d) _trackerTurn.Angle = d;
    }

    private static void ScaleIcon(Item it, double focus)
    {
        double to = IconSize / 48 * focus;
        var sb = new Storyboard();
        foreach (var prop in new[] { "ScaleX", "ScaleY" })
        {
            var a = new DoubleAnimation
            {
                To = to, Duration = FocusTime,
                EasingFunction = new ExponentialEase { EasingMode = EasingMode.EaseOut, Exponent = 5 },
            };
            Storyboard.SetTarget(a, it.IconScale);
            Storyboard.SetTargetProperty(a, prop);
            sb.Children.Add(a);
        }
        sb.Begin();
    }

    // ---- what each kind of item does (the hub and side card say it) ----

    public static string Description(string type) => type switch
    {
        "media_play_pause" => "Plays or pauses media",
        "media_next" => "Skips to the next track",
        "media_prev" => "Goes back a track",
        "volume_up" or "volume_down" => "Stays open, press again",
        "mute" => "Mutes or unmutes the PC",
        "screenshot" => "Saves a screenshot",
        "toggle_keyboard" => "Opens the on-screen keyboard",
        "toggle_window" => "Shows or hides DXO",
        "power_off" => "Turns this controller off",
        "keys" => "Presses its keys",
        "launch" => "Opens its app, file or link",
        _ => "",
    };

    /// DXO's own menu, for the Shortcuts preview when nothing is customised
    /// (matches radial.rs `default_items`).
    public static readonly (string Label, string Type)[] Defaults =
    {
        ("Play / pause", "media_play_pause"), ("Next track", "media_next"), ("Volume up", "volume_up"),
        ("Keyboard", "toggle_keyboard"), ("Screenshot", "screenshot"), ("Mute", "mute"),
        ("Volume down", "volume_down"), ("Previous track", "media_prev"),
    };

    // ---- solid icons, 48 x 48, drawn for DXO ----

    private const string Speaker = "M4,17 L13,17 L25,7 L25,41 L13,31 L4,31 Z";
    private const string Wave1 = " M29.5,17 L32,14.5 A13,13 0 0 1 32,33.5 L29.5,31 A9.5,9.5 0 0 0 29.5,17 Z";
    private const string Wave2 = " M34.5,11.5 L37,9 A21,21 0 0 1 37,39 L34.5,36.5 A17.5,17.5 0 0 0 34.5,11.5 Z";

    public static string IconFor(string type) => type switch
    {
        "media_play_pause" => "M6,8 L23,24 L6,40 Z M28,9 L33.5,9 L33.5,39 L28,39 Z M37.5,9 L43,9 L43,39 L37.5,39 Z",
        "media_next" => "M5,9 L22,24 L5,39 Z M20,9 L37,24 L20,39 Z M37.5,9 L42.5,9 L42.5,39 L37.5,39 Z",
        "media_prev" => "M43,9 L26,24 L43,39 Z M28,9 L11,24 L28,39 Z M10.5,9 L5.5,9 L5.5,39 L10.5,39 Z",
        "volume_up" => Speaker + Wave1 + Wave2,
        "volume_down" => Speaker + Wave1,
        "mute" => Speaker + " M28.53,18.36 L31.47,15.64 L44.47,29.64 L41.53,32.36 Z M44.47,18.36 L41.53,15.64 L28.53,29.64 L31.47,32.36 Z",
        "screenshot" => "F0 M16,9 L32,9 L35,15 L46,15 L46,40 L2,40 L2,15 L13,15 Z M24,17 A10,10 0 1 0 24.01,17 Z M24,21.5 A5.5,5.5 0 1 0 24.01,21.5 Z",
        "toggle_keyboard" => "F0 M1,12 L47,12 L47,36 L1,36 Z M5,16 L5,20 L9,20 L9,16 Z M12,16 L12,20 L16,20 L16,16 Z M19,16 L19,20 L23,20 L23,16 Z M26,16 L26,20 L30,20 L30,16 Z M33,16 L33,20 L43,20 L43,16 Z M5,23 L5,27 L12,27 L12,23 Z M15,23 L15,27 L19,27 L19,23 Z M22,23 L22,27 L26,27 L26,23 Z M29,23 L29,27 L33,27 L33,23 Z M36,23 L36,27 L43,27 L43,23 Z M11,30 L11,33 L37,33 L37,30 Z",
        "toggle_window" => "F0 M3,8 L45,8 L45,40 L3,40 Z M7,16 L7,36 L41,36 L41,16 Z",
        "power_off" => "M22,4 L26,4 L26,24 L22,24 Z M34.32,11.26 A18,18 0 1 1 13.68,11.26 L15.97,14.53 A14,14 0 1 0 32.03,14.53 Z",
        "keys" => "F0 M8,8 L40,8 L40,40 L8,40 Z M12,12 L12,32 L36,32 L36,12 Z",
        "launch" => "M6,10 L24,10 L24,14 L10,14 L10,38 L34,38 L34,24 L38,24 L38,42 L6,42 Z M28,6 L42,6 L42,20 L38,20 L38,12.8 L22.8,28 L20,25.2 L35.2,10 L28,10 Z",
        _ => "M24,12 A12,12 0 1 0 24.01,12 Z",
    };

    // ---- geometry ----

    private static Point Pt(double r, double a) => new(C + r * Math.Sin(a), C - r * Math.Cos(a));

    /// A wedge from `a0` to `a1` (radians, clockwise from up) between radii
    /// `ri` and `ro`, its sides pulled in so neighbours keep a constant `gap`,
    /// with corners rounded to `rad` like a key. `grow` > 0 gives the outline
    /// that far outside it (the focus ring and its glow).
    public static Geometry RoundedWedge(double ri, double ro, double a0, double a1, double gap, double rad, double grow)
    {
        double s = gap / 2 + rad, rO = ro - rad, rI = ri + rad, t = rad + grow;
        double aOL = a0 + Math.Asin(s / rO), aOR = a1 - Math.Asin(s / rO);
        double aIR = a1 - Math.Asin(s / rI), aIL = a0 + Math.Asin(s / rI);
        var pts = new List<Point>();
        void Arc(Point c, double r, double from, double to, int steps)
        {
            for (int k = 0; k <= steps; k++)
            {
                double f = from + (to - from) * k / steps;
                pts.Add(new Point(c.X + r * Math.Sin(f), c.Y - r * Math.Cos(f)));
            }
        }
        var centre = new Point(C, C);
        Arc(centre, rO + t, aOL, aOR, 48);
        Arc(Pt(rO, aOR), t, aOR, a1 + Math.PI / 2, 8);
        Arc(Pt(rI, aIR), t, a1 + Math.PI / 2, aIR + Math.PI, 8);
        Arc(centre, rI - t, aIR, aIL, 32);
        Arc(Pt(rI, aIL), t, aIL + Math.PI, a0 + 1.5 * Math.PI, 8);
        Arc(Pt(rO, aOL), t, a0 + 1.5 * Math.PI, aOL + 2 * Math.PI, 8);
        return Poly(pts, closed: true);
    }

    /// An open arc at radius `r` from `a0` to `a1`.
    public static Geometry ArcGeometry(double r, double a0, double a1)
    {
        var pts = new List<Point>();
        for (int k = 0; k <= 24; k++)
        {
            double f = a0 + (a1 - a0) * k / 24;
            pts.Add(Pt(r, f));
        }
        return Poly(pts, closed: false);
    }

    private static Geometry Poly(List<Point> pts, bool closed)
    {
        var seg = new PolyLineSegment();
        for (int i = 1; i < pts.Count; i++) seg.Points.Add(pts[i]);
        var fig = new PathFigure { StartPoint = pts[0], IsClosed = closed, IsFilled = closed };
        fig.Segments.Add(seg);
        var g = new PathGeometry();
        g.Figures.Add(fig);
        return g;
    }

    // ---- small helpers ----

    public static TextBlock Text(string s, double size, Windows.UI.Text.FontWeight weight, Brush brush) => new()
    {
        Text = s, FontFamily = OverlayTheme.Font, FontSize = size, FontWeight = weight, Foreground = brush,
        TextAlignment = TextAlignment.Center, HorizontalAlignment = HorizontalAlignment.Stretch,
        TextTrimming = TextTrimming.CharacterEllipsis, TextWrapping = TextWrapping.NoWrap,
    };

    /// A badge (scaled up 25% to sit with the hub's larger type) and its label.
    public static StackPanel Prompt(FrameworkElement badge, string label, double size, OverlayPalette p)
    {
        badge.RenderTransform = new ScaleTransform { ScaleX = 1.25, ScaleY = 1.25, CenterX = badge.Width / 2, CenterY = OverlayTheme.BadgeSize / 2 };
        badge.VerticalAlignment = VerticalAlignment.Center;
        badge.Margin = new Thickness(0, 0, 6, 0);
        var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Spacing = 6 };
        row.Children.Add(badge);
        var t = new TextBlock { Text = label, FontFamily = OverlayTheme.Font, FontSize = size, FontWeight = FontWeights.Medium, Foreground = p.Text, VerticalAlignment = VerticalAlignment.Center };
        row.Children.Add(t);
        return row;
    }

    /// D-pad left / right, drawn like the keyboard's pill badges.
    public static FrameworkElement StepBadge(OverlayPalette p)
    {
        var g = new Grid { Width = 30, Height = OverlayTheme.BadgeSize, IsHitTestVisible = false };
        g.Children.Add(new Border { Background = p.BadgeFill, CornerRadius = new CornerRadius(6) });
        g.Children.Add(new Path
        {
            Data = OverlayTheme.Geo("M9,12 L21,12 M12.5,8.5 L9,12 L12.5,15.5 M17.5,8.5 L21,12 L17.5,15.5"),
            Stroke = p.BadgeGlyph, StrokeThickness = 1.8,
            StrokeLineJoin = PenLineJoin.Round, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round,
            Width = 30, Height = 24, Stretch = Stretch.None,
        });
        return g;
    }

    private static Color Colour(SolidColorBrush b) => b.Color;

    private static Color Mix(Color a, Color b, double t) => Color.FromArgb(255,
        (byte)(a.R + (b.R - a.R) * t), (byte)(a.G + (b.G - a.G) * t), (byte)(a.B + (b.B - a.B) * t));
}
