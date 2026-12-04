using CommunityToolkit.Mvvm.ComponentModel;
using Microsoft.UI.Xaml;
using DXO.UI.Native;

namespace DXO.UI.ViewModels;

/// One connected controller: its sidebar circle, its Home card and its panel all read this. Updated in place (by slot) so
/// the pills don't flicker while numbers change.
public partial class PadViewModel : ObservableObject
{
    public int Slot { get; }
    /// Stable hardware id: settings follow the controller, not the slot.
    public string Id { get; private set; } = "";

    [ObservableProperty] private string _name = "";
    [ObservableProperty] private string _kindText = "";
    [ObservableProperty] private bool _bluetooth;
    [ObservableProperty] private string _transportGlyph = "";
    [ObservableProperty] private string _transportText = "";
    [ObservableProperty] private string _rateText = "";
    [ObservableProperty] private string _batteryText = "";
    /// Width of the battery gauge's fill, 0..14 px.
    [ObservableProperty] private double _batteryFill;
    [ObservableProperty] private bool _batteryLow;
    [ObservableProperty] private bool _charging;
    [ObservableProperty] private bool _hidden;
    [ObservableProperty] private Visibility _hiddenVisibility = Visibility.Collapsed;
    [ObservableProperty] private string _profile = "";
    [ObservableProperty] private bool _isSelected;
    [ObservableProperty] private string _gamesSee = "";
    [ObservableProperty] private byte _target;
    [ObservableProperty] private string _playerText = "";
    /// The controller's lightbar colour, shown as the pill's dot.
    [ObservableProperty] private Microsoft.UI.Xaml.Media.SolidColorBrush _lightBrush = new(Microsoft.UI.Colors.Gray);
    /// Engine pad kind (1 DS4, 2 DualSense, ...), picks the drawing.
    [ObservableProperty] private byte _kind;

    // ---- sidebar circle: number in the middle, battery as the ring ----
    [ObservableProperty] private string _number = "";
    [ObservableProperty] private Microsoft.UI.Xaml.Media.DoubleCollection _ringDash = new();
    [ObservableProperty] private Microsoft.UI.Xaml.Media.Brush _ringBrush = White;
    [ObservableProperty] private Visibility _ringVisibility = Visibility.Collapsed;
    [ObservableProperty] private Visibility _chargingVisibility = Visibility.Collapsed;
    /// Amber dot: a real fault (no reports, or the virtual pad isn't running).
    [ObservableProperty] private Visibility _faultVisibility = Visibility.Collapsed;
    [ObservableProperty] private string _faultText = "";
    /// Filled while its panel is open.
    [ObservableProperty] private Microsoft.UI.Xaml.Media.Brush _circleFill = Res("DxoSurface");
    [ObservableProperty] private string _circleTip = "";
    /// Battery line under the number: "Charging", "Low", "" ...
    [ObservableProperty] private string _batteryNote = "";
    /// "82%", or "--" when the pad doesn't report a battery.
    [ObservableProperty] private string _batteryPercentText = "";
    [ObservableProperty] private Microsoft.UI.Xaml.Media.Brush _batteryBrush = White;
    [ObservableProperty] private Visibility _connectedVisibility = Visibility.Visible;
    /// USB or Bluetooth glyph on the circle.
    [ObservableProperty] private string _transportBadge = "";
    /// Grey pause badge: this pad runs native (or emulation is stopped).
    [ObservableProperty] private Visibility _stateBadgeVisibility = Visibility.Collapsed;
    private System.DateTime? _faultSince;
    private static readonly string NL = System.Environment.NewLine;

    private static Microsoft.UI.Xaml.Media.Brush Res(string key) => (Microsoft.UI.Xaml.Media.Brush)Application.Current.Resources[key];
    private static readonly Microsoft.UI.Xaml.Media.Brush White = new Microsoft.UI.Xaml.Media.SolidColorBrush(Microsoft.UI.Colors.White);
    private int _ringPct = -2;
    private bool _ringLow;

    public void SetOpen(bool open) => CircleFill = Res(open ? "DxoSurfaceRaised" : "DxoSurface");

    /// Light colour needs re-reading (new controller in this slot, profile or setting changed).
    public bool LightStale { get; set; } = true;

    /// Accent ring when this is the controller being edited, else none.
    /// Used by the Profiles-page controller strip to show the selection.
    public Microsoft.UI.Xaml.Media.Brush SelectionBrush => IsSelected
        ? (Microsoft.UI.Xaml.Media.Brush)Application.Current.Resources["DxoAccent"]
        : Transparent;

