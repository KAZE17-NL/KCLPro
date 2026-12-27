using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;

namespace KclGlass
{
    /// <summary>
    /// 主页左侧 3D 圆框上方的「继续游玩」大卡：
    /// 与橙色参考区域同尺寸（282×96），整张卡铺满图二「林间栈桥」背景，
    /// 叠玻璃高光、左/下暗角、标签与世界信息，悬停轻微推近，点击继续上次存档。
    /// </summary>
    internal static class QuickCard
    {
        public const double Width = 282.0;
        public const double Height = 96.0;
        private const double Radius = 18.0;

        private static BitmapImage _bg;

        private static BitmapImage Background
        {
            get
            {
                if (_bg != null) return _bg;
                try
                {
                    using (Stream s = typeof(QuickCard).Assembly.GetManifestResourceStream("KclGlass.quickcard.png"))
                    {
                        if (s == null) return null;
                        var bi = new BitmapImage();
                        bi.BeginInit();
                        bi.CacheOption = BitmapCacheOption.OnLoad;
                        bi.StreamSource = s;
                        bi.EndInit();
                        bi.Freeze();
                        _bg = bi;
                    }
                }
                catch { }
                return _bg;
            }
        }

        public static Border Build(Action onClick, out TextBlock nameText, out TextBlock metaText)
        {
            nameText = null;
            metaText = null;

            var root = new Border
            {
                Width = Width,
                Height = Height,
                CornerRadius = new CornerRadius(Radius),
                BorderThickness = new Thickness(1.15),
                BorderBrush = new SolidColorBrush(Color.FromArgb(0xB8, 0xFF, 0xFF, 0xFF)),
                Background = new LinearGradientBrush(
                    Color.FromArgb(0xEE, 0x1D, 0x4A, 0x33),
                    Color.FromArgb(0xEE, 0x0E, 0x24, 0x38),
                    new Point(0, 0), new Point(1, 1)),
                Cursor = Cursors.Hand,
                ClipToBounds = true,
                SnapsToDevicePixels = true
            };
            root.SizeChanged += (s, e) =>
            {
                try
                {
                    if (root.ActualWidth > 0 && root.ActualHeight > 0)
                        root.Clip = new RectangleGeometry(new Rect(0, 0, root.ActualWidth, root.ActualHeight), Radius, Radius);
                }
                catch { }
            };
            try
            {
                root.Effect = new DropShadowEffect
                {
                    BlurRadius = 18,
                    ShadowDepth = 3,
                    Direction = 270,
                    Color = Color.FromRgb(0x02, 0x09, 0x16),
                    Opacity = 0.52,
                    RenderingBias = RenderingBias.Performance
                };
            }
            catch { }

            var layers = new Grid { ClipToBounds = true };

            // 1) 图二整卡背景：填充裁切 + 略微放大避免边缘露底
            var bgScale = new ScaleTransform(1.04, 1.04);
            BitmapImage bmp = Background;
            if (bmp != null)
            {
                var img = new Image
                {
                    Source = bmp,
                    Stretch = Stretch.UniformToFill,
                    HorizontalAlignment = HorizontalAlignment.Stretch,
                    VerticalAlignment = VerticalAlignment.Stretch,
                    RenderTransform = bgScale,
                    RenderTransformOrigin = new Point(0.5, 0.5),
                    IsHitTestVisible = false
                };
                RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
                layers.Children.Add(img);
            }

            // 2) 左侧文字暗角（保留右侧水面与灯笼的通透）
            layers.Children.Add(new Border
            {
                IsHitTestVisible = false,
                Background = new LinearGradientBrush
                {
                    StartPoint = new Point(0, 0.5),
                    EndPoint = new Point(1, 0.5),
                    GradientStops =
                    {
                        new GradientStop(Color.FromArgb(0xE8, 0x06, 0x12, 0x1E), 0.00),
                        new GradientStop(Color.FromArgb(0xA8, 0x06, 0x12, 0x1E), 0.36),
                        new GradientStop(Color.FromArgb(0x46, 0x06, 0x12, 0x1E), 0.68),
                        new GradientStop(Color.FromArgb(0x00, 0x06, 0x12, 0x1E), 1.00)
                    }
                }
            });

            // 3) 顶部玻璃高光 + 底部收暗
            layers.Children.Add(new Border
            {
                IsHitTestVisible = false,
                Background = new LinearGradientBrush
                {
                    StartPoint = new Point(0.5, 0),
                    EndPoint = new Point(0.5, 1),
                    GradientStops =
                    {
                        new GradientStop(Color.FromArgb(0x40, 0xFF, 0xFF, 0xFF), 0.00),
                        new GradientStop(Color.FromArgb(0x10, 0xFF, 0xFF, 0xFF), 0.28),
                        new GradientStop(Color.FromArgb(0x00, 0xFF, 0xFF, 0xFF), 0.55),
                        new GradientStop(Color.FromArgb(0x38, 0x03, 0x0A, 0x14), 1.00)
                    }
                }
            });

            // 4) 左缘一道细玻璃高光
            layers.Children.Add(new Border
            {
                Width = 1,
                HorizontalAlignment = HorizontalAlignment.Left,
                Margin = new Thickness(7, 12, 0, 12),
                Background = new LinearGradientBrush
                {
                    StartPoint = new Point(0.5, 0), EndPoint = new Point(0.5, 1),
                    GradientStops =
                    {
                        new GradientStop(Color.FromArgb(0x00, 0xFF, 0xFF, 0xFF), 0),
                        new GradientStop(Color.FromArgb(0xB0, 0xFF, 0xFF, 0xFF), 0.5),
                        new GradientStop(Color.FromArgb(0x00, 0xFF, 0xFF, 0xFF), 1)
                    }
                },
                IsHitTestVisible = false
            });

            // 5) 文本层
            var content = new Grid { Margin = new Thickness(15, 9, 12, 9), Background = Brushes.Transparent };
            content.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            content.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            content.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            var top = new Grid();
            top.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var capRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            var play = new Border
            {
                Width = 17, Height = 17, CornerRadius = new CornerRadius(8.5),
                Background = new SolidColorBrush(Color.FromArgb(0xD8, 0x5A, 0xD6, 0xA4)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(0xE0, 0xD8, 0xFF, 0xEC)),
                BorderThickness = new Thickness(1),
                Margin = new Thickness(0, 0, 6, 0),
                VerticalAlignment = VerticalAlignment.Center,
                Child = new TextBlock
                {
                    Text = "▶", FontFamily = new FontFamily("Segoe UI Symbol, Microsoft YaHei UI"), FontSize = 6.8,
                    Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(1, 0, 0, 0)
                }
            };
            capRow.Children.Add(play);
            var cap = new TextBlock
            {
                Text = KclL.T("继续游玩  ·  上次存档", "CONTINUE  ·  LAST WORLD"),
                FontFamily = new FontFamily("Microsoft YaHei UI, Segoe UI"),
                FontSize = 9.4, FontWeight = FontWeights.SemiBold,
                Foreground = new SolidColorBrush(Color.FromArgb(0xF2, 0xFF, 0xFF, 0xFF)),
                VerticalAlignment = VerticalAlignment.Center
            };
            cap.Effect = new DropShadowEffect { Color = Color.FromRgb(0x02, 0x0A, 0x16), BlurRadius = 4, ShadowDepth = 1, Opacity = 0.7 };
            capRow.Children.Add(cap);
            top.Children.Add(capRow);

            var hintPill = new Border
            {
                CornerRadius = new CornerRadius(9),
                Padding = new Thickness(7, 2, 7, 3),
                Background = new SolidColorBrush(Color.FromArgb(0x3C, 0xFF, 0xFF, 0xFF)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(0x66, 0xFF, 0xFF, 0xFF)),
                BorderThickness = new Thickness(1),
                VerticalAlignment = VerticalAlignment.Center,
                Child = new TextBlock
                {
                    Text = KclL.T("一键继续", "PLAY"),
                    FontFamily = new FontFamily("Microsoft YaHei UI, Segoe UI"),
                    FontSize = 8.4, FontWeight = FontWeights.Bold,
                    Foreground = Brushes.White
                }
            };
            Grid.SetColumn(hintPill, 1);
            top.Children.Add(hintPill);
            content.Children.Add(top);

            nameText = new TextBlock
            {
                FontFamily = new FontFamily("Microsoft YaHei UI, Segoe UI"),
                FontSize = 19.5,
                FontWeight = FontWeights.Bold,
                Foreground = Brushes.White,
                TextTrimming = TextTrimming.CharacterEllipsis,
                TextWrapping = TextWrapping.NoWrap,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 3, 28, 0),
                Text = KclL.T("未命名存档", "Unnamed world")
            };
            nameText.Effect = new DropShadowEffect { Color = Color.FromRgb(0x02, 0x09, 0x14), BlurRadius = 7, ShadowDepth = 1.2, Opacity = 0.85 };
            Grid.SetRow(nameText, 1);
            content.Children.Add(nameText);

