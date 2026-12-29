using System.Collections.Generic;
using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Diagnostics;
using System.Text;
using System.Linq;

[assembly: AssemblyTitle("无畏契约港服一键加速 V3.2 自适应版")]
[assembly: AssemblyDescription("按本轮节点页选出显示零丢包的最低延迟线路")]
[assembly: AssemblyVersion("3.2.0.0")]
partial class UUControl
{
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern IntPtr FindWindowEx(IntPtr p, IntPtr after, string cls, string title);
    [DllImport("user32.dll")]
    static extern bool IsWindowEnabled(IntPtr h);
    static int owner;
    static Bitmap reference;
    static string outDir;
    static IntPtr dlg, main;
    static bool ownPanel;
    static int yAdjust;
    static void Mark(string a)
    {
        Console.WriteLine("MARK," + DateTime.Now.ToString("HH:mm:ss.fff") + "," + a);
    }

    static void Need(bool ok, string why)
    {
        if (!ok)
            throw new InvalidOperationException(why);
    }

    static IntPtr Window(string c)
    {
        IntPtr h = IntPtr.Zero;
        while ((h = FindWindowEx(IntPtr.Zero, h, c, null)) != IntPtr.Zero)
            if (PID(h) == owner && (c == "UUMAINFORMV40" || IsWindowVisible(h)))
                return h;
        return IntPtr.Zero;
    }

    static void Wait(int ms)
    {
        var sw = Stopwatch.StartNew();
        do
        {
            if (GetAsyncKeyState(27) < 0)
            {
                throw new InvalidOperationException("escape");
            }

            Thread.Sleep(30);
        }
        while (sw.ElapsedMilliseconds < ms);
    }

    static int ColorCount(Bitmap b, int x, int y, int w, int h, bool red)
    {
        int n = 0;
        for (int i = x; i < x + w; i++)
            for (int j = y; j < y + h; j++)
            {
                var c = b.GetPixel(i, j);
                if (red ? c.R > 170 && c.R - c.B > 65 && c.R - c.G > 65 : c.G > 108 && c.B > 90 && c.G - c.R > 55 && c.B - c.R > 38)
                    n++;
            }

        return n;
    }

    static bool MainOK(Bitmap b)
    {
        if (b.Width != 1000 || b.Height != 688)
            return false;
        int icon = ColorCount(b, 97, 136, 122, 113, true);
        int arrow = ColorCount(b, 624, 120, 23, 23, false);
        int button = ColorCount(b, 47, 331, 104, 30, false);
        Mark("visual check " + icon + " " + arrow + " " + button);
        return icon > 4800 && arrow > 12 && button > 1400;
    }

    static double Diff(Bitmap b, int x, int y, int w, int h, int dy, int dx = 0)
    {
        int aMin = 255, aMax = 0, bMin = 255, bMax = 0;
        for (int i = x; i < x + w; i++)
            for (int j = y; j < y + h; j++)
            {
                int a = reference.GetPixel(i, j).R, d = b.GetPixel(i + dx, j + dy).R;
                aMin = Math.Min(aMin, a);
                aMax = Math.Max(aMax, a);
                bMin = Math.Min(bMin, d);
                bMax = Math.Max(bMax, d);
            }

        if (aMax - aMin < 20 || bMax - bMin < 20)
            return 255;
        double sum = 0;
        for (int i = x; i < x + w; i++)
            for (int j = y; j < y + h; j++)
            {
                double delta = (reference.GetPixel(i, j).R - aMin) * 255.0 / (aMax - aMin) - (b.GetPixel(i + dx, j + dy).R - bMin) * 255.0 / (bMax - bMin);
                sum += delta * delta;
            }

        return Math.Sqrt(sum / (w * h));
    }

    static bool Game(Bitmap b, int d)
    {
        return Diff(b, 49, 67, 80, 23, d) < 22;
    }

    static bool HongKong(Bitmap b, int d)
    {
        return Diff(b, 543, 108, 132, 18, d) < 23 || Diff(b, 543, 108, 132, 18, d, -113) < 23;
    }

    static bool Nodes(Bitmap b, int d)
    {
        return Game(b, d) && HongKong(b, d) && Diff(b, 165, 120, 54, 25, d) < 25 && Diff(b, 74, 168, 72, 24, d) < 26 && ColorCount(b, 642, 169 + d, 20, 20, false) > 16;
    }