    private static readonly Microsoft.UI.Xaml.Media.SolidColorBrush Transparent = new(Microsoft.UI.Colors.Transparent);

    partial void OnIsSelectedChanged(bool value) => OnPropertyChanged(nameof(SelectionBrush));

    public PadViewModel(int slot) => Slot = slot;

    public void Update(PadInfo p, bool emulationOn = true)
    {
        if (Id != p.Id || Profile != p.Profile) LightStale = true;
        Id = p.Id;
        Name = p.Name.Length == 0 ? "Controller" : p.Name;
        KindText = p.Kind switch { 1 => "DualShock 4", 2 => "DualSense", 3 => "DualSense Edge", 4 => "Generic gamepad", 5 => "Switch Pro Controller", _ => "Controller" };
        Bluetooth = p.Bluetooth;
        TransportGlyph = p.Bluetooth ? "" : ""; // Segoe Fluent: Bluetooth / USB
        TransportText = p.Bluetooth ? "Bluetooth" : "USB";
        RateText = $"{p.ReportsPerSec} Hz";
        bool known = p.BatteryPercent != 255;
        Charging = p.BatteryStatus is 2 or 3;
        BatteryText = !known ? "--" : Charging ? $"{p.BatteryPercent}% ⚡" : $"{p.BatteryPercent}%";
        BatteryFill = known ? System.Math.Max(1, 14.0 * p.BatteryPercent / 100.0) : 0;
        BatteryLow = known && !Charging && p.BatteryPercent <= 15;
        Hidden = p.Hidden;
        HiddenVisibility = p.Hidden ? Visibility.Visible : Visibility.Collapsed;
        Profile = p.Profile;
        IsSelected = p.Selected;
        Target = p.Target;
        GamesSee = !p.VirtualActive ? "Your real controller" : p.Target == 2 ? "DualShock 4" : "Xbox 360";
        PlayerText = $"Player {p.Slot + 1}";
        Kind = p.Kind;
        Number = (p.Slot + 1).ToString();

        // Ring: 40 px circle, 3 px stroke. Dash units are stroke widths: pi * 37 / 3.
        const double ringLen = System.Math.PI * 37 / 3;
        int pct = known ? p.BatteryPercent : -1;
        if (pct != _ringPct || BatteryLow != _ringLow)
        {
            _ringPct = pct;
            _ringLow = BatteryLow;
            RingVisibility = known ? Visibility.Visible : Visibility.Collapsed;
            if (known) RingDash = new Microsoft.UI.Xaml.Media.DoubleCollection { System.Math.Max(0.01, ringLen * pct / 100.0), ringLen + 1 };
            RingBrush = BatteryLow ? Res("DxoWarning") : White;
            BatteryBrush = BatteryLow ? Res("DxoWarning") : White;
        }
        ChargingVisibility = Charging ? Visibility.Visible : Visibility.Collapsed;
        BatteryPercentText = known ? $"{p.BatteryPercent}%" : "--";
        BatteryNote = !known ? "No battery" : Charging ? "Charging" : BatteryLow ? "Low" : "";
        // A fault only counts once it has lasted a few seconds: every (re)connect
        // briefly has no reports and no virtual pad yet.
        string fault = p.ReportsPerSec == 0 ? "No input from the controller"
                     : emulationOn && p.Target != 0 && !p.VirtualActive ? "Virtual controller isn't running" : "";
        if (fault.Length == 0) _faultSince = null;
        else _faultSince ??= System.DateTime.UtcNow;
        bool showFault = _faultSince is { } t && (System.DateTime.UtcNow - t).TotalSeconds >= 3;
        FaultText = showFault ? fault : "";
        FaultVisibility = showFault ? Visibility.Visible : Visibility.Collapsed;

        // Circle badges: link (bottom left); fault, or native/stopped (bottom right).
        TransportBadge = TransportGlyph;
        // Native is a normal way to play (Steam Input, games that read the pad): no badge.
        // The pause badge is only for Home's Stop.
        StateBadgeVisibility = !showFault && !emulationOn ? Visibility.Visible : Visibility.Collapsed;
        string state = !emulationOn ? "Emulation stopped: games read the real pad"
                     : p.Target == 0 ? "Native: games and Steam Input read the real pad; DXO chords and quick menu still work"
                     : p.Hidden ? $"Games see a virtual {GamesSee}, real pad hidden" : $"Games see a virtual {GamesSee}, real pad visible too";
        CircleTip = $"{PlayerText} · {Name}" + NL + $"{TransportText} · {RateText}" + (known ? $" · {BatteryText}" : "")
                  + NL + state + (showFault ? NL + FaultText : "");
    }
}
