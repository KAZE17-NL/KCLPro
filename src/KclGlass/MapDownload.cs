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
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace KclGlass;

/// <summary>PCL 原版下载页的地图子页（直接挂到 PanMainRight，使用 PCL 自己的 PageChange 动画）。</summary>
public class MapDownloadPage : PCL.MyPageRight
{
    public PCL.MyScrollViewer ScrollHost { get; private set; }

    public MapDownloadPage()
    {
        try
        {
            PanScroll = "Content";
            var sv = new PCL.MyScrollViewer
            {
                Name = "Content",
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalContentAlignment = HorizontalAlignment.Stretch,
                VerticalContentAlignment = VerticalAlignment.Top
            };
            ScrollHost = sv;
            Child = sv;
        }
        catch (Exception ex)
        {
            Child = new TextBlock { Text = "地图页加载失败：" + ex.Message, Margin = new Thickness(20) };
        }
    }
}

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
                try { OpenNativeMap(); } catch (Exception ex) { try { Boot.Log("map: open native: " + ex.Message); } catch { } }
            };
            pan.Children.Add(item);
            Boot.Log("map: download entry injected");
        }
        catch (Exception ex)
        {
            try { Boot.Log("map: inject download entry failed: " + ex.Message); } catch { }
        }
    }

    // ------------------------------------------------------------------ 原生下载右页承载

    private static MapDownloadPage _nativePage;
    private static PCL.MyScrollViewer _nativeScroll;

    private static MapDownloadPage EnsureNativePage()
    {
        if (_nativePage != null) return _nativePage;
        var page = new MapDownloadPage();
        _nativePage = page;
        _nativeScroll = page.ScrollHost;
        return page;
    }

    private static void RefreshNativeMap(bool keepScroll = true)
    {
        try
        {
            EnsureNativePage();
            if (_nativeScroll == null) return;
            double off = keepScroll ? _nativeScroll.VerticalOffset : 0;
            var sp = BuildStack();
            _nativeScroll.Content = sp;
            if (off > 0 && _nativePage != null)
            {
                _nativePage.Dispatcher.BeginInvoke(new Action(delegate
                {
                    try { _nativeScroll.ScrollToVerticalOffset(off); } catch { }
                }), DispatcherPriority.Background);
            }
        }
        catch (Exception ex)
        {
            try { Boot.Log("map: refresh native failed: " + ex.Message); } catch { }
        }
    }

    /// <summary>在 PCL 原版下载页（PanMainRight）内打开地图页面，复用原版切换动画，不进入 KCL 工作台。</summary>
    private static void OpenNativeMap()
    {
        var page = EnsureNativePage();
        RefreshNativeMap(false);
        try
        {
            object frm = PCL.ModMain.FrmMain;
            if (frm == null) return;
            var panProp = frm.GetType().GetProperty("PanMainRight", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic);
            var pan = panProp != null ? panProp.GetValue(frm, null) as Border : null;
            if (pan == null) return;
            if (ReferenceEquals(pan.Child, page))
            {
                try { _nativeScroll.ScrollToVerticalOffset(0); } catch { }
                return;
            }
            bool switched = false;
            try
            {
                var run = typeof(PCL.PageDownloadLeft).GetMethod("PageChangeRun", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic);
                if (run != null)
                {
                    run.Invoke(null, new object[] { page });
                    switched = true;
                }
            }
            catch (Exception ex) { try { Boot.Log("map: native PageChangeRun: " + ex.Message); } catch { } }
            if (!switched)
            {
                try { pan.Child = page; page.PageOnEnter(); } catch { }
            }
            try { _nativeScroll.ScrollToVerticalOffset(0); } catch { }
            try { Boot.Log("map: opened in native download page"); } catch { }
        }
        catch (Exception ex)
        {
            try { Boot.Log("map: open native failed: " + ex.Message); } catch { }
        }
    }

    private static void NativeHint(string message, bool error = false)
    {
        try
        {
            var app = Application.Current;
            if (app != null && app.Dispatcher != null && !app.Dispatcher.CheckAccess())
            {
                app.Dispatcher.BeginInvoke(new Action(delegate { NativeHint(message, error); }));
                return;
            }
            PCL.ModMain.Hint(message ?? "", error ? PCL.ModMain.HintType.Red : PCL.ModMain.HintType.Blue, false);
        }
        catch { }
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
        public string LogoUrl = "";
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
    private static long _viewProjectId;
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
    private static string ReadLogo(Dictionary<string, object> d)
    {
        try
        {
            var logo = AsDict(d != null && d.ContainsKey("logo") ? d["logo"] : null);
            if (logo == null) return "";
            string u = Str(logo, "thumbnailUrl");
            if (string.IsNullOrEmpty(u)) u = Str(logo, "url");
            return u ?? "";
        }
        catch { return ""; }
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
                        Downloads = Long(d, "downloadCount"),
                        LogoUrl = ReadLogo(d)
                    };
                    if (string.IsNullOrEmpty(p.LogoUrl)) p.LogoUrl = "";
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
        return KclUi.Scroll(BuildStack(), 10);
    }

