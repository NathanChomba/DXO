using System;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Markup;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using Windows.UI;

namespace DXO.UI.Overlay;

/// The design language shared by DXO's overlays (the on-screen keyboard and
/// the quick menu): colours for the dark and light themes, the focus ring,
/// corner radii, type, line icons and the controller button badges.
/// Everything is drawn here in code; no Microsoft or game artwork is used.
/// Values match /mnt/project-files/keyboard-redesign/design-tokens.md.
public sealed class OverlayPalette
{
    public required SolidColorBrush Panel { get; init; }
    /// The 1px line along the panel's top edge.
    public required SolidColorBrush Edge { get; init; }
    /// Letter keys and menu items.
    public required SolidColorBrush Key { get; init; }
    /// Esc, Tab, Shift and the other action keys.
    public required SolidColorBrush Action { get; init; }
    /// A key for the 90 ms after it is pressed.
    public required SolidColorBrush Flash { get; init; }
    public required SolidColorBrush Text { get; init; }
    /// Number hints, small labels, the top bar.
    public required SolidColorBrush Muted { get; init; }
    public required SolidColorBrush Ring { get; init; }
    public required SolidColorBrush Glow { get; init; }
    public required SolidColorBrush BadgeFill { get; init; }
    public required SolidColorBrush BadgeGlyph { get; init; }
    public bool IsLight { get; init; }
}

/// Which controller's button names the badges show.
public enum BadgeStyle { PlayStation, Xbox, Nintendo }

/// A controller button, by position (South = Cross / A on the bottom).
public enum PadButton { South, East, West, North, L1, R1, L2, R2, L3, Start, Select }

public static class OverlayTheme
{
    // ---- shape and type ----
    public const double KeyRadius = 7;
    public const double KeyGap = 6;
    public const double RingThickness = 2.5;
    public const double RingOffset = 2;
    public const double GlowSpread = 7;
    public const double BadgeSize = 24;
    /// Badges hang this far outside the key's top-right corner.
    public const double BadgeOverhang = 6;
    public const double IconStroke = 1.6;
    public static readonly TimeSpan FlashTime = TimeSpan.FromMilliseconds(90);
    public static readonly FontFamily Font = new("Segoe UI Variable Text, Segoe UI");
    public const double LetterSize = 30, ActionSize = 19, HintSize = 15, BarSize = 13;

    private static Color C(uint argb) => Color.FromArgb((byte)(argb >> 24), (byte)(argb >> 16), (byte)(argb >> 8), (byte)argb);
    private static SolidColorBrush B(uint argb) => new(C(argb));

    public static OverlayPalette Dark() => new()
    {
        Panel = B(0xFF151515), Edge = B(0xFF252525), Key = B(0xFF252525), Action = B(0xFF1D1D1D),
        Flash = B(0xFF3A3A3A), Text = B(0xFFFFFFFF), Muted = B(0xFF8C8C8C),
        Ring = B(0xFFFFFFFF), Glow = B(0x1AFFFFFF), BadgeFill = B(0xFFE9E9E9), BadgeGlyph = B(0xFF080808),
    };

    public static OverlayPalette Light() => new()
    {
        Panel = B(0xFFEBEBEB), Edge = B(0xFFD6D6D6), Key = B(0xFFFBFBFB), Action = B(0xFFF2F2F2),
        Flash = B(0xFFDCDCDC), Text = B(0xFF080808), Muted = B(0xFF6B6B6B),
        Ring = B(0xFF080808), Glow = B(0x14000000), BadgeFill = B(0xFF151515), BadgeGlyph = B(0xFFFFFFFF),
        IsLight = true,
    };

    /// "Light", "Dark", or "App" (anything else): follow DXO's own theme (Settings > Theme).
    public static OverlayPalette For(string theme) =>
        string.Equals(theme, "Light", StringComparison.OrdinalIgnoreCase) ? Light()
        : string.Equals(theme, "Dark", StringComparison.OrdinalIgnoreCase) ? Dark()
        : Application.Current.RequestedTheme == ApplicationTheme.Light ? Light() : Dark();

