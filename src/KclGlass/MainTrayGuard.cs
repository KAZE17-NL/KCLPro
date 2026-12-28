using System;
using System.ComponentModel;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Shapes;

namespace KclGlass
{
    /// <summary>
    /// 主窗口关闭守卫：点击右上角 X 时先询问「关闭窗口 / 隐藏到托盘」，支持「下次不再提醒」记忆本次选择。
    /// 托盘图标由 TrayQuick 负责；程序主动退出（托盘退出等）调用 AllowClose() 放行。
    /// </summary>
    internal static class MainTrayGuard
    {
        private static Window _win;
        private static bool _hooked;
        private static bool _allowClose;
        private static bool _dialogOpen;
        private static FrameworkElement _closeBtn;

        public static void Install(Window win)
        {
            if (win == null || _hooked) return;
            _win = win;
            _hooked = true;
            bool detached = false;
            try
            {
                // 原版 FormMain_Closing 会先启动 230ms 的退出动画并强制结束进程，导致确认窗被直接杀掉；
                // 这里摘掉原版处理器，由守卫统一接管 X 按钮、Alt+F4 与系统关闭。
                MethodInfo closingMethod = win.GetType().GetMethod("FormMain_Closing", BindingFlags.Instance | BindingFlags.NonPublic);
                if (closingMethod != null)
                {
                    var pclHandler = (CancelEventHandler)Delegate.CreateDelegate(typeof(CancelEventHandler), win, closingMethod);
                    win.Closing -= pclHandler;
                    detached = true;
                }
            }
            catch (Exception ex)
            {
                try { Boot.Log("tray guard detach pcl closing: " + ex.Message); } catch { }
            }
            win.Closing += OnClosing;
            bool hookedBtn = false;
            try
            {
                FrameworkElement closeBtn = win.FindName("BtnTitleClose") as FrameworkElement;
                if (closeBtn == null)
                {
                    PropertyInfo pi = win.GetType().GetProperty("BtnTitleClose", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                    if (pi != null) closeBtn = pi.GetValue(win, null) as FrameworkElement;
                }
                if (closeBtn != null)
                {
                    _closeBtn = closeBtn;
                    closeBtn.PreviewMouseLeftButtonUp += OnCloseButtonPreview;
                    // 工作台等覆盖层展开时会挡住标题栏按钮的命中测试；窗口隧道阶段按坐标兜底拦截，保证任意页面点 X 都生效
                    win.PreviewMouseLeftButtonUp += OnWindowPreviewUp;
                    hookedBtn = true;
                }
            }
            catch (Exception ex)
            {
                try { Boot.Log("tray guard button hook: " + ex.Message); } catch { }
            }
            try { Boot.Log("tray guard: installed detached=" + detached + " btn=" + hookedBtn); } catch { }
        }

        public static void AllowClose()
        {
            _allowClose = true;
        }

        private static void OnWindowPreviewUp(object sender, MouseButtonEventArgs e)
        {
            try
            {
                if (_allowClose || _closeBtn == null || !_closeBtn.IsVisible) return;
                Point p = e.GetPosition(_closeBtn);
                if (p.X < 0 || p.Y < 0 || p.X > _closeBtn.ActualWidth || p.Y > _closeBtn.ActualHeight) return;
                OnCloseButtonPreview(sender, e);
            }
            catch { }
        }

        private static void OnCloseButtonPreview(object sender, MouseButtonEventArgs e)
        {
            try
            {
                if (_allowClose) return;
                string mode = KclStore.GetString("CloseAction", "");
                if (string.Equals(mode, "close", StringComparison.OrdinalIgnoreCase))
                {
                    e.Handled = true;
                    CloseProgram();
                    return;
                }
                e.Handled = true;
                if (string.Equals(mode, "tray", StringComparison.OrdinalIgnoreCase))
                {
                    HideToTray();
                    return;
                }
                if (_dialogOpen) return;
                try { Boot.Log("tray guard: close prompt from button"); } catch { }
                ShowPrompt();
            }
            catch (Exception ex)
            {
                try { Boot.Log("tray guard close button: " + ex.Message); } catch { }
            }
        }

        private static void CloseProgram()
        {
            _allowClose = true;
            try
            {
                MethodInfo endMethod = _win != null ? _win.GetType().GetMethod("EndProgram", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic) : null;
                if (endMethod != null)
                {
                    endMethod.Invoke(_win, new object[] { false });
                    return;
                }
            }
            catch (Exception ex)
            {
                try { Boot.Log("tray guard EndProgram: " + ex.Message); } catch { }
            }
            try { if (_win != null) _win.Close(); } catch { }
            try { if (Application.Current != null) Application.Current.Shutdown(); } catch { }
        }

        private static void OnClosing(object sender, CancelEventArgs e)
        {
            try
            {
                if (_allowClose) return;
                string mode = KclStore.GetString("CloseAction", "");
                if (string.Equals(mode, "close", StringComparison.OrdinalIgnoreCase))
                {
                    e.Cancel = true;
                    _win.Dispatcher.BeginInvoke(new Action(CloseProgram));
                    return;
                }
                if (string.Equals(mode, "tray", StringComparison.OrdinalIgnoreCase))
                {
                    e.Cancel = true;
                    HideToTray();
                    return;
                }
                if (_dialogOpen)
                {
                    e.Cancel = true;
                    return;
                }
                e.Cancel = true;
                try { Boot.Log("tray guard: closing prompt"); } catch { }
                _win.Dispatcher.BeginInvoke(new Action(ShowPrompt));
            }
            catch (Exception ex)
            {
                try { Boot.Log("tray guard closing: " + ex.Message); } catch { }
            }
        }

        private static void HideToTray()
        {
            try
            {
                if (_win == null) return;
                try { TrayQuick.Ensure(_win); } catch { }
                _win.Hide();
                try { TrayQuick.Balloon("KCL PRO", "启动器已隐藏到系统托盘，点击托盘图标可随时恢复。"); } catch { }
                try { Boot.Log("tray guard: hidden to tray"); } catch { }
            }
            catch (Exception ex)
            {
                try { Boot.Log("tray guard hide: " + ex.Message); } catch { }
            }
        }

        private static void ShowPrompt()
        {
            if (_dialogOpen || _win == null) return;
            _dialogOpen = true;
            Window dlg = null;
            try
            {
                dlg = new Window
                {
                    WindowStyle = WindowStyle.None,
                    AllowsTransparency = true,
                    Background = Brushes.Transparent,
                    ResizeMode = ResizeMode.NoResize,
                    ShowInTaskbar = false,
                    Topmost = true,
                    SizeToContent = SizeToContent.Height,
                    Width = 476,
                    WindowStartupLocation = WindowStartupLocation.CenterOwner,
                    Owner = _win,
                    Title = "KCL PRO"
                };
                var root = new Grid { Margin = new Thickness(16) };
                var card = new Border
                {
                    Width = 444,
                    CornerRadius = new CornerRadius(20),
                    Background = new LinearGradientBrush(Color.FromRgb(0x0B, 0x1C, 0x38), Color.FromRgb(0x1B, 0x25, 0x54), new Point(0, 0), new Point(1, 1)),
                    BorderBrush = new SolidColorBrush(Color.FromArgb(0x88, 0xFF, 0xFF, 0xFF)),
                    BorderThickness = new Thickness(1),
                    Padding = new Thickness(24, 22, 24, 20)
                };
                card.Effect = new DropShadowEffect
                {
                    Color = Color.FromRgb(0x01, 0x05, 0x12),
                    BlurRadius = 32,
                    ShadowDepth = 6,
                    Direction = 270,
                    Opacity = 0.65
                };
                var sp = new StackPanel();
                var title = new TextBlock
                {
                    Text = "您想关闭启动器还是将启动器留在托盘？",
                    FontFamily = KclUi.Font,
                    FontSize = 21,
                    FontWeight = FontWeights.Bold,
                    Foreground = Brushes.White,
                    TextWrapping = TextWrapping.Wrap
                };
                sp.Children.Add(title);
                var sub = new TextBlock
                {
                    Text = "隐藏到托盘后启动器会继续在后台运行，点击任务栏右下角的 KCL 图标即可恢复窗口；关闭窗口则会彻底退出启动器。",
                    FontFamily = KclUi.Font,
                    FontSize = 12.8,
                    Foreground = new SolidColorBrush(Color.FromArgb(0xDD, 0xC6, 0xE4, 0xFF)),
                    TextWrapping = TextWrapping.Wrap,
                    Margin = new Thickness(0, 10, 0, 0),
                    LineHeight = 20
                };
                sp.Children.Add(sub);

                var btnRow = new Grid { Margin = new Thickness(0, 22, 0, 0) };
                btnRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                btnRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(14) });
                btnRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                Border closeBtn = MakeDialogButton("关闭窗口", false);
                Border trayBtn = MakeDialogButton("隐藏到托盘", true);
                Grid.SetColumn(closeBtn, 0);
                Grid.SetColumn(trayBtn, 2);
                btnRow.Children.Add(closeBtn);
                btnRow.Children.Add(trayBtn);
                sp.Children.Add(btnRow);

                var remember = new CheckBox
                {
                    Content = "下次不再提醒",
                    FontFamily = KclUi.Font,
                    FontSize = 13.2,
                    Foreground = new SolidColorBrush(Color.FromArgb(0xEE, 0xDC, 0xEB, 0xFF)),
                    Background = Brushes.Transparent,
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(2, 18, 0, 0),
                    HorizontalAlignment = HorizontalAlignment.Left,
                    Cursor = Cursors.Hand
                };
                sp.Children.Add(remember);

                closeBtn.MouseLeftButtonUp += (s, e) =>
                {
                    e.Handled = true;
                    try
                    {
                        bool noAsk = remember.IsChecked == true;
                        KclStore.Set("CloseAction", noAsk ? "close" : "");
                        _dialogOpen = false;
                        try { dlg.Close(); } catch { }
                        CloseProgram();
                    }
                    catch (Exception ex) { try { Boot.Log("tray guard close click: " + ex.Message); } catch { } }
                };
                trayBtn.MouseLeftButtonUp += (s, e) =>
                {
                    e.Handled = true;
                    try
                    {
                        bool noAsk = remember.IsChecked == true;
                        KclStore.Set("CloseAction", noAsk ? "tray" : "");
                        _dialogOpen = false;
                        try { dlg.Close(); } catch { }
                        HideToTray();
                    }
                    catch (Exception ex) { try { Boot.Log("tray guard tray click: " + ex.Message); } catch { } }
                };
                dlg.Closed += (s, e) => { _dialogOpen = false; };

                card.Child = sp;
                root.Children.Add(card);
                dlg.Content = root;
                dlg.ShowDialog();
            }
            catch (Exception ex)
            {
                _dialogOpen = false;
                try { Boot.Log("tray guard prompt: " + ex.Message); } catch { }
                try { if (dlg != null) dlg.Close(); } catch { }
            }
        }

