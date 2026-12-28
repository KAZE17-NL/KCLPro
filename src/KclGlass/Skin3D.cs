using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Media.Media3D;
using System.Windows.Shapes;
using System.Windows.Threading;
using Path = System.IO.Path;

namespace KclGlass
{
    /// <summary>
    /// 主界面 3D 玩家皮肤：
    /// 从 PCL 左侧启动页的 MySkin 控件检测当前账号皮肤与玩家名，用 WPF Viewport3D 渲染完整的双层皮肤人形，
    /// 名字悬浮在头顶，支持鼠标拖动 360° 旋转与待机轻微摆动。只替换左侧 2D 头像区域，不改动原生启动按钮。
    /// </summary>
    internal static class Skin3D
    {
        private const double ViewerWidth = 282;
        private const double NameOuterPad = 14;
        private const double NameLineGap = 8;

        private static FrameworkElement _page;
        private static Grid _viewer;
        private static Grid _viewportHost;
        private static PerspectiveCamera _camera;
        private static Viewport3D _viewport;
        private static Model3DGroup _modelGroup;
        private static Model3DGroup _headGroup;
        private static AxisAngleRotation3D _yawRotation;
        private static AxisAngleRotation3D _headYawRotation;
        private static AxisAngleRotation3D _headPitchRotation;
        private static TranslateTransform3D _bobTranslate;
        private static double _headYaw;
        private static double _headPitch;
        private static DateTime _lastCapeFetchUtc = DateTime.MinValue;
        private static string _lastCapeAlias = "";
        private static Rectangle _backGlass;
        private static Ellipse _glow;
        private static McPixelText _nameText;
        private static Rectangle _lineLeft;
        private static Rectangle _lineRight;
        private static Rectangle _bottomLine;
        private static Grid _buttonsHost;
        private static Border _nativeButtons;
        private static string _playerName = "";
        private static double _topLineY = 46;
        private static double _lastMarginTop = double.NaN;
        private static double _lastViewerH = -1;

        private static DispatcherTimer _syncTimer;
        private static DispatcherTimer _animTimer;
        private static DateTime _animStart = DateTime.UtcNow;
        private static DateTime _lastDragUtc = DateTime.MinValue;
        private static bool _dragging;
        private static Point _dragStart;
        private static double _dragYaw;
        private static double _yawBase;
        private static double _yawCurrent = -34;
        private static double _currentOffsetY;

        private static string _builtKey;
        private static string _builtName;
        private static string _lastLoggedAddress;

        // 3D 圆框上方的“继续游玩”快捷入口（上次进入的存档）
        private const double QuickEntryH = QuickCard.Height;
        private static Border _quickEntry;
        private static TextBlock _quickName;
        private static TextBlock _quickMeta;
        private static WorldInfo _quickWorld;
        private static string _quickKey;
        private static DateTime _quickNextCheck = DateTime.MinValue;

        // ------------------------------------------------------------------ 钩子与同步

        public static void Hook(FrameworkElement page)
        {
            try
            {
                _page = page;
                EnsureSyncTimer();
                Sync();
                page.Dispatcher.BeginInvoke(new Action(Sync), DispatcherPriority.Loaded);
                page.Dispatcher.BeginInvoke(new Action(Sync), DispatcherPriority.ApplicationIdle);
                Boot.Log("skin3d: hook page loaded");
            }
            catch (Exception ex) { Boot.Log("skin3d hook: " + ex.Message); }
        }

        private static void EnsureSyncTimer()
        {
            if (_syncTimer != null) return;
            _syncTimer = new DispatcherTimer(DispatcherPriority.Background)
            {
                Interval = TimeSpan.FromMilliseconds(180)
            };
            _syncTimer.Tick += (s, e) =>
            {
                try { Sync(); } catch (Exception ex) { Boot.Log("skin3d sync: " + ex.Message); }
            };
            _syncTimer.Start();
        }

