using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace KclGlass
{
    /// <summary>KCL 工作台统一透明液态玻璃控件库。</summary>
    internal static class KclUi
    {
        public static readonly FontFamily Font = new FontFamily("Microsoft YaHei UI, Segoe UI");
        public static readonly Color Accent = Color.FromRgb(0x6C, 0xB8, 0xFF);
        public static readonly Color Accent2 = Color.FromRgb(0x9A, 0xE4, 0xFF);
        public static readonly Color Good = Color.FromRgb(0x8F, 0xF0, 0xCF);
        public static readonly Color Warn = Color.FromRgb(0xFF, 0xD0, 0x8A);
        public static readonly Color Bad = Color.FromRgb(0xFF, 0x9D, 0xA8);

        public static SolidColorBrush B(byte a, byte r, byte g, byte b)
        {
            var br = new SolidColorBrush(Color.FromArgb(a, r, g, b));
            try { br.Freeze(); } catch { }
            return br;
        }

        public static SolidColorBrush BC(byte a, Color c) { return B(a, c.R, c.G, c.B); }

        public static TextBlock Label(string text, double size = 13, bool bold = false, bool sub = false, bool wrap = true)
        {
            var tb = new TextBlock
            {
                Text = text,
                FontFamily = Font,
                FontSize = size,
                FontWeight = bold ? FontWeights.Bold : FontWeights.Normal,
                Foreground = sub ? B(0xD8, 0xFF, 0xFF, 0xFF) : Brushes.White,
                TextWrapping = wrap ? TextWrapping.Wrap : TextWrapping.NoWrap,
                TextTrimming = wrap ? TextTrimming.None : TextTrimming.CharacterEllipsis,
                LineHeight = Math.Round(size * 1.52)
            };
            Shadow(tb, sub ? 0.62 : 0.82, 2.2, 0.9);
            TextOptions.SetTextFormattingMode(tb, TextFormattingMode.Display);
            return tb;
        }

        public static void Shadow(TextBlock tb, double opacity = 0.7, double blur = 6, double depth = 1.1)
        {
            if (tb == null) return;
            try
            {
                tb.Effect = new DropShadowEffect
                {
                    Color = Color.FromRgb(0x06, 0x0E, 0x20),
                    BlurRadius = blur,
                    ShadowDepth = depth,
                    Direction = 270,
                    Opacity = opacity,
                    RenderingBias = RenderingBias.Performance
                };
            }
            catch { }
        }

        public static Border Divider(double margin = 0)
        {
            return new Border
            {
                Height = 1,
                Margin = new Thickness(0, margin, 0, margin),
                Background = new LinearGradientBrush
                {
                    StartPoint = new Point(0, 0.5), EndPoint = new Point(1, 0.5),
                    GradientStops =
                    {
                        new GradientStop(Color.FromArgb(0, 255, 255, 255), 0),
                        new GradientStop(Color.FromArgb(0x55, 255, 255, 255), 0.5),
                        new GradientStop(Color.FromArgb(0, 255, 255, 255), 1)
                    }
                },
                IsHitTestVisible = false
            };
        }

        /// <summary>透明液态玻璃卡片：实时折射 + 轻微暗垫 + 高光描边。</summary>
        public static Grid GlassCard(UIElement content, double radius = 20, Thickness? padding = null,
            double darkAlpha = 0x22, double glassAlpha = 0x10, bool register = true)
        {
            var root = new Grid { Background = Brushes.Transparent, Tag = "KCL_CARD" };
            var glass = new Rectangle
            {
                Fill = new SolidColorBrush(Color.FromArgb((byte)Math.Max(0, Math.Min(255, glassAlpha)), 0x0C, 0x12, 0x22)),
                RadiusX = radius,
                RadiusY = radius,
                IsHitTestVisible = false,
                Tag = "KCL_GLASS_BG"
            };
            root.Children.Add(glass);
            if (!register)
            {
                root.Children.Add(new Border
                {
                    CornerRadius = new CornerRadius(radius),
                    IsHitTestVisible = false,
                    Background = new SolidColorBrush(Color.FromArgb((byte)Math.Min(255, darkAlpha), 0x07, 0x0E, 0x1C)),
                    BorderThickness = new Thickness(1),
                    BorderBrush = new SolidColorBrush(Color.FromArgb(0x30, 255, 255, 255))
                });
            }
            var body = new Grid { Margin = padding ?? new Thickness(18, 15, 18, 15), Background = Brushes.Transparent };
            if (content != null) body.Children.Add(content);
            root.Children.Add(body);
            if (register)
            {
                try { Boot.RegisterCustomCardGlass(glass, radius); } catch { }
                root.Loaded += (s, e) =>
                {
                    try { Boot.RegisterCustomCardGlass(glass, radius); Boot.DeferRefreshCard(root); } catch { }
                };
            }
            return root;
        }

        public static Border Pill(string text, Color color, double size = 10.5)
        {
            return new Border
            {
                CornerRadius = new CornerRadius(10),
                Background = new SolidColorBrush(Color.FromArgb(0x2E, color.R, color.G, color.B)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(0x78, color.R, color.G, color.B)),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(9, 3, 9, 4),
                VerticalAlignment = VerticalAlignment.Center,
                Child = new TextBlock
                {
                    Text = text,
                    FontFamily = Font,
                    FontSize = size,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = Brushes.White
                }
            };
        }

        public static Border Button(string text, Action onClick, bool primary = false, double fontSize = 12.5, bool small = false)
        {
            var label = new TextBlock
            {
                Text = text,
                FontFamily = Font,
                FontSize = fontSize,
                FontWeight = FontWeights.SemiBold,
                Foreground = Brushes.White,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            Shadow(label, 0.65, 2.0, 0.7);
            var border = new Border
            {
                CornerRadius = new CornerRadius(small ? 9 : 12),
                Padding = small ? new Thickness(11, 5, 11, 6) : new Thickness(15, 8, 15, 9),
                Cursor = Cursors.Hand,
                Background = primary
                    ? new SolidColorBrush(Color.FromArgb(0xCC, 0x2D, 0x7A, 0xEE))
                    : new SolidColorBrush(Color.FromArgb(0x2E, 0xFF, 0xFF, 0xFF)),
                BorderBrush = primary
                    ? new SolidColorBrush(Color.FromArgb(0x88, 0xA8, 0xDA, 0xFF))
                    : new SolidColorBrush(Color.FromArgb(0x66, 0xFF, 0xFF, 0xFF)),
                BorderThickness = new Thickness(1),
                Child = label,
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Left
            };
            border.MouseEnter += (s, e) =>
            {
                border.Background = primary
                    ? new SolidColorBrush(Color.FromArgb(0xE8, 0x3B, 0x8D, 0xFF))
                    : new SolidColorBrush(Color.FromArgb(0x46, 0xFF, 0xFF, 0xFF));
                border.BorderBrush = new SolidColorBrush(Color.FromArgb(0xB0, 0xFF, 0xFF, 0xFF));
            };
            border.MouseLeave += (s, e) =>
            {
                border.Background = primary
                    ? new SolidColorBrush(Color.FromArgb(0xCC, 0x2D, 0x7A, 0xEE))
                    : new SolidColorBrush(Color.FromArgb(0x2E, 0xFF, 0xFF, 0xFF));
                border.BorderBrush = primary
                    ? new SolidColorBrush(Color.FromArgb(0x88, 0xA8, 0xDA, 0xFF))
                    : new SolidColorBrush(Color.FromArgb(0x66, 0xFF, 0xFF, 0xFF));
            };
            border.MouseLeftButtonUp += (s, e) =>
            {
                try { e.Handled = true; if (onClick != null) onClick(); }
                catch (Exception ex) { KclMotion.Toast(KclL.T("操作失败：", "Failed: ") + KclUtil.CleanError(ex), true); }
            };
            KclMotion.AttachPress(border, 1.6);
            return border;
        }

        public static Border LinkButton(string text, Action onClick, double fontSize = 11.5)
        {
            var tb = new TextBlock
            {
                Text = text, FontFamily = Font, FontSize = fontSize, FontWeight = FontWeights.SemiBold,
                Foreground = BC(0xF0, Accent2), Cursor = Cursors.Hand, TextDecorations = TextDecorations.Underline
            };
            Shadow(tb, 0.6, 2.0, 0.7);
            tb.MouseLeftButtonUp += (s, e) => { try { if (onClick != null) onClick(); } catch { } };
            return new Border { Child = tb, Padding = new Thickness(2, 2, 2, 2), Background = Brushes.Transparent };
        }

        public static TextBox TextBox(string text, string hint = "", bool password = false, double height = 34)
        {
            var box = new TextBox
            {
                Text = text ?? "",
                FontFamily = Font,
                FontSize = 12.5,
                Foreground = Brushes.White,
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                CaretBrush = Brushes.White,
                SelectionBrush = new SolidColorBrush(Color.FromArgb(0x99, 0x5A, 0xA8, 0xFF)),
                VerticalContentAlignment = VerticalAlignment.Center,
                Padding = new Thickness(10, 0, 8, 0),
                Height = height,
                MinHeight = height,
                ToolTip = string.IsNullOrEmpty(hint) ? null : hint,
                AcceptsReturn = false
            };
            if (password) { /* 用普通 TextBox，避免 WPF PasswordBox 无法统一透明样式 */ }
            return box;
        }

        public static Border InputBox(string text, string hint = "", bool password = false, double width = double.NaN, double height = 34)
        {
            var tb = TextBox(text, hint, password, height);
            if (!double.IsNaN(width)) tb.Width = width;
            if (password) tb.Foreground = B(0xF4, 0xFF, 0xFF, 0xFF);
            var host = new Border
            {
                CornerRadius = new CornerRadius(10),
                Background = new SolidColorBrush(Color.FromArgb(0x26, 0xFF, 0xFF, 0xFF)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(0x5A, 0xFF, 0xFF, 0xFF)),
                BorderThickness = new Thickness(1),
                Child = tb,
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = double.IsNaN(width) ? HorizontalAlignment.Stretch : HorizontalAlignment.Left
            };
            tb.GotKeyboardFocus += (s, e) => { host.BorderBrush = BC(0xD8, Accent); host.Background = new SolidColorBrush(Color.FromArgb(0x3A, 0x20, 0x38, 0x60)); };
            tb.LostKeyboardFocus += (s, e) => { host.BorderBrush = new SolidColorBrush(Color.FromArgb(0x5A, 0xFF, 0xFF, 0xFF)); host.Background = new SolidColorBrush(Color.FromArgb(0x26, 0xFF, 0xFF, 0xFF)); };
            if (!string.IsNullOrEmpty(hint))
            {
                // 简易占位提示：空文本时显示浅色提示，不破坏 TextBox.Text 语义
                var placeholder = new TextBlock
                {
                    Text = hint,
                    FontFamily = Font,
                    FontSize = 12,
                    Foreground = B(0x90, 0xFF, 0xFF, 0xFF),
                    Margin = new Thickness(12, 0, 8, 0),
                    VerticalAlignment = VerticalAlignment.Center,
                    IsHitTestVisible = false,
                    Visibility = string.IsNullOrEmpty(text) ? Visibility.Visible : Visibility.Collapsed
                };
                tb.TextChanged += (s, e) => placeholder.Visibility = string.IsNullOrEmpty(tb.Text) ? Visibility.Visible : Visibility.Collapsed;
                var inner = new Grid();
                inner.Children.Add(placeholder);
                // 关键：tb 还在 host.Child 上时不能再塞进 inner，否则会触发“已经是另一个项目的子项目”
                host.Child = null;
                inner.Children.Add(tb);
                host.Child = inner;
            }
            return host;
        }

        public static Border Toggle(bool value, Action<bool> onChange, string onText = null, string offText = null)
        {
            bool state = value;
            var track = new Border
            {
                Width = 44, Height = 24, CornerRadius = new CornerRadius(12),
                Background = state ? new SolidColorBrush(Color.FromArgb(0xDD, 0x3B, 0x8D, 0xFF)) : new SolidColorBrush(Color.FromArgb(0x40, 0xFF, 0xFF, 0xFF)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(0x66, 0xFF, 0xFF, 0xFF)),
                BorderThickness = new Thickness(1),
                Cursor = Cursors.Hand,
                VerticalAlignment = VerticalAlignment.Center
            };
            var knob = new Ellipse
            {
                Width = 18, Height = 18, Fill = Brushes.White,
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(3, 0, 3, 0)
            };
            knob.Effect = new DropShadowEffect { BlurRadius = 5, ShadowDepth = 1, Opacity = 0.35, Color = Colors.Black };
            track.Child = knob;
            track.MouseLeftButtonUp += (s, e) =>
            {
                e.Handled = true;
                bool old = state;
                state = !state;
                track.Background = state ? new SolidColorBrush(Color.FromArgb(0xDD, 0x3B, 0x8D, 0xFF)) : new SolidColorBrush(Color.FromArgb(0x40, 0xFF, 0xFF, 0xFF));
                // 用 TranslateTransform 动画，避免 Thickness 无法直接动画
                var tt = knob.RenderTransform as TranslateTransform;
                if (tt == null) { tt = new TranslateTransform(); knob.RenderTransform = tt; }
                double oldX = old ? 20.0 : 0.0;
                double newX = state ? 20.0 : 0.0;
                tt.X = oldX;
                int ms = KclMotion.Enabled ? Math.Max(1, (int)(220 * KclMotion.SpeedFactor)) : 0;
                if (ms > 0)
                {
                    tt.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(newX, TimeSpan.FromMilliseconds(ms))
                    { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
                }
                else tt.X = newX;
                try { if (onChange != null) onChange(state); } catch (Exception ex) { KclMotion.Toast(KclUtil.CleanError(ex), true); }
            };
            return track;
        }

        public static UIElement SettingRow(string title, string desc, UIElement control, bool wrapControl = false)
        {
            var grid = new Grid { Margin = new Thickness(0, 6, 0, 6) };
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var left = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 0) };
            left.Children.Add(Label(title, 13, true));
            if (!string.IsNullOrEmpty(desc))
            {
                var d = Label(desc, 10.8, false, true);
                d.Margin = new Thickness(0, 2, 0, 0);
                left.Children.Add(d);
            }
            grid.Children.Add(left);
            if (control != null)
            {
                if (wrapControl && control is FrameworkElement) ((FrameworkElement)control).HorizontalAlignment = HorizontalAlignment.Right;
                Grid.SetColumn(control, 1);
                grid.Children.Add(control);
            }
            return grid;
        }

        public static ScrollViewer Scroll(UIElement content, double rightPad = 14)
        {
            return new ScrollViewer
            {
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                Focusable = false,
                Content = content,
                Padding = new Thickness(0, 0, rightPad, 0)
            };
        }

        public static StackPanel PageStack(double gap = 14)
        {
            return new StackPanel { Margin = new Thickness(0, 2, 0, 18) };
        }

        public static Panel AddClickPadding(UIElement content, double top = 10)
        {
            var wrap = new WrapPanel { Margin = new Thickness(0, top, 0, 0) };
            if (content != null) wrap.Children.Add(content);
            return wrap;
        }

        public static void AddGap(Panel p, double h)
        {
            p.Children.Add(new Border { Height = h, Background = Brushes.Transparent, IsHitTestVisible = false });
        }

        /// <summary>玻璃风输入对话框，返回 null 表示取消。</summary>
        public static string Prompt(string title, string hint, string defaultValue = "")
        {
            var win = new Window
            {
                Width = 420, SizeToContent = SizeToContent.Height, WindowStyle = WindowStyle.None,
                AllowsTransparency = true, Background = Brushes.Transparent, ShowInTaskbar = false,
                WindowStartupLocation = WindowStartupLocation.CenterOwner, ResizeMode = ResizeMode.NoResize,
                Owner = KclHub.MainWindow
            };
            string result = null;
            var stack = new StackPanel();
            stack.Children.Add(Label(title, 18, true));
            AddGap(stack, 8);
            var box = InputBox(defaultValue ?? "", hint ?? "");
            stack.Children.Add(box);
            AddGap(stack, 10);
            var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            row.Children.Add(Button(KclL.T("取消", "Cancel"), () => win.Close(), false, 12));
            var ok = Button(KclL.T("确定", "OK"), () =>
            {
                var tb = FindText(box);
                result = tb != null ? tb.Text : "";
                win.Close();
            }, true, 12);
            ok.Margin = new Thickness(8, 0, 0, 0);
            row.Children.Add(ok);
            stack.Children.Add(row);
            var card = GlassCard(stack, 20, new Thickness(20, 16, 20, 16), 0x8A, 0x50, false);
            win.Content = card;
            win.Loaded += (s, e) =>
            {
                var tb = FindText(box);
                if (tb != null) { tb.Focus(); tb.SelectAll(); }
            };
            win.KeyDown += (s, e) =>
            {
                if (e.Key == Key.Enter) { var tb = FindText(box); result = tb != null ? tb.Text : ""; win.Close(); }
                else if (e.Key == Key.Escape) win.Close();
            };
            win.ShowDialog();
            return result;
        }

        private static TextBox FindText(DependencyObject root)
        {
            if (root == null) return null;
            var tb = root as TextBox;
            if (tb != null) return tb;
            int n = 0; try { n = VisualTreeHelper.GetChildrenCount(root); } catch { }
            for (int i = 0; i < n; i++)
            {
                var r = FindText(VisualTreeHelper.GetChild(root, i));
                if (r != null) return r;
            }
            return null;
        }

        private static readonly System.Collections.Generic.List<TextBlock> HeaderInks = new System.Collections.Generic.List<TextBlock>();

        public static void RegisterHeaderInk(params TextBlock[] blocks)
        {
            if (blocks == null) return;
            foreach (var b in blocks) { if (b != null) HeaderInks.Add(b); }
        }

        public static void SetHeaderInk(bool bright)
        {
            for (int i = HeaderInks.Count - 1; i >= 0; i--)
            {
                var tb = HeaderInks[i];
                if (tb == null) { HeaderInks.RemoveAt(i); continue; }
                if (bright)
                {
                    tb.Foreground = new SolidColorBrush(Color.FromRgb(14, 30, 52));
                    tb.Effect = null;
                }
                else
                {
                    tb.Foreground = Brushes.White;
                    Shadow(tb, 0.82, 2.2, 0.9);
                }
            }
        }

        public static Grid Header(string title, string subtitle, UIElement right = null)
        {
            var g = new Grid { Margin = new Thickness(0, 0, 0, 4) };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var sp = new StackPanel();
            var titleTb = Label(title, 25, true);
            HeaderInks.Add(titleTb);
            sp.Children.Add(titleTb);
            if (!string.IsNullOrEmpty(subtitle))
            {
                var sub = Label(subtitle, 11.5, false, true);
                sub.Margin = new Thickness(0, 3, 0, 0);
                HeaderInks.Add(sub);
                sp.Children.Add(sub);
            }
            g.Children.Add(sp);
            if (right != null) { Grid.SetColumn(right, 1); g.Children.Add(right); }
            return g;
        }
    }
}