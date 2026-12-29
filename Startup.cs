using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Collections.Generic;
using System.Threading;
using System.Windows.Forms;
using System.Runtime.InteropServices;

partial class UUControl
{
    static EventWaitHandle again;
    static string latest;
    static string failure;
    static string lastWait;
    static int launches;
    static long lastLaunch = -10000;
    static long missingSince = -1;
    static bool sawClient;
    static void LiveLog()
    {
        if (latest == null || outDir == null)
            return;
        try
        {
            File.Copy(Path.Combine(outDir, "本次记录.txt"), latest, true);
        }
        catch
        {
        }
    }

    static void Stage(string msg)
    {
        Mark(msg);
        LiveLog();
    }

    static void Notice(string title, string msg, bool warning)
    {
        if (preview)
            return;
        try
        {
            using (var icon = new NotifyIcon())
            {
                icon.Icon = warning ? SystemIcons.Warning : SystemIcons.Information;
                icon.Text = "无畏契约港服一键加速 V3.2 自适应版";
                icon.Visible = true;
                icon.ShowBalloonTip(3500, title, msg.Length > 140 ? msg.Substring(0, 138) + "…" : msg, warning ? ToolTipIcon.Warning : ToolTipIcon.Info);
                var sw = Stopwatch.StartNew();
                while (sw.ElapsedMilliseconds < 3600)
                {
                    Application.DoEvents();
                    Thread.Sleep(70);
                }

                icon.Visible = false;
            }
        }
        catch
        {
        }
    }

    static int Instance(string name)
    {
        var ps = Process.GetProcessesByName(name);
        try
        {
            return ps.Length == 0 ? 0 : ps.Length == 1 ? ps[0].Id : -1;
        }
        finally
        {
            foreach (var proc in ps)
                proc.Dispose();
        }
    }

    enum StartStep
    {
        Wait,
        Check,
        Launch,
        Failed
    }

    static StartStep Decide(int pid, bool launcher, long absentMs, long sinceLaunch, int attempts, bool seen)
    {
        if (pid > 0)
            return StartStep.Check;
        if (pid < 0 || launcher)
            return StartStep.Wait;
        if (seen && absentMs < 500)
            return StartStep.Wait;
        if (attempts != 0 && sinceLaunch < (seen ? 1500 : 5400))
            return StartStep.Wait;
        return attempts >= 2 ? StartStep.Failed : StartStep.Launch;
    }

    static void LaunchUU()
    {
        NoGame();
        string launcher = HK.Install.Launcher(installRoot);
        if (Instance("uu") != 0 || Instance("uu_launcher") != 0)
            return;
        using (HK.Install.Open(launcher, HK.Install.Role.Launcher))
        {
            NoGame();
            if (Instance("uu") != 0 || Instance("uu_launcher") != 0)
                return;
            fresh = true;
            lastLaunch = elapsed.ElapsedMilliseconds;
            launches++;
            Stage("已验证网易 UU 启动器 " + FileVersionInfo.GetVersionInfo(launcher).FileVersion + "，第 " + launches + " 次启动。");
            using (var u = Process.Start(new ProcessStartInfo { FileName = launcher, WorkingDirectory = installRoot, UseShellExecute = false, WindowStyle = ProcessWindowStyle.Hidden, CreateNoWindow = true }))
            {
                Need(u != null, "启动器未启动。");
                Mark("启动器进程 " + u.Id);
            }
        }
    }

    static void Waiting(string why)
    {
        if (why != lastWait)
        {
            lastWait = why;
            Report(0, "正在启动 UU 加速器", why);
            Stage(why);
        }
    }

    static bool Responsive(IntPtr window, int id)
    {
        IntPtr result;
        return window != IntPtr.Zero && PID(window) == id && SendMessageTimeout(window, 0, IntPtr.Zero, IntPtr.Zero, 3, 240, out result) != IntPtr.Zero;
    }

    [DllImport("user32.dll")]
    static extern IntPtr GetWindow(IntPtr h, uint command);

    // The update notes dialog is modal. Never click a generic "OK": check the
    // signed process, owner, window class, geometry and the two static captions.
    static string NoticePattern(IntPtr popup)
    {
        using (var image = new Bitmap(472, 305))
        using (var g = Graphics.FromImage(image))
        {
            var dc = g.GetHdc();
            try { if (!PrintWindow(popup, dc, 2)) return ""; }
            finally { g.ReleaseHdc(dc); }
            var mask = new List<byte>();
            foreach (var r in new[] { new Rectangle(140, 35, 192, 24), new Rectangle(208, 255, 64, 24) })
                for (int y = r.Top; y < r.Bottom; y++)
                    for (int x = r.Left; x < r.Right; x++)
                        mask.Add((byte)(image.GetPixel(x, y).R > 150 ? 1 : 0));
            using (var sha = System.Security.Cryptography.SHA256.Create())
                return BitConverter.ToString(sha.ComputeHash(mask.ToArray())).Replace("-", "");
        }
    }

    const string UpdatePattern = "DC69ECD085760CB14999B692405086C20ADCC0F6040269CBAFDE5D3163052E97";
    static bool IsUpdateNotice(bool owned, string cls, int width, int height, string pattern)
    {
        return owned && cls == "UPDATETIP" && width == 472 && height == 305 && pattern == UpdatePattern;
    }

