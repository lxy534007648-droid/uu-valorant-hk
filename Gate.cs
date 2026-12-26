using System;
using System.Diagnostics;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using System.Linq;
using Json = System.Collections.Generic.Dictionary<string, object>;

partial class UUControl
{
    // Read-only UU queries can overlap a read-only scan. Only a confirmed idle
    // result for this instance may authorize the selection and button request.
    sealed class CheckResult
    {
        public Json data;
        public int pid;
        public long returned;
    }

    static Task<CheckResult> check;
    static bool ConfirmedIdle(int expectedPid, CheckResult r, long ms)
    {
        return expectedPid > 0 && r != null && r.pid == expectedPid && r.data != null && ms >= r.returned && ms - r.returned < 1600 && Idle(r.data);
    }

    static CheckResult ReadStatus(int id, bool first)
    {
        var local = new HK.LocalUU();
        string last = "未取得 UU 状态。";
        bool ready = !first;
        var limit = Stopwatch.StartNew();
        for (int n = 0; n < 3 && limit.ElapsedMilliseconds < 17500; n++)
        {
            if (Instance("uu") != id)
                throw new InvalidOperationException("UU 进程发生变化，本轮停止。");
            try
            {
                if (!ready)
                {
                    var t = Stopwatch.StartNew();
                    var state = local.Probe("doctor", id, 8500);
                    string status = HK.Data.Str(state, "status");
                    Mark("本机连接检查 " + status + "，耗时 " + t.ElapsedMilliseconds + " ms。");
                    if (status != "ready")
                    {
                        last = "UU 尚未就绪 " + status;
                        Thread.Sleep(350);
                        continue;
                    }

                    ready = true;
                }

                var sw = Stopwatch.StartNew();
                var data = local.Probe("status --all", id, 8500);
                long at = elapsed.ElapsedMilliseconds;
                Mark("UU 状态查询耗时 " + sw.ElapsedMilliseconds + " ms，空闲=" + Idle(data) + "。");
                return new CheckResult
                {
                    data = data,
                    pid = id,
                    returned = at
                };
            }
            catch (HK.Abort e)
            {
                last = e.Message;
            }
            catch (HK.Refused e)
            {
                last = e.Message;
            }

            Mark("本机只读查询暂未完成。" + last);
            Thread.Sleep(180);
        }

        throw new InvalidOperationException("无法确认 UU 是否空闲，已保留当前线路。" + last);
    }

    static CheckResult AwaitStatus()
    {
        while (!check.IsCompleted)
        {
            NoGame();
            Wait(85);
        }

        return check.GetAwaiter().GetResult();
    }

    static void CheckWhenReady()
    {
        if (!preview && check != null && check.IsCompleted)
        {
            var r = check.GetAwaiter().GetResult();
            Need(r.pid == client && Idle(r.data), "已有加速任务或状态不明确，未切换线路。");
        }
    }

    static void CanStart()
    {
        NoGame();
        Report(2, "正在核对最优节点", "确认 UU 当前空闲，再提交加速请求", view.badge);
        var r = AwaitStatus();
        Need(Idle(r.data), "UU 已有加速任务，未切换线路。");
        if (!ConfirmedIdle(client, r, elapsed.ElapsedMilliseconds))
            r = ReadStatus(client, false);
        Need(Instance("uu") == client && ConfirmedIdle(client, r, elapsed.ElapsedMilliseconds), "未确认当前 UU 空闲，保留原有连接。");
        NoGame();
    }

    static bool UnsafeTarget(bool fromUU, bool isMain, bool isPanel, bool openedHere)
    {
        return fromUU && !isMain && !(isPanel && openedHere);
    }

    static bool ActiveUU()
    {
        var f = GetForegroundWindow();
        if (!UnsafeTarget(f != IntPtr.Zero && PID(f) == client, f == main, f == dlg, ownPanel))
            return false;
        // The client can briefly activate a separate splash/tooltip while loading.
        for (int i = 0; i < 18; i++)
        {
            Thread.Sleep(30);
            f = GetForegroundWindow();
            if (!UnsafeTarget(f != IntPtr.Zero && PID(f) == client, f == main, f == dlg, ownPanel))
                return false;
        }

        var name = new System.Text.StringBuilder(120);
        GetClassName(f, name, 120);
        Mark("UU 出现额外窗口，类别 " + name.ToString());
        return true;
    }

    static bool Released()
    {
        for (int i = 0; i < 22 && GetAsyncKeyState(1) < 0; i++)
            Thread.Sleep(24);
        return GetAsyncKeyState(1) >= 0;
    }
}
