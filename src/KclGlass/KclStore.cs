using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Media.Imaging;
using PCL;

namespace KclGlass
{
    /// <summary>KCL PRO 扩展功能共用配置（PCL\KCLPro\config.json）。</summary>
    internal static class KclStore
    {
        public static readonly string BaseDir = AppDomain.CurrentDomain.BaseDirectory;
        public static readonly string PclDir = Path.Combine(BaseDir, "PCL");
        public static readonly string DataDir = Path.Combine(PclDir, "KCLPro");
        private static readonly string ConfigPath = Path.Combine(DataDir, "config.json");
        private static Dictionary<string, object> _data;
        private static readonly JavaScriptSerializer Json = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };

        public static JavaScriptSerializer Serializer { get { return Json; } }

        public static void EnsureDir()
        {
            try { Directory.CreateDirectory(DataDir); } catch { }
        }

        private static void Load()
        {
            if (_data != null) return;
            _data = new Dictionary<string, object>();
            try
            {
                if (File.Exists(ConfigPath))
                {
                    var txt = File.ReadAllText(ConfigPath, Encoding.UTF8);
                    var d = Json.Deserialize<Dictionary<string, object>>(txt);
                    if (d != null) _data = d;
                }
            }
            catch { }
        }

        public static string GetString(string key, string def = "")
        {
            Load();
            object v;
            if (!_data.TryGetValue(key, out v) || v == null) return def;
            return Convert.ToString(v);
        }

        public static bool GetBool(string key, bool def = false)
        {
            Load();
            object v;
            if (!_data.TryGetValue(key, out v) || v == null) return def;
            try { return Convert.ToBoolean(v); } catch { return def; }
        }

        public static int GetInt(string key, int def = 0)
        {
            Load();
            object v;
            if (!_data.TryGetValue(key, out v) || v == null) return def;
            try { return Convert.ToInt32(v); } catch { return def; }
        }

        public static double GetDouble(string key, double def = 0)
        {
            Load();
            object v;
            if (!_data.TryGetValue(key, out v) || v == null) return def;
            try { return Convert.ToDouble(v); } catch { return def; }
        }

        public static void Set(string key, object value)
        {
            Load();
            _data[key] = value;
            Save();
        }

        public static void Remove(string key)
        {
            Load();
            if (_data.Remove(key)) Save();
        }

        public static void Save()
        {
            try
            {
                EnsureDir();
                var tmp = ConfigPath + ".tmp";
                File.WriteAllText(tmp, Json.Serialize(_data), new UTF8Encoding(false));
                if (File.Exists(ConfigPath)) File.Delete(ConfigPath);
                File.Move(tmp, ConfigPath);
            }
            catch (Exception ex) { try { Boot.Log("kclstore save: " + ex.Message); } catch { } }
        }

        public static T ReadJson<T>(string path, T fallback)
        {
            try
            {
                if (!File.Exists(path)) return fallback;
                var t = File.ReadAllText(path, Encoding.UTF8);
                var v = Json.Deserialize<T>(t);
                return v == null ? fallback : v;
            }
            catch { return fallback; }
        }

        public static void WriteJson(string path, object value)
        {
            try
            {
                var dir = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                File.WriteAllText(path, Json.Serialize(value), new UTF8Encoding(false));
            }
            catch (Exception ex) { try { Boot.Log("write json: " + ex.Message); } catch { } }
        }

        public static void Reload()
        {
            _data = null;
            Load();
            Changed();
        }