    static bool MatchUpdateNotice(IntPtr h)
    {
        RECT r;
        if (h == IntPtr.Zero || PID(h) != client || !IsWindowVisible(h) || !IsWindowEnabled(h)
            || !GetWindowRect(h, out r) || GetWindow(h, 4) != main || IsWindowEnabled(main)) return false;
        var cls = new System.Text.StringBuilder(100);
        GetClassName(h, cls, 100);
        return IsUpdateNotice(PID(main) == client, cls.ToString(), r.r - r.l, r.b - r.t, NoticePattern(h));
    }

    static bool closedUpdate;
    static void WaitForHome()
    {
        if (IsWindowEnabled(main)) return;
        Report(0, "正在检查 UU 提示窗口", "仅识别已完成升级的提示");
        for (int i = 0; i < (fresh ? 60 : 16); i++)
        {
            NoGame();
            Need(PID(main) == client && Window("UUMAINFORMV40") == main, "UU 窗口发生变化。");
            if (IsWindowEnabled(main)) return;
            var h = Window("UPDATETIP");
            if (!closedUpdate && MatchUpdateNotice(h) && Released())
            {
                Wait(95);
                NoGame();
                if (!MatchUpdateNotice(h) || Window("UPDATETIP") != h) continue;
                closedUpdate = true;
                Need(PostMessage(h, 16, IntPtr.Zero, IntPtr.Zero), "请手动关闭 UU 更新说明。");
                Stage("已识别 UU 升级完成提示，发送一次关闭请求。");
            }
            Wait(100);
        }
        Need(IsWindowEnabled(main), "请先处理 UU 弹窗，回到首页后再试。");
    }

    static void Boot()
    {
        long end = elapsed.ElapsedMilliseconds + 32000, firstSeen = 0;
        int pid = 0, checkedPid = 0;
        lastWait = null;
        while (elapsed.ElapsedMilliseconds < end)
        {
            NoGame();
            if (again.WaitOne(0))
            {
                showRequested = true;
                Stage("收到再次双击，重新检查客户端。共用本轮任务。");
            }

            int id = Instance("uu");
            long ms = elapsed.ElapsedMilliseconds;
            if (id != pid)
            {
                if (pid > 0)
                {
                    Stage("等待期间原 UU 进程 " + pid + " 已退出或变更，重新检测。");
                    fresh = true;
                }

                pid = id;
                checkedPid = 0;
                firstSeen = ms;
                if (id > 0)
                {
                    sawClient = true;
                    Stage("检测到 UU 进程 " + id + "，等待窗口就绪。");
                }
            }

            if (id != 0)
                missingSince = -1;
            else if (missingSince < 0)
                missingSince = ms;
            bool launcher = id == 0 && Instance("uu_launcher") != 0;
            var step = Decide(id, launcher, ms - missingSince, ms - lastLaunch, launches, sawClient);
            if (step == StartStep.Failed)
                throw new InvalidOperationException("两次启动后仍找不到 UU 客户端。请检查网易 UU 是否能正常打开。");
            if (step == StartStep.Launch)
            {
                LaunchUU();
            }
            else if (step == StartStep.Wait)
            {
                if (launcher)
                    fresh = true;
                Waiting(id < 0 ? "正在等待旧 UU 退出。" : launcher ? "网易启动器仍在运行，等它完成。" : "等待 UU 客户端启动。");
            }
            else if (ms - firstSeen >= 240)
            {
                try
                {
                    if (checkedPid != id)
                    {
                        CheckInstalledUU();
                        if (client != id)
                            continue;
                        checkedPid = id;
                    }

                    IntPtr w = Window("UUMAINFORMV40");
                    if (!Responsive(w, id))
                        Waiting("UU 窗口尚未就绪。");
                    else
                    {
                        main = w;
                        Report(0, "正在连接 UU 加速器", "检查登录状态和当前加速任务");
                        var target = id;
                        check = System.Threading.Tasks.Task.Run(() => ReadStatus(target, true));
                        for (int n = 0; n < 8 && !check.IsCompleted; n++)
                            Thread.Sleep(30);
                        if (id == Instance("uu") && Window("UUMAINFORMV40") == w && Responsive(w, id))
                        {
                            Stage("UU 窗口已就绪，进程 " + id + "，累计 " + elapsed.ElapsedMilliseconds + " ms。");
                            return;
                        }

                        Waiting("UU 正在更换窗口，重新确认。");
                    }
                }
                catch (HK.Abort e)
                {
                    Waiting(e.Message);
                }
                catch (HK.Refused e)
                {
                    Waiting(e.Message);
                }
                catch (System.ComponentModel.Win32Exception)
                {
                    Waiting("正在等待 UU 窗口。");
                }
                catch (InvalidOperationException)
                {
                    if (Instance("uu") == id)
                        throw;
                    Waiting("UU 已退出，重新检查。");
                }
            }

            Wait(135);
        }

        throw new InvalidOperationException("UU 启动超时。" + lastWait + " 请检查 UU 更新、登录和 AI 连接。");
    }
}
