using System;
using System.IO;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Globalization;
using System.Web.Script.Serialization;
using System.Security.Cryptography;
using System.Reflection;
using Json = System.Collections.Generic.Dictionary<string, object>;

namespace HK
{
    internal class Abort : Exception
    {
        public Abort(string why) : base(why)
        {
        }
    }

    internal class Refused : Exception
    {
        public readonly string Reason;
        public Refused(string code) : base("UU 未接受此操作，返回 " + code)
        {
            Reason = code;
        }
    }

    internal static class Data
    {
        public const string Game = "5e8bec9a04c2154fb7e29c23", Zone = "5ed09bea04c215be51d27a04", Server = "5ed09bea04c215be51d27a06";
        public const string HKArgs = " --id " + Game + " --zone " + Zone + " --server " + Server;
        public static readonly JavaScriptSerializer JS = new JavaScriptSerializer();
        public static object Field(Json o, params string[] fields)
        {
            object v;
            foreach (string f in fields)
                if (o != null && o.TryGetValue(f, out v) && v != null)
                    return v;
            return null;
        }

        public static string Str(Json o, params string[] fields)
        {
            return Convert.ToString(Field(o, fields), CultureInfo.InvariantCulture).Trim();
        }

        public static bool IsArray(object v)
        {
            return v is IList;
        }

        public static IEnumerable<Json> Items(Json o, params string[] f)
        {
            var items = Field(o, f) as IList;
            if (items != null)
                foreach (var it in items)
                    if (it is Json)
                        yield return (Json)it;
        }

        public static double Metric(Json o, bool loss)
        {
            string val = loss ? Str(o, "packetLoss", "packet_loss", "loss") : Str(o, "ping", "delay", "latency");
            if (loss && val.EndsWith("%"))
                val = val.Substring(0, val.Length - 1).Trim();
            if (!loss && val.EndsWith("ms", StringComparison.OrdinalIgnoreCase))
                val = val.Substring(0, val.Length - 2).Trim();
            double n;
            if (!Double.TryParse(val, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out n))
                return -1;
            return loss ? (n >= 0 && n <= 100 ? n : -1) : (n > 0 && n < 10000 ? n : -1);
        }

        public static bool GoodId(string id)
        {
            return id != null && Regex.IsMatch(id, @"\A[0-9a-fA-F]{24}\z");
        }

        public static bool IsHongKong(string name)
        {
            return !String.IsNullOrWhiteSpace(name) && name.StartsWith("香港", StringComparison.Ordinal) && name.Length <= 64 && !name.Any(Char.IsControl);
        }

        public static Json Parse(string txt)
        {
            var result = JS.Deserialize<Json>(txt.TrimStart('\uFEFF'));
            if (!Boolean.TrueString.Equals(Str(result, "success"), StringComparison.OrdinalIgnoreCase))
            {
                string reason = Str(Field(result, "error") as Json, "code");
                throw new Refused(Regex.IsMatch(reason, @"^[A-Z_0-9]{1,48}$") ? reason : "UNKNOWN");
            }

            var d = Field(result, "data") as Json;
            if (d == null)
                throw new Abort("UU 没有返回数据，本次停止。");
            return d;
        }
    }

    internal interface IClient
    {
        long Elapsed { get; }

        bool Playing { get; }

        bool Running { get; }

        Json Call(string command);
        void Wait(int milliseconds);
    }

    internal sealed class LocalUU : IClient
    {
        const string Hash = "58A62076F5226A0DE7D394C99D7A2FDC55A2EF92AAFC826EE2CDF3F08AADE509";
        readonly Stopwatch clock = Stopwatch.StartNew();
        string exe;
        public long Elapsed
        {
            get
            {
                return clock.ElapsedMilliseconds;
            }
        }

        public void Wait(int milliseconds)
        {
            Thread.Sleep(milliseconds);
        }

        static bool Live(string name)
        {
            Process[] p = Process.GetProcessesByName(name);
            foreach (var item in p)
                item.Dispose();
            return p.Length > 0;
        }

        public bool Playing
        {
            get
            {
                return Live("VALORANT-Win64-Shipping") || Live("VALORANT");
            }
        }

        public bool Running
        {
            get
            {
                return Live("uu");
            }
        }

        static string Locate()
        {
            var paths = new[]
            {
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), @"Netease\UU\netease-uu-booster\bin\uu-cli.exe"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), @".codex\skills\netease-uu-booster\bin\uu-cli.exe")
            };
            foreach (var f in paths)
            {
                if (!File.Exists(f))
                    continue;
                using (var sha = SHA256.Create())
                using (var stream = File.OpenRead(f))
                {
                    if (BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "") == Hash)
                        return f;
                }
            }

            throw new Abort("未找到已确认的网易命令行版本，请检查 UU 的 AI 连接组件。");
        }

        internal static ProcessStartInfo Options(string path, string args)
        {
            return new ProcessStartInfo
            {
                FileName = path,
                Arguments = "--json " + args,
                UseShellExecute = false,
                CreateNoWindow = true,
                WindowStyle = ProcessWindowStyle.Hidden,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8,
                WorkingDirectory = Path.GetDirectoryName(path),
                ErrorDialog = false
            };
        }

        public Json Call(string command)
        {
            return Probe(command, 0, 4000);
        }

        static bool Exited(int pid)
        {
            try
            {
                using (var app = Process.GetProcessById(pid))
                {
                    return app.HasExited;
                }
            }
            catch (ArgumentException)
            {
                return true;
            }
            catch (InvalidOperationException)
            {
                return true;
            }
        }

        public Json Probe(string command, int pid, int timeout)
        {
            if (exe == null)
                exe = Locate();
            if (!Running)
                throw new Abort("UU 客户端进程已退出。");
            if (command != "doctor" && command != "status --all")
                throw new Abort("禁止其他命令");
            using (var p = new Process())
            {
                p.StartInfo = Options(exe, command);
                if (!p.Start())
                    throw new Abort("无法调用网易 UU 命令行。");
                var output = p.StandardOutput.ReadToEndAsync();
                var err = p.StandardError.ReadToEndAsync();
                var watch = Stopwatch.StartNew();
                while (!p.WaitForExit(160))
                {
                    bool gone = pid > 0 && Exited(pid);
                    if (!gone && watch.ElapsedMilliseconds < timeout)
                        continue;
                    // Only this invocation of the read-only helper belongs to the selector.
                    try
                    {
                        p.Kill();
                        p.WaitForExit(350);
                    }
                    catch
                    {
                    }

                    throw new Abort(gone ? "查询期间 UU 已退出。" : "UU 本机查询 " + command + " 超时。");
                }

                if (!Task.WaitAll(new Task[] { output, err }, 900) || String.IsNullOrWhiteSpace(output.Result))
                    throw new Abort("命令行结果未知，未重复请求。");
                return Data.Parse(output.Result);
            }
        }
    }
}
