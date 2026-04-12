using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace OpenClaw.Node;

/// <summary>
/// Minimal P/Invoke surface for Windows APIs used by the node handlers.
/// Uses classic <see cref="DllImportAttribute"/> to avoid requiring
/// <c>AllowUnsafeBlocks</c> for the LibraryImport source generator.
/// </summary>
[SupportedOSPlatform("windows")]
internal static class NativeMethods
{
    // ---- user32.dll ----

    [DllImport("user32.dll", SetLastError = true, ExactSpelling = true)]
    internal static extern int GetSystemMetrics(int nIndex);

    /// <summary>Locks the workstation. Equivalent of <c>Win+L</c>.</summary>
    [DllImport("user32.dll", SetLastError = true, ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool LockWorkStation();

    /// <summary>
    /// Returns the time of the last user input event (tick count). Used by
    /// <c>idle.get</c> to compute seconds-since-input.
    /// </summary>
    [DllImport("user32.dll", SetLastError = true, ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool GetLastInputInfo(ref LASTINPUTINFO plii);

    [StructLayout(LayoutKind.Sequential)]
    internal struct LASTINPUTINFO
    {
        public uint cbSize;
        public uint dwTime;
    }

    /// <summary>
    /// Synthesize input events. Used by <c>media.play_pause</c>,
    /// <c>media.next</c>, and <c>media.previous</c>.
    /// </summary>
    [DllImport("user32.dll", SetLastError = true, ExactSpelling = true)]
    internal static extern uint SendInput(uint nInputs, [In] INPUT[] pInputs, int cbSize);

    [StructLayout(LayoutKind.Sequential)]
    internal struct INPUT
    {
        public uint type;
        public InputUnion U;

        public static int Size => Marshal.SizeOf(typeof(INPUT));
    }

    [StructLayout(LayoutKind.Explicit)]
    internal struct InputUnion
    {
        [FieldOffset(0)] public MOUSEINPUT mi;
        [FieldOffset(0)] public KEYBDINPUT ki;
        [FieldOffset(0)] public HARDWAREINPUT hi;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct MOUSEINPUT
    {
        public int dx;
        public int dy;
        public uint mouseData;
        public uint dwFlags;
        public uint time;
        public IntPtr dwExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct KEYBDINPUT
    {
        public ushort wVk;
        public ushort wScan;
        public uint dwFlags;
        public uint time;
        public IntPtr dwExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct HARDWAREINPUT
    {
        public uint uMsg;
        public ushort wParamL;
        public ushort wParamH;
    }

    internal const uint INPUT_KEYBOARD = 1;
    internal const uint KEYEVENTF_KEYUP = 0x0002;

    // Media virtual key codes (WinUser.h)
    internal const ushort VK_MEDIA_NEXT_TRACK = 0xB0;
    internal const ushort VK_MEDIA_PREV_TRACK = 0xB1;
    internal const ushort VK_MEDIA_STOP = 0xB2;
    internal const ushort VK_MEDIA_PLAY_PAUSE = 0xB3;

    // ---- powrprof.dll ----

    /// <summary>
    /// Suspends the system. <c>bHibernate=false</c> → sleep,
    /// <c>true</c> → hibernate. <c>bForce</c> is ignored on modern Windows.
    /// </summary>
    [DllImport("powrprof.dll", SetLastError = true, ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool SetSuspendState(
        [MarshalAs(UnmanagedType.Bool)] bool bHibernate,
        [MarshalAs(UnmanagedType.Bool)] bool bForce,
        [MarshalAs(UnmanagedType.Bool)] bool bWakeupEventsDisabled);

    // ---- kernel32.dll ----

    /// <summary>
    /// Retrieves the system's battery + AC line status. Used by
    /// <c>battery.status</c>.
    /// </summary>
    [DllImport("kernel32.dll", SetLastError = true, ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool GetSystemPowerStatus(out SYSTEM_POWER_STATUS lpSystemPowerStatus);

    [StructLayout(LayoutKind.Sequential)]
    internal struct SYSTEM_POWER_STATUS
    {
        public byte ACLineStatus;       // 0=offline 1=online 255=unknown
        public byte BatteryFlag;        // bit mask
        public byte BatteryLifePercent; // 0..100, 255=unknown
        public byte SystemStatusFlag;
        public int BatteryLifeTime;     // seconds remaining, -1 unknown
        public int BatteryFullLifeTime; // seconds, -1 unknown
    }

    [DllImport("kernel32.dll", SetLastError = false, ExactSpelling = true)]
    internal static extern uint GetTickCount();
}
