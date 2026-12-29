using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Reflection;
using Install = HK.Install;

partial class UUControl
{
    static int passed;
    static void Pass(bool ok, string label)
    {
        if (!ok)
            throw new Exception(label);
        Console.WriteLine("OK " + label);
        passed++;
    }

    static void Rejected(Action act, string label)
    {
        try
        {
            act();
        }
        catch (InvalidOperationException)
        {
            Pass(true, label);
            return;
        }

        throw new Exception("unsafe " + label);
    }

    static Sample S(string name, int ms, bool zero)
    {
        return new Sample
        {
            name = "香港移动" + name,
            mode = "P",
            hash = name,
            y = 212,
            ms = ms,
            zero = zero
        };
    }

    static void Stamp(Bitmap b, string key, int left, int top)
    {
        var t = symbols[key];
        for (int j = 0; j < t.h; j++)
            for (int i = 0; i < t.w; i++)
            {
                int v = t.data[j * t.w + i];
                b.SetPixel(left + i, top + j, Color.FromArgb(v, v, v));
            }
    }

    // Build six deterministic, isolated rows with the same glyph geometry as
    // the reader expects. No accounts, network activity, or screen capture.
    static void PutNumber(Bitmap b, string value, int x, int y)
    {
        foreach (char c in value)
        {
            Stamp(b, c.ToString(), x, y);
            x += 8;
        }
    }

    static Bitmap Fixture()
    {
        var b = BuildReference();
        var codes = new[]
        {
            "19221",
            "5624",
            "20500",
            "11332",
            "19068",
            "13360"
        };
        Stamp(b, "go", symbols["go"].x, symbols["go"].y);
        for (int i = 0; i < codes.Length; i++)
        {
            int y = 212 + 36 * i;
            var carrier = i == 1 ? "speed" : "mobile";
            Stamp(b, carrier, 100, y + 9);
            PutNumber(b, codes[i], 100 + symbols[carrier].w, y + 13);
            PutNumber(b, i == 1 ? "34" : "44", 290, y + 13);
            Stamp(b, "ms", 306, y + 13);
            Stamp(b, "zero", 425, y + 9);
            Stamp(b, i == 1 ? "modeR" : "modeP", 562, y + 9);
        }

        b.SetPixel(76, 230, Color.Blue);
        b.SetPixel(696, 212, Color.White);
        return b;
    }

    static void TestInstall()
    {
        const string root = @"D:\Games\NetEase UU";
        const string vendor = "NetEase (Hangzhou) Network Co., Ltd";
        Pass(Install.RootFromIcon("\"" + root + "\\uu_launcher.exe\",0") == root, "registered quoted icon with spaces");
        Pass(Install.RootFromIcon(root + @"\uu_launcher.exe") == root, "unquoted machine registration");
        Pass(Install.RootFromIcon(root + @"\something.exe") == null, "unrelated registry icon");
        Pass(Install.RootFromIcon(root + @"\uu_launcher.exe --switch") == null, "command argument rejected");
        Pass(Install.ClientPath(root, root + @"\5266\uu.exe"), "old build folder");
        Pass(Install.ClientPath(root, root + @"\5268\uu.exe"), "new build folder");
        Pass(Install.ClientPath(root, root + @"\6.91.3.100\UU.EXE"), "future dotted build");
        Pass(Install.ClientPath(root, root + @"\8901\uu.exe"), "future numeric build");
        Pass(Install.ClientPath(root, root + @"\uu.exe"), "flat installation");
        Pass(!Install.ClientPath(root, root + @"2\5268\uu.exe"), "sibling installation rejected");
        Pass(!Install.ClientPath(root, root + @"\..\5268\uu.exe"), "traversal rejected");
        Pass(!Install.ClientPath(root, root + @"\temp\uu.exe"), "unexpected subfolder rejected");
        Pass(!Install.ClientPath(root, root + @"\5268\other.exe"), "unexpected binary rejected");
        Pass(!Install.ClientPath(root, @"\\server\UU\5268\uu.exe"), "network path rejected");
        Pass(!Install.ClientPath(root, root + @"\uu.exe:extra"), "alternate stream rejected");
        Pass(Install.Identity(Install.Role.Client, vendor, "UU加速器", "uu.exe"), "client identity");
        Pass(Install.Identity(Install.Role.Launcher, vendor, "UU加速器", "launcher.exe"), "launcher identity");
        Pass(Install.Identity(Install.Role.Cli, vendor, "UU CLI", "uu_cli.exe"), "CLI identity");
        Pass(!Install.Identity(Install.Role.Client, vendor + " X", "UU加速器", "uu.exe"), "no publisher prefix matching");
        Pass(!Install.Identity(Install.Role.Client, vendor, "UU加速器", "launcher.exe"), "role mismatch");
        Pass(!Install.Identity(Install.Role.Client, vendor, "Other", "uu.exe"), "wrong product");
        Pass(IsUpdateNotice(true, "UPDATETIP", 472, 305, UpdatePattern), "known update notes only");
        Pass(!IsUpdateNotice(false, "UPDATETIP", 472, 305, UpdatePattern), "wrong owner");
        Pass(!IsUpdateNotice(true, "LOGIN", 472, 305, UpdatePattern), "other modal");
        Pass(!IsUpdateNotice(true, "UPDATETIP", 472, 307, UpdatePattern), "different dialog layout");
        Pass(!IsUpdateNotice(true, "UPDATETIP", 472, 305, ""), "unrecognized update prompt");
        Rejected(() => { using (Install.Open(Assembly.GetExecutingAssembly().Location, Install.Role.Client)) {} }, "unsigned file rejected");
    }

