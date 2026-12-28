using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using System.Windows.Threading;
using PCL;

namespace KclGlass
{
    /// <summary>KCL PRO 工作台：在主窗口内弹出的全页透明液态玻璃扩展中心。</summary>
    internal static class KclHub
    {
        private sealed class NavItem
        {
            public string Key;
            public string Icon;
            public string Zh;
            public string En;
            public Border Host;
            public TextBlock Label;
        }

        private static Grid _panForm;
        private static Grid _overlay;
        private static Grid _panel;
        private static Grid _contentHost;
        private static Grid _toastHost;
        private static ScrollViewer _navScroll;
        private static readonly List<NavItem> NavItems = new List<NavItem>();
        private static string _activeKey = "overview";
        private static string _pendingWorldPath;
        private static bool _initialized;
        private static DispatcherTimer _toastTimer;
        private static Border _currentToast;
        private static DispatcherTimer _firstRunTimer;
        private static Border _updateBtn;
        private static bool _updateSubscribed;
        private static TextBox _navSearch;
        private static TextBlock _navSearchHint;

        public static bool IsOpen { get { return _overlay != null && _overlay.Visibility == Visibility.Visible; } }
        public static string ActiveKey { get { return _activeKey; } }
        public static FrameworkElement HostForm { get { return _panForm; } }
        public static Window MainWindow { get { return _panForm != null ? Window.GetWindow(_panForm) : null; } }

        public static void Init(Grid panForm, Window win)
        {
            if (_initialized || panForm == null) return;
            _initialized = true;
            _panForm = panForm;
            KclStore.ChangedHandler += OnConfigChanged;
            KclMotion.InstallGlobal();
            EnsureOverlay();
            if (!_updateSubscribed)
            {
                _updateSubscribed = true;
                try { KclAutoUpdate.Changed += OnAutoUpdateChanged; } catch { }
            }
            RefreshUpdateButton();
            try { HomePreset.Invalidate(); } catch { }
            try { TrayQuick.Ensure(win); } catch { }
            ScheduleFirstRun();
        }

        private static void OnConfigChanged()
        {
            try
            {
                if (IsOpen) Open(_activeKey, false, true);
                _ = 0;
            }
            catch { }
            try { RebuildNavLabels(); } catch { }
            try { HomePreset.Invalidate(); } catch { }
        }

        private static void RebuildNavLabels()
        {
            foreach (var it in NavItems)
            {
                if (it.Label != null) it.Label.Text = KclL.T(it.Zh, it.En);
            }
            RefreshUpdateButton();
        }

        private static void OnAutoUpdateChanged()
        {
            try
            {
                System.Windows.Application app = System.Windows.Application.Current;
                if (app == null || app.Dispatcher == null) { RefreshUpdateButton(); return; }
                if (app.Dispatcher.CheckAccess()) RefreshUpdateButton();
                else app.Dispatcher.BeginInvoke(new Action(RefreshUpdateButton));
            }
            catch { }
        }

        private static void RefreshUpdateButton()
        {
            try
            {
                if (_updateBtn == null) return;
                var label = _updateBtn.Child as TextBlock;
                if (label != null) label.Text = KclAutoUpdate.GetButtonLabel();
            }
            catch { }
        }

        private static void ScheduleFirstRun()
        {
            if (_firstRunTimer != null || KclStore.GetBool("OnboardingDone", false)) return;
            if (!KclStore.GetBool("OnboardingAuto", true)) return;
            _firstRunTimer = new DispatcherTimer(DispatcherPriority.ApplicationIdle) { Interval = TimeSpan.FromMilliseconds(1600) };
            _firstRunTimer.Tick += (s, e) =>
            {
                _firstRunTimer.Stop();
                try
                {
                    if (!KclStore.GetBool("OnboardingDone", false) && !IsOpen) Open("onboarding");
                }
                catch { }
            };
            _firstRunTimer.Start();
        }

        // ------------------------------------------------------------------ 覆盖层

