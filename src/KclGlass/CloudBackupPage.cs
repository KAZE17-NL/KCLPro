using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace KclGlass
{
    /// <summary>
    /// 存档云备份（WebDAV）：配置任意 WebDAV 文件夹（坚果云 / Nextcloud / 通用 WebDAV），
    /// 将本地世界压缩为 zip 上传；列出云端备份并下载恢复到当前选中实例的 saves 目录。
    /// </summary>
    internal static class CloudBackupPage
    {
        private sealed class RemoteItem
        {
            public string Name;
            public string Url;
            public long Size;
            public string Modified;
        }

        private static TextBlock _status;
        private static StackPanel _remoteHost;
        private static readonly List<RemoteItem> Remote = new List<RemoteItem>();
        private static bool _busy;

        private static string Url { get { return KclStore.GetString("WebDavUrl", "").Trim(); } }

        private static string UserName { get { return KclStore.GetString("WebDavUser", ""); } }

        private static string Password
        {
            get
            {
                try
                {
                    string raw = KclStore.GetString("WebDavPass", "");
                    if (string.IsNullOrEmpty(raw)) return "";
                    return Encoding.UTF8.GetString(Convert.FromBase64String(raw));
                }
                catch { return ""; }
            }
        }

        public static UIElement Build()
        {
            var stack = KclUi.PageStack();
            stack.Children.Add(KclUi.Header(KclL.T("存档云备份（WebDAV）", "Save Cloud Backup (WebDAV)"),
                KclL.T("把存档压缩上传到任意 WebDAV 文件夹，换机或重装后可一键下载恢复（配合本地存档快照双重保障）", "Backup worlds as zip to any WebDAV folder and restore them on demand.")));

            _status = KclUi.Label(KclL.T("填写 WebDAV 备份文件夹地址与账号后即可上传；密码仅以本地混淆形式保存在 PCL\\KCLPro\\config.json。", "Fill in the WebDAV folder URL and credentials to upload; credentials stay local."), 11.2, false, true);
            _status.TextWrapping = TextWrapping.Wrap;
            _status.Margin = new Thickness(0, 0, 0, 10);
            stack.Children.Add(_status);

            // ---------- 配置卡片 ----------
            var cfg = new StackPanel();
            cfg.Children.Add(KclUi.Label(KclL.T("WebDAV 账户", "WebDAV account"), 15, true));
            KclUi.AddGap(cfg, 6);
            Border urlBox = KclUi.InputBox(Url, "https://dav.example.com/remote.php/dav/files/user/KCLProBackups/", false);
            TextBox urlTb = FindText(urlBox);
            Border userBox = KclUi.InputBox(UserName, "用户名", false);
            TextBox userTb = FindText(userBox);
            Border passBox = KclUi.InputBox(Password, "密码 / 应用专用密码", true);
            TextBox passTb = FindText(passBox);
            AddField(cfg, KclL.T("备份文件夹地址", "Backup folder URL"), KclL.T("必须是已存在的 WebDAV 文件夹；建议使用支持 WebDAV 的网盘（坚果云 / Nextcloud / Alist 等）。", "Must be an existing WebDAV folder; Nutstore / Nextcloud / Alist etc."), urlBox);
            AddField(cfg, KclL.T("用户名", "Username"), KclL.T("WebDAV 登录用户名（通常为邮箱）。", "WebDAV login user."), userBox);
            AddField(cfg, KclL.T("密码", "Password"), KclL.T("建议使用应用专用密码，不要填写主账号密码。", "Use an app-specific password when possible."), passBox);
            cfg.Children.Add(KclUi.Divider());
            var row = new WrapPanel();
            row.Children.Add(KclUi.Button(KclL.T("保存配置", "Save config"), delegate
            {
                SaveConfig(urlTb, userTb, passTb);
                SetStatus(KclL.T("WebDAV 配置已保存", "WebDAV settings saved"), false);
            }, true, 12));
            row.Children.Add(Margin(KclUi.Button(KclL.T("测试连接", "Test connection"), delegate
            {
                SaveConfig(urlTb, userTb, passTb);
                RunAsync(KclL.T("正在测试连接…", "Testing connection…"), delegate
                {
                    TestConnection();
                    Ui(delegate { SetStatus(KclL.T("连接成功，WebDAV 文件夹可访问", "Connection OK, folder accessible"), false); });
                });
            }, false, 12), 8));
            cfg.Children.Add(KclUi.AddClickPadding(row));
            stack.Children.Add(KclUi.GlassCard(cfg, 20, new Thickness(18, 14, 18, 14)));
            KclUi.AddGap(stack, 12);

            // ---------- 本地存档上传 ----------
            var locals = new StackPanel();
            var localHead = new Grid();
            localHead.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            localHead.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var localTitle = KclUi.Label(KclL.T("本地存档", "Local worlds"), 15, true);
            localTitle.VerticalAlignment = VerticalAlignment.Center;
            localHead.Children.Add(localTitle);
            var uploadAll = KclUi.Button(KclL.T("上传全部存档", "Upload all worlds"), delegate
            {
                var worlds = WorldData.AllWorlds();
                if (worlds.Count == 0) { SetStatus(KclL.T("没有可备份的存档", "No worlds found"), true); return; }
                SaveConfig(urlTb, userTb, passTb);
                RunAsync(KclL.T("正在打包并上传全部存档…", "Uploading all worlds…"), delegate
                {
                    int ok = 0, fail = 0;
                    foreach (var w in worlds)
                    {
                        try { UploadWorld(w); ok++; } catch (Exception ex) { fail++; Boot.Log("cloud upload: " + ex.Message); }
                    }
                    Ui(delegate
                    {
                        SetStatus(KclL.T("上传完成：成功 " + ok + " 个" + (fail > 0 ? "，失败 " + fail + " 个" : ""), "Uploaded " + ok + (fail > 0 ? ", failed " + fail : "")), fail > 0);
                        ReloadRemote();
                    });
                });
            }, true, 11.8);
            Grid.SetColumn(uploadAll, 1);
            localHead.Children.Add(uploadAll);
            locals.Children.Add(localHead);
            KclUi.AddGap(locals, 8);
            var worlds2 = WorldData.AllWorlds();
            if (worlds2.Count == 0)
            {
                locals.Children.Add(KclUi.Label(KclL.T("没有检测到存档（saves 目录下没有 level.dat）。", "No worlds detected."), 11.6, false, true));
            }
            else
            {
                foreach (var w in worlds2.Take(30))
                {
                    var wi = w;
                    var line = new Grid { Margin = new Thickness(0, 4, 0, 4) };
                    line.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                    line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                    var info = new StackPanel();
                    info.Children.Add(KclUi.Label(wi.Name ?? wi.FolderName ?? "world", 12.6, true));
                    info.Children.Add(KclUi.Label((wi.Instance != null ? wi.Instance.Name + " · " : "") + (wi.FolderName ?? ""), 10.4, false, true));
                    line.Children.Add(info);
                    var up = KclUi.Button(KclL.T("上传", "Upload"), delegate
                    {
                        SaveConfig(urlTb, userTb, passTb);
                        var world = wi;
                        RunAsync(KclL.T("正在压缩并上传「" + (world.Name ?? world.FolderName) + "」…", "Uploading world…"), delegate
                        {
                            string name = UploadWorld(world);
                            Ui(delegate
                            {
                                SetStatus(KclL.T("已上传：" + name, "Uploaded: " + name), false);
                                ReloadRemote();
                            });
                        });
                    }, false, 11.4);
                    up.VerticalAlignment = VerticalAlignment.Center;
                    Grid.SetColumn(up, 1);
                    line.Children.Add(up);
                    locals.Children.Add(line);
                    locals.Children.Add(KclUi.Divider());
                }
            }
            stack.Children.Add(KclUi.GlassCard(locals, 20, new Thickness(18, 14, 18, 14)));
            KclUi.AddGap(stack, 12);

            // ---------- 云端备份列表 ----------
            var remote = new StackPanel();
            var remoteHead = new Grid();
            remoteHead.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            remoteHead.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var remoteTitle = KclUi.Label(KclL.T("云端备份", "Cloud backups"), 15, true);
            remoteTitle.VerticalAlignment = VerticalAlignment.Center;
            remoteHead.Children.Add(remoteTitle);
            var refresh = KclUi.Button(KclL.T("刷新列表", "Refresh"), delegate
            {
                SaveConfig(urlTb, userTb, passTb);
                ReloadRemote();
            }, false, 11.8);
            Grid.SetColumn(refresh, 1);
            remoteHead.Children.Add(refresh);
            remote.Children.Add(remoteHead);
            KclUi.AddGap(remote, 8);
            _remoteHost = new StackPanel();
            remote.Children.Add(_remoteHost);
            if (string.IsNullOrEmpty(Url))
                _remoteHost.Children.Add(KclUi.Label(KclL.T("配置 WebDAV 后点击「刷新列表」查看云端备份。", "Configure WebDAV and refresh to list backups."), 11.4, false, true));
            else
                _remoteHost.Children.Add(KclUi.Label(KclL.T("点击「刷新列表」查看云端备份。", "Click Refresh to load cloud backups."), 11.4, false, true));
            stack.Children.Add(KclUi.GlassCard(remote, 20, new Thickness(18, 14, 18, 14)));
            KclUi.AddGap(stack, 12);

            // 首次进入自动读取一次（有配置时）
            if (!string.IsNullOrEmpty(Url))
                stack.Dispatcher.BeginInvoke(new Action(delegate { ReloadRemote(); }), System.Windows.Threading.DispatcherPriority.ApplicationIdle);
            return stack;
        }

        private static void SaveConfig(TextBox url, TextBox user, TextBox pass)
        {
            try
            {
                string u = (url != null ? url.Text : "").Trim();
                if (!string.IsNullOrEmpty(u) && !u.EndsWith("/")) u += "/";
                KclStore.Set("WebDavUrl", u);
                KclStore.Set("WebDavUser", user != null ? (user.Text ?? "").Trim() : "");
                string p = pass != null ? (pass.Text ?? "") : "";
                KclStore.Set("WebDavPass", string.IsNullOrEmpty(p) ? "" : Convert.ToBase64String(Encoding.UTF8.GetBytes(p)));
            }
            catch { }
        }

        private static void ReloadRemote()
        {
            RunAsync(KclL.T("正在读取云端备份列表…", "Loading cloud backups…"), delegate
            {
                List<RemoteItem> items = ListRemote();
                Ui(delegate
                {
                    Remote.Clear();
                    Remote.AddRange(items);
                    RebuildRemoteList();
                    SetStatus(items.Count == 0 ? KclL.T("云端暂无备份", "No cloud backups yet") : KclL.T("云端找到 " + items.Count + " 个备份", "Found " + items.Count + " backups"), false);
                });
            });
        }

        private static void RebuildRemoteList()
        {
            if (_remoteHost == null) return;
            _remoteHost.Children.Clear();
            if (Remote.Count == 0)
            {
                _remoteHost.Children.Add(KclUi.Label(KclL.T("云端暂无备份。上传一个本地存档后会自动出现在这里。", "No backups yet. Upload a world to see it here."), 11.4, false, true));
                return;
            }
            foreach (var it in Remote.Take(40))
            {
                var ri = it;
                var line = new Grid { Margin = new Thickness(0, 4, 0, 4) };
                line.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                var info = new StackPanel();
                info.Children.Add(KclUi.Label(ri.Name, 12.4, true));
                info.Children.Add(KclUi.Label((ri.Modified ?? "") + (ri.Size > 0 ? " · " + KclUtil.FmtBytes(ri.Size) : ""), 10.4, false, true));
                line.Children.Add(info);
                var restore = KclUi.Button(KclL.T("下载并恢复", "Download & restore"), delegate
                {
                    RunAsync(KclL.T("正在下载并恢复备份…", "Downloading and restoring…"), delegate
                    {
                        string msg = RestoreRemote(ri);
                        Ui(delegate
                        {
                            SetStatus(msg, false);
                            KclHub.ShowToast(KclL.T("存档已恢复到当前实例", "World restored"));
                            WorldData.Invalidate();
                            KclHub.Open("cloudbackup", false, true);
                        });
                    });
                }, false, 11.4);
                restore.VerticalAlignment = VerticalAlignment.Center;
                Grid.SetColumn(restore, 1);
                line.Children.Add(restore);
                _remoteHost.Children.Add(line);
                _remoteHost.Children.Add(KclUi.Divider());
            }
        }

        private static void RunAsync(string startMessage, Action work)
        {
            if (_busy)
            {
                SetStatus(KclL.T("已有云备份任务在进行，请稍候…", "Another cloud task is running…"), true);
                return;
            }
            _busy = true;
            SetStatus(startMessage, false);
            Task.Run(delegate
            {
                try
                {
                    work();
                }
                catch (Exception ex)
                {
                    string msg = KclUtil.CleanError(ex);
                    Ui(delegate { SetStatus(KclL.T("操作失败：", "Failed: ") + msg, true); });
                }
                finally
                {
                    _busy = false;
                }
            });
        }

        private static void Ui(Action a)
        {
            try
            {
                var app = Application.Current;
                if (app != null && app.Dispatcher != null) app.Dispatcher.BeginInvoke(a);
                else a();
            }
            catch { }
        }

        private static void SetStatus(string message, bool error)
        {
            if (_status == null) return;
            try
            {
                _status.Text = message ?? "";
                _status.Foreground = new SolidColorBrush(error ? Color.FromRgb(0xFF, 0xB4, 0xC0) : Color.FromArgb(0xDD, 0xC8, 0xE8, 0xFF));
            }
            catch { }
        }

        private static void TestConnection()
        {
            if (string.IsNullOrEmpty(Url)) throw new Exception("请先填写 WebDAV 备份文件夹地址");
            HttpWebResponse resp = null;
            try
            {
                var req = MakeRequest(Url, "PROPFIND");
                req.Headers["Depth"] = "0";
                resp = (HttpWebResponse)req.GetResponse();
                if ((int)resp.StatusCode >= 400) throw new Exception("HTTP " + (int)resp.StatusCode);
            }
            finally { if (resp != null) resp.Close(); }
        }

        private static string UploadWorld(WorldInfo w)
        {
            if (string.IsNullOrEmpty(Url)) throw new Exception("请先填写 WebDAV 备份文件夹地址并保存");
            if (w == null || string.IsNullOrEmpty(w.Path) || !Directory.Exists(w.Path)) throw new Exception("存档目录不存在");
            string temp = Path.Combine(Path.GetTempPath(), "kclcloud_" + Guid.NewGuid().ToString("N") + ".zip");
            try
            {
                ZipFile.CreateFromDirectory(w.Path, temp, CompressionLevel.Fastest, false, Encoding.UTF8);
                string baseName = SafeName((w.Instance != null ? w.Instance.Name + "_" : "") + (string.IsNullOrWhiteSpace(w.Name) ? w.FolderName : w.Name));
                string fileName = baseName + "__" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".zip";
                string targetUrl = Url + Uri.EscapeDataString(fileName);
                var req = MakeRequest(targetUrl, "PUT");
                req.ContentType = "application/zip";
                var fi = new FileInfo(temp);
                req.ContentLength = fi.Length;
                req.AllowWriteStreamBuffering = false;
                using (var fs = new FileStream(temp, FileMode.Open, FileAccess.Read, FileShare.Read))
                using (var rs = req.GetRequestStream())
                    fs.CopyTo(rs);
                using (var resp = (HttpWebResponse)req.GetResponse())
                {
                    int code = (int)resp.StatusCode;
                    if (code < 200 || code >= 300) throw new Exception("HTTP " + code);
                }
                return fileName;
            }
            finally { try { File.Delete(temp); } catch { } }
        }

        private static List<RemoteItem> ListRemote()
        {
            var list = new List<RemoteItem>();
            if (string.IsNullOrEmpty(Url)) return list;
            string xml;
            var req = MakeRequest(Url, "PROPFIND");
            req.Headers["Depth"] = "1";
            req.ContentType = "application/xml; charset=utf-8";
            string body = "<?xml version=\"1.0\" encoding=\"utf-8\"?><d:propfind xmlns:d=\"DAV:\"><d:allprop/></d:propfind>";
            byte[] payload = Encoding.UTF8.GetBytes(body);
            req.ContentLength = payload.Length;
            using (var rs = req.GetRequestStream()) rs.Write(payload, 0, payload.Length);
            using (var resp = (HttpWebResponse)req.GetResponse())
            using (var sr = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
                xml = sr.ReadToEnd();

            var responses = Regex.Matches(xml, @"<(?:[a-zA-Z0-9]+:)?response\b[\s\S]*?</(?:[a-zA-Z0-9]+:)?response>", RegexOptions.IgnoreCase);
            Uri baseUri = new Uri(Url);
            foreach (Match rm in responses)
            {
                string block = rm.Value;
                string href = Extract(block, "href");
                if (string.IsNullOrEmpty(href)) continue;
                string decoded = WebUtility.HtmlDecode(href);
                string fileName = "";
                try { fileName = Uri.UnescapeDataString(decoded.TrimEnd('/').Split('/').Last()); } catch { fileName = decoded.TrimEnd('/').Split('/').Last(); }
                if (string.IsNullOrEmpty(fileName) || !fileName.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)) continue;
                string fullUrl;
                try { fullUrl = new Uri(baseUri, decoded).ToString(); }
                catch { fullUrl = Url + Uri.EscapeDataString(fileName); }
                long size = 0;
                long.TryParse(Extract(block, "getcontentlength"), out size);
                list.Add(new RemoteItem { Name = fileName, Url = fullUrl, Size = size, Modified = Extract(block, "getlastmodified") });
            }
            return list.OrderByDescending(x => x.Name).ToList();
        }

        private static string Extract(string xml, string localName)
        {
            try
            {
                var m = Regex.Match(xml, @"<(?:[a-zA-Z0-9]+:)?" + localName + @"\b[^>]*>([\s\S]*?)</(?:[a-zA-Z0-9]+:)?" + localName + @">", RegexOptions.IgnoreCase);
                return m.Success ? m.Groups[1].Value.Trim() : "";
            }
            catch { return ""; }
        }

        private static string RestoreRemote(RemoteItem item)
        {
            string tmpZip = Path.Combine(Path.GetTempPath(), "kclrestore_" + Guid.NewGuid().ToString("N") + ".zip");
            string tmpDir = Path.Combine(Path.GetTempPath(), "kclrestore_" + Guid.NewGuid().ToString("N"));
            try
            {
                var req = MakeRequest(item.Url, "GET");
                using (var resp = (HttpWebResponse)req.GetResponse())
                using (var rs = resp.GetResponseStream())
                using (var fs = new FileStream(tmpZip, FileMode.Create, FileAccess.Write, FileShare.None))
                    rs.CopyTo(fs);
                Directory.CreateDirectory(tmpDir);
                ZipFile.ExtractToDirectory(tmpZip, tmpDir);
                string level = FindShallowestLevelDat(tmpDir);
                if (level == null) throw new Exception("备份压缩包中没有 level.dat");
                string worldDir = Path.GetDirectoryName(level);
                string worldName = "";
                try
                {
                    var root = NbtMap.ReadLevelDat(level);
                    var data = root != null ? root["Data"] : null;
                    worldName = data != null && data["LevelName"] != null ? data["LevelName"].AsString("") : "";
                }
                catch { }
                if (string.IsNullOrWhiteSpace(worldName)) worldName = Path.GetFileNameWithoutExtension(item.Name);
                worldName = SafeName(worldName);

                var inst = KclUtil.Selected;
                string baseDir = inst != null ? (!string.IsNullOrEmpty(inst.PathIndie) ? inst.PathIndie : inst.PathVersion) : Path.Combine(KclStore.BaseDir, ".minecraft");
                if (string.IsNullOrEmpty(baseDir)) baseDir = Path.Combine(KclStore.BaseDir, ".minecraft");
                string savesDir = Path.Combine(baseDir, "saves");
                Directory.CreateDirectory(savesDir);
                string dest = Path.Combine(savesDir, worldName);
                int n = 2;
                while (Directory.Exists(dest))
                {
                    dest = Path.Combine(savesDir, worldName + " (" + n + ")");
                    n++;
                }
                CopyDir(worldDir, dest);
                WorldData.Invalidate();
                return KclL.T("已恢复存档：", "Restored world: ") + Path.GetFileName(dest) + "  →  " + savesDir;
            }
            finally
            {
                try { if (File.Exists(tmpZip)) File.Delete(tmpZip); } catch { }
                try { if (Directory.Exists(tmpDir)) Directory.Delete(tmpDir, true); } catch { }
            }
        }

        private static string FindShallowestLevelDat(string root)
        {
            string best = null;
            int bestDepth = int.MaxValue;
            foreach (string f in Directory.GetFiles(root, "level.dat", SearchOption.AllDirectories))
            {
                string rel = f.Substring(root.Length).TrimStart('\\', '/');
                int depth = rel.Count(c => c == '\\' || c == '/');
                if (depth < bestDepth) { bestDepth = depth; best = f; }
            }
            return best;
        }

        private static void CopyDir(string src, string dst)
        {
            Directory.CreateDirectory(dst);
            foreach (string dir in Directory.GetDirectories(src, "*", SearchOption.AllDirectories))
            {
                string rel = dir.Substring(src.Length).TrimStart('\\', '/');
                Directory.CreateDirectory(Path.Combine(dst, rel));
            }
            foreach (string file in Directory.GetFiles(src, "*", SearchOption.AllDirectories))
            {
                string rel = file.Substring(src.Length).TrimStart('\\', '/');
                string target = Path.Combine(dst, rel);
                string parent = Path.GetDirectoryName(target);
                if (!string.IsNullOrEmpty(parent)) Directory.CreateDirectory(parent);
                File.Copy(file, target, true);
            }
        }

        private static HttpWebRequest MakeRequest(string url, string method)
        {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            var req = (HttpWebRequest)WebRequest.Create(url);
            req.Method = method;
            req.UserAgent = "KCLPro-CloudBackup/1.0";
            req.Timeout = 20000;
            req.ReadWriteTimeout = 180000;
            req.AllowAutoRedirect = true;
            req.PreAuthenticate = false;
            req.KeepAlive = true;
            string user = UserName, pass = Password;
            if (!string.IsNullOrEmpty(user))
                req.Headers["Authorization"] = "Basic " + Convert.ToBase64String(Encoding.UTF8.GetBytes(user + ":" + pass));
            return req;
        }

        private static string SafeName(string s)
        {
            if (string.IsNullOrWhiteSpace(s)) return "world";
            var sb = new StringBuilder();
            foreach (char c in s.Trim())
            {
                if (char.IsLetterOrDigit(c) || c == '_' || c == '-' || c == ' ') sb.Append(c);
                else if (c == '.' || c == '(' || c == ')') sb.Append(c);
            }
            string r = sb.ToString().Trim();
            return r.Length == 0 ? "world" : (r.Length > 60 ? r.Substring(0, 60) : r);
        }

        private static void AddField(StackPanel host, string title, string desc, Border box)
        {
            var lab = KclUi.Label(title, 12.6, true);
            lab.Margin = new Thickness(0, 4, 0, 0);
            host.Children.Add(lab);
            var d = KclUi.Label(desc, 10.5, false, true);
            d.TextWrapping = TextWrapping.Wrap;
            d.Margin = new Thickness(0, 2, 0, 0);
            host.Children.Add(d);
            if (box != null)
            {
                box.HorizontalAlignment = HorizontalAlignment.Stretch;
                box.Margin = new Thickness(0, 6, 0, 6);
                host.Children.Add(box);
            }
        }

        private static Border Margin(Border b, double left) { b.Margin = new Thickness(left, 0, 0, 0); return b; }

        private static TextBox FindText(DependencyObject d)
        {
            try
            {
                if (d == null) return null;
                var tb = d as TextBox;
                if (tb != null) return tb;
                int n = VisualTreeHelper.GetChildrenCount(d);
                for (int i = 0; i < n; i++)
                {
                    var r = FindText(VisualTreeHelper.GetChild(d, i));
                    if (r != null) return r;
                }
            }
            catch { }
            return null;
        }
    }
}