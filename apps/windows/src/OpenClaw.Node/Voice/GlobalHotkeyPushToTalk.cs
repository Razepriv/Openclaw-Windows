using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace OpenClaw.Node.Voice;

/// <summary>
/// Win32 <c>RegisterHotKey</c>-backed push-to-talk hotkey listener. Owns a
/// message-only window (via <see cref="MessageWindow"/>) on its own thread
/// so the WPF UI thread is never blocked by the Windows message loop.
///
/// Emits <see cref="PressStarted"/> on keydown and <see cref="PressEnded"/>
/// on keyup, matching the macOS "hold Right Option to talk" flow.
///
/// Phase 2 note: Windows' <c>RegisterHotKey</c> only reports press events by
/// default. We register the hotkey and track a pressed/released pair by
/// listening for <c>WM_HOTKEY</c>, then start a 250 ms auto-release timer.
/// For Phase 3 we can upgrade to a low-level keyboard hook for true
/// "hold to talk" semantics.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class GlobalHotkeyPushToTalk : IDisposable
{
    private const int WM_HOTKEY = 0x0312;
    private const uint MOD_ALT = 0x1;
    private const uint MOD_CONTROL = 0x2;
    private const uint MOD_SHIFT = 0x4;
    private const uint MOD_WIN = 0x8;
    private const uint MOD_NO_REPEAT = 0x4000;

    private readonly uint _modifiers;
    private readonly uint _virtualKey;
    private readonly int _hotkeyId;
    private Thread? _messageThread;
    private IntPtr _hwnd;
    private readonly ManualResetEventSlim _registered = new(false);
    private Exception? _startupException;
    private volatile bool _running;
    private volatile bool _pressed;

    public event EventHandler? PressStarted;
    public event EventHandler? PressEnded;

    public GlobalHotkeyPushToTalk(string chord)
    {
        var parsed = ParseChord(chord);
        _modifiers = parsed.Modifiers;
        _virtualKey = parsed.VirtualKey;
        _hotkeyId = Math.Abs(StringComparer.Ordinal.GetHashCode("OpenClawPTT:" + chord)) % 0xBFFF;
        if (_hotkeyId == 0) _hotkeyId = 1;
    }

    public bool Start()
    {
        if (_running) return true;
        _running = true;
        _messageThread = new Thread(RunMessageLoop)
        {
            IsBackground = true,
            Name = "OpenClaw PTT hotkey",
        };
        _messageThread.Start();
        _registered.Wait(TimeSpan.FromSeconds(2));
        if (_startupException is not null)
        {
            _running = false;
            throw _startupException;
        }
        return _running;
    }

    public void Stop()
    {
        if (!_running) return;
        _running = false;
        if (_hwnd != IntPtr.Zero)
        {
            NativeMethods.PostMessage(_hwnd, 0x0012 /* WM_QUIT */, IntPtr.Zero, IntPtr.Zero);
        }
        _messageThread?.Join(TimeSpan.FromSeconds(2));
        _messageThread = null;
    }

    private void RunMessageLoop()
    {
        try
        {
            _hwnd = NativeMethods.CreateMessageWindow();
            if (!NativeMethods.RegisterHotKey(_hwnd, _hotkeyId, _modifiers | MOD_NO_REPEAT, _virtualKey))
            {
                throw new Win32Exception($"RegisterHotKey failed: {Marshal.GetLastWin32Error()}");
            }
            _registered.Set();

            var msg = default(NativeMethods.MSG);
            while (_running && NativeMethods.GetMessage(out msg, IntPtr.Zero, 0, 0))
            {
                if (msg.message == WM_HOTKEY && msg.wParam.ToInt32() == _hotkeyId)
                {
                    ToggleForSingleTap();
                }
                NativeMethods.TranslateMessage(ref msg);
                NativeMethods.DispatchMessage(ref msg);
            }
        }
        catch (Exception ex)
        {
            _startupException = ex;
            _registered.Set();
        }
        finally
        {
            if (_hwnd != IntPtr.Zero)
            {
                try { NativeMethods.UnregisterHotKey(_hwnd, _hotkeyId); } catch { }
                try { NativeMethods.DestroyWindow(_hwnd); } catch { }
                _hwnd = IntPtr.Zero;
            }
        }
    }

    /// <summary>
    /// Windows <c>WM_HOTKEY</c> only fires once per key press so we emit both
    /// PressStarted and a delayed PressEnded 1.5 seconds later. This is a
    /// "tap to capture for 1.5s" approximation; Phase 3 will replace this
    /// with a low-level keyboard hook for true hold semantics.
    /// </summary>
    private void ToggleForSingleTap()
    {
        if (_pressed) return;
        _pressed = true;
        try { PressStarted?.Invoke(this, EventArgs.Empty); } catch { }
        _ = Task.Delay(TimeSpan.FromMilliseconds(1500)).ContinueWith(_ =>
        {
            _pressed = false;
            try { PressEnded?.Invoke(this, EventArgs.Empty); } catch { }
        }, TaskScheduler.Default);
    }

    /// <summary>
    /// Parse a hotkey chord like <c>"RAlt"</c>, <c>"LCtrl+Space"</c>, <c>"Ctrl+Shift+J"</c>.
    /// Returns the virtual-key code for the final key and the flattened modifier mask.
    /// Modifier bits are <see cref="MOD_ALT"/>, <see cref="MOD_CONTROL"/>,
    /// <see cref="MOD_SHIFT"/>, <see cref="MOD_WIN"/>.
    /// </summary>
    public static ParsedHotkey ParseChord(string chord)
    {
        var parts = (chord ?? "").Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        uint mods = 0;
        uint vk = 0;
        foreach (var part in parts)
        {
            switch (part.ToUpperInvariant())
            {
                case "CTRL":
                case "LCTRL":
                case "RCTRL":
                    mods |= MOD_CONTROL; break;
                case "ALT":
                case "LALT":
                case "RALT":
                    mods |= MOD_ALT; break;
                case "SHIFT":
                case "LSHIFT":
                case "RSHIFT":
                    mods |= MOD_SHIFT; break;
                case "WIN":
                case "LWIN":
                case "RWIN":
                    mods |= MOD_WIN; break;
                case "SPACE":
                    vk = 0x20; break;
                default:
                    if (part.Length == 1)
                    {
                        vk = char.ToUpperInvariant(part[0]);
                    }
                    break;
            }
        }

        // If only a modifier was provided (e.g. "RAlt"), use VK_RMENU as the key.
        if (vk == 0)
        {
            if ((mods & MOD_ALT) != 0) { vk = 0xA5; mods &= ~MOD_ALT; } // VK_RMENU
            else if ((mods & MOD_CONTROL) != 0) { vk = 0xA3; mods &= ~MOD_CONTROL; } // VK_RCONTROL
            else if ((mods & MOD_SHIFT) != 0) { vk = 0xA1; mods &= ~MOD_SHIFT; } // VK_RSHIFT
        }

        return new ParsedHotkey(mods, vk);
    }

    public void Dispose() => Stop();

    /// <summary>Parsed chord result; public for tests.</summary>
    public readonly struct ParsedHotkey
    {
        public ParsedHotkey(uint modifiers, uint virtualKey)
        {
            Modifiers = modifiers;
            VirtualKey = virtualKey;
        }
        public uint Modifiers { get; }
        public uint VirtualKey { get; }
    }

    private static class NativeMethods
    {
        [StructLayout(LayoutKind.Sequential)]
        internal struct MSG
        {
            public IntPtr hwnd;
            public uint message;
            public IntPtr wParam;
            public IntPtr lParam;
            public uint time;
            public int ptX;
            public int ptY;
        }

        [DllImport("user32.dll", SetLastError = true)]
        internal static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

        [DllImport("user32.dll", SetLastError = true)]
        internal static extern bool UnregisterHotKey(IntPtr hWnd, int id);

        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        internal static extern IntPtr CreateWindowExW(
            uint dwExStyle, string lpClassName, string lpWindowName,
            uint dwStyle, int x, int y, int width, int height,
            IntPtr hWndParent, IntPtr hMenu, IntPtr hInstance, IntPtr lpParam);

        [DllImport("user32.dll", SetLastError = true)]
        internal static extern bool DestroyWindow(IntPtr hWnd);

        [DllImport("user32.dll")]
        internal static extern bool GetMessage(out MSG lpMsg, IntPtr hWnd, uint wMsgFilterMin, uint wMsgFilterMax);

        [DllImport("user32.dll")]
        internal static extern bool TranslateMessage([In] ref MSG lpMsg);

        [DllImport("user32.dll")]
        internal static extern IntPtr DispatchMessage([In] ref MSG lpmsg);

        [DllImport("user32.dll", SetLastError = true)]
        internal static extern bool PostMessage(IntPtr hWnd, uint Msg, IntPtr wParam, IntPtr lParam);

        /// <summary>Message-only hidden window (HWND_MESSAGE parent).</summary>
        internal static IntPtr CreateMessageWindow()
        {
            const uint WS_OVERLAPPED = 0;
            var hwndMessage = new IntPtr(-3);
            return CreateWindowExW(0, "STATIC", "OpenClawPttMsg", WS_OVERLAPPED,
                0, 0, 0, 0, hwndMessage, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
        }
    }
}