    /// The badge style for a controller kind from the engine (1 DS4, 2 DualSense,
    /// 3 Edge, 4 generic, 5 Switch Pro), unless Settings picked one.
    public static BadgeStyle StyleFor(byte kind, string setting) => setting switch
    {
        "PlayStation" => BadgeStyle.PlayStation,
        "Xbox" => BadgeStyle.Xbox,
        _ => kind switch
        {
            1 or 2 or 3 => BadgeStyle.PlayStation,
            5 => BadgeStyle.Nintendo,
            _ => BadgeStyle.Xbox,
        },
    };

    // ---- line icons (24 x 24 boxes, drawn with a 1.6 stroke) ----
    public const string IconBackspace = "M8.2,6 L19.5,6 A1.5,1.5 0 0 1 21,7.5 L21,16.5 A1.5,1.5 0 0 1 19.5,18 L8.2,18 L3,12 Z M11.2,9.4 L16.4,14.6 M16.4,9.4 L11.2,14.6";
    public const string IconEnter = "M18.8,6 L18.8,12 A2.2,2.2 0 0 1 16.6,14.2 L6,14.2 M9.4,10.8 L6,14.2 L9.4,17.6";
    public const string IconShift = "M12,4.5 L18.8,12 L15,12 L15,18.8 L9,18.8 L9,12 L5.2,12 Z";
    public const string IconWin = "M5.2,5.2 L11.2,5.2 L11.2,11.2 L5.2,11.2 Z M12.8,5.2 L18.8,5.2 L18.8,11.2 L12.8,11.2 Z M5.2,12.8 L11.2,12.8 L11.2,18.8 L5.2,18.8 Z M12.8,12.8 L18.8,12.8 L18.8,18.8 L12.8,18.8 Z";
    public const string IconLeft = "M14.2,6.8 L9,12 L14.2,17.2";
    public const string IconRight = "M9.8,6.8 L15,12 L9.8,17.2";
    /// Arrow up off a line: undock (float the panel).
    public const string IconUndock = "M5,4 L19,4 M12,20 L12,8 M8.5,11.5 L12,8 L15.5,11.5";
    /// Arrow down onto a line: dock to the bottom edge.
    public const string IconDock = "M5,20 L19,20 M12,4 L12,16 M8.5,12.5 L12,16 L15.5,12.5";
    public const string IconGear = "M12,9 A3,3 0 1 1 11.99,9 Z M12,2.5 L12,5.5 M12,18.5 L12,21.5 M2.5,12 L5.5,12 M18.5,12 L21.5,12 M5.3,5.3 L7.4,7.4 M16.6,16.6 L18.7,18.7 M5.3,18.7 L7.4,16.6 M16.6,7.4 L18.7,5.3";
    public const string IconSize = "M4,9 L4,4 L9,4 M20,15 L20,20 L15,20 M4,4 L10,10 M20,20 L14,14";
    public const string IconClose = "M6,6 L18,18 M18,6 L6,18";

    public static Geometry Geo(string data) => (Geometry)XamlBindingHelper.ConvertValue(typeof(Geometry), data);

    /// A line icon at `size` pixels in `brush`.
    public static FrameworkElement Icon(string data, double size, Brush brush) => new Viewbox
    {
        Width = size,
        Height = size,
        Child = new Path
        {
            Data = Geo(data),
            Stroke = brush,
            StrokeThickness = IconStroke,
            StrokeLineJoin = PenLineJoin.Round,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round,
            Width = 24,
            Height = 24,
            Stretch = Stretch.None,
        },
    };

    // ---- controller badges ----