private const string DownloadIcon = "M448 96h128v448l160-160 90 90-314 314-314-314 90-90 160 160V96z";
    private const string CloseIcon = "M810 274l-238 238 238 238-66 66-238-238-238 238-66-66 238-238-238-238 66-66 238 238 238-238z";
    private const string PagerPrevIcon = "M650.752 278.357333l-241.322667 241.365334 241.322667 241.365333a42.666667 42.666667 0 1 1-60.330667 60.330667l-271.530666-271.530667a42.453333 42.453333 0 0 1-11.818667-22.613333l-0.597333-5.034667v-5.034667a42.496 42.496 0 0 1 12.416-27.648l271.530666-271.530666a42.666667 42.666667 0 0 1 60.330667 60.330666z";
    private const string PagerNextIcon = "M404.309333 278.357333l241.322667 241.365334-241.322667 241.365333a42.666667 42.666667 0 1 0 60.330667 60.330667l271.530667-271.530667a42.453333 42.453333 0 0 0 11.818666-22.613333l0.597334-5.034667v-5.034667a42.496 42.496 0 0 0-12.416-27.648L464.64 218.026667a42.666667 42.666667 0 0 0-60.330667 60.330666z";

    private static StackPanel BuildStack()
    {
        var root = new StackPanel { Margin = new Thickness(25) };
        if (_viewProjectId > 0)
        {
            var detail = _projects.FirstOrDefault(p => p.Id == _viewProjectId);
            if (detail != null)
            {
                BuildDetailView(root, detail);
                return root;
            }
            _viewProjectId = 0;
        }
        BuildListView(root);
        return root;
    }

    // ------------------------------------------------------------------ 列表页（仿原版资源下载页）
    private static void BuildListView(StackPanel root)
    {
        var searchCard = new PCL.MyCard
        {
            Title = KclL.T("地图（实验）", "Maps (Experimental)"),
            Margin = new Thickness(0, 0, 0, 15),
            UseAnimation = false
        };
        var body = new StackPanel { Margin = new Thickness(25, 40, 25, 15) };
        body.Children.Add(new PCL.MyHint
        {
            Text = KclL.T("实验性功能：地图数据来自 CurseForge Worlds（经社区镜像访问）。安装时会自动识别压缩包内的 level.dat，若重名会自动追加序号，不会覆盖现有存档。", "Experimental: map data comes from CurseForge Worlds via a community mirror. Installation detects level.dat in the zip, renames on conflict and never overwrites existing saves."),
            Theme = PCL.MyHint.Themes.Yellow,
            Margin = new Thickness(0, 0, 0, 11)
        });

        var grid = new Grid { Margin = new Thickness(0, 0, 0, 8) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.3, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(28) });
        grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(9) });
        grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(28) });

        var nameLabel = new TextBlock { Text = KclL.T("名称", "Name"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 18, 0) };
        grid.Children.Add(nameLabel);
        var queryBox = new PCL.MyTextBox
        {
            Text = _query ?? "",
            HintText = KclL.T("搜索地图名称 / 关键词，例如 OneBlock、冒险、城市", "Search maps, e.g. OneBlock, adventure, city"),
            VerticalAlignment = VerticalAlignment.Stretch
        };
        Grid.SetColumn(queryBox, 1);
        Grid.SetColumnSpan(queryBox, 3);
        grid.Children.Add(queryBox);

        var verLabel = new TextBlock { Text = KclL.T("版本", "Version"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 18, 0) };
        Grid.SetRow(verLabel, 2);
        grid.Children.Add(verLabel);
        var verBox = new PCL.MyTextBox
        {
            Text = _version ?? "",
            HintText = KclL.T("全部（可自行输入，如 1.21.1）", "All (e.g. 1.21.1)"),
            VerticalAlignment = VerticalAlignment.Stretch
        };
        Grid.SetRow(verBox, 2);
        Grid.SetColumn(verBox, 1);
        grid.Children.Add(verBox);
        var sortLabel = new TextBlock { Text = KclL.T("排序", "Sort"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(18, 0, 18, 0) };
        Grid.SetRow(sortLabel, 2);
        Grid.SetColumn(sortLabel, 2);
        grid.Children.Add(sortLabel);
        var sortCombo = new PCL.MyComboBox { VerticalAlignment = VerticalAlignment.Stretch };
        string[] sortNames = new string[] { KclL.T("热门", "Popular"), KclL.T("下载最多", "Most downloaded"), KclL.T("最近更新", "Updated"), KclL.T("名称", "Name") };
        foreach (var sn in sortNames) sortCombo.Items.Add(new PCL.MyComboBoxItem { Content = sn });
        if (_sort >= 0 && _sort < sortCombo.Items.Count) sortCombo.SelectedIndex = _sort;
        Grid.SetRow(sortCombo, 2);
        Grid.SetColumn(sortCombo, 3);
        grid.Children.Add(sortCombo);
        body.Children.Add(grid);

        var btnRow = new StackPanel { Orientation = Orientation.Horizontal, Height = 35, Margin = new Thickness(0, 4, 0, 0) };
        var statusLabel = new TextBlock
        {
            Text = "",
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(16, 0, 0, 0),
            FontSize = 12,
            TextTrimming = TextTrimming.CharacterEllipsis
        };
        try { statusLabel.SetResourceReference(TextBlock.ForegroundProperty, "ColorBrushGray3"); } catch { }

        Action doSearchUi = null;
        Action renderResults = null;
        bool resetting = false;

        var searchBtn = new PCL.MyButton
        {
            Text = KclL.T("搜索", "Search"),
            MinWidth = 140,
            Padding = new Thickness(13, 0, 13, 0),
            Margin = new Thickness(0, 0, 20, 0),
            ColorType = PCL.MyButton.ColorState.Highlight
        };
        searchBtn.Click += (s, e) => { if (doSearchUi != null) doSearchUi(); };
        btnRow.Children.Add(searchBtn);

        var resetBtn = new PCL.MyButton
        {
            Text = KclL.T("重置条件", "Reset"),
            MinWidth = 140,
            Padding = new Thickness(13, 0, 13, 0),
            Margin = new Thickness(0, 0, 20, 0)
        };
        resetBtn.Click += (s, e) =>
        {
            _query = "";
            _version = "";
            _sort = 0;
            try { queryBox.Text = ""; verBox.Text = ""; } catch { }
            resetting = true;
            try { sortCombo.SelectedIndex = 0; } catch { }
            resetting = false;
            if (doSearchUi != null) doSearchUi();
        };
        btnRow.Children.Add(resetBtn);
        btnRow.Children.Add(statusLabel);
        body.Children.Add(btnRow);
        searchCard.Children.Add(body);
        AddCardVeil(searchCard, 0x92);
        root.Children.Add(searchCard);

        // 下载任务卡片（没有任务时隐藏）
        StackPanel taskHost;
        Action refreshTasks;
        var taskCard = MakeTaskCard(root, out taskHost, out refreshTasks);

        var contentHost = new StackPanel();
        root.Children.Add(contentHost);

        sortCombo.SelectionChanged += (s, e) =>
        {
            if (resetting || sortCombo.SelectedIndex < 0) return;
            _sort = sortCombo.SelectedIndex;
            if (doSearchUi != null) doSearchUi();
        };
        KeyEventHandler enterSearch = (s, e) => { if (e.Key == Key.Enter && doSearchUi != null) { doSearchUi(); e.Handled = true; } };
        queryBox.KeyDown += enterSearch;
        verBox.KeyDown += enterSearch;

        Action<string> updateStatus = delegate (string prefix)
        {
            if (statusLabel == null) return;
            if (!string.IsNullOrEmpty(prefix)) { statusLabel.Text = prefix; return; }
            statusLabel.Text = _loading
                ? KclL.T("正在搜索…", "Searching…")
                : (!string.IsNullOrEmpty(_error) ? KclL.T("加载失败：", "Load failed: ") + _error
                    : KclL.T("共找到 ", "Found ") + _projects.Count + KclL.T(" 个地图", " maps"));
        };

        renderResults = () =>
        {
            contentHost.Children.Clear();
            if (_loading && _projects.Count == 0)
            {
                contentHost.Children.Add(new PCL.MyHint
                {
                    Text = KclL.T("正在获取地图列表…", "Loading maps…"),
                    Theme = PCL.MyHint.Themes.Blue,
                    Margin = new Thickness(0, 0, 0, 15)
                });
                return;
            }
            if (!string.IsNullOrEmpty(_error) && _projects.Count == 0)
            {
                contentHost.Children.Add(new PCL.MyHint
                {
                    Text = KclL.T("地图列表读取失败：", "Failed to load maps: ") + _error,
                    Theme = PCL.MyHint.Themes.Red,
                    Margin = new Thickness(0, 0, 0, 15)
                });
                return;
            }
            if (_projects.Count == 0)
            {
                contentHost.Children.Add(new PCL.MyHint
                {
                    Text = string.IsNullOrEmpty(_message) ? KclL.T("没有找到地图，换个关键词或清空版本筛选试试。", "No maps found. Try another keyword or clear the version filter.") : _message,
                    Theme = PCL.MyHint.Themes.Yellow,
                    Margin = new Thickness(0, 0, 0, 15)
                });
                return;
            }

            var projectsCard = new PCL.MyCard { UseAnimation = false, Margin = new Thickness(0, 0, 0, 15) };
            var projectsHost = new StackPanel { Margin = new Thickness(12) };
            foreach (var proj in _projects.ToList())
            {
                var pr = proj;
                var item = new PCL.MyResourceItem
                {
                    Title = pr.Name ?? "",
                    SubTitle = pr.Categories ?? "",
                    Description = string.IsNullOrEmpty(pr.Summary) ? KclL.T("暂无简介", "No description") : pr.Summary,
                    CanInteraction = true,
                    Height = 64
                };
                ClearResourceItemClick(item);
                try
                {
                    if (!string.IsNullOrEmpty(pr.GameVersions)) SetResourceText(item, "LabVersion", pr.GameVersions);
                    SetResourceText(item, "LabDownload", FmtCount(pr.Downloads));
                    SetResourceText(item, "LabSource", "CurseForge");
                    if (!string.IsNullOrEmpty(pr.LogoUrl))
                    {
                        var logoProp = typeof(PCL.MyResourceItem).GetProperty("PathLogo", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic);
                        var img = logoProp != null ? logoProp.GetValue(item, null) as Image : null;
                        if (img != null) img.Source = new System.Windows.Media.Imaging.BitmapImage(new Uri(pr.LogoUrl));
                    }
                }
                catch { }
                item.Click += (s, e) =>
                {
                    _viewProjectId = pr.Id;
                    _expandedId = pr.Id;
                    _files = new List<MapFileInfo>();
                    _filesError = "";
                    _filesDirty = false;
                    LoadFiles(pr.Id);
                    RefreshNativeMap(false);
                };
                projectsHost.Children.Add(item);
            }
            projectsCard.Children.Add(projectsHost);
            AddCardVeil(projectsCard, 0x98);
            contentHost.Children.Add(projectsCard);

            // 分页（与原版资源页相同的箭头按钮）
            var pageCard = new PCL.MyCard { HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0), UseAnimation = false };
            var pageRow = new StackPanel { Orientation = Orientation.Horizontal, Height = 23, Margin = new Thickness(10, 7, 10, 7) };
            var prev = new PCL.MyIconButton
            {
                Logo = PagerPrevIcon,
                Margin = new Thickness(0, 0, 5, 0),
                IsEnabled = _page > 0,
                Opacity = _page > 0 ? 1.0 : 0.2,
                ToolTip = KclL.T("上一页", "Previous")
            };
            prev.Click += (s, e) => { if (_page > 0) { DoSearch(_page - 1); renderResults(); updateStatus(""); } };
            pageRow.Children.Add(prev);
            var pageLbl = new TextBlock
            {
                Text = (_page + 1).ToString(),
                Margin = new Thickness(8, 0, 13, 0),
                FontSize = 15,
                VerticalAlignment = VerticalAlignment.Center
            };
            try { pageLbl.SetResourceReference(TextBlock.ForegroundProperty, "ColorBrush3"); } catch { }
            pageRow.Children.Add(pageLbl);
            var next = new PCL.MyIconButton
            {
                Logo = PagerNextIcon,
                Margin = new Thickness(0, 0, 30, 0),
                IsEnabled = _projects.Count >= 20,
                Opacity = _projects.Count >= 20 ? 1.0 : 0.2,
                ToolTip = KclL.T("下一页", "Next")
            };
            next.Click += (s, e) => { if (_projects.Count >= 20) { DoSearch(_page + 1); renderResults(); updateStatus(""); } };
            pageRow.Children.Add(next);
            pageCard.Children.Add(pageRow);
            AddCardVeil(pageCard, 0x78);
            contentHost.Children.Add(pageCard);
        };

        doSearchUi = () =>
        {
            try { _query = (queryBox.Text ?? "").Trim(); _version = (verBox.Text ?? "").Trim(); } catch { }
            _viewProjectId = 0;
            _expandedId = 0;
            _files = new List<MapFileInfo>();
            _filesDirty = false;
            _loading = true;
            _error = "";
            renderResults();
            updateStatus("");
            Task.Run(() =>
            {
                DoSearch(0);
                try
                {
                    Application.Current.Dispatcher.BeginInvoke(new Action(delegate
                    {
                        try
                        {
                            updateStatus("");
                            renderResults();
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
            updateStatus("");
            renderResults();
            Task.Run(() =>
            {
                DoSearch(0);
                try
                {
                    Application.Current.Dispatcher.BeginInvoke(new Action(delegate
                    {
                        try
                        {
                            updateStatus("");
                            renderResults();
                            refreshTasks();
                        }
                        catch { }
                    }));
                }
                catch { }
            });
        }
        else
        {
            updateStatus("");
            renderResults();
            refreshTasks();
        }

        AttachRefreshTimer(root, taskCard, taskHost, refreshTasks);
    }

    // ------------------------------------------------------------------ 详情页（文件列表，仿原版资源详情页）
    private static void BuildDetailView(StackPanel root, MapProject proj)
    {
        var introCard = new PCL.MyCard { Margin = new Thickness(0, 0, 0, 15), UseAnimation = false };
        var intro = new StackPanel { Margin = new Thickness(22, 18, 22, 19) };
        var btnRow = new StackPanel { Orientation = Orientation.Horizontal, Height = 35 };
        var backBtn = new PCL.MyButton
        {
            Text = KclL.T("返回地图列表", "Back to Maps"),
            MinWidth = 140,
            Padding = new Thickness(13, 0, 13, 0),
            Margin = new Thickness(0, 0, 20, 0),
            ColorType = PCL.MyButton.ColorState.Highlight
        };
        backBtn.Click += (s, e) =>
        {
            _viewProjectId = 0;
            _expandedId = 0;
            _files = new List<MapFileInfo>();
            _filesError = "";
            _filesLoading = false;
            _filesDirty = false;
            RefreshNativeMap(false);
        };
        btnRow.Children.Add(backBtn);
        var webBtn = new PCL.MyButton
        {
            Text = KclL.T("转到 CurseForge", "Open CurseForge"),
            MinWidth = 140,
            Padding = new Thickness(13, 0, 13, 0),
            Margin = new Thickness(0, 0, 20, 0)
        };
        webBtn.Click += (s, e) =>
        {
            try { Process.Start(new ProcessStartInfo("https://www.curseforge.com/minecraft/worlds/" + Uri.EscapeDataString(proj.Slug ?? "")) { UseShellExecute = true }); } catch { }
        };
        btnRow.Children.Add(webBtn);
        intro.Children.Add(btnRow);

        var titleTb = new TextBlock { Text = proj.Name ?? "", FontSize = 18, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 14, 0, 0), TextWrapping = TextWrapping.Wrap };
        try { titleTb.SetResourceReference(TextBlock.ForegroundProperty, "ColorBrush1"); } catch { }
        intro.Children.Add(titleTb);
        var metaParts = new List<string>();
        if (!string.IsNullOrEmpty(proj.Categories)) metaParts.Add(proj.Categories);
        metaParts.Add(KclL.T("下载 ", "Downloads ") + FmtCount(proj.Downloads));
        if (!string.IsNullOrEmpty(proj.GameVersions)) metaParts.Add(KclL.T("支持版本 ", "Versions ") + proj.GameVersions);
        metaParts.Add("CurseForge Worlds");
        var metaTb = new TextBlock { Text = string.Join("  ·  ", metaParts), FontSize = 12, Margin = new Thickness(0, 5, 0, 0), TextWrapping = TextWrapping.Wrap };
        try { metaTb.SetResourceReference(TextBlock.ForegroundProperty, "ColorBrushGray3"); } catch { }
        intro.Children.Add(metaTb);
        if (!string.IsNullOrEmpty(proj.Summary))
        {
            var descTb = new TextBlock { Text = proj.Summary, FontSize = 12.5, Margin = new Thickness(0, 7, 0, 0), TextWrapping = TextWrapping.Wrap, LineHeight = 19 };
            try { descTb.SetResourceReference(TextBlock.ForegroundProperty, "ColorBrushGray2"); } catch { }
            intro.Children.Add(descTb);
        }
        introCard.Children.Add(intro);
        AddCardVeil(introCard, 0x98);
        root.Children.Add(introCard);

        var filesCard = new PCL.MyCard
        {
            Margin = new Thickness(0, 0, 0, 15),
            UseAnimation = false
        };
        var filesBody = new StackPanel { Margin = new Thickness(12) };
        var filesHead = new TextBlock { Text = KclL.T("可用文件", "Available Files"), FontSize = 13, FontWeight = FontWeights.Bold, Margin = new Thickness(3, 2, 0, 9) };
        try { filesHead.SetResourceReference(TextBlock.ForegroundProperty, "ColorBrush1"); } catch { }
        filesHead.Foreground = Brushes.White;
        filesBody.Children.Add(filesHead);
        if (_filesLoading)
        {
            filesBody.Children.Add(new PCL.MyHint
            {
                Text = KclL.T("正在获取文件列表…", "Loading files…"),
                Theme = PCL.MyHint.Themes.Blue
            });
        }
        else if (!string.IsNullOrEmpty(_filesError))
        {
            filesBody.Children.Add(new PCL.MyHint
            {
                Text = KclL.T("文件列表读取失败：", "Failed to load files: ") + _filesError,
                Theme = PCL.MyHint.Themes.Red
            });
        }
        else if (_files.Count == 0)
        {
            filesBody.Children.Add(new PCL.MyHint
            {
                Text = KclL.T("这个地图暂时没有可下载的文件。", "No downloadable files for this map."),
                Theme = PCL.MyHint.Themes.Yellow
            });
        }
        else
        {
            foreach (var ff in _files.ToList())
            {
                var f = ff;
                var parts = new List<string>();
                if (f.Length > 0) parts.Add(KclUtil.FmtBytes(f.Length));
                if (!string.IsNullOrEmpty(f.GameVersions)) parts.Add(f.GameVersions);
                if (!string.IsNullOrEmpty(f.Date))
                {
                    string ds = f.Date.Length >= 10 ? f.Date.Substring(0, 10) : f.Date;
                    parts.Add(ds);
                }
                parts.Add(f.ReleaseType == 1 ? KclL.T("正式版", "Release") : f.ReleaseType == 2 ? KclL.T("测试版", "Beta") : f.ReleaseType == 3 ? KclL.T("历史版", "Old") : KclL.T("未知", "Unknown"));
                var mi = new PCL.MyListItem
                {
                    Height = 42,
                    Title = string.IsNullOrEmpty(f.DisplayName) ? f.FileName : f.DisplayName,
                    Info = string.Join(" · ", parts),
                    Type = PCL.MyListItem.CheckType.Clickable,
                    Logo = MapLogo,
                    LogoScale = 0.9
                };
                var dlBtn = new PCL.MyIconButton
                {
                    Logo = DownloadIcon,
                    LogoScale = 0.9,
                    ToolTip = KclL.T("下载并安装", "Download & Install")
                };
                dlBtn.Click += (s, e) => StartMapDownload(proj, f);
                mi.Buttons = new PCL.MyIconButton[] { dlBtn };
                mi.Click += (s, e) => StartMapDownload(proj, f);
                var rowWrap = new Grid { Margin = new Thickness(0, 0, 0, 4) };
                rowWrap.Children.Add(new Border { CornerRadius = new CornerRadius(5), Background = new SolidColorBrush(Color.FromArgb(0x78, 0x0A, 0x14, 0x26)), IsHitTestVisible = false });
                rowWrap.Children.Add(mi);
                filesBody.Children.Add(rowWrap);
            }
        }
        filesCard.Children.Add(filesBody);
        AddCardVeil(filesCard, 0x98);
        root.Children.Add(filesCard);

        StackPanel taskHost;
        Action refreshTasks;
        var taskCard = MakeTaskCard(root, out taskHost, out refreshTasks);
        refreshTasks();
        AttachRefreshTimer(root, taskCard, taskHost, refreshTasks);
    }

    private static void StartMapDownload(MapProject proj, MapFileInfo file)
    {
        if (file == null || string.IsNullOrWhiteSpace(file.DownloadUrl))
        {
            NativeHint(KclL.T("该文件没有可用的下载地址", "No download URL for this file"), true);
            return;
        }
        try
        {
            var inst = KclUtil.Selected;
            if (inst == null)
            {
                NativeHint(KclL.T("请先在「版本管理」选择一个游戏版本，再安装地图", "Select a game version first"), true);
                return;
            }
        }
        catch { }
        MapDownloadService.Start(proj.Name, file);
        NativeHint(KclL.T("已开始下载地图：", "Map download started: ") + proj.Name);
    }

    // ------------------------------------------------------------------ 下载任务卡片与刷新
    private static PCL.MyCard MakeTaskCard(StackPanel root, out StackPanel taskHost, out Action refreshTasks)
    {
        var taskCard = new PCL.MyCard
        {
            Title = KclL.T("下载任务", "Downloads"),
            Margin = new Thickness(0, 0, 0, 15),
            Visibility = Visibility.Collapsed,
            UseAnimation = false
        };
        var host = new StackPanel { Margin = new Thickness(12) };
        taskCard.Children.Add(host);
        AddCardVeil(taskCard, 0x98);
        root.Children.Add(taskCard);
        taskHost = host;
        var hostRef = host;
        var cardRef = taskCard;
        Action refresh = delegate
        {
            try
            {
                var snapshot = MapDownloadService.Snapshot();
                string key = "";
                foreach (var t in snapshot) key += t.Id + ":" + t.Status + ":" + ((int)(t.Total > 0 ? t.Done * 100 / t.Total : 0)) + ":" + t.Error + ";";
                if ((hostRef.Tag as string) == key) return;
                hostRef.Tag = key;
                hostRef.Children.Clear();
                if (snapshot.Count == 0)
                {
                    cardRef.Visibility = Visibility.Collapsed;
                    return;
                }
                cardRef.Visibility = Visibility.Visible;
                foreach (var it in snapshot.ToList())
                {
                    var task = it;
                    string st = task.Status == "Queued" ? KclL.T("排队中", "Queued")
                        : task.Status == "Downloading" ? KclL.T("下载中", "Downloading")
                        : task.Status == "Installing" ? KclL.T("安装中", "Installing")
                        : task.Status == "Done" ? KclL.T("已安装", "Installed")
                        : task.Status == "Failed" ? KclL.T("失败", "Failed") : KclL.T("已取消", "Canceled");
                    double pct = task.Total > 0 ? Math.Min(100, task.Done * 100.0 / task.Total) : (task.Status == "Done" ? 100 : 0);
                    string info;
                    if (task.Status == "Done")
                        info = st + " · " + KclL.T("已安装到：", "Installed to: ") + (task.InstalledPath ?? "");
                    else if (task.Status == "Failed")
                        info = st + " · " + (task.Error ?? "");
                    else
                        info = st + " · " + pct.ToString("0") + "% · " + KclUtil.FmtBytes(task.Done) + (task.Total > 0 ? " / " + KclUtil.FmtBytes(task.Total) : "") + (task.Status == "Downloading" && task.SpeedBps > 0 ? " · " + KclUtil.FmtBytes(task.SpeedBps) + "/s" : "");
                    var mi = new PCL.MyListItem
                    {
                        Height = 42,
                        Title = (task.ModName ?? "") + " · " + (task.FileName ?? ""),
                        Info = info,
                        Type = PCL.MyListItem.CheckType.None,
                        Logo = MapLogo,
                        LogoScale = 0.9
                    };
                    if (task.Status == "Queued" || task.Status == "Downloading" || task.Status == "Installing")
                    {
                        var cancel = new PCL.MyIconButton
                        {
                            Logo = CloseIcon,
                            LogoScale = 0.62,
                            ToolTip = KclL.T("取消下载", "Cancel")
                        };
                        cancel.Click += (s, e) => { try { MapDownloadService.Cancel(task); } catch { } };
                        mi.Buttons = new PCL.MyIconButton[] { cancel };
                    }
                    hostRef.Children.Add(mi);
                }
            }
            catch { }
        };
        refreshTasks = refresh;
        refresh();
        return taskCard;
    }

    private static void AttachRefreshTimer(StackPanel root, PCL.MyCard taskCard, StackPanel taskHost, Action refreshTasks)
    {
        var timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(450) };
        timer.Tick += delegate
        {
            try
            {
                refreshTasks();
                if (_filesDirty)
                {
                    _filesDirty = false;
                    RefreshNativeMap();
                }
            }
            catch { }
        };
        root.Loaded += delegate { try { timer.Start(); } catch { } };
        root.Unloaded += delegate { try { timer.Stop(); } catch { } };
    }

    private static void AddCardVeil(PCL.MyCard card, byte alpha = 0x78)
    {
        try
        {
            if (card == null) return;
            var veil = new Border
            {
                CornerRadius = new CornerRadius(18),
                Background = new SolidColorBrush(Color.FromArgb(alpha, 0x08, 0x12, 0x22)),
                IsHitTestVisible = false,
                // 必须带一个子元素：Boot.StyleMyCard 会把“无子元素的 Border”当成 PCL 的阴影层并隐藏
                Child = new Grid { IsHitTestVisible = false }
            };
            int idx = card.Children.Count >= 2 ? 2 : card.Children.Count;
            card.Children.Insert(idx, veil);
        }
        catch { }
    }

    private static void ClearResourceItemClick(PCL.MyResourceItem item)
    {
        try
        {
            var f = typeof(PCL.MyResourceItem).GetField("ClickEvent", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public);
            // 事件底层字段是 ClickEvent，清掉 PCL 内置的“打开原版资源详情页”处理器，保留悬停动画
            if (f != null) f.SetValue(item, null);
        }
        catch { }
    }

    private static void SetResourceText(PCL.MyResourceItem item, string propertyName, string value)
    {
        try
        {
            var prop = typeof(PCL.MyResourceItem).GetProperty(propertyName, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic);
            var tb = prop != null ? prop.GetValue(item, null) as TextBlock : null;
            if (tb != null) tb.Text = value ?? "";
        }
        catch { }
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
                    try { NativeHint(KclL.T("地图已安装到存档：", "Map installed: ") + Path.GetFileName(installed)); } catch { }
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