    public static int VerifyInstallation()
    {
        string root = Install.Root();
        using (var f = Install.Open(Install.Launcher(root), Install.Role.Launcher))
            Console.WriteLine("Launcher " + System.Diagnostics.FileVersionInfo.GetVersionInfo(f.Name).FileVersion);
        using (var f = HK.LocalUU.OpenCli())
            Console.WriteLine("CLI " + System.Diagnostics.FileVersionInfo.GetVersionInfo(f.Name).FileVersion);
        int count = 0;
        foreach (var dir in Directory.GetDirectories(root).Concat(new[] { root }))
        {
            string file = Path.Combine(dir, "uu.exe");
            if (!Install.ClientPath(root, file) || !File.Exists(file)) continue;
            using (Install.Open(file, Install.Role.Client))
                Console.WriteLine("Client " + System.Diagnostics.FileVersionInfo.GetVersionInfo(file).FileVersion);
            count++;
        }
        Need(count > 0, "No compatible installed client");
        return 0;
    }

    public static int VerifyOffline()
    {
        TestInstall();
        InitTags();
        Pass(ShouldReopen(true, 0, -1, 6000, false), "reopen empty first screen");
        Pass(!ShouldReopen(true, 0, -1, 6000, true), "only one reopen");
        Pass(!ShouldReopen(false, 0, -1, 6000, false), "no reopen on unknown region");
        Pass(!ShouldReopen(true, 5, 212, 6100, false), "do not discard populated page");
        Pass(!ShouldReopen(true, 0, -1, 2500, false), "normal first page not interrupted");
        ScanProgress(new List<Sample> { S("999", 18, false), S("777", 35, true) });
        Pass(view.step == 1 && view.detail.Contains("35 ms") && view.badge.StartsWith("2"), "progress excludes packet loss");
        Finish("加速成功", "香港", "35 ms");
        Pass(view.finished && !view.failed && view.step == 3, "success progress");
        Pass(!UnsafeTarget(true, true, false, false), "UU main window already foreground");
        Pass(!UnsafeTarget(true, false, true, true), "selector owned node window foreground");
        Pass(!UnsafeTarget(false, false, false, false), "switch to other program mid scan");
        Pass(UnsafeTarget(true, false, true, false), "foreign node dialog");
        Pass(UnsafeTarget(true, false, false, false), "other UU popup");
        Pass(!UnsafeTarget(true, true, false, true) && !UnsafeTarget(false, false, false, true) && !UnsafeTarget(true, false, true, true) && !UnsafeTarget(true, true, false, true), "foreground changes during scan");
        var gate = new CheckResult
        {
            data = HK.Data.Parse("{\"success\":true,\"data\":{\"isBoosting\":false,\"boosters\":[]}}"),
            pid = 13,
            returned = 3500
        };
        Pass(ConfirmedIdle(13, gate, 4000), "fresh status for same pid");
        Pass(!ConfirmedIdle(14, gate, 4000), "pid changed");
        Pass(!ConfirmedIdle(13, gate, 9000), "old status discarded");
        Pass(!ConfirmedIdle(13, null, 4000), "unknown status");
        gate.data["isBoosting"] = true;
        Pass(!ConfirmedIdle(13, gate, 4000), "already active never submit");
        Pass(AssessFirst(true, false, 3800, false) == FirstPage.Wait, "slow network spinner after 3.8s");
        Pass(AssessFirst(true, false, 8000, false) == FirstPage.Refresh, "refresh once when first page times out");
        Pass(AssessFirst(true, false, 9500, true) == FirstPage.Wait, "no second refresh");
        Pass(AssessFirst(false, false, 9000, false) == FirstPage.Wait, "never refresh unconfirmed screen");
        Pass(AssessFirst(true, true, 11200, true) == FirstPage.Read, "first page finally ready");
        Pass(AssessFirst(true, false, 15000, true) == FirstPage.Fail, "stop if still missing");
        Pass(!CompleteFirst(new List<Sample>(), -1), "empty list not eligible");
        Pass(Decide(0, false, 0, 20000, 0, false) == StartStep.Launch, "open from fully closed");
        Pass(Decide(1, false, 0, 20000, 0, false) == StartStep.Check, "existing client - check no duplicate");
        Pass(Decide(0, true, 0, 20000, 0, false) == StartStep.Wait, "launcher still exiting");
        Pass(Decide(0, false, 200, 20000, 0, false) == StartStep.Launch, "old launcher exited without opening UU");
        Pass(Decide(0, false, 0, 20000, 0, true) == StartStep.Wait, "transient restart gap");
        Pass(Decide(0, false, 550, 20000, 0, true) == StartStep.Launch, "reopen after closing old client");
        Pass(Decide(0, false, 2000, 2000, 1, false) == StartStep.Wait, "do not race slow launcher");
        Pass(Decide(0, false, 5500, 5500, 1, false) == StartStep.Launch, "retry if launcher never created client");
        Pass(Decide(0, false, 630, 1800, 1, true) == StartStep.Launch, "retry if first client disappeared");
        Pass(Decide(0, false, 5600, 5600, 2, true) == StartStep.Failed, "bounded retry");
        Pass(Decide(-1, false, 0, 10000, 1, true) == StartStep.Wait, "never launch over multiple clients");
        Pass(Decide(351, true, 0, 0, 2, true) == StartStep.Check, "ready after retry");
        var one = S("112", 32, true);
        var two = S("114", 31, false);
        var three = S("116", 32, true);
        Pass(Best(new List<Sample> { two, one, three }) == one, "ignore lower RTT with loss and keep first tie");
        Pass(Best(new List<Sample> { three, three }) == three, "allow duplicate identical rows");
        Rejected(() => Best(new List<Sample> { two }), "no eligible");
        Rejected(() => Best(new List<Sample> { S("99", 0, true) }), "unknown latency");
        Rejected(() => Best(new List<Sample> { one, S("112", 30, true) }), "conflicting measurement");
        Rejected(() => Best(new List<Sample> { one, S("112", 32, false) }), "loss conflict");
        Pass(Overlap(new List<Sample> { one, two }, new List<Sample> { two, three }) == 1, "overlap");
        Pass(Overlap(new List<Sample> { one, two }, new List<Sample> { three }) == 0, "discontinuity");
        Pass(Idle(HK.Data.Parse("{\"success\":true,\"data\":{\"isBoosting\":false,\"boosters\":[]}}")), "idle status");
        Pass(!Idle(HK.Data.Parse("{\"success\":true,\"data\":{\"isBoosting\":true,\"boosters\":[]}}")), "busy status");
        Pass(!Idle(HK.Data.Parse("{\"success\":true,\"data\":{}}")), "indeterminate status");
        using (var img = new Bitmap(1000, 688))
        {
            Pass(Card(img) < 0, "wrong game stopped");
            Stamp(img, "home", 154, 36);
            Stamp(img, "label", 106, 426);
            Stamp(img, "ico", 166, 103);
            Pass(Card(img) == 0 && ImageTag(img, "ico", 166, 103), "home card template and zone icon");
        }

        using (reference = Fixture())
        using (var s = new Surface())
        {
            for (int shift = 0; shift >= -8; shift -= 8)
            {
                yAdjust = shift;
                using (var b = s.View())
                using (var g = Graphics.FromImage(b))
                {
                    g.DrawImageUnscaled(reference, 0, shift);
                }

                var p = new Sheet(s);
                var rows = p.Rows();
                Pass(CompleteFirst(rows, p.BarTop()) && !CompleteFirst(rows, -1), "require actual first page and scroll bar " + shift);
                Pass(p.Check() && p.At("go", 23) && p.BarTop() == 212, "Hong Kong idle page " + shift);
                Pass(rows.Count == 6 && rows.All(x => x.zero) && rows[0].selected && !rows[1].selected && rows[0].ms == 44 && rows[1].ms == 34 && Best(rows).name == "香港高速专网5624", "six synthetic rows and lowest " + shift);
                using (var b = s.View())
                using (var g = Graphics.FromImage(b))
                {
                    g.FillRectangle(Brushes.Gray, 425, 248 + 9 + shift, 31, 19);
                }

                Pass(Best(p.Rows()).name != "香港高速专网5624", "unreadable loss disqualified " + shift);
                using (var b = s.View())
                using (var g = Graphics.FromImage(b))
                {
                    var go = symbols["go"];
                    g.FillRectangle(Brushes.Gray, go.x, go.y + shift, go.w, go.h);
                }
                Pass(p.Check() && !p.At("go", 23), "missing button blocks acceleration " + shift);
                using (var b = s.View())
                using (var g = Graphics.FromImage(b))
                {
                    g.FillRectangle(Brushes.Gray, 540, 90 + shift, 155, 42);
                }

                Pass(!p.Check(), "wrong region " + shift);
            }
        }

        Console.WriteLine("Passed " + passed);
        return 0;
    }
}

class VerifyV3
{
    static int Main(string[] args)
    {
        try
        {
            if (args.Length == 1 && args[0] == "--installed") return UUControl.VerifyInstallation();
            return args.Length == 0 ? UUControl.VerifyOffline() : 7;
        }
        catch (Exception e)
        {
            Console.WriteLine("Failed " + e.Message);
            return 1;
        }
    }
}