        private static void Sync()
        {
            if (_page == null || !_page.IsLoaded) return;
            var panLogin = GetMember(_page, "PanLogin") as Grid;
            if (panLogin == null) return;

            // 仅在“正版账号皮肤页”激活时显示 3D 覆盖层；切换账号/退出登录后 PCL 会切到登录页，
            // 此时必须隐藏覆盖层，把原生登录界面完整让出来，避免空框和 Player 挡住登录页。
            var activeSkinPage = FindElementByTypeName(panLogin, "PCL.PageLoginMsSkin");
            if (activeSkinPage == null || !activeSkinPage.IsVisible)
            {
                if (_viewer != null && _viewer.Visibility != Visibility.Collapsed)
                {
                    _viewer.Visibility = Visibility.Collapsed;
                    Boot.Log("skin3d: skin page inactive, overlay hidden");
                }
                if (_quickEntry != null && _quickEntry.Visibility != Visibility.Collapsed)
                    _quickEntry.Visibility = Visibility.Collapsed;
                return;
            }

            EnsureViewer();
            // 挂到 PanInput（整块左侧面板）上并纵向跨满所有 Row，避免大玻璃框被 PanLogin 的布局槽裁掉底部
            var host = VisualTreeHelper.GetParent(panLogin) as Panel;
            if (host == null) return;
            if (!ReferenceEquals(_viewer.Parent, host))
            {
                try { if (_viewer.Parent is Panel oldPanel) oldPanel.Children.Remove(_viewer); } catch { }
                host.Children.Add(_viewer);
            }
            var hostGrid = host as Grid;
            if (hostGrid != null)
            {
                Grid.SetRow(_viewer, 0);
                Grid.SetRowSpan(_viewer, Math.Max(1, hostGrid.RowDefinitions.Count));
                Grid.SetColumn(_viewer, 0);
                Grid.SetColumnSpan(_viewer, Math.Max(1, hostGrid.ColumnDefinitions.Count));
            }
            Panel.SetZIndex(_viewer, 5);
            _viewer.Visibility = Visibility.Visible;
            UpdateViewerGeometry(panLogin, host);
            try { SetupQuickEntry(host); } catch (Exception ex) { Boot.Log("skin3d quick entry: " + ex.Message); }

            // 查找原生 2D 头像与显示用名字，隐藏它们，改由 3D 人形 + 顶部名字接管
            FrameworkElement nativeSkin = null;
            TextBlock nativeName = null;
            ComboBox nativeCombo = null;
            FindNativeParts(panLogin, ref nativeSkin, ref nativeName, ref nativeCombo);

            // 把账号区原本的三个图标按钮（换皮肤 / 修改信息 / 切换账号）迁进大玻璃框底部横线下方
            try
            {
                var nativeButtons = FindNamed(panLogin, "PanButtons") as Border;
                if (nativeButtons != null)
                {
                    if (!ReferenceEquals(nativeButtons, _nativeButtons))
                    {
                        // 先从原账号区容器中脱离，再迁入玻璃框底部的按钮容器
                        try
                        {
                            if (nativeButtons.Parent is Panel oldPanel) oldPanel.Children.Remove(nativeButtons);
                            else if (nativeButtons.Parent is Decorator oldDec) oldDec.Child = null;
                        }
                        catch { }
                        _buttonsHost.Children.Clear();
                        _nativeButtons = nativeButtons;
                        _buttonsHost.Children.Add(nativeButtons);
                        Boot.Log("skin3d: native account buttons moved into glass frame");
                    }
                    nativeButtons.HorizontalAlignment = HorizontalAlignment.Center;
                    nativeButtons.VerticalAlignment = VerticalAlignment.Center;
                    nativeButtons.Visibility = Visibility.Visible;
                    nativeButtons.Opacity = 1;
                }
                else if (_nativeButtons != null)
                {
                    _nativeButtons.Opacity = 1;
                    _nativeButtons.Visibility = nativeSkin != null ? Visibility.Visible : Visibility.Collapsed;
                }
                var panData = FindNamed(panLogin, "PanData") as Panel;
                if (panData != null) panData.Background = Brushes.Transparent;
            }
            catch (Exception ex) { Boot.Log("skin3d buttons: " + ex.Message); }

            string playerName = null;
            if (nativeName != null && !string.IsNullOrWhiteSpace(nativeName.Text)) playerName = nativeName.Text.Trim();
            if (string.IsNullOrWhiteSpace(playerName) && nativeCombo != null && !string.IsNullOrWhiteSpace(nativeCombo.Text)) playerName = nativeCombo.Text.Trim();
            if (string.IsNullOrWhiteSpace(playerName))
            {
                try
                {
                    string n = PCL.Settings.Get<string>("CacheMsV2Name");
                    if (!string.IsNullOrWhiteSpace(n)) playerName = n.Trim();
                }
                catch { }
            }
            if (string.IsNullOrWhiteSpace(playerName))
            {
                try
                {
                    string n = PCL.Settings.Get<string>("LoginLegacyName");
                    if (!string.IsNullOrWhiteSpace(n))
                    {
                        int cut = n.IndexOf('\u00a8');
                        playerName = (cut > 0 ? n.Substring(0, cut) : n).Trim();
                    }
                }
                catch { }
            }
            if (string.IsNullOrWhiteSpace(playerName)) playerName = "Player";

            if (nativeSkin != null && nativeSkin.Visibility != Visibility.Collapsed)
            {
                nativeSkin.Visibility = Visibility.Collapsed;
                Boot.Log("skin3d: native 2D skin hidden");
            }
            if (nativeName != null && nativeName.Visibility != Visibility.Collapsed)
            {
                nativeName.Visibility = Visibility.Collapsed;
                Boot.Log("skin3d: native name hidden");
            }
            SetPlayerName(playerName);

            string address = null;
            if (nativeSkin != null)
            {
                try
                {
                    var p = nativeSkin.GetType().GetProperty("Address", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                    if (p != null) address = p.GetValue(nativeSkin, null) as string;
                }
                catch { }
                if (string.IsNullOrWhiteSpace(address))
                {
                    try
                    {
                        object loader = GetMember(nativeSkin, "Loader");
                        if (loader != null) address = GetMember(loader, "Output") as string;
                    }
                    catch { }
                }
            }

            if (!string.Equals(_lastLoggedAddress, address, StringComparison.Ordinal))
            {
                _lastLoggedAddress = address;
                Boot.Log("skin3d: detected address=" + (address ?? "(null)") + " name=" + playerName);
            }

            if (string.IsNullOrWhiteSpace(address) && nativeSkin == null) return;

            string filePath = ResolveSkinFile(address, playerName);
            if (string.IsNullOrEmpty(filePath)) return;

            DateTime stamp = DateTime.MinValue;
            try { stamp = File.GetLastWriteTimeUtc(filePath); } catch { }
            string capePath = ResolveCapePath(playerName);
            DateTime capeStamp = DateTime.MinValue;
            try { if (!string.IsNullOrEmpty(capePath)) capeStamp = File.GetLastWriteTimeUtc(capePath); } catch { }
            string key = filePath + "|" + stamp.Ticks + "|" + playerName + "|" + (capePath ?? "") + "|" + capeStamp.Ticks;
            if (key != _builtKey)
            {
                BitmapSource bmp = LoadBitmap(filePath);
                if (bmp == null) return;
                BuildModel(bmp, capePath);
                _builtKey = key;
                _builtName = playerName;
                Boot.Log("skin3d: model built file=" + filePath + " name=" + playerName + " tex=" + bmp.PixelWidth + "x" + bmp.PixelHeight + " cape=" + (capePath ?? "(none)"));
            }
            else if (_builtName != playerName)
            {
                _builtName = playerName;
            }
        }

        // ------------------------------------------------------------------ 原生控件探测

        private static FrameworkElement FindElementByTypeName(DependencyObject root, string typeName)
        {
            if (root == null) return null;
            if (ReferenceEquals(root, _viewer)) return null;
            var fe = root as FrameworkElement;
            if (fe != null && fe.GetType().FullName == typeName) return fe;
            int n = 0;
            try { n = VisualTreeHelper.GetChildrenCount(root); } catch { }
            for (int i = 0; i < n; i++)
            {
                DependencyObject ch = null;
                try { ch = VisualTreeHelper.GetChild(root, i); } catch { }
                var r = FindElementByTypeName(ch, typeName);
                if (r != null) return r;
            }
            if (n == 0)
            {
                try
                {
                    foreach (object lch in LogicalTreeHelper.GetChildren(root))
                    {
                        var dep = lch as DependencyObject;
                        if (dep != null)
                        {
                            var r = FindElementByTypeName(dep, typeName);
                            if (r != null) return r;
                        }
                    }
                }
                catch { }
            }
            return null;
        }

        private static void FindNativeParts(DependencyObject root, ref FrameworkElement skin, ref TextBlock textName, ref ComboBox comboName)
        {
            if (root == null) return;
            if (ReferenceEquals(root, _viewer)) return;
            var fe = root as FrameworkElement;
            if (fe != null)
            {
                string tn = fe.GetType().FullName;
                if (tn == "PCL.MySkin" && skin == null) skin = fe;
                if (fe is TextBlock tb && fe.Name == "TextName" && textName == null) textName = tb;
                if (fe is ComboBox cb && (fe.Name == "ComboName" || cb.IsEditable) && comboName == null) comboName = cb;
            }
            int n = 0;
            try { n = VisualTreeHelper.GetChildrenCount(root); } catch { }
            for (int i = 0; i < n; i++)
            {
                DependencyObject ch = null;
                try { ch = VisualTreeHelper.GetChild(root, i); } catch { }
                FindNativeParts(ch, ref skin, ref textName, ref comboName);
            }
            if (n == 0)
            {
                try
                {
                    foreach (object lch in LogicalTreeHelper.GetChildren(root))
                    {
                        var dep = lch as DependencyObject;
                        if (dep != null) FindNativeParts(dep, ref skin, ref textName, ref comboName);
                    }
                }
                catch { }
            }
        }

        private static object GetMember(object obj, string name)
        {
            if (obj == null) return null;
            try
            {
                Type t = obj.GetType();
                var p = t.GetProperty(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                if (p != null && p.GetIndexParameters().Length == 0) return p.GetValue(obj, null);
                var f = t.GetField(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                if (f != null) return f.GetValue(obj);
            }
            catch { }
            return null;
        }

        // ------------------------------------------------------------------ 视觉树：3D 展示区

private static void EnsureViewer()
        {
            if (_viewer != null) return;

            _viewer = new Grid
            {
                Width = ViewerWidth,
                Height = 480,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(0, 90, 0, 0),
                Background = Brushes.Transparent,
                ClipToBounds = false,
                Tag = "KCL_SKIN3D",
                Opacity = 0
            };

            // 大号透明液态玻璃背板：向上托住名字与 3D 人形，向下把三个原生按钮包进同一个框里
            _backGlass = new Rectangle
            {
                HorizontalAlignment = HorizontalAlignment.Stretch,
                VerticalAlignment = VerticalAlignment.Stretch,
                RadiusX = 26,
                RadiusY = 26,
                Fill = new SolidColorBrush(Color.FromArgb(0x10, 0x0C, 0x12, 0x22)),
                IsHitTestVisible = false,
                Tag = "KCL_GLASS_BG"
            };
            _viewer.Children.Add(_backGlass);
            // No extra dark veil: the GPU shader already provides the tint;
            // stacking another dark border made this panel look like a grey slab.
            _viewer.Children.Add(new Border
            {
                CornerRadius = new CornerRadius(26),
                HorizontalAlignment = HorizontalAlignment.Stretch,
                VerticalAlignment = VerticalAlignment.Stretch,
                IsHitTestVisible = false,
                BorderThickness = new Thickness(1),
                BorderBrush = new LinearGradientBrush
                {
                    StartPoint = new Point(0, 0),
                    EndPoint = new Point(1, 1),
                    GradientStops =
                    {
                        new GradientStop(Color.FromArgb(0x9E, 0xFF, 0xFF, 0xFF), 0.0),
                        new GradientStop(Color.FromArgb(0x26, 0xFF, 0xFF, 0xFF), 0.45),
                        new GradientStop(Color.FromArgb(0x66, 0xFF, 0xFF, 0xFF), 1.0)
                    }
                }
            });
            _viewer.Loaded += (s, e) =>
            {
                try { Boot.RegisterCustomCardGlass(_backGlass, 26); Boot.DeferRefreshCard(_viewer); }
                catch (Exception ex) { Boot.Log("skin3d panel glass: " + ex.Message); }
            };
            try { Boot.RegisterCustomCardGlass(_backGlass, 26); } catch { }

            var canvas = new Canvas
            {
                HorizontalAlignment = HorizontalAlignment.Stretch,
                VerticalAlignment = VerticalAlignment.Stretch
            };

            // 背后柔光：让 3D 皮肤从晚霞壁纸上“浮”出来
            _glow = new Ellipse
            {
                IsHitTestVisible = false,
                Fill = MakeRadial(new Color[] { Color.FromArgb(0x3D, 0xDF, 0xF1, 0xFF), Color.FromArgb(0x18, 0x9B, 0xD4, 0xFF), Color.FromArgb(0x00, 0x9B, 0xD4, 0xFF) })
            };
            canvas.Children.Add(_glow);

            _camera = new PerspectiveCamera
            {
                FieldOfView = 28,
                Position = new Point3D(0, 16, 68),
                LookDirection = new Vector3D(0, 0.6, -68),
                UpDirection = new Vector3D(0, 1, 0),
                NearPlaneDistance = 1,
                FarPlaneDistance = 600
            };
            _viewport = new Viewport3D
            {
                ClipToBounds = false,
                IsHitTestVisible = false,
                Camera = _camera
            };

            _viewportHost = new Grid
            {
                Width = ViewerWidth,
                Height = 292,
                Background = Brushes.Transparent,
                Cursor = Cursors.SizeWE,
                ToolTip = "按住拖动可 360° 旋转 3D 皮肤"
            };
            _viewportHost.MouseLeftButtonDown += OnDragStart;
            _viewportHost.MouseMove += OnDragMove;
            _viewportHost.MouseLeftButtonUp += OnDragEnd;
            _viewportHost.LostMouseCapture += (s, e) => { _dragging = false; _lastDragUtc = DateTime.UtcNow; };
            // 脚下投影
            _viewportHost.Children.Add(new Ellipse
            {
                Width = 112,
                Height = 20,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Bottom,
                Margin = new Thickness(0, 0, 0, 8),
                IsHitTestVisible = false,
                Fill = MakeRadial(new Color[] { Color.FromArgb(0x66, 0x05, 0x0B, 0x1C), Color.FromArgb(0x26, 0x05, 0x0B, 0x1C), Color.FromArgb(0x00, 0x05, 0x0B, 0x1C) })
            });
            _viewportHost.Children.Add(_viewport);
            canvas.Children.Add(_viewportHost);

            // 顶部横线：中间给名字让位，两侧延伸到卡片内边，名字直接落在横线上（无名字框）
            _lineLeft = MakeSideLine(true);
            _lineRight = MakeSideLine(false);
            canvas.Children.Add(_lineLeft);
            canvas.Children.Add(_lineRight);

            _nameText = new McPixelText
            {
                Text = "Player",
                Scale = 3,
                Fill = Brushes.White,
                Shadow = new SolidColorBrush(Color.FromArgb(0xD8, 0x08, 0x11, 0x24)),
                Tag = "KCL_SKIN3D_NAME"
            };
            canvas.Children.Add(_nameText);

            // 底部横线：位于“启动游戏”按钮上方，把 3D 展示区与三个账号按钮区分开
            _bottomLine = MakeDividerLine();
            canvas.Children.Add(_bottomLine);

            // 原本账号区三个按钮（皮肤与披风 / 修改信息 / 切换账号）的容器，位于底部横线下方
            _buttonsHost = new Grid
            {
                Width = ViewerWidth,
                Height = 34,
                Background = Brushes.Transparent
            };
            canvas.Children.Add(_buttonsHost);

            _viewer.Children.Add(canvas);

            // 入场淡入
            try
            {
                var fade = new System.Windows.Media.Animation.DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(360))
                {
                    EasingFunction = new System.Windows.Media.Animation.CubicEase { EasingMode = System.Windows.Media.Animation.EasingMode.EaseOut }
                };
                _viewer.BeginAnimation(UIElement.OpacityProperty, fade);
            }
            catch { _viewer.Opacity = 1; }

            EnsureAnimTimer();
        }

        private static Rectangle MakeSideLine(bool leftSide)
        {
            var b = new LinearGradientBrush
            {
                StartPoint = new Point(leftSide ? 0 : 1, 0.5),
                EndPoint = new Point(leftSide ? 1 : 0, 0.5),
                GradientStops =
                {
                    new GradientStop(Color.FromArgb(0x00, 0xFF, 0xFF, 0xFF), 0.0),
                    new GradientStop(Color.FromArgb(0x38, 0xFF, 0xFF, 0xFF), 0.55),
                    new GradientStop(Color.FromArgb(0xB8, 0xFF, 0xFF, 0xFF), 1.0)
                }
            };
            b.Freeze();
            return new Rectangle
            {
                Height = 1.25,
                Fill = b,
                SnapsToDevicePixels = true,
                IsHitTestVisible = false
            };
        }

        private static Rectangle MakeDividerLine()
        {
            var b = new LinearGradientBrush
            {
                StartPoint = new Point(0, 0.5),
                EndPoint = new Point(1, 0.5),
                GradientStops =
                {
                    new GradientStop(Color.FromArgb(0x00, 0xFF, 0xFF, 0xFF), 0.0),
                    new GradientStop(Color.FromArgb(0xA6, 0xFF, 0xFF, 0xFF), 0.5),
                    new GradientStop(Color.FromArgb(0x00, 0xFF, 0xFF, 0xFF), 1.0)
                }
            };
            b.Freeze();
            return new Rectangle
            {
                Height = 1.25,
                Fill = b,
                SnapsToDevicePixels = true,
                IsHitTestVisible = false
            };
        }

        // ------------------------------------------------------------------ 大玻璃框 / 名字横线 / 按钮层叠

        private static void UpdateViewerGeometry(Grid panLogin, Panel host)
        {
            if (_page == null || _viewer == null || panLogin == null || host == null) return;
            if (panLogin.ActualWidth < 50 || panLogin.ActualHeight < 50) return;
            double panTop, hostTop;
            if (!TopIn(panLogin, _page, out panTop)) return;
            if (!TopIn(host as FrameworkElement, _page, out hostTop)) hostTop = panTop;

            var btnLaunch = FindNamed(_page, "BtnLaunch");
            double launchTop = 0;
            bool hasLaunch = TopIn(btnLaunch, _page, out launchTop);

            // 大玻璃框只包住账号展示区 + 三个账号按钮，底边停在“启动游戏”按钮上方
            double viewerTopPage, viewerBottomPage;
            if (hasLaunch)
            {
                viewerTopPage = launchTop - 400.0;
                viewerBottomPage = launchTop - 16.0;
            }
            else
            {
                viewerTopPage = panTop + 40.0;
                viewerBottomPage = panTop + panLogin.ActualHeight + 10.0;
            }
            viewerTopPage = Math.Max(viewerTopPage, panTop - 8.0);
            double boxH = Math.Max(320.0, viewerBottomPage - viewerTopPage);
            double marginTop = viewerTopPage - hostTop;

            bool changed = Math.Abs(_viewer.Width - ViewerWidth) > 0.5
                || Math.Abs(_viewer.Height - boxH) > 0.5
                || double.IsNaN(_lastMarginTop) || Math.Abs(_lastMarginTop - marginTop) > 0.5;
            if (!changed) return;

            _viewer.Width = ViewerWidth;
            _viewer.Height = boxH;
            _viewer.VerticalAlignment = VerticalAlignment.Top;
            _viewer.Margin = new Thickness(0, marginTop, 0, 0);
            _lastMarginTop = marginTop;
            _lastViewerH = boxH;

            // 内部布局：顶部横线 + 3D 展示区 + 底部横线 + 三个账号按钮
            double topLineY = 46.0;
            double bottomLineY = Math.Max(topLineY + 180.0, boxH - 66.0);
            double viewportTop = topLineY + 24.0;
            double viewportBottom = bottomLineY - 10.0;
            double viewportH = Math.Max(130.0, viewportBottom - viewportTop);
            _topLineY = topLineY;

            _viewportHost.Width = ViewerWidth;
            _viewportHost.Height = viewportH;
            Canvas.SetLeft(_viewportHost, 0);
            Canvas.SetTop(_viewportHost, viewportTop);

            // 按展示区高度缩放镜头距离，避免 3D 人形顶到名字横线
            if (_camera != null)
            {
                double k = Math.Max(1.0, 238.0 / Math.Max(120.0, viewportH));
                _camera.Position = new Point3D(0, 16, 68 * k);
                _camera.LookDirection = new Vector3D(0, 0.6 * k, -68 * k);
            }

            double glowSize = Math.Min(258.0, viewportH + 6.0);
            _glow.Width = glowSize;
            _glow.Height = glowSize;
            Canvas.SetLeft(_glow, (ViewerWidth - glowSize) / 2.0);
            Canvas.SetTop(_glow, viewportTop + (viewportH - glowSize) / 2.0);

            _bottomLine.Width = ViewerWidth - 44.0;
            Canvas.SetLeft(_bottomLine, 22);
            Canvas.SetTop(_bottomLine, bottomLineY);

            _buttonsHost.Width = ViewerWidth;
            _buttonsHost.Height = 34;
            Canvas.SetLeft(_buttonsHost, 0);
            Canvas.SetTop(_buttonsHost, bottomLineY + 12.0);

            LayoutName();

            try { Boot.DeferRefreshCard(_viewer); } catch { }
        }

        // ------------------------------------------------------------------ 3D 圆框上方：上次存档快捷入口

        private static void EnsureQuickEntry()
        {
            if (_quickEntry != null) return;

            Action click = () =>
            {
                var w = _quickWorld;
                if (w == null) return;
                try { KclHub.Close(); } catch { }
                try { KclUtil.QuickPlaySave(w.Instance, w.FolderName); }
                catch (Exception ex)
                {
                    try { KclMotion.Toast(KclL.T("启动失败：", "Launch failed: ") + KclUtil.CleanError(ex), true); } catch { }
                }
            };

            TextBlock nameTb, metaTb;
            _quickEntry = QuickCard.Build(click, out nameTb, out metaTb);
            _quickName = nameTb;
            _quickMeta = metaTb;
            _quickEntry.Width = ViewerWidth;
            _quickEntry.Height = QuickEntryH;
            _quickEntry.HorizontalAlignment = HorizontalAlignment.Center;
            _quickEntry.VerticalAlignment = VerticalAlignment.Top;
            _quickEntry.Visibility = Visibility.Collapsed;
        }

        private static void SetupQuickEntry(Panel host)
        {
            EnsureQuickEntry();
            if (!ReferenceEquals(_quickEntry.Parent, host))
            {
                try { if (_quickEntry.Parent is Panel oldPanel) oldPanel.Children.Remove(_quickEntry); } catch { }
                host.Children.Add(_quickEntry);
                var hg = host as Grid;
                if (hg != null)
                {
                    Grid.SetRow(_quickEntry, 0);
                    Grid.SetRowSpan(_quickEntry, Math.Max(1, hg.RowDefinitions.Count));
                    Grid.SetColumn(_quickEntry, 0);
                    Grid.SetColumnSpan(_quickEntry, Math.Max(1, hg.ColumnDefinitions.Count));
                }
            }
            Panel.SetZIndex(_quickEntry, 8);

            RefreshQuickWorld();
            if (_quickWorld == null || double.IsNaN(_lastMarginTop))
            {
                _quickEntry.Visibility = Visibility.Collapsed;
                return;
            }
            double top = _lastMarginTop - QuickEntryH - 7.0;
            if (top < 2.0) top = 2.0;
            _quickEntry.Margin = new Thickness(0, top, 0, 0);
            _quickEntry.Visibility = Visibility.Visible;
        }

        private static void RefreshQuickWorld()
        {
            DateTime now = DateTime.UtcNow;
            if (now < _quickNextCheck && _quickName != null) return;
            _quickNextCheck = now.AddSeconds(6);
            WorldInfo w = null;
            try
            {
                var list = WorldData.RecentWorlds(1);
                if (list != null && list.Count > 0) w = list[0];
            }
            catch { }
            string key = w == null ? "" : ((w.Path ?? "") + "|" + (w.Name ?? "") + "|" + (w.VersionName ?? "") + "|" + w.LastWrite.Ticks);
            if (key == _quickKey && _quickName != null) { _quickWorld = w; return; }
            _quickKey = key;
            _quickWorld = w;
            if (w == null)
            {
                if (_quickEntry != null) _quickEntry.Visibility = Visibility.Collapsed;
                return;
            }
            if (_quickEntry == null) return;

            QuickCard.Update(_quickName, _quickMeta, w);
            string meta = "";
            try { if (w.Instance != null && !string.IsNullOrEmpty(w.Instance.Name)) meta += w.Instance.Name + "  ·  "; } catch { }
            if (!string.IsNullOrEmpty(w.VersionName)) meta += w.VersionName + "  ·  ";
            meta += w.LastWrite.ToString("yyyy-MM-dd HH:mm");
            _quickEntry.ToolTip = KclL.T("上次存档：", "Last world: ") + meta + "\n" + KclL.T("点击直接继续游玩", "Click to continue");
        }

        private static void SetPlayerName(string playerName)
        {
            if (string.IsNullOrWhiteSpace(playerName)) playerName = "Player";
            playerName = playerName.Trim();
            if (string.Equals(_playerName, playerName, StringComparison.Ordinal)) return;
            _playerName = playerName;
            LayoutName();
        }

        private static void LayoutName()
        {
            if (_viewer == null || _nameText == null) return;
            string name = string.IsNullOrWhiteSpace(_playerName) ? "Player" : _playerName;
            double w = ViewerWidth;
            int scale = 3;
            if (McPixelText.WidthAt(name, 3) > w - 60.0) scale = 2;
            _nameText.Scale = scale;
            _nameText.Text = name;
            double nw = _nameText.TextWidth;
            double nh = _nameText.TextHeight;
            _nameText.Width = nw;
            _nameText.Height = nh;

            double lineY = _topLineY;
            double left = Math.Round((w - nw) / 2.0);
            Canvas.SetLeft(_nameText, left);
            // 字形有效像素占 1..7 行，让墨迹中心正好落在横线上
            Canvas.SetTop(_nameText, Math.Round(lineY - 4.5 * scale));

            double leftStart = NameOuterPad;
            double leftEnd = Math.Max(leftStart, left - NameLineGap);
            _lineLeft.Width = Math.Max(0, leftEnd - leftStart);
            _lineLeft.Visibility = _lineLeft.Width >= 8 ? Visibility.Visible : Visibility.Collapsed;
            Canvas.SetLeft(_lineLeft, leftStart);
            Canvas.SetTop(_lineLeft, lineY - 0.6);

            double rightEnd = w - NameOuterPad;
            double rightStart = Math.Min(rightEnd, left + nw + NameLineGap);
            _lineRight.Width = Math.Max(0, rightEnd - rightStart);
            _lineRight.Visibility = _lineRight.Width >= 8 ? Visibility.Visible : Visibility.Collapsed;
            Canvas.SetLeft(_lineRight, rightStart);
            Canvas.SetTop(_lineRight, lineY - 0.6);
        }

        private static bool TopIn(FrameworkElement el, Visual ancestor, out double top)
        {
            top = double.NaN;
            if (el == null || ancestor == null) return false;
            try
            {
                if (!el.IsLoaded) return false;
                top = el.TransformToAncestor(ancestor).Transform(new Point(0, 0)).Y;
                return !double.IsNaN(top) && !double.IsInfinity(top);
            }
            catch { return false; }
        }

        private static FrameworkElement FindNamed(DependencyObject root, string name)
        {
            if (root == null) return null;
            var fe = root as FrameworkElement;
            if (fe != null && fe.Name == name) return fe;
            int n = 0;
            try { n = VisualTreeHelper.GetChildrenCount(root); } catch { }
            for (int i = 0; i < n; i++)
            {
                DependencyObject ch = null;
                try { ch = VisualTreeHelper.GetChild(root, i); } catch { }
                var r = FindNamed(ch, name);
                if (r != null) return r;
            }
            if (n == 0)
            {
                try
                {
                    foreach (object lch in LogicalTreeHelper.GetChildren(root))
                    {
                        var dep = lch as DependencyObject;
                        if (dep != null)
                        {
                            var r = FindNamed(dep, name);
                            if (r != null) return r;
                        }
                    }
                }
                catch { }
            }
            return null;
        }

        private static void BringAbove(FrameworkElement btn, DependencyObject stopAt)
        {
            if (btn == null || stopAt == null) return;
            DependencyObject cur = btn;
            int guard = 0;
            try
            {
                while (cur != null && !ReferenceEquals(cur, stopAt) && guard++ < 24)
                {
                    var ui = cur as UIElement;
                    if (ui != null) Panel.SetZIndex(ui, 60);
                    cur = VisualTreeHelper.GetParent(cur);
                }
            }
            catch { }
        }

        private static Brush MakeRadial(Color[] stops)
        {
            var b = new RadialGradientBrush
            {
                Center = new Point(0.5, 0.5),
                GradientOrigin = new Point(0.5, 0.5),
                RadiusX = 0.5,
                RadiusY = 0.5
            };
            for (int i = 0; i < stops.Length; i++)
            {
                double off = stops.Length <= 1 ? 0 : (double)i / (stops.Length - 1);
                b.GradientStops.Add(new GradientStop(stops[i], off));
            }
            b.Freeze();
            return b;
        }

        // ------------------------------------------------------------------ 拖动旋转 + 待机微动

        private static void EnsureAnimTimer()
        {
            if (_animTimer != null) return;
            _animStart = DateTime.UtcNow;
            _animTimer = new DispatcherTimer(DispatcherPriority.Render)
            {
                Interval = TimeSpan.FromMilliseconds(33)
            };
            _animTimer.Tick += (s, e) =>
            {
                try
                {
                    if (_yawRotation == null || _viewer == null || !_viewer.IsVisible) return;
                    double t = (DateTime.UtcNow - _animStart).TotalSeconds;
                    double target;
                    if (_dragging)
                    {
                        target = _yawBase;
                    }
                    else
                    {
                        bool idle = (DateTime.UtcNow - _lastDragUtc).TotalSeconds > 2.2;
                        target = idle ? _yawBase + Math.Sin(t * 0.82) * 15.0 : _yawBase;
                    }
                    _yawCurrent += (target - _yawCurrent) * 0.12;
                    _yawRotation.Angle = _yawCurrent;

                    // 头部跟随鼠标：相对视口中心的位置映射为偏航/俯仰角，平滑插值避免抖动
                    try
                    {
                        if (_viewportHost != null && _headYawRotation != null && _headPitchRotation != null)
                        {
                            Point mp = Mouse.GetPosition(_viewportHost);
                            double w = Math.Max(1.0, _viewportHost.ActualWidth);
                            double h = Math.Max(1.0, _viewportHost.ActualHeight);
                            double nx = (mp.X - w / 2.0) / (w / 2.0);
                            double ny = (mp.Y - h / 2.0) / (h / 2.0);
                            nx = Math.Max(-1.25, Math.Min(1.25, nx));
                            ny = Math.Max(-1.25, Math.Min(1.25, ny));
                            double targetHeadYaw = nx * 34.0;
                            double targetHeadPitch = ny * 20.0;
                            _headYaw += (targetHeadYaw - _headYaw) * 0.14;
                            _headPitch += (targetHeadPitch - _headPitch) * 0.14;
                            _headYawRotation.Angle = _headYaw;
                            _headPitchRotation.Angle = _headPitch;
                        }
                    }
                    catch { }

                    // 极轻微的上下呼吸，不改变模型位置感
                    double bob = Math.Sin(t * 1.35) * 0.10;
                    _currentOffsetY = bob;
                    if (_bobTranslate != null) _bobTranslate.OffsetY = bob;
                }
                catch { }
            };
            _animTimer.Start();
        }

        private static void OnDragStart(object sender, MouseButtonEventArgs e)
        {
            try
            {
                _dragging = true;
                _dragStart = e.GetPosition(_viewportHost);
                _dragYaw = _yawBase;
                _yawCurrent = _yawBase; // 开始拖动时立即跟手，不再回弹到旧位置
                _lastDragUtc = DateTime.UtcNow;
                _viewportHost.CaptureMouse();
                e.Handled = true;
            }
            catch { }
        }

        private static void OnDragMove(object sender, MouseEventArgs e)
        {
            if (!_dragging) return;
            try
            {
                double dx = e.GetPosition(_viewportHost).X - _dragStart.X;
                _yawBase = _dragYaw + dx * 0.85;
                _yawCurrent = _yawBase;
                _lastDragUtc = DateTime.UtcNow;
            }
            catch { }
        }

        private static void OnDragEnd(object sender, MouseButtonEventArgs e)
        {
            if (!_dragging) return;
            try
            {
                _dragging = false;
                _lastDragUtc = DateTime.UtcNow;
                _viewportHost.ReleaseMouseCapture();
                e.Handled = true;
            }
            catch { }
        }

        // ------------------------------------------------------------------ 皮肤文件定位与加载

        private static string ResolveSkinFile(string address, string playerName)
        {
            // 1) PCL 传入的是本地缓存皮肤（%TEMP%\PCL\Cache\Skin\*.png）
            if (!string.IsNullOrWhiteSpace(address) && !address.StartsWith("pack://", StringComparison.OrdinalIgnoreCase))
            {
                try
                {
                    string p = address.Replace("/", "\\");
                    if (File.Exists(p)) return p;
                    if (File.Exists(address)) return address;
                }
                catch { }
            }
            // 2) 本地 Quickskin 上传目录中按玩家名匹配皮肤（最新的一张）
            try
            {
                if (!string.IsNullOrWhiteSpace(playerName))
                {
                    string root = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "versions");
                    if (Directory.Exists(root))
                    {
                        string best = null;
                        DateTime bestTime = DateTime.MinValue;
                        foreach (string ver in Directory.GetDirectories(root))
                        {
                            string dir = Path.Combine(ver, "quickskin", "uploads", "skins");
                            if (!Directory.Exists(dir)) continue;
                            foreach (string f in Directory.GetFiles(dir, playerName + "*.png"))
                            {
                                DateTime ti = File.GetLastWriteTimeUtc(f);
                                if (ti > bestTime) { bestTime = ti; best = f; }
                            }
                        }
                        if (best != null) return best;
                    }
                }
            }
            catch { }
            // 3) 直接尝试 pack URI（默认 Steve / Alex 等内置皮肤）
            if (!string.IsNullOrWhiteSpace(address) && address.StartsWith("pack://", StringComparison.OrdinalIgnoreCase))
            {
                try
                {
                    var s = Application.GetResourceStream(new Uri(address));
                    if (s != null) return address;
                }
                catch { }
            }
            return null;
        }

        private static BitmapSource LoadBitmap(string pathOrUri)
        {
            try
            {
                var bi = new BitmapImage();
                bi.BeginInit();
                bi.CacheOption = BitmapCacheOption.OnLoad;
                bi.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
                if (pathOrUri.StartsWith("pack://", StringComparison.OrdinalIgnoreCase))
                    bi.UriSource = new Uri(pathOrUri);
                else
                    bi.UriSource = new Uri(Path.GetFullPath(pathOrUri), UriKind.Absolute);
                bi.EndInit();
                bi.Freeze();
                return bi;
            }
            catch (Exception ex)
            {
                Boot.Log("skin3d load bitmap: " + ex.Message);
                return null;
            }
        }

        // ------------------------------------------------------------------ 3D 人形模型

        private static void BuildModel(BitmapSource source, string capePath = null)
        {
            BitmapSource tex = UpscaleNearest(source, 8);
            if (tex == null) return;

            var brush = new ImageBrush(tex)
            {
                Stretch = Stretch.Fill,
                AlignmentX = AlignmentX.Left,
                AlignmentY = AlignmentY.Top,
                TileMode = TileMode.None,
                // WPF 3D 材质默认按每个 Mesh 的 UV 包围盒拉伸整张图，必须用绝对视口 0..1 才能按 UV 子矩形裁切图集
                ViewportUnits = BrushMappingMode.Absolute,
                Viewport = new Rect(0, 0, 1, 1)
            };
            brush.Freeze();
            var mat = new DiffuseMaterial(brush);
            mat.Freeze();

            var bodyGroup = new Model3DGroup();
            var headGroup = new Model3DGroup();
            bool legacy = source.PixelHeight < 64;

            // —— 头部单独成组，便于独立绕脖子转轴跟随鼠标；身体与四肢仍在 bodyGroup ——
            AddBox(headGroup, mat, 0, 28, 0, 8, 8, 8, 0, 0, 64);          // 头
            AddBox(bodyGroup, mat, 0, 18, 0, 8, 12, 4, 16, 16, 64);       // 身体
            AddBox(bodyGroup, mat, -6, 18, 0, 4, 12, 4, 40, 16, 64);      // 右臂（角色右手，画面左侧）
            AddBox(bodyGroup, mat, 6, 18, 0, 4, 12, 4, legacy ? 40 : 32, legacy ? 16 : 48, 64); // 左臂
            AddBox(bodyGroup, mat, -2, 6, 0, 4, 12, 4, 0, 16, 64);        // 右腿
            AddBox(bodyGroup, mat, 2, 6, 0, 4, 12, 4, legacy ? 0 : 16, legacy ? 16 : 48, 64);   // 左腿

            if (!legacy)
            {
                // —— 外层（第二层）：帽子 / 外套 / 袖子 / 裤腿，略大于基础层 0.25 像素；UV 仍按原版 8/12/4 尺寸展开 ——
                AddBox(headGroup, mat, 0, 28, 0, 9, 9, 9, 32, 0, 64, 8, 8, 8);              // 帽子
                AddBox(bodyGroup, mat, 0, 18, 0, 8.5, 12.5, 4.5, 16, 32, 64, 8, 12, 4);     // 外套
                AddBox(bodyGroup, mat, -6, 18, 0, 4.5, 12.5, 4.5, 40, 32, 64, 4, 12, 4);    // 右袖
                AddBox(bodyGroup, mat, 6, 18, 0, 4.5, 12.5, 4.5, 48, 48, 64, 4, 12, 4);     // 左袖
                AddBox(bodyGroup, mat, -2, 6, 0, 4.5, 12.5, 4.5, 0, 32, 64, 4, 12, 4);      // 右裤腿
                AddBox(bodyGroup, mat, 2, 6, 0, 4.5, 12.5, 4.5, 0, 48, 64, 4, 12, 4);       // 左裤腿
            }

            // —— 披风：检测到当前披风（本地启用 / 正版披风 / PCL CustomCape.png）时挂在背后 ——
            if (!string.IsNullOrEmpty(capePath))
            {
                try { AddCape(bodyGroup, capePath); }
                catch (Exception ex) { Boot.Log("skin3d cape: " + ex.Message); }
            }

            headGroup.Freeze();
            bodyGroup.Freeze();
            _modelGroup = bodyGroup;
            _headGroup = headGroup;

            _yawRotation = new AxisAngleRotation3D(new Vector3D(0, 1, 0), _yawCurrent);
            _bobTranslate = new TranslateTransform3D(0, _currentOffsetY, 0);
            var transforms = new Transform3DGroup();
            transforms.Children.Add(new RotateTransform3D(_yawRotation, new Point3D(0, 16, 0)));
            transforms.Children.Add(_bobTranslate);

            _headYawRotation = new AxisAngleRotation3D(new Vector3D(0, 1, 0), _headYaw);
            _headPitchRotation = new AxisAngleRotation3D(new Vector3D(1, 0, 0), _headPitch);
            var headTransforms = new Transform3DGroup();
            headTransforms.Children.Add(new RotateTransform3D(_headYawRotation, new Point3D(0, 28.5, 0)));
            headTransforms.Children.Add(new RotateTransform3D(_headPitchRotation, new Point3D(0, 28.5, 0)));

            var modelVisual = new ModelVisual3D { Content = _modelGroup, Transform = transforms };
            // 头部视觉作为身体视觉的子节点，继承整体偏航与呼吸位移，再叠加自己的头颈旋转
            modelVisual.Children.Add(new ModelVisual3D { Content = _headGroup, Transform = headTransforms });
            var lights = new Model3DGroup();
            lights.Children.Add(new AmbientLight(Color.FromRgb(196, 198, 210)));
            lights.Children.Add(new DirectionalLight(Color.FromRgb(120, 122, 134), new Vector3D(-0.25, -0.35, -1)));
            lights.Children.Add(new DirectionalLight(Color.FromRgb(55, 60, 78), new Vector3D(0.45, 0.15, 0.65)));
            lights.Freeze();
            var root = new ModelVisual3D();
            root.Children.Add(new ModelVisual3D { Content = lights });
            root.Children.Add(modelVisual);

            _viewport.Children.Clear();
            _viewport.Children.Add(root);
        }

        private static void AddBox(Model3DGroup group, Material mat, double cx, double cy, double cz, double w, double h, double d, int u, int v, int texSize, int uvW = 0, int uvH = 0, int uvD = 0)
        {
            double hx = w / 2.0, hy = h / 2.0, hz = d / 2.0;
            double left = cx - hx, right = cx + hx;
            double top = cy + hy, bottom = cy - hy;
            double front = cz + hz, back = cz - hz;
            int tw = uvW > 0 ? uvW : (int)Math.Round(w);
            int th = uvH > 0 ? uvH : (int)Math.Round(h);
            int td = uvD > 0 ? uvD : (int)Math.Round(d);

            // 正面 (+Z)
            AddQuad(group, mat,
                new Point3D(left, top, front), new Point3D(right, top, front),
                new Point3D(right, bottom, front), new Point3D(left, bottom, front),
                u + td, v + td, tw, th, texSize);
            // 背面 (-Z)
            AddQuad(group, mat,
                new Point3D(right, top, back), new Point3D(left, top, back),
                new Point3D(left, bottom, back), new Point3D(right, bottom, back),
                u + td + tw + td, v + td, tw, th, texSize);
            // 右侧面 (+X)
            AddQuad(group, mat,
                new Point3D(right, top, front), new Point3D(right, top, back),
                new Point3D(right, bottom, back), new Point3D(right, bottom, front),
                u, v + td, td, th, texSize);
            // 左侧面 (-X)
            AddQuad(group, mat,
                new Point3D(left, top, back), new Point3D(left, top, front),
                new Point3D(left, bottom, front), new Point3D(left, bottom, back),
                u + td + tw, v + td, td, th, texSize);
            // 顶面 (+Y)
            AddQuad(group, mat,
                new Point3D(left, top, back), new Point3D(right, top, back),
                new Point3D(right, top, front), new Point3D(left, top, front),
                u + td, v, tw, td, texSize);
            // 底面 (-Y)
            AddQuad(group, mat,
                new Point3D(left, bottom, front), new Point3D(right, bottom, front),
                new Point3D(right, bottom, back), new Point3D(left, bottom, back),
                u + td + tw, v, tw, td, texSize);
        }

        private static void AddQuad(Model3DGroup group, Material mat, Point3D p0, Point3D p1, Point3D p2, Point3D p3,
            int ux, int vy, int uw, int vh, int texSize)
        {
            double u0 = (double)ux / texSize;
            double u1 = (double)(ux + uw) / texSize;
            // 实测 WPF 3D 纹理坐标原点在左上角（V 向下），直接按像素行 / 64 取 UV 即可
            double vTop = (double)vy / texSize;
            double vBottom = (double)(vy + vh) / texSize;

            var mesh = new MeshGeometry3D
            {
                Positions = new Point3DCollection { p0, p1, p2, p3 },
                TextureCoordinates = new PointCollection
                {
                    new Point(u0, vTop), new Point(u1, vTop), new Point(u1, vBottom), new Point(u0, vBottom)
                },
                TriangleIndices = new Int32Collection { 0, 1, 2, 0, 2, 3 }
            };
            mesh.Freeze();
            var gm = new GeometryModel3D(mesh, mat) { BackMaterial = mat };
            gm.Freeze();
            group.Children.Add(gm);
        }

        /// <summary>在角色背后挂一张 10×16 的披风面片，使用披风贴图左上角区域（兼容 64×32 / 22×17 贴图）。</summary>
        private static void AddCape(Model3DGroup group, string capePath)
        {
            BitmapSource raw = LoadBitmap(capePath);
            if (raw == null) return;
            int w = Math.Max(1, raw.PixelWidth), h = Math.Max(1, raw.PixelHeight);
            BitmapSource tex = UpscaleNearest(raw, 8) ?? raw;
            double uMax = Math.Min(10.0, w) / w;
            double vMax = Math.Min(16.0, h) / h;
            var brush = new ImageBrush(tex)
            {
                Stretch = Stretch.Fill,
                AlignmentX = AlignmentX.Left,
                AlignmentY = AlignmentY.Top,
                TileMode = TileMode.None,
                ViewportUnits = BrushMappingMode.Absolute,
                Viewport = new Rect(0, 0, 1, 1)
            };
            brush.Freeze();
            var mat = new DiffuseMaterial(brush);
            mat.Freeze();
            double top = 25.0, bottom = 8.5, halfW = 5.0, zTop = -2.35, zBot = -3.1;
            var mesh = new MeshGeometry3D
            {
                Positions = new Point3DCollection
                {
                    new Point3D(-halfW, top, zTop), new Point3D(halfW, top, zTop),
                    new Point3D(halfW, bottom, zBot), new Point3D(-halfW, bottom, zBot)
                },
                TextureCoordinates = new PointCollection
                {
                    new Point(0, 0), new Point(uMax, 0), new Point(uMax, vMax), new Point(0, vMax)
                },
                TriangleIndices = new Int32Collection { 0, 1, 2, 0, 2, 3 }
            };
            mesh.Freeze();
            var gm = new GeometryModel3D(mesh, mat) { BackMaterial = mat };
            gm.Freeze();
            group.Children.Add(gm);
        }

        /// <summary>
        /// 检测当前披风：1) 本地披风库启用项；2) PCL CustomCape.png；3) 正版档案中 ACTIVE 披风（按需下载到披风库）；
        /// 4) 若没有明确启用项但披风库里已有正版披风，则回退显示最近的一张。CapeVisible=false 时不显示。
        /// </summary>
        private static string ResolveCapePath(string playerName)
        {
            try
            {
                if (!KclStore.GetBool("CapeVisible", true)) return null;
                string capeDir = Path.Combine(KclStore.DataDir, "capes");
                string active = KclStore.GetString("ActiveCape", "");
                if (!string.IsNullOrEmpty(active))
                {
                    string p = Path.Combine(capeDir, active);
                    if (File.Exists(p)) return p;
                }
                string custom = Path.Combine(KclStore.PclDir, "CustomCape.png");
                if (File.Exists(custom)) return custom;

                // 读取 PCL 已登录正版档案（PCL 的 Settings 会处理注册表加密）
                string profile = "";
                try { profile = PCL.Settings.Get<string>("CacheMsV2ProfileJson") ?? ""; } catch { }
                if (!string.IsNullOrEmpty(profile))
                {
                    var d = KclStore.Serializer.Deserialize<Dictionary<string, object>>(profile);
                    object capesObj;
                    if (d != null && d.TryGetValue("capes", out capesObj))
                    {
                        var arr = capesObj as object[];
                        if (arr != null)
                        {
                            string alias = "", url = "";
                            foreach (object o in arr)
                            {
                                var cm = o as Dictionary<string, object>;
                                if (cm == null) continue;
                                string st = cm.ContainsKey("state") ? Convert.ToString(cm["state"]) : "";
                                string al = cm.ContainsKey("alias") ? Convert.ToString(cm["alias"]) : "";
                                string u = cm.ContainsKey("url") ? Convert.ToString(cm["url"]) : "";
                                if (string.Equals(st, "ACTIVE", StringComparison.OrdinalIgnoreCase))
                                {
                                    alias = al; url = u; break;
                                }
                                if (string.IsNullOrEmpty(alias) && !string.IsNullOrEmpty(al)) { alias = al; url = u; }
                            }
                            if (!string.IsNullOrEmpty(alias))
                            {
                                string fn = "ms_" + SafeCapeName(alias) + ".png";
                                string dest = Path.Combine(capeDir, fn);
                                if (File.Exists(dest)) return dest;
                                if (!string.IsNullOrEmpty(url)) TryDownloadCape(alias, url, dest);
                                if (File.Exists(dest)) return dest;
                            }
                        }
                    }
                }
                if (Directory.Exists(capeDir))
                {
                    var files = Directory.GetFiles(capeDir, "ms_*.png");
                    if (files.Length > 0) return files.OrderByDescending(f => File.GetLastWriteTimeUtc(f)).First();
                }
            }
            catch { }
            return null;
        }

        private static string SafeCapeName(string s)
        {
            if (string.IsNullOrEmpty(s)) return "official";
            var sb = new System.Text.StringBuilder();
            foreach (char c in s)
                if (char.IsLetterOrDigit(c) || c == '_' || c == '-') sb.Append(c);
            return sb.Length == 0 ? "official" : sb.ToString();
        }

        private static void TryDownloadCape(string alias, string url, string dest)
        {
            try
            {
                if (string.IsNullOrEmpty(url)) return;
                if (string.Equals(_lastCapeAlias, alias, StringComparison.OrdinalIgnoreCase) &&
                    (DateTime.UtcNow - _lastCapeFetchUtc).TotalSeconds < 25) return;
                _lastCapeAlias = alias;
                _lastCapeFetchUtc = DateTime.UtcNow;
                string dir = Path.GetDirectoryName(dest);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
                HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
                req.UserAgent = "KCLPro-Skin3D/1.0";
                req.Timeout = 4000;
                req.ReadWriteTimeout = 6000;
                req.AllowAutoRedirect = true;
                using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                using (Stream s = resp.GetResponseStream())
                using (FileStream fs = new FileStream(dest + ".tmp", FileMode.Create, FileAccess.Write, FileShare.None))
                {
                    s.CopyTo(fs);
                }
                if (new FileInfo(dest + ".tmp").Length > 100)
                {
                    if (File.Exists(dest)) File.Delete(dest);
                    File.Move(dest + ".tmp", dest);
                }
                else
                {
                    try { File.Delete(dest + ".tmp"); } catch { }
                }
            }
            catch (Exception ex) { Boot.Log("skin3d cape download: " + ex.Message); }
        }

        /// <summary>把 64x64 像素皮肤按最近邻放大到 512x512，3D 贴图采样后仍保持像素风硬边，不糊成一团。</summary>
        private static BitmapSource UpscaleNearest(BitmapSource src, int scale)
        {
            try
            {
                BitmapSource conv = src;
                if (conv.Format != PixelFormats.Pbgra32 && conv.Format != PixelFormats.Bgra32)
                    conv = new FormatConvertedBitmap(src, PixelFormats.Pbgra32, null, 0);
                int w = conv.PixelWidth, h = conv.PixelHeight;
                if (w < 32 || h < 32) return null;
                int stride = w * 4;
                var inPx = new byte[stride * h];
                conv.CopyPixels(inPx, stride, 0);
                int W = w * scale, H = h * scale;
                int outStride = W * 4;
                var outPx = new byte[outStride * H];
                for (int y = 0; y < h; y++)
                {
                    for (int x = 0; x < w; x++)
                    {
                        int si = y * stride + x * 4;
                        byte b = inPx[si], g = inPx[si + 1], r = inPx[si + 2], a = inPx[si + 3];
                        for (int dy = 0; dy < scale; dy++)
                        {
                            int di = (y * scale + dy) * outStride + x * scale * 4;
                            for (int dx = 0; dx < scale; dx++)
                            {
                                outPx[di] = b; outPx[di + 1] = g; outPx[di + 2] = r; outPx[di + 3] = a;
                                di += 4;
                            }
                        }
                    }
                }
                var bmp = BitmapSource.Create(W, H, 96, 96, PixelFormats.Pbgra32, null, outPx, outStride);
                bmp.Freeze();
                return bmp;
            }
            catch (Exception ex)
            {
                Boot.Log("skin3d upscale: " + ex.Message);
                return null;
            }
        }
    }
}