    /// The small badge naming the pad button for a key, drawn in DXO's own
    /// shapes: a circle for face buttons and Menu / View, a pill for the rest.
    public static FrameworkElement Badge(PadButton button, BadgeStyle style, OverlayPalette p)
    {
        string? glyph = null;   // a drawn shape inside a circle
        string? text = null;    // a label (in a circle for one letter, else a pill)
        bool circle = true;
        switch (style, button)
        {
            case (BadgeStyle.PlayStation, PadButton.South): glyph = "M8,8 L16,16 M16,8 L8,16"; break;
            case (BadgeStyle.PlayStation, PadButton.East): glyph = "M12,7 A5,5 0 1 1 11.99,7 Z"; break;
            case (BadgeStyle.PlayStation, PadButton.West): glyph = "M7.4,7.4 L16.6,7.4 L16.6,16.6 L7.4,16.6 Z"; break;
            case (BadgeStyle.PlayStation, PadButton.North): glyph = "M12,6.6 L17.6,16.2 L6.4,16.2 Z"; break;
            case (BadgeStyle.PlayStation, PadButton.Start): glyph = "M8,8.5 L16,8.5 M8,12 L16,12 M8,15.5 L16,15.5"; circle = false; break;
            case (BadgeStyle.PlayStation, PadButton.Select): glyph = "M9,6.5 L9,10.5 M12,6.5 L12,10.5 M15,6.5 L15,10.5 M7.5,13.5 L16.5,13.5 L15,17.5 L9,17.5 Z"; circle = false; break;
            case (BadgeStyle.PlayStation, _): text = button switch { PadButton.L1 => "L1", PadButton.R1 => "R1", PadButton.L2 => "L2", PadButton.R2 => "R2", _ => "L3" }; break;

            case (BadgeStyle.Xbox, PadButton.South): text = "A"; break;
            case (BadgeStyle.Xbox, PadButton.East): text = "B"; break;
            case (BadgeStyle.Xbox, PadButton.West): text = "X"; break;
            case (BadgeStyle.Xbox, PadButton.North): text = "Y"; break;
            case (BadgeStyle.Xbox, PadButton.Start): glyph = "M7.5,8.5 L16.5,8.5 M7.5,12 L16.5,12 M7.5,15.5 L16.5,15.5"; break;
            case (BadgeStyle.Xbox, PadButton.Select): glyph = "M6.5,7 L14,7 L14,13 L6.5,13 Z M10,10.5 L17.5,10.5 L17.5,16.5 L10,16.5 Z"; break;
            case (BadgeStyle.Xbox, _): text = button switch { PadButton.L1 => "LB", PadButton.R1 => "RB", PadButton.L2 => "LT", PadButton.R2 => "RT", _ => "LS" }; break;

            // Switch Pro, by position: B bottom, A right, Y left, X top.
            case (BadgeStyle.Nintendo, PadButton.South): text = "B"; break;
            case (BadgeStyle.Nintendo, PadButton.East): text = "A"; break;
            case (BadgeStyle.Nintendo, PadButton.West): text = "Y"; break;
            case (BadgeStyle.Nintendo, PadButton.North): text = "X"; break;
            case (BadgeStyle.Nintendo, PadButton.Start): text = "+"; break;
            case (BadgeStyle.Nintendo, PadButton.Select): text = "−"; break;
            case (BadgeStyle.Nintendo, _): text = button switch { PadButton.L1 => "L", PadButton.R1 => "R", PadButton.L2 => "ZL", PadButton.R2 => "ZR", _ => "LS" }; break;
        }
        if (text is { Length: > 1 }) circle = false;

        double w = circle ? BadgeSize : 30;
        var g = new Grid { Width = w, Height = BadgeSize, IsHitTestVisible = false };
        g.Children.Add(new Border
        {
            Background = p.BadgeFill,
            CornerRadius = new CornerRadius(circle ? BadgeSize / 2 : 6),
        });
        if (glyph is not null)
        {
            g.Children.Add(new Path
            {
                Data = Geo(glyph),
                Stroke = p.BadgeGlyph,
                StrokeThickness = 1.8,
                StrokeLineJoin = PenLineJoin.Round,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
                Width = 24,
                Height = 24,
                Stretch = Stretch.None,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
            });
        }
        else
        {
            g.Children.Add(new TextBlock
            {
                Text = text,
                FontFamily = Font,
                FontWeight = FontWeights.Bold,
                FontSize = circle ? 12 : 11,
                Foreground = p.BadgeGlyph,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
            });
        }
        return g;
    }
}
