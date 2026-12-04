using System;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Media;
using DXO.UI.ViewModels;

namespace DXO.UI.Controls;

/// One stick's tuning card: response graph, live position, curve and deadzones.
/// Load() fills it from a StickModel, Changed fires on every edit, Read() writes back.
public sealed partial class StickPanel : UserControl
{
    public event Action? Changed;

    private bool _loading = true;
    private string _curve = "linear";      // linear | smooth | precise | fast | custom
    private CurveModel _custom = new();     // a hand-made curve from the file, kept as is
    private bool _square;                   // axial deadzone (engine: mapping.rs shape_stick_square)

    public StickPanel()
    {
        InitializeComponent();
        _loading = false;
    }

    public string Title { get => TitleText.Text; set => TitleText.Text = value; }

    public void Load(StickModel s)
    {
        _loading = true;
        Inner.Value = Math.Clamp(s.Deadzone, 0, 0.5);
        Outer.Value = Math.Clamp(s.Outer, 0.5, 1);
        Anti.Value = Math.Clamp(s.AntiDeadzone, 0, 0.4);
        Invert.IsOn = s.InvertY;
        _square = s.Square;
        var c = s.Curve;
        switch (c.Type)
        {
            case "linear": _curve = "linear"; break;
            case "smooth": _curve = "smooth"; Strength.Value = Math.Clamp(c.Amount ?? 0.4, 0, 1); break;
            case "power" when (c.Exponent ?? 1) >= 1: _curve = "precise"; Strength.Value = Math.Clamp(((c.Exponent ?? 1) - 1) / 2, 0, 1); break;
            case "power": _curve = "fast"; Strength.Value = Math.Clamp((1 - (c.Exponent ?? 1)) / 0.8, 0, 1); break;
            default: _curve = "custom"; _custom = c; break;
        }
        _loading = false;
        ShowCurveChoice();
        ShowShape();
        Redraw();
    }

    public void Read(StickModel s)
    {
        s.Deadzone = (float)Math.Round(Inner.Value, 2);
        s.Outer = (float)Math.Round(Math.Max(Outer.Value, Inner.Value + 0.05), 2);
        s.AntiDeadzone = (float)Math.Round(Anti.Value, 2);
        s.InvertY = Invert.IsOn;
        s.Square = _square;
        s.Curve = CurrentCurve();
    }

    private CurveModel CurrentCurve()
    {
        double k = Strength.Value;
        return _curve switch
        {
            "smooth" => new CurveModel { Type = "smooth", Amount = (float)Math.Round(k, 2) },
            "precise" => CurveModel.Power((float)Math.Round(1 + k * 2, 2)),
            "fast" => CurveModel.Power((float)Math.Round(1 - k * 0.8, 2)),
            "custom" => _custom,
            _ => new CurveModel { Type = "linear" },
        };
    }

    /// Engine math (mapping.rs): radial inner deadzone, outer limit, curve, then anti-deadzone.
    private double Shape(double mag)
    {
        double inner = Inner.Value, outer = Math.Max(Outer.Value, inner + 0.01);
        if (mag <= inner) return 0;
        double t = Math.Clamp((mag - inner) / (outer - inner), 0, 1);
        double y = CurrentCurve().Apply(t);
        double anti = Anti.Value;
        return y <= 0 ? 0 : anti + (1 - anti) * y;
    }

    // ---- edits ----

