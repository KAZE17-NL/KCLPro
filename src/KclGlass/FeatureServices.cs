using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using PCL;
using McInstance = PCL.ModMinecraft.McInstance;

namespace KclGlass
{
    // ====================================================================== 通用网络

    internal static class FeatureNet
    {
        public static readonly HttpClient Http = Create();

        private static HttpClient Create()
        {
            try { ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12; } catch { }
            var c = new HttpClient { Timeout = TimeSpan.FromSeconds(20) };
            c.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", "KCLPro/1.3.0 (Klain Craft Launcher; local extension)");
            return c;
        }

        public static string GetString(Dictionary<string, object> d, string key, string def = "")
        {
            if (d == null) return def;
            object v;
            return d.TryGetValue(key, out v) && v != null ? Convert.ToString(v) : def;
        }

        public static int GetInt(object v, int def = 0)
        {
            try { return v == null ? def : Convert.ToInt32(v); } catch { return def; }
        }
    }

    // ====================================================================== 收藏服务器

    internal class FavoriteServer
    {
        public string Name = "";
        public string Address = "";
        public string Note = "";
        public string Added = "";
        public long LastPingMs = -1;
        public int LastOnline = -1;
        public int LastMax = -1;
        public string LastVersion = "";
        public string LastChecked = "";
    }

    internal class PingResult
    {
        public bool Ok;
        public long Ms = -1;
        public int Online = -1;
        public int Max = -1;
        public string Version = "";
        public string Motd = "";
        public string Error = "";
    }

    internal static class ServerFavorites
    {
        public static string FilePath { get { return Path.Combine(KclStore.DataDir, "servers.json"); } }

        public static List<FavoriteServer> List()
        {
            var list = KclStore.ReadJson<List<FavoriteServer>>(FilePath, new List<FavoriteServer>());
            return list ?? new List<FavoriteServer>();
        }

        public static void Save(List<FavoriteServer> list)
        {
            KclStore.WriteJson(FilePath, list ?? new List<FavoriteServer>());
        }

        public static void Add(string name, string address, string note)
        {
            var list = List();
            list.Add(new FavoriteServer
            {
                Name = string.IsNullOrWhiteSpace(name) ? address : name.Trim(),
                Address = (address ?? "").Trim(),
                Note = (note ?? "").Trim(),
                Added = DateTime.Now.ToString("yyyy-MM-dd HH:mm")
            });
            Save(list);
        }

        public static void Remove(string address)
        {
            var list = List();
            list.RemoveAll(x => string.Equals(x.Address, address, StringComparison.OrdinalIgnoreCase));
            Save(list);
        }

        public static PingResult Ping(string address, int timeoutMs = 4000)
        {
            var res = new PingResult();
            var sw = Stopwatch.StartNew();
            string host = (address ?? "").Trim();
            int port = 25565;
            if (string.IsNullOrWhiteSpace(host)) { res.Error = "地址为空"; return res; }
            int colon = host.LastIndexOf(':');
            if (colon > 0 && host.IndexOf(':') == colon)
            {
                int p;
                if (int.TryParse(host.Substring(colon + 1), out p)) { port = p; host = host.Substring(0, colon); }
            }
            TcpClient tcp = null;
            try
            {
                tcp = new TcpClient();
                Task connect = tcp.ConnectAsync(host, port);
                if (!connect.Wait(timeoutMs)) throw new TimeoutException("连接超时");
                using (var ns = tcp.GetStream())
                {
                    ns.ReadTimeout = timeoutMs; ns.WriteTimeout = timeoutMs;
                    byte[] handshake = BuildHandshake(host, port);
                    ns.Write(handshake, 0, handshake.Length);
                    ns.Write(new byte[] { 1, 0 }, 0, 2);
                    int len = ReadVarInt(ns);
                    if (len <= 0 || len > 1024 * 1024) throw new InvalidDataException("响应长度异常");
                    int pid = ReadVarInt(ns);
                    int slen = ReadVarInt(ns);
                    byte[] buf = ReadExact(ns, slen);
                    string json = Encoding.UTF8.GetString(buf);
                    var d = KclStore.Serializer.Deserialize<Dictionary<string, object>>(json) ?? new Dictionary<string, object>();
                    object ver;
                    if (d.TryGetValue("version", out ver))
                    {
                        var vd = ver as Dictionary<string, object>;
                        res.Version = FeatureNet.GetString(vd, "name");
                    }
                    object pl;
                    if (d.TryGetValue("players", out pl))
                    {
                        var pd = pl as Dictionary<string, object>;
                        res.Online = FeatureNet.GetInt(pd != null && pd.ContainsKey("online") ? pd["online"] : null, 0);
                        res.Max = FeatureNet.GetInt(pd != null && pd.ContainsKey("max") ? pd["max"] : null, 0);
                    }
                    object desc;
                    if (d.TryGetValue("description", out desc))
                    {
                        string s = desc as string;
                        if (s != null) res.Motd = StripColor(s);
                        else
                        {
                            var dd = desc as Dictionary<string, object>;
                            if (dd != null) res.Motd = StripColor(FeatureNet.GetString(dd, "text"));
                        }
                    }
                    res.Ok = true;
                    res.Ms = sw.ElapsedMilliseconds;
                }
            }
            catch (Exception ex)
            {
                res.Error = ex is AggregateException && ex.InnerException != null ? ex.InnerException.Message : ex.Message;
                res.Ms = sw.ElapsedMilliseconds;
            }
            finally { try { if (tcp != null) tcp.Close(); } catch { } }
            return res;
        }

        private static string StripColor(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            s = System.Text.RegularExpressions.Regex.Replace(s, "§.", "");
            if (s.Length > 60) s = s.Substring(0, 60) + "…";
            return s;
        }

        private static byte[] BuildHandshake(string host, int port)
        {
            using (var payload = new MemoryStream())
            {
                WriteVarInt(payload, 0);
                WriteVarInt(payload, 763);
                byte[] hb = Encoding.UTF8.GetBytes(host);
                WriteVarInt(payload, hb.Length);
                payload.Write(hb, 0, hb.Length);
                payload.WriteByte((byte)((port >> 8) & 0xFF));
                payload.WriteByte((byte)(port & 0xFF));
                WriteVarInt(payload, 1);
                byte[] body = payload.ToArray();
                using (var full = new MemoryStream())
                {
                    WriteVarInt(full, body.Length);
                    full.Write(body, 0, body.Length);
                    return full.ToArray();
                }
            }
        }

        private static void WriteVarInt(Stream s, int value)
        {
            uint v = unchecked((uint)value);
            while (true)
            {
                if ((v & ~0x7Fu) == 0) { s.WriteByte((byte)v); break; }
                s.WriteByte((byte)((v & 0x7F) | 0x80));
                v >>= 7;
            }
        }

        private static int ReadVarInt(Stream s)
        {
            int num = 0, shift = 0;
            while (true)
            {
                int b = s.ReadByte();
                if (b < 0) throw new EndOfStreamException("连接已关闭");
                num |= (b & 0x7F) << shift;
                if ((b & 0x80) == 0) break;
                shift += 7;
                if (shift > 35) throw new InvalidDataException("VarInt 过长");
            }
            return num;
        }

        private static byte[] ReadExact(Stream s, int len)
        {
            byte[] buf = new byte[len];
            int off = 0;
            while (off < len)
            {
                int n = s.Read(buf, off, len - off);
                if (n <= 0) throw new EndOfStreamException("连接已关闭");
                off += n;
            }
            return buf;
        }
    }

    // ====================================================================== 资源包 / 光影 / 整合包

    internal static class PackManager
    {
        public static string IndieDir(ModMinecraft.McInstance inst)
        {
            if (inst == null) return null;
            try
            {
                if (!string.IsNullOrEmpty(inst.PathIndie)) return inst.PathIndie;
                return inst.PathVersion;
            }
            catch { return null; }
        }

        public static string ResourceDir(ModMinecraft.McInstance inst)
        {
            string d = IndieDir(inst);
            return string.IsNullOrEmpty(d) ? null : Path.Combine(d, "resourcepacks");
        }

        public static string ShaderDir(ModMinecraft.McInstance inst)
        {
            string d = IndieDir(inst);
            return string.IsNullOrEmpty(d) ? null : Path.Combine(d, "shaderpacks");
        }

        private static string OptionsPath(ModMinecraft.McInstance inst)
        {
            string d = IndieDir(inst);
            return string.IsNullOrEmpty(d) ? null : Path.Combine(d, "options.txt");
        }

        private static Dictionary<string, string> ReadOptions(ModMinecraft.McInstance inst)
        {
            var map = new Dictionary<string, string>(StringComparer.Ordinal);
            string p = OptionsPath(inst);
            if (p == null || !File.Exists(p)) return map;
            try
            {
                foreach (string line in File.ReadAllLines(p, Encoding.UTF8))
                {
                    int idx = line == null ? -1 : line.IndexOf(':');
                    if (idx <= 0) continue;
                    map[line.Substring(0, idx)] = line.Substring(idx + 1);
                }
            }
            catch { }
            return map;
        }

