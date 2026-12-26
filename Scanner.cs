using System;
using System.Collections.Generic;
using System.IO;
using System.Diagnostics;
using System.Threading;
using System.Linq;

partial class UUControl
{
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    static extern bool RedrawWindow(IntPtr h, IntPtr area, IntPtr region, int flags);
    static void ShortWait()
    {
        long q = Stopwatch.GetTimestamp() + Stopwatch.Frequency / 540;
        do
        {
            Thread.SpinWait(40);
        }
        while (Stopwatch.GetTimestamp() < q);
    }

    static void MoreClick(Sheet page)
    {
        Need(page.Check() && page.More() && ValidUUWindow(dlg, true), "more moved");
        var p = new IntPtr(((page.End() - 19 + yAdjust) << 16) | 369);
        Msg(0x201, new IntPtr(1), p);
        Msg(0x202, IntPtr.Zero, p);
    }

    enum FirstPage
    {
        Wait,
        Read,
        Refresh,
        Fail
    }

    static FirstPage AssessFirst(bool correctPage, bool complete, long ms, bool refreshed)
    {
        if (correctPage && complete)
            return FirstPage.Read;
        if (ms >= 15000)
            return FirstPage.Fail;
        return correctPage && ms >= 8000 && !refreshed ? FirstPage.Refresh : FirstPage.Wait;
    }

    static bool ShouldReopen(bool valid, int count, int bar, long ms, bool retried)
    {
        return valid && count == 0 && bar < 0 && ms >= 5700 && !retried;
    }

    static bool CompleteFirst(List<Sample> rows, int barTop)
    {
        return rows.Count >= 6 && barTop == 212 && rows[0].y == 212 && rows.All(r => r.ms > 0);
    }

