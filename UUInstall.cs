using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography.X509Certificates;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace HK
{
    // The vendor launcher owns update/rollback decisions. Never start the first
    // or highest numbered uu.exe found on disk.
    internal static class Install
    {
        internal enum Role { Launcher, Client, Cli }
        const string LauncherName = "uu_launcher.exe";
        const string Key = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\NeteaseGacc";
        const string Publisher = "NetEase (Hangzhou) Network Co., Ltd";
        static readonly StringComparison IgnoreCase = StringComparison.OrdinalIgnoreCase;

        internal static string LocalPath(string path)
        {
            if (String.IsNullOrWhiteSpace(path) || !Regex.IsMatch(path, @"\A[A-Za-z]:\\") ||
                path.IndexOfAny(new[] { '"', '/', '*', '?', '%', '\0' }) >= 0 ||
                path.IndexOf(':', 2) >= 0 || Regex.IsMatch(path, @"[ .](\\|\z)"))
                return null;
            try
            {
                return Path.GetFullPath(path).TrimEnd('\\');
            }
            catch (ArgumentException) { return null; }
            catch (IOException) { return null; }
            catch (NotSupportedException) { return null; }
        }

        internal static string RootFromIcon(string value)
        {
            if (String.IsNullOrWhiteSpace(value)) return null;
            string path = LocalPath(Regex.Replace(value.Trim(), @",\s*-?\d+\z", "").Trim().Trim('"'));
            return path != null && LauncherName.Equals(Path.GetFileName(path), IgnoreCase)
                ? Path.GetDirectoryName(path) : null;
        }

        static string Registered(RegistryView view)
        {
            try
            {
                using (var machine = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, view))
                using (var key = machine.OpenSubKey(Key))
                {
                    if (key == null) return null;
                    var opt = RegistryValueOptions.DoNotExpandEnvironmentNames;
                    return RootFromIcon(key.GetValue("DisplayIcon", null, opt) as string)
                        ?? LocalPath(key.GetValue("InstallLocation", null, opt) as string);
                }
            }
            catch (UnauthorizedAccessException) { return null; }
            catch (System.Security.SecurityException) { return null; }
        }

        internal static string Root()
        {
            foreach (string root in new[] {
                Registered(RegistryView.Registry32), Registered(RegistryView.Registry64),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), @"Netease\UU"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), @"Netease\UU") })
            {
                if (LocalPath(root) != null && File.Exists(Path.Combine(root, LauncherName)))
                    return root;
            }
            throw new InvalidOperationException("找不到网易 UU 启动器，请检查安装位置。");
        }

        internal static string Launcher(string root) { return Path.Combine(root, LauncherName); }

        internal static bool ClientPath(string root, string file)
        {
            string path = LocalPath(file), folder = LocalPath(root);
            if (path == null || folder == null || !path.StartsWith(folder + "\\", IgnoreCase)) return false;
            return Regex.IsMatch(path.Substring(folder.Length + 1),
                @"\A(?:[0-9]+(?:\.[0-9]+){0,3}\\)?uu\.exe\z", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        }

        internal static bool Identity(Role role, string signer, string product, string original)
        {
            if (!Publisher.Equals(signer, IgnoreCase)) return false;
            if (role == Role.Cli)
                return "UU CLI".Equals(product, IgnoreCase) && "uu_cli.exe".Equals(original, IgnoreCase);
            return product == "UU加速器" &&
                (role == Role.Launcher ? "launcher.exe" : "uu.exe").Equals(original, IgnoreCase);
        }

        // Keep the verified file open without write/delete sharing through Process.Start.
        internal static FileStream Open(string file, Role role)
        {
            string label = role == Role.Cli ? "UU 命令行" : role == Role.Client ? "UU 客户端" : "UU 启动器";
            if (LocalPath(file) == null) throw new InvalidOperationException(label + "路径无效。");
            for (string p = file; p != null; p = Path.GetDirectoryName(p))
                if ((File.GetAttributes(p) & FileAttributes.ReparsePoint) != 0)
                    throw new InvalidOperationException(label + "路径包含重定向，已停止。");
            var stream = File.Open(file, FileMode.Open, FileAccess.Read, FileShare.Read);
            try
            {
                var signer = Signer(stream);
                if (signer == null)
                    throw new InvalidOperationException(label + "签名验证失败，请检查更新是否完成。");
                var info = FileVersionInfo.GetVersionInfo(file);
                if (!Identity(role, signer, info.ProductName, info.OriginalFilename))
                    throw new InvalidOperationException(label + "发布者或组件身份不匹配，已停止。");
                return stream;
            }
            catch { stream.Dispose(); throw; }
        }

        [StructLayout(LayoutKind.Sequential)]
        struct FileInfoNative
        {
            public uint size;
            public IntPtr name, handle, subject;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct TrustData
        {
            public uint size;
            public IntPtr policy, sip;
            public uint ui, revocation, choice;
            public IntPtr file;
            public uint action;
            public IntPtr state, url;
            public uint flags, context;
            public IntPtr settings;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct ProviderCertHeader
        {
            public uint size;
            public IntPtr cert;
        }

        [DllImport("wintrust.dll", ExactSpelling = true)]
        static extern int WinVerifyTrust(IntPtr hwnd, ref Guid action, ref TrustData data);
        [DllImport("wintrust.dll", ExactSpelling = true)]
        static extern IntPtr WTHelperProvDataFromStateData(IntPtr state);
        [DllImport("wintrust.dll", ExactSpelling = true)]
        static extern IntPtr WTHelperGetProvSignerFromChain(IntPtr provider, uint index, bool counter, uint counterIndex);
        [DllImport("wintrust.dll", ExactSpelling = true)]
        static extern IntPtr WTHelperGetProvCertFromChain(IntPtr signer, uint index);

        // Read the leaf of the chain that Authenticode actually verified.
        static string Signer(FileStream stream)
        {
            Guid policy = new Guid("00AAC56B-CD44-11D0-8CC2-00C04FC295EE");
            var info = new FileInfoNative { size = (uint)Marshal.SizeOf(typeof(FileInfoNative)),
                handle = stream.SafeFileHandle.DangerousGetHandle() };
            var data = new TrustData { size = (uint)Marshal.SizeOf(typeof(TrustData)),
                ui = 2, choice = 1, action = 1, flags = 0x1000 | 0x2000 }; // no UI, cache only, disable MD2/MD4
            var hwnd = new IntPtr(-1);
            try
            {
                info.name = Marshal.StringToCoTaskMemUni(stream.Name);
                data.file = Marshal.AllocHGlobal((int)info.size);
                Marshal.StructureToPtr(info, data.file, false);
                if (WinVerifyTrust(hwnd, ref policy, ref data) != 0 || data.state == IntPtr.Zero) return null;
                var provider = WTHelperProvDataFromStateData(data.state);
                if (provider == IntPtr.Zero) return null;
                var signer = WTHelperGetProvSignerFromChain(provider, 0, false, 0);
                if (signer == IntPtr.Zero) return null;
                var first = WTHelperGetProvCertFromChain(signer, 0);
                if (first == IntPtr.Zero) return null;
                var leaf = (ProviderCertHeader)Marshal.PtrToStructure(first, typeof(ProviderCertHeader));
                if (leaf.cert == IntPtr.Zero) return null;
                using (var cert = new X509Certificate2(leaf.cert))
                    return cert.GetNameInfo(X509NameType.SimpleName, false);
            }
            finally
            {
                if (data.state != IntPtr.Zero)
                {
                    data.action = 2;
                    WinVerifyTrust(hwnd, ref policy, ref data);
                }
                Marshal.FreeHGlobal(data.file);
                Marshal.FreeCoTaskMem(info.name);
                GC.KeepAlive(stream);
            }
        }
    }
}