        private static void EnsureOverlay()
        {
            if (_overlay != null || _panForm == null) return;
            _overlay = new Grid
            {
                Background = new SolidColorBrush(Color.FromArgb(0x66, 0x03, 0x08, 0x16)),
                Visibility = Visibility.Collapsed,
                IsHitTestVisible = true,
                Tag = "KCL_HUB_OVERLAY"
            };
            Grid.SetRow(_overlay, 0);
            Grid.SetColumn(_overlay, 0);
            if (_panForm.RowDefinitions.Count > 0) Grid.SetRowSpan(_overlay, Math.Max(1, _panForm.RowDefinitions.Count));
            if (_panForm.ColumnDefinitions.Count > 0) Grid.SetColumnSpan(_overlay, Math.Max(1, _panForm.ColumnDefinitions.Count));
            Panel.SetZIndex(_overlay, 60);
            _overlay.MouseLeftButtonDown += (s, e) =>
            {
                if (ReferenceEquals(e.OriginalSource, _overlay)) { try { Close(); } catch { } }
            };
            try
            {
                // 给底层页面加一点模糊，突出工作台
                if (_panForm.Children.Count > 0)
                {
                    // 不直接修改 PCL 页面，保持其动画稳定
                }
            }
            catch { }
            _panForm.Children.Add(_overlay);

            var outer = new Grid { Margin = new Thickness(26, 22, 28, 24) };
            _panel = KclUi.GlassCard(outer, 26, new Thickness(0), 0x4A, 0x20);
            _panel.Margin = new Thickness(0);
            _overlay.Children.Add(_panel);
            var rootGrid = (Grid)((Grid)_panel.Children[_panel.Children.Count - 1]).Children[0];

            rootGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(212) });
            rootGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1) });
            rootGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            // 左侧导航
            var left = new Grid { Margin = new Thickness(12, 14, 6, 12) };
            left.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            left.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            left.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            var brand = new StackPanel { Margin = new Thickness(10, 2, 8, 9) };
            var bTitle = KclUi.Label("KCL PRO", 21.5, true);
            brand.Children.Add(bTitle);
            var bSub = KclUi.Label(KclL.T("工作台 · 液态玻璃扩展", "Workbench · Liquid Glass"), 10, false, true);
            bSub.Margin = new Thickness(0, 0, 0, 0);
            brand.Children.Add(bSub);
            left.Children.Add(brand);

            var navStack = new StackPanel();
            AddNav(navStack, "overview", "⌂", "开始", "Start");
            AddNav(navStack, "ai", "AI", "AI 工坊", "AI Studio");
            AddNav(navStack, "accounts", "◎", "账号中心", "Accounts");
            AddNav(navStack, "skins", "◈", "皮肤与披风", "Skins & Capes");
            AddNav(navStack, "instances", "▦", "版本管理", "Instances");
            AddNav(navStack, "launch", "▶", "启动与内存", "Launch & RAM");
            AddNav(navStack, "diagnostics", "✚", "启动诊断", "Diagnostics");
            AddNav(navStack, "stats", "◷", "时长与相册", "Playtime & Shots");
            AddNav(navStack, "migration", "⇄", "迁移与隔离", "Migration");
            AddNav(navStack, "java", "J", "Java 管理", "Java");
            AddNav(navStack, "world", "🗺", "存档地图", "World Map");
            AddNav(navStack, "saves", "▤", "世界与存档", "Worlds");
			AddNav(navStack, "cloudbackup", "☁", "存档云备份", "Cloud Backup");
            AddNav(navStack, "seed", "✧", "种子探索", "Seeds");
            AddNav(navStack, "schematic", "◇", "投影预览", "Schematics");
            AddNav(navStack, "appearance", "◐", "壁纸与外观", "Wallpaper");
            AddNav(navStack, "terracotta", "⌁", "联机大厅", "Multiplayer");
            AddNav(navStack, "servers", "◉", "收藏服务器", "Servers");
            AddNav(navStack, "packs", "▣", "资源与光影", "Packs");
            AddNav(navStack, "experiments", "⚙", "实验功能", "Experiments");
            AddNav(navStack, "settings", "☰", "下载与设置", "Settings");
            AddNav(navStack, "onboarding", "✦", "新手引导", "Guide");

            // 页面快捷搜索（Ctrl+K）
            var searchHost = new Border
            {
                Width = 184,
                Height = 31,
                CornerRadius = new CornerRadius(10),
                Background = new SolidColorBrush(Color.FromArgb(0x28, 0xFF, 0xFF, 0xFF)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(0x40, 0xFF, 0xFF, 0xFF)),
                BorderThickness = new Thickness(1),
                Margin = new Thickness(4, 0, 4, 8),
                Padding = new Thickness(9, 0, 7, 0)
            };
            var searchGrid = new Grid();
            _navSearchHint = new TextBlock
            {
                Text = KclL.T("搜索页面…  Ctrl+K", "Search pages…  Ctrl+K"),
                FontFamily = KclUi.Font,
                FontSize = 10.8,
                Foreground = new SolidColorBrush(Color.FromArgb(0x99, 0xFF, 0xFF, 0xFF)),
                VerticalAlignment = VerticalAlignment.Center,
                IsHitTestVisible = false
            };
            _navSearch = new TextBox
            {
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Foreground = Brushes.White,
                CaretBrush = Brushes.White,
                FontFamily = KclUi.Font,
                FontSize = 11.2,
                VerticalContentAlignment = VerticalAlignment.Center,
                Padding = new Thickness(0),
                Tag = "KCL_NAV_SEARCH"
            };
            _navSearch.TextChanged += (s, e) =>
            {
                try
                {
                    string q = (_navSearch.Text ?? "").Trim();
                    if (_navSearchHint != null) _navSearchHint.Visibility = q.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
                    foreach (var it in NavItems)
                    {
                        bool show = q.Length == 0
                            || (it.Zh ?? "").IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0
                            || (it.En ?? "").IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0
                            || (it.Key ?? "").IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0;
                        if (it.Host != null) it.Host.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
                    }
                }
                catch { }
            };
            _navSearch.KeyDown += (s, e) =>
            {
                if (e.Key == Key.Escape)
                {
                    _navSearch.Text = "";
                    _navSearch.Focus();
                    e.Handled = true;
                }
                else if (e.Key == Key.Enter)
                {
                    foreach (var it in NavItems)
                    {
                        if (it.Host != null && it.Host.Visibility == Visibility.Visible)
                        {
                            _navSearch.Text = "";
                            Open(it.Key);
                            e.Handled = true;
                            break;
                        }
                    }
                }
            };
            searchGrid.Children.Add(_navSearchHint);
            searchGrid.Children.Add(_navSearch);
            searchHost.Child = searchGrid;
            var navWrap = new StackPanel();
            navWrap.Children.Add(searchHost);
            navWrap.Children.Add(navStack);

            _navScroll = new ScrollViewer
            {
                VerticalScrollBarVisibility = ScrollBarVisibility.Hidden,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                Focusable = false,
                Content = navWrap
            };
            Grid.SetRow(_navScroll, 1);
            left.Children.Add(_navScroll);

            // 全局 Ctrl+K 聚焦搜索（工作台未打开时先打开主页再聚焦）
            try
            {
                var mainWin = Window.GetWindow(_panForm);
                if (mainWin != null)
                {
                    mainWin.PreviewKeyDown += (s, e) =>
                    {
                        if (e.Key == Key.K && (Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control)
                        {
                            e.Handled = true;
                            if (_overlay == null || _overlay.Visibility != Visibility.Visible)
                            {
                                Open("overview");
                                _panForm.Dispatcher.BeginInvoke(new Action(delegate
                                {
                                    try { if (_navSearch != null) { _navSearch.Focus(); _navSearch.SelectAll(); } } catch { }
                                }), DispatcherPriority.ApplicationIdle);
                            }
                            else
                            {
                                try { if (_navSearch != null) { _navSearch.Focus(); _navSearch.SelectAll(); } } catch { }
                            }
                        }
                    };
                }
            }
            catch { }

            var footer = new StackPanel { Margin = new Thickness(10, 6, 8, 0) };
            var langRow = new Grid();
            langRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            langRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var langLabel = KclUi.Label(KclL.T("界面语言", "UI Language"), 11.5, false, true);
            langLabel.VerticalAlignment = VerticalAlignment.Center;
            langRow.Children.Add(langLabel);
            var langBtn = KclUi.Button(KclL.English ? "English" : "中文", () =>
            {
                KclL.SetEnglish(!KclL.English);
                KclMotion.Toast(KclL.T("界面语言已切换为中文", "Language switched to English"));
            }, false, 11, true);
            Grid.SetColumn(langBtn, 1);
            langRow.Children.Add(langBtn);
            footer.Children.Add(langRow);
            KclUi.AddGap(footer, 6);
            _updateBtn = KclUi.Button(KclAutoUpdate.GetButtonLabel(), () => KclAutoUpdate.CheckNow(), false, 11.4);
            _updateBtn.HorizontalAlignment = HorizontalAlignment.Stretch;
            _updateBtn.Padding = new Thickness(12, 6, 12, 7);
            _updateBtn.Tag = "KCL_UPDATE_BUTTON";
            footer.Children.Add(_updateBtn);
            KclUi.AddGap(footer, 6);
            var closeBtn = KclUi.Button(KclL.T("返回启动器", "Back to Launcher"), Close, true, 11.6);
            closeBtn.HorizontalAlignment = HorizontalAlignment.Stretch;
            footer.Children.Add(closeBtn);
            Grid.SetRow(footer, 2);
            left.Children.Add(footer);

            rootGrid.Children.Add(left);

            var sep = new Border { Width = 1, Background = new SolidColorBrush(Color.FromArgb(0x38, 0xFF, 0xFF, 0xFF)), Margin = new Thickness(0, 16, 0, 18) };
            Grid.SetColumn(sep, 1);
            rootGrid.Children.Add(sep);

            _contentHost = new Grid { Margin = new Thickness(22, 14, 18, 12), Background = Brushes.Transparent };
            Grid.SetColumn(_contentHost, 2);
            rootGrid.Children.Add(_contentHost);

            // Toast 层：独立挂载，关闭工作台也能提示
            _toastHost = new Grid
            {
                IsHitTestVisible = false,
                VerticalAlignment = VerticalAlignment.Top,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 32, 0, 0)
            };
            Grid.SetRowSpan(_toastHost, Math.Max(1, _panForm.RowDefinitions.Count));
            Panel.SetZIndex(_toastHost, 95);
            _panForm.Children.Add(_toastHost);
        }

        private static void AddNav(StackPanel stack, string key, string icon, string zh, string en)
        {
            var item = new NavItem { Key = key, Icon = icon, Zh = zh, En = en };
            var label = KclUi.Label(KclL.T(zh, en), 11.8, false);
            label.VerticalAlignment = VerticalAlignment.Center;
            item.Label = label;
            var iconBadge = new Border
            {
                Width = 20, Height = 20, CornerRadius = new CornerRadius(6.5),
                Background = new SolidColorBrush(Color.FromArgb(0x2A, 0xFF, 0xFF, 0xFF)),
                Child = new TextBlock
                {
                    Text = icon, FontSize = icon.Length > 1 ? 8.6 : 12, FontWeight = FontWeights.Bold, FontFamily = KclUi.Font,
                    Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center
                },
                Margin = new Thickness(0, 0, 8, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            row.Children.Add(iconBadge);
            row.Children.Add(label);
            var host = new Border
            {
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(7, 3, 7, 3),
                Margin = new Thickness(0, 1, 0, 1),
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(1),
                BorderBrush = Brushes.Transparent,
                Cursor = Cursors.Hand,
                Child = row
            };
            host.MouseEnter += (s, e) => { if (_activeKey != key) host.Background = new SolidColorBrush(Color.FromArgb(0x22, 0xFF, 0xFF, 0xFF)); };
            host.MouseLeave += (s, e) => { if (_activeKey != key) host.Background = Brushes.Transparent; };
            host.MouseLeftButtonUp += (s, e) => { e.Handled = true; Open(key); };
            item.Host = host;
            NavItems.Add(item);
            stack.Children.Add(host);
        }

        private static void RefreshNavSelection()
        {
            foreach (var it in NavItems)
            {
                bool on = it.Key == _activeKey;
                it.Host.Background = on ? new SolidColorBrush(Color.FromArgb(0x66, 0x3B, 0x8D, 0xFF)) : Brushes.Transparent;
                it.Host.BorderBrush = on ? new SolidColorBrush(Color.FromArgb(0x88, 0xA8, 0xDA, 0xFF)) : Brushes.Transparent;
                if (it.Label != null) it.Label.FontWeight = on ? FontWeights.Bold : FontWeights.Normal;
            }
        }

        // ------------------------------------------------------------------ 打开 / 关闭 / 切换页面

        public static void Open(string key = "overview", bool withAnim = true, bool rebuild = false)
        {
            try
            {
                EnsureOverlay();
                if (_overlay == null) return;
                if (string.IsNullOrEmpty(key)) key = "overview";
                _activeKey = key;
                bool wasOpen = _overlay.Visibility == Visibility.Visible;
                if (!wasOpen)
                {
                    _overlay.Visibility = Visibility.Visible;
                    _overlay.Opacity = 0;
                    var fade = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(KclMotion.Enabled ? 190 : 1));
                    _overlay.BeginAnimation(UIElement.OpacityProperty, fade);
                    KclMotion.Enter(_panel, 16, 400, 0, true);
                    try { Boot.DeferRefreshCard(_panel); } catch { }
                }
                RefreshNavSelection();
                try { Boot.SetRailQuickActive(key); } catch { }
                try { _navScroll.ScrollToVerticalOffset(Math.Max(0, NavItems.FindIndex(x => x.Key == key) * 35 - 90)); } catch { }
                var page = BuildPage(key);
                SwapContent(page, wasOpen && withAnim);
            }
            catch (Exception ex)
            {
                try { Boot.Log("hub open: " + ex); } catch { }
                try { KclMotion.Toast("工作台页面加载失败：" + KclUtil.CleanError(ex), true); } catch { }
            }
        }

        private static void SwapContent(UIElement page, bool animateOld)
        {
            if (_contentHost == null) return;
            try { Boot.UnregisterGlassTargets(_contentHost); } catch { }
            Action swap = () =>
            {
                _contentHost.Children.Clear();
                if (page != null) _contentHost.Children.Add(page);
                try
                {
                    if (page is FrameworkElement fe)
                    {
                        KclMotion.Enter(fe, 10, 300, 0, false);
                        fe.Dispatcher.BeginInvoke(new Action(() =>
                        {
                            try { KclMotion.EnhanceInteractive(fe); Boot.DeferRefreshCard(fe); } catch { }
                        }), DispatcherPriority.Loaded);
                    }
                }
                catch { }
            };
            if (animateOld && _contentHost.Children.Count > 0 && KclMotion.Enabled)
            {
                var old = _contentHost.Children[0] as FrameworkElement;
                if (old != null)
                {
                    var fade = new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(110));
                    fade.Completed += (s, e) => swap();
                    old.BeginAnimation(UIElement.OpacityProperty, fade);
                    return;
                }
            }
            swap();
        }

        public static void OpenWorldMap(string worldPath = null, bool threeD = false)
        {
            _pendingWorldPath = worldPath;
            MapPages.PendingWorldPath = worldPath;
            MapPages.PendingThreeD = threeD;
            Open("world");
        }

        public static void Close()
        {
            // 关闭新手引导即视为已阅读，避免每次启动都自动弹出
            try
            {
                if (_activeKey == "onboarding" && !KclStore.GetBool("OnboardingDone", false))
                    KclStore.Set("OnboardingDone", true);
            }
            catch { }
            if (_overlay == null || _overlay.Visibility != Visibility.Visible) return;
            try { Boot.SetRailQuickActive(null); } catch { }
            Action done = () =>
            {
                try { Boot.UnregisterGlassTargets(_overlay); } catch { }
                _overlay.Visibility = Visibility.Collapsed;
                if (_contentHost != null) _contentHost.Children.Clear();
                _overlay.Opacity = 1;
            };
            if (KclMotion.Enabled)
            {
                var fade = new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(150));
                fade.Completed += (s, e) => done();
                _overlay.BeginAnimation(UIElement.OpacityProperty, fade);
            }
            else done();
        }

        private static UIElement BuildPage(string key)
        {
            switch (key)
            {
                case "ai": return WrapScroll(AiWorkspace.Build());
                case "accounts": return AccountsPro.BuildAccounts();
                case "skins": return AccountsPro.BuildSkins();
                case "instances": return ProPages.BuildInstances();
                case "launch": return ProPages.BuildLaunch();
                case "diagnostics": return ExtraPages.BuildDiagnostics();
                case "stats": return ExtraPages.BuildStats();
                case "migration": return ExtraPages.BuildMigration();
                case "java": return JavaPro.Build();
                case "world": return MapPages.BuildWorld();
                case "saves": return MapPages.BuildSaves();
			case "cloudbackup": return CloudBackupPage.Build();
                case "seed": return MapPages.BuildSeed();
                case "schematic": return MapPages.BuildSchematics();
                case "appearance": return ProPages.BuildAppearance();
                case "terracotta": return TerracottaPro.Build();
                case "servers": return FeaturePages.BuildServers();
                case "packs": return FeaturePages.BuildPacks();
                case "experiments": return ProPages.BuildExperiments();
                case "settings": return ProPages.BuildSettings();
                case "mapdownload": return MapDownload.Build();
                case "onboarding": return ProPages.BuildOnboarding();
                default: return ProPages.BuildOverview();
            }
        }

        private static UIElement WrapScroll(UIElement content)
        {
            return content;
        }

        // ------------------------------------------------------------------ 更新确认弹窗

        public static bool PromptUpdateDownload(string versionText, string currentVersion, string notes)
        {
            try
            {
                System.Windows.Application app = System.Windows.Application.Current;
                if (app == null || app.Dispatcher == null) return false;
                if (!app.Dispatcher.CheckAccess())
                {
                    return (bool)app.Dispatcher.Invoke(new Func<bool>(() => PromptUpdateDownload(versionText, currentVersion, notes)));
                }
                EnsureOverlay();
                Window owner = MainWindow;
                var win = new Window
                {
                    Width = 480,
                    SizeToContent = SizeToContent.Height,
                    WindowStyle = WindowStyle.None,
                    AllowsTransparency = true,
                    Background = Brushes.Transparent,
                    ShowInTaskbar = false,
                    ResizeMode = ResizeMode.NoResize,
                    Topmost = true,
                    WindowStartupLocation = (owner != null && owner.IsVisible) ? WindowStartupLocation.CenterOwner : WindowStartupLocation.CenterScreen
                };
                if (owner != null && owner.IsVisible) win.Owner = owner;

                bool accepted = false;
                var stack = new StackPanel();
                stack.Children.Add(KclUi.Label(KclL.T("发现新版本 ", "New version available ") + versionText, 20, true));
                var sub = KclUi.Label(KclL.T("当前版本 " + currentVersion + "  →  最新版本 " + versionText, "Current " + currentVersion + "  →  Latest " + versionText), 11.2, false, true);
                sub.Margin = new Thickness(0, 4, 0, 0);
                stack.Children.Add(sub);
                KclUi.AddGap(stack, 10);

                string noteBody = string.IsNullOrWhiteSpace(notes)
                    ? KclL.T("发现新版本，是否立即下载更新？", "A new version is available. Download it now?")
                    : notes.Trim();
                var noteText = KclUi.Label(noteBody, 11.8, false, false);
                noteText.LineHeight = 20;
                var noteScroll = new ScrollViewer
                {
                    Content = noteText,
                    MaxHeight = 178,
                    VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                    HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                    Focusable = false
                };
                var noteBox = new Border
                {
                    Background = new SolidColorBrush(Color.FromArgb(0x38, 0x07, 0x0E, 0x1C)),
                    CornerRadius = new CornerRadius(12),
                    Padding = new Thickness(13, 10, 13, 10),
                    BorderBrush = new SolidColorBrush(Color.FromArgb(0x48, 255, 255, 255)),
                    BorderThickness = new Thickness(1),
                    Child = noteScroll
                };
                stack.Children.Add(noteBox);
                KclUi.AddGap(stack, 9);

                var hint = KclUi.Label(KclL.T("点击下载后，左下角按钮会实时显示下载百分比；下载完成后关闭启动器即可自动安装，主题、壁纸与账号配置都会保留。", "After downloading starts, the bottom-left button shows progress; close the launcher to install automatically. Your settings are preserved."), 10.6, false, true);
                stack.Children.Add(hint);
                KclUi.AddGap(stack, 12);

                var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
                var skipBtn = KclUi.Button(KclL.T("跳过此版本", "Skip this version"), () =>
                {
                    try { KclStore.Set("SkippedUpdateVersion", KclAutoUpdate.NormalizeVersion(versionText)); } catch { }
                    win.Close();
                }, false, 12);
                row.Children.Add(skipBtn);
                var laterBtn = KclUi.Button(KclL.T("暂不更新", "Not now"), () => win.Close(), false, 12);
                laterBtn.Margin = new Thickness(8, 0, 0, 0);
                row.Children.Add(laterBtn);
                var downloadBtn = KclUi.Button(KclL.T("立即下载", "Download"), () =>
                {
                    accepted = true;
                    win.Close();
                }, true, 12);
                downloadBtn.Margin = new Thickness(8, 0, 0, 0);
                row.Children.Add(downloadBtn);
                stack.Children.Add(row);

                var card = new Border
                {
                    CornerRadius = new CornerRadius(22),
                    Padding = new Thickness(22, 18, 22, 18),
                    Background = new LinearGradientBrush
                    {
                        StartPoint = new Point(0, 0),
                        EndPoint = new Point(1, 1),
                        GradientStops =
                        {
                            new GradientStop(Color.FromArgb(0xF7, 0x10, 0x1D, 0x3A), 0.0),
                            new GradientStop(Color.FromArgb(0xF5, 0x1B, 0x16, 0x3D), 0.55),
                            new GradientStop(Color.FromArgb(0xF7, 0x0C, 0x25, 0x45), 1.0)
                        }
                    },
                    BorderBrush = new LinearGradientBrush
                    {
                        StartPoint = new Point(0, 0),
                        EndPoint = new Point(1, 1),
                        GradientStops =
                        {
                            new GradientStop(Color.FromArgb(0xC8, 0xA8, 0xEA, 0xFF), 0.0),
                            new GradientStop(Color.FromArgb(0x70, 0xFF, 0xFF, 0xFF), 0.5),
                            new GradientStop(Color.FromArgb(0xB0, 0xD8, 0xA8, 0xFF), 1.0)
                        }
                    },
                    BorderThickness = new Thickness(1),
                    Child = stack,
                    Effect = new DropShadowEffect { BlurRadius = 38, ShadowDepth = 10, Opacity = 0.58, Color = Colors.Black }
                };
                win.Content = card;
                win.KeyDown += (s, e) =>
                {
                    if (e.Key == Key.Escape)
                    {
                        e.Handled = true;
                        win.Close();
                    }
                };
                win.ShowDialog();
                return accepted;
            }
            catch (Exception ex)
            {
                try { KclAutoUpdate.Log("prompt dialog failed: " + ex.Message); } catch { }
                return false;
            }
        }

        // ------------------------------------------------------------------ 通用确认弹窗

        public static bool Confirm(string title, string message, string okText = "确定", string cancelText = "取消")
        {
            try
            {
                System.Windows.Application app = System.Windows.Application.Current;
                if (app == null || app.Dispatcher == null) return false;
                if (!app.Dispatcher.CheckAccess())
                    return (bool)app.Dispatcher.Invoke(new Func<bool>(() => Confirm(title, message, okText, cancelText)));
                EnsureOverlay();
                Window owner = MainWindow;
                var win = new Window
                {
                    Width = 450,
                    SizeToContent = SizeToContent.Height,
                    WindowStyle = WindowStyle.None,
                    AllowsTransparency = true,
                    Background = Brushes.Transparent,
                    ShowInTaskbar = false,
                    ResizeMode = ResizeMode.NoResize,
                    Topmost = true,
                    WindowStartupLocation = (owner != null && owner.IsVisible) ? WindowStartupLocation.CenterOwner : WindowStartupLocation.CenterScreen
                };
                if (owner != null && owner.IsVisible) win.Owner = owner;
                bool ok = false;
                var stack = new StackPanel();
                stack.Children.Add(KclUi.Label(title ?? "请确认", 19, true));
                KclUi.AddGap(stack, 8);
                var body = KclUi.Label(message ?? "", 12, false, false);
                body.TextWrapping = TextWrapping.Wrap;
                body.LineHeight = 20;
                stack.Children.Add(body);
                KclUi.AddGap(stack, 14);
                var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
                row.Children.Add(KclUi.Button(cancelText ?? "取消", () => win.Close(), false, 12));
                var okBtn = KclUi.Button(okText ?? "确定", () => { ok = true; win.Close(); }, true, 12);
                okBtn.Margin = new Thickness(8, 0, 0, 0);
                row.Children.Add(okBtn);
                stack.Children.Add(row);
                win.Content = new Border
                {
                    CornerRadius = new CornerRadius(20),
                    Padding = new Thickness(22, 18, 22, 18),
                    Background = new LinearGradientBrush
                    {
                        StartPoint = new Point(0, 0),
                        EndPoint = new Point(1, 1),
                        GradientStops =
                        {
                            new GradientStop(Color.FromArgb(0xF7, 0x0F, 0x1D, 0x38), 0.0),
                            new GradientStop(Color.FromArgb(0xF7, 0x1C, 0x1B, 0x46), 1.0)
                        }
                    },
                    BorderBrush = new SolidColorBrush(Color.FromArgb(0x88, 0xFF, 0xFF, 0xFF)),
                    BorderThickness = new Thickness(1),
                    Child = stack,
                    Effect = new DropShadowEffect { BlurRadius = 34, ShadowDepth = 8, Opacity = 0.6, Color = Colors.Black }
                };
                win.ShowDialog();
                return ok;
            }
            catch { return false; }
        }

        // ------------------------------------------------------------------ Toast

        public static void ShowToast(string message, bool error = false)
        {
            try
            {
                EnsureOverlay();
                if (_toastHost == null) return;
                if (_currentToast != null) { try { _toastHost.Children.Remove(_currentToast); } catch { } }
                var border = new Border
                {
                    CornerRadius = new CornerRadius(14),
                    Padding = new Thickness(18, 9, 18, 10),
                    Background = new SolidColorBrush(error ? Color.FromArgb(0xE6, 0x7A, 0x1F, 0x2E) : Color.FromArgb(0xDD, 0x0D, 0x2A, 0x4D)),
                    BorderBrush = new SolidColorBrush(Color.FromArgb(0xAA, 0xFF, 0xFF, 0xFF)),
                    BorderThickness = new Thickness(1),
                    Child = KclUi.Label(message ?? "", 12.5, true),
                    Effect = new DropShadowEffect { BlurRadius = 18, ShadowDepth = 4, Opacity = 0.42, Color = Colors.Black }
                };
                _currentToast = border;
                _toastHost.Children.Add(border);
                KclMotion.Enter(border, -12, 300, 0, true);
                if (_toastTimer == null)
                {
                    _toastTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(2800) };
                    _toastTimer.Tick += (s, e) =>
                    {
                        _toastTimer.Stop();
                        var t = _currentToast;
                        if (t == null) return;
                        KclMotion.Exit(t, 200, () => { try { _toastHost.Children.Remove(t); if (ReferenceEquals(_currentToast, t)) _currentToast = null; } catch { } });
                    };
                }
                _toastTimer.Stop();
                _toastTimer.Interval = TimeSpan.FromMilliseconds(error ? 4200 : 2600);
                _toastTimer.Start();
            }
            catch (Exception ex) { try { Boot.Log("toast: " + ex.Message); } catch { } }
        }

        // ------------------------------------------------------------------ 主页追加区块（独立功能按钮 + 继续游玩）

        public static void AppendHomeSections(StackPanel stack)
        {
            if (stack == null) return;
            try
            {
                // 小型分隔
                stack.Children.Add(new Border
                {
                    Height = 1,
                    Background = new SolidColorBrush(Color.FromArgb(0x2E, 0xFF, 0xFF, 0xFF)),
                    Margin = new Thickness(0, 0, 0, 14)
                });

                if (KclStore.GetBool("HomeShowContinue", true))
                {
                    stack.Children.Add(BuildMiniHeader(KclL.T("继续游玩", "Continue Playing"), KclL.T("最近存档", "Recent worlds")));
                    stack.Children.Add(new Border { Height = 9 });
                    stack.Children.Add(BuildContinueCard());
                    stack.Children.Add(new Border { Height = 14 });
                }

                if (KclStore.GetBool("HomeShowEntries", true))
                {
                    stack.Children.Add(BuildMiniHeader(KclL.T("KCL 功能入口", "KCL Tools"), KclL.T("独立按钮 · 一键直达", "One-click tools")));
                    stack.Children.Add(new Border { Height = 9 });
                    var wrap = new WrapPanel { Orientation = Orientation.Horizontal };
                    AddEntry(wrap, KclL.T("查看存档地图", "World Map"), () => OpenWorldMap(null, false), KclUi.Accent);
                    AddEntry(wrap, KclL.T("继续游玩", "Quick Play"), () => Open("saves"), KclUi.Good);
                    AddEntry(wrap, KclL.T("种子探索", "Seed Finder"), () => Open("seed"), KclUi.Accent2);
                    AddEntry(wrap, KclL.T("投影 3D 预览", "Schematic 3D"), () => Open("schematic"), KclUi.Warn);
                    AddEntry(wrap, KclL.T("账号中心", "Accounts"), () => Open("accounts"), KclUi.Accent);
                    AddEntry(wrap, KclL.T("皮肤库", "Skins"), () => Open("skins"), KclUi.Accent2);
                    AddEntry(wrap, KclL.T("AI 工坊", "AI Studio"), () => Open("ai"), KclUi.Good);
                    AddEntry(wrap, KclL.T("Java 管理", "Java"), () => Open("java"), KclUi.Warn);
                    AddEntry(wrap, KclL.T("启动与内存", "Launch & RAM"), () => Open("launch"), KclUi.Accent);
                    AddEntry(wrap, KclL.T("启动诊断", "Diagnostics"), () => Open("diagnostics"), KclUi.Warn);
                    AddEntry(wrap, KclL.T("时长与相册", "Playtime & Shots"), () => Open("stats"), KclUi.Good);
                    AddEntry(wrap, KclL.T("迁移与隔离", "Migration"), () => Open("migration"), KclUi.Accent2);
                    AddEntry(wrap, KclL.T("联机大厅", "Multiplayer"), () => Open("terracotta"), KclUi.Good);
                    AddEntry(wrap, KclL.T("收藏服务器", "Servers"), () => Open("servers"), KclUi.Accent);
                    AddEntry(wrap, KclL.T("资源与光影", "Packs"), () => Open("packs"), KclUi.Accent2);
                    AddEntry(wrap, KclL.T("壁纸与外观", "Wallpaper"), () => Open("appearance"), KclUi.Accent2);
                    AddEntry(wrap, KclL.T("更多功能", "All Tools"), () => Open("overview"), KclUi.Warn);
                    stack.Children.Add(wrap);
                    stack.Children.Add(new Border { Height = 14 });
                }
            }
            catch (Exception ex) { try { Boot.Log("home sections: " + ex.Message); } catch { } }
        }

        private static Grid BuildMiniHeader(string title, string right)
        {
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var t = KclUi.Label(title, 14, true);
            g.Children.Add(t);
            var r = KclUi.Label(right, 10.2, false, true);
            Grid.SetColumn(r, 1);
            g.Children.Add(r);
            return g;
        }

        private static void AddEntry(WrapPanel wrap, string text, Action click, Color color)
        {
            var border = new Border
            {
                CornerRadius = new CornerRadius(11),
                Padding = new Thickness(12, 7, 12, 8),
                Margin = new Thickness(0, 0, 8, 8),
                Cursor = Cursors.Hand,
                Background = new SolidColorBrush(Color.FromArgb(0x2E, color.R, color.G, color.B)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(0x88, color.R, color.G, color.B)),
                BorderThickness = new Thickness(1),
                Child = KclUi.Label(text, 11.8, true, false, false)
            };
            border.MouseEnter += (s, e) => border.Background = new SolidColorBrush(Color.FromArgb(0x58, color.R, color.G, color.B));
            border.MouseLeave += (s, e) => border.Background = new SolidColorBrush(Color.FromArgb(0x2E, color.R, color.G, color.B));
            border.MouseLeftButtonUp += (s, e) => { e.Handled = true; try { if (click != null) click(); } catch { } };
            KclMotion.AttachPress(border, 1.5);
            wrap.Children.Add(border);
        }

        private static UIElement BuildContinueCard()
        {
            var body = new StackPanel();
            List<WorldInfo> worlds = null;
            try { worlds = WorldData.RecentWorlds(3); } catch { }
            if (worlds == null || worlds.Count == 0)
            {
                body.Children.Add(KclUi.Label(KclL.T("暂时没有找到存档，安装或创建一个世界后会显示在这里。", "No worlds found yet. Create or install one to continue instantly."), 11.8, false, true));
                var row0 = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 8, 0, 0) };
                row0.Children.Add(KclUi.Button(KclL.T("查看全部存档", "All Worlds"), () => Open("saves"), false, 11.5, true));
                body.Children.Add(row0);
                var c0 = KclUi.GlassCard(body, 16, new Thickness(14, 12, 14, 12), 0x24, 0x10);
                return c0;
            }
            var w = worlds[0];
            var top = new Grid();
            top.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var left = new StackPanel();
            left.Children.Add(KclUi.Label(w.Name ?? KclL.T("未命名存档", "Unnamed world"), 15, true));
            left.Children.Add(KclUi.Label((w.VersionName ?? "") + "  ·  " + w.LastWrite.ToString("yyyy-MM-dd HH:mm"), 10.6, false, true));
            top.Children.Add(left);
            var badge = KclUi.Pill(KclL.T("最近游玩", "Recent"), KclUi.Good);
            Grid.SetColumn(badge, 1);
            top.Children.Add(badge);
            body.Children.Add(top);
            var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 10, 0, 0) };
            row.Children.Add(KclUi.Button(KclL.T("继续游玩", "Continue"), () =>
            {
                Close();
                KclUtil.QuickPlaySave(w.Instance, w.FolderName);
            }, true, 12));
            row.Children.Add(new Border { Width = 8 });
            row.Children.Add(KclUi.Button(KclL.T("查看存档地图", "View Map"), () => OpenWorldMap(w.Path, false), false, 12));
            row.Children.Add(new Border { Width = 8 });
            row.Children.Add(KclUi.Button(KclL.T("3D 预览", "3D Preview"), () => OpenWorldMap(w.Path, true), false, 12));
            body.Children.Add(row);
            return KclUi.GlassCard(body, 16, new Thickness(14, 12, 14, 12), 0x24, 0x10);
        }
    }
}