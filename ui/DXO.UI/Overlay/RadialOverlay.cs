using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text.Json;
using Microsoft.UI;
using Microsoft.UI.Composition;
using Microsoft.UI.Text;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Animation;
using Microsoft.UI.Xaml.Shapes;
using Windows.Graphics;
using DXO.UI.Native;

namespace DXO.UI.Overlay;

/// The quick menu: a wheel of actions over the whole screen. As with the
/// keyboard, the engine owns it (crates/dxo-core/src/radial.rs) and this
/// window only draws it: which items there are, which one is pointed at, and
/// where the stick is.
///
/// The window covers the screen the game is on but is fully see-through:
/// the game stays clear and only a soft shadow sits right behind the wheel
/// so it reads over bright scenes. Like every overlay it cannot appear over
/// an exclusive-fullscreen game.
public sealed class RadialOverlay : OverlayWindow
{
    /// The wheel is laid out on a 1920 x 1080 page, like the mockup, then scaled to the screen.
    private const double PageW = 1920, PageH = 1080, WheelScale = 0.95;
    private static readonly TimeSpan OpenTime = TimeSpan.FromMilliseconds(110), CloseTime = TimeSpan.FromMilliseconds(80);

    private readonly Grid _root = new();
    private readonly Canvas _page = new() { Width = PageW, Height = PageH };
    private readonly Viewbox _view;
    private readonly CompositeTransform _zoom = new();
    private RadialArt? _art;
    private TextBlock? _cardCount, _cardTitle, _cardDesc;
    private Storyboard? _anim;

    private OverlayPalette _p = OverlayTheme.Dark();
    private string _themeName = "", _badgeSetting = "";
    private BadgeStyle _badges;
    private readonly List<(string Label, string Type)> _items = new();

    private uint _rev;
    private bool _built, _showing;
    private int _painted = -2;
    private bool _paintedFlash;
    private uint _fired;
    private DateTime _flashUntil;

    public RadialOverlay()
    {
        Title = "DXO quick menu";
        SetRoundCorners(false); // it covers the whole screen

        // See-through window: the game shows behind, untouched. (A full-screen
        // blur and dim hid too much of the game, so there is none.)
        SystemBackdrop = new SeeThroughBackdrop(blur: false);
        MakePerPixelTransparent(Hwnd);

        _page.RenderTransform = new CompositeTransform { CenterX = PageW / 2, CenterY = PageH / 2 };
        _view = new Viewbox { Stretch = Stretch.Uniform, Child = _page, RenderTransformOrigin = new Windows.Foundation.Point(0.5, 0.5), RenderTransform = _zoom };
        _root.Children.Add(_view);
        Content = _root;
        ApplyTheme(App.Settings.KeyboardTheme, App.Settings.KeyboardBadges, 0);
    }

    /// Colours and badges, the same as the keyboard's (Settings, and the kind
    /// of controller driving the menu when badges are on Auto).
    public void ApplyTheme(string theme, string badges, byte padKind)
    {
        var style = OverlayTheme.StyleFor(padKind, badges);
        if (theme == _themeName && badges == _badgeSetting && style == _badges) return;
        _themeName = theme;
        _badgeSetting = badges;
        _badges = style;
        _p = OverlayTheme.For(theme);

        _built = false; // redraw the wheel in the new colours
    }

    /// Cover the screen the game is on. `scale` is the quick menu's size
    /// setting (1.0 = 100%); `offsetX` / `offsetY` move the wheel and its card
    /// from the centre by that share of the screen's width / height
    /// (negative = left / up). The window itself stays full-screen.
    public void Place(double scale, double offsetX, double offsetY)
    {
        IntPtr fg = GetForegroundWindow();
        var id = Win32Interop.GetWindowIdFromWindow(fg != IntPtr.Zero ? fg : Hwnd);
        RectInt32 b = DisplayArea.GetFromWindowId(id, DisplayAreaFallback.Primary).OuterBounds;
        AppWindow.MoveAndResize(b);

        double dpi = GetDpiForWindow(Hwnd) / 96.0;
        if (dpi <= 0) dpi = 1;
        double w = b.Width / dpi, h = b.Height / dpi;
        double s = Math.Clamp(scale, 0.4, 1.3);
        _zoom.ScaleX = _zoom.ScaleY = s;
        _zoom.TranslateX = Math.Clamp(offsetX, -0.4, 0.4) * w;
        _zoom.TranslateY = Math.Clamp(offsetY, -0.4, 0.4) * h;

        // The card sits right of the wheel; flip it to the left when it would
        // run off the right edge.
        double k = Math.Min(w / PageW, h / PageH) * s; // page units -> DIPs
        _cardOnLeft = w / 2 + _zoom.TranslateX + (CardRight - PageW / 2) * k > w;
        PositionCard();
    }

