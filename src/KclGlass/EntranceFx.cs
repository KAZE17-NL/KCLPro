using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace KclGlass
{
    /// <summary>
    /// KCL Pro startup entrance: main window glides in from the right with a blurred
    /// liquid-glass trail on its left edge; after arrival the home update-log cards
    /// sweep in through a vertical clip with a thin neon scanline.
    /// </summary>
    internal static class EntranceFx
    {
        private const double SlideDistanceMax = 720.0;
        private const double SlideMinRoom = 200.0;
        private const int SlideMs = 680;
        private const double TrailWidth = 300.0;
        private const double TrailOverlap = 10.0;
        private const int SweepDelayBase = 190;
        private const int SweepInterval = 72;
        private const int SweepMs = 560;
        private const double StagedOffsetY = 26.0;

        private static Window _main;
        private static Window _hooksHost;
        private static Window _trail;
        private static DispatcherTimer _trailTimer;
        private static double _finalLeft;
        private static double _slideDistance = SlideDistanceMax;
        private static bool _prepared;
        private static bool _started;

        private sealed class Staged
        {
            public FrameworkElement Element;
            public TranslateTransform Move;
            public RectangleGeometry Clip;
            public double Width;
            public double Height;
        }

        private static readonly List<Staged> _staged = new List<Staged>();

        private sealed class TrailStrip
        {
            public Border Strip;
            public TranslateTransform Move;
            public double Lag;
            public double Target;
            public int Index;
        }

        private static readonly List<TrailStrip> _trailStrips = new List<TrailStrip>();
        private static Rectangle _scanline;
        private static Panel _scanlineHost;
        private static TranslateTransform _scanlineMove;
        private static double _scanlineTravel;

        public static void Prepare(Window main)
        {
            if (main == null)
            {
                return;
            }
            try
            {
                CloseTrail();
                ClearStaged(false);
                RemoveScanline();
                _main = main;
                _finalLeft = main.Left;
                double winW = main.ActualWidth > 80.0 ? main.ActualWidth : main.Width;
                double room = SystemParameters.PrimaryScreenWidth - (_finalLeft + winW) - 16.0;
                // 起始位置必须整窗留在屏幕内：窗口超出屏幕右侧的部分不会被合成器绘制，滑入时会出现一整块灰色空白。
                _slideDistance = Math.Max(SlideMinRoom, Math.Min(SlideDistanceMax, room));
                _prepared = true;
                _started = false;
                main.Left = _finalLeft + _slideDistance;
                HookMain(main);
                PrepareLogBoard(main);
                double h = main.ActualHeight > 80.0 ? main.ActualHeight : main.Height;
                Boot.Log("entrance: prepared finalX=" + _finalLeft.ToString("F0") + " startX=" + main.Left.ToString("F0") +
                         " slide=" + _slideDistance.ToString("F0") + " staged=" + _staged.Count + " h=" + h.ToString("F0"));
            }
            catch (Exception ex)
            {
                Boot.Log("entrance prepare: " + ex.Message);
            }
        }

        public static void Start(Window main)
        {
            if (main == null)
            {
                return;
            }
            try
            {
                if (!_prepared || !ReferenceEquals(main, _main))
                {
                    _main = main;
                    _prepared = false;
                }
                _started = true;
                if (_prepared && main.WindowState == WindowState.Normal)
                {
                    if (_trail == null)
                    {
                        CreateTrailWindow(main);
                    }
                    if (_trail != null)
                    {
                        UpdateTrailPosition();
                        try
                        {
                            _trail.Opacity = 1.0;
                        }
                        catch
                        {
                        }
                    }
                    main.BeginAnimation(Window.LeftProperty, null);
                    main.Left = _finalLeft + _slideDistance;
                    var slide = new DoubleAnimation(_finalLeft + _slideDistance, _finalLeft,
                        new Duration(TimeSpan.FromMilliseconds(SlideMs)))
                    {
                        EasingFunction = new QuarticEase { EasingMode = EasingMode.EaseOut },
                        FillBehavior = FillBehavior.HoldEnd
                    };
                    Timeline.SetDesiredFrameRate(slide, 60);
                    slide.Completed += delegate
                    {
                        try
                        {
                            main.BeginAnimation(Window.LeftProperty, null);
                            main.Left = _finalLeft;
                        }
                        catch
                        {
                        }
                    };
                    main.BeginAnimation(Window.LeftProperty, slide);
                    StartTrailAnimations();
                }
                StartLogBoard();
                Boot.Log("entrance: started slide=" + (_prepared ? _slideDistance.ToString("F0") : "none") + " sweep=" + _staged.Count);
            }
            catch (Exception ex)
            {
                Boot.Log("entrance start: " + ex.Message);
            }
        }

        public static void RestoreImmediately(Window main)
        {
            try
            {
                if (main != null)
                {
                    main.BeginAnimation(Window.LeftProperty, null);
                    if (_prepared && ReferenceEquals(main, _main))
                    {
                        main.Left = _finalLeft;
                    }
                }
                ClearStaged(true);
                RemoveScanline();
                CloseTrail();
                _prepared = false;
                _started = false;
            }
            catch
            {
            }
        }

        private static void HookMain(Window main)
        {
            if (ReferenceEquals(_hooksHost, main))
            {
                return;
            }
            if (_hooksHost != null)
            {
                try
                {
                    _hooksHost.LocationChanged -= OnMainLocationChanged;
                    _hooksHost.SizeChanged -= OnMainSizeChanged;
                    _hooksHost.Closed -= OnMainClosed;
                    _hooksHost.StateChanged -= OnMainStateChanged;
                }
                catch
                {
                }
            }
            main.LocationChanged += OnMainLocationChanged;
            main.SizeChanged += OnMainSizeChanged;
            main.Closed += OnMainClosed;
            main.StateChanged += OnMainStateChanged;
            _hooksHost = main;
        }

        private static void OnMainLocationChanged(object sender, EventArgs e)
        {
            UpdateTrailPosition();
        }

        private static void OnMainSizeChanged(object sender, SizeChangedEventArgs e)
        {
            UpdateTrailPosition();
        }

        private static void OnMainStateChanged(object sender, EventArgs e)
        {
            if (_main != null && _main.WindowState != WindowState.Normal)
            {
                CloseTrail();
            }
        }

        private static void OnMainClosed(object sender, EventArgs e)
        {
            CloseTrail();
        }

        // ------------------------------------------------------------------ home log sweep

        private static void PrepareLogBoard(Window main)
        {
            try
            {
                FrameworkElement board = FindTagged(main, "KCL_UPDATE_LOG_BOARD");
                if (board == null)
                {
                    Boot.Log("entrance: log board not found");
                    return;
                }
                var host = board as Panel;
                Panel wrap = null;
                if (host != null)
                {
                    foreach (UIElement u in host.Children)
                    {
                        var sp = u as StackPanel;
                        if (sp != null)
                        {
                            wrap = sp;
                            break;
                        }
                    }
                }
                if (wrap == null)
                {
                    Boot.Log("entrance: log wrap not found");
                    return;
                }
                foreach (UIElement u in wrap.Children)
                {
                    var fe = u as FrameworkElement;
                    if (fe == null || fe.Visibility != Visibility.Visible)
                    {
                        continue;
                    }
                    if (fe.ActualWidth <= 1.0 || fe.ActualHeight <= 1.0)
                    {
                        continue;
                    }
                    fe.Opacity = 0.0;
                    TranslateTransform move = fe.RenderTransform as TranslateTransform;
                    if (move == null || move.IsFrozen)
                    {
                        move = new TranslateTransform(0.0, StagedOffsetY);
                        fe.RenderTransform = move;
                    }
                    else
                    {
                        move.X = 0.0;
                        move.Y = StagedOffsetY;
                    }
                    var clip = new RectangleGeometry(new Rect(0.0, 0.0, fe.ActualWidth, 0.0));
                    fe.Clip = clip;
                    _staged.Add(new Staged
                    {
                        Element = fe,
                        Move = move,
                        Clip = clip,
                        Width = fe.ActualWidth,
                        Height = fe.ActualHeight
                    });
                }
                if (host != null)
                {
                    var line = new Rectangle
                    {
                        Height = 2.0,
                        HorizontalAlignment = HorizontalAlignment.Stretch,
                        VerticalAlignment = VerticalAlignment.Top,
                        Margin = new Thickness(8.0, 0.0, 12.0, 0.0),
                        RadiusX = 1.0,
                        RadiusY = 1.0,
                        IsHitTestVisible = false,
                        Opacity = 0.0,
                        Fill = MakeScanBrush()
                    };
                    _scanlineMove = new TranslateTransform(0.0, -8.0);
                    line.RenderTransform = _scanlineMove;
                    _scanline = line;
                    _scanlineHost = host;
                    _scanlineTravel = Math.Max(220.0, Math.Min(board.ActualHeight - 10.0, 640.0));
                    host.Children.Add(line);
                }
            }
            catch (Exception ex)
            {
                Boot.Log("entrance log prepare: " + ex.Message);
            }
        }

        private static void StartLogBoard()
        {
            for (int i = 0; i < _staged.Count; i++)
            {
                Staged entry = _staged[i];
                FrameworkElement el = entry.Element;
                TranslateTransform move = entry.Move;
                RectangleGeometry clip = entry.Clip;
                double w = entry.Width;
                double h = entry.Height;
                int delay = SweepDelayBase + i * SweepInterval;
                try
                {
                    var fade = new DoubleAnimation(0.0, 1.0, new Duration(TimeSpan.FromMilliseconds(380)))
                    {
                        BeginTime = TimeSpan.FromMilliseconds(delay),
                        EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
                    };
                    el.BeginAnimation(UIElement.OpacityProperty, fade);
                    var slideY = new DoubleAnimation(StagedOffsetY, 0.0, new Duration(TimeSpan.FromMilliseconds(SweepMs)))
                    {
                        BeginTime = TimeSpan.FromMilliseconds(delay),
                        EasingFunction = new QuarticEase { EasingMode = EasingMode.EaseOut }
                    };
                    Timeline.SetDesiredFrameRate(slideY, 60);
                    move.BeginAnimation(TranslateTransform.YProperty, slideY);
                    if (clip != null)
                    {
                        var reveal = new RectAnimation(new Rect(0.0, 0.0, w, 0.0), new Rect(0.0, 0.0, w, h),
                            new Duration(TimeSpan.FromMilliseconds(SweepMs)))
                        {
                            BeginTime = TimeSpan.FromMilliseconds(delay),
                            EasingFunction = new QuarticEase { EasingMode = EasingMode.EaseOut }
                        };
                        Timeline.SetDesiredFrameRate(reveal, 60);
                        clip.BeginAnimation(RectangleGeometry.RectProperty, reveal);
                    }
                    var timer = new DispatcherTimer(DispatcherPriority.Background)
                    {
                        Interval = TimeSpan.FromMilliseconds(delay + SweepMs + 60)
                    };
                    timer.Tick += delegate
                    {
                        timer.Stop();
                        try
                        {
                            el.BeginAnimation(UIElement.OpacityProperty, null);
                            el.Opacity = 1.0;
                            move.BeginAnimation(TranslateTransform.YProperty, null);
                            move.Y = 0.0;
                            if (clip != null)
                            {
                                clip.BeginAnimation(RectangleGeometry.RectProperty, null);
                                if (ReferenceEquals(el.Clip, clip))
                                {
                                    el.Clip = null;
                                }
                            }
                        }
                        catch
                        {
                        }
                    };
                    timer.Start();
                }
                catch (Exception ex)
                {
                    Boot.Log("entrance sweep item " + i + ": " + ex.Message);
                }
            }
            StartScanline();
        }

        private static void StartScanline()
        {
            Rectangle line = _scanline;
            Panel host = _scanlineHost;
            TranslateTransform move = _scanlineMove;
            if (line == null || host == null || move == null)
            {
                return;
            }
            try
            {
                double travel = _scanlineTravel;
                var slideY = new DoubleAnimation(-8.0, travel, new Duration(TimeSpan.FromMilliseconds(620)))
                {
                    BeginTime = TimeSpan.FromMilliseconds(170),
                    EasingFunction = new QuarticEase { EasingMode = EasingMode.EaseOut }
                };
                Timeline.SetDesiredFrameRate(slideY, 60);
                move.BeginAnimation(TranslateTransform.YProperty, slideY);
                var fade = new DoubleAnimationUsingKeyFrames
                {
                    Duration = new Duration(TimeSpan.FromMilliseconds(980)),
                    BeginTime = TimeSpan.FromMilliseconds(170)
                };
                fade.KeyFrames.Add(new EasingDoubleKeyFrame(0.0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(0))));
                fade.KeyFrames.Add(new EasingDoubleKeyFrame(0.82, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(150)),
                    new QuadraticEase { EasingMode = EasingMode.EaseOut }));
                fade.KeyFrames.Add(new DiscreteDoubleKeyFrame(0.64, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(360))));
                fade.KeyFrames.Add(new EasingDoubleKeyFrame(0.0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(900)),
                    new CubicEase { EasingMode = EasingMode.EaseIn }));
                fade.Completed += delegate
                {
                    try
                    {
                        if (host != null && ReferenceEquals(_scanlineHost, host))
                        {
                            host.Children.Remove(line);
                            _scanline = null;
                            _scanlineHost = null;
                            _scanlineMove = null;
                        }
                    }
                    catch
                    {
                    }
                };
                line.BeginAnimation(UIElement.OpacityProperty, fade);
            }
            catch (Exception ex)
            {
                Boot.Log("entrance scanline: " + ex.Message);
            }
        }

        private static void ClearStaged(bool restore)
        {
            if (restore)
            {
                foreach (Staged s in _staged)
                {
                    try
                    {
                        if (s.Element != null)
                        {
                            s.Element.BeginAnimation(UIElement.OpacityProperty, null);
                            s.Element.Opacity = 1.0;
                            if (ReferenceEquals(s.Element.Clip, s.Clip))
                            {
                                s.Element.Clip = null;
                            }
                        }
                        if (s.Clip != null)
                        {
                            s.Clip.BeginAnimation(RectangleGeometry.RectProperty, null);
                        }
                        if (s.Move != null)
                        {
                            s.Move.BeginAnimation(TranslateTransform.YProperty, null);
                            s.Move.Y = 0.0;
                        }
                    }
                    catch
                    {
                    }
                }
            }
            _staged.Clear();
        }

        private static void RemoveScanline()
        {
            try
            {
                if (_scanline != null && _scanlineHost != null)
                {
                    _scanlineHost.Children.Remove(_scanline);
                }
            }
            catch
            {
            }
            _scanline = null;
            _scanlineHost = null;
            _scanlineMove = null;
        }

        private static FrameworkElement FindTagged(DependencyObject root, string tag)
        {
            if (root == null)
            {
                return null;
            }
            var fe = root as FrameworkElement;
            if (fe != null && string.Equals(fe.Tag as string, tag, StringComparison.Ordinal))
            {
                return fe;
            }
            int count = 0;
            try
            {
                count = VisualTreeHelper.GetChildrenCount(root);
            }
            catch
            {
            }
            for (int i = 0; i < count; i++)
            {
                DependencyObject child = null;
                try
                {
                    child = VisualTreeHelper.GetChild(root, i);
                }
                catch
                {
                }
                FrameworkElement found = FindTagged(child, tag);
                if (found != null)
                {
                    return found;
                }
            }
            return null;
        }

        private static Brush MakeScanBrush()
        {
            var brush = new LinearGradientBrush
            {
                StartPoint = new Point(0.0, 0.5),
                EndPoint = new Point(1.0, 0.5)
            };
            brush.GradientStops.Add(new GradientStop(Color.FromArgb(0x00, 0xB8, 0xF2, 0xFF), 0.0));
            brush.GradientStops.Add(new GradientStop(Color.FromArgb(0xB0, 0xC6, 0xF4, 0xFF), 0.28));
            brush.GradientStops.Add(new GradientStop(Color.FromArgb(0xFF, 0xFF, 0xFF, 0xFF), 0.55));
            brush.GradientStops.Add(new GradientStop(Color.FromArgb(0xA0, 0xE9, 0xC8, 0xFF), 0.8));
            brush.GradientStops.Add(new GradientStop(Color.FromArgb(0x00, 0xF2, 0xB8, 0xFF), 1.0));
            return brush;
        }

        private static Brush MakeTrailBrush(double layer, int index)
        {
            var brush = new LinearGradientBrush
            {
                StartPoint = new Point(0.0, 0.0),
                EndPoint = new Point(1.0, 1.0)
            };
            Color top;
            Color mid;
            Color bottom;
            if (index == 0)
            {
                top = Color.FromArgb(0xEE, 0xDF, 0xF7, 0xFF);
                mid = Color.FromArgb(0xAA, 0xFF, 0xEA, 0xFB);
                bottom = Color.FromArgb(0xD0, 0x9E, 0xE0, 0xFF);
            }
            else if (index == 1)
            {
                top = Color.FromArgb(0xE0, 0xC2, 0xEF, 0xFF);
                mid = Color.FromArgb(0x96, 0xF2, 0xD4, 0xFF);
                bottom = Color.FromArgb(0xBC, 0x9F, 0xCF, 0xFF);
            }
            else
            {
                top = Color.FromArgb(0xD0, 0xF0, 0xE4, 0xFF);
                mid = Color.FromArgb(0x8A, 0xF6, 0xC4, 0xF4);
                bottom = Color.FromArgb(0xA8, 0xC4, 0xB8, 0xFF);
            }
            brush.GradientStops.Add(new GradientStop(top, 0.0));
            brush.GradientStops.Add(new GradientStop(mid, 0.5));
            brush.GradientStops.Add(new GradientStop(bottom, 1.0));
            return brush;
        }

        // ------------------------------------------------------------------ blurred glass trail window

        public static void PrewarmTrail(Window main)
        {
            if (main == null)
            {
                return;
            }
            if (_trail != null)
            {
                UpdateTrailPosition();
                return;
            }
            CreateTrailWindow(main);
        }

        private static void CreateTrailWindow(Window main)
        {
            CloseTrail();
            double h = main.ActualHeight > 80.0 ? main.ActualHeight : (main.Height > 80.0 ? main.Height : 681.0);
            var trail = new Window
            {
                WindowStyle = WindowStyle.None,
                AllowsTransparency = true,
                Background = Brushes.Transparent,
                ShowInTaskbar = false,
                ShowActivated = false,
                Focusable = false,
                IsHitTestVisible = false,
                ResizeMode = ResizeMode.NoResize,
                Topmost = false,
                Left = main.Left - TrailWidth + TrailOverlap,
                Top = main.Top,
                Width = TrailWidth,
                Height = h,
                Opacity = 0.0
            };
            // 不能设置 Owner：主窗显示前 Owner 处于隐藏状态，Windows 会把归属它的拖影窗一起强制隐藏，导致拖影完全不显示。
            // 拖影窗在 Start 前以 Opacity=0 预热显示，主窗随后 ShowWindow/SetForegroundWindow 会压在其上方。
            trail.SourceInitialized += delegate
            {
                try
                {
                    IntPtr hwnd = new WindowInteropHelper(trail).Handle;
                    if (hwnd != IntPtr.Zero)
                    {
                        int ex = GetWindowLong(hwnd, -20);
                        SetWindowLong(hwnd, -20, ex | 0x00000020 | 0x00000080 | 0x08000000);
                    }
                }
                catch
                {
                }
            };
            var grid = new Grid { IsHitTestVisible = false, ClipToBounds = false };
            int[] widths = { 30, 24, 18 };
            double[] lags = { 56.0, 94.0, 132.0 };
            double[] targets = { 0.62, 0.46, 0.34 };
            double[] blurs = { 4.5, 6.5, 8.5 };
            double[] rightMargins = { 2.0, 24.0, 44.0 };
            double[] topMargins = { 6.0, 9.0, 12.0 };
            for (int i = 0; i < 3; i++)
            {
                var strip = new Border
                {
                    Width = widths[i],
                    HorizontalAlignment = HorizontalAlignment.Right,
                    VerticalAlignment = VerticalAlignment.Stretch,
                    Margin = new Thickness(0.0, topMargins[i], rightMargins[i], topMargins[i]),
                    CornerRadius = new CornerRadius(widths[i] * 0.5),
                    Background = MakeTrailBrush(targets[i], i),
                    IsHitTestVisible = false,
                    Opacity = 0.0
                };
                strip.Effect = new BlurEffect
                {
                    Radius = blurs[i],
                    RenderingBias = RenderingBias.Performance
                };
                var move = new TranslateTransform(-lags[i], 0.0);
                strip.RenderTransform = move;
                grid.Children.Add(strip);
                _trailStrips.Add(new TrailStrip
                {
                    Strip = strip,
                    Move = move,
                    Lag = lags[i],
                    Target = targets[i],
                    Index = i
                });
            }
            trail.Content = grid;
            trail.Closed += delegate
            {
                if (ReferenceEquals(_trail, trail))
                {
                    _trail = null;
                }
                _trailStrips.Clear();
            };
            try
            {
                trail.Show();
            }
            catch (Exception ex)
            {
                Boot.Log("entrance trail show: " + ex.Message);
                _trailStrips.Clear();
                return;
            }
            _trail = trail;
            UpdateTrailPosition();
            Boot.Log("entrance: trail warmed");
        }

        private static void StartTrailAnimations()
        {
            for (int i = 0; i < _trailStrips.Count; i++)
            {
                TrailStrip item = _trailStrips[i];
                try
                {
                    int durX = 760 + i * 80;
                    var slideX = new DoubleAnimation(-item.Lag, 0.0, new Duration(TimeSpan.FromMilliseconds(durX)))
                    {
                        EasingFunction = new QuarticEase { EasingMode = EasingMode.EaseOut }
                    };
                    Timeline.SetDesiredFrameRate(slideX, 60);
                    item.Move.BeginAnimation(TranslateTransform.XProperty, slideX);
                    var fade = new DoubleAnimationUsingKeyFrames
                    {
                        Duration = new Duration(TimeSpan.FromMilliseconds(840 + i * 60))
                    };
                    fade.KeyFrames.Add(new EasingDoubleKeyFrame(0.0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(0))));
                    fade.KeyFrames.Add(new EasingDoubleKeyFrame(item.Target, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(90)),
                        new QuadraticEase { EasingMode = EasingMode.EaseOut }));
                    fade.KeyFrames.Add(new DiscreteDoubleKeyFrame(item.Target, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(310 + i * 45))));
                    fade.KeyFrames.Add(new EasingDoubleKeyFrame(0.0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(780 + i * 60)),
                        new QuarticEase { EasingMode = EasingMode.EaseOut }));
                    item.Strip.BeginAnimation(UIElement.OpacityProperty, fade);
                }
                catch (Exception ex)
                {
                    Boot.Log("entrance trail anim " + i + ": " + ex.Message);
                }
            }
            if (_trail != null)
            {
                var timer = new DispatcherTimer(DispatcherPriority.Background)
                {
                    Interval = TimeSpan.FromMilliseconds(1150)
                };
                _trailTimer = timer;
                timer.Tick += delegate
                {
                    timer.Stop();
                    if (ReferenceEquals(_trailTimer, timer))
                    {
                        _trailTimer = null;
                        CloseTrail();
                    }
                };
                timer.Start();
            }
        }

        private static void UpdateTrailPosition()
        {
            Window trail = _trail;
            Window main = _main;
            if (trail == null || main == null)
            {
                return;
            }
            try
            {
                if (main.WindowState != WindowState.Normal)
                {
                    CloseTrail();
                    return;
                }
                double h = main.ActualHeight > 80.0 ? main.ActualHeight : trail.Height;
                trail.Left = main.Left - TrailWidth + TrailOverlap;
                trail.Top = main.Top;
                if (Math.Abs(trail.Height - h) > 0.5)
                {
                    trail.Height = h;
                }
            }
            catch
            {
            }
        }

        private static void CloseTrail()
        {
            try
            {
                if (_trailTimer != null)
                {
                    _trailTimer.Stop();
                    _trailTimer = null;
                }
            }
            catch
            {
            }
            try
            {
                Window trail = _trail;
                _trail = null;
                if (trail != null)
                {
                    trail.Close();
                }
            }
            catch
            {
            }
            _trailStrips.Clear();
        }

        [DllImport("user32.dll")]
        private static extern int GetWindowLong(IntPtr hWnd, int nIndex);

        [DllImport("user32.dll")]
        private static extern int SetWindowLong(IntPtr hWnd, int nIndex, int dwNewLong);
    }
}