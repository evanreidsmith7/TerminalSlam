// TerminalSlam: hops the Windows Terminal window up and drops it back when you press Enter in it.
//
//   --up 8       hop height in pixels
//   --ms 100     length of the whole hop in milliseconds
//   --fps 60     frames per second to draw (0 = every frame the monitor shows)
//   --class X    window class to watch, instead of Windows Terminal's
//   --log        print focus changes and hops when output is redirected (never keys)
//
// Keyboard privacy: raw input is registered only while the terminal is focused, and every key
// except Enter is dropped without being stored or logged.
//
// Build, install, retune or remove it with install.ps1.
using System;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;

static class Native
{
    public struct RECT { public int L, T, R, B; public int W { get { return R - L; } } public int H { get { return B - T; } } }

    [StructLayout(LayoutKind.Sequential)]
    public struct RAWINPUTDEVICE { public ushort UsagePage, Usage; public uint Flags; public IntPtr Target; }

    public delegate void WinEventProc(IntPtr hook, uint ev, IntPtr hwnd, int obj, int child, uint thread, uint time);

    [DllImport("user32.dll")] public static extern bool SetProcessDpiAwarenessContext(IntPtr context);
    [DllImport("user32.dll")] public static extern bool RegisterRawInputDevices(RAWINPUTDEVICE[] devices, uint count, uint size);
    [DllImport("user32.dll")] public static extern uint GetRawInputData(IntPtr input, uint command, byte[] data, ref uint size, uint headerSize);
    [DllImport("user32.dll")] public static extern IntPtr SetWinEventHook(uint min, uint max, IntPtr module, WinEventProc proc, uint pid, uint tid, uint flags);
    [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetClassName(IntPtr hwnd, StringBuilder name, int max);
    [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr hwnd, out RECT rect);
    [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int w, int h, uint flags);
    [DllImport("dwmapi.dll")] public static extern int DwmFlush();
}

class Hopper
{
    public double Up = 8, Length = 100, Fps = 60;

    readonly Stopwatch clock = new Stopwatch();
    bool playing;
    Native.RECT home;       // where the window rests
    int offset;             // how far above home we last put it

    public void Play(IntPtr hwnd)
    {
        clock.Restart();
        if (playing) return;                            // Enter again mid-hop restarts the running hop
        if (!Native.GetWindowRect(hwnd, out home)) return;
        playing = true;
        offset = 0;
        try
        {
            double last = double.NegativeInfinity;
            while (Native.GetForegroundWindow() == hwnd)
            {
                double t = clock.Elapsed.TotalMilliseconds;
                if (t >= Length) break;
                if (t < last) last = double.NegativeInfinity;
                if (Fps <= 0 || t - last >= 1000 / Fps - 3)
                {
                    double half = Fps > 0 ? 500 / Fps : 0;      // sample mid-frame so low rates still catch the peak
                    if (!MoveTo(hwnd, (int)Math.Round(Up * Curve((t + half) / Length)))) return;
                    last = t;
                }
                if (Native.DwmFlush() != 0) Thread.Sleep(5);    // wait for the next screen refresh
                Application.DoEvents();                         // notice further Enter presses
            }
            MoveTo(hwnd, 0);
        }
        finally { playing = false; }
    }

    // Straight up, drop, one small bounce. Never below the resting place, never sideways.
    static double Curve(double p)
    {
        if (p < 0.2) { double u = 1 - p / 0.2; return 1 - u * u; }
        if (p < 0.5) { double u = (p - 0.2) / 0.3; return 1 - u * u; }
        return p < 1 ? 0.25 * Math.Sin(Math.PI * (p - 0.5) / 0.5) : 0;
    }

    // Returns false, leaving the window alone, once something else has moved or resized it.
    bool MoveTo(IntPtr hwnd, int up)
    {
        Native.RECT now;
        if (!Native.GetWindowRect(hwnd, out now)) return false;
        if (now.L != home.L || now.T != home.T - offset || now.W != home.W || now.H != home.H) return false;
        if (up == offset) return true;
        if (!Native.SetWindowPos(hwnd, IntPtr.Zero, home.L, home.T - up, 0, 0, 0x1 | 0x4 | 0x10)) return false;   // NOSIZE NOZORDER NOACTIVATE
        offset = up;
        return true;
    }
}

class EnterListener : NativeWindow
{
    const int WM_INPUT = 0xFF;
    readonly Hopper hopper;
    readonly string target;
    readonly bool log;
    readonly Native.WinEventProc onForeground;          // field keeps the callback alive
    bool listening, enterDown;

