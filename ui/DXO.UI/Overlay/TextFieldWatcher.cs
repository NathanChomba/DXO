using System;
using System.Runtime.InteropServices;
using System.Threading;

namespace DXO.UI.Overlay;

/// Notices when a text field in any app gets keyboard focus (Settings opt-in:
/// open DXO's keyboard by itself, as Windows' gamepad keyboard does).
///
/// Windows reports every focus change (a WinEvent hook, out of context, so
/// nothing is injected into other apps); for each one this asks UI
/// Automation what got focus. All of it runs on a thread of its own, never
/// on the UI thread and never near the controller's input path, so it costs
/// no latency. Nothing leaves the PC.
public sealed class TextFieldWatcher : IDisposable
{
    private readonly Thread _thread;
    private uint _threadId;
    private volatile bool _stop;
    private int _seq;           // goes up on every focus change outside DXO
    private volatile bool _isText;
    // The hook callback must stay alive as long as the hook.
    private WinEventProc? _proc;
    private IntPtr _uia;        // IUIAutomation*
    private readonly uint _ownPid = (uint)Environment.ProcessId;

    public TextFieldWatcher()
    {
        _thread = new Thread(Run) { IsBackground = true, Name = "DXO text field watcher" };
        _thread.SetApartmentState(ApartmentState.MTA);
        _thread.Start();
    }

    /// Has focus moved since `seen`? `isText`: it is now on an editable text field.
    public bool TakeChange(ref int seen, out bool isText)
    {
        isText = _isText;
        int now = Volatile.Read(ref _seq);
        if (now == seen) return false;
        seen = now;
        return true;
    }

    private void Run()
    {
        try
        {
            _threadId = GetCurrentThreadId();
            CoInitializeEx(IntPtr.Zero, 0); // COINIT_MULTITHREADED; harmless if already done
            Guid clsid = new("ff48dba4-60ef-4201-aa87-54103eef594e"), iid = new("30cbe57d-d9d0-452a-ab13-7ac5ac4825ee");
            if (CoCreateInstance(ref clsid, IntPtr.Zero, CLSCTX_INPROC_SERVER, ref iid, out _uia) != 0 || _uia == IntPtr.Zero)
                return;
            _proc = OnFocus;
            IntPtr hook = SetWinEventHook(EVENT_OBJECT_FOCUS, EVENT_OBJECT_FOCUS, IntPtr.Zero, _proc, 0, 0,
                WINEVENT_OUTOFCONTEXT | WINEVENT_SKIPOWNPROCESS);
            if (hook == IntPtr.Zero) return;
            while (!_stop && GetMessageW(out MSG msg, IntPtr.Zero, 0, 0) > 0)
            {
                TranslateMessage(ref msg);
                DispatchMessageW(ref msg);
            }
            UnhookWinEvent(hook);
        }
        catch (Exception ex) { App.LogCrash("TextFieldWatcher", ex); }
        finally
        {
            if (_uia != IntPtr.Zero) Release(_uia);
            _uia = IntPtr.Zero;
        }
    }

    private void OnFocus(IntPtr hook, uint ev, IntPtr hwnd, int idObject, int idChild, uint thread, uint time)
    {
        try
        {
            bool? text = FocusedIsText();
            if (text is null) return; // DXO itself, or nothing could be read
            _isText = text.Value;
            Interlocked.Increment(ref _seq);
        }
        catch { /* an app that answers badly must not stop the watcher */ }
    }

    // UI Automation property and control type ids (UIAutomationClient.h).
    private const int UIA_ProcessIdPropertyId = 30002, UIA_ControlTypePropertyId = 30003,
        UIA_IsValuePatternAvailablePropertyId = 30043, UIA_ValueIsReadOnlyPropertyId = 30046;
    private const int UIA_EditControlTypeId = 50004, UIA_DocumentControlTypeId = 50030;

    /// Is the focused element an editable text field? Null for DXO's own
    /// windows or when it can't be asked.
    private unsafe bool? FocusedIsText()
    {
        IntPtr el = IntPtr.Zero;
        // IUIAutomation::GetFocusedElement is vtable slot 8.
        var getFocused = (delegate* unmanaged[Stdcall]<IntPtr, IntPtr*, int>)(*(IntPtr**)_uia)[8];
        if (getFocused(_uia, &el) != 0 || el == IntPtr.Zero) return null;
        try
        {
            if ((uint)IntProp(el, UIA_ProcessIdPropertyId) == _ownPid) return null;
            int type = IntProp(el, UIA_ControlTypePropertyId);
            bool hasValue = BoolProp(el, UIA_IsValuePatternAvailablePropertyId);
            bool readOnly = hasValue && BoolProp(el, UIA_ValueIsReadOnlyPropertyId);
            // A page or document only counts when it can be typed into (a web
            // page body is a read-only document).
            return type == UIA_EditControlTypeId ? !readOnly
                : type == UIA_DocumentControlTypeId && hasValue && !readOnly;
        }
        finally { Release(el); }
    }

