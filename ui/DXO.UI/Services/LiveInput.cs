using System;
using Microsoft.UI.Xaml;
using DXO.UI.Native;

namespace DXO.UI.Services;

/// A page with a live input preview (Buttons, Sticks and triggers, Live input).
/// On such a page the sticks only ever feed the preview, never navigation.
public interface ILivePage
{
    /// Enter Live as soon as the page opens (the Live input view does).
    bool AutoLive { get; }

    /// In Live: a real button was pressed (edge). The Buttons page jumps to its label.
    void OnLiveButton(DxoButtons button) { }
}

/// Browse and Live, the two ways the controller drives DXO.
///
/// Browse (default): the D-pad moves focus, L1/R1 switch tabs, Cross selects,
/// Circle goes back, the right stick scrolls. The left stick moves focus only
/// with a large deadzone and a slow repeat, and never on a live page or when
/// it would change a setting (a focused slider).
///
/// Live (editing pages): every input goes to the preview and nothing in the
/// window moves. Hold Circle (Settings: 0.5 to 1.5 s, default 0.8) to leave;
/// a ring fills while you hold. A quick Circle tap is just a button press.
/// The mouse, Esc and the cue's Exit button leave too.
public static class LiveInput
{
    /// The page on screen that has a live preview, if any.
    public static ILivePage? Page { get; private set; }

    public static bool IsLive { get; private set; }

    /// Live state or hold progress changed (0..1, 0 = not holding).
    public static event Action? Changed;

    public static double HoldProgress { get; private set; }

    /// Hold time to leave Live, from Settings.
    public static TimeSpan HoldTime => TimeSpan.FromSeconds(Math.Clamp(App.Settings.LiveHoldSeconds, 0.5, 1.5));

    /// A live page opened (pages call this from OnNavigatedTo).
    public static void Enter(ILivePage page)
    {
        Page = page;
        IsLive = page.AutoLive && App.Settings.ControllerNavigation;
        HoldProgress = 0;
        Changed?.Invoke();
    }

    /// The live page closed (pages call this from OnNavigatedFrom).
    public static void Leave(ILivePage page)
    {
        if (!ReferenceEquals(Page, page)) return;
        Page = null;
        IsLive = false;
        HoldProgress = 0;
        Changed?.Invoke();
    }

    /// The page's "Test with controller" button (or Cross on the preview).
    public static void Start()
    {
        if (Page is null) return;
        IsLive = true;
        HoldProgress = 0;
        Changed?.Invoke();
    }

    /// Hold Circle, Esc, the mouse, or the cue's Exit button.
    public static void Stop()
    {
        if (!IsLive) return;
        IsLive = false;
        HoldProgress = 0;
        Changed?.Invoke();
    }

    internal static void SetHold(double progress)
    {
        progress = Math.Clamp(progress, 0, 1);
        if (Math.Abs(progress - HoldProgress) < 0.01) return;
        HoldProgress = progress;
        Changed?.Invoke();
    }
}

/// A page with its own tab bar: Back first lands on the tabs, then the sidebar.
public interface ITabbedPage
{
    /// Move focus to the tab bar. False if it's already there (then Back goes to the sidebar).
    bool FocusTabs();
}