    public EnterListener(Hopper hopper, string target, bool log)
    {
        this.hopper = hopper; this.target = target; this.log = log;
        CreateHandle(new CreateParams { Parent = new IntPtr(-3) });                 // message-only window
        // Trust the window named by the event: GetForegroundWindow can still return the previous one here.
        onForeground = (hook, ev, hwnd, obj, child, thread, time) => UpdateFocus(hwnd);
        Native.SetWinEventHook(3, 3, IntPtr.Zero, onForeground, 0, 0, 0);           // EVENT_SYSTEM_FOREGROUND
        UpdateFocus(Native.GetForegroundWindow());
    }

    bool IsTarget(IntPtr hwnd)
    {
        var name = new StringBuilder(256);
        Native.GetClassName(hwnd, name, name.Capacity);
        return name.ToString() == target;
    }

    void UpdateFocus(IntPtr focused)
    {
        bool want = IsTarget(focused);
        if (want == listening) return;
        var keyboard = new[] { new Native.RAWINPUTDEVICE {
            UsagePage = 1, Usage = 6,
            Flags = want ? 0x100u : 0x1u,                                           // RIDEV_INPUTSINK : RIDEV_REMOVE
            Target = want ? Handle : IntPtr.Zero } };
        bool ok = Native.RegisterRawInputDevices(keyboard, 1, (uint)Marshal.SizeOf(typeof(Native.RAWINPUTDEVICE)));
        listening = want && ok;
        enterDown = false;
        if (log) Console.WriteLine("keyboard {0} (ok={1})", want ? "ON" : "OFF", ok);
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == WM_INPUT && EnterPressed(m.LParam))
        {
            IntPtr hwnd = Native.GetForegroundWindow();
            if (IsTarget(hwnd))
            {
                if (log) Console.WriteLine("slam " + Stopwatch.GetTimestamp());
                hopper.Play(hwnd);
            }
        }
        base.WndProc(ref m);
    }

    // True for a fresh press of Enter. Auto-repeat does not count, and neither does Alt+Enter: that is
    // the full-screen shortcut, and the terminal could save the lifted position as its normal one.
    bool EnterPressed(IntPtr input)
    {
        int header = 8 + 2 * IntPtr.Size;
        var data = new byte[64];
        uint size = (uint)data.Length;
        uint got = Native.GetRawInputData(input, 0x10000003, data, ref size, (uint)header);
        if (got == 0 || got == uint.MaxValue || BitConverter.ToUInt32(data, 0) != 1) return false;   // keyboards only
        if (BitConverter.ToUInt16(data, header + 6) != 0x0D) return false;                           // VK_RETURN
        bool wasDown = enterDown;
        enterDown = (BitConverter.ToUInt16(data, header + 2) & 1) == 0;                              // RI_KEY_BREAK
        bool alt = BitConverter.ToUInt32(data, header + 8) == 0x104;                                 // WM_SYSKEYDOWN
        return enterDown && !wasDown && !alt;
    }
}

static class Program
{
    [STAThread]
    static int Main(string[] args)
    {
        Native.SetProcessDpiAwarenessContext(new IntPtr(-4));                       // per-monitor v2: real pixels everywhere
        var hopper = new Hopper();
        string target = "CASCADIA_HOSTING_WINDOW_CLASS";
        bool log = false;
        for (int i = 0; i < args.Length; i++)
        {
            string value = i + 1 < args.Length ? args[i + 1] : "";
            switch (args[i])
            {
                case "--up": hopper.Up = Number(value, hopper.Up); i++; break;
                case "--ms": hopper.Length = Number(value, hopper.Length); i++; break;
                case "--fps": hopper.Fps = Number(value, hopper.Fps); i++; break;
                case "--class": target = value; i++; break;
                case "--log": log = true; break;
            }
        }
        bool first;
        using (new Mutex(true, "TerminalSlam-" + target, out first))
        {
            if (!first) return 1;                                                   // already running
            var listener = new EnterListener(hopper, target, log);
            Application.Run();
            GC.KeepAlive(listener);
        }
        return 0;
    }

    static double Number(string text, double fallback)
    {
        double n;
        return double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out n) && n >= 0 ? n : fallback;
    }
}
