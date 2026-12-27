using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace KclGlass
{
    /// <summary>KCL 全局动效：弹簧/缓动入场、按压反馈、平滑滚动、Toast、模态过渡。</summary>
    internal static class KclMotion
    {
        private static bool _installed;
        private static readonly ConditionalWeakTable<FrameworkElement, TransformGroup> TransformGroups = new ConditionalWeakTable<FrameworkElement, TransformGroup>();
        private static readonly ConditionalWeakTable<FrameworkElement, object> Enhanced = new ConditionalWeakTable<FrameworkElement, object>();
        private static readonly ConditionalWeakTable<ScrollViewer, ScrollAnim> ScrollAnims = new ConditionalWeakTable<ScrollViewer, ScrollAnim>();

        private sealed class ScrollAnim
        {
            public DispatcherTimer Timer;
            public double From, To, StartMs;
            public bool Active;
        }

        public static bool Enabled
        {
            get { return !KclStore.GetBool("DisableAnimations", false) && KclStore.GetInt("AnimSpeed", 10) < 29; }
        }

        public static double SpeedFactor
        {
            get
            {
                int s = KclStore.GetInt("AnimSpeed", 10); // 0..29, 29 = 关闭
                if (s >= 29) return 0.0;
                return 0.55 + s * 0.045;
            }
        }

        private static int Dur(int ms)
        {
            double f = SpeedFactor;
            if (f <= 0) return 0;
            return Math.Max(1, (int)Math.Round(ms * f));
        }

        // ------------------------------------------------------------------ 全局安装

        public static void InstallGlobal()
        {
            if (_installed) return;
            _installed = true;
            try
            {
                EventManager.RegisterClassHandler(typeof(ScrollViewer), UIElement.PreviewMouseWheelEvent,
                    new MouseWheelEventHandler(OnPreviewMouseWheel), true);
            }
            catch (Exception ex) { try { Boot.Log("motion wheel: " + ex.Message); } catch { } }
        }

        private static ScrollViewer FindScrollViewer(DependencyObject d)
        {
            while (d != null)
            {
                var sv = d as ScrollViewer;
                if (sv != null) return sv;
                try { d = VisualTreeHelper.GetParent(d); } catch { d = null; }
            }
            return null;
        }

        private static void OnPreviewMouseWheel(object sender, MouseWheelEventArgs e)
        {
            if (!Enabled || e.Handled) return;
            try
            {
                var sv = sender as ScrollViewer ?? FindScrollViewer(sender as DependencyObject);
                if (sv == null) return;
                if (sv.VerticalScrollBarVisibility == ScrollBarVisibility.Disabled && sv.ScrollableHeight <= 0) return;
                if (e.Delta == 0) return;
                e.Handled = true;
                double step = Math.Max(56.0, Math.Min(190.0, sv.ViewportHeight * 0.16));
                double delta = e.Delta > 0 ? -step : step;
                StartSmoothScroll(sv, sv.VerticalOffset + delta);
            }
            catch { }
        }

        public static void StartSmoothScroll(ScrollViewer sv, double to)
        {
            if (sv == null) return;
            to = Math.Max(0, Math.Min(sv.ScrollableHeight, to));
            var anim = ScrollAnims.GetOrCreateValue(sv);
            anim.From = sv.VerticalOffset;
            anim.To = to;
            if (Math.Abs(anim.To - anim.From) < 0.5) return;
            if (!Enabled)
            {
                sv.ScrollToVerticalOffset(anim.To);
                return;
            }
            anim.StartMs = Environment.TickCount;
            if (anim.Timer == null)
            {
                anim.Timer = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(15) };
                anim.Timer.Tick += (s, e) => TickScroll(sv, anim);
            }
            anim.Active = true;
            anim.Timer.Start();
        }

        private static void TickScroll(ScrollViewer sv, ScrollAnim anim)
        {
            try
            {
                double total = 280.0 * Math.Max(0.55, SpeedFactor);
                double t = (Environment.TickCount - anim.StartMs) / total;
                if (t >= 1.0)
                {
                    sv.ScrollToVerticalOffset(anim.To);
                    anim.Active = false;
                    if (anim.Timer != null) anim.Timer.Stop();
                    return;
                }
                // easeOutQuint：接近原生跟手，收尾柔和
                double e = 1.0 - Math.Pow(1.0 - t, 5);
                sv.ScrollToVerticalOffset(anim.From + (anim.To - anim.From) * e);
            }
            catch { }
        }

        // ------------------------------------------------------------------ 变压器（位移 + 缩放组合）

        private static TransformGroup GetGroup(FrameworkElement el)
        {
            TransformGroup g;
            if (TransformGroups.TryGetValue(el, out g)) return g;
            g = new TransformGroup();
            g.Children.Add(new TranslateTransform());
            g.Children.Add(new ScaleTransform(1, 1));
            el.RenderTransform = g;
            el.RenderTransformOrigin = new Point(0.5, 0.5);
            TransformGroups.Add(el, g);
            return g;
        }

        private static TranslateTransform GetTranslate(TransformGroup g)
        {
            foreach (var c in g.Children) { var t = c as TranslateTransform; if (t != null) return t; }
            var nt = new TranslateTransform(); g.Children.Insert(0, nt); return nt;
        }

        private static ScaleTransform GetScale(TransformGroup g)
        {
            foreach (var c in g.Children) { var t = c as ScaleTransform; if (t != null) return t; }
            var ns = new ScaleTransform(1, 1); g.Children.Add(ns); return ns;
        }

        /// <summary>整页/卡片入场：淡入 + 上浮 + 轻微放大。返回是否执行了动画。</summary>
        public static bool Enter(FrameworkElement el, double dy = 18, int ms = 420, int delay = 0, bool scale = false)
        {
            if (el == null || !Enabled) return false;
            try
            {
                var g = GetGroup(el);
                var tt = GetTranslate(g);
                var st = GetScale(g);
                el.Opacity = 0;
                tt.Y = dy;
                if (scale) { st.ScaleX = 0.985; st.ScaleY = 0.985; }
                int d = Dur(ms);
                if (d <= 0) { el.Opacity = 1; tt.Y = 0; return false; }

                var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
                var oa = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(d)) { BeginTime = TimeSpan.FromMilliseconds(delay), EasingFunction = ease };
                var ya = new DoubleAnimation(dy, 0, TimeSpan.FromMilliseconds(d)) { BeginTime = TimeSpan.FromMilliseconds(delay), EasingFunction = new QuarticEase { EasingMode = EasingMode.EaseOut } };
                el.BeginAnimation(UIElement.OpacityProperty, oa);
                tt.BeginAnimation(TranslateTransform.YProperty, ya);
                if (scale)
                {
                    var sa = new DoubleAnimation(0.985, 1, TimeSpan.FromMilliseconds(d)) { BeginTime = TimeSpan.FromMilliseconds(delay), EasingFunction = new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.25 } };
                    st.BeginAnimation(ScaleTransform.ScaleXProperty, sa);
                    st.BeginAnimation(ScaleTransform.ScaleYProperty, sa);
                }
                return true;
            }
            catch { return false; }
        }

        public static void Exit(FrameworkElement el, int ms = 170, Action done = null)
        {
            if (el == null) { if (done != null) done(); return; }
            if (!Enabled) { if (done != null) done(); return; }
            try
            {
                var g = GetGroup(el);
                var tt = GetTranslate(g);
                int d = Dur(ms);
                var oa = new DoubleAnimation(el.Opacity, 0, TimeSpan.FromMilliseconds(d));
                var ya = new DoubleAnimation(0, -12, TimeSpan.FromMilliseconds(d)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseIn } };
                oa.Completed += (s, e) => { try { if (done != null) done(); } catch { } };
                el.BeginAnimation(UIElement.OpacityProperty, oa);
                tt.BeginAnimation(TranslateTransform.YProperty, ya);
            }
            catch { if (done != null) done(); }
        }

        public static void StaggerIn(Panel parent, double stepMs = 38, double dy = 16)
        {
            if (parent == null || !Enabled) return;
            int i = 0;
            foreach (var child in parent.Children)
            {
                var fe = child as FrameworkElement;
                if (fe == null || fe.Visibility != Visibility.Visible) continue;
                Enter(fe, dy, 390, Math.Min(360, (int)(i * stepMs)), false);
                i++;
                if (i > 18) break;
            }
        }

        // ------------------------------------------------------------------ 按压/悬停微交互

        public static void AttachPress(FrameworkElement el, double hoverLift = 2.0)
        {
            if (el == null) return;
            lock (Enhanced)
            {
                object dummy;
                if (Enhanced.TryGetValue(el, out dummy)) return;
                Enhanced.Add(el, new object());
            }
            try
            {
                el.PreviewMouseLeftButtonDown += (s, e) =>
                {
                    if (!Enabled || !el.IsEnabled) return;
                    AnimateScale(el, 0.965, 95, null);
                };
                el.PreviewMouseLeftButtonUp += (s, e) => AnimateScale(el, 1.0, 430, new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.35 });
                el.MouseLeave += (s, e) =>
                {
                    var g = GetGroup(el); var sc = GetScale(g);
                    if (Math.Abs(sc.ScaleX - 1.0) > 0.001) AnimateScale(el, 1.0, 260, new CubicEase { EasingMode = EasingMode.EaseOut });
                    if (hoverLift > 0 && Enabled) AnimateLift(el, 0, 220, new CubicEase { EasingMode = EasingMode.EaseOut });
                };
                el.MouseEnter += (s, e) =>
                {
                    if (hoverLift > 0 && Enabled) AnimateLift(el, -hoverLift, 260, new CubicEase { EasingMode = EasingMode.EaseOut });
                };
            }
            catch { }
        }

        private static void AnimateScale(FrameworkElement el, double to, int ms, IEasingFunction ease)
        {
            try
            {
                int d = Dur(ms);
                if (d <= 0) { var g0 = GetGroup(el); var sc0 = GetScale(g0); sc0.ScaleX = to; sc0.ScaleY = to; return; }
                var g = GetGroup(el); var sc = GetScale(g);
                var a = new DoubleAnimation(to, TimeSpan.FromMilliseconds(d)) { EasingFunction = ease ?? new CubicEase { EasingMode = EasingMode.EaseOut } };
                sc.BeginAnimation(ScaleTransform.ScaleXProperty, a);
                sc.BeginAnimation(ScaleTransform.ScaleYProperty, a);
            }
            catch { }
        }

        private static void AnimateLift(FrameworkElement el, double y, int ms, IEasingFunction ease)
        {
            try
            {
                int d = Dur(ms);
                if (d <= 0) { var g0 = GetGroup(el); var t0 = GetTranslate(g0); t0.Y = y; return; }
                var g = GetGroup(el); var tt = GetTranslate(g);
                var a = new DoubleAnimation(y, TimeSpan.FromMilliseconds(d)) { EasingFunction = ease };
                tt.BeginAnimation(TranslateTransform.YProperty, a);
            }
            catch { }
        }

        /// <summary>遍历自建 UI，给手型控件批量加上按压与悬停反馈。</summary>
        public static void EnhanceInteractive(DependencyObject root)
        {
            if (root == null) return;
            try
            {
                var fe = root as FrameworkElement;
                if (fe != null)
                {
                    bool hand = false;
                    try { hand = fe.Cursor == Cursors.Hand; } catch { }
                    var btn = fe as Button;
                    if (btn != null) btn.PreviewMouseDown += (s, e) => { };
                    if (hand || btn != null)
                    {
                        var tag = fe.Tag as string;
                        if (tag != "KCL_NO_PRESS") AttachPress(fe, btn != null ? 1.5 : 1.8);
                    }
                }
                int n = 0;
                try { n = VisualTreeHelper.GetChildrenCount(root); } catch { }
                for (int i = 0; i < n; i++)
                {
                    DependencyObject ch = null;
                    try { ch = VisualTreeHelper.GetChild(root, i); } catch { }
                    if (ch != null && !ReferenceEquals(ch, root)) EnhanceInteractive(ch);
                }
            }
            catch { }
        }

        // ------------------------------------------------------------------ Toast / 模态

        public static void Toast(string message, bool error = false)
        {
            try { KclHub.ShowToast(message, error); }
            catch { try { Boot.Log("toast: " + message); } catch { } }
        }

        public static void AnimatePopupIn(FrameworkElement el)
        {
            Enter(el, 16, 330, 0, true);
        }
    }
}