            metaText = new TextBlock
            {
                FontFamily = new FontFamily("Microsoft YaHei UI, Segoe UI"),
                FontSize = 10.2,
                FontWeight = FontWeights.Normal,
                Foreground = new SolidColorBrush(Color.FromArgb(0xE0, 0xFF, 0xFF, 0xFF)),
                TextTrimming = TextTrimming.CharacterEllipsis,
                TextWrapping = TextWrapping.NoWrap,
                Margin = new Thickness(0, 0, 26, 0)
            };
            metaText.Effect = new DropShadowEffect { Color = Color.FromRgb(0x02, 0x09, 0x14), BlurRadius = 4, ShadowDepth = 1, Opacity = 0.7 };
            Grid.SetRow(metaText, 2);
            content.Children.Add(metaText);

            // 右下角圆形箭头，提示可点击
            var arrowCircle = new Border
            {
                Width = 24, Height = 24, CornerRadius = new CornerRadius(12),
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Center,
                Background = new SolidColorBrush(Color.FromArgb(0x3A, 0xFF, 0xFF, 0xFF)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(0x70, 0xFF, 0xFF, 0xFF)),
                BorderThickness = new Thickness(1),
                IsHitTestVisible = false,
                Margin = new Thickness(0, 0, 0, 0),
                Child = new TextBlock
                {
                    Text = "›", FontFamily = new FontFamily("Segoe UI, Microsoft YaHei UI"),
                    FontSize = 17, FontWeight = FontWeights.Bold, Foreground = Brushes.White,
                    HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(0, -2, 0, 0)
                }
            };
            Grid.SetRowSpan(arrowCircle, 3);
            content.Children.Add(arrowCircle);
            layers.Children.Add(content);

