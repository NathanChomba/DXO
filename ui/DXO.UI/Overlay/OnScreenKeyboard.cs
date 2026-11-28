using System;
using Microsoft.UI.Dispatching;
using DXO.UI.Native;

namespace DXO.UI.Overlay;

/// Shows and hides DXO's overlay windows as the engine opens and closes
/// them: the on-screen keyboard (PS + Options, Circle, a text box in DXO)
/// and the quick menu (PS + R3). Keeps the picture up to date while one is
/// open. Runs for the app's whole life, including while DXO sits in the tray.
public sealed class OnScreenKeyboard
{
    private static readonly TimeSpan Idle = TimeSpan.FromMilliseconds(60);
    private static readonly TimeSpan Live = TimeSpan.FromMilliseconds(16);

    private readonly DispatcherQueueTimer _timer;
    private KeyboardOverlay? _keyboard;
    private RadialOverlay? _menu;
    private bool _keyboardShown, _menuShown;
    private double _scale;
    private (double Scale, double X, double Y) _menuPlace;

    private static (double Scale, double X, double Y) MenuPlacement() =>
        (App.Settings.QuickMenuScale, App.Settings.QuickMenuOffsetX, App.Settings.QuickMenuOffsetY);
    private bool _errorLogged;
    // Settings opt-in: open by itself when a text field gets focus.
    private TextFieldWatcher? _watcher;
    private int _focusSeen;
    private bool _autoOpened;

    /// The keyboard or quick menu was asked for but the engine refused: a
    /// game is in front and the controller is in Native mode.
    public event Action? Refused;

    public OnScreenKeyboard(DispatcherQueue dq)
    {
        _timer = dq.CreateTimer();
        _timer.Interval = Idle;
        _timer.Tick += (_, _) => Tick();
        _timer.Start();
    }

    private void Tick()
    {
        try
        {
            if (App.Engine is not { } engine) return;
            if (engine.TakeOskRefused()) Refused?.Invoke();
            // Settings opt-in: Windows' own keyboard, for a pad emulated as Xbox.
            if (engine.TakeOskExternalToggle() && !TouchKeyboard.Toggle())
                engine.SetOskOpen(true); // Windows wouldn't show its keyboard: use DXO's

            // ---- keyboard ----
            DxoOsk o = engine.GetOsk();
            bool open = o.Open != 0;
            open = AutoOpen(engine, open);
            if (open && o.Open == 0) o = engine.GetOsk();
            if (open && !_keyboardShown)
            {
                _keyboard ??= new KeyboardOverlay(); // built the first time it is needed
                _keyboard.ApplyTheme(App.Settings.KeyboardTheme, App.Settings.KeyboardBadges, KindOf(engine, o.Owner));
                _scale = App.Settings.KeyboardScale;
                _keyboard.Place(_scale);
                _keyboard.Update(o, engine);
                _keyboard.ShowNoActivate();
                _keyboardShown = true;
            }
            else if (!open && _keyboardShown)
            {
                _keyboard?.HideOverlay();
                _keyboardShown = false;
                _autoOpened = false;
                SaveDock(o);
            }
            else if (open && _keyboard is not null)
            {
                if (_scale != App.Settings.KeyboardScale) // the size slider moved
                {
                    _scale = App.Settings.KeyboardScale;
                    _keyboard.Place(_scale);
                }
                _keyboard.Update(o, engine);
            }

            // ---- quick menu ----
            DxoRadial r = engine.GetRadial();
            bool menu = r.Open != 0;
            if (menu && !_menuShown)
            {
                _menu ??= new RadialOverlay();
                _menu.ApplyTheme(App.Settings.KeyboardTheme, App.Settings.KeyboardBadges, KindOf(engine, r.Owner));
                _menu.Update(r, engine);
                _menuPlace = MenuPlacement();
                _menu.Place(_menuPlace.Scale, _menuPlace.X, _menuPlace.Y);
                _menu.ShowMenu();
                _menuShown = true;
            }
            else if (!menu && _menuShown)
            {
                _menu?.Update(r, engine); // one last paint so the next opening starts clean
                _menu?.HideMenu();
                _menuShown = false;
            }
            else if (menu && _menu is not null)
            {
                if (MenuPlacement() != _menuPlace) // a Settings slider moved
                {
                    _menuPlace = MenuPlacement();
                    _menu.Place(_menuPlace.Scale, _menuPlace.X, _menuPlace.Y);
                }
                _menu.Update(r, engine);
            }

            var want = _keyboardShown || _menuShown ? Live : Idle;
            if (_timer.Interval != want) _timer.Interval = want;
        }
        catch (Exception ex)
        {
            if (!_errorLogged) App.LogCrash("Overlay", ex); // once, not 60 times a second
            _errorLogged = true;
        }
    }

    /// Settings opt-in: open the keyboard when a text field in another app
    /// gets focus while the controller is the thing in use, and close it again
    /// when focus moves off text (only if it opened by itself). Returns
    /// whether the keyboard is open now.
    private bool AutoOpen(DxoEngine engine, bool open)
    {
        bool want = App.Settings.KeyboardAutoOpen && App.Settings.OnScreenKeyboard;
        if (!want)
        {
            _watcher?.Dispose();
            _watcher = null;
            return open;
        }
        if (_watcher is null)
        {
            _watcher = new TextFieldWatcher();
            return open;
        }
        if (!_watcher.TakeChange(ref _focusSeen, out bool isText)) return open;
        if (isText && !open)
        {
            // The controller came last: it was used no longer ago than the mouse
            // or keyboard (DXO's own key presses count as the controller's), and
            // recently. A click into a text field with the mouse does nothing.
            uint pad = engine.PadIdleMs, other = TextFieldWatcher.InputIdleMs();
            if (pad < 10_000 && pad <= other + 250 && engine.SetOskOpen(true))
            {
                _autoOpened = true;
                return true;
            }
        }
        else if (!isText && open && _autoOpened)
        {
            engine.SetOskOpen(false);
            return false;
        }
        return open;
    }

    /// Remember docked / floating and the floating position for next time.
    private static void SaveDock(DxoOsk o)
    {
        var s = App.Settings;
        if (s.KeyboardDocked == o.Docked && Math.Abs(s.KeyboardPosX - o.PosX) < 0.001 && Math.Abs(s.KeyboardPosY - o.PosY) < 0.001) return;
        s.KeyboardDocked = o.Docked;
        s.KeyboardPosX = o.PosX;
        s.KeyboardPosY = o.PosY;
        s.Save();
    }

    private static byte KindOf(DxoEngine engine, byte slot)
    {
        foreach (var p in engine.ListPads())
            if (p.Slot == slot) return p.Kind;
        return 0;
    }

    /// The app is closing: a hidden window left behind would keep it running.
    public void Shutdown()
    {
        _timer.Stop();
        _watcher?.Dispose();
        _watcher = null;
        try { _keyboard?.Close(); } catch { }
        try { _menu?.Close(); } catch { }
        _keyboard = null;
        _menu = null;
    }
}