    [DllImport("user32.dll")]
    static extern bool PrintWindow(IntPtr h, IntPtr dc, uint flags);
    [DllImport("user32.dll")]
    static extern bool PostMessage(IntPtr h, int msg, IntPtr w, IntPtr l);
    static bool ValidUUWindow(IntPtr h, bool panel)
    {
        if (h == IntPtr.Zero || PID(h) != client || IsIconic(h) || !IsWindowVisible(h) || !IsWindowEnabled(h))
            return false;
        RECT r;
        return Window(panel ? "UUZONENODE" : "UUMAINFORMV40") == h && GetWindowRect(h, out r) && r.r - r.l == (panel ? 720 : 1000) && r.b - r.t == (panel ? 520 : 688);
    }

    static Bitmap Render(IntPtr h, bool panel)
    {
        Need(PID(h) == client, "wrong process");
        var b = new Bitmap(panel ? 720 : 1000, panel ? 520 : 688, PixelFormat.Format24bppRgb);
        using (var g = Graphics.FromImage(b))
        {
            var dc = g.GetHdc();
            try
            {
                Need(PrintWindow(h, dc, 2), "UU window image unavailable");
            }
            finally
            {
                g.ReleaseHdc(dc);
            }
        }

        return b;
    }

    static Bitmap Frame(IntPtr h, bool panel)
    {
        Need(ValidUUWindow(h, panel), "Bad window geometry");
        return Render(h, panel);
    }

    static void Touch(string verb)
    {
        bool panel = verb != "open";
        IntPtr h = panel ? dlg : main;
        Need(ValidUUWindow(h, panel), "window changed");
        int x, y;
        using (var b = Frame(h, panel))
        {
            switch (verb)
            {
                case "open":
                    Need(MainOK(b), "unrecognized Valorant active panel");
                    x = 635;
                    y = 131;
                    break;
                case "nodes":
                    Need(Game(b, yAdjust) && HongKong(b, yAdjust) && Diff(b, 165, 120, 54, 25, yAdjust) < 44, "not HK");
                    x = 203;
                    y = 131 + yAdjust;
                    break;
                case "refresh":
                    Need(Nodes(b, yAdjust), "not node page");
                    x = 652;
                    y = 179 + yAdjust;
                    break;
                default:
                    throw new InvalidOperationException("no action");
            }
        }

        Need(ValidUUWindow(h, panel) && Released(), "busy");
        var p = new IntPtr((y << 16) | x);
        if (verb == "refresh")
        {
            PostMessage(h, 0x200, IntPtr.Zero, p);
            Thread.Sleep(100);
        }

        Need(PostMessage(h, 0x201, new IntPtr(1), p), "UU input unavailable");
        PostMessage(h, 0x202, IntPtr.Zero, p);
        Mark("request " + verb);
    }

