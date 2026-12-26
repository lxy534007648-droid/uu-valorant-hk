using System;
using System.IO;
using System.Diagnostics;
using System.Text;
using System.Runtime.InteropServices;

partial class UUControl
{
    [StructLayout(LayoutKind.Sequential)]
    struct RECT
    {
        public int l, t, r, b;
    }

    [DllImport("user32.dll")]
    static extern bool SetProcessDPIAware();
    [DllImport("user32.dll")]
    static extern bool GetWindowRect(IntPtr h, out RECT r);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern int GetClassName(IntPtr h, StringBuilder s, int n);
    [DllImport("user32.dll")]
    static extern uint GetWindowThreadProcessId(IntPtr h, out int id);
    [DllImport("user32.dll")]
    static extern bool IsIconic(IntPtr h);
    [DllImport("user32.dll")]
    static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")]
    static extern bool ShowWindowAsync(IntPtr h, int mode);
    [DllImport("user32.dll")]
    static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")]
    static extern short GetAsyncKeyState(int key);
    static int PID(IntPtr h)
    {
        int i;
        GetWindowThreadProcessId(h, out i);
        return i;
    }
}
