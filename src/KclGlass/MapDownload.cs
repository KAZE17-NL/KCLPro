using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace KclGlass;

/// <summary>
/// 「下载 → 地图（实验）」：在 PCL 原版下载左侧菜单注入入口，
/// 采用 CurseForge Worlds/Maps 数据源（经 mod.mcimirror.top 镜像）搜索地图，
/// 下载 zip 后自动识别 level.dat 并解压安装到当前版本 saves 目录。
/// 地图下载逻辑参考 PCLLF 的 MapDownloadFiles / ResourceSearchRequestData。
/// </summary>
internal static class MapDownload
{
    private const string ApiBase = "https://mod.mcimirror.top/curseforge/v1";
    private const string MapLogo = "M512 64C293 64 116 241 116 460c0 286 396 500 396 500s396-214 396-500C908 241 731 64 512 64z m0 560a164 164 0 1 1 0-328 164 164 0 0 1 0 328z";

    // ------------------------------------------------------------------ 原版下载页左侧入口
    public static void HookDownloadLeft(FrameworkElement page)
    {
        try
        {
            if (page == null) return;
            object panObj = null;
            try
            {
                var fi = page.GetType().GetField("PanItem", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic);
                if (fi != null) panObj = fi.GetValue(page);
            }
            catch { }
            if (panObj == null) panObj = page.FindName("PanItem");
            var pan = panObj as Panel;
            if (pan == null) return;
            foreach (UIElement ch in pan.Children)
            {
                var fe = ch as FrameworkElement;
                if (fe != null && fe.Name == "KCL_MapDownloadItem") return;
            }

            var item = new PCL.MyListItem
            {
                Name = "KCL_MapDownloadItem",
                Title = KclL.T("地图（实验）", "Maps (Experimental)"),
                Type = PCL.MyListItem.CheckType.RadioBox,
                Height = 36,
                MinPaddingRight = 35,
                VerticalAlignment = VerticalAlignment.Top,
                IsScaleAnimationEnabled = false,
                LogoScale = 0.9,
                Logo = MapLogo
            };
            item.Click += delegate
            {
                try { KclHub.Open("mapdownload"); } catch { }
            };
            pan.Children.Add(item);
            Boot.Log("map: download entry injected");
        }
        catch (Exception ex)
        {
            try { Boot.Log("map: inject download entry failed: " + ex.Message); } catch { }
        }
    }

    // ------------------------------------------------------------------ 搜索与文件数据
    internal class MapProject
    {
        public long Id;
        public string Name = "";
        public string Slug = "";
        public string Summary = "";
        public long Downloads;
        public string Categories = "";
        public string GameVersions = "";
    }

    internal class MapFileInfo
    {
        public long Id;
        public string DisplayName = "";
        public string FileName = "";
        public long Length;
        public string DownloadUrl = "";
        public string GameVersions = "";
        public int ReleaseType;
        public string Date = "";
    }

    private static readonly JavaScriptSerializer Json = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
    private static string _query = "";
    private static string _version = "";
    private static int _sort = 0; // 0 热度 1 下载量 2 更新 3 名称
    private static int _page = 0;
    private static List<MapProject> _projects = new List<MapProject>();
    private static bool _loadedOnce;
    private static bool _loading;
    private static string _error = "";
    private static string _message = "";
    private static long _expandedId;
    private static List<MapFileInfo> _files = new List<MapFileInfo>();
    private static bool _filesLoading;
    private static string _filesError = "";
    private static long _filesRequestId;
    private static volatile bool _filesDirty;

    private static string HttpsGet(string url, int timeoutMs)
    {
        ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
        HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
        req.UserAgent = "KCLPro-MapBrowser/1.0";
        req.Accept = "application/json";
        req.Timeout = timeoutMs;
        req.ReadWriteTimeout = timeoutMs;
        req.AllowAutoRedirect = true;
        req.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
        using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
        using (Stream s = resp.GetResponseStream())
        using (StreamReader sr = new StreamReader(s, Encoding.UTF8))
            return sr.ReadToEnd();
    }

    private static Dictionary<string, object> AsDict(object o) { return o as Dictionary<string, object>; }
    private static object[] AsArr(object o) { return o as object[]; }
    private static string Str(Dictionary<string, object> d, string key)
    {
        if (d == null) return "";
        object v;
        if (!d.TryGetValue(key, out v) || v == null) return "";
        return Convert.ToString(v) ?? "";
    }
    private static long Long(Dictionary<string, object> d, string key)
    {
        if (d == null) return 0;
        object v;
        if (!d.TryGetValue(key, out v) || v == null) return 0;
        try { return Convert.ToInt64(v); } catch { return 0; }
    }
    private static string FmtCount(long n)
    {
        if (n >= 100000000L) return (n / 100000000.0).ToString("0.#") + "亿";
        if (n >= 10000L) return (n / 10000.0).ToString("0.#") + "万";
        return n.ToString();
    }

