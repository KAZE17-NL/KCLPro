using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using PCL;
using Path = System.IO.Path;

namespace KclGlass
{
    /// <summary>陶瓦联机（Terracotta）大厅页面：沿用 PCL 的 MyPageRight 页面容器与暖色液态玻璃卡片。</summary>
    public class TerracottaPage : MyPageRight
    {
        public TerracottaPage()
        {
            try
            {
                Child = new TerraPanel();
            }
            catch (Exception ex)
            {
                Child = new TextBlock { Text = "陶瓦联机页面加载失败：" + ex.Message, Margin = new Thickness(20) };
            }
        }
    }

    internal static class TerraTheme
    {
        public static readonly Brush Title = Freeze(new SolidColorBrush(Color.FromRgb(0x10, 0x2A, 0x44)));
        public static readonly Brush Text = Freeze(new SolidColorBrush(Color.FromArgb(0xF2, 0x11, 0x2D, 0x48)));
        public static readonly Brush Sub = Freeze(new SolidColorBrush(Color.FromArgb(0xD8, 0x16, 0x35, 0x52)));
        public static readonly Brush Mute = Freeze(new SolidColorBrush(Color.FromArgb(0xB4, 0x16, 0x35, 0x52)));
        public static readonly Brush Accent = Freeze(new SolidColorBrush(Color.FromRgb(0x0B, 0x54, 0xCE)));
        public static readonly Brush AccentHover = Freeze(new SolidColorBrush(Color.FromRgb(0x1B, 0x6B, 0xE0)));
        public static readonly Brush RimNormal = Freeze(new SolidColorBrush(Color.FromArgb(0x66, 0xFF, 0xFF, 0xFF)));
        public static readonly Brush RimHover = Freeze(new SolidColorBrush(Color.FromArgb(0xCC, 0xFF, 0xFF, 0xFF)));

        private static Brush Freeze(Brush b)
        {
            try { b.Freeze(); } catch { }
            return b;
        }
    }

    /// <summary>陶瓦联机面板：联机大厅（房主 / 房客入口）+ 自动检测本机陶瓦联机组件。</summary>
    internal sealed class TerraPanel : Grid
    {
        private readonly Grid _lobby = new Grid();
        private Grid _hostView, _guestView;
        private readonly TextBlock _statusDotText = new TextBlock();
        private Ellipse _statusDot;
        private TextBlock _statusTitle, _statusDetail, _detectInfo;
        private Border _primaryActionBorder;
        private TextBlock _primaryActionText;
        private Border _ghostActionBorder;
        private TextBlock _ghostActionText;
        private TextBox _codeBox;
        private TextBlock _codeHint, _guestNote;

        private DetectResultProxy _detect = new DetectResultProxy();
        private bool _scanning;

        public TerraPanel()
        {
            Margin = new Thickness(16, 12, 16, 12);
            Background = Brushes.Transparent;
            Build();
            RunDetect();
        }

        // -------- 基础控件工具 --------
        private static TextBlock Txt(string text, double size, Brush fg, bool bold = false, bool wrap = true)
        {
            return new TextBlock
            {
                Text = text,
                FontSize = size,
                Foreground = fg,
                FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal,
                TextWrapping = wrap ? TextWrapping.Wrap : TextWrapping.NoWrap,
                TextTrimming = wrap ? TextTrimming.None : TextTrimming.CharacterEllipsis,
                LineHeight = Math.Round(size * 1.55)
            };
        }

        /// <summary>带实时液态玻璃背景的圆角卡片（与 PCL 原生 MyCard 使用同一套 GPU 着色器）。</summary>
        private static Grid GlassCard(UIElement content, Thickness? padding = null, double radius = 18)
        {
            var card = new Grid();
            var glass = new Rectangle
            {
                Tag = "KCL_GLASS_BG",
                IsHitTestVisible = false,
                Fill = Brushes.Transparent,
                RadiusX = 1,
                RadiusY = 1
            };
            card.Children.Add(glass);
            var rim = new Border
            {
                CornerRadius = new CornerRadius(radius),
                BorderThickness = new Thickness(1),
                BorderBrush = TerraTheme.RimNormal,
                IsHitTestVisible = false
            };
            card.Children.Add(rim);
            var host = new Border
            {
                Padding = padding ?? new Thickness(16, 14, 16, 14),
                Child = content,
                Background = new SolidColorBrush(Color.FromArgb(0x42, 0xFF, 0xFF, 0xFF)),
                CornerRadius = new CornerRadius(radius)
            };
            card.Children.Add(host);
            card.SizeChanged += (s, e) =>
            {
                try { Boot.RegisterCustomCardGlass(glass); } catch { }
            };
            try { Boot.RegisterCustomCardGlass(glass); } catch { }
            card.Tag = rim;
            return card;
        }

