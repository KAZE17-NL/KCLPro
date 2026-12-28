using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace KclProUpdate
{
    /// <summary>
    /// Background updater for KCL PRO. Started by KclAutoUpdate after the payload zip
    /// has been downloaded and verified. Waits for every launcher process to exit,
    /// backs up the current core files, extracts the payload over the install
    /// directory and removes the pending marker.
    /// </summary>
    internal static class Program
    {
        private static string _logPath;
        private static readonly object LogLock = new object();

        private static int Main(string[] args)
        {
            Dictionary<string, string> opt = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < args.Length; i++)
            {
                string a = args[i] ?? "";
                if (!a.StartsWith("--")) continue;
                string key = a.Substring(2);
                string val = "1";
                int eq = key.IndexOf('=');
                if (eq >= 0)
                {
                    val = key.Substring(eq + 1);
                    key = key.Substring(0, eq);
                }
                else if (i + 1 < args.Length && !args[i + 1].StartsWith("--"))
                {
                    val = args[++i];
                }
                opt[key] = val;
            }

            string payload = Get(opt, "payload", "");
            string sha256 = Get(opt, "sha256", "");
            string dir = Get(opt, "dir", "");
            string exe = Get(opt, "exe", "");
            string marker = Get(opt, "marker", "");
            string pidText = Get(opt, "pid", "0");
            string restart = Get(opt, "restart", "0");
            string logArg = Get(opt, "log", "");
            string rollback = Get(opt, "rollback", "");

            try
            {
                if (dir.Length == 0) dir = AppDomain.CurrentDomain.BaseDirectory;
                dir = Path.GetFullPath(dir).TrimEnd('\\');
                if (exe.Length == 0) exe = Path.Combine(dir, "Klain Craft Launcher.exe");
                _logPath = logArg.Length > 0 ? logArg : Path.Combine(dir, "PCL", "KclUpdate.log");
                Log("updater start pid=" + pidText + " payload=" + payload + " dir=" + dir);
                if (!File.Exists(payload)) return Fail("payload missing: " + payload);
                if (!File.Exists(exe))
                {
                    // fall back to the only exe in the install folder
                    string[] exes = Directory.GetFiles(dir, "*.exe");
                    string found = null;
                    foreach (string f in exes)
                    {
                        string n = Path.GetFileNameWithoutExtension(f).ToLowerInvariant();
                        if (n.Contains("craft") || n.Contains("kcl")) { found = f; break; }
                    }
                    if (found != null) exe = found;
                }
                if (!File.Exists(exe)) return Fail("launcher exe missing: " + exe);

                if (rollback.Length > 0)
                {
                    if (!Directory.Exists(rollback)) return Fail("backup directory missing: " + rollback);
                    if (!File.Exists(Path.Combine(rollback, "KclGlass.dll"))) return Fail("backup has no KclGlass.dll: " + rollback);
                    WaitForLauncher(pidText, exe);
                    CopyTree(rollback, dir, true);
                    Log("rollback applied from " + rollback + " to " + dir);
                    if (restart == "1")
                    {
                        try
                        {
                            ProcessStartInfo rpsi = new ProcessStartInfo(exe) { WorkingDirectory = dir, UseShellExecute = true };
                            Process.Start(rpsi);
                            Log("relaunched launcher after rollback");
                        }
                        catch (Exception ex) { Log("relaunch after rollback failed: " + ex.Message); }
                    }
                    return 0;
                }

                if (sha256.Length > 0)
                {
                    string actual = Sha256File(payload);
                    if (!actual.Equals(sha256, StringComparison.OrdinalIgnoreCase))
                        return Fail("sha256 mismatch: expected " + sha256 + " actual " + actual);
                    Log("sha256 ok " + actual);
                }

                WaitForLauncher(pidText, exe);

                string tmp = Path.Combine(Path.GetTempPath(), "KCLPro_update_" + Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(tmp);
                try
                {
                    ZipFile.ExtractToDirectory(payload, tmp);
                    if (!File.Exists(Path.Combine(tmp, "KclGlass.dll")))
                        return Fail("payload does not contain KclGlass.dll");
                    Backup(dir);
                    CopyTree(tmp, dir);
                    PatchConfig(tmp, dir);
                    Log("update applied to " + dir);
                }
                finally
                {
                    try { Directory.Delete(tmp, true); } catch { }
                }

                try { if (marker.Length > 0 && File.Exists(marker)) File.Delete(marker); } catch { }
                try { if (File.Exists(payload)) File.Delete(payload); } catch { }

                if (restart == "1")
                {
                    try
                    {
                        ProcessStartInfo psi = new ProcessStartInfo(exe) { WorkingDirectory = dir, UseShellExecute = true };
                        Process.Start(psi);
                        Log("relaunched launcher");
                    }
                    catch (Exception ex) { Log("relaunch failed: " + ex.Message); }
                }
                return 0;
            }
            catch (Exception ex)
            {
                try { Log("FAILED: " + ex); } catch { }
                return 1;
            }
        }

        private static string Get(Dictionary<string, string> opt, string key, string def)
        {
            string v;
            return opt.TryGetValue(key, out v) ? v : def;
        }

        private static int Fail(string message)
        {
            Log("FAILED: " + message);
            return 2;
        }

        private static void Log(string message)
        {
            try
            {
                lock (LogLock)
                {
                    if (string.IsNullOrEmpty(_logPath)) return;
                    string parent = Path.GetDirectoryName(_logPath);
                    if (!string.IsNullOrEmpty(parent)) Directory.CreateDirectory(parent);
                    File.AppendAllText(_logPath, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff") + "  " + message + "\r\n", Encoding.UTF8);
                }
            }
            catch { }
        }

        private static string Sha256File(string path)
        {
            using (SHA256 sha = SHA256.Create())
            using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                byte[] hash = sha.ComputeHash(fs);
                StringBuilder sb = new StringBuilder(hash.Length * 2);
                foreach (byte b in hash) sb.Append(b.ToString("x2"));
                return sb.ToString();
            }
        }

        private static void Backup(string dir)
        {
            try
            {
                string root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "KCLPro", "backup");
                string dest = Path.Combine(root, DateTime.Now.ToString("yyyyMMdd_HHmmss"));
                Directory.CreateDirectory(dest);
                string[] rels = new string[] { "KclGlass.dll", "Klain Craft Launcher.exe", "PCL\\KCLPro.json" };
                foreach (string rel in rels)
                {
                    string src = Path.Combine(dir, rel);
                    if (!File.Exists(src)) continue;
                    string dst = Path.Combine(dest, rel);
                    string p = Path.GetDirectoryName(dst);
                    if (!string.IsNullOrEmpty(p)) Directory.CreateDirectory(p);
                    File.Copy(src, dst, true);
                }
                // Keep only the newest 3 backups.
                string[] dirs = Directory.GetDirectories(root);
                Array.Sort(dirs, StringComparer.OrdinalIgnoreCase);
                for (int i = 0; i < dirs.Length - 3; i++)
                {
                    try { Directory.Delete(dirs[i], true); } catch { }
                }
            }
            catch (Exception ex) { Log("backup warning: " + ex.Message); }
        }

        private static void WaitForLauncher(string pidText, string exe)
        {
            int pid = 0;
            int.TryParse(pidText, out pid);
            if (pid > 0)
            {
                Log("waiting for pid " + pid);
                for (int i = 0; i < 86400; i++)
                {
                    try
                    {
                        using (Process p = Process.GetProcessById(pid))
                        {
                            if (p.HasExited) break;
                        }
                    }
                    catch { break; }
                    Thread.Sleep(500);
                }
            }
            // Also wait for any other launcher instance (same exe name) to exit.
            string procName = Path.GetFileNameWithoutExtension(exe);
            Log("waiting for launcher process name=" + procName);
            for (int i = 0; i < 86400; i++)
            {
                Process[] ps = Process.GetProcessesByName(procName);
                bool alive = false;
                for (int j = 0; j < ps.Length; j++)
                {
                    try
                    {
                        if (!ps[j].HasExited) { alive = true; break; }
                    }
                    catch { }
                    finally { try { ps[j].Dispose(); } catch { } }
                }
                if (!alive) break;
                Thread.Sleep(700);
            }
            Thread.Sleep(500);
        }

        private static void CopyTree(string src, string dst, bool includeConfig = false)
        {
            string[] files = Directory.GetFiles(src, "*", SearchOption.AllDirectories);
            foreach (string file in files)
            {
                string rel = file.Substring(src.Length).TrimStart('\\', '/');
                if (!includeConfig && rel.Replace('/', '\\').Equals("PCL\\KCLPro.json", StringComparison.OrdinalIgnoreCase))
                    continue; // keep user settings; version is patched separately below
                string target = Path.Combine(dst, rel);
                string parent = Path.GetDirectoryName(target);
                if (!string.IsNullOrEmpty(parent)) Directory.CreateDirectory(parent);
                Exception last = null;
                for (int i = 0; i < 20; i++)
                {
                    try
                    {
                        File.Copy(file, target, true);
                        last = null;
                        break;
                    }
                    catch (Exception ex)
                    {
                        last = ex;
                        Thread.Sleep(400);
                    }
                }
                if (last != null) throw new Exception("copy failed: " + rel + " : " + last.Message);
            }
        }

        private static void PatchConfig(string srcRoot, string dir)
        {
            try
            {
                string srcCfg = Path.Combine(srcRoot, "PCL\\KCLPro.json");
                string dstCfg = Path.Combine(dir, "PCL\\KCLPro.json");
                if (!File.Exists(srcCfg)) return;
                string srcText = File.ReadAllText(srcCfg, Encoding.UTF8);
                Match m = Regex.Match(srcText, "\"version\"\\s*:\\s*\"([^\"]*)\"");
                if (!m.Success) return;
                string ver = m.Groups[1].Value;
                string cfgDir = Path.GetDirectoryName(dstCfg);
                if (!string.IsNullOrEmpty(cfgDir)) Directory.CreateDirectory(cfgDir);
                if (!File.Exists(dstCfg))
                {
                    File.Copy(srcCfg, dstCfg, true);
                    Log("config created version=" + ver);
                    return;
                }
                string dstText = File.ReadAllText(dstCfg, Encoding.UTF8);
                Regex versionRegex = new Regex("(\"version\"\\s*:\\s*)\"[^\"]*\"");
                string patched = versionRegex.IsMatch(dstText)
                    ? versionRegex.Replace(dstText, "${1}\"" + ver + "\"", 1)
                    : srcText;
                if (!string.Equals(dstText, patched, StringComparison.Ordinal))
                {
                    File.WriteAllText(dstCfg, patched, new UTF8Encoding(false));
                    Log("config version updated to " + ver + " (settings preserved)");
                }
            }
            catch (Exception ex)
            {
                Log("config patch warning: " + ex.Message);
            }
        }
    }
}