        private static Border MakeDialogButton(string text, bool primary)
        {
            var b = new Border
            {
                Height = 44,
                CornerRadius = new CornerRadius(12),
                Background = primary
                    ? (Brush)new LinearGradientBrush(Color.FromRgb(0x3D, 0xAA, 0xFF), Color.FromRgb(0x7A, 0x6C, 0xFF), new Point(0, 0), new Point(1, 1))
                    : new SolidColorBrush(Color.FromArgb(0x28, 0xFF, 0xFF, 0xFF)),
                BorderBrush = primary ? Brushes.Transparent : new SolidColorBrush(Color.FromArgb(0x66, 0xFF, 0xFF, 0xFF)),
                BorderThickness = new Thickness(1),
                Cursor = Cursors.Hand,
                Child = new TextBlock
                {
                    Text = text,
                    FontFamily = KclUi.Font,
                    FontSize = 14.5,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = Brushes.White,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                }
            };
            var hover = primary
                ? new SolidColorBrush(Color.FromRgb(0x54, 0xB8, 0xFF))
                : new SolidColorBrush(Color.FromArgb(0x44, 0xFF, 0xFF, 0xFF));
            Brush normal = b.Background;
            b.MouseEnter += (s, e) => { b.Background = hover; };
            b.MouseLeave += (s, e) => { b.Background = normal; };
            return b;
        }
    }
}