        private static Border Pill(string text, Color bg, Color fg, double fontSize = 11)
        {
            return new Border
            {
                CornerRadius = new CornerRadius(11),
                Background = new SolidColorBrush(bg),
                Padding = new Thickness(10, 3, 10, 4),
                VerticalAlignment = VerticalAlignment.Center,
                Child = new TextBlock
                {
                    Text = text,
                    FontSize = fontSize,
                    Foreground = new SolidColorBrush(fg),
                    FontWeight = FontWeights.SemiBold
                }
            };
        }

        private Border MakeButton(string text, bool primary, Action onClick, out TextBlock label)
        {
            var lab = new TextBlock
            {
                Text = text,
                FontSize = 12.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = primary ? Brushes.White : TerraTheme.Text,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            label = lab;
            var b = new Border
            {
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(14, 7, 14, 8),
                Cursor = Cursors.Hand,
                Background = primary ? TerraTheme.Accent : new SolidColorBrush(Color.FromArgb(0x3A, 0xFF, 0xFF, 0xFF)),
                BorderBrush = primary ? new SolidColorBrush(Color.FromArgb(0x66, 0xFF, 0xFF, 0xFF)) : TerraTheme.RimNormal,
                BorderThickness = new Thickness(1),
                Child = lab,
                VerticalAlignment = VerticalAlignment.Center
            };
            b.MouseEnter += (s, e) => { if (primary) b.Background = TerraTheme.AccentHover; else b.Opacity = 0.88; };
            b.MouseLeave += (s, e) => { if (primary) b.Background = TerraTheme.Accent; else b.Opacity = 1; };
            b.MouseLeftButtonUp += (s, e) => { try { onClick(); } catch (Exception ex) { try { Boot.Log("terra click: " + ex.Message); } catch { } } };
            return b;
        }

        private TextBlock Link(string text, Action onClick)
        {
            var t = new TextBlock
            {
                Text = text,
                FontSize = 12,
                Foreground = TerraTheme.Accent,
                Cursor = Cursors.Hand,
                Margin = new Thickness(0, 0, 16, 0),
                TextDecorations = TextDecorations.Underline
            };
            t.MouseEnter += (s, e) => t.Opacity = 0.75;
            t.MouseLeave += (s, e) => t.Opacity = 1;
            t.MouseLeftButtonUp += (s, e) => { try { onClick(); } catch { } };
            return t;
        }

        private static void OpenUrl(string url)
        {
            try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); } catch { }
        }

        private static void OpenPath(string path)
        {
            try { Process.Start(new ProcessStartInfo(path) { UseShellExecute = true }); } catch { }
        }

        private void ShowView(Grid view)
        {
            _lobby.Visibility = view == _lobby ? Visibility.Visible : Visibility.Collapsed;
            if (_hostView != null) _hostView.Visibility = view == _hostView ? Visibility.Visible : Visibility.Collapsed;
            if (_guestView != null) _guestView.Visibility = view == _guestView ? Visibility.Visible : Visibility.Collapsed;
            try { Boot.DeferGlassRefresh(40); Boot.DeferGlassRefresh(180); } catch { }
        }

        // -------- 页面骨架 --------
        private void Build()
        {
            RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            var header = new Grid { Margin = new Thickness(2, 0, 2, 10) };
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var headStack = new StackPanel();
            headStack.Children.Add(Txt("陶瓦联机", 20, TerraTheme.Title, true, false));
            headStack.Children.Add(Txt("Terracotta · 基于 EasyTier 的开源 P2P 联机", 11.5, TerraTheme.Sub, false, false));
            header.Children.Add(headStack);
            var headBadge = Pill("自动检测 · 任意用户", Color.FromArgb(0x66, 0xFF, 0xFF, 0xFF), Color.FromRgb(0x14, 0x4C, 0xA8), 10.5);
            headBadge.HorizontalAlignment = HorizontalAlignment.Right;
            headBadge.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(headBadge, 1);
            header.Children.Add(headBadge);
            Children.Add(header);

            var host = new Grid();
            Grid.SetRow(host, 1);
            Children.Add(host);

            BuildLobby();
            host.Children.Add(_lobby);
            var hostView = BuildHostView();
            host.Children.Add(hostView);
            _hostView = hostView;
            var guestView = BuildGuestView();
            host.Children.Add(guestView);
            _guestView = guestView;

            _hostView.Visibility = Visibility.Collapsed;
            _guestView.Visibility = Visibility.Collapsed;
        }

        private void BuildLobby()
        {
            _lobby.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            _lobby.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            _lobby.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            // 状态卡
            var statusStack = new StackPanel();
            var statusRow = new Grid();
            statusRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            statusRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            statusRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            _statusDot = new Ellipse { Width = 9, Height = 9, Fill = new SolidColorBrush(Color.FromRgb(0xE0, 0x9A, 0x2B)), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) };
            statusRow.Children.Add(_statusDot);
            _statusTitle = Txt("正在检测陶瓦联机…", 14.5, TerraTheme.Title, true, false);
            _statusTitle.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(_statusTitle, 1);
            statusRow.Children.Add(_statusTitle);
            _statusDotText.Text = "检测中";
            _statusDotText.FontSize = 10.5;
            _statusDotText.Foreground = TerraTheme.Mute;
            _statusDotText.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(_statusDotText, 2);
            statusRow.Children.Add(_statusDotText);
            statusStack.Children.Add(statusRow);