    static void ListCheck()
    {
        var sw = Stopwatch.StartNew();
        int desired = 0, px = 0, lag = 0;
        var all = new List<Sample>();
        int read = 0, loads = 0, stale = 0, active = 0, fix = 0, recover = 0;
        Wait(1780);
        using (var s = new Surface())
        {
            var page = new Sheet(s);
            s.Update(2);
            Mark("header=" + page.Check() + " top=" + page.BarTop() + " more=" + page.More());
            try
            {
                bool afterMore = false;
                bool fastExpand = true;
                bool slow = false, refreshed = false;
                long startDelay = 0, unreadableSince = -1;
                while (sw.ElapsedMilliseconds < 24500 + startDelay && read < 1300)
                {
                    if (GetAsyncKeyState(27) < 0)
                        throw new InvalidOperationException("stop");
                    if (PID(GetForegroundWindow()) == client)
                        active++;
                    Safety();
                    if (read > 0)
                        s.Update(2);
                    read++;
                    bool valid = page.Check();
                    var rows = valid ? page.Rows() : new List<Sample>();
                    if (all.Count == 0)
                    {
                        long ms = sw.ElapsedMilliseconds;
                        if (ShouldReopen(valid, rows.Count, page.BarTop(), ms, reopened))
                            throw new EmptyPage();
                        var result = AssessFirst(valid, valid && CompleteFirst(rows, page.BarTop()), ms, refreshed);
                        if (result == FirstPage.Fail)
                        {
                            if (valid)
                                s.Save(7000 + read);
                            throw new InvalidOperationException("UU 的港服节点列表未加载完整，已停止。请检查 UU 网络连接。");
                        }

                        if (result != FirstPage.Read)
                        {
                            if (ms >= 3650 && !slow)
                            {
                                slow = true;
                                Report(1, "正在等待港服测速", "UU 仍在加载，暂未返回完整首屏");
                                Stage("首屏仍在加载，等 UU 返回本次测速数据。");
                            }

                            if (result == FirstPage.Refresh)
                            {
                                NoGame();
                                Safety();
                                Stage("尚未获取完整首屏，重新请求一次港服测速。");
                                Touch("refresh");
                                refreshed = true;
                                Wait(1500);
                            }
                            else
                                Thread.Sleep(ms < 3700 ? 25 : 75);
                            continue;
                        }

                        startDelay = Math.Max(0, ms - 1800);
                        ScanProgress(rows);
                        Mark("本轮首屏数据已齐，用时 " + ms + " ms。");
                        if (preview)
                            s.Save(0);
                    }

                    Need(valid, "区服页面变化，未继续操作。");
                    bool more = page.More();
                    int bottom = page.Bottom();
                    if (rows.Count < 4 || rows.Any(r => r.ms <= 0))
                    {
                        if (unreadableSince < 0)
                            unreadableSince = sw.ElapsedMilliseconds;
                        if (sw.ElapsedMilliseconds - unreadableSince > 1600)
                        {
                            s.Save(7000 + read);
                            throw new InvalidOperationException("部分节点仍缺少本轮延迟，未使用不完整列表。");
                        }

                        Thread.Sleep(22);
                        continue;
                    }

                    unreadableSince = -1;
                    for (int h = 1; h < rows.Count; h++)
                        Need(rows[h].y == rows[h - 1].y + 36, "存在未读到的节点行，自动加速已取消。");
                    int overlap = Overlap(all, rows);
                    if (all.Count > 0 && overlap == 0 && fix < 5)
                    {
                        fix++;
                        recover++;
                        if (fix > 1)
                            s.Step(2);
                        Thread.Sleep(7);
                        continue;
                    }

                    if (all.Count > 0 && overlap == 0)
                    {
                        s.Save(7000 + read);
                        Mark("break prev=" + String.Join(" ", all.Skip(Math.Max(0, all.Count - 4)).Select(r => r.name + "@" + r.y)) + " now=" + String.Join(" ", rows.Select(r => r.name + "@" + r.y)));
                        throw new InvalidOperationException("page gap");
                    }

                    fix = 0;
                    if (afterMore && more)
                    {
                        if (++stale > 16)
                        {
                            s.Save(7000 + read);
                            throw new InvalidOperationException("not expanded");
                        }

                        continue;
                    }

                    px = 212 + (all.Count - overlap) * 36 - rows[0].y;
                    if (afterMore && px < desired && !more)
                        fastExpand = false;
                    if (px < desired && !more && bottom < page.End() - 2 && lag < 1 && fix == 0)
                    {
                        lag++;
                        continue;
                    }

                    lag = 0;
                    bool expanded = afterMore;
                    afterMore = false;
                    if (rows.Count > overlap || expanded)
                        stale = 0;
                    else
                        stale++;
                    for (int j = 0; j < overlap; j++)
                    {
                        var r = all[all.Count - overlap + j];
                        Need(r.ms == rows[j].ms && r.zero == rows[j].zero, "sample changed");
                    }

                    all.AddRange(rows.Skip(overlap));
                    if (more)
                    {
                        Need(all.Count == (loads + 1) * 20, "group count " + all.Count);
                        MoreClick(page);
                        loads++;
                        afterMore = true;
                        stale = 0;
                        if (loads % 5 == 0)
                            ScanProgress(all);
                        if (loads % 10 == 0)
                            Stage("已读取 " + all.Count + " 个节点，用时 " + sw.ElapsedMilliseconds + " ms。");
                        desired = px;
                        if (fastExpand && page.End() == 464 && RedrawWindow(dlg, IntPtr.Zero, IntPtr.Zero, 0x101))
                        {
                            s.Step(-7);
                            desired = px + 175;
                        }

                        continue;
                    }

                    if (bottom >= page.End() - 2 && !expanded && rows.Count >= (page.End() == 464 ? 7 : 6))
                    {
                        if (stale >= 2 && rows.Last().y + 36 >= page.End() - 2)
                        {
                            if (preview)
                                s.Save(9900);
                            Mark("END " + all.Count + " names=" + all.Select(z => z.Key).Distinct().Count() + " ms=" + sw.ElapsedMilliseconds);
                            LocateTest(s, page, all);
                            break;
                        }
                    }

                    Need(stale < 6, "scroll stalled");
                    if (stale > 0 && bottom < page.End() - 2)
                    {
                        s.Step(-3);
                        continue;
                    }

                    int steps = page.End() == 428 ? 5 : (rows.Last().y >= 418 ? 8 : 7);
                    if (page.End() == 464 && loads > 0 && all.Count <= 20 * loads + 11)
                    {
                        if (expanded)
                            GrabScroll(page);
                        int left = (loads + 1) * 20 * 36 - 215 - px;
                        int back = left <= 185 ? 0 : (steps >= 8 ? 2 : 3);
                        desired = px + Math.Min(left, 251 - 25 * back);
                        PageStep(s, page, back);
                    }
                    else
                    {
                        desired = px + 25 * steps;
                        s.Step(-steps);
                    }
                }
            }
            finally
            {
                Mark("读取 " + read + " 帧，展开 " + loads + " 次，前台属于 UU 的采样次数 " + active + "。");
            }
        }
    }

