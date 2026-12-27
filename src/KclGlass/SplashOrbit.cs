using System;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace KclGlass
{
    /// <summary>
    /// 方案五「星轨环绕 Orbit」启动动画：
    /// 深空透明底，KCL 徽标悬浮带轻微 3D 倾斜；两道椭圆星轨与星尘双向绕行，
    /// 光环扫过时点亮徽标边缘；标题从轨道光中以去模糊方式浮现；
    /// 进度环围绕徽标闭合成一圈；收尾时星轨收紧成一个点，徽标放大淡出。
    /// 只依赖 WPF 与 Boot.CreateKclBadge，可独立预览。
    /// </summary>
    internal static class SplashOrbit
    {
        private const double W = 680, H = 520;
        private const double CX = 340, CY = 220;
        private const double BadgeBox = 116;
        private const double ProgressR = 86;

        private static Window _win;
        private static Canvas _root;
        private static Canvas _starLayer;
        private static Canvas _orbitLayer;
        private static Grid _badgeOuter;
        private static Grid _titleHost;
        private static Grid _footer;
        private static Ellipse _halo;
        private static Ellipse _rimGlow;
        private static System.Windows.Shapes.Path _progressPath;
        private static Ellipse _tipDot;
        private static TextBlock _statusText;
        private static TextBlock _wordFront;
        private static TextBlock _subText;
        private static BlurEffect _wordBlur;
        private static BlurEffect _subBlur;

        private static ScaleTransform _orbitScale;
        private static ScaleTransform _badgeScale;
        private static ScaleTransform _haloScale;
        private static SkewTransform _badgeSkew;
        private static ScaleTransform _badgeIdleScale;
        private static RotateTransform _badgeRotate;
        private static TranslateTransform _titleMove;
        private static ScaleTransform _titleScale;
        private static TranslateTransform _subMove;

        private static Ellipse[] _stars;
        private static double[] _starBase;
        private static double[] _starSpeed;
        private static double[] _starPhase;

        private static Ellipse[] _outerComet;
        private static Ellipse[] _innerComet;
        private static double[] _outerSize;
        private static double[] _innerSize;
        private static double[] _outerAlpha = new double[] { 1.0, 0.72, 0.52, 0.36, 0.24, 0.13 };
        private static double[] _innerAlpha = new double[] { 1.0, 0.6, 0.38, 0.2 };

        private static Stopwatch _watch;
        private static bool _closing;
        private static bool _renderingHooked;
        private static Action _onClosed;
        private static DateTime _shownAtUtc = DateTime.MinValue;

        private const double OuterA = 152, OuterB = 58, OuterTilt = -17;
        private const double InnerA = 120, InnerB = 44, InnerTilt = 23;

        public static Window Window { get { return _win; } }
        public static DateTime ShownAtUtc { get { return _shownAtUtc; } }
        public static bool IsOpen { get { return _win != null; } }
        public static bool IsClosing { get { return _closing; } }
        internal static FrameworkElement RootForPreview { get { return _root; } }
        /// <summary>点击启动画面触发提前结束（由 Boot 协调主窗口提前入场，避免黑屏空档）。</summary>
        public static Action SkipRequested;

        public static void Show()
        {
            if (_win != null) return;

            var root = new Canvas { Width = W, Height = H, Background = Brushes.Transparent, ClipToBounds = false, IsHitTestVisible = true };
            _root = root;
            root.MouseLeftButtonDown += (s, e) =>
            {
                if (_closing) return;
                try { if (SkipRequested != null) SkipRequested(); } catch { }
            };

            // 1) 深空晕影（椭圆羽化，无硬边卡片）
            var vignette = new Ellipse { Width = 660, Height = 500 };
            vignette.Fill = new RadialGradientBrush
            {
                Center = new Point(0.5, 0.48),
                GradientOrigin = new Point(0.5, 0.48),
                RadiusX = 0.5,
                RadiusY = 0.5,
                GradientStops =
                {
                    new GradientStop(Color.FromArgb(0xEE, 0x07, 0x10, 0x20), 0.0),
                    new GradientStop(Color.FromArgb(0xDC, 0x08, 0x12, 0x24), 0.44),
                    new GradientStop(Color.FromArgb(0x86, 0x0A, 0x16, 0x2C), 0.72),
                    new GradientStop(Color.FromArgb(0x00, 0x0A, 0x16, 0x2C), 1.0)
                }
            };
            Canvas.SetLeft(vignette, CX - 330);
            Canvas.SetTop(vignette, CY - 250 + 10);
            root.Children.Add(vignette);

            var nebula = new Ellipse { Width = 430, Height = 330, Opacity = 0.9 };
            nebula.Fill = new RadialGradientBrush
            {
                Center = new Point(0.5, 0.5),
                GradientOrigin = new Point(0.5, 0.5),
                RadiusX = 0.5,
                RadiusY = 0.5,
                GradientStops =
                {
                    new GradientStop(Color.FromArgb(0x6E, 0x2F, 0x7F, 0xF6), 0.0),
                    new GradientStop(Color.FromArgb(0x30, 0x3A, 0x8C, 0xFF), 0.45),
                    new GradientStop(Color.FromArgb(0x00, 0x3A, 0x8C, 0xFF), 1.0)
                }
            };
            Canvas.SetLeft(nebula, CX - 215);
            Canvas.SetTop(nebula, CY - 165);
            root.Children.Add(nebula);

            // 2) 星尘背景
            _starLayer = new Canvas { Width = W, Height = H, Opacity = 0 };
            root.Children.Add(_starLayer);
            BuildStars();

            // 3) 轨道层（会整体收缩）
            _orbitLayer = new Canvas { Width = W, Height = H, Opacity = 0, RenderTransformOrigin = new Point(CX / W, CY / H) };
            _orbitScale = new ScaleTransform(0.84, 0.84);
            _orbitLayer.RenderTransform = _orbitScale;
            root.Children.Add(_orbitLayer);

            // 3.1 柔和光晕
            _halo = new Ellipse { Width = 286, Height = 286, Opacity = 0, RenderTransformOrigin = new Point(0.5, 0.5) };
            _halo.Fill = new RadialGradientBrush
            {
                Center = new Point(0.5, 0.5),
                GradientOrigin = new Point(0.5, 0.5),
                RadiusX = 0.5,
                RadiusY = 0.5,
                GradientStops =
                {
                    new GradientStop(Color.FromArgb(0x8C, 0x6F, 0xB8, 0xFF), 0.0),
                    new GradientStop(Color.FromArgb(0x44, 0x3B, 0x8C, 0xFF), 0.38),
                    new GradientStop(Color.FromArgb(0x12, 0x2F, 0x7F, 0xF6), 0.68),
                    new GradientStop(Color.FromArgb(0x00, 0x2F, 0x7F, 0xF6), 1.0)
                }
            };
            _haloScale = new ScaleTransform(0.94, 0.94);
            _halo.RenderTransform = _haloScale;
            Canvas.SetLeft(_halo, CX - 143);
            Canvas.SetTop(_halo, CY - 143);
            _orbitLayer.Children.Add(_halo);

            // 3.2 两道星轨
            var ring1 = BuildRing(OuterA, OuterB, 1.15, OuterTilt, false, 0xD0);
            var ring1Rot = (RotateTransform)ring1.RenderTransform;
            _orbitLayer.Children.Add(ring1);
            var ring2 = BuildRing(InnerA, InnerB, 0.9, InnerTilt, true, 0x9A);
            var ring2Rot = (RotateTransform)ring2.RenderTransform;
            _orbitLayer.Children.Add(ring2);

            // 3.3 进度环（围绕徽标）
            var track = new Ellipse
            {
                Width = ProgressR * 2, Height = ProgressR * 2,
                Stroke = new SolidColorBrush(Color.FromArgb(0x2A, 0xFF, 0xFF, 0xFF)),
                StrokeThickness = 1.1
            };
            Canvas.SetLeft(track, CX - ProgressR);
            Canvas.SetTop(track, CY - ProgressR);
            _orbitLayer.Children.Add(track);

            _progressPath = new System.Windows.Shapes.Path
            {
                Stroke = new LinearGradientBrush
                {
                    StartPoint = new Point(0, 0),
                    EndPoint = new Point(1, 1),
                    GradientStops =
                    {
                        new GradientStop(Color.FromRgb(0x7F, 0xD6, 0xFF), 0.0),
                        new GradientStop(Color.FromRgb(0xFF, 0xFF, 0xFF), 0.48),
                        new GradientStop(Color.FromRgb(0x6F, 0xA8, 0xFF), 1.0)
                    }
                },
                StrokeThickness = 2.4,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
                StrokeLineJoin = PenLineJoin.Round,
                Effect = new DropShadowEffect
                {
                    Color = Color.FromRgb(0x5F, 0xB8, 0xFF),
                    BlurRadius = 12, ShadowDepth = 0, Opacity = 0.9,
                    RenderingBias = RenderingBias.Performance
                }
            };
            _orbitLayer.Children.Add(_progressPath);

            _tipDot = new Ellipse { Width = 7.5, Height = 7.5, Visibility = Visibility.Collapsed };
            _tipDot.Fill = new RadialGradientBrush
            {
                GradientStops =
                {
                    new GradientStop(Color.FromArgb(0xFF, 0xFF, 0xFF, 0xFF), 0.0),
                    new GradientStop(Color.FromArgb(0xFF, 0x9F, 0xE2, 0xFF), 0.42),
                    new GradientStop(Color.FromArgb(0x00, 0x4F, 0xB4, 0xFF), 1.0)
                }
            };
            _orbitLayer.Children.Add(_tipDot);

            // 3.4 双向彗星拖尾
            _outerSize = new double[] { 20, 14, 11, 8.5, 6.5, 4.5 };
            _outerComet = new Ellipse[_outerSize.Length];
            for (int i = 0; i < _outerSize.Length; i++)
            {
                _outerComet[i] = BuildCometDot(_outerSize[i]);
                _orbitLayer.Children.Add(_outerComet[i]);
            }
            _innerSize = new double[] { 12, 8, 5.5, 3.8 };
            _innerComet = new Ellipse[_innerSize.Length];
            for (int i = 0; i < _innerSize.Length; i++)
            {
                _innerComet[i] = BuildCometDot(_innerSize[i]);
                _orbitLayer.Children.Add(_innerComet[i]);
            }

            // 4) 徽标（外层负责入场缩放，内层负责 3D 倾斜呼吸）
            _badgeOuter = new Grid
            {
                Width = BadgeBox, Height = BadgeBox,
                RenderTransformOrigin = new Point(0.5, 0.5),
                Opacity = 0
            };
            _badgeScale = new ScaleTransform(0.54, 0.54);
            _badgeOuter.RenderTransform = _badgeScale;
            Canvas.SetLeft(_badgeOuter, CX - BadgeBox / 2);
            Canvas.SetTop(_badgeOuter, CY - BadgeBox / 2);
            root.Children.Add(_badgeOuter);

            var badgeInner = new Grid { Width = BadgeBox, Height = BadgeBox, RenderTransformOrigin = new Point(0.5, 0.5) };
            _badgeSkew = new SkewTransform(0, 0);
            _badgeIdleScale = new ScaleTransform(1, 1);
            _badgeRotate = new RotateTransform(0);
            var tiltGroup = new TransformGroup();
            tiltGroup.Children.Add(_badgeIdleScale);
            tiltGroup.Children.Add(_badgeSkew);
            tiltGroup.Children.Add(_badgeRotate);
            badgeInner.RenderTransform = tiltGroup;
            _badgeOuter.Children.Add(badgeInner);

            _rimGlow = new Ellipse
            {
                Width = 119, Height = 119,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Stroke = new SolidColorBrush(Color.FromRgb(0xD8, 0xF1, 0xFF)),
                StrokeThickness = 1.4,
                Opacity = 0,
                Effect = new DropShadowEffect
                {
                    Color = Color.FromRgb(0x60, 0xBE, 0xFF),
                    BlurRadius = 18, ShadowDepth = 0, Opacity = 1.0,
                    RenderingBias = RenderingBias.Performance
                }
            };
            badgeInner.Children.Add(_rimGlow);

            var badge = Boot.CreateKclBadge(104);
            badge.HorizontalAlignment = HorizontalAlignment.Center;
            badge.VerticalAlignment = VerticalAlignment.Center;
            try
            {
                badge.Effect = new DropShadowEffect
                {
                    Color = Color.FromRgb(0x2F, 0x7F, 0xF6),
                    BlurRadius = 30, ShadowDepth = 0, Opacity = 0.55,
                    RenderingBias = RenderingBias.Performance
                };
            }
            catch { }
            badgeInner.Children.Add(badge);

            // 5) 标题（从轨道光中去模糊浮现）
            _titleHost = new Grid { Width = W, Height = 140, Opacity = 0, RenderTransformOrigin = new Point(0.5, 0.5) };
            _titleHost.RenderTransform = new TransformGroup
            {
                Children = { new ScaleTransform(1.06, 1.06) }
            };
            // 重新取回用于动画的 transform
            var titleGroup = (TransformGroup)_titleHost.RenderTransform;
            _titleScale = (ScaleTransform)titleGroup.Children[0];
            Canvas.SetLeft(_titleHost, 0);
            Canvas.SetTop(_titleHost, CY + 112);
            root.Children.Add(_titleHost);

            var titleStack = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top };
            _titleMove = new TranslateTransform(0, 16);
            titleStack.RenderTransform = _titleMove;
            _titleHost.Children.Add(titleStack);

            var wordGrid = new Grid { HorizontalAlignment = HorizontalAlignment.Center };
            var wordGlow = new TextBlock
            {
                Text = "KCL PRO",
                FontFamily = new FontFamily("Segoe UI Semibold, Segoe UI, Microsoft YaHei UI"),
                FontSize = 31,
                FontWeight = FontWeights.SemiBold,
                Foreground = new SolidColorBrush(Color.FromArgb(0xA8, 0x7F, 0xC4, 0xFF)),
                HorizontalAlignment = HorizontalAlignment.Center,
                Effect = new BlurEffect { Radius = 16, RenderingBias = RenderingBias.Performance }
            };
            wordGrid.Children.Add(wordGlow);
            _wordBlur = new BlurEffect { Radius = 11, RenderingBias = RenderingBias.Performance };
            _wordFront = new TextBlock
            {
                Text = "KCL PRO",
                FontFamily = new FontFamily("Segoe UI Semibold, Segoe UI, Microsoft YaHei UI"),
                FontSize = 31,
                FontWeight = FontWeights.SemiBold,
                Foreground = Brushes.White,
                HorizontalAlignment = HorizontalAlignment.Center,
                Effect = _wordBlur
            };
            TextOptions.SetTextFormattingMode(_wordFront, TextFormattingMode.Display);
            wordGrid.Children.Add(_wordFront);
            titleStack.Children.Add(wordGrid);

            _subBlur = new BlurEffect { Radius = 6, RenderingBias = RenderingBias.Performance };
            _subMove = new TranslateTransform(0, 8);
            _subText = new TextBlock
            {
                Text = "L I Q U I D   G L A S S   L A U N C H E R",
                FontFamily = new FontFamily("Segoe UI"),
                FontSize = 8.6,
                FontWeight = FontWeights.SemiBold,
                Foreground = new SolidColorBrush(Color.FromArgb(0xC8, 0xB9, 0xDB, 0xFF)),
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 5, 0, 0),
                Opacity = 0,
                Effect = _subBlur,
                RenderTransform = _subMove
            };
            TextOptions.SetTextFormattingMode(_subText, TextFormattingMode.Display);
            titleStack.Children.Add(_subText);

            // 6) 底部状态
            _footer = new Grid { Width = 300, Opacity = 0 };
            Canvas.SetLeft(_footer, CX - 150);
            Canvas.SetTop(_footer, CY + 188);
            _statusText = new TextBlock
            {
                Text = "正在唤醒液态玻璃…  0%",
                FontFamily = new FontFamily("Microsoft YaHei UI, Segoe UI"),
                FontSize = 10.2,
                Foreground = new SolidColorBrush(Color.FromArgb(0xBA, 0xFF, 0xFF, 0xFF)),
                HorizontalAlignment = HorizontalAlignment.Left
            };
            _footer.Children.Add(_statusText);
            _footer.Children.Add(new TextBlock
            {
                Text = "V1.2.7",
                FontFamily = new FontFamily("Segoe UI"),
                FontSize = 10.2,
                FontWeight = FontWeights.SemiBold,
                Foreground = new SolidColorBrush(Color.FromArgb(0xA6, 0x9F, 0xC6, 0xFF)),
                HorizontalAlignment = HorizontalAlignment.Right
            });
            root.Children.Add(_footer);

            // 窗口
            var sw = new Window
            {
                WindowStyle = WindowStyle.None,
                AllowsTransparency = true,
                Background = Brushes.Transparent,
                ShowInTaskbar = false,
                Topmost = true,
                ResizeMode = ResizeMode.NoResize,
                ShowActivated = false,
                WindowStartupLocation = WindowStartupLocation.CenterScreen,
                Width = W,
                Height = H,
                Content = root,
                Opacity = 0,
                Title = "KCL PRO"
            };
            _win = sw;
            _closing = false;
            _shownAtUtc = DateTime.UtcNow;

            sw.Loaded += (s, e) => { try { StartIntro(); } catch (Exception ex) { Boot.Log("splash orbit intro: " + ex.Message); try { sw.Opacity = 1; } catch { } } };
            sw.Closed += (s, e) =>
            {
                StopRender();
                if (ReferenceEquals(_win, sw)) { _win = null; }
            };
            sw.Show();
            Boot.Log("kcl splash shown (orbit)");
        }

        private static void StartIntro()
        {
            var sw = _win;
            if (sw == null) return;

            // 背景与星尘
            AnimFade(sw, 0, 1, 260, 0, new CubicEase { EasingMode = EasingMode.EaseOut });
            // 暗晕与星云直接随窗口淡入，不再单独对其做 Opacity 动画（分层窗口下保持稳定可见）
            AnimFade(_starLayer, 0, 1, 900, 120, new CubicEase { EasingMode = EasingMode.EaseOut });
            AnimFade(_orbitLayer, 0, 1, 700, 150, new CubicEase { EasingMode = EasingMode.EaseOut });
            AnimScale(_orbitScale, 0.84, 1.0, 1000, 150, new QuarticEase { EasingMode = EasingMode.EaseOut });

            // 光晕呼吸
            AnimFade(_halo, 0, 0.92, 680, 160, new CubicEase { EasingMode = EasingMode.EaseOut });
            var haloX = new DoubleAnimation(0.9, 1.08, new Duration(TimeSpan.FromMilliseconds(2400)))
            {
                BeginTime = TimeSpan.FromMilliseconds(760),
                AutoReverse = true,
                RepeatBehavior = RepeatBehavior.Forever,
                EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut }
            };
            var haloY = new DoubleAnimation(0.9, 1.08, new Duration(TimeSpan.FromMilliseconds(2400)))
            {
                BeginTime = TimeSpan.FromMilliseconds(760),
                AutoReverse = true,
                RepeatBehavior = RepeatBehavior.Forever,
                EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut }
            };
            _haloScale.BeginAnimation(ScaleTransform.ScaleXProperty, haloX);
            _haloScale.BeginAnimation(ScaleTransform.ScaleYProperty, haloY);

            // 轨道倾角极缓慢摆动
            StartTiltSway("ring1", 5.4, OuterTilt - 1.4, OuterTilt + 1.4);
            StartTiltSway("ring2", 6.6, InnerTilt - 1.8, InnerTilt + 1.8);

            // 徽标入场 + 3D 倾斜呼吸
            AnimFade(_badgeOuter, 0, 1, 380, 70, new CubicEase { EasingMode = EasingMode.EaseOut });
            AnimScale(_badgeScale, 0.54, 1.0, 940, 70, new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.16 });
            var skew = new DoubleAnimation(-5.0, 5.0, new Duration(TimeSpan.FromMilliseconds(2500)))
            {
                BeginTime = TimeSpan.FromMilliseconds(700),
                AutoReverse = true,
                RepeatBehavior = RepeatBehavior.Forever,
                EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut }
            };
            _badgeSkew.BeginAnimation(SkewTransform.AngleXProperty, skew);
            var idleX = new DoubleAnimation(0.985, 1.015, new Duration(TimeSpan.FromMilliseconds(3100)))
            {
                BeginTime = TimeSpan.FromMilliseconds(700),
                AutoReverse = true,
                RepeatBehavior = RepeatBehavior.Forever,
                EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut }
            };
            _badgeIdleScale.BeginAnimation(ScaleTransform.ScaleXProperty, idleX);
            var rot = new DoubleAnimation(-1.5, 1.5, new Duration(TimeSpan.FromMilliseconds(3800)))
            {
                BeginTime = TimeSpan.FromMilliseconds(700),
                AutoReverse = true,
                RepeatBehavior = RepeatBehavior.Forever,
                EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut }
            };
            _badgeRotate.BeginAnimation(RotateTransform.AngleProperty, rot);

            // 标题去模糊浮现
            AnimFade(_titleHost, 0, 1, 360, 480, new CubicEase { EasingMode = EasingMode.EaseOut });
            AnimScale(_titleScale, 1.07, 1.0, 760, 480, new QuarticEase { EasingMode = EasingMode.EaseOut });
            AnimY(_titleMove, 16, 0, 760, 480, new QuarticEase { EasingMode = EasingMode.EaseOut });
            var wb = new DoubleAnimation(11.5, 0.0, new Duration(TimeSpan.FromMilliseconds(820))) { BeginTime = TimeSpan.FromMilliseconds(480), EasingFunction = new QuarticEase { EasingMode = EasingMode.EaseOut } };
            _wordBlur.BeginAnimation(BlurEffect.RadiusProperty, wb);

            AnimFade(_subText, 0, 1, 420, 760, new CubicEase { EasingMode = EasingMode.EaseOut });
            AnimY(_subMove, 8, 0, 520, 760, new QuarticEase { EasingMode = EasingMode.EaseOut });
            var sb = new DoubleAnimation(6.0, 0.0, new Duration(TimeSpan.FromMilliseconds(560))) { BeginTime = TimeSpan.FromMilliseconds(760), EasingFunction = new QuarticEase { EasingMode = EasingMode.EaseOut } };
            _subBlur.BeginAnimation(BlurEffect.RadiusProperty, sb);

            AnimFade(_footer, 0, 1, 420, 960, new CubicEase { EasingMode = EasingMode.EaseOut });

            // 渲染循环
            _watch = Stopwatch.StartNew();
            StartRender();
        }

        private static void StartTiltSway(string key, double halfPeriodSec, double from, double to)
        {
            // 直接在构造时保存的两个 ring 的 RotateTransform 上挂动画：通过 _orbitLayer 子元素查找太绕，这里用 Tag 记录的角度属性另做：
            // 简化：给轨道整体一个细微呼吸（ring 自身的旋转由动画在 BuildRing 之后附加，见 AttachRingSway）
            if (key == "ring1" && _ring1Rot != null)
            {
                var a = new DoubleAnimation(from, to, new Duration(TimeSpan.FromSeconds(halfPeriodSec)))
                {
                    BeginTime = TimeSpan.FromMilliseconds(300), AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever,
                    EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut }
                };
                _ring1Rot.BeginAnimation(RotateTransform.AngleProperty, a);
            }
            else if (key == "ring2" && _ring2Rot != null)
            {
                var a = new DoubleAnimation(from, to, new Duration(TimeSpan.FromSeconds(halfPeriodSec)))
                {
                    BeginTime = TimeSpan.FromMilliseconds(500), AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever,
                    EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut }
                };
                _ring2Rot.BeginAnimation(RotateTransform.AngleProperty, a);
            }
        }

        private static RotateTransform _ring1Rot;
        private static RotateTransform _ring2Rot;
        private static Ellipse _ring1Ellipse;
        private static Ellipse _ring2Ellipse;

        private static Ellipse BuildRing(double a, double b, double thickness, double tilt, bool dashed, byte alpha)
        {
            var ring = new Ellipse
            {
                Width = a * 2,
                Height = b * 2,
                StrokeThickness = thickness,
                Stroke = new LinearGradientBrush
                {
                    StartPoint = new Point(0, 0.5),
                    EndPoint = new Point(1, 0.5),
                    GradientStops =
                    {
                        new GradientStop(Color.FromArgb(0x00, 0xBF, 0xE9, 0xFF), 0.0),
                        new GradientStop(Color.FromArgb(0x88, 0x9F, 0xDC, 0xFF), 0.2),
                        new GradientStop(Color.FromArgb(alpha, 0xFF, 0xFF, 0xFF), 0.5),
                        new GradientStop(Color.FromArgb(0x88, 0x9F, 0xDC, 0xFF), 0.8),
                        new GradientStop(Color.FromArgb(0x00, 0xBF, 0xE9, 0xFF), 1.0)
                    }
                },
                RenderTransformOrigin = new Point(0.5, 0.5)
            };
            if (dashed) ring.StrokeDashArray = new DoubleCollection(new double[] { 1.2, 4.2 });
            var rot = new RotateTransform(tilt);
            ring.RenderTransform = rot;
            Canvas.SetLeft(ring, CX - a);
            Canvas.SetTop(ring, CY - b);
            if (!dashed) { _ring1Rot = rot; _ring1Ellipse = ring; }
            else { _ring2Rot = rot; _ring2Ellipse = ring; }
            return ring;
        }

        private static Ellipse BuildCometDot(double size)
        {
            return new Ellipse
            {
                Width = size,
                Height = size,
                Opacity = 0,
                Fill = new RadialGradientBrush
                {
                    Center = new Point(0.5, 0.5),
                    GradientOrigin = new Point(0.5, 0.5),
                    RadiusX = 0.5,
                    RadiusY = 0.5,
                    GradientStops =
                    {
                        new GradientStop(Color.FromArgb(0xFF, 0xFF, 0xFF, 0xFF), 0.0),
                        new GradientStop(Color.FromArgb(0xD8, 0xB9, 0xE6, 0xFF), 0.26),
                        new GradientStop(Color.FromArgb(0x50, 0x5F, 0xB8, 0xFF), 0.6),
                        new GradientStop(Color.FromArgb(0x00, 0x3B, 0x8C, 0xFF), 1.0)
                    }
                }
            };
        }

        private static void BuildStars()
        {
            var rnd = new Random(20261226);
            _stars = new Ellipse[28];
            _starBase = new double[28];
            _starSpeed = new double[28];
            _starPhase = new double[28];
            for (int i = 0; i < 28; i++)
            {
                double x, y;
                int guard = 0;
                do
                {
                    x = CX + (rnd.NextDouble() - 0.5) * 540;
                    y = CY + (rnd.NextDouble() - 0.5) * 348;
                    guard++;
                } while (guard < 10 && Math.Abs(x - CX) < 34 && Math.Abs(y - CY) < 34);
                double sz = 1.1 + rnd.NextDouble() * rnd.NextDouble() * 3.0;
                byte a = (byte)(90 + rnd.Next(120));
                var dot = new Ellipse
                {
                    Width = sz,
                    Height = sz,
                    Fill = new SolidColorBrush(Color.FromArgb(0xFF, 0xD8, 0xEC, 0xFF)),
                    Opacity = 0
                };
                Canvas.SetLeft(dot, x - sz / 2);
                Canvas.SetTop(dot, y - sz / 2);
                _starLayer.Children.Add(dot);
                _stars[i] = dot;
                _starBase[i] = a / 255.0;
                _starSpeed[i] = 0.0022 + rnd.NextDouble() * 0.0042;
                _starPhase[i] = rnd.NextDouble() * Math.PI * 2;
            }
        }

        private static void StartRender()
        {
            if (_renderingHooked) return;
            _renderingHooked = true;
            CompositionTarget.Rendering += OnRender;
        }

        private static void StopRender()
        {
            if (!_renderingHooked) return;
            _renderingHooked = false;
            try { CompositionTarget.Rendering -= OnRender; } catch { }
        }

        private static void OnRender(object sender, EventArgs e)
        {
            if (_closing || _win == null || _watch == null) return;
            try
            {
                double t = _watch.Elapsed.TotalMilliseconds;

                // 星尘微闪
                for (int i = 0; i < _stars.Length; i++)
                {
                    double tw = 0.55 + 0.45 * Math.Sin(t * _starSpeed[i] + _starPhase[i]);
                    _stars[i].Opacity = _starBase[i] * tw;
                }

                double fadeIn = Clamp01((t - 120) / 520);
                fadeIn = 1 - Math.Pow(1 - fadeIn, 3);

                // 双向彗星
                double thetaOuter = 0.62 + t * (Math.PI * 2 / 1750.0);
                double thetaInner = 2.05 - t * (Math.PI * 2 / 1380.0);
                UpdateComet(_outerComet, _outerSize, _outerAlpha, OuterA, OuterB, OuterTilt, thetaOuter, -0.085, fadeIn);
                UpdateComet(_innerComet, _innerSize, _innerAlpha, InnerA, InnerB, InnerTilt, thetaInner, 0.105, fadeIn * 0.9);

                // 光环扫过时点亮徽标边缘
                double outerProx = Math.Pow(Math.Abs(Math.Sin(thetaOuter)), 8);
                double innerProx = Math.Pow(Math.Abs(Math.Sin(thetaInner)), 8);
                double prox = Math.Max(outerProx, innerProx * 0.75);
                _rimGlow.Opacity = (0.10 + 0.82 * prox) * fadeIn;

                // 进度环
                double raw = Clamp01((t - 420) / 1500);
                double eased = 1 - Math.Pow(1 - raw, 2.6);
                UpdateProgress(eased);

                // 状态文字
                int pct = (int)Math.Round(eased * 100);
                if (_statusText != null)
                    _statusText.Text = "正在唤醒液态玻璃…  " + pct + "%";
            }
            catch { }
        }

        private static void UpdateComet(Ellipse[] dots, double[] sizes, double[] alphas, double a, double b, double tiltDeg, double theta, double step, double fade)
        {
            double tr = tiltDeg * Math.PI / 180.0;
            double cosT = Math.Cos(tr), sinT = Math.Sin(tr);
            for (int i = 0; i < dots.Length; i++)
            {
                double th = theta - i * -step;
                double lx = a * Math.Cos(th);
                double ly = b * Math.Sin(th);
                double x = CX + lx * cosT - ly * sinT;
                double y = CY + lx * sinT + ly * cosT;
                double sz = sizes[i];
                var d = dots[i];
                Canvas.SetLeft(d, x - sz / 2);
                Canvas.SetTop(d, y - sz / 2);
                d.Opacity = fade * alphas[Math.Min(i, alphas.Length - 1)];
            }
        }

        private static void UpdateProgress(double eased)
        {
            if (_progressPath == null) return;
            if (eased <= 0.0015)
            {
                _progressPath.Data = null;
                _tipDot.Visibility = Visibility.Collapsed;
                return;
            }
            double sweep = 360.0 * eased;
            if (eased >= 0.998)
                _progressPath.Data = new EllipseGeometry(new Point(CX, CY), ProgressR, ProgressR);
            else
                _progressPath.Data = BuildArc(CX, CY, ProgressR, -90.0, sweep);
            _tipDot.Visibility = Visibility.Visible;
            double endRad = (-90.0 + sweep) * Math.PI / 180.0;
            double tx = CX + ProgressR * Math.Cos(endRad);
            double ty = CY + ProgressR * Math.Sin(endRad);
            Canvas.SetLeft(_tipDot, tx - _tipDot.Width / 2);
            Canvas.SetTop(_tipDot, ty - _tipDot.Height / 2);
        }

        private static Geometry BuildArc(double cx, double cy, double r, double startDeg, double sweepDeg)
        {
            double s = startDeg * Math.PI / 180.0;
            double e = (startDeg + sweepDeg) * Math.PI / 180.0;
            Point p0 = new Point(cx + r * Math.Cos(s), cy + r * Math.Sin(s));
            Point p1 = new Point(cx + r * Math.Cos(e), cy + r * Math.Sin(e));
            var geo = new StreamGeometry();
            using (var ctx = geo.Open())
            {
                ctx.BeginFigure(p0, false, false);
                ctx.ArcTo(p1, new Size(r, r), 0, sweepDeg > 180.0, SweepDirection.Clockwise, true, false);
            }
            geo.Freeze();
            return geo;
        }

        private static double Clamp01(double v) { return v < 0 ? 0 : (v > 1 ? 1 : v); }

        private static void AnimChildFade(int childIndex, double to, int ms, int delay)
        {
            try
            {
                if (_root != null && childIndex < _root.Children.Count)
                    AnimFade(_root.Children[childIndex], 0, to, ms, delay, new CubicEase { EasingMode = EasingMode.EaseOut });
            }
            catch { }
        }

        private static void AnimFade(UIElement el, double from, double to, int ms, int delay, IEasingFunction ease)
        {
            if (el == null) return;
            var da = new DoubleAnimation(from, to, new Duration(TimeSpan.FromMilliseconds(ms)))
            {
                BeginTime = TimeSpan.FromMilliseconds(delay),
                EasingFunction = ease ?? new CubicEase { EasingMode = EasingMode.EaseOut }
            };
            el.BeginAnimation(UIElement.OpacityProperty, da);
        }

        private static void AnimScale(ScaleTransform st, double from, double to, int ms, int delay, IEasingFunction ease)
        {
            if (st == null) return;
            var ef = ease ?? new CubicEase { EasingMode = EasingMode.EaseOut };
            var sx = new DoubleAnimation(from, to, new Duration(TimeSpan.FromMilliseconds(ms)))
            {
                BeginTime = TimeSpan.FromMilliseconds(delay),
                EasingFunction = ef
            };
            var sy = new DoubleAnimation(from, to, new Duration(TimeSpan.FromMilliseconds(ms)))
            {
                BeginTime = TimeSpan.FromMilliseconds(delay),
                EasingFunction = ef
            };
            st.BeginAnimation(ScaleTransform.ScaleXProperty, sx);
            st.BeginAnimation(ScaleTransform.ScaleYProperty, sy);
        }

        private static void AnimY(TranslateTransform tt, double from, double to, int ms, int delay, IEasingFunction ease)
        {
            if (tt == null) return;
            var da = new DoubleAnimation(from, to, new Duration(TimeSpan.FromMilliseconds(ms)))
            {
                BeginTime = TimeSpan.FromMilliseconds(delay),
                EasingFunction = ease ?? new CubicEase { EasingMode = EasingMode.EaseOut }
            };
            tt.BeginAnimation(TranslateTransform.YProperty, da);
        }

        /// <summary>收尾：星轨与进度环收紧成一个点，徽标放大淡出，标题与窗体随之淡出。</summary>
        public static void BeginClose(Action onClosed)
        {
            var sw = _win;
            if (sw == null) { if (onClosed != null) onClosed(); return; }
            if (_closing) { _onClosed = onClosed; return; }
            _closing = true;
            _onClosed = onClosed;
            StopRender();

            try
            {
                // 1) 星轨 / 进度环整体向中心收紧
                var easeIn = new CubicEase { EasingMode = EasingMode.EaseIn };
                var colX = new DoubleAnimation(1.0, 0.03, new Duration(TimeSpan.FromMilliseconds(430))) { EasingFunction = easeIn };
                var colY = new DoubleAnimation(1.0, 0.03, new Duration(TimeSpan.FromMilliseconds(430))) { EasingFunction = easeIn };
                _orbitScale.BeginAnimation(ScaleTransform.ScaleXProperty, colX);
                _orbitScale.BeginAnimation(ScaleTransform.ScaleYProperty, colY);
                var orbFade = new DoubleAnimation(1.0, 0.0, new Duration(TimeSpan.FromMilliseconds(360)))
                {
                    BeginTime = TimeSpan.FromMilliseconds(80),
                    EasingFunction = new CubicEase { EasingMode = EasingMode.EaseIn }
                };
                _orbitLayer.BeginAnimation(UIElement.OpacityProperty, orbFade);
                _halo.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0.9, 0.0, new Duration(TimeSpan.FromMilliseconds(320))) { EasingFunction = easeIn });

                // 2) 徽标放大淡出
                var grow = new QuarticEase { EasingMode = EasingMode.EaseOut };
                var growX = new DoubleAnimation(1.0, 1.46, new Duration(TimeSpan.FromMilliseconds(480))) { BeginTime = TimeSpan.FromMilliseconds(30), EasingFunction = grow };
                var growY = new DoubleAnimation(1.0, 1.46, new Duration(TimeSpan.FromMilliseconds(480))) { BeginTime = TimeSpan.FromMilliseconds(30), EasingFunction = grow };
                _badgeScale.BeginAnimation(ScaleTransform.ScaleXProperty, growX);
                _badgeScale.BeginAnimation(ScaleTransform.ScaleYProperty, growY);
                var badgeFade = new DoubleAnimation(1.0, 0.0, new Duration(TimeSpan.FromMilliseconds(430)))
                {
                    BeginTime = TimeSpan.FromMilliseconds(90),
                    EasingFunction = new CubicEase { EasingMode = EasingMode.EaseIn }
                };
                _badgeOuter.BeginAnimation(UIElement.OpacityProperty, badgeFade);

                // 3) 文案淡出并上移
                if (_titleHost != null)
                    _titleHost.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(1.0, 0.0, new Duration(TimeSpan.FromMilliseconds(230))) { EasingFunction = easeIn });
                if (_titleMove != null)
                    _titleMove.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(0.0, -12.0, new Duration(TimeSpan.FromMilliseconds(300))) { EasingFunction = easeIn });
                if (_footer != null)
                    _footer.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(1.0, 0.0, new Duration(TimeSpan.FromMilliseconds(200))) { EasingFunction = easeIn });
                if (_starLayer != null)
                    _starLayer.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(1.0, 0.0, new Duration(TimeSpan.FromMilliseconds(300))) { EasingFunction = easeIn });

                // 4) 窗体淡出后关闭
                var fade = new DoubleAnimation(sw.Opacity, 0.0, new Duration(TimeSpan.FromMilliseconds(420)))
                {
                    BeginTime = TimeSpan.FromMilliseconds(170),
                    EasingFunction = new CubicEase { EasingMode = EasingMode.EaseIn }
                };
                fade.Completed += (s, e) => FinishClose(sw);
                sw.BeginAnimation(UIElement.OpacityProperty, fade);

                // 安全兜底
                var guard = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(1400) };
                guard.Tick += (s, e) => { guard.Stop(); if (_win != null) FinishClose(sw); };
                guard.Start();
            }
            catch (Exception ex)
            {
                Boot.Log("splash orbit close: " + ex.Message);
                FinishClose(sw);
            }
        }

        private static void FinishClose(Window sw)
        {
            try
            {
                var cb = _onClosed;
                _onClosed = null;
                if (ReferenceEquals(_win, sw))
                {
                    _win = null;
                    try { sw.Close(); } catch { }
                    Boot.Log("kcl splash closed");
                }
                if (cb != null) { try { cb(); } catch { } }
            }
            catch { }
        }
    }
}