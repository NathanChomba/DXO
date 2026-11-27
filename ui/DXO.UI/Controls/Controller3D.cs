using System;
using System.IO;
using System.Text.Json;
using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Markup;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Animation;
using Microsoft.UI.Xaml.Media.Media3D;
using DXO.UI.Native;
using IOPath = System.IO.Path;
using XPath = Microsoft.UI.Xaml.Shapes.Path;

namespace DXO.UI.Controls;

/// The controller drawing as a solid object in 3D: the line-art body is
/// extruded into a slab (stacked copies of the outline behind the face), the
/// live drawing sits on the front, and the whole thing tilts as the real
/// controller is tilted.
///
/// It uses XAML's own 3D transforms, which the system compositor draws on its
/// own thread on the GPU: no extra libraries, nothing loaded until the page
/// that holds it opens, and it only redraws when the tilt or a button changes.
/// The input path never waits on it: it reads the same throttled state
/// snapshot the other pages use. With 3D off it is the flat drawing.
public sealed class Controller3D : UserControl
{
    private const double W = 1600, H = 1100, Margin = 140;
    private const int Layers = 16;          // slices of the extruded body
    private const double Depth = 4.5;       // gap between slices (skin units)
    private const double MaxTilt = 28;      // degrees, so the face always stays readable

    private readonly Grid _stage = new() { Width = W + 2 * Margin, Height = H + 2 * Margin };
    private readonly Grid _model = new() { Width = W, Height = H };
    private readonly Grid _slab = new() { Width = W, Height = H, Opacity = 0 };
    private readonly CompositeTransform3D _tilt = new() { CenterX = W / 2, CenterY = H / 2 };

    private string? _slabKey;
    private bool _is3D;
    private bool _haveRest;
    private double _restPitch, _restRoll, _pitch, _roll;

    private static readonly Brush Wall = new SolidColorBrush(ColorHelper.FromArgb(0xFF, 0x0E, 0x0E, 0x0E));
    private static readonly Brush WallEdge = new SolidColorBrush(ColorHelper.FromArgb(0xFF, 0x2A, 0x2A, 0x2A));
    private static readonly Brush Face = new SolidColorBrush(ColorHelper.FromArgb(0xFF, 0x15, 0x15, 0x15));

    /// The live drawing on the front face: highlights, clicks and presses work as on every page.
    public ControllerVisualizer Visualizer { get; } = new() { Width = W, Height = H };

    public Controller3D()
    {
        _model.Children.Add(_slab);
        _model.Children.Add(Visualizer);
        _model.Transform3D = _tilt;
        _stage.Children.Add(_model);
        Content = new Viewbox { Stretch = Stretch.Uniform, Child = _stage };
    }

    /// Turn the 3D view on or off. On: the slab fades in behind the face once it is built.
    public bool Is3D
    {
        get => _is3D;
        set
        {
            if (_is3D == value) return;
            _is3D = value;
            if (value)
            {
                _stage.Transform3D = new PerspectiveTransform3D { Depth = 1500 };
                BuildSlab();
                Fade(_slab, 1);
            }
            else
            {
                _slab.Opacity = 0;
                _tilt.RotationX = _tilt.RotationY = 0;
                _stage.Transform3D = null;
                _haveRest = false;
            }
        }
    }

    public void LoadSkin(string key)
    {
        _skinKey = key;
        Visualizer.LoadSkin(key);
        if (_is3D) BuildSlab();
    }

    /// Feed one state snapshot: buttons and sticks for the drawing, the accelerometer for the tilt.
    public void Update(DxoState s)
    {
        Visualizer.Update(s.Buttons, s.LX, s.LY, s.RX, s.RY, s.L2, s.R2);
        if (!_is3D) return;
        if (s.AccelX == 0 && s.AccelY == 0 && s.AccelZ == 0) return; // no motion sensor

        // Gravity gives an absolute tilt that doesn't drift. Measured against
        // the way the pad was held when the page opened, which counts as level.
        double pitch = Math.Atan2(s.AccelZ, s.AccelY) * 180 / Math.PI;
        double roll = Math.Atan2(s.AccelX, s.AccelY) * 180 / Math.PI;
        if (!_haveRest) { _restPitch = pitch; _restRoll = roll; _haveRest = true; }
        // drift back to level slowly, so a new resting grip becomes the new level
        _restPitch += Wrap(pitch - _restPitch) * 0.004;
        _restRoll += Wrap(roll - _restRoll) * 0.004;

        double tp = Math.Clamp(Wrap(pitch - _restPitch), -MaxTilt, MaxTilt);
        double tr = Math.Clamp(Wrap(roll - _restRoll), -MaxTilt, MaxTilt);
        _pitch += (tp - _pitch) * 0.35; // light smoothing; the sensor is noisy
        _roll += (tr - _roll) * 0.35;
        if (Math.Abs(_tilt.RotationX - _pitch) > 0.05 || Math.Abs(_tilt.RotationY - _roll) > 0.05)
        {
            _tilt.RotationX = _pitch;
            _tilt.RotationY = -_roll;
        }
    }

    /// Hold still: make the current grip level again.
    public void Recenter() => _haveRest = false;

    private static double Wrap(double a) => a > 180 ? a - 360 : a < -180 ? a + 360 : a;

    /// Copies of the body outline stepped back in depth, back to front, then a
    /// filled face right behind the drawing. XAML draws in order, so this reads
    /// as a solid slab for any tilt the clamp allows.
    private void BuildSlab()
    {
        string? key = SkinKey();
        if (key == _slabKey) return;
        _slabKey = key;
        _slab.Children.Clear();
        string? body = BodyPath(key);
        if (body is null) return;
        for (int i = Layers; i >= 0; i--)
        {
            var p = new XPath
            {
                Data = (Geometry)XamlBindingHelper.ConvertValue(typeof(Geometry), body),
                Fill = i == 0 ? Face : Wall,
                Stroke = WallEdge,
                StrokeThickness = i == Layers ? 7 : 5,
                StrokeLineJoin = PenLineJoin.Round,
                IsHitTestVisible = false,
                Transform3D = new CompositeTransform3D { TranslateZ = -i * Depth - 1 },
            };
            _slab.Children.Add(p);
        }
    }

    private string? _skinKey;
    private string? SkinKey() => _skinKey;

    private static string? BodyPath(string? key)
    {
        try
        {
            string dir = IOPath.Combine(AppContext.BaseDirectory, "Skins");
            string file = IOPath.Combine(dir, (key ?? "dualsense") + ".json");
            if (!File.Exists(file)) file = IOPath.Combine(dir, "dualsense.json");
            using var doc = JsonDocument.Parse(File.ReadAllText(file));
            if (!doc.RootElement.TryGetProperty("parts", out var parts)) return null;
            foreach (var p in parts.EnumerateArray())
                if (p.GetProperty("role").GetString() == "silhouette") return p.GetProperty("d").GetString(); // from src\silhouette.py
        }
        catch { }
        return null;
    }

    private static void Fade(UIElement e, double to)
    {
        var a = new DoubleAnimation { To = to, Duration = new Duration(TimeSpan.FromMilliseconds(260)), EnableDependentAnimation = false };
        Storyboard.SetTarget(a, e);
        Storyboard.SetTargetProperty(a, "Opacity");
        var sb = new Storyboard();
        sb.Children.Add(a);
        sb.Begin();
    }
}