    private static string RunSearch(int page)
    {
        var sb = new StringBuilder();
        sb.Append(ApiBase).Append("/mods/search?gameId=432&classId=17&pageSize=20&index=").Append(page * 20);
        int sortField = _sort == 1 ? 6 : _sort == 2 ? 3 : _sort == 3 ? 4 : 2;
        sb.Append("&sortField=").Append(sortField).Append("&sortOrder=").Append(_sort == 3 ? "asc" : "desc");
        if (!string.IsNullOrWhiteSpace(_query)) sb.Append("&searchFilter=").Append(Uri.EscapeDataString(_query.Trim()));
        if (!string.IsNullOrWhiteSpace(_version)) sb.Append("&gameVersion=").Append(Uri.EscapeDataString(_version.Trim()));
        return HttpsGet(sb.ToString(), 20000);
    }

    private static void DoSearch(int page)
    {
        _page = Math.Max(0, page);
        _loading = true;
        _error = "";
        _message = "";
        try
        {
            string raw = RunSearch(_page);
            var root = AsDict(Json.DeserializeObject(raw));
            var arr = AsArr(root != null && root.ContainsKey("data") ? root["data"] : null);
            var next = new List<MapProject>();
            if (arr != null)
            {
                foreach (object o in arr)
                {
                    var d = AsDict(o);
                    if (d == null) continue;
                    var p = new MapProject
                    {
                        Id = Long(d, "id"),
                        Name = Str(d, "name"),
                        Slug = Str(d, "slug"),
                        Summary = Str(d, "summary"),
                        Downloads = Long(d, "downloadCount")
                    };
                    var cats = AsArr(d.ContainsKey("categories") ? d["categories"] : null);
                    if (cats != null)
                    {
                        var names = new List<string>();
                        foreach (object c in cats)
                        {
                            var cd = AsDict(c);
                            if (cd != null && !string.IsNullOrEmpty(Str(cd, "name"))) names.Add(Str(cd, "name"));
                        }
                        p.Categories = string.Join(" / ", names.Take(3));
                    }
                    var idxs = AsArr(d.ContainsKey("latestFilesIndexes") ? d["latestFilesIndexes"] : null);
                    if (idxs != null)
                    {
                        var vers = new List<string>();
                        foreach (object it in idxs)
                        {
                            var id = AsDict(it);
                            string gv = Str(id, "gameVersion");
                            if (!string.IsNullOrEmpty(gv) && !vers.Contains(gv)) vers.Add(gv);
                            if (vers.Count >= 5) break;
                        }
                        p.GameVersions = string.Join(" / ", vers);
                    }
                    next.Add(p);
                }
            }
            _projects = next;
            _loadedOnce = true;
            if (next.Count == 0) _message = KclL.T("没有找到地图，换个关键词或清空版本筛选试试。", "No maps found. Try another keyword or clear the version filter.");
        }
        catch (Exception ex)
        {
            _error = ex.Message;
            _loadedOnce = true;
        }
        finally
        {
            _loading = false;
        }
    }

    private static void LoadFiles(long modId)
    {
        _filesRequestId++;
        long reqId = _filesRequestId;
        _filesLoading = true;
        _filesDirty = false;
        _filesError = "";
        _files = new List<MapFileInfo>();
        Task.Run(() =>
        {
            try
            {
                var sb = new StringBuilder();
                sb.Append(ApiBase).Append("/mods/").Append(modId).Append("/files?pageSize=50");
                if (!string.IsNullOrWhiteSpace(_version)) sb.Append("&gameVersion=").Append(Uri.EscapeDataString(_version.Trim()));
                string raw = HttpsGet(sb.ToString(), 20000);
                var root = AsDict(Json.DeserializeObject(raw));
                var arr = AsArr(root != null && root.ContainsKey("data") ? root["data"] : null);
                var list = new List<MapFileInfo>();
                if (arr != null)
                {
                    foreach (object o in arr)
                    {
                        var d = AsDict(o);
                        if (d == null) continue;
                        string fileName = Str(d, "fileName");
                        string dl = Str(d, "downloadUrl");
                        if (string.IsNullOrEmpty(dl) && !string.IsNullOrEmpty(fileName) && Long(d, "id") > 0)
                        {
                            long fid = Long(d, "id");
                            dl = "https://edge.forgecdn.net/files/" + (fid / 1000) + "/" + (fid % 1000) + "/" + Uri.EscapeDataString(fileName);
                        }
                        var f = new MapFileInfo
                        {
                            Id = Long(d, "id"),
                            DisplayName = string.IsNullOrEmpty(Str(d, "displayName")) ? fileName : Str(d, "displayName"),
                            FileName = fileName,
                            Length = Long(d, "fileLength"),
                            DownloadUrl = dl,
                            ReleaseType = (int)Long(d, "releaseType"),
                            Date = Str(d, "fileDate")
                        };
                        var gvs = AsArr(d.ContainsKey("gameVersions") ? d["gameVersions"] : null);
                        if (gvs != null)
                        {
                            var vs = new List<string>();
                            foreach (object v in gvs)
                            {
                                string sv = Convert.ToString(v) ?? "";
                                if (sv.Length > 0 && !vs.Contains(sv)) vs.Add(sv);
                            }
                            f.GameVersions = string.Join(" / ", vs.Take(6));
                        }
                        list.Add(f);
                    }
                }
                if (reqId == _filesRequestId)
                {
                    _files = list;
                    _filesLoading = false;
                    _filesDirty = true;
                }
            }
            catch (Exception ex)
            {
                if (reqId == _filesRequestId)
                {
                    _filesError = ex.Message;
                    _filesLoading = false;
                    _filesDirty = true;
                }
            }
            NotifyUi();
        });
    }

