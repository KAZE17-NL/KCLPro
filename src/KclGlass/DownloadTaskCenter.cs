using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace KclGlass;

/// <summary>
/// 在原版 PCL「下载任务管理中心」基础上升级的增强面板：
/// 保留原版任务卡片与取消按钮，在顶部增加总览、实时速度、进度条、
/// 线程数快捷调节、全部取消、复制摘要、最近任务历史，并汇入 KCL 直链下载队列状态。
/// </summary>
internal static class DownloadTaskCenter
{
    private class Track
    {
        public object Loader;
        public string Name = "";
        public PCL.ModBase.LoadState LastState;
    }

    private static StackPanel _pan;
    private static Border _header;
    private static DispatcherTimer _timer;
    private static TextBlock _labProgress, _labSpeed, _labRemain, _labThreads, _summary, _queueLine;
    private static ProgressBar _bar;
    private static StackPanel _histHost;
    private static readonly List<Track> Tracks = new List<Track>();
    private static readonly List<string> History = new List<string>();
    private static bool _historyLoaded;

    public static void Hook(FrameworkElement page)
    {
        try
        {
            var frm = PCL.ModMain.FrmSpeedRight;
            if (frm == null) return;
            var pan = FindPanMain(frm);
            if (pan == null) return;
            _pan = pan;
            if (_header == null) BuildHeader();
            if (_header == null) return;
            if (!ReferenceEquals(_header.Parent, pan)) pan.Children.Insert(0, _header);
            if (pan.Children.Count > 0 && !ReferenceEquals(pan.Children[0], _header))
            {
                pan.Children.Remove(_header);
                pan.Children.Insert(0, _header);
            }
            if (_timer == null)
            {
                _timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(350) };
                _timer.Tick += delegate { Refresh(); };
            }
            _timer.Start();
            page.Unloaded += delegate { try { _timer.Stop(); } catch { } };
            Refresh();
        }
        catch (Exception ex)
        {
            try { Boot.Log("download center hook failed: " + ex.Message); } catch { }
        }
    }

    private static void BuildHeader()
    {
        var root = new StackPanel();
        var top = new Grid();
        top.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var titleRow = new StackPanel { Orientation = Orientation.Horizontal };
        var title = KclUi.Label(KclL.T("KCL 下载任务中心 · 增强", "KCL Download Center · Enhanced"), 14.5, true);
        title.VerticalAlignment = VerticalAlignment.Center;
        titleRow.Children.Add(title);
        var pill = KclUi.Pill(KclL.T("原版任务增强", "Native enhanced"), KclUi.Accent2, 9.8);
        pill.VerticalAlignment = VerticalAlignment.Center;
        pill.Margin = new Thickness(8, 0, 0, 0);
        titleRow.Children.Add(pill);
        top.Children.Add(titleRow);
        var openQueue = KclUi.Button(KclL.T("KCL 直链队列 / 历史", "KCL queue / history"), () => { try { KclHub.Open("experiments"); } catch { } }, false, 10.4, true);
        openQueue.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(openQueue, 1);
        top.Children.Add(openQueue);
        root.Children.Add(top);
        KclUi.AddGap(root, 8);

        var stats = new Grid();
        for (int i = 0; i < 4; i++) stats.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        _labProgress = Stat(stats, 0, KclL.T("总进度", "Progress"), "0%");
        _labSpeed = Stat(stats, 1, KclL.T("实时速度", "Speed"), "0 B/s");
        _labRemain = Stat(stats, 2, KclL.T("剩余文件", "Files left"), "0");
        _labThreads = Stat(stats, 3, KclL.T("线程", "Threads"), "0 / 0");
        root.Children.Add(stats);
        KclUi.AddGap(root, 6);
        _bar = new ProgressBar { Height = 6, Minimum = 0, Maximum = 100, Value = 0, Foreground = new SolidColorBrush(KclUi.Accent2), Background = KclUi.B(0x34, 0xFF, 0xFF, 0xFF), BorderThickness = new Thickness(0) };
        root.Children.Add(_bar);
        _summary = KclUi.Label("", 10.8, false, true);
        _summary.Margin = new Thickness(0, 5, 0, 0);
        root.Children.Add(_summary);
        _queueLine = KclUi.Label("", 10.5, false, true);
        _queueLine.Margin = new Thickness(0, 2, 0, 0);
        root.Children.Add(_queueLine);

        var tools = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) };
        tools.Children.Add(KclUi.Button(KclL.T("线程 −", "Threads −"), () => AdjustThreads(-8), false, 10.8, true));
        tools.Children.Add(Margin(KclUi.Button(KclL.T("线程 +", "Threads +"), () => AdjustThreads(8), false, 10.8, true), 5));
        tools.Children.Add(Margin(KclUi.Button(KclL.T("全部取消", "Cancel all"), () =>
        {
            int n = CancelAll();
            KclHub.ShowToast(n > 0 ? KclL.T("已取消 ", "Canceled ") + n + KclL.T(" 个下载任务", " tasks") : KclL.T("当前没有可取消的任务", "No tasks to cancel"), n == 0);
        }, false, 10.8, true), 5));
        tools.Children.Add(Margin(KclUi.Button(KclL.T("复制摘要", "Copy summary"), () => CopySummary(), false, 10.8, true), 5));
        tools.Children.Add(Margin(KclUi.Button(KclL.T("打开日志目录", "Open logs"), () =>
        {
            try
            {
                string dir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "PCL", "Logs");
                if (!Directory.Exists(dir)) dir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "PCL");
                Directory.CreateDirectory(dir);
                KclUtil.OpenPath(dir);
            }
            catch { }
        }, false, 10.8, true), 5));
        root.Children.Add(tools);

        root.Children.Add(KclUi.Divider(8));
        root.Children.Add(KclUi.Label(KclL.T("最近任务记录（原版任务完成后自动记录）", "Recent tasks"), 11.2, true));
        _histHost = new StackPanel { Margin = new Thickness(0, 4, 0, 0) };
        root.Children.Add(_histHost);

        _header = new Border
        {
            Name = "KCL_DownloadEnhancedHeader",
            CornerRadius = new CornerRadius(16),
            Padding = new Thickness(16, 13, 16, 12),
            Margin = new Thickness(0, 0, 0, 14),
            Background = KclUi.B(0xD8, 0x0A, 0x15, 0x2C),
            BorderBrush = KclUi.BC(0x70, KclUi.Accent2),
            BorderThickness = new Thickness(1),
            Child = root
        };
        RenderHistory();
    }

    private static TextBlock Stat(Grid stats, int col, string label, string value)
    {
        var sp = new StackPanel { Margin = new Thickness(col == 0 ? 0 : 8, 0, 0, 0) };
        var l = KclUi.Label(label, 9.8, false, true);
        l.HorizontalAlignment = HorizontalAlignment.Left;
        sp.Children.Add(l);
        var v = KclUi.Label(value, 17, true);
        v.HorizontalAlignment = HorizontalAlignment.Left;
        v.Margin = new Thickness(0, 1, 0, 0);
        sp.Children.Add(v);
        Grid.SetColumn(sp, col);
        stats.Children.Add(sp);
        return v;
    }

    private static Border Margin(Border b, double left) { b.Margin = new Thickness(left, 0, 0, 0); return b; }

    private static void AdjustThreads(int delta)
    {
        try
        {
            int cur = 63;
            try { cur = PCL.Settings.Get<int>("ToolDownloadThread"); } catch { }
            int next = Math.Max(1, Math.Min(255, cur + delta));
            PCL.Settings.Set("ToolDownloadThread", next);
            KclMotion.Toast(KclL.T("下载线程已设为 ", "Download threads: ") + next + KclL.T("（原版下载即时生效）", " (applies immediately)"));
            Refresh();
        }
        catch (Exception ex)
        {
            KclHub.ShowToast(KclL.T("调整线程失败：", "Failed to adjust threads: ") + KclUtil.CleanError(ex), true);
        }
    }

    private static StackPanel FindPanMain(object frm)
    {
        try
        {
            Type t = frm.GetType();
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            var pi = t.GetProperty("PanMain", flags);
            if (pi != null) return pi.GetValue(frm, null) as StackPanel;
            var fi = t.GetField("PanMain", flags);
            if (fi != null) return fi.GetValue(frm) as StackPanel;
            var panBack = t.GetField("PanBack", flags) != null
                ? t.GetField("PanBack", flags).GetValue(frm) as FrameworkElement
                : (t.GetProperty("PanBack", flags) != null ? t.GetProperty("PanBack", flags).GetValue(frm, null) as FrameworkElement : null);
            if (panBack != null)
            {
                var found = FindStack(panBack);
                if (found != null) return found;
            }
        }
        catch { }
        return null;
    }

    private static StackPanel FindStack(DependencyObject d)
    {
        try
        {
            if (d == null) return null;
            var sp = d as StackPanel;
            if (sp != null) return sp;
            int n = VisualTreeHelper.GetChildrenCount(d);
            for (int i = 0; i < n; i++)
            {
                var r = FindStack(VisualTreeHelper.GetChild(d, i));
                if (r != null) return r;
            }
        }
        catch { }
        return null;
    }

    private static object GetLoaderTaskbar()
    {
        try
        {
            const BindingFlags flags = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
            Type t = typeof(PCL.ModLoader);
            var fi = t.GetField("LoaderTaskbar", flags);
            if (fi != null) return fi.GetValue(null);
            var pi = t.GetProperty("LoaderTaskbar", flags);
            if (pi != null) return pi.GetValue(null, null);
        }
        catch { }
        return null;
    }

    private static List<PCL.ModLoader.LoaderBase> VisibleLoaders()
    {
        var list = new List<PCL.ModLoader.LoaderBase>();
        try
        {
            var src = GetLoaderTaskbar() as System.Collections.IEnumerable;
            if (src != null)
            {
                foreach (object o in src)
                {
                    var l = o as PCL.ModLoader.LoaderBase;
                    if (l != null && l.Show) list.Add(l);
                }
            }
        }
        catch { }
        return list;
    }

    private static int CancelAll()
    {
        int n = 0;
        foreach (var l in VisibleLoaders())
        {
            try
            {
                if (l.State == PCL.ModBase.LoadState.Waiting || l.State == PCL.ModBase.LoadState.Loading)
                {
                    l.Cancel();
                    n++;
                }
            }
            catch { }
        }
        return n;
    }

    private static void CopySummary()
    {
        try
        {
            var sb = new StringBuilder();
            sb.AppendLine("KCL PRO 下载任务摘要  " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
            sb.AppendLine("总进度：" + (_labProgress != null ? _labProgress.Text : ""));
            sb.AppendLine("速度：" + (_labSpeed != null ? _labSpeed.Text : ""));
            sb.AppendLine("剩余文件：" + (_labRemain != null ? _labRemain.Text : ""));
            sb.AppendLine("线程：" + (_labThreads != null ? _labThreads.Text : ""));
            sb.AppendLine("任务概况：" + (_summary != null ? _summary.Text : ""));
            sb.AppendLine();
            foreach (var l in VisibleLoaders())
            {
                try { sb.AppendLine("· " + l.Name + "  " + Math.Floor(l.Progress * 100) + "%  " + l.State); } catch { }
            }
            Clipboard.SetText(sb.ToString());
            KclHub.ShowToast(KclL.T("任务摘要已复制到剪贴板", "Summary copied to clipboard"));
        }
        catch { KclHub.ShowToast(KclL.T("复制失败", "Copy failed"), true); }
    }

    private static void Refresh()
    {
        try
        {
            if (_header == null || _pan == null) return;
            if (!ReferenceEquals(_header.Parent, _pan))
            {
                _pan.Children.Insert(0, _header);
            }
            else if (_pan.Children.IndexOf(_header) != 0)
            {
                _pan.Children.Remove(_header);
                _pan.Children.Insert(0, _header);
            }
            // 页面切换后 timer 可能已停止，但页面仍然可见时保持刷新
            if (_timer != null && !_timer.IsEnabled && _pan.IsVisible) _timer.Start();

            var loaders = VisibleLoaders();
            int active = 0, waiting = 0, failed = 0, finished = 0;
            double sum = 0;
            foreach (var l in loaders)
            {
                switch (l.State)
                {
                    case PCL.ModBase.LoadState.Loading: active++; break;
                    case PCL.ModBase.LoadState.Waiting: waiting++; break;
                    case PCL.ModBase.LoadState.Failed: failed++; break;
                    case PCL.ModBase.LoadState.Finished: finished++; break;
                }
                try { sum += Math.Max(0, Math.Min(1, l.Progress)); } catch { }
            }
            double avg = loaders.Count > 0 ? sum / loaders.Count : 1.0;
            int pct = (int)Math.Floor(Math.Max(0, Math.Min(1, avg)) * 100);
            if (_labProgress != null) _labProgress.Text = (loaders.Count == 0 ? 100 : pct) + "%";
            if (_bar != null) _bar.Value = loaders.Count == 0 ? 100 : pct;
            try { if (_labSpeed != null) _labSpeed.Text = KclUtil.FmtBytes(PCL.ModNet.NetManager.Speed) + "/s"; } catch { }
            try { if (_labRemain != null) _labRemain.Text = PCL.ModNet.NetManager.FileRemain.ToString(); } catch { }
            try { if (_labThreads != null) _labThreads.Text = PCL.ModNet.NetTaskThreadCount + " / " + PCL.ModNet.NetTaskThreadLimit; } catch { }
            if (_summary != null)
                _summary.Text = loaders.Count == 0
                    ? KclL.T("当前没有原版下载任务；在下载页安装版本、Mod、整合包或地图时会自动出现在这里。", "No native PCL downloads right now. Installing versions, mods, modpacks or maps will show up here.")
                    : KclL.T("原版任务 ", "Native tasks ") + loaders.Count + KclL.T(" 个  ·  进行中 ", " · active ") + active + KclL.T(" · 排队 ", " · queued ") + waiting + KclL.T(" · 已完成 ", " · done ") + finished + (failed > 0 ? KclL.T(" · 失败 ", " · failed ") + failed : "");
            UpdateQueueLine();
            TrackHistory(loaders);
        }
        catch { }
    }

    private static void UpdateQueueLine()
    {
        try
        {
            var q = DownloadQueueService.Snapshot();
            int done = q.Count(i => i.Status == "Done");
            int active = q.Count(i => i.Status == "Downloading" || i.Status == "Queued");
            int fail = q.Count(i => i.Status == "Failed" || i.Status == "Canceled");
            if (_queueLine != null)
                _queueLine.Text = KclL.T("KCL 直链队列：", "KCL direct queue: ") + (q.Count == 0 ? KclL.T("空", "empty") : KclL.T("共 ", "total ") + q.Count + KclL.T(" · 进行中 ", " · active ") + active + KclL.T(" · 已完成 ", " · done ") + done + (fail > 0 ? KclL.T(" · 失败/取消 ", " · failed/canceled ") + fail : ""));
        }
        catch { }
    }

    private static void TrackHistory(List<PCL.ModLoader.LoaderBase> loaders)
    {
        bool changed = false;
        foreach (var l in loaders)
        {
            var t = Tracks.FirstOrDefault(x => ReferenceEquals(x.Loader, l));
            if (t == null)
            {
                t = new Track { Loader = l, Name = l.Name ?? "任务", LastState = l.State };
                Tracks.Add(t);
                continue;
            }
            if (t.LastState != l.State)
            {
                if (l.State == PCL.ModBase.LoadState.Finished)
                {
                    Record(t.Name + "  ·  " + KclL.T("已完成", "Finished"));
                    changed = true;
                }
                else if (l.State == PCL.ModBase.LoadState.Failed)
                {
                    string err = "";
                    try { err = l.Error != null ? KclUtil.CleanError(l.Error) : ""; } catch { }
                    Record(t.Name + "  ·  " + KclL.T("失败", "Failed") + (string.IsNullOrEmpty(err) ? "" : "：" + err));
                    changed = true;
                }
                else if (l.State == PCL.ModBase.LoadState.Canceled)
                {
                    Record(t.Name + "  ·  " + KclL.T("已取消", "Canceled"));
                    changed = true;
                }
                t.LastState = l.State;
                t.Name = l.Name ?? t.Name;
            }
        }
        // 从任务栏移除但未完成的任务
        for (int i = Tracks.Count - 1; i >= 0; i--)
        {
            var t = Tracks[i];
            if (loaders.Any(l => ReferenceEquals(l, t.Loader))) continue;
            if (t.LastState == PCL.ModBase.LoadState.Waiting || t.LastState == PCL.ModBase.LoadState.Loading)
            {
                Record(t.Name + "  ·  " + KclL.T("已中断 / 被移除", "Interrupted / removed"));
                changed = true;
            }
            Tracks.RemoveAt(i);
        }
        if (changed) { SaveHistory(); RenderHistory(); }
    }

    private static void EnsureHistory()
    {
        if (_historyLoaded) return;
        _historyLoaded = true;
        try
        {
            string path = HistoryPath;
            if (File.Exists(path))
            {
                foreach (string line in File.ReadAllLines(path, Encoding.UTF8))
                    if (!string.IsNullOrWhiteSpace(line)) History.Add(line);
                while (History.Count > 40) History.RemoveAt(0);
            }
        }
        catch { }
    }

    private static string HistoryPath
    {
        get
        {
            string dir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "PCL", "KCLPro");
            try { Directory.CreateDirectory(dir); } catch { }
            return Path.Combine(dir, "download_history.txt");
        }
    }

    private static void Record(string text)
    {
        EnsureHistory();
        History.Add(DateTime.Now.ToString("MM-dd HH:mm") + "  " + text);
        while (History.Count > 40) History.RemoveAt(0);
    }

    private static void SaveHistory()
    {
        try { File.WriteAllLines(HistoryPath, History.ToArray(), Encoding.UTF8); } catch { }
    }

    private static void RenderHistory()
    {
        if (_histHost == null) return;
        EnsureHistory();
        _histHost.Children.Clear();
        if (History.Count == 0)
        {
            _histHost.Children.Add(KclUi.Label(KclL.T("还没有历史记录。完成或失败的任务会自动记录在这里。", "No history yet. Finished or failed tasks will be recorded here."), 10.5, false, true));
            return;
        }
        foreach (string line in History.Skip(Math.Max(0, History.Count - 6)).Reverse())
        {
            var tb = KclUi.Label(line, 10.4, false, true, false);
            tb.TextTrimming = TextTrimming.CharacterEllipsis;
            tb.Margin = new Thickness(0, 1, 0, 1);
            _histHost.Children.Add(tb);
        }
    }
}