        public static void Changed() { try { Action a = ChangedHandler; if (a != null) a(); } catch { } }
        public static event Action ChangedHandler;
    }

    /// <summary>扩展界面双语助手：中文原文 + 英文翻译。</summary>
    internal static class KclL
    {
        public static bool English { get { return KclStore.GetBool("English", false); } }
        public static string T(string zh, string en) { return English ? en : zh; }
        public static void SetEnglish(bool en)
        {
            KclStore.Set("English", en);
            KclStore.Changed();
        }
    }

    /// <summary>DPAPI 本地加密，用于保存账号令牌/API Key。</summary>
    internal static class KclSecret
    {
        public static string Protect(string plain)
        {
            if (string.IsNullOrEmpty(plain)) return "";
            try
            {
                var b = Encoding.UTF8.GetBytes(plain);
                var e = ProtectedData.Protect(b, null, DataProtectionScope.CurrentUser);
                return Convert.ToBase64String(e);
            }
            catch { return "plain:" + Convert.ToBase64String(Encoding.UTF8.GetBytes(plain)); }
        }

        public static string Unprotect(string cipher)
        {
            if (string.IsNullOrEmpty(cipher)) return "";
            try
            {
                if (cipher.StartsWith("plain:", StringComparison.Ordinal))
                    return Encoding.UTF8.GetString(Convert.FromBase64String(cipher.Substring(6)));
                var b = Convert.FromBase64String(cipher);
                var d = ProtectedData.Unprotect(b, null, DataProtectionScope.CurrentUser);
                return Encoding.UTF8.GetString(d);
            }
            catch { return ""; }
        }
    }

    internal sealed class MemorySnapshot
    {
        public ulong TotalPhys, AvailPhys, UsedPhys;
        public double TotalGB { get { return TotalPhys / 1024.0 / 1024.0 / 1024.0; } }
        public double AvailGB { get { return AvailPhys / 1024.0 / 1024.0 / 1024.0; } }
        public double UsedGB { get { return UsedPhys / 1024.0 / 1024.0 / 1024.0; } }
    }

    /// <summary>实例、内存、启动、文件与 PCL 设置桥接工具。</summary>
    internal static class KclUtil
    {
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
        private class MEMORYSTATUSEX
        {
            public uint dwLength = (uint)Marshal.SizeOf(typeof(MEMORYSTATUSEX));
            public uint dwMemoryLoad;
            public ulong ullTotalPhys;
            public ulong ullAvailPhys;
            public ulong ullTotalPageFile;
            public ulong ullAvailPageFile;
            public ulong ullTotalVirtual;
            public ulong ullAvailVirtual;
            public ulong ullAvailExtendedVirtual;
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        private static extern bool GlobalMemoryStatusEx([In, Out] MEMORYSTATUSEX lpBuffer);

        public static MemorySnapshot Memory()
        {
            try
            {
                var m = new MEMORYSTATUSEX();
                if (GlobalMemoryStatusEx(m))
                {
                    return new MemorySnapshot
                    {
                        TotalPhys = m.ullTotalPhys,
                        AvailPhys = m.ullAvailPhys,
                        UsedPhys = m.ullTotalPhys > m.ullAvailPhys ? m.ullTotalPhys - m.ullAvailPhys : 0
                    };
                }
            }
            catch { }
            return new MemorySnapshot { TotalPhys = 8UL << 30, AvailPhys = 4UL << 30, UsedPhys = 4UL << 30 };
        }

        public static List<ModMinecraft.McInstance> Instances()
        {
            var result = new List<ModMinecraft.McInstance>();
            try
            {
                if (ModMinecraft.McInstanceList != null)
                {
                    foreach (var kv in ModMinecraft.McInstanceList)
                    {
                        if (kv.Value == null) continue;
                        foreach (var ins in kv.Value)
                        {
                            if (ins != null && !result.Any(x => string.Equals(x.PathVersion, ins.PathVersion, StringComparison.OrdinalIgnoreCase)))
                                result.Add(ins);
                        }
                    }
                }
            }
            catch { }
            try
            {
                var sel = ModMinecraft.McInstanceSelected;
                if (sel != null && !result.Any(x => string.Equals(x.PathVersion, sel.PathVersion, StringComparison.OrdinalIgnoreCase)))
                    result.Insert(0, sel);
            }
            catch { }
            return result.OrderByDescending(x => x.IsStar).ThenBy(x => x.Name ?? "").ToList();
        }

        public static ModMinecraft.McInstance Selected
        {
            get { try { return ModMinecraft.McInstanceSelected; } catch { return null; } }
        }

        public static void SelectInstance(ModMinecraft.McInstance ins)
        {
            if (ins == null) return;
            try
            {
                if (!ins.IsLoaded) try { ins.Load(); } catch { }
                ModMinecraft.McInstanceSelected = ins;
                try { if (ModMain.FrmLaunchLeft != null) ModMain.FrmLaunchLeft.RefreshButtonsUI(); } catch { }
            }
            catch (Exception ex) { try { Boot.Log("select instance: " + ex.Message); } catch { } }
        }

        public static double GetRamGB(ModMinecraft.McInstance inst)
        {
            try
            {
                var t = typeof(ModMinecraft).Assembly.GetType("PCL.PageInstanceSetup");
                if (t != null)
                {
                    var m = t.GetMethod("GetRam", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static, null, new[] { typeof(ModMinecraft.McInstance) }, null);
                    if (m != null) return Convert.ToDouble(m.Invoke(null, new object[] { inst }));
                }
            }
            catch { }
            var mem = Memory();
            double v = Math.Min(mem.AvailGB, Math.Max(1.0, Math.Round(mem.AvailGB * 0.6 * 2) / 2));
            return Math.Round(v, 1);
        }

        public static string Picon(string path)
        {
            try { return File.Exists(path) ? path : null; } catch { return null; }
        }

        public static void OpenUrl(string url)
        {
            try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); } catch { }
        }

        public static void OpenPath(string path)
        {
            try
            {
                if (string.IsNullOrEmpty(path)) return;
                if (File.Exists(path)) Process.Start("explorer.exe", "/select,\"" + path + "\"");
                else Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
            }
            catch { }
        }

        public static string FmtBytes(long bytes)
        {
            if (bytes <= 0) return "0 B";
            string[] u = { "B", "KB", "MB", "GB", "TB" };
            double v = bytes; int i = 0;
            while (v >= 1024 && i < u.Length - 1) { v /= 1024; i++; }
            return v.ToString(i == 0 ? "0" : "0.0") + " " + u[i];
        }

        public static DateTime DirTime(string path)
        {
            try { return Directory.Exists(path) ? Directory.GetLastWriteTime(path) : DateTime.MinValue; } catch { return DateTime.MinValue; }
        }

        public static long DirSize(string path)
        {
            try
            {
                long total = 0;
                foreach (var f in Directory.EnumerateFiles(path, "*", SearchOption.AllDirectories))
                {
                    try { total += new FileInfo(f).Length; } catch { }
                }
                return total;
            }
            catch { return 0; }
        }

        public static void ApplyAutoChineseLanguage(ModMinecraft.McInstance inst)
        {
            if (!KclStore.GetBool("GameLangAutoChinese", true) || inst == null) return;
            try
            {
                var opt = System.IO.Path.Combine(inst.PathIndie, "options.txt");
                if (!File.Exists(opt)) return;
                var lines = File.ReadAllLines(opt, Encoding.UTF8).ToList();
                int idx = lines.FindIndex(x => x != null && x.StartsWith("lang:", StringComparison.Ordinal));
                if (idx >= 0)
                {
                    if (lines[idx] == "lang:zh_cn") return;
                    lines[idx] = "lang:zh_cn";
                }
                else lines.Add("lang:zh_cn");
                File.WriteAllLines(opt, lines.ToArray(), new UTF8Encoding(false));
            }
            catch { }
        }

        /// <summary>直接按指定存档启动（Minecraft 1.20+ Quick Play）。</summary>
        public static void QuickPlaySave(ModMinecraft.McInstance inst, string saveFolderName)
        {
            try
            {
                if (inst == null) return;
                SelectInstance(inst);
                ApplyAutoChineseLanguage(inst);
                try { SaveSnapshots.AutoBeforeLaunchAsync(); } catch { }
                try { BackupCenter.AutoBeforeLaunchAsync(inst); } catch { }
                try { LaunchTimeline.BeginLaunch(inst, "继续存档"); } catch { }
                var opt = new ModLaunch.McLaunchOptions();
                opt.Instance = inst;
                if (!string.IsNullOrWhiteSpace(saveFolderName))
                {
                    opt.ExtraGameArgs.Add("--quickPlaySingleplayer");
                    opt.ExtraGameArgs.Add(saveFolderName);
                }
                ModLaunch.McLaunchStart(opt);
            }
            catch (Exception ex)
            {
                try { ModMain.Hint("启动失败：" + ex.Message, ModMain.HintType.Red, true); } catch { }
            }
        }

        /// <summary>直接按指定服务器地址快速进服（Minecraft 1.20+ Quick Play）。</summary>
        public static void QuickPlayServer(ModMinecraft.McInstance inst, string serverAddress)
        {
            try
            {
                if (inst == null) return;
                SelectInstance(inst);
                ApplyAutoChineseLanguage(inst);
                try { SaveSnapshots.AutoBeforeLaunchAsync(); } catch { }
                try { BackupCenter.AutoBeforeLaunchAsync(inst); } catch { }
                try { LaunchTimeline.BeginLaunch(inst, "服务器 " + (serverAddress ?? "")); } catch { }
                var opt = new ModLaunch.McLaunchOptions();
                opt.Instance = inst;
                if (!string.IsNullOrWhiteSpace(serverAddress))
                {
                    opt.ExtraGameArgs.Add("--quickPlayMultiplayer");
                    opt.ExtraGameArgs.Add(serverAddress.Trim());
                }
                ModLaunch.McLaunchStart(opt);
            }
            catch (Exception ex)
            {
                try { ModMain.Hint("启动失败：" + ex.Message, ModMain.HintType.Red, true); } catch { }
            }
        }

        public static void LaunchInstance(ModMinecraft.McInstance inst, bool autoJoinServer = true)
        {
            try
            {
                if (inst == null) return;
                SelectInstance(inst);
                ApplyAutoChineseLanguage(inst);
                try { SaveSnapshots.AutoBeforeLaunchAsync(); } catch { }
                try { BackupCenter.AutoBeforeLaunchAsync(inst); } catch { }
                try { LaunchTimeline.BeginLaunch(inst, "启动版本"); } catch { }
                var opt = new ModLaunch.McLaunchOptions();
                opt.Instance = inst;
                if (autoJoinServer)
                {
                    try
                    {
                        var server = Settings.Get<string>("VersionServerEnter", inst);
                        if (!string.IsNullOrWhiteSpace(server))
                        {
                            opt.ExtraGameArgs.Add("--quickPlayMultiplayer");
                            opt.ExtraGameArgs.Add(server.Trim());
                        }
                    }
                    catch { }
                }
                ModLaunch.McLaunchStart(opt);
            }
            catch (Exception ex)
            {
                try { ModMain.Hint("启动失败：" + ex.Message, ModMain.HintType.Red, true); } catch { }
            }
        }

        public static BitmapSource LoadImageSafe(string path)
        {
            try
            {
                if (string.IsNullOrEmpty(path) || !File.Exists(path)) return null;
                var bi = new BitmapImage();
                bi.BeginInit();
                bi.CacheOption = BitmapCacheOption.OnLoad;
                bi.UriSource = new Uri(path, UriKind.Absolute);
                bi.EndInit();
                bi.Freeze();
                return bi;
            }
            catch { return null; }
        }

        public static string CleanError(Exception ex)
        {
            if (ex == null) return "";
            var s = ex.Message ?? "";
            if (s.Length > 260) s = s.Substring(0, 260) + "…";
            return s;
        }
    }
}