    private static void NotifyUi()
    {
        try
        {
            var app = Application.Current;
            if (app != null) app.Dispatcher.BeginInvoke(new Action(delegate { }), DispatcherPriority.Background);
        }
        catch { }
    }

    // ------------------------------------------------------------------ 页面
    public static UIElement Build()
    {
        var sp = KclUi.PageStack();
        sp.Children.Add(KclUi.Header(
            KclL.T("地图下载（实验）", "Map Download (Experimental)"),
            KclL.T("原版下载 → 地图（实验）· 从 CurseForge 地图库搜索并一键安装到当前版本存档", "Download → Maps (Experimental) · search CurseForge worlds and install into the selected instance")));

        var notice = new StackPanel();
        var pillRow = new StackPanel { Orientation = Orientation.Horizontal };
        pillRow.Children.Add(KclUi.Pill(KclL.T("实验性功能", "Experimental"), KclUi.Warn, 10));
        var note = KclUi.Label(KclL.T(" 地图下载仍处于实验阶段：数据来自 CurseForge Worlds，经社区镜像访问；安装时会自动识别压缩包内的 level.dat，若重名会自动追加序号，不会覆盖现有存档。", " Experimental: data comes from CurseForge Worlds via a community mirror. Installation detects level.dat inside the zip, renames on conflict and never overwrites existing saves."), 10.6, false, true);
        note.VerticalAlignment = VerticalAlignment.Center;
        note.Margin = new Thickness(6, 0, 0, 0);
        pillRow.Children.Add(note);
        notice.Children.Add(pillRow);
        sp.Children.Add(KclUi.GlassCard(notice, 18, new Thickness(16, 10, 16, 10)));

        // 搜索区
        var searchCard = new StackPanel();
        var searchRow = new Grid();
        searchRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        searchRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var queryBox = KclUi.InputBox(_query, KclL.T("搜索地图名称 / 关键词，例如 OneBlock、冒险、城市", "Search maps, e.g. OneBlock, adventure, city"), false, double.NaN, 34);
        var queryTb = FindBox(queryBox);
        searchRow.Children.Add(queryBox);
        Action doSearchUi = null;
        var searchBtn = KclUi.Button(KclL.T("搜索", "Search"), () => { if (doSearchUi != null) doSearchUi(); }, true, 11.8, true);
        searchBtn.VerticalAlignment = VerticalAlignment.Center;
        searchBtn.Margin = new Thickness(8, 0, 0, 0);
        Grid.SetColumn(searchBtn, 1);
        searchRow.Children.Add(searchBtn);
        searchCard.Children.Add(searchRow);

        var filterRow = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) };
        filterRow.Children.Add(KclUi.Label(KclL.T("版本筛选", "Version"), 11, false, true));
        var verBox = KclUi.InputBox(_version, "全部", false, 120, 30);
        verBox.Margin = new Thickness(6, 0, 12, 0);
        var verTb = FindBox(verBox);
        filterRow.Children.Add(verBox);
        string[] sortNames = new string[] { KclL.T("热门", "Popular"), KclL.T("下载最多", "Most downloaded"), KclL.T("最近更新", "Updated"), KclL.T("名称", "Name") };
        for (int i = 0; i < sortNames.Length; i++)
        {
            int si = i;
            var sb = KclUi.Button(sortNames[i], () =>
            {
                _sort = si;
                KclHub.Open("mapdownload", false, true);
            }, false, 10.8, true);
            if (si == _sort) sb.Background = new SolidColorBrush(Color.FromArgb(204, 45, 122, 238));
            sb.Margin = new Thickness(0, 0, 6, 0);
            filterRow.Children.Add(sb);
        }
        searchCard.Children.Add(filterRow);
        var statusLabel = KclUi.Label("", 10.6, false, true);
        statusLabel.Margin = new Thickness(0, 6, 0, 0);
        searchCard.Children.Add(statusLabel);
        sp.Children.Add(KclUi.GlassCard(searchCard, 18, new Thickness(16, 12, 16, 12)));

        // 结果列表
        var listHost = new StackPanel();
        sp.Children.Add(listHost);

        // 下载任务
        var taskHost = new StackPanel();
        var taskCard = new StackPanel();
        taskCard.Children.Add(KclUi.Label(KclL.T("地图下载任务", "Map downloads"), 14, true));
        taskCard.Children.Add(KclUi.Label(KclL.T("下载完成后自动解压到当前选中版本的 saves 目录；关闭页面后下载仍会继续。", "Downloads keep running in the background and are installed into the selected instance's saves folder automatically."), 10.4, false, true));
        taskHost.Margin = new Thickness(0, 8, 0, 0);
        taskCard.Children.Add(taskHost);
        var taskCardGrid = KclUi.GlassCard(taskCard, 18, new Thickness(16, 12, 16, 12));
        taskCardGrid.Margin = new Thickness(0, 10, 0, 0);
        sp.Children.Add(taskCardGrid);

        Action refreshTasks = null;
        refreshTasks = () =>
        {
            var snapshot = MapDownloadService.Snapshot();
            string key = "";
            foreach (var t in snapshot) key += t.Id + ":" + t.Status + ":" + ((int)(t.Total > 0 ? t.Done * 100 / t.Total : 0)) + ":" + t.Error + ";";
            if (taskHost.Tag as string == key) return;
            taskHost.Tag = key;
            taskHost.Children.Clear();
            if (snapshot.Count == 0)
            {
                taskHost.Children.Add(KclUi.Label(KclL.T("暂无下载任务。点击地图文件右侧「下载并安装」即可开始。", "No downloads yet. Pick a map file and click Download & Install."), 11, false, true));
                return;
            }
            foreach (var it in snapshot.ToList())
            {
                var item = it;
                var row = new StackPanel { Margin = new Thickness(0, 5, 0, 5) };
                var top = new Grid();
                top.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                var nm = KclUi.Label(it.ModName + "  ·  " + it.FileName, 11.8, true, false, false);
                nm.TextTrimming = TextTrimming.CharacterEllipsis;
                top.Children.Add(nm);
                string st = it.Status == "Queued" ? KclL.T("排队中", "Queued") : it.Status == "Downloading" ? KclL.T("下载中", "Downloading") : it.Status == "Installing" ? KclL.T("安装中", "Installing") : it.Status == "Done" ? KclL.T("已安装", "Installed") : it.Status == "Failed" ? KclL.T("失败", "Failed") : KclL.T("已取消", "Canceled");
                Color sc = it.Status == "Done" ? KclUi.Good : it.Status == "Failed" ? KclUi.Bad : it.Status == "Canceled" ? KclUi.Warn : KclUi.Accent2;
                var stl = KclUi.Label(st, 10.5, true);
                stl.Foreground = new SolidColorBrush(sc);
                Grid.SetColumn(stl, 1);
                top.Children.Add(stl);
                row.Children.Add(top);
                double pct = it.Total > 0 ? Math.Min(100, it.Done * 100.0 / it.Total) : (it.Status == "Done" ? 100 : 0);
                row.Children.Add(new ProgressBar { Height = 5, Minimum = 0, Maximum = 100, Value = pct, Margin = new Thickness(0, 4, 0, 4), Foreground = new SolidColorBrush(sc), Background = KclUi.B(0x30, 0xFF, 0xFF, 0xFF), BorderThickness = new Thickness(0) });
                var bottom = new Grid();
                bottom.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                bottom.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                string detail = it.Status == "Done"
                    ? KclL.T("已安装到：", "Installed to: ") + it.InstalledPath
                    : KclL.T("已下载 ", "Downloaded ") + KclUtil.FmtBytes(it.Done) + (it.Total > 0 ? " / " + KclUtil.FmtBytes(it.Total) : "") + "  ·  " + pct.ToString("0") + "%" + (it.Status == "Downloading" && it.SpeedBps > 0 ? "  ·  " + KclUtil.FmtBytes(it.SpeedBps) + "/s" : "");
                if (!string.IsNullOrEmpty(it.Error)) detail += "  ·  " + it.Error;
                var dl = KclUi.Label(detail, 10.2, false, true, false);
                dl.TextTrimming = TextTrimming.CharacterEllipsis;
                bottom.Children.Add(dl);
                var acts = new StackPanel { Orientation = Orientation.Horizontal };
                if (it.Status == "Downloading" || it.Status == "Queued" || it.Status == "Installing")
                    acts.Children.Add(KclUi.LinkButton(KclL.T("取消", "Cancel"), () => MapDownloadService.Cancel(item), 10.4));
                if (it.Status == "Failed" || it.Status == "Canceled")
                    acts.Children.Add(KclUi.LinkButton(KclL.T("重试", "Retry"), () => { MapDownloadService.Retry(item); }, 10.4));
                if (it.Status == "Done" && !string.IsNullOrEmpty(it.InstalledPath))
                    acts.Children.Add(KclUi.LinkButton(KclL.T("打开存档目录", "Open folder"), () => { try { KclUtil.OpenPath(Path.GetDirectoryName(it.InstalledPath)); } catch { } }, 10.4));
                acts.Children.Add(KclUi.LinkButton(KclL.T("移除", "Remove"), () => { MapDownloadService.Remove(item); }, 10.4));
                foreach (UIElement ch in acts.Children) if (ch is FrameworkElement fe) fe.Margin = new Thickness(8, 0, 0, 0);
                Grid.SetColumn(acts, 1);
                bottom.Children.Add(acts);
                row.Children.Add(bottom);
                taskHost.Children.Add(row);
                taskHost.Children.Add(KclUi.Divider(3));
            }
        };

        Action renderList = null;
        renderList = () =>
        {
            listHost.Children.Clear();
            if (_loading)
            {
                listHost.Children.Add(KclUi.Label(KclL.T("正在加载地图列表…", "Loading maps…"), 12, false, true));
                return;
            }
            if (!string.IsNullOrEmpty(_error))
            {
                var er = new StackPanel();
                er.Children.Add(KclUi.Label(KclL.T("加载失败：", "Load failed: ") + _error, 12, false, true));
                er.Children.Add(KclUi.Button(KclL.T("重试", "Retry"), () => { DoSearch(_page); renderList(); }, true, 11.2, true));
                listHost.Children.Add(KclUi.GlassCard(er, 16, new Thickness(14, 10, 14, 10)));
                return;
            }
            if (!_loadedOnce)
            {
                listHost.Children.Add(KclUi.Label(KclL.T("输入关键词后点击搜索，或直接浏览当前热门地图。", "Type a keyword and press Search, or browse popular maps below."), 11.5, false, true));
                return;
            }
            if (_projects.Count == 0)
            {
                listHost.Children.Add(KclUi.Label(string.IsNullOrEmpty(_message) ? KclL.T("没有结果", "No results") : _message, 11.5, false, true));
                return;
            }
            int idx = 0;
            foreach (var p in _projects.ToList())
            {
                var proj = p;
                if (idx++ >= 30) break;
                var card = new StackPanel();
                var head = new Grid();
                head.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                var left = new StackPanel();
                var nameRow = new StackPanel { Orientation = Orientation.Horizontal };
                nameRow.Children.Add(KclUi.Label(proj.Name ?? "未命名地图", 13.5, true));
                if (!string.IsNullOrEmpty(proj.Categories))
                {
                    var cat = KclUi.Label("  " + proj.Categories, 10.4, false, true);
                    cat.VerticalAlignment = VerticalAlignment.Center;
                    nameRow.Children.Add(cat);
                }
                left.Children.Add(nameRow);
                string meta = KclL.T("下载 ", "Downloads ") + FmtCount(proj.Downloads);
                if (!string.IsNullOrEmpty(proj.GameVersions)) meta += "  ·  " + KclL.T("支持版本 ", "Versions ") + proj.GameVersions;
                var ml = KclUi.Label(meta, 10.3, false, true);
                ml.Margin = new Thickness(0, 2, 0, 0);
                left.Children.Add(ml);
                var sum = KclUi.Label(proj.Summary ?? "", 11, false, true, true);
                sum.Margin = new Thickness(0, 5, 0, 0);
                sum.MaxHeight = 48;
                sum.TextTrimming = TextTrimming.CharacterEllipsis;
                left.Children.Add(sum);
                head.Children.Add(left);
                var btns = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Top };
                var toggleLabel = _expandedId == proj.Id ? KclL.T("收起文件", "Hide files") : KclL.T("查看文件", "Files");
                var toggle = KclUi.Button(toggleLabel, () =>
                {
                    if (_expandedId == proj.Id)
                    {
                        _expandedId = 0;
                        _files = new List<MapFileInfo>();
                        _filesError = "";
                        _filesDirty = false;
                    }
                    else
                    {
                        _expandedId = proj.Id;
                        LoadFiles(proj.Id);
                    }
                    KclHub.Open("mapdownload", false, true);
                }, _expandedId == proj.Id, 10.8, true);
                btns.Children.Add(toggle);
                var openLink = KclUi.LinkButton(KclL.T("网页 ↗", "Web ↗"), () =>
                {
                    try { Process.Start(new ProcessStartInfo("https://www.curseforge.com/minecraft/worlds/" + Uri.EscapeDataString(proj.Slug ?? "")) { UseShellExecute = true }); } catch { }
                }, 10.4);
                openLink.VerticalAlignment = VerticalAlignment.Center;
                openLink.Margin = new Thickness(8, 0, 0, 0);
                btns.Children.Add(openLink);
                Grid.SetColumn(btns, 1);
                head.Children.Add(btns);
                card.Children.Add(head);

                if (_expandedId == proj.Id)
                {
                    card.Children.Add(KclUi.Divider(6));
                    if (_filesLoading)
                    {
                        card.Children.Add(KclUi.Label(KclL.T("正在读取地图文件列表…", "Loading files…"), 11, false, true));
                    }
                    else if (!string.IsNullOrEmpty(_filesError))
                    {
                        card.Children.Add(KclUi.Label(KclL.T("文件列表读取失败：", "Failed to load files: ") + _filesError, 11, false, true));
                    }
                    else if (_files.Count == 0)
                    {
                        card.Children.Add(KclUi.Label(KclL.T("这个地图暂时没有可下载的文件。", "No downloadable files for this map."), 11, false, true));
                    }
                    else
                    {
                        int shown = 0;
                        foreach (var f in _files.ToList())
                        {
                            if (shown++ >= 12) break;
                            var file = f;
                            var frow = new Grid { Margin = new Thickness(0, 3, 0, 3) };
                            frow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                            frow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                            var fl = new StackPanel();
                            var fn = KclUi.Label(file.DisplayName, 11.8, true, false, false);
                            fn.TextTrimming = TextTrimming.CharacterEllipsis;
                            fl.Children.Add(fn);
                            string fmeta = file.FileName + "  ·  " + KclUtil.FmtBytes(file.Length);
                            if (!string.IsNullOrEmpty(file.GameVersions)) fmeta += "  ·  MC " + file.GameVersions;
                            if (file.ReleaseType == 2) fmeta += "  ·  beta";
                            else if (file.ReleaseType == 3) fmeta += "  ·  alpha";
                            var fml = KclUi.Label(fmeta, 10.1, false, true, false);
                            fml.TextTrimming = TextTrimming.CharacterEllipsis;
                            fl.Children.Add(fml);
                            frow.Children.Add(fl);
                            var dlBtn = KclUi.Button(KclL.T("下载并安装", "Download & install"), () =>
                            {
                                if (string.IsNullOrEmpty(file.DownloadUrl))
                                {
                                    KclHub.ShowToast(KclL.T("该文件没有可用的下载地址", "No download URL for this file"), true);
                                    return;
                                }
                                var inst = KclUtil.Selected;
                                if (inst == null)
                                {
                                    KclHub.ShowToast(KclL.T("请先在「版本管理」选择一个游戏版本，再安装地图", "Select a game version first"), true);
                                    return;
                                }
                                MapDownloadService.Start(proj.Name, file);
                                KclHub.ShowToast(KclL.T("已开始下载地图：", "Map download started: ") + proj.Name);
                            }, true, 10.8, true);
                            dlBtn.VerticalAlignment = VerticalAlignment.Center;
                            Grid.SetColumn(dlBtn, 1);
                            frow.Children.Add(dlBtn);
                            card.Children.Add(frow);
                        }
                        if (_files.Count > 12)
                            card.Children.Add(KclUi.Label(KclL.T("仅显示前 12 个文件；可在网页查看全部版本。", "Showing first 12 files; open the web page for all versions."), 10.2, false, true));
                    }
                }
                var wrap = KclUi.GlassCard(card, 18, new Thickness(16, 12, 16, 12));
                wrap.Margin = new Thickness(0, 0, 0, 10);
                listHost.Children.Add(wrap);
            }

            // 分页
            var pager = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 4, 0, 8) };
            var prev = KclUi.Button(KclL.T("上一页", "Prev"), () => { DoSearch(_page - 1); renderList(); }, false, 11, true);
            prev.IsEnabled = _page > 0;
            pager.Children.Add(prev);
            var pageLbl = KclUi.Label(KclL.T(" 第 ", " Page ") + (_page + 1) + KclL.T(" 页 ", " "), 11, false, true);
            pageLbl.VerticalAlignment = VerticalAlignment.Center;
            pageLbl.Margin = new Thickness(10, 0, 10, 0);
            pager.Children.Add(pageLbl);
            var next = KclUi.Button(KclL.T("下一页", "Next"), () => { DoSearch(_page + 1); renderList(); }, false, 11, true);
            pager.Children.Add(next);
            listHost.Children.Add(pager);
        };

        doSearchUi = () =>
        {
            if (queryTb != null) _query = (queryTb.Text ?? "").Trim();
            if (verTb != null) _version = (verTb.Text ?? "").Trim();
            _expandedId = 0;
            _files = new List<MapFileInfo>();
            _filesDirty = false;
            renderList();
            statusLabel.Text = KclL.T("正在搜索…", "Searching…");
            Task.Run(() =>
            {
                DoSearch(0);
                try
                {
                    Application.Current.Dispatcher.BeginInvoke(new Action(delegate
                    {
                        try
                        {
                            statusLabel.Text = _loading ? KclL.T("正在搜索…", "Searching…") : (string.IsNullOrEmpty(_error) ? KclL.T("共找到 ", "Found ") + _projects.Count + KclL.T(" 个地图", " maps") : KclL.T("加载失败：", "Load failed: ") + _error);
                            renderList();
                            refreshTasks();
                        }
                        catch { }
                    }));
                }
                catch { }
            });
        };

        // 初始加载
        if (!_loadedOnce && !_loading)
        {
            _loading = true;
            statusLabel.Text = KclL.T("正在加载热门地图…", "Loading popular maps…");
            Task.Run(() =>
            {
                DoSearch(0);
                try
                {
                    Application.Current.Dispatcher.BeginInvoke(new Action(delegate
                    {
                        try
                        {
                            statusLabel.Text = string.IsNullOrEmpty(_error) ? KclL.T("共找到 ", "Found ") + _projects.Count + KclL.T(" 个地图", " maps") : KclL.T("加载失败：", "Load failed: ") + _error;
                            renderList();
                        }
                        catch { }
                    }));
                }
                catch { }
            });
        }
        else
        {
            statusLabel.Text = _loading ? KclL.T("正在搜索…", "Searching…") : (string.IsNullOrEmpty(_error) ? KclL.T("共找到 ", "Found ") + _projects.Count + KclL.T(" 个地图", " maps") : KclL.T("加载失败：", "Load failed: ") + _error);
        }
        renderList();
        refreshTasks();

        var timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(450) };
        timer.Tick += delegate
        {
            try
            {
                refreshTasks();
                if (_filesLoading || _filesDirty)
                {
                    _filesDirty = false;
                    KclHub.Open("mapdownload", false, true);
                }
            }
            catch { }
        };
        listHost.Loaded += delegate { try { timer.Start(); } catch { } };
        listHost.Unloaded += delegate { try { timer.Stop(); } catch { } };
        return KclUi.Scroll(sp, 10);
    }

    private static TextBox FindBox(DependencyObject root)
    {
        if (root == null) return null;
        var tb = root as TextBox;
        if (tb != null) return tb;
        int n = VisualTreeHelper.GetChildrenCount(root);
        for (int i = 0; i < n; i++)
        {
            var found = FindBox(VisualTreeHelper.GetChild(root, i));
            if (found != null) return found;
        }
        return null;
    }

    // ------------------------------------------------------------------ 下载与安装服务
    internal class MapTask
    {
        public string Id = Guid.NewGuid().ToString("N");
        public string ModName = "";
        public string FileName = "";
        public string DownloadUrl = "";
        public string SaveDir = "";
        public string DestZip = "";
        public string InstalledPath = "";
        public long Total;
        public long Done;
        public long SpeedBps;
        public string Status = "Queued";
        public string Error = "";
        [NonSerialized] public volatile bool CancelRequested;
        [NonSerialized] public HttpWebRequest Request;
    }

    internal static class MapDownloadService
    {
        private static readonly List<MapTask> Tasks = new List<MapTask>();
        private static readonly object Gate = new object();

        public static string MapDir
        {
            get
            {
                string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "KCLPro", "maps");
                try { Directory.CreateDirectory(dir); } catch { }
                return dir;
            }
        }

        public static List<MapTask> Snapshot()
        {
            lock (Gate)
            {
                return Tasks.Select(t => new MapTask
                {
                    Id = t.Id, ModName = t.ModName, FileName = t.FileName, DownloadUrl = t.DownloadUrl,
                    SaveDir = t.SaveDir, DestZip = t.DestZip, InstalledPath = t.InstalledPath,
                    Total = t.Total, Done = t.Done, SpeedBps = t.SpeedBps, Status = t.Status, Error = t.Error
                }).ToList();
            }
        }

        public static MapTask Start(string modName, MapFileInfo file)
        {
            var inst = KclUtil.Selected;
            if (inst == null) return null;
            string baseDir = !string.IsNullOrEmpty(inst.PathIndie) ? inst.PathIndie : inst.PathVersion;
            if (string.IsNullOrEmpty(baseDir)) return null;
            string safeName = Sanitize(file.FileName);
            if (string.IsNullOrEmpty(safeName)) safeName = Sanitize(modName) + ".zip";
            var task = new MapTask
            {
                ModName = modName ?? "Map",
                FileName = safeName,
                DownloadUrl = file.DownloadUrl ?? "",
                SaveDir = Path.Combine(baseDir, "saves"),
                DestZip = Path.Combine(MapDir, safeName),
                Total = file.Length
            };
            lock (Gate) Tasks.Insert(0, task);
            StartWorker(task);
            return task;
        }

        public static void Retry(MapTask snap)
        {
            MapTask task = null;
            lock (Gate) task = Tasks.FirstOrDefault(t => t.Id == snap.Id);
            if (task == null)
            {
                task = new MapTask
                {
                    Id = snap.Id, ModName = snap.ModName, FileName = snap.FileName, DownloadUrl = snap.DownloadUrl,
                    SaveDir = snap.SaveDir, DestZip = snap.DestZip, Total = snap.Total
                };
                lock (Gate) Tasks.Insert(0, task);
            }
            task.CancelRequested = false;
            task.Error = "";
            task.Status = "Queued";
            task.Done = 0;
            task.InstalledPath = "";
            StartWorker(task);
        }

        public static void Cancel(MapTask snap)
        {
            MapTask task = null;
            lock (Gate) task = Tasks.FirstOrDefault(t => t.Id == snap.Id);
            if (task == null) return;
            task.CancelRequested = true;
            try { if (task.Request != null) task.Request.Abort(); } catch { }
            lock (Gate)
            {
                if (task.Status == "Queued" || task.Status == "Downloading" || task.Status == "Installing")
                {
                    task.Status = "Canceled";
                    task.SpeedBps = 0;
                }
            }
        }

        public static void Remove(MapTask snap)
        {
            lock (Gate) Tasks.RemoveAll(t => t.Id == snap.Id && t.Status != "Downloading" && t.Status != "Installing");
        }

        private static void StartWorker(MapTask task)
        {
            var th = new Thread(delegate ()
            {
                var sw = Stopwatch.StartNew();
                long lastBytes = 0;
                try
                {
                    if (string.IsNullOrEmpty(task.DownloadUrl)) throw new Exception("没有下载地址");
                    task.Status = "Downloading";
                    string part = task.DestZip + ".part";
                    try { if (File.Exists(task.DestZip)) File.Delete(task.DestZip); } catch { }
                    Exception lastErr = null;
                    string[] urls = BuildUrls(task.DownloadUrl);
                    for (int attempt = 0; attempt < urls.Length; attempt++)
                    {
                        try
                        {
                            task.CancelRequested = false;
                            DownloadOne(urls[attempt], part, task, sw, lastBytes);
                            lastErr = null;
                            break;
                        }
                        catch (Exception ex)
                        {
                            if (task.CancelRequested) throw new OperationCanceledException();
                            lastErr = ex;
                        }
                    }
                    if (lastErr != null) throw lastErr;
                    if (task.CancelRequested) throw new OperationCanceledException();
                    if (File.Exists(task.DestZip)) File.Delete(task.DestZip);
                    File.Move(part, task.DestZip);
                    task.Status = "Installing";
                    task.SpeedBps = 0;
                    string installed = InstallZip(task.DestZip, task.SaveDir, task.ModName);
                    task.InstalledPath = installed;
                    task.Status = "Done";
                    try { File.Delete(task.DestZip); } catch { }
                    try { KclHub.ShowToast(KclL.T("地图已安装到存档：", "Map installed: ") + Path.GetFileName(installed)); } catch { }
                }
                catch (OperationCanceledException)
                {
                    task.Status = "Canceled";
                    task.SpeedBps = 0;
                }
                catch (Exception ex)
                {
                    if (task.CancelRequested) task.Status = "Canceled";
                    else
                    {
                        task.Status = "Failed";
                        task.Error = KclUtil.CleanError(ex);
                    }
                    task.SpeedBps = 0;
                }
                finally
                {
                    task.Request = null;
                }
            });
            th.IsBackground = true;
            th.Name = "KclMapDownload";
            th.Start();
        }

        private static string[] BuildUrls(string original)
        {
            var list = new List<string>();
            try
            {
                string mirror = original
                    .Replace("edge.forgecdn.net", "mod.mcimirror.top")
                    .Replace("mediafilez.forgecdn.net", "mod.mcimirror.top")
                    .Replace("media.forgecdn.net", "mod.mcimirror.top")
                    .Replace("api.curseforge.com", "mod.mcimirror.top/curseforge");
                if (!string.Equals(mirror, original, StringComparison.OrdinalIgnoreCase)) list.Add(mirror);
            }
            catch { }
            if (!list.Contains(original)) list.Add(original);
            return list.ToArray();
        }

        private static void DownloadOne(string url, string part, MapTask task, Stopwatch sw, long startDone)
        {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
            req.UserAgent = "KCLPro-MapDownload/1.0";
            req.Timeout = 20000;
            req.ReadWriteTimeout = 60000;
            req.AllowAutoRedirect = true;
            req.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
            task.Request = req;
            using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
            using (Stream input = resp.GetResponseStream())
            using (FileStream output = new FileStream(part, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                if (resp.ContentLength > 0) task.Total = resp.ContentLength;
                byte[] buffer = new byte[65536];
                int n;
                long lastTick = 0;
                while ((n = input.Read(buffer, 0, buffer.Length)) > 0)
                {
                    if (task.CancelRequested) throw new OperationCanceledException();
                    output.Write(buffer, 0, n);
                    task.Done += n;
                    long ms = sw.ElapsedMilliseconds;
                    if (ms - lastTick >= 300)
                    {
                        double sec = Math.Max(0.001, (ms - lastTick) / 1000.0);
                        task.SpeedBps = (long)((task.Done - startDone) / Math.Max(0.05, ms / 1000.0));
                        lastTick = ms;
                    }
                }
            }
        }

        private static string InstallZip(string zipPath, string savesDir, string mapName)
        {
            if (string.IsNullOrEmpty(savesDir)) throw new Exception("未找到存档目录");
            string tmp = Path.Combine(Path.GetTempPath(), "KCLPro_map_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tmp);
            try
            {
                try
                {
                    ZipFile.ExtractToDirectory(zipPath, tmp);
                }
                catch (Exception ex)
                {
                    throw new Exception("地图压缩包解压失败：" + KclUtil.CleanError(ex));
                }
                string[] levelFiles = Directory.GetFiles(tmp, "level.dat", SearchOption.AllDirectories);
                if (levelFiles == null || levelFiles.Length == 0)
                    throw new Exception("压缩包内没有找到 level.dat，可能不是标准 Minecraft 地图存档");
                // 取目录层级最浅的 level.dat 所在目录作为世界根目录
                string worldDir = levelFiles.OrderBy(f => f.Split(Path.DirectorySeparatorChar).Length).Select(f => Path.GetDirectoryName(f)).First();
                string baseName = SafeName(string.IsNullOrWhiteSpace(mapName) ? Path.GetFileNameWithoutExtension(zipPath) : mapName);
                if (baseName.Length > 60) baseName = baseName.Substring(0, 60).Trim();
                if (baseName.Length == 0) baseName = "DownloadedMap";
                Directory.CreateDirectory(savesDir);
                string dest = Path.Combine(savesDir, baseName);
                for (int i = 2; Directory.Exists(dest) || File.Exists(dest); i++)
                    dest = Path.Combine(savesDir, baseName + " (" + i + ")");
                CopyDirectory(worldDir, dest);
                return dest;
            }
            finally
            {
                try { Directory.Delete(tmp, true); } catch { }
            }
        }

        private static void CopyDirectory(string src, string dst)
        {
            Directory.CreateDirectory(dst);
            foreach (string file in Directory.GetFiles(src, "*", SearchOption.AllDirectories))
            {
                string rel = file.Substring(src.Length).TrimStart('\\', '/');
                string target = Path.Combine(dst, rel);
                string parent = Path.GetDirectoryName(target);
                if (!string.IsNullOrEmpty(parent)) Directory.CreateDirectory(parent);
                File.Copy(file, target, true);
            }
        }

        private static string SafeName(string s)
        {
            if (string.IsNullOrWhiteSpace(s)) return "";
            var sb = new StringBuilder();
            foreach (char c in s.Trim())
            {
                if (c < 32 || c == '/' || c == '\\' || c == ':' || c == '*' || c == '?' || c == '"' || c == '<' || c == '>' || c == '|') sb.Append('_');
                else sb.Append(c);
            }
            return sb.ToString().Trim().TrimEnd('.');
        }

        private static string Sanitize(string s) { return SafeName(s); }
    }
}