            _statusDetail = Txt("正在自动扫描当前用户与所有用户的 PCL 插件、Minecraft mods、HMCL / Terracotta 安装位置…", 11.5, TerraTheme.Sub);
            _statusDetail.Margin = new Thickness(17, 6, 0, 0);
            statusStack.Children.Add(_statusDetail);

            _detectInfo = Txt("", 10.5, TerraTheme.Mute);
            _detectInfo.Margin = new Thickness(17, 4, 0, 0);
            _detectInfo.MaxHeight = 48;
            _detectInfo.TextTrimming = TextTrimming.CharacterEllipsis;
            _detectInfo.Visibility = Visibility.Collapsed;
            statusStack.Children.Add(_detectInfo);

            var statusButtons = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(17, 10, 0, 0) };
            _primaryActionBorder = MakeButton("重新检测", false, () => RunDetect(), out _primaryActionText);
            _primaryActionText.Text = "重新检测";
            statusButtons.Children.Add(_primaryActionBorder);
            _ghostActionBorder = MakeButton("打开陶瓦联机", true, () => OnOpenTerracotta(), out _ghostActionText);
            _ghostActionText.Text = "打开陶瓦联机";
            _ghostActionBorder.Margin = new Thickness(8, 0, 0, 0);
            _ghostActionBorder.Visibility = Visibility.Collapsed;
            statusButtons.Children.Add(_ghostActionBorder);
            statusStack.Children.Add(statusButtons);

            var statusCard = GlassCard(statusStack);
            _lobby.Children.Add(statusCard);

            // 入口卡片 + 说明
            var mid = new StackPanel { Margin = new Thickness(0, 10, 0, 0) };
            mid.Children.Add(ActionCard("主", "我想当房主", "创建房间并生成邀请码，与好友一起游玩", () => ShowView(_hostView)));
            var second = ActionCard("客", "我想当房客", "输入房主提供的邀请码加入游戏世界", () => ShowView(_guestView));
            second.Margin = new Thickness(0, 10, 0, 0);
            mid.Children.Add(second);

            var note = Txt("陶瓦联机是第三方开源自由软件，与 PCL / KCL PRO 无关联。多人联机基于 P2P，最终体验与网络环境有较大关系。", 10.5, TerraTheme.Mute);
            note.Margin = new Thickness(6, 10, 6, 0);
            mid.Children.Add(note);
            Grid.SetRow(mid, 1);
            _lobby.Children.Add(mid);

            var footerStack = new StackPanel { Orientation = Orientation.Horizontal };
            footerStack.Children.Add(Link("陶瓦联机介绍", () => OpenUrl("https://www.bilibili.com/opus/1119528739516973063")));
            footerStack.Children.Add(Link("EasyTier 官网", () => OpenUrl("https://easytier.cn/")));
            footerStack.Children.Add(Link("下载陶瓦联机", () => OpenUrl("https://easytier.cn/guide/installation_gui.html")));
            var footer = new Border
            {
                Child = footerStack,
                CornerRadius = new CornerRadius(10),
                Background = new SolidColorBrush(Color.FromArgb(0x38, 0xFF, 0xFF, 0xFF)),
                BorderBrush = TerraTheme.RimNormal,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(12, 5, 2, 6),
                HorizontalAlignment = HorizontalAlignment.Left,
                Margin = new Thickness(2, 8, 0, 0)
            };
            Grid.SetRow(footer, 2);
            _lobby.Children.Add(footer);
        }

        private Grid ActionCard(string iconText, string title, string desc, Action onClick)
        {
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var icon = new Border
            {
                Width = 38,
                Height = 38,
                CornerRadius = new CornerRadius(19),
                Background = new SolidColorBrush(Color.FromArgb(0x4A, 0x2F, 0x7B, 0xFF)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(0x66, 0xFF, 0xFF, 0xFF)),
                BorderThickness = new Thickness(1),
                VerticalAlignment = VerticalAlignment.Center,
                Child = new TextBlock
                {
                    Text = iconText,
                    FontSize = 15,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = TerraTheme.Accent,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                }
            };
            g.Children.Add(icon);

            var stack = new StackPanel { Margin = new Thickness(12, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center };
            stack.Children.Add(Txt(title, 15, TerraTheme.Title, true, false));
            var d = Txt(desc, 11.5, TerraTheme.Sub);
            stack.Children.Add(d);
            Grid.SetColumn(stack, 1);
            g.Children.Add(stack);

            var arrow = new TextBlock
            {
                Text = "›",
                FontFamily = new FontFamily("Segoe UI"),
                FontSize = 24,
                Foreground = TerraTheme.Sub,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(4, 0, 2, 2)
            };
            Grid.SetColumn(arrow, 2);
            g.Children.Add(arrow);

            var card = GlassCard(g, new Thickness(14, 11, 12, 11));
            card.Cursor = Cursors.Hand;
            var rim = card.Tag as Border;
            card.MouseEnter += (s, e) =>
            {
                if (rim != null) rim.BorderBrush = TerraTheme.RimHover;
                arrow.Opacity = 0.7;
                g.RenderTransform = new TranslateTransform(1.5, 0);
            };
            card.MouseLeave += (s, e) =>
            {
                if (rim != null) rim.BorderBrush = TerraTheme.RimNormal;
                arrow.Opacity = 1;
                g.RenderTransform = null;
            };
            card.MouseLeftButtonUp += (s, e) => { try { onClick(); } catch (Exception ex) { try { Boot.Log("terra action: " + ex.Message); } catch { } } };
            return card;
        }

        private Border BackButton()
        {
            var tb = new TextBlock { Text = "‹  返回联机大厅", FontSize = 12.5, Foreground = TerraTheme.Accent, FontWeight = FontWeights.SemiBold, Cursor = Cursors.Hand };
            var b = new Border
            {
                Child = tb,
                Padding = new Thickness(10, 4, 12, 5),
                CornerRadius = new CornerRadius(10),
                Background = new SolidColorBrush(Color.FromArgb(0x4A, 0xFF, 0xFF, 0xFF)),
                BorderBrush = TerraTheme.RimNormal,
                BorderThickness = new Thickness(1),
                HorizontalAlignment = HorizontalAlignment.Left,
                Cursor = Cursors.Hand,
                Margin = new Thickness(0, 0, 0, 10)
            };
            b.MouseEnter += (s, e) => b.Opacity = 0.82;
            b.MouseLeave += (s, e) => b.Opacity = 1;
            b.MouseLeftButtonUp += (s, e) => ShowView(_lobby);
            return b;
        }

        private Grid BuildHostView()
        {
            var root = new Grid();
            var cardStack = new StackPanel();
            cardStack.Children.Add(BackButton());
            cardStack.Children.Add(Txt("创建房间（房主）", 17, TerraTheme.Title, true, false));
            cardStack.Children.Add(Txt("让好友加入你的世界，只需要三步：", 11.5, TerraTheme.Sub));

            var steps = new StackPanel { Margin = new Thickness(0, 10, 0, 0) };
            steps.Children.Add(Step(1, "进入要联机的存档，按 Esc →「对局域网开放」→ 创建一个局域网世界。")); 
            steps.Children.Add(Step(2, "点击下方「启动陶瓦联机」，在程序里选择「创建房间」。"));
            steps.Children.Add(Step(3, "把生成的邀请码发给好友，等好友加入后即可一起游玩。"));
            cardStack.Children.Add(steps);

            var btnRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 14, 0, 0) };
            var launch = MakeButton("启动陶瓦联机", true, OnLaunchForHost, out TextBlock hostLaunchText);
            _hostLaunchText = hostLaunchText;
            btnRow.Children.Add(launch);
            var copyInfo = MakeButton("复制邀请码说明", false, () =>
            {
                try { Clipboard.SetText("陶瓦联机房主步骤：1. 存档内按 Esc 对局域网开放；2. 打开陶瓦联机选择创建房间；3. 把邀请码发给好友。"); } catch { }
            }, out _);
            copyInfo.Margin = new Thickness(8, 0, 0, 0);
            btnRow.Children.Add(copyInfo);
            cardStack.Children.Add(btnRow);

            _hostLaunchNote = Txt("", 11, TerraTheme.Sub);
            _hostLaunchNote.Margin = new Thickness(0, 10, 0, 0);
            _hostLaunchNote.Visibility = Visibility.Collapsed;
            cardStack.Children.Add(_hostLaunchNote);

            var hostCard = GlassCard(cardStack);
            hostCard.VerticalAlignment = VerticalAlignment.Top;
            root.Children.Add(hostCard);
            return root;
        }

        private TextBlock _hostLaunchText, _hostLaunchNote, _guestLaunchText;

        private Grid BuildGuestView()
        {
            var root = new Grid();
            var cardStack = new StackPanel();
            cardStack.Children.Add(BackButton());
            cardStack.Children.Add(Txt("加入房间（房客）", 17, TerraTheme.Title, true, false));
            cardStack.Children.Add(Txt("输入房主发给你的邀请码，即可接入对方的局域网世界。", 11.5, TerraTheme.Sub));

            var steps = new StackPanel { Margin = new Thickness(0, 10, 0, 0) };
            steps.Children.Add(Step(1, "先从房主那里拿到陶瓦联机邀请码。"));
            steps.Children.Add(Step(2, "在下面输入或粘贴邀请码，点击「加入房间」。"));
            steps.Children.Add(Step(3, "加入成功后，在 PCL 里启动游戏，进入多人游戏即可看到对方世界。"));
            cardStack.Children.Add(steps);

            // 邀请码输入框
            var boxWrap = new Border
            {
                Margin = new Thickness(0, 12, 0, 0),
                Height = 38,
                CornerRadius = new CornerRadius(10),
                Background = new SolidColorBrush(Color.FromArgb(0x55, 0xFF, 0xFF, 0xFF)),
                BorderBrush = TerraTheme.RimNormal,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(10, 0, 10, 0)
            };
            var boxGrid = new Grid();
            _codeBox = new TextBox
            {
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Foreground = TerraTheme.Text,
                CaretBrush = TerraTheme.Title,
                FontSize = 13,
                VerticalContentAlignment = VerticalAlignment.Center,
                Padding = new Thickness(0, 6, 0, 0),
                AcceptsReturn = false
            };
            _codeHint = Txt("粘贴房主的邀请码…", 12.5, TerraTheme.Mute, false, false);
            _codeHint.IsHitTestVisible = false;
            _codeHint.VerticalAlignment = VerticalAlignment.Center;
            _codeHint.Margin = new Thickness(2, 0, 0, 0);
            _codeBox.TextChanged += (s, e) => _codeHint.Visibility = string.IsNullOrEmpty(_codeBox.Text) ? Visibility.Visible : Visibility.Collapsed;
            boxGrid.Children.Add(_codeHint);
            boxGrid.Children.Add(_codeBox);
            boxWrap.Child = boxGrid;
            cardStack.Children.Add(boxWrap);

            var btnRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 12, 0, 0) };
            var join = MakeButton("加入房间", true, OnJoinRoom, out TextBlock joinText);
            _guestLaunchText = joinText;
            btnRow.Children.Add(join);
            var paste = MakeButton("粘贴", false, () =>
            {
                try { if (Clipboard.ContainsText()) _codeBox.Text = Clipboard.GetText().Trim(); } catch { }
            }, out _);
            paste.Margin = new Thickness(8, 0, 0, 0);
            btnRow.Children.Add(paste);
            var open = MakeButton("打开陶瓦联机", false, OnOpenTerracotta, out _);
            open.Margin = new Thickness(8, 0, 0, 0);
            btnRow.Children.Add(open);
            cardStack.Children.Add(btnRow);

            _guestNote = Txt("", 11, TerraTheme.Sub);
            _guestNote.Margin = new Thickness(0, 10, 0, 0);
            _guestNote.Visibility = Visibility.Collapsed;
            cardStack.Children.Add(_guestNote);

            var guestCard = GlassCard(cardStack);
            guestCard.VerticalAlignment = VerticalAlignment.Top;
            root.Children.Add(guestCard);
            return root;
        }

        private static Grid Step(int n, string text)
        {
            var g = new Grid { Margin = new Thickness(0, 0, 0, 6) };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(24) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var num = new Border
            {
                Width = 18,
                Height = 18,
                CornerRadius = new CornerRadius(9),
                Background = new SolidColorBrush(Color.FromArgb(0x44, 0x2F, 0x7B, 0xFF)),
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(0, 1, 0, 0),
                Child = new TextBlock
                {
                    Text = n.ToString(),
                    FontSize = 10.5,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = TerraTheme.Accent,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                }
            };
            g.Children.Add(num);
            var t = Txt(text, 11.5, TerraTheme.Text);
            Grid.SetColumn(t, 1);
            g.Children.Add(t);
            return g;
        }

        // -------- 检测与交互 --------
        private void RunDetect()
        {
            if (_scanning) return;
            _scanning = true;
            _statusTitle.Text = "正在检测陶瓦联机…";
            _statusDetail.Text = "正在扫描当前用户与所有用户的 PCL 插件、Minecraft mods、HMCL / Terracotta 安装位置…";
            _statusDot.Fill = new SolidColorBrush(Color.FromRgb(0xE0, 0x9A, 0x2B));
            _statusDotText.Text = "检测中";
            _ghostActionBorder.Visibility = Visibility.Collapsed;
            _detectInfo.Visibility = Visibility.Collapsed;

            Task.Run(() =>
            {
                DetectResultProxy r;
                try { r = TerracottaScanner.Scan(); }
                catch (Exception ex)
                {
                    r = new DetectResultProxy { Detail = "检测过程出错：" + ex.Message };
                }
                Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() =>
                {
                    _scanning = false;
                    _detect = r;
                    ApplyDetect(r);
                }));
            });
        }

        private void ApplyDetect(DetectResultProxy r)
        {
            if (r.Ready)
            {
                _statusDot.Fill = new SolidColorBrush(Color.FromRgb(0x2E, 0xA8, 0x5B));
                _statusTitle.Text = r.ReadyLabel;
            }
            else
            {
                _statusDot.Fill = new SolidColorBrush(Color.FromRgb(0xD9, 0x8A, 0x1F));
                _statusTitle.Text = r.ReadyLabel;
            }
            _statusDotText.Text = "自动检测";
            _statusDetail.Text = r.Detail;
            if (r.Found != null && r.Found.Length > 0)
            {
                _detectInfo.Text = "已发现：" + string.Join("；", r.Found.Take(3));
                _detectInfo.Visibility = Visibility.Visible;
            }
            else
            {
                _detectInfo.Visibility = Visibility.Collapsed;
            }
            _ghostActionBorder.Visibility = r.Ready ? Visibility.Visible : Visibility.Collapsed;
            if (r.Ready && r.LaunchPath != null) _ghostActionText.Text = "打开陶瓦联机";
            if (_hostLaunchText != null)
            {
                _hostLaunchText.Text = r.Ready ? "启动陶瓦联机" : "获取陶瓦联机";
                _hostLaunchNote.Text = r.Ready ? "将打开：" + (r.LaunchPath ?? "陶瓦联机") : "本机未检测到陶瓦联机，点击后将打开下载页；安装完成后回到本页点击「重新检测」。";
                _hostLaunchNote.Visibility = Visibility.Visible;
            }
            if (_guestLaunchText != null)
            {
                _guestLaunchText.Text = r.Ready ? "加入房间" : "复制邀请码";
            }
            try { Boot.DeferGlassRefresh(40); Boot.DeferGlassRefresh(200); } catch { }
        }

        private void OpenDetected()
        {
            if (_detect.OpenFolder)
            {
                try { Process.Start("explorer.exe", "/select,\"" + _detect.LaunchPath + "\""); } catch { }
            }
            else OpenPath(_detect.LaunchPath);
        }

        private void OnOpenTerracotta()
        {
            if (!_detect.Ready || string.IsNullOrEmpty(_detect.LaunchPath))
            {
                OpenUrl("https://easytier.cn/guide/installation_gui.html");
                return;
            }
            OpenDetected();
        }

        private void OnLaunchForHost()
        {
            if (!_detect.Ready || string.IsNullOrEmpty(_detect.LaunchPath))
            {
                OpenUrl("https://easytier.cn/guide/installation_gui.html");
                _hostLaunchNote.Visibility = Visibility.Visible;
                return;
            }
            OpenDetected();
            _hostLaunchNote.Text = "已启动 " + Path.GetFileName(_detect.LaunchPath) + "：在程序中选择「创建房间」，再把邀请码发给好友。";
            _hostLaunchNote.Visibility = Visibility.Visible;
        }

        private void OnJoinRoom()
        {
            string code = _codeBox != null ? (_codeBox.Text ?? "").Trim() : "";
            if (!_detect.Ready || string.IsNullOrEmpty(_detect.LaunchPath))
            {
                if (code.Length > 0)
                {
                    try { Clipboard.SetText(code); } catch { }
                    _guestNote.Text = "本机未检测到陶瓦联机，已复制邀请码。请先安装陶瓦联机，然后点击「打开陶瓦联机」或到下载页获取。";
                }
                else
                {
                    _guestNote.Text = "本机未检测到陶瓦联机。请先输入邀请码并安装陶瓦联机（可点左侧「打开陶瓦联机」获取）。";
                }
                _guestNote.Visibility = Visibility.Visible;
                return;
            }
            if (code.Length == 0)
            {
                _guestNote.Text = "请先输入或粘贴房主提供的邀请码。";
                _guestNote.Visibility = Visibility.Visible;
                return;
            }
            try { Clipboard.SetText(code); } catch { }
            OpenDetected();
            _guestNote.Text = "已复制邀请码并启动 " + Path.GetFileName(_detect.LaunchPath) + "：在程序内粘贴邀请码加入房间。";
            _guestNote.Visibility = Visibility.Visible;
        }
    }

    /// <summary>在任意用户常见路径中检测独立陶瓦联机程序 / PCL 插件 / Minecraft mods / HMCL。</summary>
    internal static class TerracottaScanner
    {
        private static readonly string[] KeyWords = { "terracotta", "陶瓦", "easytier", "hmcl" };

        public static DetectResultProxy Scan()
        {
            return DetectAndWrap();
        }

        private static DetectResultProxy DetectAndWrap()
        {
            // TerraPanel 内部类型是 private，这里用公共中间结构传递
            var res = new DetectResultProxy();
            var found = new List<string>();
            var sw = Stopwatch.StartNew();
            string exe = null, hmcl = null, plugin = null, mod = null;

            try
            {
                foreach (var p in Process.GetProcesses())
                {
                    try
                    {
                        string n = (p.ProcessName ?? "").ToLowerInvariant();
                        if (n.Contains("terracotta") || n.Contains("陶瓦"))
                        {
                            found.Add("运行中：" + p.ProcessName + ".exe");
                            res.Running = true;
                        }
                    }
                    catch { }
                }
            }
            catch { }

            var roots = new List<string>();
            void AddRoot(string p, int depth)
            {
                try
                {
                    if (!string.IsNullOrEmpty(p) && Directory.Exists(p) && !roots.Contains(p)) roots.Add(p);
                }
                catch { }
            }

            string baseDir = AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\');
            string user = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            string localApp = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            string desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
            string downloads = Path.Combine(user, "Downloads");
            string pf = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
            string pfx86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);

            // 当前实例目录 / PCL 插件 / 当前 .minecraft 的 mods 与 versions/*/mods
            ScanDir(baseDir, 2, found, ref exe, ref hmcl, ref plugin, ref mod, sw);
            ScanDir(Path.Combine(baseDir, "PCL"), 2, found, ref exe, ref hmcl, ref plugin, ref mod, sw);
            ScanDir(Path.Combine(baseDir, "PCL", "Plugins"), 1, found, ref exe, ref hmcl, ref plugin, ref mod, sw);
            ScanDir(Path.Combine(baseDir, "mods"), 1, found, ref exe, ref hmcl, ref plugin, ref mod, sw);
            try
            {
                string versions = Path.Combine(baseDir, "versions");
                if (Directory.Exists(versions))
                {
                    foreach (var vd in SafeDirs(versions).Take(60))
                    {
                        ScanDir(Path.Combine(vd, "mods"), 1, found, ref exe, ref hmcl, ref plugin, ref mod, sw);
                    }
                }
            }
            catch { }

            // 当前用户与所有用户 profile 的常见位置
            AddRoot(desktop, 2); AddRoot(downloads, 2);
            AddRoot(Path.Combine(appData, ".hmcl"), 3);
            AddRoot(Path.Combine(appData, "HMCL"), 3);
            AddRoot(Path.Combine(appData, "Terracotta"), 3);
            AddRoot(Path.Combine(localApp, "Terracotta"), 3);
            AddRoot(Path.Combine(localApp, "HMCL"), 3);
            AddRoot(Path.Combine(user, "HMCL"), 2);
            AddRoot(Path.Combine(user, ".hmcl"), 3);
            AddRoot(pf, 2); AddRoot(pfx86, 2);
            try
            {
                string pathVar = Environment.GetEnvironmentVariable("PATH") ?? "";
                foreach (var part in pathVar.Split(';'))
                {
                    string pd = part.Trim().Trim('"');
                    if (pd.Length > 2) AddRoot(pd, 1);
                }
            }
            catch { }
            try
            {
                string usersRoot = Path.Combine(Path.GetPathRoot(user) ?? "C:\\", "Users");
                if (Directory.Exists(usersRoot))
                {
                    foreach (var ud in SafeDirs(usersRoot).Take(12))
                    {
                        if (sw.ElapsedMilliseconds > 2200) break;
                        string uname = Path.GetFileName(ud);
                        if (uname.Equals("Public", StringComparison.OrdinalIgnoreCase) || uname.Equals("Default", StringComparison.OrdinalIgnoreCase)) continue;
                        AddRoot(Path.Combine(ud, "Desktop"), 2);
                        AddRoot(Path.Combine(ud, "Downloads"), 2);
                        AddRoot(Path.Combine(ud, "AppData", "Roaming", ".hmcl"), 2);
                        AddRoot(Path.Combine(ud, "AppData", "Roaming", "Terracotta"), 2);
                        AddRoot(Path.Combine(ud, "AppData", "Local", "Terracotta"), 2);
                        AddRoot(Path.Combine(ud, "AppData", "Local", "HMCL"), 2);
                        AddRoot(Path.Combine(ud, "AppData", "Roaming", ".minecraft", "mods"), 1);
                        AddRoot(Path.Combine(ud, "AppData", "Roaming", ".minecraft", "versions"), 2);
                    }
                }
            }
            catch { }

            foreach (var r in roots)
            {
                if (sw.ElapsedMilliseconds > 2600) break;
                ScanDir(r, r == pf || r == pfx86 ? 2 : 3, found, ref exe, ref hmcl, ref plugin, ref mod, sw);
            }

            // 本机所有盘符的 .minecraft/mods 常见目录（D 盘等）
            try
            {
                foreach (var drive in DriveInfo.GetDrives())
                {
                    if (!drive.IsReady || drive.DriveType != DriveType.Fixed) continue;
                    if (sw.ElapsedMilliseconds > 2800) break;
                    string mc = Path.Combine(drive.RootDirectory.FullName, ".minecraft");
                    if (!Directory.Exists(mc)) continue;
                    ScanDir(Path.Combine(mc, "mods"), 1, found, ref exe, ref hmcl, ref plugin, ref mod, sw);
                    ScanDir(Path.Combine(mc, "PCL", "Plugins"), 1, found, ref exe, ref hmcl, ref plugin, ref mod, sw);
                }
            }
            catch { }

            // 去重并排序
            found = found.Distinct().Take(8).ToList();

            if (exe != null)
            {
                res.Ready = true;
                res.ReadyLabel = res.Running ? "联机核心已就绪（陶瓦联机运行中）" : "联机核心已就绪";
                res.LaunchPath = exe;
                res.Detail = "已检测到独立陶瓦联机程序：点击「打开陶瓦联机」即可创建或加入房间。";
            }
            else if (hmcl != null)
            {
                res.Ready = true;
                res.ReadyLabel = "检测到 HMCL（内置陶瓦联机）";
                res.LaunchPath = hmcl;
                res.Detail = "已检测到 HMCL 启动器，可在其中打开「陶瓦联机」；也可以在下方下载独立程序使用。";
            }
            else if (plugin != null || mod != null)
            {
                res.Ready = true;
                res.ReadyLabel = plugin != null ? "检测到陶瓦联机插件" : "检测到陶瓦联机组件";
                res.LaunchPath = plugin ?? mod;
                res.Detail = "已检测到陶瓦联机相关插件/模组：" + Path.GetFileName(res.LaunchPath) + "。点击「打开陶瓦联机」可查看其位置。";
            }
            else
            {
                res.Ready = false;
                res.ReadyLabel = "未检测到陶瓦联机";
                res.Detail = "已自动扫描当前用户与所有用户的 PCL 插件、Minecraft mods、桌面/下载目录、HMCL / Terracotta 安装位置，暂未发现。可点击「重新检测」或打开下载页获取陶瓦联机。";
            }

            // 若只发现插件/mod 而非可执行程序，别直接当 exe 启动：打开所在目录
            if (res.Ready && res.LaunchPath != null && !res.LaunchPath.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
            {
                res.OpenFolder = true; // 插件/mod 不可执行，打开所在目录定位
            }
            if (res.Ready && res.LaunchPath != null) found.Insert(0, "路径：" + res.LaunchPath);
            res.Found = found.Distinct().Take(8).ToArray();
            return res;
        }

        private static void ScanDir(string dir, int depth, List<string> found, ref string exe, ref string hmcl, ref string plugin, ref string mod, Stopwatch sw)
        {
            if (depth < 0 || sw.ElapsedMilliseconds > 3000) return;
            try
            {
                if (!Directory.Exists(dir)) return;
                var di = new DirectoryInfo(dir);
                if ((di.Attributes & FileAttributes.ReparsePoint) != 0) return;

                foreach (var f in SafeFiles(dir))
                {
                    if (sw.ElapsedMilliseconds > 3000) return;
                    string name = Path.GetFileName(f) ?? "";
                    string lower = name.ToLowerInvariant();
                    if (!KeyWords.Any(k => lower.Contains(k))) continue;
                    string full = f;
                    string ext = Path.GetExtension(f).ToLowerInvariant();
                    if (ext == ".exe")
                    {
                        if (lower.Contains("hmcl"))
                        {
                            if (hmcl == null) { hmcl = full; found.Add("HMCL：" + full); }
                        }
                        else
                        {
                            if (exe == null) { exe = full; found.Add("陶瓦联机：" + full); }
                        }
                    }
                    else if (ext == ".dll" && full.ToLowerInvariant().Contains("plugin"))
                    {
                        if (plugin == null) { plugin = full; found.Add("插件：" + full); }
                    }
                    else if (ext == ".jar")
                    {
                        bool inMods = full.ToLowerInvariant().Contains("\\mods\\");
                        if (inMods)
                        {
                            if (mod == null) { mod = full; found.Add("Mod：" + full); }
                        }
                        else if (lower.Contains("terracotta") || lower.Contains("陶瓦"))
                        {
                            if (plugin == null) { plugin = full; found.Add("组件：" + full); }
                        }
                    }
                }

                if (depth > 0)
                {
                    foreach (var sub in SafeDirs(dir))
                    {
                        if (sw.ElapsedMilliseconds > 3000) break;
                        string sn = Path.GetFileName(sub).ToLowerInvariant();
                        if (sn == "node_modules" || sn == ".git" || sn == "cache" || sn == "logs" || sn == ".idea") continue;
                        ScanDir(sub, depth - 1, found, ref exe, ref hmcl, ref plugin, ref mod, sw);
                    }
                }
            }
            catch { }
        }

        private static IEnumerable<string> SafeFiles(string dir)
        {
            try { return Directory.EnumerateFiles(dir); }
            catch { return Enumerable.Empty<string>(); }
        }

        private static IEnumerable<string> SafeDirs(string dir)
        {
            try { return Directory.EnumerateDirectories(dir); }
            catch { return Enumerable.Empty<string>(); }
        }
    }

    public sealed class DetectResultProxy
    {
        public bool Ready;
        public bool Running;
        public bool OpenFolder;
        public string ReadyLabel = "未检测到陶瓦联机";
        public string Detail = "";
        public string LaunchPath;
        public string[] Found = new string[0];
    }
}