    static bool GameForeground()
    {
        int activeId = PID(GetForegroundWindow());
        if (activeId == 0)
            return false;
        try
        {
            return Process.GetProcessById(activeId).ProcessName.StartsWith("VALORANT", StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return api.Playing;
        }
    }

    static bool iconHadFocus;
    [DllImport("user32.dll", SetLastError = true)]
    static extern IntPtr SendMessageTimeout(IntPtr h, int msg, IntPtr wp, IntPtr lp, int f, int t, out IntPtr r);
    [DllImport("gdi32.dll")]
    static extern IntPtr CreateCompatibleDC(IntPtr h);
    [DllImport("gdi32.dll")]
    static extern IntPtr CreateDIBSection(IntPtr dc, int[] data, int flags, out IntPtr bytes, IntPtr file, int off);
    [DllImport("gdi32.dll")]
    static extern IntPtr SelectObject(IntPtr h, IntPtr obj);
    [DllImport("gdi32.dll")]
    static extern bool DeleteObject(IntPtr h);
    [DllImport("gdi32.dll")]
    static extern bool DeleteDC(IntPtr dc);
    static void Msg(int msg, IntPtr wp, IntPtr lp)
    {
        IntPtr result;
        Need(SendMessageTimeout(dlg, msg, wp, lp, 3, 600, out result) != IntPtr.Zero, "UU delayed");
    }

    class Surface : IDisposable
    {
        public IntPtr dc, bits, obj, old;
        public Surface()
        {
            dc = CreateCompatibleDC(IntPtr.Zero);
            obj = CreateDIBSection(dc, new int[] { 40, 720, -520, 2097153, 0, 0, 0, 0, 0, 0 }, 0, out bits, IntPtr.Zero, 0);
            old = SelectObject(dc, obj);
            Need(bits != IntPtr.Zero && dc != IntPtr.Zero && obj != IntPtr.Zero, "DIB");
        }

        public void Dispose()
        {
            SelectObject(dc, old);
            DeleteObject(obj);
            DeleteDC(dc);
        }

        public void Update(int mode)
        {
            Need(PID(dlg) == client, "window changed");
            if (mode >= 0)
            {
                Need(PrintWindow(dlg, dc, (uint)mode), "print");
                return;
            }

            Msg(mode == 1 ? 0x318 : 0x317, dc, new IntPtr(mode == 1 ? 4 : 28));
        }

        public Bitmap View()
        {
            return new Bitmap(720, 520, 2880, PixelFormat.Format32bppRgb, bits);
        }

        public void Save(int n)
        {
            using (var b = View())
            {
                Need(Game(b, yAdjust) && HongKong(b, yAdjust), "bad region");
                using (var page = b.Clone(new Rectangle(33, 95 + yAdjust, 670, 385), PixelFormat.Format24bppRgb))
                using (var file = new FileStream(Path.Combine(outDir, "page-" + n + ".png"), FileMode.CreateNew, FileAccess.Write, FileShare.None))
                    page.Save(file, ImageFormat.Png);
            }
        }

        public void Step(int n)
        {
            Need(ValidUUWindow(dlg, true), "bad window");
            RECT r;
            Need(GetWindowRect(dlg, out r), "no rectangle");
            var xy = new IntPtr(((r.t + 300) << 16) | ((r.l + 310) & 65535));
            for (int j = 0; j < Math.Abs(n); j++)
                Msg(0x20a, new IntPtr((n < 0 ? -120 : 120) << 16), xy);
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    struct Placement
    {
        public int length, flags, show, minx, miny, maxx, maxy;
        public RECT normal;
    }

    [DllImport("user32.dll")]
    static extern bool GetWindowPlacement(IntPtr h, ref Placement p);
    [DllImport("user32.dll")]
    static extern bool SetWindowPlacement(IntPtr h, ref Placement p);
    [DllImport("user32.dll")]
    static extern bool SetWindowPos(IntPtr h, IntPtr order, int x, int y, int w, int ht, int flags);
    [DllImport("user32.dll")]
    static extern int GetSystemMetrics(int idx);
    [DllImport("user32.dll")]
    static extern bool ShowWindow(IntPtr h, int mode);
    static int left = GetSystemMetrics(76), top = GetSystemMetrics(77);
    static Placement orig;
    static bool Outside(IntPtr h)
    {
        RECT r;
        return GetWindowRect(h, out r) && (r.r <= left || r.b <= top || r.l >= left + GetSystemMetrics(78) || r.t >= top + GetSystemMetrics(79));
    }

    static void Park(IntPtr h)
    {
        Need(PID(h) == client && !ActiveUU(), "出现额外的 UU 弹窗，暂停操作。");
        bool panel = h == dlg;
        Need(SetWindowPos(h, new IntPtr(1), left - (panel ? 1070 : 1240), top + (panel ? 76 : 20), 0, 0, 0x215), "offscreen placement");
    }

    static bool wasHidden, wasIconic, touched;
    static void Restore()
    {
        if (ownPanel && PID(dlg) == client && Window("UUZONENODE") == dlg)
        {
            PostMessage(dlg, 16, IntPtr.Zero, IntPtr.Zero);
            for (int t = 0; t < 50 && Window("UUZONENODE") != IntPtr.Zero; t++)
                Thread.Sleep(20);
            if (Window("UUZONENODE") == dlg && PID(dlg) == client)
            {
                SetWindowPos(dlg, IntPtr.Zero, orig.normal.l + 140, orig.normal.t + 84, 0, 0, 0x215);
            }

            Mark("panel closed=" + (Window("UUZONENODE") == IntPtr.Zero));
        }

        if (touched && PID(main) == client)
        {
            if (wasHidden || wasIconic && !iconHadFocus)
                ShowWindow(main, 0);
            if (!IsIconic(main) && !iconHadFocus)
                SetWindowPos(main, IntPtr.Zero, orig.normal.l, orig.normal.t, 0, 0, 0x215);
            if (wasHidden && wasIconic && !IsIconic(main))
                ShowWindow(main, 7);
            if (wasHidden || wasIconic && !iconHadFocus)
                ShowWindow(main, 0);
            var old = orig;
            old.show = wasHidden ? 0 : 7;
            SetWindowPlacement(main, ref old);
            Thread.Sleep(120);
            var now = new Placement
            {
                length = orig.length
            };
            GetWindowPlacement(main, ref now);
            Mark("position restored=" + (now.normal.l == orig.normal.l && now.normal.t == orig.normal.t && now.normal.r == orig.normal.r && now.normal.b == orig.normal.b));
        }

        Mark("还原后隐藏=" + (!IsWindowVisible(main)) + "，最小化=" + IsIconic(main) + "，系统前台属于 UU=" + (PID(GetForegroundWindow()) == client));
    }

    static int client;
    static string installRoot;
    static readonly HK.LocalUU api = new HK.LocalUU();
    static bool preview, already, submitted, completed;
    static Stopwatch elapsed = Stopwatch.StartNew();
    static void CheckInstalledUU()
    {
        var ps = Process.GetProcessesByName("uu");
        try
        {
            Need(ps.Length == 1, "请先启动并登录 UU，只保留一个客户端。");
            string file = ps[0].MainModule.FileName;
            Need(HK.Install.ClientPath(installRoot, file), "运行中的 UU 与安装目录不符，已停止。");
            using (HK.Install.Open(file, HK.Install.Role.Client))
            {
                Need(!ps[0].HasExited && ps[0].Id == Instance("uu"), "UU 进程已变化，请稍后重试。");
                owner = client = ps[0].Id;
                var version = FileVersionInfo.GetVersionInfo(file).FileVersion;
                Stage("已验证网易 UU " + version + "，正在检查窗口和布局。");
                Report(0, "正在检查 UU 界面", "已验证网易签名    ·    " + version);
            }
        }
        finally
        {
            foreach (var p in ps)
                p.Dispose();
        }
    }

    static bool Idle(Dictionary<string, object> status)
    {
        return HK.Data.Str(status, "isBoosting").Equals("false", StringComparison.OrdinalIgnoreCase) && (HK.Data.Field(status, "boosters") is System.Collections.IList) && ((System.Collections.IList)HK.Data.Field(status, "boosters")).Count == 0;
    }

    static void NoGame()
    {
        Need(!api.Playing, "检测到无畏契约正在运行，保留当前连接。退出游戏后再使用。");
    }

    static bool fresh;
    static void CheckClient()
    {
        if (!preview)
            NoGame();
        Report(0, "正在识别网易 UU", "查找安装位置，核对网易数字签名");
        installRoot = HK.Install.Root();
        Boot();
        if (check == null)
            throw new InvalidOperationException("本轮未开始状态查询。");
        if (!check.IsCompleted)
        {
            Stage("UU 状态仍在查询，先读取本轮列表，提交前再次确认。");
            return;
        }

        var now = AwaitStatus().data;
        already = HK.Data.Items(now, "boosters").Any(g => HK.Data.Str(g, "gameId") == HK.Data.Game && HK.Data.IsHongKong(HK.Data.Str(g, "nodeName")) && HK.Data.Str(g, "status") == "boosting");
        Need(Idle(now) || (preview && already), "当前有加速任务，未操作。");
    }

    static bool ImageTag(Bitmap b, string key, int x, int y, int tolerance = 24)
    {
        var t = symbols[key];
        if (x < 0 || y < 0 || x + t.w > b.Width || y + t.h > b.Height)
            return false;
        int lo = 255, hi = 0, k = 0, err = 0;
        int[] v = new int[t.w * t.h];
        for (int j = 0; j < t.h; j++)
            for (int i = 0; i < t.w; i++)
            {
                int u = b.GetPixel(x + i, y + j).R;
                lo = Math.Min(lo, u);
                hi = Math.Max(hi, u);
                v[k++] = u;
            }

        if (hi - lo < 22)
            return false;
        for (int n = 0; n < v.Length; n++)
        {
            int delta = (v[n] - lo) * 255 / (hi - lo) - t.data[n];
            err += delta * delta;
        }

        return err < tolerance * tolerance * v.Length;
    }

    static int Card(Bitmap b)
    {
        if (!ImageTag(b, "home", 154, 36, 32))
            return -1;
        foreach (int dx in new[]
        {
            0,
            234,
            468,
            702
        }

        )
            foreach (int dy in new[]
            {
                0,
                -1,
                1
            }

            )
                if (ImageTag(b, "label", 106 + dx, 426 + dy, 23))
                    return dx;
        return -1;
    }

    static IntPtr XY(int x, int y)
    {
        return new IntPtr((y << 16) | x);
    }

    static void Button(IntPtr h, int x, int y)
    {
        Need(ValidUUWindow(h, h == dlg) && !ActiveUU() && GetAsyncKeyState(27) >= 0 && Released(), "用户操作或窗口变化，已停止。");
        var pt = XY(x, y);
        Need(PostMessage(h, 0x201, new IntPtr(1), pt), "按钮请求未发送");
        Need(PostMessage(h, 0x202, IntPtr.Zero, pt), "按钮未确认");
    }

    [StructLayout(LayoutKind.Sequential)]
    struct XYPos
    {
        public int x, y;
    }

    [DllImport("user32.dll")]
    static extern bool GetCursorPos(out XYPos p);
    static bool HoverAt(int dx)
    {
        XYPos pt;
        Need(GetCursorPos(out pt), "pointer");
        RECT r;
        Need(GetWindowRect(main, out r), "original zone");
        int px = 145 + dx, py = 231;
        bool good = false;
        Need(!ActiveUU() && ValidUUWindow(main, false) && Released(), "busy");
        try
        {
            Need(SetWindowPos(main, new IntPtr(1), pt.x - px, pt.y - py, 0, 0, 0x211), "home placement");
            for (int i = 0; i < 11; i++)
            {
                if (!ValidUUWindow(main, false) || ActiveUU() || GetAsyncKeyState(1) < 0)
                    break;
                XYPos now;
                RECT p;
                GetCursorPos(out now);
                GetWindowRect(main, out p);
                int x = now.x - p.l, y = now.y - p.t;
                if (x < 50 + dx || x > 240 + dx || y < 100 || y > 387)
                    break;
                PostMessage(main, 0x200, IntPtr.Zero, XY(x, y));
                Thread.Sleep(i == 0 ? 20 : 64);
                using (var b = Frame(main, false))
                {
                    if (Card(b) == dx && ImageTag(b, "ico", 166 + dx, 103, 31))
                    {
                        good = true;
                        Mark("hover found " + i);
                        break;
                    }
                }
            }

            if (good)
            {
                NoGame();
                using (var b = Frame(main, false))
                {
                    Need(Card(b) == dx && ImageTag(b, "ico", 166 + dx, 103, 31), "区服入口已变化");
                }

                Button(main, 177 + dx, 113);
                for (int j = 0; j < 50; j++)
                {
                    IntPtr q = Window("UUZONENODE");
                    if (q != IntPtr.Zero)
                        break;
                    Thread.Sleep(4);
                }
            }
        }
        finally
        {
            if (PID(main) == client)
                SetWindowPos(main, IntPtr.Zero, r.l, r.t, 0, 0, 0x215);
        }

        return good;
    }

    static void CardOpen()
    {
        if (preview && already)
        {
            Touch("open");
            return;
        }

        int dx = -1;
        var end = Stopwatch.StartNew();
        do
        {
            CheckWhenReady();
            WaitForHome();
            using (var b = Frame(main, false))
                dx = Card(b);
            if (dx >= 0)
                break;
            Wait(190);
        }
        while (end.ElapsedMilliseconds < (fresh ? 13000 : 2100));
        Need(dx >= 0, "请在 UU 登录后将 Valorant 国际服卡片放在首页首排，再双击。");
        NoGame();
        Mark("已识别首页 Valorant 卡片。");
        for (int i = 0; i < 5; i++)
        {
            CheckWhenReady();
            if (HoverAt(dx))
                return;
            Wait(140);
        }

        throw new InvalidOperationException("未找到区服图标。程序没有控制鼠标，未发起加速。");
    }

    static void Prepare()
    {
        main = Window("UUMAINFORMV40");
        dlg = Window("UUZONENODE");
        Need(main != IntPtr.Zero && dlg == IntPtr.Zero, "请先关闭 UU 已打开的区服选择框。");
        NoGame();
        WaitForHome();
        Need(!GameForeground() && !ActiveUU(), "UU 有其他弹窗或游戏正在运行，未操作。");
        Report(0, "正在打开港服节点列表", "定位 Valorant 国际服，核对中国香港区服");
        Mark("UU 主窗口处于前台=" + (GetForegroundWindow() == main) + "，本轮允许正常切换窗口。");
        wasHidden = !IsWindowVisible(main);
        wasIconic = IsIconic(main);
        iconHadFocus = wasIconic && GetForegroundWindow() == main;
        Mark("启动时最小化=" + wasIconic + "，前台句柄已是最小化的 UU=" + iconHadFocus);
        orig = new Placement
        {
            length = Marshal.SizeOf(typeof(Placement))
        };
        Need(GetWindowPlacement(main, ref orig), "无法确认原始窗口位置。");
        Need(orig.normal.r - orig.normal.l == 1000 && orig.normal.b - orig.normal.t == 688, "UU 窗口需使用默认尺寸。");
        if (wasHidden || wasIconic)
        {
            touched = true;
            if (wasIconic && !wasHidden && !iconHadFocus)
            {
                ShowWindow(main, 0);
                Thread.Sleep(45);
            }

            Need(!ActiveUU(), "最小化时 UU 仍为前台，本次未继续。");
            Park(main);
            ShowWindow(main, 4);
            Park(main);
            Wait(125);
            Need(Outside(main) && !ActiveUU(), "UU 无法在后台显示。");
        }

        for (int t = 0; t < (fresh ? 120 : 6) && !ValidUUWindow(main, false); t++)
        {
            WaitForHome();
            Wait(100);
        }

        Need(ValidUUWindow(main, false) && !ActiveUU(), "请先处理 UU 弹窗，确认回到首页后再试。");
        OpenPage();
    }

    static void OpenPage()
    {
        CardOpen();
        for (int j = 0; j < 440 && dlg == IntPtr.Zero; j++)
        {
            dlg = Window("UUZONENODE");
            if (dlg == IntPtr.Zero)
                Thread.Sleep(j < 40 ? 1 : 5);
        }

        Need(dlg != IntPtr.Zero, "未能打开节点列表。");
        ownPanel = true;
        Park(dlg);
        bool found = false;
        for (int i = 0; i < 16; i++)
        {
            Thread.Sleep(24);
            if (ActiveUU())
                throw new InvalidOperationException("出现额外的 UU 窗口，本轮停止。");
            if (!ValidUUWindow(dlg, true))
                continue;
            if (!Outside(dlg))
                Park(dlg);
            using (var b = Frame(dlg, true))
            {
                foreach (int d in new[]
                {
                    -8,
                    0,
                    -9,
                    -7,
                    -1,
                    1
                }

                )
                {
                    if (Game(b, d))
                    {
                        yAdjust = d;
                        found = true;
                        break;
                    }
                }
            }

            if (found)
                break;
        }

        Need(found && Outside(dlg) && !ActiveUU(), "无法核对屏幕外的 Valorant 节点页。");
        bool hk = false, zone = false;
        using (var b = Frame(dlg, true))
        {
            hk = HongKong(b, yAdjust);
            zone = ImageTag(b, "hongkong", 58, 169 + yAdjust, 21);
        }

        if (!hk && !already)
        {
            if (!zone)
            {
                Button(dlg, 103, 122 + yAdjust);
                Wait(270);
            }

            using (var b = Frame(dlg, true))
                Need(Game(b, yAdjust) && ImageTag(b, "hongkong", 58, 169 + yAdjust, 21), "未找到中国香港标签，未操作。");
            Button(dlg, 104, 174 + yAdjust);
            Wait(450);
        }

        using (var b = Frame(dlg, true))
        {
            Need(Game(b, yAdjust) && HongKong(b, yAdjust), "游戏或区服不匹配。");
            if (Nodes(b, yAdjust))
                Touch("refresh");
            else
                Touch("nodes");
        }

        Report(1, "正在获取港服节点", "等待 UU 返回本次延迟和丢包率");
        Stage("已进入本轮港服测速。");
    }

    static void Safety()
    {
        if (again.WaitOne(0))
        {
            showRequested = true;
            Mark("再次双击，显示本轮进度，不重复提交。");
        }

        CheckWhenReady();
        Need(ownPanel && ValidUUWindow(dlg, true) && !ActiveUU() && GetAsyncKeyState(27) >= 0, "节点页变化或用户取消，已停止。");
        if (!Outside(dlg))
        {
            using (var b = Frame(dlg, true))
                Need(Game(b, yAdjust) && HongKong(b, yAdjust), "无法核实节点页，已停止。");
            Park(dlg);
            Need(Outside(dlg), "未能将本次节点页移回后台。");
        }
    }

    sealed class EmptyPage : Exception
    {
    }

    static bool reopened;
    static void ReopenPage()
    {
        NoGame();
        Safety();
        Need(!submitted && ownPanel && Window("UUZONENODE") == dlg && PID(dlg) == client, "节点窗口已变化，取消重开。");
        using (var b = Frame(dlg, true))
            Need(Nodes(b, yAdjust), "无法确认港服节点页，停止重开。");
        Stage("首屏持续转圈，关闭本轮打开的节点页并重开一次。");
        Report(1, "正在重新获取节点", "首屏加载较慢，正在重新打开香港节点页");
        Need(PostMessage(dlg, 16, IntPtr.Zero, IntPtr.Zero), "无法关闭等待中的节点页。");
        for (int i = 0; i < 60 && Window("UUZONENODE") != IntPtr.Zero; i++)
            Thread.Sleep(25);
        Need(Window("UUZONENODE") == IntPtr.Zero, "UU 尚未关闭加载中的节点页。");
        ownPanel = false;
        dlg = IntPtr.Zero;
        yAdjust = 0;
        Wait(240);
        NoGame();
        CheckWhenReady();
        Need(PID(main) == client && Window("UUMAINFORMV40") == main && ValidUUWindow(main, false), "UU 主页已变化。");
        OpenPage();
    }

    static void Observe()
    {
        Prepare();
        Mark("本轮开始前台属于 UU=" + (PID(GetForegroundWindow()) == client));
        try
        {
            ListCheck();
        }
        catch (EmptyPage)
        {
            reopened = true;
            ReopenPage();
            ListCheck();
        }

        Need(completed, "本轮未读到列表末尾，未启动加速。");
    }

    static Sample Best(List<Sample> all)
    {
        foreach (var g in all.GroupBy(x => x.name))
        {
            var r = g.First();
            Need(!String.IsNullOrEmpty(r.name) && r.name.StartsWith("香港") && r.ms > 0, "发现未识别的节点名称或延迟。");
            Need(g.All(s => s.mode == r.mode && s.ms == r.ms && s.zero == r.zero && s.Key == r.Key), "同一节点有冲突，未使用旧数据。");
        }

        var best = all.Where(r => r.ms > 0 && r.zero).OrderBy(r => r.ms).FirstOrDefault();
        Need(best != null, "没有明确显示零丢包的香港节点。");
        return best;
    }

    static void VerifyConnected(Sample best)
    {
        var sw = Stopwatch.StartNew();
        while (sw.ElapsedMilliseconds < 21500)
        {
            Thread.Sleep(340);
            if (Instance("uu") != client)
                break;
            Dictionary<string, object> data;
            try
            {
                data = api.Probe("status --all", client, 8200);
            }
            catch (HK.Abort e)
            {
                Mark("仅重查连接状态。" + e.Message);
                continue;
            }
            catch (HK.Refused e)
            {
                Mark("仅重查连接状态。" + e.Message);
                continue;
            }

            var arr = HK.Data.Items(data, "boosters").Where(x => HK.Data.Str(x, "gameId") == HK.Data.Game).ToList();
            if (arr.Count != 1)
                continue;
            var r = arr[0];
            if (HK.Data.Str(r, "status") != "boosting")
                continue;
            string name = HK.Data.Str(r, "nodeName");
            Need(name == best.name, "UU 已加速，但实际线路与选择结果不一致，未强制重连。");
            var ping = HK.Data.Metric(r, false);
            var loss = HK.Data.Metric(r, true);
            if (ping <= 0 || loss < 0)
                continue;
            Finish("加速成功", name + "    ·    丢包 " + loss + "%", ping + " ms");
            Mark("UU 已确认加速 " + name + "，当前 " + ping + " ms，丢包 " + loss + "%，节点 ID " + HK.Data.Str(r, "nodeId"));
            if (loss > 0)
                Mark("连接后丢包已变化。保留现有线路，不自动断开。");
            return;
        }

        throw new InvalidOperationException("已发出加速请求，等待 UU 回读超时。未再次提交。");
    }

    static void LocateTest(Surface s, Sheet p, List<Sample> all)
    {
        Safety();
        int unique = all.Select(r => r.Key).Distinct().Count();
        Need(all.Count >= 20 && p.Bottom() >= p.End() - 2 && !p.More(), "列表末尾未确认。");
        var best = Best(all);
        Report(2, "正在选择最优节点", "已读 " + unique + " 条    ·    " + best.name + "    ·    丢包 0%", best.ms + " ms");
        Mark("本次共 " + all.Count + " 行，去重 " + unique + " 条，显示零丢包 " + all.Where(r => r.zero).Select(r => r.Key).Distinct().Count() + " 条。最低 " + best.name + " " + best.ms + " ms，到此耗时 " + elapsed.ElapsedMilliseconds + " ms。");
        using (var f = new FileStream(Path.Combine(outDir, "本次候选.tsv"), FileMode.CreateNew, FileAccess.Write, FileShare.Read))
        using (var w = new StreamWriter(f, new UTF8Encoding(true)))
        {
            w.WriteLine("节点\t模式\t延迟毫秒\t显示零丢包");
            foreach (var r in all.GroupBy(z => z.Key).Select(g => g.First()))
                w.WriteLine(r.name + "\t" + (r.mode == "R" ? "路由" : "进程") + "\t" + r.ms + "\t" + (r.zero ? "是" : "否"));
        }

        var target = Locate(s, p, all, best);
        Safety();
        Need(target.name == best.name && target.ms == best.ms && target.zero, "复核数据变化，未启动。");
        Mark("已回到 " + target.name + " 且复核为 " + target.ms + " ms，0% 丢包。累计 " + elapsed.ElapsedMilliseconds + " ms。");
        Need(p.Check() && (already || p.At("go", 23)), "未识别港服页或加速按钮，可能需要适配新版界面。");
        if (preview)
        {
            AwaitStatus();
            CheckWhenReady();
            s.Save(9901);
            Finish("选线预览完成", best.name + "    ·    0% 丢包    ·    未提交加速", best.ms + " ms");
            Mark("只读预览完成，未点选节点或执行加速。");
            completed = true;
            return;
        }

        Wait(280);
        CanStart();
        Safety();
        s.Update(2);
        Need(p.Check() && p.At("go", 23), "区服或加速按钮已变化。");
        var row = p.Rows().FirstOrDefault(r => r.Key == target.Key && r.zero && r.ms == target.ms && r.y == target.y);
        Need(row != null, "目标行已变化。");
        if (!row.selected)
        {
            Button(dlg, 320, row.y + 12 + yAdjust);
            Wait(180);
        }

        bool verified = false;
        for (int t = 0; t < 12; t++)
        {
            Safety();
            s.Update(2);
            if (p.Check() && p.At("go", 23) && p.Rows().Any(r => r.selected && r.name == best.name && r.mode == best.mode && r.zero && r.ms == best.ms))
            {
                verified = true;
                break;
            }

            Thread.Sleep(25);
        }

        if (!verified)
            s.Save(9998);
        Need(verified, "未确认选中目标节点，不执行加速。");
        NoGame();
        Safety();
        Button(dlg, 360, 463 + yAdjust);
        submitted = true;
        Report(3, "正在加速，请稍候", best.name + "    ·    等待 UU 确认连接", best.ms + " ms");
        Stage("已向 UU 发送一次立即加速。累计 " + elapsed.ElapsedMilliseconds + " ms。");
        VerifyConnected(best);
        completed = true;
    }

    static int Run()
    {
        try
        {
            var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "UUHKSelector", "V3");
            Directory.CreateDirectory(dir);
            latest = Path.Combine(dir, "最近一次.txt");
            outDir = Path.Combine(dir, DateTime.Now.ToString("yyyyMMdd-HHmmss") + "-" + Guid.NewGuid().ToString("N").Substring(0, 6));
            Directory.CreateDirectory(outDir);
            using (var logFile = new FileStream(Path.Combine(outDir, "本次记录.txt"), FileMode.CreateNew, FileAccess.Write, FileShare.Read))
            using (var w = new StreamWriter(logFile, new UTF8Encoding(true)))
            {
                w.AutoFlush = true;
                Console.SetOut(w);
                Stage("无畏契约港服 V3.2 自适应版 " + (preview ? "预览" : "双击选线") + " " + DateTime.Now.ToString("yyyy-MM-dd"));
                try
                {
                    CheckClient();
                    InitTags();
                    using (reference = BuildReference())
                    {
                        try
                        {
                            Observe();
                        }
                        finally
                        {
                            Restore();
                        }
                    }

                    return 0;
                }
                catch (Exception e)
                {
                    failure = (submitted ? "已提交，未重试。" : "未提交加速。") + e.Message;
                    Mark(failure);
                    return 2;
                }
                finally
                {
                    if (again.WaitOne(0))
                        Mark("运行中收到重复双击，本轮只处理一次。");
                    Mark("进度窗口显示 " + shownCount + " 次，检测到进度窗口成为前台 " + focusCount + " 次。");
                    Mark("运行目录 " + outDir);
                    LiveLog();
                }
            }
        }
        catch (Exception e)
        {
            failure = "一键加速无法完成。" + e.Message;
            return 3;
        }
    }

    [STAThread]
    static int Main(string[] args)
    {
        if (args.Length > 1 || args.Length == 1 && args[0] != "--preview")
            return 7;
        preview = args.Length == 1;
        int code;
        using (var signal = new EventWaitHandle(false, EventResetMode.AutoReset, "Local\\UUHKAutoSelectThreeWake"))
        using (var mux = new Mutex(false, "Local\\UUHKAutoSelectThree"))
        {
            again = signal;
            bool locked = false;
            try
            {
                locked = mux.WaitOne(0);
            }
            catch (AbandonedMutexException)
            {
                locked = true;
            }

            if (!locked)
            {
                signal.Set();
                // No second selector. A just-closed UU may still be unwinding the previous task.
                if (!api.Running)
                {
                    try
                    {
                        locked = mux.WaitOne(1800);
                    }
                    catch (AbandonedMutexException)
                    {
                        locked = true;
                    }
                }

                if (!locked)
                    return 6;
            }

            try
            {
                signal.Reset();
                StartProgress();
                code = Run();
            }
            finally
            {
                mux.ReleaseMutex();
            }
        }

        EndProgress(code);
        return code;
    }
}