        private static void WriteOption(ModMinecraft.McInstance inst, string key, string value)
        {
            string p = OptionsPath(inst);
            if (p == null) return;
            try
            {
                var lines = File.Exists(p) ? File.ReadAllLines(p, Encoding.UTF8).ToList() : new List<string>();
                int idx = lines.FindIndex(x => x != null && x.StartsWith(key + ":", StringComparison.Ordinal));
                string nl = key + ":" + (value ?? "");
                if (idx >= 0) lines[idx] = nl; else lines.Add(nl);
                string bak = p + ".kclbak";
                if (File.Exists(p) && !File.Exists(bak)) { try { File.Copy(p, bak, true); } catch { } }
                File.WriteAllLines(p, lines.ToArray(), new UTF8Encoding(false));
            }
            catch (Exception ex) { try { Boot.Log("write option: " + ex.Message); } catch { } }
        }

        public class PackEntry
        {
            public string Name = "";
            public bool IsDir;
            public bool Enabled;
            public long Size;
            public string FullPath = "";
        }

        public static List<PackEntry> ListResourcePacks(ModMinecraft.McInstance inst, bool includeDisabledFiles = true)
        {
            var list = new List<PackEntry>();
            string dir = ResourceDir(inst);
            if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) return list;
            var enabled = EnabledResourcePacks(inst);
            try
            {
                foreach (string p in Directory.GetFileSystemEntries(dir))
                {
                    string name = Path.GetFileName(p);
                    if (string.IsNullOrEmpty(name) || name.StartsWith(".")) continue;
                    bool isDir = Directory.Exists(p);
                    if (!isDir && !name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)) continue;
                    list.Add(new PackEntry
                    {
                        Name = name, IsDir = isDir, FullPath = p,
                        Enabled = enabled.Contains("file/" + name) || enabled.Contains(name),
                        Size = isDir ? KclUtil.DirSize(p) : (File.Exists(p) ? new FileInfo(p).Length : 0)
                    });
                }
            }
            catch { }
            return list.OrderByDescending(x => x.Enabled).ThenBy(x => x.Name, StringComparer.OrdinalIgnoreCase).ToList();
        }

        private static HashSet<string> EnabledResourcePacks(ModMinecraft.McInstance inst)
        {
            var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                string raw;
                if (!ReadOptions(inst).TryGetValue("resourcePacks", out raw) || string.IsNullOrWhiteSpace(raw)) return set;
                List<string> arr = null;
                try { arr = KclStore.Serializer.Deserialize<List<string>>(raw); } catch { }
                if (arr == null)
                {
                    arr = new List<string>();
                    foreach (string part in raw.Trim('[', ']', ' ').Split(','))
                    {
                        string s = part.Trim().Trim('"');
                        if (!string.IsNullOrEmpty(s)) arr.Add(s);
                    }
                }
                foreach (string s in arr) if (!string.IsNullOrEmpty(s)) set.Add(s);
            }
            catch { }
            return set;
        }

        public static bool ToggleResourcePack(ModMinecraft.McInstance inst, string name)
        {
            try
            {
                if (string.IsNullOrEmpty(name)) return false;
                var enabled = EnabledResourcePacks(inst);
                string id = "file/" + name;
                if (enabled.Contains(id)) { enabled.Remove(id); enabled.Remove(name); }
                else { enabled.Add(id); if (!enabled.Contains("vanilla")) enabled.Add("vanilla"); }
                var ordered = enabled.Where(x => x.Equals("vanilla", StringComparison.OrdinalIgnoreCase)).Concat(enabled.Where(x => !x.Equals("vanilla", StringComparison.OrdinalIgnoreCase))).ToList();
                WriteOption(inst, "resourcePacks", KclStore.Serializer.Serialize(ordered));
                return enabled.Contains(id);
            }
            catch { return false; }
        }

        public static string CurrentShaderPack(ModMinecraft.McInstance inst)
        {
            try
            {
                string raw;
                if (!ReadOptions(inst).TryGetValue("shaderPack", out raw) || string.IsNullOrWhiteSpace(raw)) return "";
                raw = raw.Trim();
                if (raw.Length >= 2 && raw[0] == '"' && raw[raw.Length - 1] == '"') raw = raw.Substring(1, raw.Length - 2);
                return raw.Replace("\\\"", "\"");
            }
            catch { return ""; }
        }

        public static void SetShaderPack(ModMinecraft.McInstance inst, string name)
        {
            try
            {
                string val = string.IsNullOrEmpty(name) ? "\"\"" : "\"" + name.Replace("\"", "\\\"") + "\"";
                WriteOption(inst, "shaderPack", val);
            }
            catch { }
        }

        public static List<PackEntry> ListShaderPacks(ModMinecraft.McInstance inst)
        {
            var list = new List<PackEntry>();
            string dir = ShaderDir(inst);
            if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) return list;
            string current = CurrentShaderPack(inst);
            try
            {
                foreach (string p in Directory.GetFileSystemEntries(dir))
                {
                    string name = Path.GetFileName(p);
                    if (string.IsNullOrEmpty(name) || name.StartsWith(".")) continue;
                    bool isDir = Directory.Exists(p);
                    if (!isDir && !name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)) continue;
                    list.Add(new PackEntry
                    {
                        Name = name, IsDir = isDir, FullPath = p,
                        Enabled = string.Equals(current, name, StringComparison.OrdinalIgnoreCase),
                        Size = isDir ? KclUtil.DirSize(p) : (File.Exists(p) ? new FileInfo(p).Length : 0)
                    });
                }
            }
            catch { }
            return list.OrderByDescending(x => x.Enabled).ThenBy(x => x.Name, StringComparer.OrdinalIgnoreCase).ToList();
        }

        public static bool ToggleShaderPack(ModMinecraft.McInstance inst, string name)
        {
            string cur = CurrentShaderPack(inst);
            if (string.Equals(cur, name, StringComparison.OrdinalIgnoreCase)) { SetShaderPack(inst, ""); return false; }
            SetShaderPack(inst, name);
            return true;
        }

        public static string ImportPackFile(ModMinecraft.McInstance inst, bool shader, string sourcePath)
        {
            try
            {
                if (inst == null || string.IsNullOrEmpty(sourcePath) || !File.Exists(sourcePath)) return null;
                string dir = shader ? ShaderDir(inst) : ResourceDir(inst);
                if (string.IsNullOrEmpty(dir)) return null;
                Directory.CreateDirectory(dir);
                string name = Path.GetFileName(sourcePath);
                if (!shader && !name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)) return null;
                if (shader && !name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) && !Directory.Exists(sourcePath)) return null;
                string dst = Path.Combine(dir, name);
                if (File.Exists(dst))
                {
                    string baseName = Path.GetFileNameWithoutExtension(name);
                    string ext = Path.GetExtension(name);
                    int n = 1;
                    do { dst = Path.Combine(dir, baseName + "_" + n + ext); n++; } while (File.Exists(dst));
                }
                File.Copy(sourcePath, dst, true);
                return dst;
            }
            catch (Exception ex) { try { Boot.Log("import pack: " + ex.Message); } catch { } return null; }
        }

        public static string ExportDir { get { return Path.Combine(KclStore.DataDir, "exports"); } }

        public static string ExportInstance(ModMinecraft.McInstance inst)
        {
            try
            {
                string indie = IndieDir(inst);
                if (string.IsNullOrEmpty(indie) || !Directory.Exists(indie)) return null;
                Directory.CreateDirectory(ExportDir);
                string safe = SafeName(inst.Name ?? "instance");
                string zip = Path.Combine(ExportDir, safe + "_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".zip");
                string tmp = zip + ".tmp";
                string[] files = { "options.txt", "optionsof.txt", "servers.dat" };
                string[] dirs = { "mods", "config", "resourcepacks", "shaderpacks" };
                using (var fs = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None))
                using (var za = new ZipArchive(fs, ZipArchiveMode.Create))
                {
                    var manifest = za.CreateEntry("kclpack.json");
                    using (var sw = new StreamWriter(manifest.Open(), new UTF8Encoding(false)))
                        sw.Write(KclStore.Serializer.Serialize(new Dictionary<string, object>
                        {
                            { "kclPack", true }, { "kind", "instance-export" }, { "instance", inst.Name ?? "" },
                            { "created", DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") }, { "by", "KCL PRO" }
                        }));
                    foreach (string f in files)
                    {
                        string p = Path.Combine(indie, f);
                        if (File.Exists(p)) { try { za.CreateEntryFromFile(p, f, CompressionLevel.Fastest); } catch { } }
                    }
                    foreach (string d in dirs)
                    {
                        string dp = Path.Combine(indie, d);
                        if (!Directory.Exists(dp)) continue;
                        AddDirectory(za, dp, d);
                    }
                }
                if (File.Exists(zip)) File.Delete(zip);
                File.Move(tmp, zip);
                return zip;
            }
            catch (Exception ex) { try { Boot.Log("export pack: " + ex.Message); } catch { } return null; }
        }

        private static void AddDirectory(ZipArchive za, string root, string prefix)
        {
            try
            {
                foreach (string f in Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories))
                {
                    string rel = f.Substring(root.TrimEnd('\\', '/').Length).TrimStart('\\', '/').Replace('\\', '/');
                    if (rel.EndsWith(".lock", StringComparison.OrdinalIgnoreCase)) continue;
                    try { za.CreateEntryFromFile(f, prefix.TrimEnd('/') + "/" + rel, CompressionLevel.Fastest); } catch { }
                }
            }
            catch { }
        }

        public static bool ImportModpack(ModMinecraft.McInstance inst, string zipPath, out string message)
        {
            message = "";
            try
            {
                string indie = IndieDir(inst);
                if (string.IsNullOrEmpty(indie) || string.IsNullOrEmpty(zipPath) || !File.Exists(zipPath)) { message = "未选择整合包文件或实例无效"; return false; }
                Directory.CreateDirectory(indie);
                int copied = 0, downloaded = 0, failed = 0;
                using (var za = ZipFile.OpenRead(zipPath))
                {
                    var indexEntry = za.GetEntry("modrinth.index.json");
                    if (indexEntry != null)
                    {
                        // Modrinth .mrpack：先解压 overrides，再按索引下载 mods
                        foreach (var e in za.Entries)
                        {
                            if (string.IsNullOrEmpty(e.Name)) continue;
                            if (!e.FullName.StartsWith("overrides/", StringComparison.OrdinalIgnoreCase)) continue;
                            string rel = e.FullName.Substring("overrides/".Length);
                            if (!SafeExtract(indie, rel, e)) continue;
                            copied++;
                        }
                        string json;
                        using (var sr = new StreamReader(indexEntry.Open(), Encoding.UTF8)) json = sr.ReadToEnd();
                        var root = KclStore.Serializer.Deserialize<Dictionary<string, object>>(json);
                        object filesObj;
                        var arr = root != null && root.TryGetValue("files", out filesObj) ? filesObj as object[] : null;
                        if (arr != null)
                        {
                            foreach (object fo in arr)
                            {
                                var fd = fo as Dictionary<string, object>;
                                if (fd == null) continue;
                                string rel = FeatureNet.GetString(fd, "path").Replace('/', Path.DirectorySeparatorChar);
                                if (string.IsNullOrEmpty(rel) || rel.Contains("..")) continue;
                                object dlObj;
                                var dls = fd.TryGetValue("downloads", out dlObj) ? dlObj as object[] : null;
                                if (dls == null || dls.Length == 0) continue;
                                string url = Convert.ToString(dls[0]);
                                string dst = Path.Combine(indie, rel);
                                if (!Path.GetFullPath(dst).StartsWith(Path.GetFullPath(indie).TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase)) continue;
                                Directory.CreateDirectory(Path.GetDirectoryName(dst));
                                bool ok = false;
                                foreach (object d in dls)
                                {
                                    try
                                    {
                                        string u = Convert.ToString(d);
                                        byte[] data = FeatureNet.Http.GetByteArrayAsync(u).GetAwaiter().GetResult();
                                        File.WriteAllBytes(dst, data);
                                        ok = true; break;
                                    }
                                    catch { }
                                }
                                if (ok) downloaded++; else failed++;
                            }
                        }
                        message = "已导入 Modrinth 整合包：额外文件 " + copied + " 个，下载 Mod " + downloaded + " 个" + (failed > 0 ? "，失败 " + failed + " 个（可稍后重试）" : "");
                        return downloaded > 0 || copied > 0;
                    }

                    // 普通 KCL 整合包 / 实例压缩包：只解压允许的目录与文件
                    string[] allowDirs = { "mods/", "config/", "resourcepacks/", "shaderpacks/" };
                    string[] allowFiles = { "options.txt", "optionsof.txt", "servers.dat" };
                    foreach (var e in za.Entries)
                    {
                        if (string.IsNullOrEmpty(e.Name)) continue;
                        string name = e.FullName.Replace('\\', '/').TrimStart('/');
                        bool okDir = allowDirs.Any(d => name.StartsWith(d, StringComparison.OrdinalIgnoreCase));
                        bool okFile = allowFiles.Any(f => name.Equals(f, StringComparison.OrdinalIgnoreCase));
                        if (!okDir && !okFile) continue;
                        if (SafeExtract(indie, name, e)) copied++;
                    }
                }
                if (copied == 0) { message = "压缩包里没有找到 mods/、config/ 或 options.txt，可能不是整合包"; return false; }
                message = "已导入整合包，共写入 " + copied + " 个文件（重启游戏生效）";
                return true;
            }
            catch (Exception ex)
            {
                message = "导入失败：" + KclUtil.CleanError(ex);
                try { Boot.Log("import modpack: " + ex.Message); } catch { }
                return false;
            }
        }

        private static bool SafeExtract(string indie, string rel, ZipArchiveEntry e)
        {
            try
            {
                if (string.IsNullOrEmpty(rel)) return false;
                string baseFull = Path.GetFullPath(indie).TrimEnd('\\') + "\\";
                string full = Path.GetFullPath(Path.Combine(indie, rel.Replace('/', '\\')));
                if (!full.StartsWith(baseFull, StringComparison.OrdinalIgnoreCase)) return false;
                Directory.CreateDirectory(Path.GetDirectoryName(full));
                e.ExtractToFile(full, true);
                return true;
            }
            catch { return false; }
        }

        private static string SafeName(string name)
        {
            foreach (char c in Path.GetInvalidFileNameChars()) name = name.Replace(c, '_');
            name = name.Trim().Trim('.');
            if (name.Length > 40) name = name.Substring(0, 40);
            return string.IsNullOrEmpty(name) ? "instance" : name;
        }
    }

    // ====================================================================== Mod 联网更新检查（Modrinth）

    internal class ModUpdateInfo
    {
        public string ModName = "";
        public string FileName = "";
        public string FilePath = "";
        public string CurrentVersion = "";
        public string LatestVersion = "";
        public string NewFileName = "";
        public string DownloadUrl = "";
        public string ProjectId = "";
        public long FileSize;
    }

    internal static class ModUpdater
    {
        public static List<ModHealth.ModFileInfo> FindCrashSuspects(ModMinecraft.McInstance inst, CrashAnalyzer.Result res)
        {
            var suspects = new List<ModHealth.ModFileInfo>();
            try
            {
                if (inst == null || res == null || string.IsNullOrEmpty(res.FilePath) || !File.Exists(res.FilePath)) return suspects;
                string text;
                using (var fs = new FileStream(res.FilePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                {
                    if (fs.Length > 512 * 1024) fs.Seek(-512 * 1024, SeekOrigin.End);
                    using (var sr = new StreamReader(fs, Encoding.UTF8, true)) text = sr.ReadToEnd().ToLowerInvariant();
                }
                var scan = ModHealth.Scan(inst);
                foreach (var m in scan.Mods)
                {
                    if (m == null || !m.Enabled) continue;
                    string baseName = Path.GetFileNameWithoutExtension(m.FileName ?? "").ToLowerInvariant();
                    string name = (m.Name ?? "").ToLowerInvariant();
                    string id = (m.ModId ?? "").ToLowerInvariant();
                    bool hit = (!string.IsNullOrEmpty(id) && id.Length >= 3 && text.Contains(id))
                        || (!string.IsNullOrEmpty(name) && name.Length >= 4 && text.Contains(name))
                        || (!string.IsNullOrEmpty(baseName) && baseName.Length >= 5 && text.Contains(baseName));
                    if (hit) suspects.Add(m);
                    if (suspects.Count >= 6) break;
                }
            }
            catch { }
            return suspects;
        }

        public static int DisableMods(List<ModHealth.ModFileInfo> mods)
        {
            int n = 0;
            if (mods == null) return 0;
            foreach (var m in mods)
            {
                try
                {
                    if (m == null || string.IsNullOrEmpty(m.FullPath) || !File.Exists(m.FullPath)) continue;
                    if (!m.FullPath.EndsWith(".jar", StringComparison.OrdinalIgnoreCase)) continue;
                    string dst = m.FullPath + ".disabled";
                    if (File.Exists(dst)) File.Delete(dst);
                    File.Move(m.FullPath, dst);
                    n++;
                }
                catch { }
            }
            return n;
        }

        public static bool IsMrpackModFile(string fileName)
        {
            if (string.IsNullOrEmpty(fileName)) return false;
            string f = fileName.ToLowerInvariant();
            return f.EndsWith(".jar") || f.EndsWith(".jar.disabled");
        }

        public static List<ModUpdateInfo> Check(ModMinecraft.McInstance inst, out string error)
        {
            error = "";
            var result = new List<ModUpdateInfo>();
            try
            {
                var scan = ModHealth.Scan(inst);
                if (scan == null || scan.Mods == null || scan.Mods.Count == 0) return result;
                string mc = "";
                string loader = "";
                try
                {
                    if (inst.Version != null)
                    {
                        mc = inst.Version.VanillaName ?? "";
                        if (!string.IsNullOrEmpty(inst.Version.Fabric)) loader = "fabric";
                        else if (!string.IsNullOrEmpty(inst.Version.NeoForge)) loader = "neoforge";
                        else if (!string.IsNullOrEmpty(inst.Version.Forge)) loader = "forge";
                    }
                }
                catch { }
                if (string.IsNullOrEmpty(mc)) mc = DetectMcVersion(inst.Name ?? "");

                var sem = new SemaphoreSlim(6);
                var tasks = new List<Task<ModUpdateInfo>>();
                foreach (var mod in scan.Mods.ToList())
                {
                    if (mod == null || string.IsNullOrEmpty(mod.FullPath) || !File.Exists(mod.FullPath)) continue;
                    string path = mod.FullPath; string name = mod.Name; string ver = mod.Version; string fname = mod.FileName;
                    tasks.Add(Task.Run(async () =>
                    {
                        await sem.WaitAsync().ConfigureAwait(false);
                        try { return await CheckOne(path, name, ver, fname, mc, loader).ConfigureAwait(false); }
                        catch { return null; }
                        finally { sem.Release(); }
                    }));
                }
                var all = Task.WhenAll(tasks).GetAwaiter().GetResult();
                foreach (var u in all) if (u != null) result.Add(u);
            }
            catch (Exception ex) { error = KclUtil.CleanError(ex); }
            return result.OrderBy(x => x.ModName, StringComparer.OrdinalIgnoreCase).ToList();
        }

        private static string DetectMcVersion(string name)
        {
            if (string.IsNullOrEmpty(name)) return "";
            var m = System.Text.RegularExpressions.Regex.Match(name, @"1\.\d+(?:\.\d+)?");
            return m.Success ? m.Value : "";
        }

        private static async Task<ModUpdateInfo> CheckOne(string fullPath, string modName, string currentVer, string fileName, string mc, string loader)
        {
            string sha1;
            using (var sha = SHA1.Create())
            using (var fs = new FileStream(fullPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                sha1 = BitConverter.ToString(sha.ComputeHash(fs)).Replace("-", "").ToLowerInvariant();

            HttpResponseMessage resp;
            try { resp = await FeatureNet.Http.GetAsync("https://api.modrinth.com/v2/version_file/" + sha1 + "?algorithm=sha1").ConfigureAwait(false); }
            catch { return null; }
            if (!resp.IsSuccessStatusCode) return null;
            string body = await resp.Content.ReadAsStringAsync().ConfigureAwait(false);
            var vd = KclStore.Serializer.Deserialize<Dictionary<string, object>>(body);
            if (vd == null) return null;
            string projectId = FeatureNet.GetString(vd, "project_id");
            string currentNumber = FeatureNet.GetString(vd, "version_number", currentVer);
            if (string.IsNullOrEmpty(projectId)) return null;

            try { resp = await FeatureNet.Http.GetAsync("https://api.modrinth.com/v2/project/" + projectId + "/version").ConfigureAwait(false); }
            catch { return null; }
            if (!resp.IsSuccessStatusCode) return null;
            body = await resp.Content.ReadAsStringAsync().ConfigureAwait(false);
            var arr = KclStore.Serializer.Deserialize<object[]>(body) ?? new object[0];

            Dictionary<string, object> best = null;
            foreach (object o in arr)
            {
                var v = o as Dictionary<string, object>;
                if (v == null) continue;
                if (!string.IsNullOrEmpty(mc) && !ArrayContains(v, "game_versions", mc)) continue;
                if (!string.IsNullOrEmpty(loader) && !ArrayContains(v, "loaders", loader)) continue;
                string vt = FeatureNet.GetString(v, "version_type");
                if (best == null || (vt == "release" && FeatureNet.GetString(best, "version_type") != "release")) best = v;
                if (vt == "release") break;
            }
            if (best == null) return null;
            string latestNumber = FeatureNet.GetString(best, "version_number");
            string latestId = FeatureNet.GetString(best, "id");
            if (string.IsNullOrEmpty(latestNumber) || latestNumber == currentNumber) return null;
            // 同一个版本号不提示；如果版本号不同，再核对当前版本是否已是最新 id
            if (!string.IsNullOrEmpty(latestId) && latestId == FeatureNet.GetString(vd, "id")) return null;

            var files = best.ContainsKey("files") ? best["files"] as object[] : null;
            if (files == null || files.Length == 0) return null;
            Dictionary<string, object> pick = null;
            foreach (object fo in files)
            {
                var fd = fo as Dictionary<string, object>;
                if (fd == null) continue;
                object prim;
                if (pick == null || (fd.TryGetValue("primary", out prim) && prim is bool && (bool)prim)) pick = fd;
            }
            if (pick == null) return null;
            string url = FeatureNet.GetString(pick, "url");
            string newName = FeatureNet.GetString(pick, "filename");
            if (string.IsNullOrEmpty(url) || string.IsNullOrEmpty(newName)) return null;
            return new ModUpdateInfo
            {
                ModName = string.IsNullOrEmpty(modName) ? Path.GetFileNameWithoutExtension(fileName ?? "") : modName,
                FileName = fileName ?? "", FilePath = fullPath, CurrentVersion = currentNumber,
                LatestVersion = latestNumber, NewFileName = newName, DownloadUrl = url, ProjectId = projectId,
                FileSize = pick.ContainsKey("size") ? FeatureNet.GetInt(pick["size"], 0) : 0
            };
        }

        private static bool ArrayContains(Dictionary<string, object> d, string key, string value)
        {
            object o;
            var arr = d.TryGetValue(key, out o) ? o as object[] : null;
            if (arr != null) return arr.Any(x => string.Equals(Convert.ToString(x), value, StringComparison.OrdinalIgnoreCase));
            return false;
        }

        public static bool DownloadAndInstall(ModUpdateInfo upd, out string error)
        {
            error = "";
            try
            {
                if (upd == null || string.IsNullOrEmpty(upd.DownloadUrl)) { error = "更新信息无效"; return false; }
                string modsDir = Path.GetDirectoryName(upd.FilePath);
                if (string.IsNullOrEmpty(modsDir) || !Directory.Exists(modsDir)) { error = "找不到 mods 目录"; return false; }
                string tmp = Path.Combine(KclStore.DataDir, "mod_update.tmp");
                Directory.CreateDirectory(KclStore.DataDir);
                byte[] data = FeatureNet.Http.GetByteArrayAsync(upd.DownloadUrl).GetAwaiter().GetResult();
                if (data == null || data.Length == 0) { error = "下载内容为空"; return false; }
                File.WriteAllBytes(tmp, data);
                string dst = Path.Combine(modsDir, upd.NewFileName ?? upd.FileName);
                // 旧版改名为 .old（Minecraft 不会加载 .old）
                if (File.Exists(upd.FilePath))
                {
                    string old = upd.FilePath + ".old";
                    if (File.Exists(old)) File.Delete(old);
                    File.Move(upd.FilePath, old);
                }
                if (File.Exists(dst) && !string.Equals(dst, upd.FilePath, StringComparison.OrdinalIgnoreCase)) File.Delete(dst);
                File.Move(tmp, dst);
                return true;
            }
            catch (Exception ex) { error = KclUtil.CleanError(ex); return false; }
        }
    }

    // ====================================================================== 实例级备份中心

    internal class InstanceBackupInfo
    {
        public string ZipPath = "";
        public string InstanceName = "";
        public DateTime CreatedUtc;
        public long Size;
        public bool IncludeMods;
        public string Note = "";
    }

    internal static class BackupCenter
    {
        private static DateTime _lastAuto = DateTime.MinValue;
        private static readonly object _gate = new object();

        public static string Dir { get { return Path.Combine(KclStore.DataDir, "instance_backups"); } }

        public static void AutoBeforeLaunchAsync(ModMinecraft.McInstance inst)
        {
            if (!KclStore.GetBool("AutoInstanceBackup", true) || inst == null) return;
            try { Task.Run(() => AutoBeforeLaunch(inst)); } catch { }
        }

        private static void AutoBeforeLaunch(ModMinecraft.McInstance inst)
        {
            try
            {
                lock (_gate)
                {
                    if ((DateTime.UtcNow - _lastAuto).TotalMinutes < 20) return;
                    _lastAuto = DateTime.UtcNow;
                }
                string z = Create(inst, false, false, "启动前自动备份");
                if (!string.IsNullOrEmpty(z))
                {
                    int keep = Math.Max(1, KclStore.GetInt("InstanceBackupKeep", 3));
                    var list = List().Where(x => x.Note != null && x.Note.StartsWith("启动前自动备份", StringComparison.Ordinal)).ToList();
                    for (int i = keep; i < list.Count; i++) Delete(list[i]);
                }
            }
            catch (Exception ex) { try { Boot.Log("auto instance backup: " + ex.Message); } catch { } }
        }

        public static string Create(ModMinecraft.McInstance inst, bool includeMods, bool includeSaves, string note)
        {
            try
            {
                string indie = PackManager.IndieDir(inst);
                if (string.IsNullOrEmpty(indie) || !Directory.Exists(indie)) return null;
                Directory.CreateDirectory(Dir);
                string safe = SafeName(inst.Name ?? "instance");
                string stamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");
                string zip = Path.Combine(Dir, stamp + "_" + safe + (includeMods ? "_full" : "_config") + ".zip");
                int n = 1;
                while (File.Exists(zip)) { n++; zip = Path.Combine(Dir, stamp + "_" + n + "_" + safe + ".zip"); }
                string tmp = zip + ".tmp";
                string[] files = { "options.txt", "optionsof.txt", "servers.dat", "servers.dat_old", "realms_persistence.json" };
                var dirs = new List<string>();
                if (includeMods) dirs.Add("mods");
                dirs.Add("config");
                dirs.Add("resourcepacks");
                dirs.Add("shaderpacks");
                if (includeSaves) dirs.Add("saves");
                using (var fs = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None))
                using (var za = new ZipArchive(fs, ZipArchiveMode.Create))
                {
                    foreach (string f in files)
                    {
                        string p = Path.Combine(indie, f);
                        if (File.Exists(p)) { try { za.CreateEntryFromFile(p, f, CompressionLevel.Fastest); } catch { } }
                    }
                    foreach (string d in dirs)
                    {
                        string dp = Path.Combine(indie, d);
                        if (!Directory.Exists(dp)) continue;
                        AddDir(za, dp, d);
                    }
                }
                if (File.Exists(zip)) File.Delete(zip);
                File.Move(tmp, zip);
                var info = new InstanceBackupInfo
                {
                    ZipPath = zip, InstanceName = inst.Name ?? "",
                    CreatedUtc = DateTime.UtcNow, Size = new FileInfo(zip).Length,
                    IncludeMods = includeMods, Note = note ?? ""
                };
                KclStore.WriteJson(zip + ".json", info);
                return zip;
            }
            catch (Exception ex) { try { Boot.Log("backup instance: " + ex.Message); } catch { } return null; }
        }

        private static void AddDir(ZipArchive za, string root, string prefix)
        {
            try
            {
                foreach (string f in Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories))
                {
                    string rel = f.Substring(root.TrimEnd('\\', '/').Length).TrimStart('\\', '/').Replace('\\', '/');
                    if (rel.EndsWith(".lock", StringComparison.OrdinalIgnoreCase) || rel.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase)) continue;
                    try { za.CreateEntryFromFile(f, prefix.TrimEnd('/') + "/" + rel, CompressionLevel.Fastest); } catch { }
                }
            }
            catch { }
        }

        public static List<InstanceBackupInfo> List()
        {
            var res = new List<InstanceBackupInfo>();
            try
            {
                if (!Directory.Exists(Dir)) return res;
                foreach (string z in Directory.GetFiles(Dir, "*.zip"))
                {
                    InstanceBackupInfo i = null;
                    try { i = KclStore.ReadJson<InstanceBackupInfo>(z + ".json", null); } catch { }
                    if (i == null) i = new InstanceBackupInfo { ZipPath = z, InstanceName = "", CreatedUtc = File.GetLastWriteTimeUtc(z), Size = new FileInfo(z).Length };
                    i.ZipPath = z;
                    if (i.Size <= 0) { try { i.Size = new FileInfo(z).Length; } catch { } }
                    res.Add(i);
                }
            }
            catch { }
            return res.OrderByDescending(x => x.CreatedUtc).ToList();
        }

        public static void Delete(InstanceBackupInfo b)
        {
            try
            {
                if (b == null) return;
                if (File.Exists(b.ZipPath)) File.Delete(b.ZipPath);
                if (File.Exists(b.ZipPath + ".json")) File.Delete(b.ZipPath + ".json");
            }
            catch { }
        }

        /// <summary>恢复实例备份：先自动备份当前配置，再解压覆盖 mods/config/options 等。</summary>
        public static bool Restore(InstanceBackupInfo b, ModMinecraft.McInstance inst, out string message)
        {
            message = "";
            try
            {
                if (b == null || !File.Exists(b.ZipPath) || inst == null) { message = "备份文件不存在"; return false; }
                string indie = PackManager.IndieDir(inst);
                if (string.IsNullOrEmpty(indie)) { message = "当前实例目录无效"; return false; }
                Create(inst, b.IncludeMods, false, "恢复前自动备份");
                int count = 0;
                string baseFull = Path.GetFullPath(indie).TrimEnd('\\') + "\\";
                using (var za = ZipFile.OpenRead(b.ZipPath))
                {
                    foreach (var e in za.Entries)
                    {
                        if (string.IsNullOrEmpty(e.Name)) continue;
                        string full = Path.GetFullPath(Path.Combine(indie, e.FullName.Replace('/', '\\')));
                        if (!full.StartsWith(baseFull, StringComparison.OrdinalIgnoreCase)) continue;
                        Directory.CreateDirectory(Path.GetDirectoryName(full));
                        e.ExtractToFile(full, true);
                        count++;
                    }
                }
                message = "已恢复 " + count + " 个文件（重启游戏生效）";
                return true;
            }
            catch (Exception ex) { message = "恢复失败：" + KclUtil.CleanError(ex); return false; }
        }

        private static string SafeName(string name)
        {
            foreach (char c in Path.GetInvalidFileNameChars()) name = name.Replace(c, '_');
            name = name.Trim().Trim('.');
            if (name.Length > 32) name = name.Substring(0, 32);
            return string.IsNullOrEmpty(name) ? "instance" : name;
        }
    }

    // ====================================================================== 下载源测速

    internal class MirrorInfo
    {
        public string Id = "";
        public string Name = "";
        public string Url = "";
        public string Desc = "";
        public long Ms = -1;
        public bool Ok;
        public string Error = "";
        public int ApplySource = -1;
    }

    internal static class MirrorTuner
    {
        public static List<MirrorInfo> Mirrors()
        {
            return new List<MirrorInfo>
            {
                new MirrorInfo { Id = "bmclapi", Name = "BMCLAPI 镜像（MC 版本/资源）", Url = "https://bmclapi2.bangbang93.com/", Desc = "国内镜像，适合大陆网络下载版本与基础资源", ApplySource = 1 },
                new MirrorInfo { Id = "mojang", Name = "Mojang 官方源", Url = "https://piston-meta.mojang.com/", Desc = "官方版本清单与资源", ApplySource = 0 },
                new MirrorInfo { Id = "mcim", Name = "MCIM 社区镜像", Url = "https://mod.mcimirror.top/", Desc = "Modrinth 等社区资源加速镜像", ApplySource = 2 },
                new MirrorInfo { Id = "modrinth", Name = "Modrinth 官方源", Url = "https://api.modrinth.com/", Desc = "Mod 联网更新 / 搜索默认接口", ApplySource = -1 }
            };
        }

        public static string Preferred { get { return KclStore.GetString("PreferredDownloadMirror", ""); } }

        public static List<MirrorInfo> TestAll()
        {
            var list = Mirrors();
            var tasks = list.Select(m => Task.Run(() => { Probe(m); })).ToArray();
            try { Task.WaitAll(tasks, 8000); } catch { }
            return list.OrderBy(m => m.Ok ? 0 : 1).ThenBy(m => m.Ms < 0 ? long.MaxValue : m.Ms).ToList();
        }

        private static async Task Probe(MirrorInfo m)
        {
            var sw = Stopwatch.StartNew();
            try
            {
                using (var cts = new CancellationTokenSource(4500))
                using (var req = new HttpRequestMessage(HttpMethod.Get, m.Url))
                {
                    req.Headers.TryAddWithoutValidation("User-Agent", "KCLPro/1.3.0");
                    using (var resp = await FeatureNet.Http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, cts.Token).ConfigureAwait(false))
                    {
                        m.Ok = true;
                        m.Ms = sw.ElapsedMilliseconds;
                        if (!resp.IsSuccessStatusCode && m.Ms < 5) m.Ms = 5;
                    }
                }
            }
            catch (Exception ex)
            {
                m.Ok = false;
                m.Ms = sw.ElapsedMilliseconds;
                m.Error = ex is OperationCanceledException ? "超时" : KclUtil.CleanError(ex);
            }
        }

        /// <summary>应用优先源：同步写入 PCL 原生的下载源 / 版本列表源 / 社区资源来源。</summary>
        public static void Apply(MirrorInfo m, out string message)
        {
            message = "";
            try
            {
                if (m == null) { message = "无效的下载源"; return; }
                KclStore.Set("PreferredDownloadMirror", m.Id);
                int val = m.ApplySource;
                if (val == 1)
                {
                    try { Settings.Set("ToolDownloadSource", (object)1, (McInstance)null); } catch { }
                    try { Settings.Set("ToolDownloadVersion", (object)1, (McInstance)null); } catch { }
                    message = "已设为优先源：BMCLAPI（PCL 版本/基础资源下载源已切换为镜像）";
                }
                else if (val == 0)
                {
                    try { Settings.Set("ToolDownloadSource", (object)0, (McInstance)null); } catch { }
                    try { Settings.Set("ToolDownloadVersion", (object)0, (McInstance)null); } catch { }
                    message = "已设为优先源：Mojang 官方";
                }
                else if (val == 2)
                {
                    try { Settings.Set("ToolDownloadMod", (object)1, (McInstance)null); } catch { }
                    message = "已设为优先源：MCIM 社区镜像（PCL 社区资源来源已切换为镜像）";
                }
                else
                {
                    try { Settings.Set("ToolDownloadMod", (object)0, (McInstance)null); } catch { }
                    message = "已设为优先源：Modrinth 官方";
                }
            }
            catch (Exception ex) { message = "应用失败：" + KclUtil.CleanError(ex); }
        }
    }

    // ====================================================================== 启动耗时统计

    internal class LaunchRecord
    {
        public string InstanceName = "";
        public string Time = "";
        public long StartToJavaMs = -1;
        public bool Ok;
        public string Note = "";
    }

    internal static class LaunchTimeline
    {
        private static string FilePath { get { return Path.Combine(KclStore.DataDir, "launch_timings.json"); } }

        public static List<LaunchRecord> List()
        {
            var l = KclStore.ReadJson<List<LaunchRecord>>(FilePath, new List<LaunchRecord>());
            return l ?? new List<LaunchRecord>();
        }

        private static void Add(LaunchRecord r)
        {
            try
            {
                var l = List();
                l.Insert(0, r);
                if (l.Count > 40) l = l.Take(40).ToList();
                KclStore.WriteJson(FilePath, l);
            }
            catch { }
        }

        private static HashSet<int> JavaPids()
        {
            var set = new HashSet<int>();
            try
            {
                foreach (string name in new[] { "java", "javaw" })
                    foreach (var p in Process.GetProcessesByName(name)) { try { set.Add(p.Id); p.Dispose(); } catch { } }
            }
            catch { }
            return set;
        }

        /// <summary>启动时调用：后台等待新的 java/javaw 进程出现，记录点击启动到进程创建的耗时。</summary>
        public static void BeginLaunch(ModMinecraft.McInstance inst, string mode)
        {
            try
            {
                string name = inst != null ? (inst.Name ?? "") : "";
                var before = JavaPids();
                var sw = Stopwatch.StartNew();
                Task.Run(async () =>
                {
                    while (sw.ElapsedMilliseconds < 90000)
                    {
                        await Task.Delay(300).ConfigureAwait(false);
                        try
                        {
                            foreach (string pname in new[] { "java", "javaw" })
                            {
                                foreach (var p in Process.GetProcessesByName(pname))
                                {
                                    try
                                    {
                                        if (!before.Contains(p.Id))
                                        {
                                            Add(new LaunchRecord
                                            {
                                                InstanceName = name, Time = DateTime.Now.ToString("MM-dd HH:mm:ss"),
                                                StartToJavaMs = sw.ElapsedMilliseconds, Ok = true, Note = mode ?? ""
                                            });
                                            return;
                                        }
                                    }
                                    catch { }
                                    finally { try { p.Dispose(); } catch { } }
                                }
                            }
                        }
                        catch { }
                    }
                    Add(new LaunchRecord
                    {
                        InstanceName = name, Time = DateTime.Now.ToString("MM-dd HH:mm:ss"),
                        StartToJavaMs = -1, Ok = false, Note = (mode ?? "") + " · 90 秒内未检测到 Java 进程"
                    });
                });
            }
            catch { }
        }
    }

    // ====================================================================== 卡顿原因定位

    internal class PerfReport
    {
        public string LogPath = "";
        public DateTime LogTime = DateTime.MinValue;
        public string Level = "good";
        public string Title = "";
        public string Summary = "";
        public List<string> Advices = new List<string>();
        public int LagCount;
        public long MaxLagMs;
        public int ErrorCount;
    }

    internal static class PerfDoctor
    {
        public static PerfReport Diagnose(ModMinecraft.McInstance inst)
        {
            var r = new PerfReport();
            try
            {
                string log = FindLatestLog(inst);
                if (string.IsNullOrEmpty(log) || !File.Exists(log))
                {
                    r.Level = "info"; r.Title = "没有找到游戏日志";
                    r.Summary = "请先启动一次游戏，让 PCL 生成 logs/latest.log 后再来诊断。";
                    return r;
                }
                r.LogPath = log;
                r.LogTime = File.GetLastWriteTime(log);
                string text;
                using (var fs = new FileStream(log, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                {
                    if (fs.Length > 2 * 1024 * 1024) fs.Seek(-2 * 1024 * 1024, SeekOrigin.End);
                    using (var sr = new StreamReader(fs, Encoding.UTF8, true)) text = sr.ReadToEnd();
                }
                foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(text, @"Can't keep up!.*?Running\s+(\d+)\s+ms behind"))
                {
                    r.LagCount++;
                    long ms;
                    if (long.TryParse(m.Groups[1].Value, out ms) && ms > r.MaxLagMs) r.MaxLagMs = ms;
                }
                foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(text, @"tick took\s+(\d+)\s*ms", System.Text.RegularExpressions.RegexOptions.IgnoreCase))
                {
                    long ms;
                    if (long.TryParse(m.Groups[1].Value, out ms) && ms > r.MaxLagMs) r.MaxLagMs = ms;
                }
                r.ErrorCount = System.Text.RegularExpressions.Regex.Matches(text, @"\b(ERROR|FATAL)\b").Count;
                bool oom = System.Text.RegularExpressions.Regex.IsMatch(text, @"OutOfMemoryError|Java heap space", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
                bool gl = System.Text.RegularExpressions.Regex.IsMatch(text, @"OpenGL.*(error|fail)|GLFW.*(error|fail)|LWJGL.*(error|fail)", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
                bool highLag = r.MaxLagMs >= 50 || r.LagCount >= 3;
                if (oom)
                {
                    r.Level = "bad"; r.Title = "内存不足导致卡顿 / 崩溃";
                    r.Summary = "日志里出现 OutOfMemoryError，游戏堆内存不足会让世界加载后频繁卡死。";
                    r.Advices.Add("在「启动与内存」给该实例增加 2–4 GB 内存");
                    r.Advices.Add("关闭浏览器等占内存程序，或降低视距/关闭高开销光影");
                }
                else if (highLag)
                {
                    r.Level = "warn"; r.Title = "服务端/客户端 Tick 掉帧";
                    r.Summary = "检测到 " + r.LagCount + " 次「Can't keep up」，最大落后 " + r.MaxLagMs + " ms。常见于实体/方块过多、Mod 生成过密或内存偏小。";
                    r.Advices.Add("把渲染距离、模拟距离调到 8–12 区块");
                    r.Advices.Add("检查是否装了较多世界生成/实体类 Mod（如大型整合包）");
                    r.Advices.Add("在「启动与内存」给实例提高内存并套用 G1GC 推荐参数");
                }
                else if (gl)
                {
                    r.Level = "warn"; r.Title = "渲染 / OpenGL 警告";
                    r.Summary = "日志中出现 OpenGL / GLFW / LWJGL 警告或错误，画面卡顿可能来自显卡驱动或光影。";
                    r.Advices.Add("更新显卡驱动，并在系统图形设置里给 Java 指定独显");
                    r.Advices.Add("临时关闭光影或渲染优化 Mod（Sodium/Iris/OptiFine）排查");
                }
                else if (r.ErrorCount > 0)
                {
                    r.Level = "info"; r.Title = "日志有少量错误，但未发现明显卡顿";
                    r.Summary = "发现 " + r.ErrorCount + " 条 ERROR/FATAL 日志，没有检测到 Tick 掉帧或内存不足；可到「启动诊断」查看崩溃分析。";
                    r.Advices.Add("若进游戏才卡，尝试降低视距或关闭光影后再对比");
                    r.Advices.Add("检查任务管理器里 GPU / CPU 占用是否已满");
                }
                else
                {
                    r.Level = "good"; r.Title = "未发现卡顿线索";
                    r.Summary = "最近一次日志中没有 Tick 掉帧、内存不足或渲染异常，运行状态良好。";
                    r.Advices.Add("如果联机延迟高，请用「收藏服务器」测试服务器延迟");
                }
                return r;
            }
            catch (Exception ex)
            {
                r.Level = "warn"; r.Title = "分析失败"; r.Summary = KclUtil.CleanError(ex); return r;
            }
        }

        private static string FindLatestLog(ModMinecraft.McInstance inst)
        {
            var candidates = new List<string>();
            try { if (inst != null && !string.IsNullOrEmpty(inst.PathIndie)) candidates.Add(Path.Combine(inst.PathIndie, "logs", "latest.log")); } catch { }
            try { if (inst != null && !string.IsNullOrEmpty(inst.PathVersion)) candidates.Add(Path.Combine(inst.PathVersion, "logs", "latest.log")); } catch { }
            try { candidates.Add(Path.Combine(KclStore.BaseDir, "logs", "latest.log")); } catch { }
            string best = null; DateTime bt = DateTime.MinValue;
            foreach (string p in candidates.Distinct(StringComparer.OrdinalIgnoreCase))
            {
                try { if (File.Exists(p)) { var t = File.GetLastWriteTime(p); if (best == null || t > bt) { best = p; bt = t; } } } catch { }
            }
            return best;
        }
    }

    // ====================================================================== 存档参数编辑（level.dat 固定长度整数标签）

    internal static class SaveParamEditor
    {
        public static string[] DifficultyNames = { "和平", "简单", "普通", "困难" };
        public static string[] GameModeNames = { "生存", "创造", "冒险", "旁观" };

        public static bool TryGetParams(string worldPath, out int difficulty, out int gameMode)
        {
            difficulty = -1; gameMode = -1;
            try
            {
                string lv = Path.Combine(worldPath ?? "", "level.dat");
                if (!File.Exists(lv)) return false;
                byte[] raw = ReadLevel(lv);
                if (raw == null) return false;
                int? d = FindInt(raw, "Difficulty");
                int? g = FindInt(raw, "GameType");
                if (d.HasValue) difficulty = d.Value;
                if (g.HasValue) gameMode = g.Value;
                return d.HasValue || g.HasValue;
            }
            catch { return false; }
        }

        public static bool SetParam(string worldPath, string tagName, int value)
        {
            try
            {
                string lv = Path.Combine(worldPath ?? "", "level.dat");
                if (!File.Exists(lv)) return false;
                byte[] raw = ReadLevel(lv);
                if (raw == null) return false;
                byte[] name = Encoding.UTF8.GetBytes(tagName);
                int pos = FindIntOffset(raw, name);
                if (pos < 0) return false;
                raw[pos + 0] = (byte)((value >> 24) & 0xFF);
                raw[pos + 1] = (byte)((value >> 16) & 0xFF);
                raw[pos + 2] = (byte)((value >> 8) & 0xFF);
                raw[pos + 3] = (byte)(value & 0xFF);
                string bak = lv + ".kclbak";
                try { if (!File.Exists(bak)) File.Copy(lv, bak, true); } catch { }
                using (var fs = new FileStream(lv, FileMode.Create, FileAccess.Write, FileShare.None))
                using (var gz = new GZipStream(fs, CompressionMode.Compress))
                    gz.Write(raw, 0, raw.Length);
                return true;
            }
            catch { return false; }
        }

        private static byte[] ReadLevel(string lv)
        {
            using (var fs = new FileStream(lv, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            using (var gz = new GZipStream(fs, CompressionMode.Decompress))
            using (var ms = new MemoryStream())
            {
                gz.CopyTo(ms);
                return ms.ToArray();
            }
        }

        private static int? FindInt(byte[] raw, string name)
        {
            int off = FindIntOffset(raw, Encoding.UTF8.GetBytes(name));
            if (off < 0) return null;
            int v = ((raw[off] & 0xFF) << 24) | ((raw[off + 1] & 0xFF) << 16) | ((raw[off + 2] & 0xFF) << 8) | (raw[off + 3] & 0xFF);
            return v;
        }

        private static int FindIntOffset(byte[] raw, byte[] name)
        {
            if (raw == null || name == null || name.Length == 0 || name.Length > 65535) return -1;
            for (int i = 0; i + 3 + name.Length + 4 <= raw.Length; i++)
            {
                if (raw[i] != 3) continue; // TAG_Int
                int len = (raw[i + 1] << 8) | raw[i + 2];
                if (len != name.Length) continue;
                bool match = true;
                for (int j = 0; j < name.Length; j++) if (raw[i + 3 + j] != name[j]) { match = false; break; }
                if (match) return i + 3 + name.Length;
            }
            return -1;
        }
    }

    // ====================================================================== JVM 参数推荐

    internal class JvmPreset
    {
        public string Name = "";
        public string Desc = "";
        public string Args = "";
    }

    internal static class JvmAdvisor
    {
        public static List<JvmPreset> Presets()
        {
            return new List<JvmPreset>
            {
                new JvmPreset
                {
                    Name = "稳定均衡 · G1GC",
                    Desc = "推荐大多数整合包使用，延迟与吞吐平衡，减少掉帧",
                    Args = "-XX:+UseG1GC -XX:MaxGCPauseMillis=50 -XX:+ParallelRefProcEnabled -XX:+DisableExplicitGC -XX:G1NewSizePercent=30 -XX:G1MaxNewSizePercent=40 -XX:G1HeapRegionSize=8M"
                },
                new JvmPreset
                {
                    Name = "低延迟 · ZGC",
                    Desc = "适合 Java 21+ 与高内存实例，停顿更短（旧 Java 不支持 ZGC 请勿选）",
                    Args = "-XX:+UseZGC -XX:+DisableExplicitGC"
                },
                new JvmPreset
                {
                    Name = "轻量省内存 · G1GC",
                    Desc = "适合 4–8 GB 内存的小实例，降低 GC 压缩线程开销",
                    Args = "-XX:+UseG1GC -XX:MaxGCPauseMillis=80 -XX:CICompilerCount=2 -XX:+DisableExplicitGC"
                }
            };
        }
    }

    // ====================================================================== 皮肤分享卡片

    internal static class SkinShareCard
    {
        public static string Export(string skinName, string skinPath, bool slim)
        {
            try
            {
                if (string.IsNullOrEmpty(skinPath) || !File.Exists(skinPath)) return null;
                byte[] png = BuildPng(skinName ?? "Player", skinPath, slim);
                if (png == null) return null;
                string dir = Path.Combine(KclStore.DataDir, "share_cards");
                Directory.CreateDirectory(dir);
                string safe = SafeName(skinName ?? "skin");
                string path = Path.Combine(dir, safe + "_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".png");
                File.WriteAllBytes(path, png);
                return path;
            }
            catch (Exception ex) { try { Boot.Log("share card: " + ex.Message); } catch { } return null; }
        }

        private static byte[] BuildPng(string skinName, string skinPath, bool slim)
        {
            const int W = 600, H = 800;
            var bmp = new RenderTargetBitmap(W, H, 96, 96, PixelFormats.Pbgra32);
            var dv = new DrawingVisual();
            using (DrawingContext dc = dv.RenderOpen())
            {
                var bg = new LinearGradientBrush(Color.FromRgb(0x12, 0x20, 0x3E), Color.FromRgb(0x39, 0x2A, 0x72), 25);
                bg.Freeze();
                dc.DrawRectangle(bg, null, new Rect(0, 0, W, H));
                // 圆形光斑
                var glow1 = new RadialGradientBrush(Color.FromArgb(0xAA, 0x6C, 0xB8, 0xFF), Color.FromArgb(0x00, 0x6C, 0xB8, 0xFF)); glow1.Freeze();
                dc.DrawEllipse(glow1, null, new Point(90, 140), 210, 210);
                var glow2 = new RadialGradientBrush(Color.FromArgb(0x88, 0x9A, 0xE4, 0xFF), Color.FromArgb(0x00, 0x9A, 0xE4, 0xFF)); glow2.Freeze();
                dc.DrawEllipse(glow2, null, new Point(520, 680), 230, 230);
                // 毛玻璃卡片
                var card = new LinearGradientBrush(Color.FromArgb(0x4A, 0xFF, 0xFF, 0xFF), Color.FromArgb(0x20, 0xFF, 0xFF, 0xFF), 90); card.Freeze();
                var pen = new Pen(new SolidColorBrush(Color.FromArgb(0x88, 0xFF, 0xFF, 0xFF)), 2); pen.Freeze();
                dc.DrawRoundedRectangle(card, pen, new Rect(50, 42, 500, 716), 34, 34);
                // 标题
                var type = new Typeface(new FontFamily("Microsoft YaHei UI, Segoe UI"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal);
                var white = new SolidColorBrush(Color.FromArgb(0xF2, 0xFF, 0xFF, 0xFF)); white.Freeze();
                var sub = new SolidColorBrush(Color.FromArgb(0xA8, 0xE6, 0xF3, 0xFF)); sub.Freeze();
                DrawText(dc, "KCL PRO · 玩家皮肤卡片", 16, type, sub, new Point(80, 70));
                DrawText(dc, skinName, 42, type, white, new Point(80, 106));
                DrawText(dc, (slim ? "Slim / Alex 模型" : "Classic / Steve 模型") + "  ·  Minecraft 皮肤分享", 16, type, sub, new Point(80, 174));
                // 皮肤像素放大（直接用原始 64x64 最近邻放大绘制正面等区域太复杂，改为用 WPF 图像按整数倍放大完整皮肤图）
                var skin = KclUtil.LoadImageSafe(skinPath);
                if (skin != null)
                {
                    var inner = new Border
                    {
                        Width = 400, Height = 420,
                        CornerRadius = new CornerRadius(24),
                        Background = new SolidColorBrush(Color.FromArgb(0x26, 0xFF, 0xFF, 0xFF)),
                        BorderBrush = new SolidColorBrush(Color.FromArgb(0x70, 0xFF, 0xFF, 0xFF)),
                        BorderThickness = new Thickness(1.5)
                    };
                    dc.DrawRoundedRectangle(inner.Background, new Pen(inner.BorderBrush, 1.5), new Rect(100, 230, 400, 420), 24, 24);
                    // 只取皮肤右半部分并放大，展示完整皮肤图（最近邻）
                    RenderOptions.SetBitmapScalingMode(inner, BitmapScalingMode.NearestNeighbor);
                    dc.DrawImage(skin, new Rect(180, 250, 240, 240));
                    // 画一条说明与模型信息
                }
                DrawText(dc, "KCL PRO · Klain Craft Launcher", 15, type, sub, new Point(80, 690));
                DrawText(dc, "液态玻璃增强启动器 · 本地导出 " + DateTime.Now.ToString("yyyy-MM-dd HH:mm"), 13, type, sub, new Point(80, 718));
            }
            bmp.Render(dv);
            var enc = new PngBitmapEncoder();
            enc.Frames.Add(BitmapFrame.Create(bmp));
            using (var ms = new MemoryStream())
            {
                enc.Save(ms);
                return ms.ToArray();
            }
        }

        private static void DrawText(DrawingContext dc, string text, double size, Typeface type, Brush brush, Point origin)
        {
            var ft = new FormattedText(text ?? "", System.Globalization.CultureInfo.CurrentCulture, FlowDirection.LeftToRight, type, size, brush, 1.0);
            dc.DrawText(ft, origin);
        }

        private static string SafeName(string name)
        {
            foreach (char c in Path.GetInvalidFileNameChars()) name = name.Replace(c, '_');
            name = name.Trim().Trim('.');
            if (name.Length > 32) name = name.Substring(0, 32);
            return string.IsNullOrEmpty(name) ? "skin" : name;
        }
    }

    // ====================================================================== 系统托盘快捷启动

    internal static class TrayQuick
    {
        private static object _notify;
        private static bool _failed;
        private static Window _menu;
        private static Window _main;
        private const string RunKeyName = "KCL PRO";

        public static void Ensure(Window win)
        {
            if (_notify != null || _failed || win == null) return;
            _main = win;
            try
            {
                var ni = new System.Windows.Forms.NotifyIcon();
                try
                {
                    string exe = Process.GetCurrentProcess().MainModule.FileName;
                    ni.Icon = System.Drawing.Icon.ExtractAssociatedIcon(exe) ?? System.Drawing.SystemIcons.Application;
                }
                catch { ni.Icon = System.Drawing.SystemIcons.Application; }
                ni.Text = "KCL PRO · Klain Craft Launcher";
                ni.ContextMenuStrip = null;
                ni.Visible = true;
                ni.MouseUp += delegate(object s, System.Windows.Forms.MouseEventArgs e)
                {
                    if (e.Button == System.Windows.Forms.MouseButtons.Right) Dispatcher(ShowMenu);
                    else if (e.Button == System.Windows.Forms.MouseButtons.Left) ShowMain(win);
                };
                ni.DoubleClick += delegate { ShowMain(win); };
                win.Closed += delegate
                {
                    try { CloseMenu(); } catch { }
                    try
                    {
                        var n = _notify as System.Windows.Forms.NotifyIcon;
                        if (n != null) { n.Visible = false; n.Dispose(); }
                        _notify = null;
                    }
                    catch { }
                };
                _notify = ni;
            }
            catch (Exception ex) { _failed = true; try { Boot.Log("tray: " + ex.Message); } catch { } }
        }

        private static void ShowMenu()
        {
            try
            {
                CloseMenu();
                Window menu = BuildMenu();
                _menu = menu;
                menu.Show();
                menu.UpdateLayout();
                PositionMenu(menu);
                menu.Activate();
            }
            catch (Exception ex)
            {
                try { Boot.Log("tray menu: " + ex.Message); } catch { }
            }
        }

        private static Window BuildMenu()
        {
            var menu = new Window
            {
                WindowStyle = WindowStyle.None,
                AllowsTransparency = true,
                Background = Brushes.Transparent,
                ResizeMode = ResizeMode.NoResize,
                ShowInTaskbar = false,
                Topmost = true,
                SizeToContent = SizeToContent.Height,
                Width = 336,
                ShowActivated = true,
                Focusable = true
            };
            var root = new Grid { Margin = new Thickness(16) };
            var panel = new Border
            {
                Width = 304,
                Background = new SolidColorBrush(Color.FromRgb(15, 16, 18)),
                CornerRadius = new CornerRadius(16),
                BorderBrush = new SolidColorBrush(Color.FromRgb(46, 49, 54)),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(12, 12, 12, 10)
            };
            panel.Effect = new System.Windows.Media.Effects.DropShadowEffect
            {
                Color = Colors.Black,
                BlurRadius = 24,
                ShadowDepth = 4,
                Direction = 270,
                Opacity = 0.55
            };
            var stack = new StackPanel();
            AddRow(stack, "打开 KCL 工作台", null, delegate
            {
                Dispatcher(delegate { try { ShowMain(_main); KclHub.Open("overview"); } catch { } });
            });
            AddRow(stack, "动态壁纸", WallpaperPro.IsDynamicEnabled, delegate
            {
                WallpaperPro.ToggleDynamicFromTray();
            });
            AddRow(stack, "开机自启", IsAutoStartEnabled(), delegate
            {
                SetAutoStart(!IsAutoStartEnabled());
            });
            AddRow(stack, "隐藏到托盘", null, delegate
            {
                Dispatcher(delegate { try { if (_main != null) _main.Hide(); } catch { } });
            });
            var sep = new Border
            {
                Height = 1,
                Background = new SolidColorBrush(Color.FromRgb(43, 46, 51)),
                Margin = new Thickness(4, 7, 4, 7)
            };
            stack.Children.Add(sep);
            AddRow(stack, "退出", null, delegate { ExitApp(); });
            panel.Child = stack;
            root.Children.Add(panel);
            menu.Content = root;
            menu.Deactivated += delegate { CloseMenu(); };
            return menu;
        }

        private static void AddRow(StackPanel stack, string text, bool? check, Action onClick)
        {
            var row = new Border
            {
                Height = 50,
                CornerRadius = new CornerRadius(10),
                Background = Brushes.Transparent,
                Padding = new Thickness(14, 0, 10, 0),
                Cursor = System.Windows.Input.Cursors.Hand
            };
            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var label = new TextBlock
            {
                Text = text,
                Foreground = new SolidColorBrush(Color.FromRgb(246, 246, 247)),
                FontFamily = new FontFamily("Microsoft YaHei UI, Microsoft YaHei, Segoe UI"),
                FontSize = 20,
                FontWeight = FontWeights.Medium,
                VerticalAlignment = VerticalAlignment.Center
            };
            grid.Children.Add(label);
            if (check.HasValue)
            {
                var mark = new System.Windows.Shapes.Path
                {
                    Data = Geometry.Parse("M 1,6.5 L 5.2,10.6 L 13.5,2.2"),
                    Stroke = new SolidColorBrush(Color.FromRgb(232, 184, 62)),
                    StrokeThickness = 2.6,
                    StrokeStartLineCap = PenLineCap.Round,
                    StrokeEndLineCap = PenLineCap.Round,
                    StrokeLineJoin = PenLineJoin.Round,
                    Width = 16,
                    Height = 13,
                    Stretch = Stretch.None,
                    HorizontalAlignment = HorizontalAlignment.Right,
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(12, 0, 4, 0),
                    Visibility = check.Value ? Visibility.Visible : Visibility.Collapsed
                };
                Grid.SetColumn(mark, 1);
                grid.Children.Add(mark);
            }
            row.Child = grid;
            var hover = new SolidColorBrush(Color.FromRgb(30, 33, 38));
            row.MouseEnter += delegate { row.Background = hover; };
            row.MouseLeave += delegate { row.Background = Brushes.Transparent; };
            row.MouseLeftButtonUp += delegate(object s, System.Windows.Input.MouseButtonEventArgs e)
            {
                e.Handled = true;
                CloseMenu();
                try { onClick(); } catch (Exception ex) { try { Boot.Log("tray action: " + ex.Message); } catch { } }
            };
            stack.Children.Add(row);
        }

        private static void PositionMenu(Window menu)
        {
            try
            {
                var pos = System.Windows.Forms.Cursor.Position;
                double dpi = 1.0;
                using (var g = System.Drawing.Graphics.FromHwnd(IntPtr.Zero)) dpi = g.DpiX / 96.0;
                var area = SystemParameters.WorkArea;
                double width = menu.ActualWidth > 0 ? menu.ActualWidth : 336;
                double height = menu.ActualHeight > 0 ? menu.ActualHeight : 260;
                double left = pos.X / dpi - width + 24;
                double top = pos.Y / dpi - height - 10;
                if (left + width > area.Right - 6) left = area.Right - width - 6;
                if (left < area.Left + 6) left = area.Left + 6;
                if (top < area.Top + 6) top = area.Top + 6;
                menu.Left = left;
                menu.Top = top;
            }
            catch { }
        }

        private static void CloseMenu()
        {
            Window m = _menu;
            _menu = null;
            if (m != null)
            {
                try { m.Close(); } catch { }
            }
        }

        private static bool IsAutoStartEnabled()
        {
            try
            {
                using (var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey("Software\\Microsoft\\Windows\\CurrentVersion\\Run", false))
                {
                    if (key == null) return false;
                    object v = key.GetValue(RunKeyName);
                    return v != null && !string.IsNullOrEmpty(v.ToString());
                }
            }
            catch { return false; }
        }

        private static void SetAutoStart(bool on)
        {
            try
            {
                using (var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey("Software\\Microsoft\\Windows\\CurrentVersion\\Run", true))
                {
                    if (key == null) return;
                    if (on)
                    {
                        string exe = Process.GetCurrentProcess().MainModule.FileName;
                        key.SetValue(RunKeyName, "\"" + exe + "\"");
                    }
                    else
                    {
                        key.DeleteValue(RunKeyName, false);
                    }
                }
            }
            catch (Exception ex)
            {
                try { Boot.Log("autostart: " + ex.Message); } catch { }
            }
        }

        private static void ExitApp()
        {
            try { CloseMenu(); } catch { }
            try { MainTrayGuard.AllowClose(); } catch { }
            try
            {
                var n = _notify as System.Windows.Forms.NotifyIcon;
                if (n != null) { n.Visible = false; n.Dispose(); }
                _notify = null;
            }
            catch { }
            try { System.Windows.Application.Current.Shutdown(); }
            catch
            {
                try { if (_main != null) _main.Close(); } catch { }
            }
        }

        /// <summary>通过系统托盘气泡提示（主窗口隐藏到托盘时使用）。</summary>
        public static void Balloon(string title, string text)
        {
            try
            {
                var n = _notify as System.Windows.Forms.NotifyIcon;
                if (n != null) n.ShowBalloonTip(2200, title ?? "KCL PRO", text ?? "", System.Windows.Forms.ToolTipIcon.Info);
            }
            catch { }
        }

        private static void ShowMain(Window win)
        {
            Dispatcher(delegate
            {
                try
                {
                    if (win == null) return;
                    if (win.WindowState == WindowState.Minimized) win.WindowState = WindowState.Normal;
                    win.Show();
                    win.Activate();
                    try { win.Topmost = true; win.Topmost = false; } catch { }
                }
                catch { }
            });
        }

        private static void Dispatcher(Action a)
        {
            try
            {
                var app = System.Windows.Application.Current;
                if (app != null) app.Dispatcher.BeginInvoke(a);
                else a();
            }
            catch { }
        }
    }
}