            root.Child = layers;

            // 悬停：背景轻推近 + 描边变亮
            var hoverBorder = new SolidColorBrush(Color.FromArgb(0xF0, 0xFF, 0xFF, 0xFF));
            var normalBorder = new SolidColorBrush(Color.FromArgb(0xB8, 0xFF, 0xFF, 0xFF));
            var pressScale = new ScaleTransform(1, 1);
            root.RenderTransformOrigin = new Point(0.5, 0.5);
            root.RenderTransform = pressScale;
            root.MouseEnter += (s, e) =>
            {
                root.BorderBrush = hoverBorder;
                if (!KclMotion.Enabled) { bgScale.ScaleX = 1.09; bgScale.ScaleY = 1.09; return; }
                var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
                bgScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(1.09, TimeSpan.FromMilliseconds(480)) { EasingFunction = ease });
                bgScale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(1.09, TimeSpan.FromMilliseconds(480)) { EasingFunction = ease });
            };
            root.MouseLeave += (s, e) =>
            {
                root.BorderBrush = normalBorder;
                var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
                bgScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(1.04, TimeSpan.FromMilliseconds(520)) { EasingFunction = ease });
                bgScale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(1.04, TimeSpan.FromMilliseconds(520)) { EasingFunction = ease });
                pressScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(1.0, TimeSpan.FromMilliseconds(160)));
                pressScale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(1.0, TimeSpan.FromMilliseconds(160)));
            };
            root.MouseLeftButtonDown += (s, e) =>
            {
                pressScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0.982, TimeSpan.FromMilliseconds(90)));
                pressScale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.982, TimeSpan.FromMilliseconds(90)));
            };
            root.MouseLeftButtonUp += (s, e) =>
            {
                e.Handled = true;
                pressScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(1.0, TimeSpan.FromMilliseconds(180))
                { EasingFunction = new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.15 } });
                pressScale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(1.0, TimeSpan.FromMilliseconds(180))
                { EasingFunction = new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.15 } });
                try { if (onClick != null) onClick(); }
                catch (Exception ex) { try { KclMotion.Toast(KclL.T("启动失败：", "Launch failed: ") + KclUtil.CleanError(ex), true); } catch { } }
            };

            return root;
        }

        public static void Update(TextBlock nameText, TextBlock metaText, WorldInfo w)
        {
            if (nameText != null)
                nameText.Text = w == null || string.IsNullOrWhiteSpace(w.Name) ? KclL.T("未命名存档", "Unnamed world") : w.Name;
            if (metaText != null)
            {
                if (w == null) { metaText.Text = ""; return; }
                string meta = "";
                string instName = "";
                try { if (w.Instance != null && !string.IsNullOrEmpty(w.Instance.Name)) instName = w.Instance.Name; } catch { }
                if (!string.IsNullOrEmpty(instName)) meta += instName + "  ·  ";
                if (!string.IsNullOrEmpty(w.VersionName) && !string.Equals(w.VersionName, instName, StringComparison.OrdinalIgnoreCase)) meta += w.VersionName + "  ·  ";
                meta += w.LastWrite.ToString("MM-dd HH:mm");
                metaText.Text = meta;
            }
        }
    }
}