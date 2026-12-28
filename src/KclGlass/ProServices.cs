using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Win32;
using PCL;
using Path = System.IO.Path;

namespace KclGlass
{
    // ====================================================================== 游戏时长统计 & 启动次数

    /// <summary>
    /// 记录游戏启动次数、总时长、每日时长与每实例时长。
    /// 启动信号来自 LaunchPopup（覆盖 PCL 原生启动与 KCL 快捷启动），
    /// 通过监控带窗口的 java/javaw 进程计算真实游玩时长。
    /// </summary>
    internal static class PlayStats
    {
        private static DispatcherTimer _timer;
        private static bool _inited;
        private static bool _counting;
        private static DateTime _sessionStartUtc;
        private static DateTime _lastSeenUtc;
        private static string _sessionInstance = "";
        private static bool _armed;
        private static DateTime _armedAtUtc;
        private static string _armedInstance = "";

        private static readonly object _gate = new object();

        public static void Init()
        {
            if (_inited) return;
            _inited = true;
            try
            {
                // 上次运行期间若记录着未结束的会话，而现在已经没有游戏窗口，则按最后一次心跳结算
                string startRaw = KclStore.GetString("StatsSessionStartUtc", "");
                string tickRaw = KclStore.GetString("StatsSessionTickUtc", "");
                DateTime st, tk;
                if (!string.IsNullOrEmpty(startRaw) && DateTime.TryParse(startRaw, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out st))
                {
                    if (DateTime.TryParse(tickRaw, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out tk) && tk > st)
                    {
                        if (FindGamePid() == 0)
                        {
                            AddSession(st, tk, KclStore.GetString("StatsSessionInstance", ""));
                        }
                        else
                        {
                            _counting = true;
                            _sessionStartUtc = st;
                            _lastSeenUtc = DateTime.UtcNow;
                            _sessionInstance = KclStore.GetString("StatsSessionInstance", "");
                        }
                    }
                    else if (FindGamePid() == 0)
                    {
                        KclStore.Remove("StatsSessionStartUtc"); KclStore.Remove("StatsSessionTickUtc");
                    }
                }
            }
            catch { }

            _timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(10) };
            _timer.Tick += (s, e) => Tick();
            _timer.Start();
            Tick();
        }

        public static void NotifyLaunchStarted()
        {
            _armed = true;
            _armedAtUtc = DateTime.UtcNow;
            string name = "";
            try { var sel = KclUtil.Selected; if (sel != null) name = sel.Name ?? ""; } catch { }
            _armedInstance = name;
        }

        private static void Tick()
        {
            try
            {
                int pid = FindGamePid();
                if (!_counting)
                {
                    if (pid != 0)
                    {
                        // 只有用户刚刚发起启动，或游戏窗口已经明显是 Minecraft 时才计入
                        _counting = true;
                        _sessionStartUtc = DateTime.UtcNow;
                        _lastSeenUtc = _sessionStartUtc;
                        _sessionInstance = string.IsNullOrEmpty(_armedInstance) ? SelectedName() : _armedInstance;
                        _armed = false;
                        IncrementLaunch(_sessionInstance);
                        KclStore.Set("StatsSessionStartUtc", _sessionStartUtc.ToString("o", CultureInfo.InvariantCulture));
                        KclStore.Set("StatsSessionTickUtc", _lastSeenUtc.ToString("o", CultureInfo.InvariantCulture));
                        KclStore.Set("StatsSessionInstance", _sessionInstance);
                    }
                    return;
                }
                if (pid == 0)
                {
                    AddSession(_sessionStartUtc, _lastSeenUtc > _sessionStartUtc ? _lastSeenUtc : DateTime.UtcNow, _sessionInstance);
                    _counting = false;
                    KclStore.Remove("StatsSessionStartUtc"); KclStore.Remove("StatsSessionTickUtc"); KclStore.Remove("StatsSessionInstance");
                    return;
                }
                _lastSeenUtc = DateTime.UtcNow;
                KclStore.Set("StatsSessionTickUtc", _lastSeenUtc.ToString("o", CultureInfo.InvariantCulture));
            }
            catch { }
        }

        private static string SelectedName()
        {
            try { var sel = KclUtil.Selected; return sel != null ? (sel.Name ?? "") : ""; } catch { return ""; }
        }

        private static int FindGamePid()
        {
            try
            {
                Process[] procs = Process.GetProcesses();
                foreach (Process p in procs)
                {
                    try
                    {
                        string n = p.ProcessName;
                        if (!n.Equals("javaw", StringComparison.OrdinalIgnoreCase) && !n.Equals("java", StringComparison.OrdinalIgnoreCase)) continue;
                        if (p.MainWindowHandle == IntPtr.Zero) continue;
                        string title = p.MainWindowTitle ?? "";
                        if (title.IndexOf("Minecraft", StringComparison.OrdinalIgnoreCase) >= 0) return p.Id;
                        if (_armed)
                        {
                            DateTime st;
                            try { st = p.StartTime.ToUniversalTime(); } catch { st = DateTime.UtcNow; }
                            if (st >= _armedAtUtc.AddSeconds(-20)) return p.Id;
                        }
                    }
                    catch { }
                    finally { try { p.Dispose(); } catch { } }
                }
            }
            catch { }
            return 0;
        }

