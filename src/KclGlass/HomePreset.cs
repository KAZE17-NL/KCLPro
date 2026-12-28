using System;
using System.Diagnostics;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace KclGlass
{
    /// <summary>
    /// KCL PRO 官方主页预设 home：
    /// 置顶公告 + QQ 群入口 + 更新日志；同时负责设置页新增 home 预设项与移除“基础”卡片。
    /// PCL 原生机制读取 UiCustomType=3 / UiCustomPreset=100，未知预设 100 会让原生内容为空，
    /// 这里把自建主页放进 PanCustom；切换到其他预设时自动移除自建层，避免两套主页重叠。
    /// </summary>
    internal static class HomePreset
    {
        public const int PresetId = 100;
        private const string PresetLabel = "home（KCL PRO 官方主页）";
        private const string QqUrl = "https://qm.qq.com/q/iaVUDksk1O";
        private const string AuthorQqUrl = "https://qm.qq.com/q/uySj1NkcmI";

        private static readonly FontFamily UiFont = new FontFamily("Microsoft YaHei UI, Segoe UI");
        private static readonly FontFamily UiLightFont = new FontFamily("Microsoft YaHei UI Light, Microsoft YaHei UI, Segoe UI");
        private static readonly FontFamily LatinFont = new FontFamily("Segoe UI, Microsoft YaHei UI");
        private static readonly Color Gold = Color.FromRgb(0xFF, 0xD9, 0x8A);
        private static readonly Color Aqua = Color.FromRgb(0x96, 0xDF, 0xFF);
        private static readonly Color Mint = Color.FromRgb(0x9F, 0xF0, 0xCF);
        private static readonly Color WarmGold = Color.FromRgb(0xFF, 0xC7, 0x7A);

        // LabyMod 5 风格色板：深色哑光底 + 电光蓝强调
        private static readonly Color LabyBlue = Color.FromRgb(0x2F, 0x7F, 0xF6);
        private static readonly Color LabyBlueLight = Color.FromRgb(0x6F, 0xB3, 0xFF);
        private static readonly Color LabyPanel = Color.FromRgb(0x12, 0x16, 0x20);
        private static readonly Color LabyPanelHi = Color.FromRgb(0x17, 0x1C, 0x28);
        private static readonly Color LabyBorder = Color.FromRgb(0x25, 0x2C, 0x3A);
        private static readonly Color LabyText = Color.FromRgb(0xF4, 0xF7, 0xFB);
        private static readonly Color LabySub = Color.FromRgb(0x8A, 0x96, 0xAC);

        private sealed class LogItem
        {
            public string Lead;
            public string Desc;
            public LogItem(string lead, string desc) { Lead = lead; Desc = desc; }
        }

        private static object _page;
        private static Panel _panCustom;
        private static FrameworkElement _panLog;
        private static FrameworkElement _panHint;
        private static FrameworkElement _homeRoot;
        private static DispatcherTimer _timer;
        private static bool _hiddenNative;
        private static bool _rebuildPending;

        // ------------------------------------------------------------------ 页面钩子

        public static void HookLaunchRight(FrameworkElement page)
        {
            try
            {
                _page = page;
                _panCustom = GetMember(page, "PanCustom") as Panel;
                if (_panCustom != null) _panCustom.ClipToBounds = true;
                _panLog = GetMember(page, "PanLog") as FrameworkElement;
                _panHint = GetMember(page, "PanHint") as FrameworkElement;
                EnsureActiveHome();
                Boot.Log("home: launch right hooked, panCustom=" + (_panCustom != null));
                // 页面每次重新进入都重建一份主页（含玻璃着色器目标），避免复用已卸载的着色器子树导致文字发虚
                _rebuildPending = true;
                EnsureTimer();
                Sync();
                page.Dispatcher.BeginInvoke(new Action(Sync), DispatcherPriority.Loaded);
                page.Dispatcher.BeginInvoke(new Action(Sync), DispatcherPriority.ApplicationIdle);
            }
            catch (Exception ex) { Boot.Log("home launch hook: " + ex.Message); }
        }

        public static void HookSetupPage(FrameworkElement page)
        {
            try
            {
                ApplySetupPage(page);
                page.Dispatcher.BeginInvoke(new Action(() =>
                {
                    try { ApplySetupPage(page); } catch (Exception ex) { Boot.Log("home setup delayed: " + ex.Message); }
                }), DispatcherPriority.Loaded);
                page.Dispatcher.BeginInvoke(new Action(() =>
                {
                    try { ApplySetupPage(page); } catch (Exception ex) { Boot.Log("home setup idle: " + ex.Message); }
                }), DispatcherPriority.ApplicationIdle);
            }
            catch (Exception ex) { Boot.Log("home setup hook: " + ex.Message); }
        }

        private static void ApplySetupPage(FrameworkElement page)
        {
            HideBasicCard(page);
            EnsurePresetOption(page);
        }

        private static void EnsureTimer()
        {
            if (_timer != null) return;
            _timer = new DispatcherTimer(DispatcherPriority.Background)
            {
                Interval = TimeSpan.FromMilliseconds(110)
            };
            _timer.Tick += (s, e) =>
            {
                try { Sync(); } catch (Exception ex) { Boot.Log("home sync: " + ex.Message); }
            };
            _timer.Start();
        }

        /// <summary>强制启用 KCL 官方主页预设（未知预设 100 让 PCL 原生内容为空，由我们填更新日志）。</summary>
        private static void EnsureActiveHome()
        {
            try
            {
                if (PCL.Settings.Get<int>("UiCustomType") != 3 || PCL.Settings.Get<int>("UiCustomPreset") != PresetId)
                {
                    PCL.Settings.Set("UiCustomType", 3);
                    PCL.Settings.Set("UiCustomPreset", PresetId);
                }
            }
            catch (Exception ex) { Boot.Log("home: ensure preset failed " + ex.Message); }
        }

        private static bool IsHomeActive()
        {
            try
            {
                return PCL.Settings.Get<int>("UiCustomType") == 3
                    && PCL.Settings.Get<int>("UiCustomPreset") == PresetId;
            }
            catch { return false; }
        }

        /// <summary>主页个性化设置变化后，让 PanCustom 立即按新内容重建。</summary>
        public static void Invalidate()
        {
            _rebuildPending = true;
            try { Sync(); } catch { }
        }

        /// <summary>让 PanCustom 始终只保留与当前预设匹配的内容：home 激活时只有自建主页，否则移除自建层。</summary>
        private static void Sync()
        {
            var pageFe = _page as FrameworkElement;
            if (pageFe == null || _panCustom == null) return;
            if (!pageFe.IsLoaded) return; // 停留在设置页等未挂载状态时不要动主页容器

            bool active = IsHomeActive();
            if (active)
            {
                bool ok = !_rebuildPending
                    && _homeRoot != null
                    && ReferenceEquals(_homeRoot.Parent, _panCustom)
                    && _panCustom.Children.Count == 1
                    && ReferenceEquals(_panCustom.Children[0], _homeRoot);
                if (!ok)
                {
                    try { if (_homeRoot != null) Boot.UnregisterGlassTargets(_homeRoot); } catch { }
                    _rebuildPending = false;
                    _homeRoot = BuildHome();
                    _panCustom.Children.Clear();
                    _panCustom.Children.Add(_homeRoot);
                    _homeRoot.Visibility = Visibility.Visible;
                    Boot.DeferRefreshCard(_homeRoot);
                    Boot.Log("home: attached to PanCustom");
                    try
                    {
                        KclMotion.Enter(_homeRoot, 14, 320, 0, false);
                        _homeRoot.Dispatcher.BeginInvoke(new Action(() => { try { KclMotion.EnhanceInteractive(_homeRoot); } catch { } }), DispatcherPriority.Loaded);
                    }
                    catch { }
                }
                if (_panLog != null) _panLog.Visibility = Visibility.Collapsed;
                if (_panHint != null) _panHint.Visibility = Visibility.Collapsed;
                if (_homeRoot != null)
                {
                    var want = pageFe.IsVisible ? Visibility.Visible : Visibility.Collapsed;
                    if (_homeRoot.Visibility != want)
                    {
                        _homeRoot.Visibility = want;
                        if (want == Visibility.Visible) Boot.DeferRefreshCard(_homeRoot);
                    }
                }
                _hiddenNative = true;
            }
            else
            {
                _rebuildPending = false;
                if (_homeRoot != null)
                {
                    try { Boot.UnregisterGlassTargets(_homeRoot); } catch { }
                    if (_panCustom.Children.Contains(_homeRoot)) _panCustom.Children.Remove(_homeRoot);
                    _homeRoot = null;
                    Boot.Log("home: detached for native preset");
                }
                if (_hiddenNative)
                {
                    // 恢复 PCL 默认状态（非调试模式下启动日志卡片与快照提示都是折叠的）
                    if (_panLog != null) _panLog.Visibility = Visibility.Collapsed;
                    if (_panHint != null) _panHint.Visibility = Visibility.Collapsed;
                    _hiddenNative = false;
                }
            }
        }

        // ------------------------------------------------------------------ 设置页：移除“基础”卡片 + 新增 home 预设项

        // 删除原版「个性化」下的「基础」与「背景图片」两张卡片（整块移除，不留空白）
        private static void HideBasicCard(FrameworkElement page)
        {
            HideSetupCard(page, "CardLauncher", "基础", "basic");
            HideSetupCard(page, "CardBackground", "背景图片", "background");
        }

        private static void HideSetupCard(FrameworkElement page, string member, string title, string logName)
        {
            FrameworkElement card = GetMember(page, member) as FrameworkElement;
            if (card == null) card = page.FindName(member) as FrameworkElement;
            if (card == null) card = FindCardByTitle(page, title);
            if (card == null) return;
            if (card.Visibility != Visibility.Collapsed)
            {
                card.Visibility = Visibility.Collapsed;
                card.Height = 0;
                card.Margin = new Thickness(0);
                Boot.Log("home: " + logName + " card hidden");
            }
            var host = VisualTreeHelper.GetParent(card) as FrameworkElement;
            if (host != null && host.Name == "PanMain" && host.Visibility != Visibility.Collapsed)
            {
                // 卡片本身已隐藏，父容器保留其余卡片
            }
        }

        private static void EnsurePresetOption(DependencyObject root)
        {
            ComboBox combo = null;
            FindCombo(root, ref combo);
            if (combo == null) return;

            object homeItem = null;
            foreach (object o in combo.Items)
            {
                var dep = o as DependencyObject;
                if (dep == null) continue;
                string val = null;
                try { val = PCL.SettingService.GetValue(dep); } catch { }
                if (val == PresetId.ToString()) { homeItem = o; break; }
            }

            if (homeItem == null)
            {
                try
                {
                    var item = new PCL.MyComboBoxItem { Content = PresetLabel };
                    PCL.SettingService.SetValue(item, PresetId.ToString());
                    combo.Items.Add(item);
                    homeItem = item;
                    Boot.Log("home: preset option added, items=" + combo.Items.Count);
                }
                catch (Exception ex) { Boot.Log("home: add preset option failed: " + ex.Message); }
            }

            try
            {
                if (homeItem != null && PCL.Settings.Get<int>("UiCustomPreset") == PresetId && !ReferenceEquals(combo.SelectedItem, homeItem))
                {
                    combo.SelectedItem = homeItem;
                    Boot.Log("home: preset option selected");
                }
            }
            catch (Exception ex) { Boot.Log("home: select preset option failed: " + ex.Message); }
        }

        private static void FindCombo(DependencyObject root, ref ComboBox found)
        {
            if (root == null || found != null) return;
            var cb = root as ComboBox;
            if (cb != null)
            {
                try
                {
                    if (PCL.SettingService.GetKey(cb) == "UiCustomPreset") { found = cb; return; }
                }
                catch { }
            }
            int n = 0;
            try { n = VisualTreeHelper.GetChildrenCount(root); } catch { }
            for (int i = 0; i < n && found == null; i++)
            {
                DependencyObject ch = null;
                try { ch = VisualTreeHelper.GetChild(root, i); } catch { }
                FindCombo(ch, ref found);
            }
            if (found == null && n == 0)
            {
                try
                {
                    foreach (object ch in LogicalTreeHelper.GetChildren(root))
                    {
                        var dep = ch as DependencyObject;
                        if (dep != null) FindCombo(dep, ref found);
                        if (found != null) break;
                    }
                }
                catch { }
            }
        }

        private static FrameworkElement FindCardByTitle(DependencyObject root, string title)
        {
            if (root == null) return null;
            var fe = root as FrameworkElement;
            if (fe != null && fe.GetType().FullName == "PCL.MyCard")
            {
                try
                {
                    var p = fe.GetType().GetProperty("Title", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                    if (p != null && (p.GetValue(fe, null) as string) == title) return fe;
                }
                catch { }
            }
            int n = 0;
            try { n = VisualTreeHelper.GetChildrenCount(root); } catch { }
            for (int i = 0; i < n; i++)
            {
                DependencyObject ch = null;
                try { ch = VisualTreeHelper.GetChild(root, i); } catch { }
                var r = FindCardByTitle(ch, title);
                if (r != null) return r;
            }
            return null;
        }

        // ------------------------------------------------------------------ home 主页内容

        private static void EnsureHomeBuilt()
        {
            if (_homeRoot != null) return;
            _homeRoot = BuildHome();
            Boot.Log("home: UI built");
        }

        private static FrameworkElement BuildHome()
        {
            // 右侧整体重构为单块透明液态玻璃“社区中心”面板，所有内容用统一留白和细分隔线组织
            var content = new Grid { Tag = "KCL_HOME_ROOT", ClipToBounds = true };
            content.Children.Add(BuildHomeBoard());

            // 用 ScrollViewer 约束高度并裁切视口，避免长内容越界叠加到其他页面
            var scroll = new ScrollViewer
            {
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                PanningMode = PanningMode.VerticalOnly,
                Focusable = false,
                Tag = "KCL_HOME_SCROLL",
                Content = content
            };
            return scroll;
        }
        private static Grid BuildHomeBoard()
        {
            // 主页右侧恢复为 1.2.6 的「更新日志」玻璃卡片栏（紧凑、只有更新日志，不放社区/功能磁贴）
            var root = new Grid { Tag = "KCL_UPDATE_LOG_BOARD" };
            root.Children.Add(BuildUpdateLogBoard());
            return root;
        }

        private static FrameworkElement BuildUpdateLogBoard()
        {
            var wrap = new StackPanel { Margin = new Thickness(4, 12, 10, 14) };

            // 顶部标题
            var head = new Grid { Margin = new Thickness(6, 0, 2, 10) };
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var titleStack = new StackPanel();
            var title = new TextBlock
            {
                Text = "更新日志",
                FontFamily = UiFont, FontSize = 21, FontWeight = FontWeights.Bold,
                Foreground = Brushes.White
            };
            Shadow(title, 0.85, 7, 1.3);
            titleStack.Children.Add(title);
            var sub = new TextBlock
            {
                Text = "KCL PRO · 新增功能与修复记录",
                FontFamily = UiFont, FontSize = 11.2, FontWeight = FontWeights.SemiBold,
                Foreground = new SolidColorBrush(Color.FromArgb(0xEE, 0xFF, 0xFF, 0xFF)),
                Margin = new Thickness(0, 2, 0, 0)
            };
            Shadow(sub, 0.8, 6, 1.1);
            titleStack.Children.Add(sub);
            KclUi.RegisterHeaderInk(title, sub);
            head.Children.Add(titleStack);
            var ver = new Border
            {
                CornerRadius = new CornerRadius(9),
                Background = new SolidColorBrush(Color.FromArgb(0x55, 0xFF, 0xFF, 0xFF)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(0x99, 0xFF, 0xFF, 0xFF)),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(10, 3, 10, 4),
                VerticalAlignment = VerticalAlignment.Top,
                Child = new TextBlock
                {
                    Text = "V1.3.6",
                    FontFamily = LatinFont, FontSize = 11, FontWeight = FontWeights.Bold,
                    Foreground = Brushes.White
                }
            };
            if (ver.Child is TextBlock verText) KclUi.RegisterHeaderInk(verText);
            Grid.SetColumn(ver, 1);
            head.Children.Add(ver);
            wrap.Children.Add(head);

            wrap.Children.Add(BuildLogCard("V1.3.6", "本次更新 · 地图下载、3D 披风、托盘与体验增强", Aqua, new[]
            {
                new LogItem("地图（实验）下载", "原版下载页新增「地图（实验）」分类：可从镜像搜索地图、查看文件版本并一键下载安装到当前版本存档；该功能仍属实验阶段。"),
                new LogItem("3D 披风与头部跟随", "主界面 3D 人物自动检测并挂载当前披风；头部随鼠标方向自然转动，按住人物拖动即可旋转查看披风与全身。"),
                new LogItem("可拖动 KCL 悬浮球", "悬浮球默认停靠右上角且不遮挡版本徽章，按住即可拖动到任意位置，位置自动记忆。"),
                new LogItem("托盘与关闭确认", "点击右上角 X 弹出「关闭窗口 / 隐藏到托盘」确认窗，支持「下次不再提醒」；隐藏后可从系统托盘一键恢复。"),
                new LogItem("下载任务中心增强", "保留原版任务卡片与取消按钮，新增总进度、实时速度、剩余文件、线程调节、全部取消、复制摘要与最近任务历史。"),
                new LogItem("界面精简与增强", "设置个性化移除基础功能与背景图片；新增启动器更新与回滚、Beta 更新通道、Ctrl+K 页面搜索、Mod 全部更新、JVM 预设、迁移包含存档/Mod、存档云备份 WebDAV。")
            }));

            wrap.Children.Add(BuildLogCard("V1.3.5", "往期更新 · 左下角检查更新与下载确认", Aqua, new[]
            {
                new LogItem("左下角检查更新按钮", "工作台左侧栏底部新增常驻「检查更新」按钮：当前没有下载任务时，点击即向 GitHub 检查最新版本；已是最新则提示当前版本。"),
                new LogItem("先询问再下载", "启动自动检测或手动检查发现新版本时，先弹出液态玻璃更新确认窗，展示版本号与更新内容；选「暂不更新」不会下载，选「立即下载」才开始，不再后台静默下载。"),
                new LogItem("实时下载百分比", "用户确认下载后，左下角按钮实时显示「下载中 0%–100%」；下载支持断点续传与自动重试，校验 SHA-256 通过后提示关闭启动器即可自动覆盖更新。"),
                new LogItem("配置无损保留", "更新仍完整保留主题、自定义主色、公告、壁纸与账号配置，覆盖安装后版本号同步为 V1.3.5。")
            }));

            wrap.Children.Add(BuildLogCard("V1.3.4", "往期更新 · 丝滑入场动画与全版本升级通道", Aqua, new[]
            {
                new LogItem("丝滑启动入场", "主窗口自右侧平滑滑入居中，左侧保留 3 层半透明模糊玻璃拖影；落位后更新日志纵向裁切扫入，并带青白粉扫描线。"),
                new LogItem("首帧完整渲染", "修复启动交接时的灰白空板：主窗在隐藏状态下完成首帧绘制后再滑入，启动窗关闭到滑入开始衔接约 42ms，异常时自动解除隐藏与残影。"),
                new LogItem("全版本升级通道", "GitHub Releases 自动更新全量开启：保留 V1.3.1 等历史版本；旧版本启动后自动检测 V1.3.4，后台下载并校验 SHA-256，退出后自动覆盖。"),
                new LogItem("配置无损保留", "更新时保留主题、自定义主色、公告、壁纸与账号数据，仅把版本号写入 V1.3.4；安装包与核心 DLL 已重新签名。")
            }));

            wrap.Children.Add(BuildLogCard("V1.3.0", "往期更新 · 大卡快捷入口与增强工具", Aqua, new[]
            {
                new LogItem("继续游玩大卡", "左侧 3D 圆框上方改为 282×96 整卡大图，铺满「林间栈桥」背景并叠加玻璃高光、暗角与标签，点一下继续上次存档。"),
                new LogItem("启动诊断", "Mod 一键体检（重复/缺失前置/已知冲突，可一键禁用旧重复项）；存档启动前自动快照并可恢复副本；崩溃日志自动归类；下载队列中心支持并行、断点续传与失败重试。"),
                new LogItem("时长与相册", "自动统计游戏时长、启动次数、平均时长与 7 日趋势；截图相册按月份浏览全部实例截图，可归档副本。"),
                new LogItem("迁移与隔离", "一键迁移包导出/导入 KCL 配置、壁纸与每实例独立 Java 模式/版本范围、内存档位、JVM 参数和版本隔离。"),
                new LogItem("主题与壁纸工坊", "新增薄荷绿、紫罗兰主题与任意 #RRGGBB 自定义主色；壁纸新增内置「林间栈桥」一键切换。"),
                new LogItem("迷你启动悬浮球", "右下角小圆球实时显示启动/下载百分比，点击展开迷你面板；启动器最小化时桌面置顶悬浮球继续显示进度。"),
                new LogItem("液态玻璃与窄窗适配", "所有新增页面统一实时折射玻璃卡片、总览磁贴与窄窗口自适应排版。"),
                new LogItem("安装包重签", "版本升级 1.3.0，安装包重新打包并数字签名。")
            }));

            wrap.Children.Add(BuildLogCard("V1.2.7", "往期更新 · 工作台与体验升级", Mint, new[]
            {
                new LogItem("工作台侧边栏", "账号、皮肤、版本、Java、存档地图、种子、投影、壁纸、联机、AI 工坊等 16 项功能统一收进侧边栏，外置侧栏四格按钮一键打开。"),
                new LogItem("继续游玩快捷入口", "上次进入的存档固定在 3D 圆框上方，点一下直接继续。"),
                new LogItem("3D 皮肤框", "换皮肤 / 修改信息 / 切换账号三个原生按钮保留在框内底部；切换账号直接回到登录页。"),
                new LogItem("账号中心修复", "微软账号名正确解密显示；支持正版 / 离线 / Yggdrasil 多账号管理。"),
                new LogItem("世界地图提速", "2D / 3D 存档地图并行解析区域文件，大存档也能几秒出图，窄窗口自适应排版。"),
                new LogItem("存档与种子页", "世界与存档、种子探索重新排版，819 宽窗口不再挤压或裁切。"),
                new LogItem("液态玻璃与动效", "全局面板、卡片与弹窗统一高透实时折射玻璃，过渡与按压动画更顺滑。"),
                new LogItem("安装包重签", "版本升级 1.2.7，安装包重新打包并数字签名。")
            }));
            return wrap;
        }

        private static Border HomeGap(double h)
        {
            return new Border { Height = h, Background = Brushes.Transparent, IsHitTestVisible = false };
        }

        private static Grid BuildMiniSectionHeader(string title, string rightCaption)
        {
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var t = new TextBlock
            {
                Text = title,
                FontFamily = UiFont,
                FontSize = 14.2,
                FontWeight = FontWeights.Bold,
                Foreground = Brushes.White
            };
            Shadow(t, 0.82, 6, 1.2);
            g.Children.Add(t);
            var r = new TextBlock
            {
                Text = rightCaption,
                FontFamily = UiFont,
                FontSize = 10.4,
                FontWeight = FontWeights.SemiBold,
                Foreground = new SolidColorBrush(Color.FromArgb(0xE8, 0xFF, 0xFF, 0xFF)),
                VerticalAlignment = VerticalAlignment.Bottom,
                HorizontalAlignment = HorizontalAlignment.Right
            };
            Shadow(r, 0.78, 5, 1.1);
            Grid.SetColumn(r, 1);
            g.Children.Add(r);
            return g;
        }

        private static Border BuildCommunityTile(string title, string sub, string url, string hint, Color accent, bool groupIcon)
        {
            var normalBg = new SolidColorBrush(Color.FromArgb(0x1A, 0xFF, 0xFF, 0xFF));
            var hoverBg = new SolidColorBrush(Color.FromArgb(0x36, 0xFF, 0xFF, 0xFF));
            var normalBorder = new SolidColorBrush(Color.FromArgb(0x3C, 0xFF, 0xFF, 0xFF));
            var hoverBorder = new SolidColorBrush(Color.FromArgb(0x78, 0xFF, 0xFF, 0xFF));
            var tile = new Border
            {
                CornerRadius = new CornerRadius(14),
                Background = normalBg,
                BorderBrush = normalBorder,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(11, 10, 10, 10),
                Cursor = System.Windows.Input.Cursors.Hand,
                MinHeight = 68,
                Tag = "KCL_COMMUNITY_TILE"
            };
            tile.MouseEnter += (s, e) => { tile.Background = hoverBg; tile.BorderBrush = hoverBorder; };
            tile.MouseLeave += (s, e) => { tile.Background = normalBg; tile.BorderBrush = normalBorder; };
            tile.MouseLeftButtonUp += (s, e) => { e.Handled = true; OpenLink(url, hint); };

            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(36) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(10) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var iconHost = new Border
            {
                Width = 36,
                Height = 36,
                CornerRadius = new CornerRadius(11),
                VerticalAlignment = VerticalAlignment.Center,
                BorderThickness = new Thickness(1),
                BorderBrush = new SolidColorBrush(Color.FromArgb(0x66, 0xFF, 0xFF, 0xFF)),
                Background = new LinearGradientBrush
                {
                    StartPoint = new Point(0, 0),
                    EndPoint = new Point(1, 1),
                    GradientStops =
                    {
                        new GradientStop(Color.FromArgb(0xD9, MixWhite(accent, 0.12).R, MixWhite(accent, 0.12).G, MixWhite(accent, 0.12).B), 0.0),
                        new GradientStop(Color.FromArgb(0xCC, Darken(accent, 0.44).R, Darken(accent, 0.44).G, Darken(accent, 0.44).B), 1.0)
                    }
                },
                Child = new Path
                {
                    Data = Geometry.Parse(groupIcon ? GroupIconData : UserIconData),
                    Stroke = new SolidColorBrush(Color.FromArgb(0xF2, 0xFF, 0xFF, 0xFF)),
                    StrokeThickness = 1.55,
                    StrokeStartLineCap = PenLineCap.Round,
                    StrokeEndLineCap = PenLineCap.Round,
                    StrokeLineJoin = PenLineJoin.Round,
                    Width = 17,
                    Height = 17,
                    Stretch = Stretch.Uniform,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                }
            };
            g.Children.Add(iconHost);

            var texts = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            var titleBlock = new TextBlock
            {
                Text = title,
                FontFamily = UiFont,
                FontSize = 13.6,
                FontWeight = FontWeights.Bold,
                Foreground = Brushes.White
            };
            Shadow(titleBlock, 0.82, 7, 1.2);
            var subBlock = new TextBlock
            {
                Text = sub,
                FontFamily = UiFont,
                FontSize = 10.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = new SolidColorBrush(Color.FromArgb(0xF2, 0xFF, 0xFF, 0xFF)),
                Margin = new Thickness(0, 2, 0, 0),
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            Shadow(subBlock, 0.8, 6, 1.1);
            texts.Children.Add(titleBlock);
            texts.Children.Add(subBlock);
            Grid.SetColumn(texts, 2);
            g.Children.Add(texts);

            var arrow = new Path
            {
                Data = Geometry.Parse("M 0,0 L 4.6,5.2 L 0,10.4"),
                Stroke = new SolidColorBrush(Color.FromArgb(0xEB, 0xFF, 0xFF, 0xFF)),
                StrokeThickness = 1.8,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
                StrokeLineJoin = PenLineJoin.Round,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(2, 0, 2, 0)
            };
            Grid.SetColumn(arrow, 3);
            g.Children.Add(arrow);

            tile.Child = g;
            return tile;
        }

        private static Border BuildUpdateTile(string title, string desc, Color accent)
        {
            var tile = new Border
            {
                CornerRadius = new CornerRadius(14),
                Background = new SolidColorBrush(Color.FromArgb(0x14, 0xFF, 0xFF, 0xFF)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(0x30, 0xFF, 0xFF, 0xFF)),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(12, 10, 12, 11),
                MinHeight = 76
            };
            var st = new StackPanel();
            var head = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            head.Children.Add(new Border
            {
                Width = 6,
                Height = 6,
                CornerRadius = new CornerRadius(3),
                Background = new SolidColorBrush(accent),
                Margin = new Thickness(0, 0, 7, 0),
                VerticalAlignment = VerticalAlignment.Center
            });
            var titleBlock = new TextBlock
            {
                Text = title,
                FontFamily = UiFont,
                FontSize = 12.6,
                FontWeight = FontWeights.Bold,
                Foreground = Brushes.White
            };
            Shadow(titleBlock, 0.8, 6, 1.1);
            TextOptions.SetTextFormattingMode(titleBlock, TextFormattingMode.Display);
            head.Children.Add(titleBlock);
            st.Children.Add(head);
            var descBlock = new TextBlock
            {
                Text = desc,
                FontFamily = UiFont,
                FontSize = 10.7,
                FontWeight = FontWeights.Medium,
                Foreground = new SolidColorBrush(Color.FromArgb(0xF2, 0xFF, 0xFF, 0xFF)),
                TextWrapping = TextWrapping.Wrap,
                LineHeight = 16.5,
                Margin = new Thickness(13, 5, 0, 0)
            };
            Shadow(descBlock, 0.75, 5, 1);
            st.Children.Add(descBlock);
            tile.Child = st;
            return tile;
        }
        private static Grid SectionHeading(string title, string tag)
        {
            var g = new Grid { Margin = new Thickness(2, 0, 2, 9) };
            var t = new TextBlock
            {
                Text = title,
                FontFamily = UiFont,
                FontSize = 21.5,
                FontWeight = FontWeights.Bold,
                Foreground = Brushes.White,
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Bottom
            };
            Shadow(t, 0.78, 9, 1.6);
            TextOptions.SetTextFormattingMode(t, TextFormattingMode.Display);
            g.Children.Add(t);
            var tagBlock = new TextBlock
            {
                Text = tag,
                FontFamily = LatinFont,
                FontSize = 9.6,
                FontWeight = FontWeights.Bold,
                Foreground = new SolidColorBrush(Color.FromArgb(0xF2, 0xFF, 0xFF, 0xFF)),
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Bottom,
                Margin = new Thickness(0, 0, 2, 4)
            };
            Shadow(tagBlock, 0.7, 5, 1);
            TextOptions.SetTextFormattingMode(tagBlock, TextFormattingMode.Display);
            g.Children.Add(tagBlock);
            return g;
        }

        /// <summary>透明液态玻璃卡片：完全透出晚霞壁纸与实时着色器折射，只保留极轻的对比垫层和玻璃描边，靠文字阴影保证可读。</summary>
        private static Grid GlassCard(Thickness padding, double radius, double bottomMargin, out Grid body)
        {
            var root = new Grid
            {
                Margin = new Thickness(0, 0, 0, bottomMargin),
                Background = Brushes.Transparent,
                Tag = "KCL_LABY_CARD"
            };
            var glass = new Rectangle
            {
                Fill = new SolidColorBrush(Color.FromArgb(0x10, 0x0C, 0x12, 0x22)),
                RadiusX = radius,
                RadiusY = radius,
                IsHitTestVisible = false,
                Tag = "KCL_GLASS_BG"
            };
            root.Children.Add(glass);
            // 只留约 12% 的轻微暗垫，帮助文字从明亮晚霞中分离，不破坏透明玻璃的透光感
            root.Children.Add(new Border
            {
                CornerRadius = new CornerRadius(radius),
                IsHitTestVisible = false,
                Background = new SolidColorBrush(Color.FromArgb(0x22, 0x08, 0x0F, 0x1E))
            });
            root.Children.Add(new Border
            {
                CornerRadius = new CornerRadius(radius),
                BorderThickness = new Thickness(1),
                IsHitTestVisible = false,
                BorderBrush = new LinearGradientBrush
                {
                    StartPoint = new Point(0, 0),
                    EndPoint = new Point(1, 1),
                    GradientStops =
                    {
                        new GradientStop(Color.FromArgb(0xA6, 0xFF, 0xFF, 0xFF), 0.0),
                        new GradientStop(Color.FromArgb(0x2E, 0xFF, 0xFF, 0xFF), 0.42),
                        new GradientStop(Color.FromArgb(0x70, 0xFF, 0xFF, 0xFF), 1.0)
                    }
                }
            });
            root.Children.Add(new Border
            {
                Height = 1,
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(radius, 0, radius, 0),
                IsHitTestVisible = false,
                Background = new LinearGradientBrush
                {
                    StartPoint = new Point(0, 0.5),
                    EndPoint = new Point(1, 0.5),
                    GradientStops =
                    {
                        new GradientStop(Color.FromArgb(0x00, 0xFF, 0xFF, 0xFF), 0.0),
                        new GradientStop(Color.FromArgb(0x99, 0xFF, 0xFF, 0xFF), 0.5),
                        new GradientStop(Color.FromArgb(0x00, 0xFF, 0xFF, 0xFF), 1.0)
                    }
                }
            });
            body = new Grid { Margin = padding };
            root.Children.Add(body);
            Boot.RegisterCustomCardGlass(glass, radius);
            root.Loaded += (s, e) =>
            {
                try { Boot.RegisterCustomCardGlass(glass, radius); Boot.DeferRefreshCard(root); }
                catch (Exception ex) { Boot.Log("laby card loaded: " + ex.Message); }
            };
            return root;
        }

        /// <summary>给玻璃上的文字加向下的深蓝柔影，在明亮晚霞上也保持醒目清晰。</summary>
        private static void Shadow(TextBlock tb, double opacity = 0.74, double blur = 7, double depth = 1.2)
        {
            if (tb == null) return;
            try
            {
                tb.Effect = new System.Windows.Media.Effects.DropShadowEffect
                {
                    Color = Color.FromRgb(0x07, 0x11, 0x29),
                    BlurRadius = blur,
                    ShadowDepth = depth,
                    Direction = 270,
                    Opacity = opacity,
                    RenderingBias = System.Windows.Media.Effects.RenderingBias.Performance
                };
            }
            catch { }
        }

        // ------------------------------------------------------------------ 左列：社区 / 公告 / 版本状态

        private static Grid BuildCommunityCard()
        {
            Grid body;
            var card = GlassCard(new Thickness(7, 7, 7, 8), 16, 12, out body);
            var stack = new StackPanel();
            body.Children.Add(stack);

            stack.Children.Add(BuildCommunityRow("QQ群", "KCL PRO 官方交流群", QqUrl, "正在打开 KCL PRO 官方 QQ 群……", Aqua, true));
            stack.Children.Add(new Border
            {
                Height = 1,
                Background = new SolidColorBrush(Color.FromArgb(0x40, 0xFF, 0xFF, 0xFF)),
                Margin = new Thickness(10, 3, 10, 3)
            });
            stack.Children.Add(BuildCommunityRow("作者QQ", "联系作者 KAZE17", AuthorQqUrl, "正在打开作者 QQ……", WarmGold, false));
            return card;
        }

        private static Border BuildCommunityRow(string title, string sub, string url, string hint, Color accent, bool groupIcon)
        {
            var row = new Border
            {
                CornerRadius = new CornerRadius(11),
                Background = Brushes.Transparent,
                Padding = new Thickness(7, 7, 7, 7),
                Cursor = System.Windows.Input.Cursors.Hand,
                Tag = "KCL_COMMUNITY_ROW"
            };
            row.MouseEnter += (s, e) => row.Background = new SolidColorBrush(Color.FromArgb(0x33, 0xFF, 0xFF, 0xFF));
            row.MouseLeave += (s, e) => row.Background = Brushes.Transparent;
            row.MouseLeftButtonUp += (s, e) => { e.Handled = true; OpenLink(url, hint); };

            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(35) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var iconHost = new Border
            {
                Width = 34,
                Height = 34,
                CornerRadius = new CornerRadius(10),
                VerticalAlignment = VerticalAlignment.Center,
                BorderThickness = new Thickness(1),
                BorderBrush = new SolidColorBrush(Color.FromArgb(0x66, 0xFF, 0xFF, 0xFF)),
                Background = new LinearGradientBrush
                {
                    StartPoint = new Point(0, 0),
                    EndPoint = new Point(1, 1),
                    GradientStops =
                    {
                        new GradientStop(Color.FromArgb(0xD9, MixWhite(accent, 0.12).R, MixWhite(accent, 0.12).G, MixWhite(accent, 0.12).B), 0.0),
                        new GradientStop(Color.FromArgb(0xCC, Darken(accent, 0.44).R, Darken(accent, 0.44).G, Darken(accent, 0.44).B), 1.0)
                    }
                },
                Child = new Path
                {
                    Data = Geometry.Parse(groupIcon ? GroupIconData : UserIconData),
                    Stroke = new SolidColorBrush(Color.FromArgb(0xF2, 0xFF, 0xFF, 0xFF)),
                    StrokeThickness = 1.55,
                    StrokeStartLineCap = PenLineCap.Round,
                    StrokeEndLineCap = PenLineCap.Round,
                    StrokeLineJoin = PenLineJoin.Round,
                    Width = 17,
                    Height = 17,
                    Stretch = Stretch.Uniform,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                }
            };
            g.Children.Add(iconHost);

            var texts = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            var titleBlock = new TextBlock
            {
                Text = title,
                FontFamily = UiFont,
                FontSize = 15.0,
                FontWeight = FontWeights.Bold,
                Foreground = new SolidColorBrush(MixWhite(accent, 0.55))
            };
            Shadow(titleBlock, 0.82, 7, 1.2);
            var subBlock = new TextBlock
            {
                Text = sub,
                FontFamily = UiFont,
                FontSize = 10.8,
                FontWeight = FontWeights.SemiBold,
                Foreground = new SolidColorBrush(Color.FromArgb(0xFF, 0xFF, 0xFF, 0xFF)),
                Margin = new Thickness(0, 2, 0, 0),
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            Shadow(subBlock, 0.8, 6, 1.1);
            texts.Children.Add(titleBlock);
            texts.Children.Add(subBlock);
            Grid.SetColumn(texts, 2);
            g.Children.Add(texts);

            var arrow = new Path
            {
                Data = Geometry.Parse("M 0,0 L 4.8,5.5 L 0,11"),
                Stroke = new SolidColorBrush(Color.FromArgb(0xEB, 0xFF, 0xFF, 0xFF)),
                StrokeThickness = 1.9,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
                StrokeLineJoin = PenLineJoin.Round,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(4, 0, 3, 0)
            };
            row.MouseEnter += (s, e) => arrow.Stroke = Brushes.White;
            row.MouseLeave += (s, e) => arrow.Stroke = new SolidColorBrush(Color.FromArgb(0xEB, 0xFF, 0xFF, 0xFF));
            Grid.SetColumn(arrow, 3);
            g.Children.Add(arrow);

            row.Child = g;
            return row;
        }

        private static Grid BuildAnnouncementCard()
        {
            Grid body;
            var card = GlassCard(new Thickness(14, 12, 14, 12), 16, 12, out body);
            var stack = new StackPanel();
            body.Children.Add(stack);

            var head = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            head.Children.Add(new Border
            {
                Width = 4,
                Height = 18,
                CornerRadius = new CornerRadius(2),
                Background = new SolidColorBrush(Gold),
                Margin = new Thickness(0, 0, 8, 0),
                VerticalAlignment = VerticalAlignment.Center
            });
            var annTitle = new TextBlock
            {
                Text = "公告",
                FontFamily = UiFont,
                FontSize = 17.0,
                FontWeight = FontWeights.Bold,
                Foreground = Brushes.White
            };
            Shadow(annTitle, 0.82, 7, 1.2);
            head.Children.Add(annTitle);
            stack.Children.Add(head);

            var msg = new TextBlock
            {
                Margin = new Thickness(0, 10, 0, 0),
                FontFamily = UiFont,
                FontSize = 14.0,
                FontWeight = FontWeights.Bold,
                Foreground = Brushes.White,
                TextWrapping = TextWrapping.Wrap,
                LineHeight = 22.5
            };
            msg.Inlines.Add(new Run("本软件为 "));
            msg.Inlines.Add(new Run("KAZE17") { Foreground = new SolidColorBrush(Gold) });
            msg.Inlines.Add(new Run(" 制作，"));
            msg.Inlines.Add(new LineBreak());
            msg.Inlines.Add(new Run("永久免费！") { Foreground = new SolidColorBrush(Gold), FontSize = 17.0, FontWeight = FontWeights.Bold });
            Shadow(msg, 0.85, 8, 1.3);
            stack.Children.Add(msg);
            return card;
        }

        private static Grid BuildVersionStatusCard()
        {
            Grid body;
            var card = GlassCard(new Thickness(12, 10, 12, 10), 16, 12, out body);
            var g = new Grid();
            body.Children.Add(g);
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(10) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            var icon = new Border
            {
                Width = 32,
                Height = 32,
                CornerRadius = new CornerRadius(16),
                Background = new SolidColorBrush(Color.FromArgb(0x38, 0xFF, 0xFF, 0xFF)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(0x80, 0xFF, 0xFF, 0xFF)),
                BorderThickness = new Thickness(1),
                VerticalAlignment = VerticalAlignment.Center,
                Child = new Path
                {
                    Data = Geometry.Parse("M 0,4.2 L 3.6,7.8 L 9.6,1.4"),
                    Stroke = new SolidColorBrush(Mint),
                    StrokeThickness = 1.9,
                    StrokeStartLineCap = PenLineCap.Round,
                    StrokeEndLineCap = PenLineCap.Round,
                    StrokeLineJoin = PenLineJoin.Round,
                    Width = 12,
                    Height = 10,
                    Stretch = Stretch.Uniform,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                }
            };
            g.Children.Add(icon);

            var texts = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            var verTitle = new TextBlock
            {
                Text = "KCL PRO 1.2.6",
                FontFamily = LatinFont,
                FontSize = 14.2,
                FontWeight = FontWeights.Bold,
                Foreground = Brushes.White
            };
            Shadow(verTitle, 0.82, 6, 1.1);
            texts.Children.Add(verTitle);
            var verSub = new TextBlock
            {
                Text = "已是最新版本 · 永久免费",
                FontFamily = UiFont,
                FontSize = 11.0,
                FontWeight = FontWeights.SemiBold,
                Foreground = new SolidColorBrush(Color.FromArgb(0xFF, 0xFF, 0xFF, 0xFF)),
                Margin = new Thickness(0, 2, 0, 0)
            };
            Shadow(verSub, 0.8, 6, 1.1);
            texts.Children.Add(verSub);
            Grid.SetColumn(texts, 2);
            g.Children.Add(texts);
            return card;
        }

        private static Grid BuildTipsCard()
        {
            Grid body;
            var card = GlassCard(new Thickness(14, 11, 14, 11), 16, 0, out body);
            var stack = new StackPanel();
            body.Children.Add(stack);
            var tipsHead = new TextBlock
            {
                Text = "小贴士  ·  TIPS",
                FontFamily = LatinFont,
                FontSize = 9.8,
                FontWeight = FontWeights.Bold,
                Foreground = new SolidColorBrush(Color.FromArgb(0xF5, 0xFF, 0xFF, 0xFF)),
                Margin = new Thickness(0, 0, 0, 6)
            };
            Shadow(tipsHead, 0.8, 6, 1.1);
            stack.Children.Add(tipsHead);
            var tip = new TextBlock
            {
                Text = "启动前自动补全缺失的前置 Mod，下载、安装、启动一步到位。",
                FontFamily = UiFont,
                FontSize = 12.6,
                FontWeight = FontWeights.SemiBold,
                Foreground = new SolidColorBrush(Color.FromArgb(0xFF, 0xFF, 0xFF, 0xFF)),
                TextWrapping = TextWrapping.Wrap,
                LineHeight = 20
            };
            Shadow(tip, 0.82, 7, 1.2);
            stack.Children.Add(tip);
            return card;
        }

        // ------------------------------------------------------------------ 右列：NEWS 渐变头条 + 更新日志

        private static Grid BuildFeaturedBanner()
        {
            Grid body;
            var root = GlassCard(new Thickness(16, 14, 16, 14), 18, 12, out body);
            root.Tag = "KCL_LABY_BANNER";
            var stack = new StackPanel();
            body.Children.Add(stack);

            var pillText = new TextBlock
            {
                Text = "NEWS  ·  V1.2.6",
                FontFamily = LatinFont,
                FontSize = 9.6,
                FontWeight = FontWeights.Bold,
                Foreground = Brushes.White
            };
            Shadow(pillText, 0.8, 5, 1);
            stack.Children.Add(new Border
            {
                CornerRadius = new CornerRadius(5),
                Background = new SolidColorBrush(Color.FromArgb(0x3A, 0xFF, 0xFF, 0xFF)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(0x78, 0xFF, 0xFF, 0xFF)),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(7, 2, 7, 3),
                HorizontalAlignment = HorizontalAlignment.Left,
                Child = pillText
            });

            var headline = new TextBlock
            {
                Text = "全新主页布局",
                FontFamily = UiFont,
                FontSize = 20.0,
                FontWeight = FontWeights.Bold,
                Foreground = Brushes.White,
                Margin = new Thickness(0, 8, 0, 0)
            };
            Shadow(headline, 0.85, 8, 1.4);
            TextOptions.SetTextFormattingMode(headline, TextFormattingMode.Display);
            stack.Children.Add(headline);

            var sub = new TextBlock
            {
                Text = "3D 皮肤 · 透明液态玻璃 · 更清爽",
                FontFamily = UiFont,
                FontSize = 11.2,
                FontWeight = FontWeights.SemiBold,
                Foreground = new SolidColorBrush(Color.FromArgb(0xFF, 0xFF, 0xFF, 0xFF)),
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 5, 0, 0)
            };
            Shadow(sub, 0.8, 6, 1.1);
            stack.Children.Add(sub);
            return root;
        }
        private static Grid BuildChangelogCard()
        {
            Grid body;
            var card = GlassCard(new Thickness(15, 13, 15, 13), 16, 0, out body);
            var stack = new StackPanel();
            body.Children.Add(stack);

            var head = new Grid();
            var titleStack = new StackPanel();
            var logTitle = new TextBlock
            {
                Text = "更新日志",
                FontFamily = UiFont,
                FontSize = 17.4,
                FontWeight = FontWeights.Bold,
                Foreground = Brushes.White
            };
            Shadow(logTitle, 0.84, 7, 1.2);
            titleStack.Children.Add(logTitle);
            var logSub = new TextBlock
            {
                Text = "本次更新摘要",
                FontFamily = UiFont,
                FontSize = 11.2,
                FontWeight = FontWeights.SemiBold,
                Foreground = new SolidColorBrush(Color.FromArgb(0xFF, 0xFF, 0xFF, 0xFF)),
                Margin = new Thickness(0, 3, 0, 0)
            };
            Shadow(logSub, 0.8, 6, 1.1);
            titleStack.Children.Add(logSub);
            head.Children.Add(titleStack);

            var versionBadgeText = new TextBlock
            {
                Text = "V1.2.6",
                FontFamily = LatinFont,
                FontSize = 10.4,
                FontWeight = FontWeights.Bold,
                Foreground = Brushes.White
            };
            Shadow(versionBadgeText, 0.75, 5, 1);
            head.Children.Add(new Border
            {
                CornerRadius = new CornerRadius(7),
                Background = new SolidColorBrush(Color.FromArgb(0x40, 0xFF, 0xFF, 0xFF)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(0x80, 0xFF, 0xFF, 0xFF)),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(8, 2, 8, 3),
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Top,
                Child = versionBadgeText
            });
            stack.Children.Add(head);

            stack.Children.Add(new Border
            {
                Height = 1,
                Background = new SolidColorBrush(Color.FromArgb(0x32, 0xFF, 0xFF, 0xFF)),
                Margin = new Thickness(0, 10, 0, 11)
            });

            stack.Children.Add(BuildLogList(new[]
            {
                new LogItem("3D 皮肤大玻璃框", "原版像素名字居上，换皮肤 / 修改信息 / 切换账号三个按钮收进框内。"),
                new LogItem("主页更清爽", "社区与动态精简为两栏卡片，去掉多余状态卡、提示与标签页。"),
                new LogItem("透明液态玻璃", "卡片高透实时折射，白字加粗加阴影，明亮壁纸也清晰。"),
                new LogItem("全新启动动画", "KCL 徽标光晕入场、品牌字标点亮与流光进度条。"),
                new LogItem("自动补全前置 Mod", "选择 Mod 版本时提示前置，可一键一并安装。")
            }, Aqua));
            return card;
        }
        private static Border BuildTab(string text, string count, out TextBlock label, out TextBlock countBlock)
        {
            label = new TextBlock
            {
                Text = text,
                FontFamily = UiFont,
                FontSize = 11.8,
                FontWeight = FontWeights.Bold,
                VerticalAlignment = VerticalAlignment.Center
            };
            countBlock = new TextBlock
            {
                Text = count,
                FontFamily = LatinFont,
                FontSize = 9.8,
                FontWeight = FontWeights.Bold,
                Margin = new Thickness(5, 1, 0, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            Shadow(label, 0.8, 5, 1);
            Shadow(countBlock, 0.8, 5, 1);
            var sp = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            sp.Children.Add(label);
            sp.Children.Add(countBlock);
            var tab = new Border
            {
                CornerRadius = new CornerRadius(6),
                Background = Brushes.Transparent,
                Cursor = System.Windows.Input.Cursors.Hand,
                Child = sp,
                Tag = false
            };
            tab.MouseEnter += (s, e) =>
            {
                if (!(tab.Tag is bool) || !(bool)tab.Tag)
                    tab.Background = new SolidColorBrush(Color.FromArgb(0x33, 0xFF, 0xFF, 0xFF));
            };
            tab.MouseLeave += (s, e) =>
            {
                if (!(tab.Tag is bool) || !(bool)tab.Tag)
                    tab.Background = Brushes.Transparent;
            };
            return tab;
        }

        private static Brush TabActiveBrush()
        {
            return new LinearGradientBrush
            {
                StartPoint = new Point(0, 0),
                EndPoint = new Point(1, 1),
                GradientStops =
                {
                    new GradientStop(Color.FromArgb(0xC4, 0x35, 0x89, 0xFF), 0.0),
                    new GradientStop(Color.FromArgb(0xBA, 0x2A, 0x62, 0xE0), 1.0)
                }
            };
        }

        private static void SetTabStyle(TextBlock label, TextBlock count, bool active)
        {
            if (label != null) label.Foreground = new SolidColorBrush(active ? Colors.White : Color.FromArgb(0xF2, 0xFF, 0xFF, 0xFF));
            if (count != null) count.Foreground = new SolidColorBrush(active ? Color.FromArgb(0xF2, 0xFF, 0xFF, 0xFF) : Color.FromArgb(0xE6, 0xFF, 0xFF, 0xFF));
        }

        private static StackPanel BuildLogList(LogItem[] items, Color accent)
        {
            var sp = new StackPanel();
            for (int i = 0; i < items.Length; i++)
            {
                var it = items[i];
                var row = new Grid { Margin = new Thickness(0, 0, 0, 10) };
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(17) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                row.Children.Add(new Border
                {
                    Width = 6,
                    Height = 6,
                    CornerRadius = new CornerRadius(3),
                    Background = new SolidColorBrush(accent),
                    HorizontalAlignment = HorizontalAlignment.Left,
                    VerticalAlignment = VerticalAlignment.Top,
                    Margin = new Thickness(1, 7, 0, 0)
                });
                var tb = new TextBlock
                {
                    FontFamily = UiFont,
                    FontSize = 12.6,
                    FontWeight = FontWeights.Medium,
                    TextWrapping = TextWrapping.Wrap,
                    LineHeight = 20.2,
                    Foreground = new SolidColorBrush(Color.FromArgb(0xFF, 0xFF, 0xFF, 0xFF))
                };
                tb.Inlines.Add(new Run(it.Lead + "  ")
                {
                    FontWeight = FontWeights.Bold,
                    Foreground = Brushes.White
                });
                tb.Inlines.Add(new Run(it.Desc)
                {
                    Foreground = new SolidColorBrush(Color.FromArgb(0xFF, 0xFF, 0xFF, 0xFF))
                });
                Shadow(tb, 0.85, 7, 1.2);
                Grid.SetColumn(tb, 1);
                row.Children.Add(tb);
                sp.Children.Add(row);
            }
            return sp;
        }

        private static Color MixWhite(Color c, double t)
        {
            return Color.FromRgb(
                (byte)Math.Min(255, c.R + (255 - c.R) * t),
                (byte)Math.Min(255, c.G + (255 - c.G) * t),
                (byte)Math.Min(255, c.B + (255 - c.B) * t));
        }

        private static Color Darken(Color c, double t)
        {
            return Color.FromRgb(
                (byte)Math.Max(0, c.R * (1 - t)),
                (byte)Math.Max(0, c.G * (1 - t)),
                (byte)Math.Max(0, c.B * (1 - t)));
        }

        private const string UserIconData = "M 12 4.8 A 3.7 3.7 0 1 1 12 12.2 A 3.7 3.7 0 1 1 12 4.8 Z M 5 20 C 5 16.2 7.9 14.3 12 14.3 C 16.1 14.3 19 16.2 19 20";
        private const string GroupIconData = "M 9 5 A 3.1 3.1 0 1 1 9 11.2 A 3.1 3.1 0 1 1 9 5 Z M 3.2 19.2 C 3.2 15.8 5.7 14 9 14 C 12.3 14 14.8 15.8 14.8 19.2 M 14.8 6.1 A 2.5 2.5 0 1 1 14.8 11.1 M 16.1 14.3 C 18.3 14.8 20.2 16.4 20.2 19.2";

        private static Grid NewCard(out StackPanel content)
        {
            var root = new Grid { Margin = new Thickness(0, 0, 0, 15) };
            var glass = new Rectangle
            {
                Fill = new SolidColorBrush(Color.FromArgb(0x30, 0x0C, 0x12, 0x22)),
                RadiusX = 18,
                RadiusY = 18,
                IsHitTestVisible = false,
                Tag = "KCL_GLASS_BG"
            };
            root.Children.Add(glass);
            // 深色半透明 scrim：压暗玻璃底色，保证白色文字在明亮晚霞壁纸上依然清晰
            root.Children.Add(new Border
            {
                CornerRadius = new CornerRadius(18),
                Background = new SolidColorBrush(Color.FromArgb(0x70, 0x08, 0x0F, 0x1E)),
                IsHitTestVisible = false
            });
            var sp = new StackPanel { Margin = new Thickness(22, 18, 22, 18) };
            root.Children.Add(sp);
            content = sp;
            Boot.RegisterCustomCardGlass(glass);
            root.Loaded += (s, e) =>
            {
                try
                {
                    Boot.RegisterCustomCardGlass(glass);
                    Boot.DeferRefreshCard(root);
                }
                catch (Exception ex) { Boot.Log("home card loaded: " + ex.Message); }
            };
            return root;
        }

        private static StackPanel TitleRow(string title, string sub, Color accent)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            row.Children.Add(new Border
            {
                Width = 4,
                Height = 17,
                CornerRadius = new CornerRadius(2),
                Background = new SolidColorBrush(accent),
                Margin = new Thickness(0, 0, 9, 0),
                VerticalAlignment = VerticalAlignment.Center
            });
            row.Children.Add(new TextBlock
            {
                Text = title,
                FontSize = 17,
                FontWeight = FontWeights.SemiBold,
                Foreground = Brushes.White,
                FontFamily = UiFont,
                VerticalAlignment = VerticalAlignment.Center
            });
            if (!string.IsNullOrEmpty(sub))
            {
                row.Children.Add(new TextBlock
                {
                    Text = "  ·  " + sub,
                    FontSize = 11.5,
                    Foreground = new SolidColorBrush(Color.FromArgb(0xC0, 0xFF, 0xFF, 0xFF)),
                    FontFamily = UiFont,
                    VerticalAlignment = VerticalAlignment.Bottom,
                    Margin = new Thickness(0, 0, 0, 2)
                });
            }
            return row;
        }

        private static Border Badge(string text, Color accent)
        {
            var label = new TextBlock
            {
                Text = text,
                FontSize = 11.2,
                FontWeight = FontWeights.Bold,
                Foreground = new SolidColorBrush(MixWhite(accent, 0.42)),
                FontFamily = UiFont
            };
            Shadow(label, 0.85, 5, 1);
            return new Border
            {
                CornerRadius = new CornerRadius(8),
                Background = new SolidColorBrush(Color.FromArgb(0xB8, 0x22, 0x16, 0x08)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(0xE6, accent.R, accent.G, accent.B)),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(8, 2, 8, 3),
                Margin = new Thickness(10, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center,
                Child = label
            };
        }

        private static Grid BuildLogCard(string version, string sub, Color accent, LogItem[] items)
        {
            StackPanel c;
            Grid card = NewCard(out c);
            c.Children.Add(TitleRow("更新日志", sub, accent));
            c.Children.Add(new Border
            {
                HorizontalAlignment = HorizontalAlignment.Left,
                Margin = new Thickness(0, 12, 0, 11),
                CornerRadius = new CornerRadius(9),
                Padding = new Thickness(9, 2, 9, 3),
                Background = new SolidColorBrush(Color.FromArgb(0x33, accent.R, accent.G, accent.B)),
                Child = new TextBlock
                {
                    Text = version,
                    FontSize = 11.5,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = new SolidColorBrush(accent),
                    FontFamily = UiFont
                }
            });
            foreach (LogItem it in items) c.Children.Add(LogEntry(it, accent));
            return card;
        }

        private static Grid LogEntry(LogItem item, Color accent)
        {
            var g = new Grid { Margin = new Thickness(0, 0, 0, 9) };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(14) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            var dot = new Ellipse
            {
                Width = 5.5,
                Height = 5.5,
                Fill = new SolidColorBrush(accent),
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(1, 7, 0, 0)
            };
            Grid.SetColumn(dot, 0);
            g.Children.Add(dot);

            var tb = new TextBlock
            {
                FontFamily = UiFont,
                FontSize = 13,
                Foreground = new SolidColorBrush(Color.FromArgb(0xF2, 0xFF, 0xFF, 0xFF)),
                TextWrapping = TextWrapping.Wrap,
                LineHeight = 21
            };
            tb.Inlines.Add(new Run(item.Lead + "：") { FontWeight = FontWeights.SemiBold, Foreground = Brushes.White });
            tb.Inlines.Add(new Run(item.Desc));
            Grid.SetColumn(tb, 1);
            g.Children.Add(tb);
            return g;
        }

        private static Border BuildLinkButton(string text, string tooltip, string url, int variant, string hint)
        {
            var label = new TextBlock
            {
                Text = text,
                FontSize = 13.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = Brushes.White,
                FontFamily = UiFont,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            Color tint = variant == 1 ? Color.FromRgb(0x35, 0xA6, 0xC9) : Color.FromRgb(0x3D, 0x8B, 0xFF);
            var normal = new SolidColorBrush(Color.FromArgb(0x66, tint.R, tint.G, tint.B));
            var pressed = new SolidColorBrush(Color.FromArgb(0x99, tint.R, tint.G, tint.B));
            var b = new Border
            {
                Height = 36,
                MinWidth = 92,
                Padding = new Thickness(18, 0, 18, 0),
                CornerRadius = new CornerRadius(18),
                Background = normal,
                BorderBrush = new SolidColorBrush(Color.FromArgb(0xCC, 0xFF, 0xFF, 0xFF)),
                BorderThickness = new Thickness(1),
                Cursor = Cursors.Hand,
                Child = label,
                VerticalAlignment = VerticalAlignment.Center,
                ToolTip = tooltip
            };
            b.MouseEnter += (s, e) => b.Opacity = 0.86;
            b.MouseLeave += (s, e) => { b.Opacity = 1.0; b.Background = normal; };
            b.PreviewMouseLeftButtonDown += (s, e) => { e.Handled = true; b.Background = pressed; };
            b.PreviewMouseLeftButtonUp += (s, e) =>
            {
                e.Handled = true;
                b.Background = normal;
                OpenLink(url, hint);
            };
            return b;
        }

        internal static void OpenLink(string url, string hint)
        {
            try
            {
                Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
                if (!string.IsNullOrEmpty(hint)) PCL.ModMain.Hint(hint, PCL.ModMain.HintType.Blue, true);
            }
            catch (Exception ex)
            {
                Boot.Log("home open link: " + ex.Message);
                try
                {
                    Process.Start(new ProcessStartInfo("cmd.exe", "/c start \"\" \"" + url + "\"")
                    {
                        UseShellExecute = false,
                        CreateNoWindow = true
                    });
                }
                catch { }
            }
        }

        // ------------------------------------------------------------------ 反射工具

        private static object GetMember(object obj, string name)
        {
            if (obj == null) return null;
            try
            {
                Type t = obj.GetType();
                PropertyInfo p = t.GetProperty(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                if (p != null) return p.GetValue(obj, null);
                FieldInfo f = t.GetField(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                if (f != null) return f.GetValue(obj);
            }
            catch { }
            return null;
        }
    }
}