    private const double CardLeft = 1440, CardWidth = 360, CardRight = CardLeft + CardWidth;
    private bool _cardOnLeft;
    private Border? _card;

    private void PositionCard()
    {
        if (_card is not null) Canvas.SetLeft(_card, _cardOnLeft ? PageW - CardRight : CardLeft);
    }

    /// Show it with a quick grow-and-fade (110 ms).
    public void ShowMenu()
    {
        _showing = true;
        Animate(from: 0, to: 1, fromScale: 0.95, OpenTime, new ExponentialEase { EasingMode = EasingMode.EaseOut, Exponent = 7 }, null);
        ShowNoActivate();
    }

    /// Fade it out (80 ms), then hide the window.
    public void HideMenu()
    {
        _showing = false;
        Animate(from: null, to: 0, fromScale: null, CloseTime, new QuadraticEase { EasingMode = EasingMode.EaseIn }, () =>
        {
            if (!_showing) HideOverlay();
        });
    }

    private void Animate(double? from, double to, double? fromScale, TimeSpan time, EasingFunctionBase ease, Action? done)
    {
        _anim?.Stop();
        var sb = new Storyboard();
        void Add(DependencyObject target, string prop, double? f, double t)
        {
            var a = new DoubleAnimation { From = f, To = t, Duration = time, EasingFunction = ease };
            Storyboard.SetTarget(a, target);
            Storyboard.SetTargetProperty(a, prop);
            sb.Children.Add(a);
        }
        Add(_root, "Opacity", from, to);
        double scaleTo = to > 0 ? 1 : 0.97;
        var turn = (CompositeTransform)_page.RenderTransform;
        Add(turn, "ScaleX", fromScale, scaleTo);
        Add(turn, "ScaleY", fromScale, scaleTo);
        if (done is not null) sb.Completed += (_, _) => done();
        _anim = sb;
        sb.Begin();
    }

    public void Update(DxoRadial r, DxoEngine engine)
    {
        if (!_built || r.Rev != _rev)
        {
            Build(engine.RadialLayoutJson);
            _rev = r.Rev;
            _built = true;
        }
        if (_art is null) return;
        var now = DateTime.UtcNow;
        if (r.Fired != _fired)
        {
            _fired = r.Fired;
            _flashUntil = now + OverlayTheme.FlashTime;
        }
        int selected = r.Selected == 255 || r.Selected >= _art.Count ? -1 : r.Selected;
        bool flash = now < _flashUntil;
        if (selected != _painted || flash != _paintedFlash)
        {
            _painted = selected;
            _paintedFlash = flash;
            _art.Select(selected, flash);
            var (label, desc) = _art.Describe(selected);
            if (_cardCount is not null) _cardCount.Text = selected >= 0 ? $"{selected + 1} / {_art.Count}" : $"{_art.Count} items";
            if (_cardTitle is not null) _cardTitle.Text = selected >= 0 ? label : "Quick menu";
            if (_cardDesc is not null) _cardDesc.Text = selected >= 0 ? desc + "." : "Point with a stick, or step with the D-pad.";
        }
        _art.Point(r.Angle >= 0 ? r.Angle : null);
    }