        private static void IncrementLaunch(string instance)
        {
            try
            {
                KclStore.Set("StatsLaunches", KclStore.GetInt("StatsLaunches", 0) + 1);
                var daily = LoadDict("StatsDailyLaunches");
                string k = DateTime.Now.ToString("yyyy-MM-dd");
                double c; daily.TryGetValue(k, out c); daily[k] = c + 1; SaveDict("StatsDailyLaunches", daily);
                var per = LoadDict("StatsInstanceLaunches");
                string name = string.IsNullOrEmpty(instance) ? "未命名实例" : instance;
                double pc; per.TryGetValue(name, out pc); per[name] = pc + 1; SaveDict("StatsInstanceLaunches", per);
                KclStore.Set("StatsLastLaunchUtc", DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture));
            }
            catch { }
        }

        private static void AddSession(DateTime startUtc, DateTime endUtc, string instance)
        {
            try
            {
                double sec = (endUtc - startUtc).TotalSeconds;
                if (sec < 5) return;
                if (sec > 24 * 3600) sec = 24 * 3600;
                KclStore.Set("StatsTotalSeconds", KclStore.GetDouble("StatsTotalSeconds", 0) + sec);
                var daily = LoadDict("StatsDailySeconds");
                string k = startUtc.ToLocalTime().ToString("yyyy-MM-dd");
                double cur; daily.TryGetValue(k, out cur); daily[k] = cur + sec; SaveDict("StatsDailySeconds", daily);
                var per = LoadDict("StatsInstanceSeconds");
                string name = string.IsNullOrEmpty(instance) ? "未命名实例" : instance;
                double pc; per.TryGetValue(name, out pc); per[name] = pc + sec; SaveDict("StatsInstanceSeconds", per);
            }
            catch { }
        }

        private static Dictionary<string, double> LoadDict(string key)
        {
            try
            {
                string raw = KclStore.GetString(key, "{}");
                var d = KclStore.Serializer.Deserialize<Dictionary<string, double>>(raw);
                return d ?? new Dictionary<string, double>();
            }
            catch { return new Dictionary<string, double>(); }
        }

        private static void SaveDict(string key, Dictionary<string, double> d)
        {
            try { KclStore.Set(key, KclStore.Serializer.Serialize(d)); } catch { }
        }

        public static int TotalLaunches { get { return KclStore.GetInt("StatsLaunches", 0); } }
        public static double TotalSeconds { get { return KclStore.GetDouble("StatsTotalSeconds", 0); } }
        public static bool IsGameRunning { get { return _counting; } }
        public static string ActiveInstance { get { return _sessionInstance ?? ""; } }
        public static double ActiveSeconds
        {
            get { try { return _counting ? Math.Max(0, (DateTime.UtcNow - _sessionStartUtc).TotalSeconds) : 0; } catch { return 0; } }
        }
        public static double SessionSecondsToday { get { return ActiveSeconds; } }

        public static double GetInstanceSeconds(string name)
        {
            double v; LoadDict("StatsInstanceSeconds").TryGetValue(name ?? "", out v); return v;
        }

        public static double GetInstanceLaunches(string name)
        {
            double v; LoadDict("StatsInstanceLaunches").TryGetValue(name ?? "", out v); return v;
        }

        public static List<KeyValuePair<DateTime, double>> Last7Days()
        {
            var list = new List<KeyValuePair<DateTime, double>>();
            var daily = LoadDict("StatsDailySeconds");
            for (int i = 6; i >= 0; i--)
            {
                DateTime day = DateTime.Today.AddDays(-i);
                double v; daily.TryGetValue(day.ToString("yyyy-MM-dd"), out v);
                if (i == 0 && _counting && ActiveSeconds > 0) v += ActiveSeconds;
                list.Add(new KeyValuePair<DateTime, double>(day, v));
            }
            return list;
        }

        public static List<KeyValuePair<string, double>> InstanceRanking()
        {
            var d = LoadDict("StatsInstanceSeconds");
            foreach (var kv in d.ToList()) if (kv.Value <= 0) d.Remove(kv.Key);
            return d.OrderByDescending(k => k.Value).Take(8).ToList();
        }

        public static string FormatDuration(double seconds)
        {
            if (seconds < 60) return seconds <= 0 ? "0 分钟" : "不到 1 分钟";
            long totalMin = (long)(seconds / 60.0);
            if (totalMin < 60) return totalMin + " 分钟";
            long h = totalMin / 60, m = totalMin % 60;
            if (h >= 24) { long d = h / 24; h = h % 24; return d + " 天 " + h + " 小时"; }
            return h + " 小时 " + m + " 分";
        }
    }

    // ====================================================================== 存档自动快照

    internal static class SaveSnapshots
    {
        public class SnapInfo
        {
            public string ZipPath;
            public string WorldName;
            public string WorldPath;
            public string InstanceName;
            public DateTime CreatedUtc;
            public long Size;
        }

        private static readonly object _gate = new object();
        private static DateTime _lastAutoAt = DateTime.MinValue;
        private static string _lastAutoWorld = "";

        public static string SnapDir { get { return Path.Combine(KclStore.DataDir, "snapshots"); } }

        public static void AutoBeforeLaunchAsync()
        {
            if (!KclStore.GetBool("AutoSnapshot", true)) return;
            try { Task.Run((Action)AutoBeforeLaunch); } catch { }
        }

        public static void AutoBeforeLaunch()
        {
            try
            {
                lock (_gate)
                {
                    if ((DateTime.UtcNow - _lastAutoAt).TotalSeconds < 8) return;
                    var worlds = WorldData.RecentWorlds(1);
                    if (worlds == null || worlds.Count == 0) return;
                    var w = worlds[0];
                    if (string.IsNullOrEmpty(w.Path) || !Directory.Exists(w.Path)) return;
                    // 同一个存档两分钟内不重复拍，避免快速重启刷出一堆相同快照
                    if (string.Equals(_lastAutoWorld, w.Path, StringComparison.OrdinalIgnoreCase)
                        && (DateTime.UtcNow - _lastAutoAt).TotalSeconds < 120) return;
                    _lastAutoAt = DateTime.UtcNow;
                    _lastAutoWorld = w.Path;
                }
                var worlds2 = WorldData.RecentWorlds(1);
                if (worlds2.Count == 0) return;
                var w2 = worlds2[0];
                CreateSnapshot(w2.Path, w2.Instance != null ? w2.Instance.Name : "", w2.Name ?? "world");
                Prune(Math.Max(1, KclStore.GetInt("SnapshotKeep", 5)));
            }
            catch (Exception ex) { try { Boot.Log("auto snapshot: " + ex.Message); } catch { } }
        }

        public static SnapInfo CreateSnapshot(string worldPath, string instanceName, string worldName)
        {
            try
            {
                if (string.IsNullOrEmpty(worldPath) || !Directory.Exists(worldPath)) return null;
                Directory.CreateDirectory(SnapDir);
                string safe = SafeName(string.IsNullOrWhiteSpace(worldName) ? Path.GetFileName(worldPath) : worldName);
                string stamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");
                string zip = Path.Combine(SnapDir, stamp + "_" + safe + ".zip");
                int n = 1;
                while (File.Exists(zip)) { n++; zip = Path.Combine(SnapDir, stamp + "_" + n + "_" + safe + ".zip"); }
                string tmp = zip + ".tmp";
                using (var fs = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None))
                using (var za = new ZipArchive(fs, ZipArchiveMode.Create))
                {
                    foreach (string f in Directory.EnumerateFiles(worldPath, "*", SearchOption.AllDirectories))
                    {
                        string rel = f.Substring(worldPath.TrimEnd('\\', '/').Length).TrimStart('\\', '/');
                        if (rel.Equals("session.lock", StringComparison.OrdinalIgnoreCase)) continue;
                        try
                        {
                            za.CreateEntryFromFile(f, rel.Replace('\\', '/'), CompressionLevel.Fastest);
                        }
                        catch { }
                    }
                }
                if (File.Exists(zip)) File.Delete(zip);
                File.Move(tmp, zip);
                var info = new SnapInfo
                {
                    ZipPath = zip, WorldName = string.IsNullOrWhiteSpace(worldName) ? safe : worldName,
                    WorldPath = worldPath, InstanceName = instanceName ?? "", CreatedUtc = DateTime.UtcNow,
                    Size = new FileInfo(zip).Length
                };
                try { KclStore.WriteJson(zip + ".json", info); } catch { }
                return info;
            }
            catch (Exception ex) { try { Boot.Log("snapshot: " + ex.Message); } catch { } return null; }
        }

        public static List<SnapInfo> List()
        {
            var res = new List<SnapInfo>();
            try
            {
                if (!Directory.Exists(SnapDir)) return res;
                foreach (string z in Directory.GetFiles(SnapDir, "*.zip"))
                {
                    SnapInfo i = null;
                    try { i = KclStore.ReadJson<SnapInfo>(z + ".json", null); } catch { }
                    if (i == null)
                    {
                        i = new SnapInfo { ZipPath = z, WorldName = "存档快照", WorldPath = "", InstanceName = "", CreatedUtc = File.GetLastWriteTimeUtc(z), Size = new FileInfo(z).Length };
                    }
                    i.ZipPath = z;
                    if (i.Size <= 0) { try { i.Size = new FileInfo(z).Length; } catch { } }
                    res.Add(i);
                }
            }
            catch { }
            return res.OrderByDescending(x => x.CreatedUtc).ToList();
        }

        public static void Prune(int keep)
        {
            try
            {
                var list = List();
                for (int i = keep; i < list.Count; i++) Delete(list[i]);
            }
            catch { }
        }

        public static void Delete(SnapInfo s)
        {
            try { if (s == null) return; if (File.Exists(s.ZipPath)) File.Delete(s.ZipPath); if (File.Exists(s.ZipPath + ".json")) File.Delete(s.ZipPath + ".json"); } catch { }
        }

        /// <summary>非破坏恢复：解压到同 saves 目录下的「世界名_restored_时间」新文件夹，不动原存档。</summary>
        public static string RestoreCopy(SnapInfo s)
        {
            try
            {
                if (s == null || !File.Exists(s.ZipPath)) return null;
                string savesDir = "";
                try { if (!string.IsNullOrEmpty(s.WorldPath) && Directory.Exists(Path.GetDirectoryName(s.WorldPath))) savesDir = Path.GetDirectoryName(s.WorldPath); } catch { }
                if (string.IsNullOrEmpty(savesDir))
                {
                    var sel = KclUtil.Selected;
                    if (sel != null) savesDir = Path.Combine(sel.PathIndie ?? KclStore.BaseDir, "saves");
                }
                if (string.IsNullOrEmpty(savesDir)) savesDir = Path.Combine(KclStore.BaseDir, "saves");
                Directory.CreateDirectory(savesDir);
                string name = SafeName(string.IsNullOrWhiteSpace(s.WorldName) ? "world" : s.WorldName) + "_restored_" + DateTime.Now.ToString("yyyyMMdd_HHmmss");
                string dst = Path.Combine(savesDir, name);
                Directory.CreateDirectory(dst);
                string baseFull = Path.GetFullPath(dst).TrimEnd('\\') + "\\";
                using (var za = ZipFile.OpenRead(s.ZipPath))
                {
                    foreach (var e in za.Entries)
                    {
                        if (string.IsNullOrEmpty(e.Name)) continue;
                        string full = Path.GetFullPath(Path.Combine(dst, e.FullName.Replace('/', '\\')));
                        if (!full.StartsWith(baseFull, StringComparison.OrdinalIgnoreCase)) continue;
                        Directory.CreateDirectory(Path.GetDirectoryName(full));
                        e.ExtractToFile(full, true);
                    }
                }
                return dst;
            }
            catch (Exception ex) { try { Boot.Log("restore snapshot: " + ex.Message); } catch { } return null; }
        }

        private static string SafeName(string name)
        {
            foreach (char c in Path.GetInvalidFileNameChars()) name = name.Replace(c, '_');
            name = name.Trim().Trim('.');
            if (name.Length > 32) name = name.Substring(0, 32);
            return string.IsNullOrEmpty(name) ? "world" : name;
        }
    }

    // ====================================================================== Mod 一键体检

    internal static class ModHealth
    {
        public class ModFileInfo
        {
            public string FullPath;
            public string FileName;
            public string ModId = "";
            public string Name = "";
            public string Version = "";
            public bool Enabled;
            public DateTime LastWrite;
            public List<string> Depends = new List<string>();
        }

        public class Issue
        {
            public string Level = "warn"; // bad / warn / info / good
            public string Title = "";
            public string Detail = "";
        }

        public class DuplicateGroup
        {
            public string Id = "";
            public List<ModFileInfo> Files = new List<ModFileInfo>();
        }

        public class Report
        {
            public string InstanceName = "";
            public string ModsDir = "";
            public int Total, Enabled, Disabled;
            public string Summary = "";
            public List<Issue> Issues = new List<Issue>();
            public List<DuplicateGroup> Duplicates = new List<DuplicateGroup>();
            public List<ModFileInfo> Mods = new List<ModFileInfo>();
            public bool HasBad { get { return Issues.Any(i => i.Level == "bad"); } }
        }

        private static readonly HashSet<string> SystemDeps = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "minecraft", "fabricloader", "fabric", "fabricloader", "java", "forge", "neoforge", "quilt_loader", "quiltloader", "quilt_base"
        };

        public static string ModsDir(ModMinecraft.McInstance inst)
        {
            if (inst == null) return null;
            try
            {
                string a = Path.Combine(inst.PathIndie ?? "", "mods");
                if (!string.IsNullOrEmpty(inst.PathIndie) && Directory.Exists(a)) return a;
                string b = Path.Combine(inst.PathVersion ?? "", "mods");
                if (!string.IsNullOrEmpty(inst.PathVersion) && Directory.Exists(b)) return b;
                if (!string.IsNullOrEmpty(inst.PathIndie)) return a;
            }
            catch { }
            return null;
        }

        public static Report Scan(ModMinecraft.McInstance inst)
        {
            var r = new Report();
            if (inst == null) { r.Summary = "未选中版本"; return r; }
            r.InstanceName = inst.Name ?? "";
            r.ModsDir = ModsDir(inst);
            if (string.IsNullOrEmpty(r.ModsDir) || !Directory.Exists(r.ModsDir))
            {
                r.Issues.Add(new Issue { Level = "info", Title = "未找到 mods 目录", Detail = "这个实例可能是原版，或还没有安装任何 Mod。" });
                r.Summary = "未找到 mods 目录";
                return r;
            }
            var enabled = new List<ModFileInfo>();
            var disabled = new List<ModFileInfo>();
            try
            {
                foreach (string f in Directory.GetFiles(r.ModsDir))
                {
                    string fn = Path.GetFileName(f);
                    bool isJar = fn.EndsWith(".jar", StringComparison.OrdinalIgnoreCase);
                    bool isDisabled = fn.EndsWith(".jar.disabled", StringComparison.OrdinalIgnoreCase);
                    if (!isJar && !isDisabled) continue;
                    var info = new ModFileInfo { FullPath = f, FileName = fn, Enabled = isJar };
                    try { info.LastWrite = File.GetLastWriteTimeUtc(f); } catch { }
                    if (isJar) enabled.Add(info); else disabled.Add(info);
                }
            }
            catch { }

            r.Enabled = enabled.Count; r.Disabled = disabled.Count; r.Total = enabled.Count + disabled.Count;
            var provided = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var info in enabled)
            {
                try
                {
                    using (var fs = new FileStream(info.FullPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                        ReadModArchive(fs, info, provided, true);
                }
                catch { }
                if (string.IsNullOrEmpty(info.ModId)) info.ModId = FallbackId(info.FileName);
                if (string.IsNullOrEmpty(info.Name)) info.Name = Path.GetFileNameWithoutExtension(info.FileName);
                if (string.IsNullOrEmpty(info.ModId)) info.ModId = info.Name;
                provided.Add(info.ModId);
                r.Mods.Add(info);
            }

            // 重复 Mod（同 modId）
            var byId = new Dictionary<string, List<ModFileInfo>>(StringComparer.OrdinalIgnoreCase);
            foreach (var m in enabled)
            {
                var key = string.IsNullOrEmpty(m.ModId) ? FallbackBase(m.FileName) : m.ModId;
                List<ModFileInfo> g;
                if (!byId.TryGetValue(key, out g)) { g = new List<ModFileInfo>(); byId[key] = g; }
                g.Add(m);
            }
            foreach (var kv in byId.Where(k => k.Value.Count > 1).OrderBy(k => k.Key))
            {
                r.Duplicates.Add(new DuplicateGroup { Id = kv.Key, Files = kv.Value });
                var files = string.Join("  /  ", kv.Value.Select(x => x.FileName + (string.IsNullOrEmpty(x.Version) ? "" : " (" + x.Version + ")")));
                r.Issues.Add(new Issue
                {
                    Level = "bad",
                    Title = "重复 Mod：" + kv.Key + " ×" + kv.Value.Count,
                    Detail = files
                });
            }

            // 缺失依赖
            var missing = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
            foreach (var m in enabled)
            {
                foreach (string dep in m.Depends)
                {
                    if (string.IsNullOrWhiteSpace(dep)) continue;
                    if (SystemDeps.Contains(dep) || provided.Contains(dep)) continue;
                    List<string> needers;
                    if (!missing.TryGetValue(dep, out needers)) { needers = new List<string>(); missing[dep] = needers; }
                    string nm = string.IsNullOrEmpty(m.Name) ? m.FileName : m.Name;
                    if (!needers.Contains(nm)) needers.Add(nm);
                }
            }
            foreach (var kv in missing.OrderBy(k => k.Key))
            {
                r.Issues.Add(new Issue
                {
                    Level = "warn",
                    Title = "可能缺少前置：" + kv.Key,
                    Detail = "需要它的 Mod：" + string.Join("、", kv.Value.Take(6)) + (kv.Value.Count > 6 ? " 等" : "")
                });
            }

            // 已知冲突组合
            string allIds = string.Join(" ", enabled.Select(x => (x.ModId ?? "") + " " + (x.FileName ?? "")).ToArray()).ToLowerInvariant();
            Func<string, bool> has = key => allIds.Contains(key);
            if (has("optifine") && has("sodium")) r.Issues.Add(new Issue { Level = "bad", Title = "已知冲突：OptiFine + Sodium", Detail = "两者渲染管线冲突，请只保留一种方案。" });
            if (has("optifine") && has("iris")) r.Issues.Add(new Issue { Level = "bad", Title = "已知冲突：OptiFine + Iris", Detail = "Iris 依赖 Sodium，不能与 OptiFine 共存。" });
            if (has("optifabric") && has("sodium")) r.Issues.Add(new Issue { Level = "bad", Title = "已知冲突：OptiFabric + Sodium", Detail = "OptiFabric 与 Sodium 不兼容。" });
            if (has("optifine") && has("embeddium")) r.Issues.Add(new Issue { Level = "bad", Title = "已知冲突：OptiFine + Embeddium", Detail = "二选一。" });
            if (has("optifine") && has("rubidium")) r.Issues.Add(new Issue { Level = "bad", Title = "已知冲突：OptiFine + Rubidium", Detail = "二选一。" });

            if (r.Disabled > 0)
                r.Issues.Add(new Issue { Level = "info", Title = "已禁用 / 备份 Mod：" + r.Disabled + " 个", Detail = "以 .disabled 结尾的文件不会加载；如需要可以在 mods 目录中改回 .jar。" });

            int bad = r.Issues.Count(i => i.Level == "bad");
            int warn = r.Issues.Count(i => i.Level == "warn");
            r.Summary = bad == 0 && warn == 0
                ? "体检通过：没有发现重复 Mod、缺失前置或已知冲突。"
                : "发现 " + bad + " 个需处理问题、" + warn + " 个需确认问题。";
            if (bad == 0 && warn == 0) r.Issues.Insert(0, new Issue { Level = "good", Title = "状态良好", Detail = "共启用 " + r.Enabled + " 个 Mod" + (r.Disabled > 0 ? "，" + r.Disabled + " 个已禁用" : "") + "。" });
            return r;
        }

        /// <summary>一键修复：每个重复组只保留最新写入的那个，其余改名为 .disabled。返回禁用的文件数。</summary>
        public static int FixDuplicates(ModMinecraft.McInstance inst)
        {
            var r = Scan(inst);
            int moved = 0;
            foreach (var g in r.Duplicates)
            {
                var ordered = g.Files.OrderByDescending(f => f.LastWrite).ToList();
                for (int i = 1; i < ordered.Count; i++)
                {
                    try
                    {
                        string dst = ordered[i].FullPath + ".disabled";
                        if (File.Exists(dst)) dst = ordered[i].FullPath + "." + DateTime.Now.ToString("HHmmss") + ".disabled";
                        File.Move(ordered[i].FullPath, dst);
                        moved++;
                    }
                    catch { }
                }
            }
            return moved;
        }

        public static string BuildTextReport(Report r)
        {
            var sb = new StringBuilder();
            sb.AppendLine("KCL PRO · Mod 一键体检报告");
            sb.AppendLine("实例：" + r.InstanceName);
            sb.AppendLine("目录：" + r.ModsDir);
            sb.AppendLine("总数：" + r.Total + "，启用：" + r.Enabled + "，禁用：" + r.Disabled);
            sb.AppendLine(r.Summary);
            sb.AppendLine();
            foreach (var i in r.Issues)
            {
                sb.AppendLine("[" + i.Level.ToUpperInvariant() + "] " + i.Title);
                sb.AppendLine("  " + i.Detail);
            }
            if (r.Mods.Count > 0)
            {
                sb.AppendLine();
                sb.AppendLine("启用 Mod 列表：");
                foreach (var m in r.Mods.OrderBy(x => x.Name ?? x.FileName))
                    sb.AppendLine("  - " + (string.IsNullOrEmpty(m.Name) ? m.FileName : m.Name) + " | " + m.ModId + " | " + m.Version + " | " + m.FileName);
            }
            return sb.ToString();
        }

        private static string ReadEntryText(ZipArchive za, ZipArchiveEntry e)
        {
            try
            {
                using (var s = e.Open())
                using (var sr = new StreamReader(s, Encoding.UTF8, true))
                    return sr.ReadToEnd();
            }
            catch { return ""; }
        }

        private static void ReadModArchive(Stream stream, ModFileInfo info, HashSet<string> provided, bool top)
        {
            ZipArchive za = null;
            try
            {
                za = new ZipArchive(stream, ZipArchiveMode.Read, true);
                ZipArchiveEntry fabric = null, quilt = null, forge = null, mcmod = null;
                ZipArchiveEntry nestedEntry;
                var nested = new List<ZipArchiveEntry>();
                foreach (var e in za.Entries)
                {
                    string n = (e.FullName ?? "").Replace('\\', '/');
                    if (e.Length <= 0) continue;
                    if (n.Equals("fabric.mod.json", StringComparison.OrdinalIgnoreCase)) fabric = e;
                    else if (n.Equals("quilt.mod.json", StringComparison.OrdinalIgnoreCase)) quilt = e;
                    else if (n.Equals("META-INF/mods.toml", StringComparison.OrdinalIgnoreCase)) forge = e;
                    else if (n.Equals("mcmod.info", StringComparison.OrdinalIgnoreCase)) mcmod = e;
                    else if (e.Length > 0 && e.Length <= 30 * 1024 * 1024 && n.EndsWith(".jar", StringComparison.OrdinalIgnoreCase)
                        && (n.StartsWith("META-INF/jars/", StringComparison.OrdinalIgnoreCase) || n.StartsWith("META-INF/jarjar/", StringComparison.OrdinalIgnoreCase)))
                        nested.Add(e);
                }

                if (fabric != null)
                {
                    try
                    {
                        var d = KclStore.Serializer.Deserialize<Dictionary<string, object>>(ReadEntryText(za, fabric));
                        if (d != null)
                        {
                            string id = Str(d, "id"), name = Str(d, "name"), ver = Str(d, "version");
                            if (top)
                            {
                                if (!string.IsNullOrEmpty(id)) info.ModId = id;
                                if (!string.IsNullOrEmpty(name)) info.Name = name;
                                if (!string.IsNullOrEmpty(ver)) info.Version = ver;
                            }
                            if (!string.IsNullOrEmpty(id)) provided.Add(id);
                            object depObj;
                            if (d.TryGetValue("depends", out depObj) && top)
                            {
                                var dd = depObj as Dictionary<string, object>;
                                if (dd != null) foreach (var k in dd.Keys) if (!info.Depends.Contains(k, StringComparer.OrdinalIgnoreCase)) info.Depends.Add(k);
                            }
                            object provObj;
                            if (d.TryGetValue("provides", out provObj) && provObj is System.Collections.IEnumerable)
                            {
                                foreach (object o in (System.Collections.IEnumerable)provObj) { string s = Convert.ToString(o); if (!string.IsNullOrEmpty(s)) provided.Add(s); }
                            }
                        }
                    }
                    catch { }
                }
                else if (quilt != null)
                {
                    try
                    {
                        var d = KclStore.Serializer.Deserialize<Dictionary<string, object>>(ReadEntryText(za, quilt));
                        object ql;
                        if (d != null && d.TryGetValue("quilt_loader", out ql))
                        {
                            var q = ql as Dictionary<string, object>;
                            if (q != null)
                            {
                                string id = Str(q, "id"), ver = Str(q, "version");
                                if (top) { if (!string.IsNullOrEmpty(id)) info.ModId = id; if (!string.IsNullOrEmpty(ver)) info.Version = ver; }
                                if (!string.IsNullOrEmpty(id)) provided.Add(id);
                                object meta; if (q.TryGetValue("metadata", out meta)) { var md = meta as Dictionary<string, object>; if (md != null && top) { string nm = Str(md, "name"); if (!string.IsNullOrEmpty(nm)) info.Name = nm; } }
                                object depObj;
                                if (q.TryGetValue("depends", out depObj) && top)
                                {
                                    var arr = depObj as System.Collections.IEnumerable;
                                    if (arr != null)
                                    {
                                        foreach (object o in arr)
                                        {
                                            if (o is string) { string s = (string)o; if (!info.Depends.Contains(s, StringComparer.OrdinalIgnoreCase)) info.Depends.Add(s); }
                                            else if (o is Dictionary<string, object>) foreach (var k in ((Dictionary<string, object>)o).Keys) if (!info.Depends.Contains(k, StringComparer.OrdinalIgnoreCase)) info.Depends.Add(k);
                                        }
                                    }
                                }
                            }
                        }
                    }
                    catch { }
                }
                else if (forge != null)
                {
                    try
                    {
                        string txt = ReadEntryText(za, forge);
                        var mId = Regex.Match(txt, "modId\\s*=\\s*\"([^\"]+)\"");
                        if (mId.Success) { if (top) info.ModId = mId.Groups[1].Value; provided.Add(mId.Groups[1].Value); }
                        var mName = Regex.Match(txt, "displayName\\s*=\\s*\"([^\"]+)\"");
                        if (mName.Success) { string nm = mName.Groups[1].Value; if (top && (nm.StartsWith("${") || nm.Contains("mod_id"))) nm = mId.Success ? mId.Groups[1].Value : nm; if (top) info.Name = nm; }
                        var mVer = Regex.Match(txt, "version\\s*=\\s*\"([^\"]+)\"");
                        if (top && mVer.Success) info.Version = mVer.Groups[1].Value;
                    }
                    catch { }
                }
                else if (mcmod != null && top)
                {
                    try
                    {
                        string txt = ReadEntryText(za, mcmod);
                        var arr = KclStore.Serializer.DeserializeObject(txt) as System.Collections.IEnumerable;
                        if (arr != null)
                        {
                            foreach (object o in arr)
                            {
                                var d = o as Dictionary<string, object>; if (d == null) continue;
                                string id = Str(d, "modid"), nm = Str(d, "name"), ver = Str(d, "version");
                                if (!string.IsNullOrEmpty(id)) { info.ModId = id; provided.Add(id); }
                                if (!string.IsNullOrEmpty(nm)) info.Name = nm;
                                if (!string.IsNullOrEmpty(ver)) info.Version = ver;
                                break;
                            }
                        }
                    }
                    catch { }
                }

                // 嵌套 jar 里的模块（Fabric Jar-in-Jar）也算已提供，避免误报缺失前置
                foreach (var ne in nested.Take(24))
                {
                    try
                    {
                        using (var ns = ne.Open())
                        using (var ms = new MemoryStream())
                        {
                            ns.CopyTo(ms);
                            ms.Position = 0;
                            ReadModArchive(ms, new ModFileInfo { FileName = ne.Name }, provided, false);
                        }
                    }
                    catch { }
                }
            }
            catch { }
            finally { try { if (za != null) za.Dispose(); } catch { } }
        }

        private static string Str(Dictionary<string, object> d, string key)
        {
            object v; if (d != null && d.TryGetValue(key, out v) && v != null) return Convert.ToString(v); return "";
        }

        private static string FallbackId(string fileName)
        {
            string s = Regex.Replace(fileName, "\\.jar.*$", "", RegexOptions.IgnoreCase);
            s = Regex.Replace(s, "^\\[[^\\]]*\\]\\s*", "");
            s = s.ToLowerInvariant();
            return s;
        }

        private static string FallbackBase(string fileName)
        {
            string s = Regex.Replace(fileName, "[-_+ ]v?\\d+(\\.\\d+)*.*$", "", RegexOptions.IgnoreCase).Trim();
            return s.Length == 0 ? fileName : s.ToLowerInvariant();
        }
    }

    // ====================================================================== 崩溃日志分析

    internal static class CrashAnalyzer
    {
        public class Clue { public string Text = ""; }

        public class Result
        {
            public string FilePath = "";
            public DateTime Time = DateTime.MinValue;
            public string Level = "ok"; // ok / warn / bad
            public string Title = "";
            public string Summary = "";
            public List<string> Clues = new List<string>();
            public List<string> Advices = new List<string>();
        }

        public static Result Analyze(ModMinecraft.McInstance inst)
        {
            var res = new Result();
            try
            {
                var candidates = new List<string>();
                SafeAdd(() => { var p = inst != null ? Path.Combine(inst.PathIndie ?? "", "crash-reports") : ""; if (p.Length > 0 && Directory.Exists(p)) candidates.AddRange(Directory.GetFiles(p, "crash-*.txt")); });
                SafeAdd(() => { var p = inst != null ? Path.Combine(inst.PathVersion ?? "", "crash-reports") : ""; if (p.Length > 0 && Directory.Exists(p)) candidates.AddRange(Directory.GetFiles(p, "crash-*.txt")); });
                SafeAdd(() => { var p = Path.Combine(KclStore.BaseDir, "crash-reports"); if (Directory.Exists(p)) candidates.AddRange(Directory.GetFiles(p, "crash-*.txt")); });
                SafeAdd(() => { var p = inst != null ? Path.Combine(inst.PathIndie ?? "", "logs", "latest.log") : ""; if (p.Length > 0 && File.Exists(p)) candidates.Add(p); });
                SafeAdd(() => { var p = inst != null ? Path.Combine(inst.PathVersion ?? "", "logs", "latest.log") : ""; if (p.Length > 0 && File.Exists(p)) candidates.Add(p); });
                SafeAdd(() => { var p = Path.Combine(KclStore.BaseDir, "logs", "latest.log"); if (File.Exists(p)) candidates.Add(p); });

                string best = null; DateTime bestTime = DateTime.MinValue;
                foreach (string f in candidates.Distinct(StringComparer.OrdinalIgnoreCase))
                {
                    try
                    {
                        DateTime t = File.GetLastWriteTime(f);
                        bool isCrash = Path.GetFileName(f).StartsWith("crash-", StringComparison.OrdinalIgnoreCase);
                        // 崩溃报告比 latest.log 更有诊断价值：时间相同或相近时优先
                        if (best == null || (isCrash && (t - bestTime).TotalMinutes > -30) || (!Path.GetFileName(best).StartsWith("crash-") && t > bestTime))
                        { best = f; bestTime = t; }
                    }
                    catch { }
                }
                if (best == null)
                {
                    res.Level = "good"; res.Title = "未找到崩溃日志";
                    res.Summary = "当前实例还没有 crash-reports 或 logs/latest.log。启动一次游戏后再来检查即可。";
                    return res;
                }
                res.FilePath = best; res.Time = bestTime;
                string text = Tail(best, 400 * 1024);
                Evaluate(text, res);
                res.Clues = ExtractClues(text);
                return res;
            }
            catch (Exception ex)
            {
                res.Level = "warn"; res.Title = "分析失败"; res.Summary = ex.Message; return res;
            }
        }

        private static void SafeAdd(Action a) { try { a(); } catch { } }

        private static string Tail(string path, int maxBytes)
        {
            try
            {
                using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                {
                    if (fs.Length > maxBytes) fs.Seek(-maxBytes, SeekOrigin.End);
                    using (var sr = new StreamReader(fs, Encoding.UTF8, true))
                        return sr.ReadToEnd();
                }
            }
            catch { return ""; }
        }

        private static void Evaluate(string text, Result r)
        {
            string t = text ?? "";
            if (Regex.IsMatch(t, "java\\.lang\\.OutOfMemoryError|OutOfMemoryError|Java heap space|GC overhead limit exceeded", RegexOptions.IgnoreCase))
            {
                r.Level = "bad"; r.Title = "内存不足（OutOfMemoryError）";
                r.Summary = "游戏给 Java 分配的堆内存不够，常见于大型整合包、光影或高视距。建议在「启动与内存」把该实例内存调高 2–4 GB，并关闭后台占内存的程序。";
                r.Advices = new List<string> { "打开「启动与内存」提高该实例的内存分配", "关闭浏览器、视频等占内存的后台程序", "降低视距/光影后再试" };
                return;
            }
            if (Regex.IsMatch(t, "UnsupportedClassVersionError|class file version|requires Java|Java [0-9]+ is required|IncompatibleClassChangeError.*java", RegexOptions.IgnoreCase))
            {
                r.Level = "bad"; r.Title = "Java 版本不匹配";
                r.Summary = "游戏或某个 Mod 需要的 Java 版本与当前启动使用的 Java 不一致。例如 MC 1.21 需要 Java 21，旧版 1.16 多为 Java 8。";
                r.Advices = new List<string> { "打开「Java 管理」安装/选择正确的 Java", "在「迁移与隔离」为该实例单独指定 Java 版本范围", "确认不是多个 Java 混用" };
                return;
            }
            if (Regex.IsMatch(t, "ModResolutionException|Incompatible mods|Mod file .* needs|requires .* of mod|Missing or unsupported|Could not find required mod|Incompatible mod set|fabricloader.*requires", RegexOptions.IgnoreCase))
            {
                r.Level = "bad"; r.Title = "Mod 依赖或版本冲突";
                r.Summary = "游戏加载时发现 Mod 依赖不满足或版本不兼容（可能缺少前置、装了重复版本，或 Mod 不支持当前游戏版本）。";
                r.Advices = new List<string> { "运行「Mod 一键体检」并修复重复 Mod", "补齐缺失前置，删除与游戏版本不匹配的 Mod", "一次只改一个 Mod 做二分排查" };
                return;
            }
            if (Regex.IsMatch(t, "MixinTransformerError|Mixin apply failed|InvalidInjectionException|Mixin .* failed|Critical injection failure", RegexOptions.IgnoreCase))
            {
                r.Level = "bad"; r.Title = "Mixin 注入失败";
                r.Summary = "通常是 Mod 与游戏版本/加载器版本不匹配，或两个 Mod 修改了同一个类导致冲突。";
                r.Advices = new List<string> { "核对报错中的 Mod 是否支持当前 MC 版本", "运行 Mod 体检检查重复项", "更新 Fabric/Forge/NeoForge 与相关前置" };
                return;
            }
            if (Regex.IsMatch(t, "GLFW|OpenGL|WGL|Pixel format|Failed to create.*window|LWJGL.*Failed|Couldn't set GL|GLFWError", RegexOptions.IgnoreCase))
            {
                r.Level = "bad"; r.Title = "显卡驱动 / OpenGL 问题";
                r.Summary = "创建游戏窗口或初始化 OpenGL 失败，常见原因是显卡驱动异常、缺少 OpenGL 支持，或独显/核显切换问题。";
                r.Advices = new List<string> { "更新显卡驱动，确认使用独立显卡运行 Java", "关闭导致冲突的光影/渲染类 Mod 再试", "可在实验功能里切换界面渲染模式排查" };
                return;
            }
            if (Regex.IsMatch(t, "NoSuchMethodError|NoClassDefFoundError|AbstractMethodError|VerifyError|NoSuchFieldError", RegexOptions.IgnoreCase))
            {
                r.Level = "warn"; r.Title = "Mod / 库 API 版本不兼容";
                r.Summary = "游戏加载到了不匹配的类或方法，通常是 Mod 版本与 Minecraft 版本、Fabric API 或前置库版本不一致。";
                r.Advices = new List<string> { "检查报错类名对应的 Mod 并更新到正确版本", "确认 Fabric API / Forge 版本与游戏一致", "运行 Mod 体检查看重复项" };
                return;
            }
            if (Regex.IsMatch(t, "JsonSyntaxException|Gson|MalformedJsonException|Failed to parse|Configuration parse error|Couldn't parse", RegexOptions.IgnoreCase))
            {
                r.Level = "warn"; r.Title = "配置或资源文件解析失败";
                r.Summary = "某个 Mod 配置文件或资源包 JSON 损坏/格式错误，通常是手动编辑配置或下载中断造成。";
                r.Advices = new List<string> { "查看崩溃日志里提到的配置文件名并删除/重置它", "检查最近改过的 config、options 或资源包" };
                return;
            }
            if (Regex.IsMatch(t, "\\bFATAL\\b|\\bERROR\\b|Exception|Caused by:", RegexOptions.IgnoreCase))
            {
                r.Level = "warn"; r.Title = "日志中发现异常，但未命中已知模式";
                r.Summary = "检测到错误或异常堆栈，但无法直接归类。可查看下方线索行，通常第一条 Caused by 就是根因。";
                r.Advices = new List<string> { "查看下方异常线索定位 Mod/类名", "把日志发给 AI 工坊继续分析", "关闭最近新装的 Mod 再试" };
                return;
            }
            r.Level = "good"; r.Title = "最近日志看起来正常";
            r.Summary = "未发现常见错误特征（内存不足、Java 版本、Mod 冲突、Mixin、OpenGL 等）。如果游戏仍异常，请确认查看的是本次运行生成的 latest.log。";
            r.Advices = new List<string> { "如果刚刚崩溃过，请重新启动一次后点「重新分析」", "确认实例选择正确" };
        }

        private static List<string> ExtractClues(string text)
        {
            var list = new List<string>();
            try
            {
                foreach (string raw in (text ?? "").Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    string line = raw.Trim();
                    if (line.Length < 6) continue;
                    if (Regex.IsMatch(line, "Caused by:|Exception|Error:|FATAL|\\bERROR\\b|Mixin|Failed to|Unsupported|Incompatible", RegexOptions.IgnoreCase))
                    {
                        if (line.Length > 190) line = line.Substring(0, 190) + "…";
                        if (!list.Contains(line))
                        {
                            list.Add(line);
                            if (list.Count >= 10) break;
                        }
                    }
                }
            }
            catch { }
            return list;
        }
    }

    // ====================================================================== 截图相册

    internal static class ScreenshotGallery
    {
        public class Shot
        {
            public string Path = "";
            public string Name = "";
            public DateTime Time;
            public string Source = "";
            public string Instance = "";
        }

        public static List<string> AllDirs()
        {
            var dirs = new List<string>();
            Action<string> add = p => { try { if (!string.IsNullOrEmpty(p) && Directory.Exists(p) && !dirs.Any(d => string.Equals(d, p, StringComparison.OrdinalIgnoreCase))) dirs.Add(p); } catch { } };
            add(Path.Combine(KclStore.BaseDir, "screenshots"));
            add(Path.Combine(KclStore.BaseDir, ".minecraft", "screenshots"));
            try
            {
                foreach (var inst in KclUtil.Instances())
                {
                    add(Path.Combine(inst.PathIndie ?? "", "screenshots"));
                    add(Path.Combine(inst.PathVersion ?? "", "screenshots"));
                }
            }
            catch { }
            return dirs;
        }

        public static List<Shot> Scan(bool onlyCurrent)
        {
            var shots = new List<Shot>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var dirs = new List<string>();
            if (onlyCurrent)
            {
                try
                {
                    var sel = KclUtil.Selected;
                    if (sel != null)
                    {
                        string a = Path.Combine(sel.PathIndie ?? "", "screenshots");
                        string b = Path.Combine(sel.PathVersion ?? "", "screenshots");
                        if (Directory.Exists(a)) dirs.Add(a);
                        if (Directory.Exists(b) && !string.Equals(a, b, StringComparison.OrdinalIgnoreCase)) dirs.Add(b);
                    }
                }
                catch { }
            }
            else dirs = AllDirs();

            foreach (string d in dirs)
            {
                try
                {
                    string inst = "";
                    try
                    {
                        foreach (var ins in KclUtil.Instances())
                        {
                            if (string.Equals(Path.GetFullPath(ins.PathIndie ?? ""), Path.GetFullPath(d), StringComparison.OrdinalIgnoreCase)
                                || string.Equals(Path.GetFullPath(ins.PathVersion ?? ""), Path.GetFullPath(Path.GetDirectoryName(d) ?? ""), StringComparison.OrdinalIgnoreCase))
                            { inst = ins.Name ?? ""; break; }
                        }
                    }
                    catch { }
                    foreach (string f in Directory.GetFiles(d))
                    {
                        string ext = Path.GetExtension(f).ToLowerInvariant();
                        if (ext != ".png" && ext != ".jpg" && ext != ".jpeg") continue;
                        if (!seen.Add(f)) continue;
                        var s = new Shot { Path = f, Name = Path.GetFileName(f), Time = File.GetLastWriteTime(f), Source = d, Instance = inst };
                        shots.Add(s);
                    }
                }
                catch { }
            }
            return shots.OrderByDescending(s => s.Time).ToList();
        }

        public static int ArchiveCopies(List<Shot> shots)
        {
            int copied = 0;
            try
            {
                string root = Path.Combine(KclStore.DataDir, "screenshots_archive");
                foreach (var s in shots)
                {
                    try
                    {
                        string month = s.Time.ToString("yyyy-MM");
                        string dstDir = Path.Combine(root, month);
                        Directory.CreateDirectory(dstDir);
                        string dst = Path.Combine(dstDir, s.Name);
                        if (File.Exists(dst)) continue;
                        File.Copy(s.Path, dst, false);
                        copied++;
                    }
                    catch { }
                }
            }
            catch { }
            return copied;
        }
    }

    // ====================================================================== 配置迁移包

    internal static class MigrationPack
    {
        public static string DefaultPath()
        {
            string desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
            return Path.Combine(desktop, "KCLPro_一键迁移包_" + DateTime.Now.ToString("yyyyMMdd_HHmm") + ".zip");
        }

        public static string ExportInteractive()
        {
            var dlg = new SaveFileDialog
            {
                Title = "导出 KCL PRO 一键迁移包",
                Filter = "KCL PRO 迁移包 (*.zip)|*.zip",
                FileName = Path.GetFileName(DefaultPath())
            };
            if (dlg.ShowDialog() != true) return null;
            string path = ExportTo(dlg.FileName);
            if (path != null) KclHub.ShowToast("迁移包已导出：" + Path.GetFileName(path));
            else KclHub.ShowToast("导出迁移包失败", true);
            return path;
        }

        public static string ExportTo(string zipPath)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(zipPath)) zipPath = DefaultPath();
                string dir = Path.GetDirectoryName(zipPath);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                if (File.Exists(zipPath)) File.Delete(zipPath);
                using (var fs = new FileStream(zipPath, FileMode.Create, FileAccess.Write, FileShare.None))
                using (var za = new ZipArchive(fs, ZipArchiveMode.Create))
                {
                    // 1) KCL 配置
                    string cfg = Path.Combine(KclStore.DataDir, "config.json");
                    if (File.Exists(cfg)) AddFile(za, cfg, "PCL/KCLPro/config.json");
                    string pro = Path.Combine(KclStore.PclDir, "KCLPro.json");
                    if (File.Exists(pro)) AddFile(za, pro, "PCL/KCLPro.json");

                    // 2) PCL\Pictures 里的壁纸图片（跳过超大文件）
                    string pics = Path.Combine(KclStore.PclDir, "Pictures");
                    if (Directory.Exists(pics))
                    {
                        foreach (string f in Directory.GetFiles(pics))
                        {
                            try
                            {
                                string ext = Path.GetExtension(f).ToLowerInvariant();
                                if (ext != ".png" && ext != ".jpg" && ext != ".jpeg" && ext != ".bmp") continue;
                                if (new FileInfo(f).Length > 30L * 1024 * 1024) continue;
                                AddFile(za, f, "PCL/Pictures/" + Path.GetFileName(f));
                            }
                            catch { }
                        }
                    }

                    // 3) 每实例启动配置
                    var prefs = new List<Dictionary<string, object>>();
                    try
                    {
                        foreach (var inst in KclUtil.Instances())
                        {
                            var d = new Dictionary<string, object>();
                            d["name"] = inst.Name ?? "";
                            d["path"] = inst.PathVersion ?? "";
                            GetInt(d, "VersionRamType", inst); GetInt(d, "VersionRamCustom", inst);
                            GetBool(d, "VersionArgumentIndieV2", inst); GetInt(d, "VersionRamOptimize", inst);
                            GetInt(d, "VersionArgumentJavaV2", inst); GetStr(d, "VersionArgumentJavaRange", inst);
                            GetStr(d, "VersionAdvanceJvm", inst); GetStr(d, "VersionServerEnter", inst); GetStr(d, "VersionArgumentTitle", inst);
                            prefs.Add(d);
                        }
                    }
                    catch { }
                    AddText(za, "instance_prefs.json", KclStore.Serializer.Serialize(prefs));
                    // 3.5) 可选：一并打包存档与 Mod（迁移包体积会明显增大）
                    bool incSaves = false, incMods = false;
                    try { incSaves = KclStore.GetBool("MigrateIncludeSaves", false); incMods = KclStore.GetBool("MigrateIncludeMods", false); } catch { }
                    if (incSaves || incMods)
                    {
                        foreach (var inst in KclUtil.Instances())
                        {
                            try
                            {
                                string instBase = !string.IsNullOrEmpty(inst.PathIndie) ? inst.PathIndie : inst.PathVersion;
                                if (string.IsNullOrEmpty(instBase)) continue;
                                string safeInst = PackSafeName(inst.Name ?? "instance");
                                if (incSaves)
                                {
                                    string saves = Path.Combine(instBase, "saves");
                                    if (Directory.Exists(saves))
                                        foreach (string wd in Directory.GetDirectories(saves))
                                        {
                                            if (!File.Exists(Path.Combine(wd, "level.dat"))) continue;
                                            AddDir(za, wd, "payload/saves/" + safeInst + "/" + Path.GetFileName(wd));
                                        }
                                }
                                if (incMods)
                                {
                                    string mods = Path.Combine(instBase, "mods");
                                    if (Directory.Exists(mods))
                                        foreach (string f in Directory.GetFiles(mods))
                                        {
                                            try
                                            {
                                                string ext = Path.GetExtension(f).ToLowerInvariant();
                                                if (ext != ".jar" && ext != ".zip" && ext != ".disabled") continue;
                                                if (new FileInfo(f).Length > 120L * 1024 * 1024) continue;
                                                AddFile(za, f, "payload/mods/" + safeInst + "/" + Path.GetFileName(f));
                                            }
                                            catch { }
                                        }
                                }
                            }
                            catch { }
                        }
                    }
                    AddText(za, "README.txt",
                        "KCL PRO 一键迁移包\r\n" +
                        "====================\r\n" +
                        "包含：KCL 扩展配置 config.json、KCLPro.json（主题/关于资料）、PCL\\Pictures 壁纸、每个实例的独立启动配置（内存/Java/JVM 参数/隔离/自动进服）；如导出时勾选了「包含存档 / Mod」，还包含 payload\\saves 与 payload\\mods。\r\n\r\n" +
                        "使用方法：\r\n" +
                        "1. 在新电脑上安装并登录相同版本的 KCL PRO；\r\n" +
                        "2. 打开 KCL PRO 工作台 →「迁移与隔离」→「导入迁移包」，选择本 zip；\r\n" +
                        "3. 若新电脑的实例名/目录名相同，启动配置会自动套用；其余配置立即生效。\r\n\r\n" +
                        "注意：默认不包含游戏本体、存档和 Mod 文件（可在导出前勾选一并打包）；游戏本体请复制 .minecraft 目录。\r\n");
                    AddText(za, "manifest.json", KclStore.Serializer.Serialize(new Dictionary<string, object>
                    {
                        { "product", "KCL PRO" }, { "version", KclProTools.VersionText },
                        { "exportedAt", DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture) },
                        { "instances", prefs.Count }
                    }));
                }
                return zipPath;
            }
            catch (Exception ex) { try { Boot.Log("export pack: " + ex.Message); } catch { } return null; }
        }

        public static string ImportInteractive()
        {
            var dlg = new OpenFileDialog
            {
                Title = "导入 KCL PRO 一键迁移包",
                Filter = "KCL PRO 迁移包 (*.zip)|*.zip|所有文件|*.*"
            };
            if (dlg.ShowDialog() != true) return null;
            string err;
            bool ok = ImportFrom(dlg.FileName, out err);
            KclHub.ShowToast(ok ? "迁移包已导入，配置与实例启动参数已恢复" : ("导入失败：" + err), !ok);
            if (ok) { try { KclProTools.ApplySavedTheme(); } catch { } KclHub.Open("migration", false, true); }
            return ok ? dlg.FileName : null;
        }

        public static bool ImportFrom(string zipPath, out string error)
        {
            error = "";
            try
            {
                if (!File.Exists(zipPath)) { error = "文件不存在"; return false; }
                string baseDirFull = Path.GetFullPath(KclStore.BaseDir).TrimEnd('\\') + "\\";
                // 先备份当前配置
                string backup = Path.Combine(KclStore.DataDir, "backup_before_import_" + DateTime.Now.ToString("yyyyMMdd_HHmmss"));
                try
                {
                    Directory.CreateDirectory(backup);
                    string cfg = Path.Combine(KclStore.DataDir, "config.json");
                    string pro = Path.Combine(KclStore.PclDir, "KCLPro.json");
                    if (File.Exists(cfg)) File.Copy(cfg, Path.Combine(backup, "config.json"), true);
                    if (File.Exists(pro)) File.Copy(pro, Path.Combine(backup, "KCLPro.json"), true);
                }
                catch { }

                string prefsRaw = null;
                using (var za = ZipFile.OpenRead(zipPath))
                {
                    foreach (var e in za.Entries)
                    {
                        if (string.IsNullOrEmpty(e.Name)) continue;
                        string rel = e.FullName.Replace('/', '\\').TrimStart('\\');
                        if (rel.StartsWith("PCL\\", StringComparison.OrdinalIgnoreCase) || rel.Equals("PCL", StringComparison.OrdinalIgnoreCase))
                        {
                            string full = Path.GetFullPath(Path.Combine(KclStore.BaseDir, rel));
                            if (!full.StartsWith(baseDirFull, StringComparison.OrdinalIgnoreCase)) continue;
                            Directory.CreateDirectory(Path.GetDirectoryName(full));
                            e.ExtractToFile(full, true);
                        }
                        else if (rel.Equals("instance_prefs.json", StringComparison.OrdinalIgnoreCase))
                        {
                            using (var s = e.Open())
                            using (var sr = new StreamReader(s, Encoding.UTF8, true))
                                prefsRaw = sr.ReadToEnd();
                        }
                        else if (rel.StartsWith("payload\\saves\\", StringComparison.OrdinalIgnoreCase) || rel.StartsWith("payload\\mods\\", StringComparison.OrdinalIgnoreCase))
                        {
                            try
                            {
                                string[] seg = rel.Split('\\');
                                if (seg.Length >= 4)
                                {
                                    string kind = seg[1].ToLowerInvariant();
                                    string instSeg = seg[2];
                                    string rest = string.Join("\\", seg.Skip(3));
                                    if (string.IsNullOrEmpty(rest)) continue;
                                    var allInsts = KclUtil.Instances();
                                    ModMinecraft.McInstance target = null;
                                    foreach (var ins in allInsts)
                                    {
                                        if (string.Equals(PackSafeName(ins.Name ?? "instance"), instSeg, StringComparison.OrdinalIgnoreCase) ||
                                            string.Equals(ins.Name ?? "", instSeg, StringComparison.OrdinalIgnoreCase)) { target = ins; break; }
                                    }
                                    if (target == null) target = KclUtil.Selected;
                                    if (target == null) continue;
                                    string targetBase = !string.IsNullOrEmpty(target.PathIndie) ? target.PathIndie : target.PathVersion;
                                    if (string.IsNullOrEmpty(targetBase)) continue;
                                    string sub = kind == "saves" ? "saves" : "mods";
                                    string full = Path.GetFullPath(Path.Combine(targetBase, sub, rest));
                                    string baseFull = Path.GetFullPath(targetBase).TrimEnd('\\') + "\\";
                                    if (!full.StartsWith(baseFull, StringComparison.OrdinalIgnoreCase)) continue;
                                    Directory.CreateDirectory(Path.GetDirectoryName(full));
                                    e.ExtractToFile(full, true);
                                }
                            }
                            catch { }
                        }
                    }
                }
                WorldData.Invalidate();

                // 套用实例配置
                int applied = 0;
                if (!string.IsNullOrEmpty(prefsRaw))
                {
                    var prefs = KclStore.Serializer.Deserialize<List<Dictionary<string, object>>>(prefsRaw);
                    var insts = KclUtil.Instances();
                    if (prefs != null)
                    {
                        foreach (var d in prefs)
                        {
                            string name = ObjStr(d, "name"), path = ObjStr(d, "path");
                            ModMinecraft.McInstance target = null;
                            foreach (var ins in insts)
                            {
                                if (!string.IsNullOrEmpty(name) && string.Equals(ins.Name ?? "", name, StringComparison.OrdinalIgnoreCase)) { target = ins; break; }
                                if (!string.IsNullOrEmpty(path) && string.Equals(Path.GetFileName((ins.PathVersion ?? "").TrimEnd('\\')), Path.GetFileName(path.TrimEnd('\\')), StringComparison.OrdinalIgnoreCase)) { target = ins; break; }
                            }
                            if (target == null) continue;
                            applied++;
                            foreach (var kv in d)
                            {
                                try
                                {
                                    object v = kv.Value;
                                    switch (kv.Key)
                                    {
                                        case "VersionRamType":
                                        case "VersionRamCustom":
                                        case "VersionArgumentJavaV2":
                                        case "VersionRamOptimize":
                                            Settings.Set(kv.Key, Convert.ToInt32(v), target); break;
                                        case "VersionArgumentIndieV2":
                                            Settings.Set(kv.Key, Convert.ToBoolean(v), target); break;
                                        case "VersionArgumentJavaRange":
                                        case "VersionAdvanceJvm":
                                        case "VersionServerEnter":
                                        case "VersionArgumentTitle":
                                            Settings.Set(kv.Key, Convert.ToString(v ?? ""), target); break;
                                    }
                                }
                                catch { }
                            }
                        }
                    }
                }
                KclStore.Reload();
                return true;
            }
            catch (Exception ex) { error = ex.Message; return false; }
        }

        private static string PackSafeName(string s)
        {
            if (string.IsNullOrWhiteSpace(s)) return "instance";
            var sb = new StringBuilder();
            foreach (char c in s.Trim())
            {
                if (char.IsLetterOrDigit(c) || c == '_' || c == '-' || c == ' ') sb.Append(c);
            }
            return sb.Length == 0 ? "instance" : sb.ToString();
        }

        private static void AddDir(ZipArchive za, string dir, string entryPrefix)
        {
            try
            {
                if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) return;
                foreach (string f in Directory.GetFiles(dir, "*", SearchOption.AllDirectories))
                {
                    try
                    {
                        if (new FileInfo(f).Length > 200L * 1024 * 1024) continue;
                        string rel = f.Substring(dir.Length).TrimStart('\\', '/').Replace('\\', '/');
                        za.CreateEntryFromFile(f, entryPrefix.TrimEnd('/') + "/" + rel, CompressionLevel.Fastest);
                    }
                    catch { }
                }
            }
            catch { }
        }

        private static string ObjStr(Dictionary<string, object> d, string k)
        {
            object v; return d != null && d.TryGetValue(k, out v) && v != null ? Convert.ToString(v) : "";
        }

        private static void GetInt(Dictionary<string, object> d, string key, ModMinecraft.McInstance inst)
        { try { d[key] = Settings.Get<int>(key, inst); } catch { d[key] = 0; } }
        private static void GetBool(Dictionary<string, object> d, string key, ModMinecraft.McInstance inst)
        { try { d[key] = Settings.Get<bool>(key, inst); } catch { d[key] = false; } }
        private static void GetStr(Dictionary<string, object> d, string key, ModMinecraft.McInstance inst)
        { try { d[key] = Settings.Get<string>(key, inst) ?? ""; } catch { d[key] = ""; } }

        private static void AddFile(ZipArchive za, string file, string entryName)
        {
            try { za.CreateEntryFromFile(file, entryName, CompressionLevel.Fastest); } catch { }
        }

        private static void AddText(ZipArchive za, string entryName, string text)
        {
            var e = za.CreateEntry(entryName);
            using (var s = e.Open())
            using (var sw = new StreamWriter(s, new UTF8Encoding(false)))
                sw.Write(text ?? "");
        }
    }

    // ====================================================================== 下载队列中心（并行 / 断点续传 / 失败重试）

    internal static class DownloadQueueService
    {
        public class DlItem
        {
            public string Id = Guid.NewGuid().ToString("N");
            public string Url = "";
            public string FileName = "";
            public string FilePath = "";
            public long Total;
            public long Done;
            public long SpeedBps;
            public string Status = "Queued"; // Queued / Downloading / Done / Failed / Canceled
            public string Error = "";
            public int Retries;
            [NonSerialized] public bool Active;
            [NonSerialized] public HttpWebRequest Request;
            [NonSerialized] public CancellationTokenSource Cancel;
        }

        public static readonly List<DlItem> Items = new List<DlItem>();
        private static readonly object Gate = new object();
        private static readonly JavaScriptSerializer Json = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
        private static string _queueFile;
        private static string _dir;
        private static int _workers;
        private static bool _loaded;
        private static long _lastNotifyTicks;
        public static event Action Changed;
        private static long NowMs() { return (long)(uint)Environment.TickCount; }
        public static int MaxParallel { get { return Math.Max(1, Math.Min(3, KclStore.GetInt("DownloadQueueParallel", 2))); } }

        public static string DownDir { get { Ensure(); return _dir; } }

        public static List<DlItem> Snapshot()
        {
            Init();
            lock (Gate)
            {
                return Items.Select(i => new DlItem
                {
                    Id = i.Id, Url = i.Url, FileName = i.FileName, FilePath = i.FilePath,
                    Total = i.Total, Done = i.Done, SpeedBps = i.SpeedBps, Status = i.Status,
                    Error = i.Error, Retries = i.Retries
                }).ToList();
            }
        }

        private static void Ensure()
        {
            if (_dir == null) _dir = Path.Combine(KclStore.DataDir, "downloads");
            if (_queueFile == null) _queueFile = Path.Combine(_dir, "queue.json");
            if (!Directory.Exists(_dir)) Directory.CreateDirectory(_dir);
        }

        public static void Init()
        {
            if (_loaded) return;
            _loaded = true;
            Ensure();
            try
            {
                if (File.Exists(_queueFile))
                {
                    var list = Json.Deserialize<List<DlItem>>(File.ReadAllText(_queueFile, Encoding.UTF8));
                    if (list != null)
                    {
                        lock (Gate)
                        {
                            foreach (var it in list)
                            {
                                if (it == null) continue;
                                it.Active = false; it.Request = null; it.Cancel = null;
                                if (it.Status == "Downloading") it.Status = "Queued";
                                if (it.Status == "Queued") it.Done = PartLength(it);
                                Items.Add(it);
                            }
                        }
                    }
                }
            }
            catch { }
            StartWorkers();
        }

        private static long PartLength(DlItem it)
        {
            try { return File.Exists(it.FilePath + ".part") ? new FileInfo(it.FilePath + ".part").Length : 0; } catch { return 0; }
        }

        private static void Save()
        {
            try
            {
                Ensure();
                lock (Gate)
                {
                    var copy = Items.Select(i => new DlItem
                    {
                        Id = i.Id, Url = i.Url, FileName = i.FileName, FilePath = i.FilePath,
                        Total = i.Total, Done = i.Done, Status = i.Status, Error = i.Error, Retries = i.Retries
                    }).ToList();
                    File.WriteAllText(_queueFile, Json.Serialize(copy), new UTF8Encoding(false));
                }
            }
            catch { }
        }

        private static void Notify(bool force = false)
        {
            long now = NowMs();
            if (!force && now - Interlocked.Read(ref _lastNotifyTicks) < 180) return;
            Interlocked.Exchange(ref _lastNotifyTicks, now);
            try { Action a = Changed; if (a != null) a(); } catch { }
        }

        public static void Enqueue(string url, string fileName = null)
        {
            Init();
            url = (url ?? "").Trim();
            if (url.Length == 0) return;
            if (!url.StartsWith("http://", StringComparison.OrdinalIgnoreCase) && !url.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
                url = "https://" + url;
            string name = SanitizeFileName(fileName);
            if (string.IsNullOrEmpty(name))
            {
                try { name = Uri.UnescapeDataString(Path.GetFileName(new Uri(url).AbsolutePath)); } catch { name = ""; }
                name = SanitizeFileName(name);
                if (string.IsNullOrEmpty(name)) name = "download_" + DateTime.Now.ToString("HHmmss") + ".bin";
            }
            int n = 1; string baseName = name;
            lock (Gate)
            {
                while (Items.Any(i => string.Equals(i.FileName, name, StringComparison.OrdinalIgnoreCase)))
                {
                    string stem = Path.GetFileNameWithoutExtension(baseName), ext = Path.GetExtension(baseName);
                    name = stem + "(" + (++n) + ")" + ext;
                }
                var it = new DlItem { Url = url, FileName = name, FilePath = Path.Combine(DownDir, name), Status = "Queued" };
                Items.Add(it);
            }
            Save();
            Notify(true);
            StartWorkers();
        }

        private static string SanitizeFileName(string s)
        {
            if (string.IsNullOrWhiteSpace(s)) return "";
            s = s.Trim().Trim('"');
            foreach (char c in Path.GetInvalidFileNameChars()) s = s.Replace(c, '_');
            return s;
        }

        public static void Cancel(DlItem it)
        {
            if (it == null) return;
            try { if (it.Cancel != null) it.Cancel.Cancel(); } catch { }
            try { if (it.Request != null) it.Request.Abort(); } catch { }
            lock (Gate) { if (it.Status == "Downloading" || it.Status == "Queued") it.Status = "Canceled"; it.SpeedBps = 0; }
            Save(); Notify(true);
        }

        public static void Retry(DlItem it)
        {
            if (it == null) return;
            lock (Gate) { it.Retries = 0; it.Error = ""; it.Status = "Queued"; it.Done = PartLength(it); }
            Save(); Notify(true); StartWorkers();
        }

        public static void RetryFailed()
        {
            lock (Gate)
            {
                foreach (var it in Items.Where(i => i.Status == "Failed" || i.Status == "Canceled"))
                { it.Retries = 0; it.Error = ""; it.Status = "Queued"; it.Done = PartLength(it); }
            }
            Save(); Notify(true); StartWorkers();
        }

        public static void ClearFinished()
        {
            lock (Gate) { Items.RemoveAll(i => i.Status == "Done" || i.Status == "Canceled"); }
            Save(); Notify(true);
        }

        public static void Remove(DlItem it)
        {
            if (it == null) return;
            Cancel(it);
            lock (Gate) { Items.Remove(it); }
            try { if (File.Exists(it.FilePath + ".part")) File.Delete(it.FilePath + ".part"); } catch { }
            Save(); Notify(true);
        }

        private static void StartWorkers()
        {
            Ensure();
            lock (Gate)
            {
                int activeCount = Items.Count(i => i.Active);
                while (_workers + activeCount < MaxParallel)
                {
                    _workers++;
                    Task.Factory.StartNew(Worker, TaskCreationOptions.LongRunning);
                }
            }
        }

        private static void Worker()
        {
            try
            {
                while (true)
                {
                    DlItem it = null;
                    lock (Gate)
                    {
                        it = Items.FirstOrDefault(i => i.Status == "Queued" && !i.Active);
                        if (it == null) { _workers--; return; }
                        it.Active = true;
                        it.Status = "Downloading";
                        it.Error = "";
                    }
                    Notify(true);
                    try { DownloadOne(it); }
                    catch (Exception ex)
                    {
                        lock (Gate)
                        {
                            it.SpeedBps = 0;
                            if (it.Status != "Canceled")
                            {
                                it.Error = ex.Message;
                                if (++it.Retries <= 2) it.Status = "Queued";
                                else it.Status = "Failed";
                            }
                        }
                        Save(); Notify(true);
                    }
                    finally
                    {
                        lock (Gate) { it.Active = false; it.Request = null; try { if (it.Cancel != null) { it.Cancel.Dispose(); it.Cancel = null; } } catch { } }
                    }
                }
            }
            catch { lock (Gate) { _workers = Math.Max(0, _workers - 1); } }
        }

        private static void DownloadOne(DlItem it)
        {
            Ensure();
            string part = it.FilePath + ".part";
            long existing = 0;
            try { existing = File.Exists(part) ? new FileInfo(part).Length : 0; } catch { }
            var req = (HttpWebRequest)WebRequest.Create(it.Url);
            req.UserAgent = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) KCLPRO/1.3";
            req.Timeout = 20000; req.ReadWriteTimeout = 30000;
            req.AllowAutoRedirect = true;
            if (existing > 0) req.AddRange(existing);
            it.Request = req;
            it.Cancel = new CancellationTokenSource();
            it.Cancel.Token.Register(() => { try { req.Abort(); } catch { } });

            using (var resp = (HttpWebResponse)req.GetResponse())
            {
                long total = 0;
                if (resp.ContentLength > 0) total = existing + resp.ContentLength;
                else total = existing + resp.ContentLength;
                FileMode mode = FileMode.Append;
                if (existing > 0 && resp.StatusCode == HttpStatusCode.OK)
                {
                    // 服务器忽略了 Range，只能从头下载
                    existing = 0; total = resp.ContentLength; mode = FileMode.Create;
                }
                lock (Gate) { it.Total = total; it.Done = existing; it.Status = "Downloading"; }
                using (Stream rs = resp.GetResponseStream())
                using (FileStream fs = new FileStream(part, mode, FileAccess.Write, FileShare.None))
                {
                    byte[] buf = new byte[64 * 1024];
                    long lastTime = NowMs(), lastBytes = 0;
                    long swLast = NowMs();
                    int read;
                    while ((read = rs.Read(buf, 0, buf.Length)) > 0)
                    {
                        if (it.Cancel != null && it.Cancel.IsCancellationRequested) throw new OperationCanceledException();
                        fs.Write(buf, 0, read);
                        existing += read;
                        long now = NowMs();
                        if (now - lastTime >= 500)
                        {
                            double sec = Math.Max(0.05, (now - lastTime) / 1000.0);
                            lock (Gate) { it.Done = existing; it.SpeedBps = (long)((existing - lastBytes) / sec); }
                            lastTime = now; lastBytes = existing;
                            if (now - swLast >= 1000) Save();
                            Notify();
                        }
                    }
                }
                long finalLen = 0; try { finalLen = new FileInfo(part).Length; } catch { }
                if (File.Exists(it.FilePath)) File.Delete(it.FilePath);
                File.Move(part, it.FilePath);
                lock (Gate) { it.Done = finalLen; it.Total = finalLen; it.Status = "Done"; it.SpeedBps = 0; it.Error = ""; }
                Save(); Notify(true);
            }
        }
    }

    // ====================================================================== 小型启动面板 / 悬浮球

    /// <summary>
    /// 主窗口右下角常驻迷你启动球：有启动/下载任务时显示百分比与进度；
    /// 点击展开迷你面板可看标题/阶段/速度，并可返回启动页或取消；
    /// 主窗口最小化且正在启动/游戏运行时，在桌面右下角显示置顶迷你悬浮球。
    /// </summary>
    internal static class MiniLaunchFloat
    {
        private static Grid _host, _panForm;
        private static Window _main;
        private static Border _ball, _ballDot, _panel, _cancelBtn;
        private static Image _icon;
        private static TextBlock _ballPct, _pTitle, _pName, _pStage, _pSpeed, _pPct;
        private static ProgressBar _bar;
        private static DispatcherTimer _timer;
        private static Window _miniWin;
        private static TextBlock _miniPct, _miniTitle;
        private static bool _expanded;
        private static double _floatX = double.NaN, _floatY = double.NaN;
        private static bool _dragActive, _dragMoved;
        private static Point _dragStartPoint, _dragStartPos;

        public static void Init(Grid panForm, Window main)
        {
            if (_host != null || panForm == null || main == null) return;
            _main = main;
            _panForm = panForm;
            _host = new Grid
            {
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(0),
                Width = 50, Height = 50,
                Background = Brushes.Transparent
            };
            Panel.SetZIndex(_host, 58);

            // 悬浮球
            _ball = new Border
            {
                Width = 48, Height = 48, CornerRadius = new CornerRadius(24),
                Background = new LinearGradientBrush(Color.FromArgb(0xE6, 0x0D, 0x22, 0x3C), Color.FromArgb(0xE6, 0x1A, 0x40, 0x6A), new Point(0, 0), new Point(1, 1)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(0xC8, 0xFF, 0xFF, 0xFF)),
                BorderThickness = new Thickness(1.1),
                Cursor = System.Windows.Input.Cursors.SizeAll,
                HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(1, 1, 0, 0),
                ToolTip = KclL.T("KCL 迷你启动面板（可拖动，单击展开）", "KCL mini launch panel (drag to move, click to open)")
            };
            try { _ball.Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 16, ShadowDepth = 3, Direction = 270, Opacity = 0.55, Color = Color.FromRgb(0x02, 0x06, 0x12) }; } catch { }
            var bg = new Grid();
            try
            {
                using (Stream s = typeof(MiniLaunchFloat).Assembly.GetManifestResourceStream("KclGlass.icon.png"))
                {
                    if (s != null)
                    {
                        var bmp = new BitmapImage(); bmp.BeginInit(); bmp.CacheOption = BitmapCacheOption.OnLoad; bmp.StreamSource = s; bmp.EndInit(); bmp.Freeze();
                        _icon = new Image { Source = bmp, Width = 30, Height = 30, Stretch = Stretch.Uniform, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
                        bg.Children.Add(_icon);
                    }
                }
            }
            catch { }
            _ballPct = new TextBlock
            {
                FontFamily = KclUi.Font, FontSize = 10.5, FontWeight = FontWeights.Bold, Foreground = Brushes.White,
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
                Text = "0%", Visibility = Visibility.Collapsed
            };
            bg.Children.Add(_ballPct);
            _ballDot = new Border
            {
                Width = 10, Height = 10, CornerRadius = new CornerRadius(5),
                Background = new SolidColorBrush(Color.FromRgb(0x5A, 0xE0, 0x9E)),
                BorderBrush = Brushes.White, BorderThickness = new Thickness(1.4),
                HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom,
                Margin = new Thickness(0, 0, 2, 2), Visibility = Visibility.Collapsed, IsHitTestVisible = false
            };
            bg.Children.Add(_ballDot);
            _ball.Child = bg;
            _ball.MouseLeftButtonDown += OnFloatDragStart;
            _ball.MouseMove += OnFloatDragMove;
            _ball.MouseLeftButtonUp += OnFloatDragEnd;
            _host.Children.Add(_ball);

            // 展开面板
            _panel = new Border
            {
                Width = 292, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom,
                Margin = new Thickness(0, 0, 0, 58), CornerRadius = new CornerRadius(18),
                Background = new LinearGradientBrush(Color.FromArgb(0xF2, 0x0A, 0x1A, 0x30), Color.FromArgb(0xF2, 0x12, 0x2A, 0x48), new Point(0, 0), new Point(1, 1)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(0x88, 0xFF, 0xFF, 0xFF)), BorderThickness = new Thickness(1),
                Visibility = Visibility.Collapsed, Padding = new Thickness(14, 12, 14, 12)
            };
            try { _panel.Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 22, ShadowDepth = 5, Direction = 270, Opacity = 0.6, Color = Color.FromRgb(0x01, 0x05, 0x0E) }; } catch { }
            var ps = new StackPanel();
            var ph = new Grid();
            ph.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            ph.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            _pTitle = KclUi.Label("KCL 迷你启动面板", 12.5, true);
            ph.Children.Add(_pTitle);
            _pPct = KclUi.Label("0%", 11.5, true);
            _pPct.Foreground = new SolidColorBrush(Color.FromArgb(0xFF, 0xA8, 0xE4, 0xFF));
            Grid.SetColumn(_pPct, 1); ph.Children.Add(_pPct);
            ps.Children.Add(ph);
            _pName = KclUi.Label(KclL.T("当前没有启动任务", "No active launch"), 11, false, true, false);
            _pName.Margin = new Thickness(0, 5, 0, 0);
            _pName.TextTrimming = TextTrimming.CharacterEllipsis;
            ps.Children.Add(_pName);
            _bar = new ProgressBar { Height = 6, Minimum = 0, Maximum = 100, Value = 0, Margin = new Thickness(0, 7, 0, 4), Foreground = new SolidColorBrush(Color.FromRgb(0x6C, 0xD6, 0xFF)), Background = new SolidColorBrush(Color.FromArgb(0x30, 0xFF, 0xFF, 0xFF)), BorderThickness = new Thickness(0) };
            ps.Children.Add(_bar);
            _pStage = KclUi.Label("", 10.4, false, true, false);
            _pStage.TextTrimming = TextTrimming.CharacterEllipsis;
            ps.Children.Add(_pStage);
            _pSpeed = KclUi.Label("", 10.2, false, true, false);
            _pSpeed.Margin = new Thickness(0, 2, 0, 0);
            ps.Children.Add(_pSpeed);
            var btns = new WrapPanel { Margin = new Thickness(0, 9, 0, 0) };
            btns.Children.Add(KclUi.Button(KclL.T("返回启动器", "Show launcher"), () => RestoreMain(), false, 10.8, true));
            var cancel = KclUi.Button(KclL.T("取消启动", "Cancel"), () => { try { LaunchPopup.CancelFromMini(); } catch { } }, false, 10.8, true);
            cancel.Margin = new Thickness(6, 0, 0, 0);
            _cancelBtn = cancel;
            btns.Children.Add(cancel);
            var back = KclUi.Button(KclL.T("打开工作台", "Open Hub"), () => { RestoreMain(); try { KclHub.Open("overview"); } catch { } }, false, 10.8, true);
            back.Margin = new Thickness(6, 0, 0, 0);
            btns.Children.Add(back);
            ps.Children.Add(btns);
            _panel.Child = ps;
            _host.Children.Add(_panel);
            panForm.Children.Add(_host);
            // panForm 是多行 Grid（标题栏 + 内容区）；不跨行会落进标题栏右上角，压住最小化/关闭按钮
            if (panForm.RowDefinitions.Count > 0) Grid.SetRowSpan(_host, panForm.RowDefinitions.Count);
            if (panForm.ColumnDefinitions.Count > 0) Grid.SetColumnSpan(_host, panForm.ColumnDefinitions.Count);

            // 悬浮球位置：默认右上角，可拖动并记住位置（FloatPos="x,y"）
            panForm.UpdateLayout();
            double initW = panForm.ActualWidth > 20 ? panForm.ActualWidth : 980;
            double initH = panForm.ActualHeight > 20 ? panForm.ActualHeight : 620;
            bool restored = false;
            string savedPos = KclStore.GetString("FloatPos", "");
            if (!string.IsNullOrEmpty(savedPos))
            {
                string[] parts = savedPos.Split(',');
                double sx, sy;
                if (parts.Length == 2 &&
                    double.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out sx) &&
                    double.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out sy))
                {
                    _floatX = Math.Max(8, Math.Min(initW - 58, sx));
                    _floatY = Math.Max(8, Math.Min(initH - 58, sy));
                    restored = true;
                }
            }
            if (!restored)
            {
                _floatX = Math.Max(8, initW - 50 - 24);
                _floatY = 126; // 右上角、标题栏与版本徽章下方，避免遮挡版本号
            }
            ApplyFloatLayout(false);
            panForm.SizeChanged += (s, e) =>
            {
                try
                {
                    if (_host == null || _panForm == null || double.IsNaN(_floatX)) return;
                    double w = Math.Max(120, _panForm.ActualWidth), h = Math.Max(120, _panForm.ActualHeight);
                    _floatX = Math.Max(8, Math.Min(w - 58, _floatX));
                    _floatY = Math.Max(8, Math.Min(h - 58, _floatY));
                    ApplyFloatLayout(_expanded);
                }
                catch { }
            };

            _timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(320) };
            _timer.Tick += (s, e) => Tick();
            _timer.Start();
            main.StateChanged += (s, e) => Tick();
            Tick();
        }

        private static void TogglePanel()
        {
            _expanded = !_expanded;
            ApplyFloatLayout(_expanded);
            Tick();
        }

        /// <summary>把悬浮球与面板摆到宿主容器里：收起时球在 _floatX/_floatY，展开时按球所在角落自动向左/向右、向上/向下展开。</summary>
        private static void ApplyFloatLayout(bool expanded)
        {
            if (_host == null || _ball == null || _panel == null || _panForm == null) return;
            double pw = _panForm.ActualWidth > 20 ? _panForm.ActualWidth : 980;
            double ph = _panForm.ActualHeight > 20 ? _panForm.ActualHeight : 620;
            if (!expanded)
            {
                _host.Width = 50; _host.Height = 50;
                _host.HorizontalAlignment = HorizontalAlignment.Left;
                _host.VerticalAlignment = VerticalAlignment.Top;
                _host.Margin = new Thickness(_floatX, _floatY, 0, 0);
                _ball.HorizontalAlignment = HorizontalAlignment.Left;
                _ball.VerticalAlignment = VerticalAlignment.Top;
                _ball.Margin = new Thickness(1, 1, 0, 0);
                _panel.Visibility = Visibility.Collapsed;
                return;
            }
            const double PW = 292, PH = 320;
            bool openLeft = _floatX + 25 > pw / 2.0;
            bool openDown = _floatY + 25 < ph / 2.0;
            double hx = openLeft ? _floatX - (PW - 50) : _floatX;
            double hy = openDown ? _floatY : _floatY - (PH - 50);
            hx = Math.Max(8, Math.Min(Math.Max(8, pw - PW - 8), hx));
            hy = Math.Max(8, Math.Min(Math.Max(8, ph - PH - 8), hy));
            _host.Width = PW; _host.Height = PH;
            _host.HorizontalAlignment = HorizontalAlignment.Left;
            _host.VerticalAlignment = VerticalAlignment.Top;
            _host.Margin = new Thickness(hx, hy, 0, 0);
            _ball.HorizontalAlignment = openLeft ? HorizontalAlignment.Right : HorizontalAlignment.Left;
            _ball.VerticalAlignment = openDown ? VerticalAlignment.Top : VerticalAlignment.Bottom;
            _ball.Margin = new Thickness(openLeft ? 0 : 1, openDown ? 1 : 0, openLeft ? 1 : 0, openDown ? 0 : 1);
            _panel.HorizontalAlignment = openLeft ? HorizontalAlignment.Right : HorizontalAlignment.Left;
            _panel.VerticalAlignment = openDown ? VerticalAlignment.Top : VerticalAlignment.Bottom;
            _panel.Margin = openDown ? new Thickness(0, 58, 0, 0) : new Thickness(0, 0, 0, 58);
            _panel.Visibility = Visibility.Visible;
        }

        private static void OnFloatDragStart(object sender, System.Windows.Input.MouseButtonEventArgs e)
        {
            try
            {
                if (_expanded)
                {
                    _expanded = false;
                    ApplyFloatLayout(false);
                }
                _dragActive = true;
                _dragMoved = false;
                _dragStartPoint = e.GetPosition(_panForm);
                _dragStartPos = new Point(_floatX, _floatY);
                _ball.CaptureMouse();
                e.Handled = true;
            }
            catch { }
        }

        private static void OnFloatDragMove(object sender, System.Windows.Input.MouseEventArgs e)
        {
            if (!_dragActive || _ball == null || _panForm == null) return;
            try
            {
                Point p = e.GetPosition(_panForm);
                double dx = p.X - _dragStartPoint.X;
                double dy = p.Y - _dragStartPoint.Y;
                if (!_dragMoved && (Math.Abs(dx) + Math.Abs(dy)) < 4) return;
                _dragMoved = true;
                double pw = Math.Max(120, _panForm.ActualWidth), ph = Math.Max(120, _panForm.ActualHeight);
                _floatX = Math.Max(8, Math.Min(pw - 58, _dragStartPos.X + dx));
                _floatY = Math.Max(8, Math.Min(ph - 58, _dragStartPos.Y + dy));
                ApplyFloatLayout(false);
            }
            catch { }
        }

        private static void OnFloatDragEnd(object sender, System.Windows.Input.MouseButtonEventArgs e)
        {
            if (!_dragActive) return;
            try
            {
                _dragActive = false;
                _ball.ReleaseMouseCapture();
                e.Handled = true;
                if (_dragMoved)
                {
                    KclStore.Set("FloatPos", ((int)Math.Round(_floatX)) + "," + ((int)Math.Round(_floatY)));
                }
                else
                {
                    TogglePanel();
                }
            }
            catch { }
        }

        private static void RestoreMain()
        {
            try
            {
                if (_main == null) return;
                _main.WindowState = WindowState.Normal;
                _main.Show();
                _main.Activate();
                _main.Topmost = true; _main.Topmost = false;
            }
            catch { }
            if (_miniWin != null) { try { _miniWin.Hide(); } catch { } }
        }

        private static void Tick()
        {
            try
            {
                if (_ball == null) return;
                bool showing = LaunchPopup.IsShowing;
                bool running = PlayStats.IsGameRunning;
                double pct = LaunchPopup.StatusProgress;
                string pctText = LaunchPopup.StatusPctText ?? "";

                if (showing)
                {
                    if (_icon != null) _icon.Visibility = Visibility.Collapsed;
                    _ballPct.Visibility = Visibility.Visible;
                    string num = (pctText ?? "").Replace("%", "").Trim();
                    double v; double.TryParse(num, NumberStyles.Float, CultureInfo.InvariantCulture, out v);
                    _ballPct.Text = Math.Max(0, Math.Min(100, Math.Round(v))) + "%";
                    _ballDot.Visibility = Visibility.Collapsed;
                }
                else
                {
                    if (_icon != null) _icon.Visibility = Visibility.Visible;
                    _ballPct.Visibility = Visibility.Collapsed;
                    _ballDot.Visibility = running ? Visibility.Visible : Visibility.Collapsed;
                }

                if (_expanded)
                {
                    _pName.Text = showing
                        ? (string.IsNullOrWhiteSpace(LaunchPopup.StatusName) ? LaunchPopup.StatusTitle : LaunchPopup.StatusName)
                        : (running ? KclL.T("游戏运行中：", "Game running: ") + (string.IsNullOrWhiteSpace(PlayStats.ActiveInstance) ? "Minecraft" : PlayStats.ActiveInstance) : KclL.T("当前没有启动任务", "No active launch"));
                    _pTitle.Text = showing ? (string.IsNullOrWhiteSpace(LaunchPopup.StatusTitle) ? "正在启动游戏" : LaunchPopup.StatusTitle) : "KCL 迷你启动面板";
                    _pStage.Text = showing ? (LaunchPopup.StatusStage ?? "") : (running ? KclL.T("已运行 ", "Elapsed ") + PlayStats.FormatDuration(PlayStats.ActiveSeconds) : "");
                    _pSpeed.Text = showing ? (LaunchPopup.StatusSpeed ?? "") : "";
                    _pPct.Text = showing ? pctText : (running ? "运行中" : "空闲");
                    _bar.Value = showing ? Math.Max(0, Math.Min(100, pct)) : 0;
                    if (_cancelBtn != null) _cancelBtn.Visibility = showing ? Visibility.Visible : Visibility.Collapsed;
                }

                // 主窗口最小化时：桌面右下角置顶迷你悬浮球
                bool minimized = _main != null && _main.WindowState == WindowState.Minimized;
                bool needMini = minimized && (showing || running);
                if (needMini)
                {
                    EnsureMiniWindow();
                    if (!_miniWin.IsVisible) _miniWin.Show();
                    double waR = SystemParameters.WorkArea.Right, waB = SystemParameters.WorkArea.Bottom;
                    _miniWin.Left = waR - _miniWin.Width - 18;
                    _miniWin.Top = waB - _miniWin.Height - 18;
                    if (showing)
                    {
                        string num = (pctText ?? "").Replace("%", "").Trim();
                        double v; double.TryParse(num, NumberStyles.Float, CultureInfo.InvariantCulture, out v);
                        _miniPct.Text = Math.Max(0, Math.Min(100, Math.Round(v))) + "%";
                        _miniTitle.Text = KclL.T("正在启动 / 下载", "Launching / Downloading");
                    }
                    else
                    {
                        _miniPct.Text = "▶";
                        _miniTitle.Text = KclL.T("游戏运行中", "Game running");
                    }
                }
                else if (_miniWin != null && _miniWin.IsVisible)
                {
                    _miniWin.Hide();
                }
            }
            catch { }
        }

        private static void EnsureMiniWindow()
        {
            if (_miniWin != null) return;
            _miniWin = new Window
            {
                WindowStyle = WindowStyle.None, AllowsTransparency = true, Background = Brushes.Transparent,
                Topmost = true, ShowInTaskbar = false, Width = 110, Height = 58, ResizeMode = ResizeMode.NoResize,
                WindowStartupLocation = WindowStartupLocation.Manual, Title = "KCL Mini"
            };
            var b = new Border
            {
                CornerRadius = new CornerRadius(18),
                Background = new LinearGradientBrush(Color.FromArgb(0xF0, 0x0C, 0x1E, 0x36), Color.FromArgb(0xF0, 0x1A, 0x3C, 0x64), new Point(0, 0), new Point(1, 1)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(0xB8, 0xFF, 0xFF, 0xFF)), BorderThickness = new Thickness(1),
                Cursor = System.Windows.Input.Cursors.Hand, ToolTip = KclL.T("点击恢复 KCL PRO", "Click to restore KCL PRO"),
                Margin = new Thickness(4)
            };
            var g = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            _miniPct = new TextBlock { FontFamily = KclUi.Font, FontSize = 19, FontWeight = FontWeights.Bold, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center, Text = "0%" };
            _miniTitle = new TextBlock { FontFamily = KclUi.Font, FontSize = 9.2, Foreground = new SolidColorBrush(Color.FromArgb(0xDC, 0xFF, 0xFF, 0xFF)), HorizontalAlignment = HorizontalAlignment.Center, Text = "正在启动" };
            g.Children.Add(_miniPct); g.Children.Add(_miniTitle);
            b.Child = g;
            b.MouseLeftButtonUp += (s, e) => { e.Handled = true; RestoreMain(); };
            _miniWin.Content = b;
        }
    }
}