    private void Curve_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not ToggleButton b || b.Tag is not string tag) return;
        if (_curve != tag)
        {
            _curve = tag;
            _loading = true;
            Strength.Value = tag switch { "smooth" => 0.4, "precise" => 0.4, "fast" => 0.5, _ => Strength.Value };
            _loading = false;
        }
        ShowCurveChoice();
        Edited();
    }

    private void ShowCurveChoice()
    {
        foreach (var b in new[] { CurveLinear, CurveSmooth, CurvePrecise, CurveFast })
            b.IsChecked = (string)b.Tag == _curve;
        StrengthRow.Visibility = _curve is "smooth" or "precise" or "fast" ? Visibility.Visible : Visibility.Collapsed;
        CustomNote.Visibility = _curve == "custom" ? Visibility.Visible : Visibility.Collapsed;
    }

    private void Slider_Changed(object sender, RangeBaseValueChangedEventArgs e)
    {
        if (InnerValue is null || AntiValue is null) return; // still building
        Edited();
    }

    private void Invert_Toggled(object sender, RoutedEventArgs e) => Edited();

    private void Shape_Click(object sender, RoutedEventArgs e)
    {
        _square = ReferenceEquals(sender, ShapeSquare);
        ShowShape();
        Edited();
    }

    private void ShowShape()
    {
        ShapeRound.IsChecked = !_square;
        ShapeSquare.IsChecked = _square;
        ShapeNote.Text = _square ? "Each axis on its own" : "Same in every direction";
        OuterRing.Visibility = InnerDisc.Visibility = _square ? Visibility.Collapsed : Visibility.Visible;
        OuterBox.Visibility = InnerCross.Visibility = _square ? Visibility.Visible : Visibility.Collapsed;
    }

    private void Edited()
    {
        Redraw();
        if (!_loading) Changed?.Invoke();
    }

    // ---- drawing ----

    private void Redraw()
    {
        if (CurvePath is null) return;
        InnerValue.Text = $"{Inner.Value * 100:0}%";
        OuterValue.Text = $"{Outer.Value * 100:0}%";
        AntiValue.Text = $"{Anti.Value * 100:0}%";
        StrengthValue.Text = $"{Strength.Value * 100:0}%";

        const double size = 200;
        InnerShade.Width = Inner.Value * size;
        Canvas.SetLeft(OuterShade, Outer.Value * size);
        OuterShade.Width = Math.Max(0, (1 - Outer.Value) * size);

        var fig = new PathFigure { StartPoint = new Windows.Foundation.Point(0, size) };
        var line = new PolyLineSegment();
        for (int i = 0; i <= 100; i++)
        {
            double x = i / 100.0;
            line.Points.Add(new Windows.Foundation.Point(x * size, size - Shape(x) * size));
        }
        fig.Segments.Add(line);
        var geo = new PathGeometry();
        geo.Figures.Add(fig);
        CurvePath.Data = geo;

        const double r = 61;
        double ring = r * 2 * Outer.Value;
        OuterRing.Width = OuterRing.Height = ring;
        InnerDisc.Width = InnerDisc.Height = Math.Max(2, r * 2 * Inner.Value);
        OuterBox.Width = OuterBox.Height = ring * 0.92;
        // Square deadzone: a cross of two bands, one per axis.
        double band = Math.Max(1, r * Inner.Value), c0 = 64, len = r;
        var g = new GeometryGroup();
        g.Children.Add(new RectangleGeometry { Rect = new Windows.Foundation.Rect(c0 - band, c0 - len, band * 2, len * 2) });
        g.Children.Add(new RectangleGeometry { Rect = new Windows.Foundation.Rect(c0 - len, c0 - band, len * 2, band * 2) });
        InnerCross.Data = g;
    }

    /// Live stick position (raw, -1..1, y up). Called from the page's throttled UI snapshot.
    public void ShowLive(float x, float y)
    {
        double mag, outMag;
        if (_square)
        {
            // Per axis: show the axis that's pushed furthest.
            double ox = Shape(Math.Abs(x)), oy = Shape(Math.Abs(y));
            mag = Math.Max(Math.Abs(x), Math.Abs(y));
            outMag = Math.Max(ox, oy);
        }
        else
        {
            mag = Math.Min(1, Math.Sqrt(x * x + y * y));
            outMag = Shape(mag);
        }
        LiveText.Text = $"x {x:0.00}  y {y:0.00}";
        InOutText.Text = $"in {mag * 100:0}% → out {outMag * 100:0}%";

        const double size = 200;
        double gx = mag * size, gy = size - outMag * size;
        Canvas.SetLeft(LiveDot, gx - 5);
        Canvas.SetTop(LiveDot, gy - 5);
        var g = new PathGeometry();
        var f = new PathFigure { StartPoint = new Windows.Foundation.Point(gx, size) };
        var seg = new PolyLineSegment();
        seg.Points.Add(new Windows.Foundation.Point(gx, gy));
        seg.Points.Add(new Windows.Foundation.Point(0, gy));
        f.Segments.Add(seg);
        g.Figures.Add(f);
        LiveGuide.Data = mag > 0.02 ? g : null;

        const double c = 64, r = 59;
        Canvas.SetLeft(PadDot, c + x * r - 5);
        Canvas.SetTop(PadDot, c - y * r - 5);
    }
}