    /// Draw the wheel and the side card for the engine's items.
    private void Build(string json)
    {
        _items.Clear();
        _painted = -2;
        if (!string.IsNullOrEmpty(json))
        {
            using var doc = JsonDocument.Parse(json);
            foreach (var item in doc.RootElement.GetProperty("items").EnumerateArray())
                _items.Add((item.GetProperty("label").GetString() ?? "", item.TryGetProperty("type", out var t) ? t.GetString() ?? "" : ""));
        }

        _page.Children.Clear();
        _page.Children.Add(Halo());

        _art = new RadialArt(_p, _items, _badges);
        _art.Root.RenderTransform = new ScaleTransform { ScaleX = WheelScale, ScaleY = WheelScale, CenterX = RadialArt.C, CenterY = RadialArt.C };
        Canvas.SetLeft(_art.Root, PageW / 2 - RadialArt.C);
        Canvas.SetTop(_art.Root, PageH / 2 - RadialArt.C);
        _page.Children.Add(_art.Root);
        _page.Children.Add(BuildCard());
    }

    /// A soft shadow just behind the wheel, fading to nothing a little past
    /// its edge, so the wheel reads over bright scenes while the rest of the
    /// game stays clear. Light theme: a soft light halo instead.
    private Ellipse Halo()
    {
        const double size = 1260;
        var c = _p.IsLight ? Windows.UI.Color.FromArgb(0, 0xEB, 0xEB, 0xEB) : Windows.UI.Color.FromArgb(0, 0x08, 0x08, 0x08);
        Windows.UI.Color A(byte a) => Windows.UI.Color.FromArgb(a, c.R, c.G, c.B);
        var g = new RadialGradientBrush { Center = new(0.5, 0.5), GradientOrigin = new(0.5, 0.5), RadiusX = 0.5, RadiusY = 0.5 };
        g.GradientStops.Add(new GradientStop { Offset = 0, Color = A(0x33) });
        g.GradientStops.Add(new GradientStop { Offset = 0.66, Color = A(0x26) });
        g.GradientStops.Add(new GradientStop { Offset = 0.82, Color = A(0x0D) });
        g.GradientStops.Add(new GradientStop { Offset = 1, Color = A(0) });
        var e = new Ellipse { Width = size, Height = size, Fill = g, IsHitTestVisible = false };
        Canvas.SetLeft(e, PageW / 2 - size / 2);
        Canvas.SetTop(e, PageH / 2 - size / 2);
        return e;
    }

    /// The card to the right of the wheel: n / count, the item, what it does,
    /// and the other prompts. Same panel, type and badges as the keyboard.
    private Border BuildCard()
    {
        var stack = new StackPanel { Spacing = 6 };
        _cardCount = Left(RadialArt.Text("", 20, FontWeights.Medium, _p.Muted));
        _cardTitle = Left(RadialArt.Text("", 30, FontWeights.SemiBold, _p.Text));
        _cardDesc = Left(RadialArt.Text("", 20, FontWeights.Normal, _p.Muted));
        _cardDesc.TextWrapping = TextWrapping.Wrap;
        stack.Children.Add(_cardCount);
        stack.Children.Add(_cardTitle);
        stack.Children.Add(_cardDesc);
        stack.Children.Add(new Border { Height = 1, Background = _p.Edge, Margin = new Thickness(0, 10, 0, 8) });
        var prompts = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 22 };
        prompts.Children.Add(Row(OverlayTheme.Badge(PadButton.East, _badges, _p), "Close"));
        prompts.Children.Add(Row(RadialArt.StepBadge(_p), "Step"));
        stack.Children.Add(prompts);