    /// IUIAutomationElement::GetCurrentPropertyValue (vtable slot 10).
    private static unsafe (ushort Vt, long Value) Prop(IntPtr el, int id)
    {
        byte* v = stackalloc byte[24]; // VARIANT (24 bytes on x64)
        new Span<byte>(v, 24).Clear();
        var get = (delegate* unmanaged[Stdcall]<IntPtr, int, byte*, int>)(*(IntPtr**)el)[10];
        if (get(el, id, v) != 0) return (0, 0);
        ushort vt = *(ushort*)v;
        long value = vt switch
        {
            VT_I4 => *(int*)(v + 8),
            VT_BOOL => *(short*)(v + 8),
            _ => 0,
        };
        VariantClear(v);
        return (vt, value);
    }

    private static int IntProp(IntPtr el, int id) { var (vt, v) = Prop(el, id); return vt == VT_I4 ? (int)v : 0; }
    private static bool BoolProp(IntPtr el, int id) { var (vt, v) = Prop(el, id); return vt == VT_BOOL && v != 0; }

    private static unsafe void Release(IntPtr unk)
    {
        var release = (delegate* unmanaged[Stdcall]<IntPtr, uint>)(*(IntPtr**)unk)[2];
        release(unk);
    }

    public void Dispose()
    {
        _stop = true;
        if (_threadId != 0) PostThreadMessageW(_threadId, WM_QUIT, IntPtr.Zero, IntPtr.Zero);
    }

    /// Milliseconds since the last mouse or keyboard input on this PC
    /// (including keys and clicks DXO's own profiles send).
    public static uint InputIdleMs()
    {
        var info = new LASTINPUTINFO { cbSize = (uint)Marshal.SizeOf<LASTINPUTINFO>() };
        return GetLastInputInfo(ref info) ? (uint)Environment.TickCount - info.dwTime : uint.MaxValue;
    }

    // ---- Win32 ----
    private const uint EVENT_OBJECT_FOCUS = 0x8005;
    private const uint WINEVENT_OUTOFCONTEXT = 0x0000, WINEVENT_SKIPOWNPROCESS = 0x0002;
    private const uint CLSCTX_INPROC_SERVER = 1;
    private const uint WM_QUIT = 0x0012;
    private const ushort VT_I4 = 3, VT_BOOL = 11;

    private delegate void WinEventProc(IntPtr hook, uint ev, IntPtr hwnd, int idObject, int idChild, uint thread, uint time);

    [StructLayout(LayoutKind.Sequential)]
    private struct MSG { public IntPtr hwnd; public uint message; public IntPtr wParam, lParam; public uint time; public int x, y; }

    [StructLayout(LayoutKind.Sequential)]
    private struct LASTINPUTINFO { public uint cbSize; public uint dwTime; }

    [DllImport("user32.dll")] private static extern IntPtr SetWinEventHook(uint min, uint max, IntPtr module, WinEventProc proc, uint pid, uint thread, uint flags);
    [DllImport("user32.dll")] private static extern bool UnhookWinEvent(IntPtr hook);
    [DllImport("user32.dll")] private static extern int GetMessageW(out MSG msg, IntPtr hwnd, uint min, uint max);
    [DllImport("user32.dll")] private static extern bool TranslateMessage(ref MSG msg);
    [DllImport("user32.dll")] private static extern IntPtr DispatchMessageW(ref MSG msg);
    [DllImport("user32.dll")] private static extern bool PostThreadMessageW(uint thread, uint msg, IntPtr w, IntPtr l);
    [DllImport("user32.dll")] private static extern bool GetLastInputInfo(ref LASTINPUTINFO info);
    [DllImport("kernel32.dll")] private static extern uint GetCurrentThreadId();
    [DllImport("ole32.dll")] private static extern int CoInitializeEx(IntPtr reserved, uint flags);
    [DllImport("ole32.dll")] private static extern int CoCreateInstance(ref Guid clsid, IntPtr outer, uint ctx, ref Guid iid, out IntPtr obj);
    [DllImport("oleaut32.dll")] private static extern unsafe int VariantClear(byte* v);
}