    static void Span(Surface s, Sheet p, int v)
    {
        int a = p.BarTop(), b = p.Bottom();
        Need(a >= 212 && b > a && b < 464 && ValidUUWindow(dlg, true) && p.Check(), "scroll unavailable");
        var xy = new IntPtr((((a + b) / 2 + yAdjust) << 16) | 697);
        Msg(0x201, new IntPtr(1), xy);
        Msg(0x202, IntPtr.Zero, xy);
        Msg(0x100, new IntPtr(v), new IntPtr(v == 36 ? 0x1470001 : 0x1510001));
        Msg(0x101, new IntPtr(v), new IntPtr(unchecked((int)(v == 36 ? 0xC1470001 : 0xC1510001))));
    }

    static void PageStep(Surface s, Sheet p, int back)
    {
        Msg(0x100, new IntPtr(34), new IntPtr(0x1510001));
        Msg(0x101, new IntPtr(34), new IntPtr(unchecked((int)0xC1510001)));
        if (back > 0)
            s.Step(back);
    }

    static void GrabScroll(Sheet p)
    {
        int a = p.BarTop(), b = p.Bottom();
        Need(a >= 212 && b > a && b < 464 && ValidUUWindow(dlg, true) && p.Check(), "scroll unavailable");
        var xy = new IntPtr((((a + b) / 2 + yAdjust) << 16) | 697);
        Msg(0x201, new IntPtr(1), xy);
        Msg(0x202, IntPtr.Zero, xy);
    }

    static Sample Locate(Surface s, Sheet p, List<Sample> all, Sample pick)
    {
        int target = all.IndexOf(pick), i = all.Count - (p.End() == 428 ? 6 : 7);
        var sw = Stopwatch.StartNew();
        int start = Math.Max(0, target - 2), moves = (int)Math.Round(36.0 * (i - start) / 25);
        bool fromTop = target < all.Count / 2;
        if (fromTop)
        {
            Need(ValidUUWindow(dlg, true) && p.Check(), "zone before top");
            Span(s, p, 36);
            for (int a = 0; a < 24; a++)
            {
                s.Update(2);
                var top = p.Rows();
                if (top.Count > 0 && top[0].Key == all[0].Key && p.BarTop() <= 213)
                    break;
                if (a == 23)
                    throw new InvalidOperationException("top unreadable");
            }

            moves = (int)Math.Round(36.0 * start / 25);
        }

        Need(moves >= -10 && moves < 6000, "range");
        if (moves > 0 && fromTop && moves >= 14)
        {
            int dist = start * 36;
            int jump = p.End() == 464 ? 251 : 215;
            int full = dist / jump;
            for (int iPage = 0; iPage < full; iPage++)
            {
                if (iPage % 16 == 0)
                    Safety();
                PageStep(s, p, 0);
            }

            moves = (int)Math.Round((dist - full * jump) / 25.0);
        }

        if (moves > 0)
        {
            for (int moved = 0; moved < moves;)
            {
                int step = Math.Min(470, moves - moved);
                Need(!ActiveUU() && ValidUUWindow(dlg, true) && GetAsyncKeyState(27) >= 0, "busy");
                s.Step(fromTop ? -step : step);
                moved += step;
                if (moved < moves)
                    Thread.Sleep(9);
            }
        }

        int same = 0, previous = -1;
        while (sw.ElapsedMilliseconds < 4600)
        {
            if (ActiveUU() || GetAsyncKeyState(27) < 0)
                throw new InvalidOperationException("busy");
            s.Update(2);
            Need(p.Check(), "zone changed");
            var rows = p.Rows();
            if (rows.Count < 3)
                continue;
            int j = rows.FindIndex(r => r.Key == pick.Key);
            if (j >= 0 && rows[j].ms > 0 && rows[j].zero && rows[j].name == pick.name)
            {
                if (previous == rows[j].y)
                    same++;
                else
                    same = 0;
                if (same >= 2)
                {
                    Mark("verified row " + target + " " + pick.name + " " + rows[j].ms + " ms after " + sw.ElapsedMilliseconds + " ms");
                    return rows[j];
                }

                previous = rows[j].y;
            }
            else
            {
                same = 0;
                previous = -1;
            }
        }

        throw new InvalidOperationException("target not verified");
    }
}