        var card = new Border
        {
            Width = CardWidth,
            Padding = new Thickness(24, 20, 24, 20),
            CornerRadius = new CornerRadius(10),
            Background = _p.Panel,
            Opacity = 0.75,
            Child = stack,
        };
        Canvas.SetTop(card, 470);
        _card = card;
        PositionCard();
        return card;
    }

    private StackPanel Row(FrameworkElement badge, string label)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        badge.VerticalAlignment = VerticalAlignment.Center;
        row.Children.Add(badge);
        row.Children.Add(new TextBlock { Text = label, FontFamily = OverlayTheme.Font, FontSize = 18, Foreground = _p.Text, VerticalAlignment = VerticalAlignment.Center });
        return row;
    }

    private static TextBlock Left(TextBlock t)
    {
        t.TextAlignment = TextAlignment.Left;
        return t;
    }

    // ---- see-through window ----

    /// A transparent backdrop brush alone is drawn as opaque black. A layered
    /// window (alpha 255) with the DWM frame extended over the whole client
    /// area makes DWM honour the per-pixel alpha of what XAML draws.
    private static void MakePerPixelTransparent(IntPtr hwnd)
    {
        long ex = GetWindowLongPtrW(hwnd, GWL_EXSTYLE).ToInt64();
        SetWindowLongPtrW(hwnd, GWL_EXSTYLE, new IntPtr(ex | WS_EX_LAYERED));
        SetLayeredWindowAttributes(hwnd, 0, 255, LWA_ALPHA);
        var m = new MARGINS { Left = -1, Right = -1, Top = -1, Bottom = -1 };
        DwmExtendFrameIntoClientArea(hwnd, ref m);
        // No Windows 11 window border: it would draw a thin line round the
        // whole screen. Windows 10 ignores this.
        uint none = DWMWA_COLOR_NONE;
        DwmSetWindowAttribute(hwnd, DWMWA_BORDER_COLOR, ref none, sizeof(uint));
    }

    /// The window's backdrop: Windows' blur of what is behind it, or nothing
    /// at all. Either way the window itself is transparent, so the vignette
    /// and the wheel are all that is drawn on top of the game.
    private sealed class SeeThroughBackdrop : SystemBackdrop
    {
        private readonly bool _blur;
        private Windows.UI.Composition.Compositor? _compositor;

        public SeeThroughBackdrop(bool blur) => _blur = blur;

        protected override void OnTargetConnected(ICompositionSupportsSystemBackdrop target, XamlRoot root)
        {
            base.OnTargetConnected(target, root);
            SystemDispatcher.Ensure();
            _compositor ??= new Windows.UI.Composition.Compositor();
            target.SystemBackdrop = _blur
                ? _compositor.CreateHostBackdropBrush()
                : _compositor.CreateColorBrush(Windows.UI.Color.FromArgb(0, 0, 0, 0));
        }

        protected override void OnTargetDisconnected(ICompositionSupportsSystemBackdrop target)
        {
            target.SystemBackdrop = null;
            base.OnTargetDisconnected(target);
        }
    }

    /// Windows.UI.Composition needs a Windows.System dispatcher queue on the thread.
    private static class SystemDispatcher
    {
        private static object? _controller;

        public static void Ensure()
        {
            if (Windows.System.DispatcherQueue.GetForCurrentThread() is not null || _controller is not null) return;
            var options = new DispatcherQueueOptions { dwSize = Marshal.SizeOf<DispatcherQueueOptions>(), threadType = 2, apartmentType = 2 };
            if (CreateDispatcherQueueController(options, out IntPtr controller) == 0) _controller = controller;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct DispatcherQueueOptions
        {
            public int dwSize;
            public int threadType;    // DQTYPE_THREAD_CURRENT
            public int apartmentType; // DQTAT_COM_STA
        }

        [DllImport("CoreMessaging.dll")]
        private static extern int CreateDispatcherQueueController(DispatcherQueueOptions options, out IntPtr controller);
    }

    // ---- Win32 ----

    private const int GWL_EXSTYLE = -20;
    private const long WS_EX_LAYERED = 0x00080000;
    private const uint LWA_ALPHA = 0x2;
    private const int DWMWA_BORDER_COLOR = 34;
    private const uint DWMWA_COLOR_NONE = 0xFFFFFFFE;
    [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref uint value, int size);

    [StructLayout(LayoutKind.Sequential)]
    private struct MARGINS { public int Left, Right, Top, Bottom; }

    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern uint GetDpiForWindow(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern IntPtr GetWindowLongPtrW(IntPtr hwnd, int index);
    [DllImport("user32.dll")] private static extern IntPtr SetWindowLongPtrW(IntPtr hwnd, int index, IntPtr value);
    [DllImport("user32.dll")] private static extern bool SetLayeredWindowAttributes(IntPtr hwnd, uint key, byte alpha, uint flags);
    [DllImport("dwmapi.dll")] private static extern int DwmExtendFrameIntoClientArea(IntPtr hwnd, ref MARGINS margins);
}
