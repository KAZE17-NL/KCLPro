using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace KclGlass
{
    /// <summary>
    /// KCL PRO 主页右侧「控制台」：一块透明液态玻璃里的极简工作台。
    /// 只保留三个层次：标题栏 → 继续游玩 → 4×3 独立功能按钮 → 公告/社区细条，
    /// 去掉旧版的横幅、更新摘要、重复分隔线和堆叠的小磁贴。
    /// </summary>
    internal static class HomeDashboard
    {
        private const string QqUrl = "https://qm.qq.com/q/iaVUDksk1O";
        private const string AuthorQqUrl = "https://qm.qq.com/q/uySj1NkcmI";

        private static readonly Color Ice = Color.FromRgb(0x8C, 0xE6, 0xFF);
        private static readonly Color Mint = Color.FromRgb(0x93, 0xF0, 0xCB);
        private static readonly Color Gold = Color.FromRgb(0xFF, 0xD2, 0x8A);
        private static readonly Color Blue = Color.FromRgb(0x7C, 0xB4, 0xFF);
        private static readonly Color Violet = Color.FromRgb(0xBF, 0xB4, 0xFF);

        public static Grid BuildBoard()
        {
            Grid body;
            var root = GlassCard(new Thickness(22, 18, 22, 18), 22, out body);
            root.Tag = "KCL_HOME_BOARD";
            var stack = new StackPanel();
            body.Children.Add(stack);
            try { Populate(stack); } catch (Exception ex) { try { Boot.Log("home dashboard: " + ex.Message); } catch { } }
            return root;
        }

        private static void Populate(StackPanel stack)
        {
            stack.Children.Add(BuildHeader());
            stack.Children.Add(Gap(12));

            if (KclStore.GetBool("HomeShowContinue", true))
            {
                stack.Children.Add(BuildContinue());
                stack.Children.Add(Gap(16));
            }

            if (KclStore.GetBool("HomeShowEntries", true))
            {
                stack.Children.Add(BuildSectionTitle(KclL.T("功能入口", "Tools"), KclL.T("独立按钮 · 点击直达", "One-click tools")));
                stack.Children.Add(Gap(5));
                stack.Children.Add(BuildToolGrid());
                stack.Children.Add(Gap(12));
            }

            stack.Children.Add(BuildFooter());
        }

        // ------------------------------------------------------------------ 标题栏

        private static UIElement BuildHeader()
        {
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var left = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            var kicker = KclUi.Label("KCL PRO  ·  HOME", 9.2, true, false, false);
            kicker.Foreground = new SolidColorBrush(Color.FromArgb(0xE8, 0xC4, 0xEC, 0xFF));
            left.Children.Add(kicker);

            string titleText = KclStore.GetString("HomeTitle", KclL.T("游戏控制台", "Game Console"));
            if (string.IsNullOrWhiteSpace(titleText)) titleText = KclL.T("游戏控制台", "Game Console");
            var title = KclUi.Label(titleText, 25, true, false, false);
            title.Margin = new Thickness(0, 3, 0, 0);
            left.Children.Add(title);

            string subText = KclStore.GetString("HomeSub", "LIQUID GLASS  ·  一体化启动工作台");
            if (string.IsNullOrWhiteSpace(subText)) subText = "LIQUID GLASS  ·  一体化启动工作台";
            var sub = KclUi.Label(subText, 10.2, false, true, false);
            sub.Margin = new Thickness(0, 1, 0, 0);
            left.Children.Add(sub);
            g.Children.Add(left);

            // 右侧状态胶囊：一个干净的小胶囊，不再放各种分散徽章
            var pillRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            pillRow.Children.Add(Dot(Mint, 6, new Thickness(0, 0, 6, 0)));
            pillRow.Children.Add(KclUi.Label("V1.2.7  ·  液态玻璃", 10.2, true, false, false));
            var pill = new Border
            {
                CornerRadius = new CornerRadius(14),
                Padding = new Thickness(11, 5, 12, 6),
                Background = new SolidColorBrush(Color.FromArgb(0x2C, 0xFF, 0xFF, 0xFF)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(0x70, 0xFF, 0xFF, 0xFF)),
                BorderThickness = new Thickness(1),
                Child = pillRow,
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(pill, 1);
            g.Children.Add(pill);
            return g;
        }

        // ------------------------------------------------------------------ 继续游玩

        private static UIElement BuildContinue()
        {
            WorldInfo world = null;
            try
            {
                var recent = WorldData.RecentWorlds(1);
                if (recent != null && recent.Count > 0) world = recent[0];
            }
            catch { }

            var card = new Border
            {
                CornerRadius = new CornerRadius(16),
                Padding = new Thickness(13, 10, 13, 10),
                BorderThickness = new Thickness(1),
                BorderBrush = new SolidColorBrush(Color.FromArgb(0x66, 0xFF, 0xFF, 0xFF)),
                Background = new LinearGradientBrush
                {
                    StartPoint = new Point(0, 0),
                    EndPoint = new Point(1, 1),
                    GradientStops =
                    {
                        new GradientStop(Color.FromArgb(0x34, 0x35, 0x8C, 0xF0), 0.0),
                        new GradientStop(Color.FromArgb(0x18, 0x9C, 0xE8, 0xFF), 0.55),
                        new GradientStop(Color.FromArgb(0x10, 0xFF, 0xFF, 0xFF), 1.0)
                    }
                }
            };

            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(10) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            if (world == null)
            {
                g.Children.Add(Badge("世", 34, Ice));
                var txt = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                txt.Children.Add(KclUi.Label(KclL.T("还没有最近存档", "No recent world yet"), 13.6, true, false, false));
                var hint = KclUi.Label(KclL.T("进入任意存档后即可一键继续游玩。", "Open a world once for one-click play."), 10.2, false, true, false);
                hint.Margin = new Thickness(0, 2, 0, 0);
                txt.Children.Add(hint);
                Grid.SetColumn(txt, 2);
                g.Children.Add(txt);

                var btns = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                btns.Children.Add(SmallButton(KclL.T("打开存档地图", "World Map"), () => KclHub.OpenWorldMap(null, false), false));
                btns.Children.Add(SmallButton(KclL.T("全部存档", "All Worlds"), () => KclHub.Open("saves"), false, 6));
                Grid.SetColumn(btns, 3);
                g.Children.Add(btns);
            }
            else
            {
                // 左侧大播放徽章
                g.Children.Add(Badge("▶", 34, Mint));

                var txt = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                txt.Children.Add(KclUi.Label(world.Name ?? KclL.T("未命名存档", "Unnamed world"), 14.6, true, false, false));
                string meta = "";
                try
                {
                    if (world.Instance != null && !string.IsNullOrEmpty(world.Instance.Name)) meta += world.Instance.Name + "  ·  ";
                }
                catch { }
                if (!string.IsNullOrEmpty(world.VersionName)) meta += world.VersionName + "  ·  ";
                meta += world.LastWrite.ToString("yyyy-MM-dd HH:mm");
                var metaLbl = KclUi.Label(meta, 10.3, false, true, false);
                metaLbl.Margin = new Thickness(0, 2, 0, 0);
                txt.Children.Add(metaLbl);
                Grid.SetColumn(txt, 2);
                g.Children.Add(txt);

                var btns = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                btns.Children.Add(SmallButton(KclL.T("继续游玩", "Continue"), () =>
                {
                    try { KclHub.Close(); } catch { }
                    try { KclUtil.QuickPlaySave(world.Instance, world.FolderName); }
                    catch (Exception ex) { KclMotion.Toast(KclL.T("启动失败：", "Launch failed: ") + KclUtil.CleanError(ex), true); }
                }, true));
                btns.Children.Add(SmallButton(KclL.T("地图", "Map"), () => KclHub.OpenWorldMap(world.Path, false), false, 6));
                btns.Children.Add(SmallButton("3D", () => KclHub.OpenWorldMap(world.Path, true), false, 6));
                Grid.SetColumn(btns, 3);
                g.Children.Add(btns);
            }
            card.Child = g;
            return card;
        }

        private static Border SmallButton(string text, Action click, bool primary, double leftGap = 0)
        {
            var b = KclUi.Button(text, click, primary, 11.6, true);
            b.VerticalAlignment = VerticalAlignment.Center;
            if (leftGap > 0) b.Margin = new Thickness(leftGap, 0, 0, 0);
            return b;
        }

        // ------------------------------------------------------------------ 独立功能入口（4×3）

        private static UIElement BuildSectionTitle(string title, string right)
        {
            var g = new Grid { Margin = new Thickness(2, 0, 2, 0) };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var l = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            l.Children.Add(new Border
            {
                Width = 3,
                Height = 16,
                CornerRadius = new CornerRadius(1.5),
                Background = new SolidColorBrush(Ice),
                Margin = new Thickness(0, 0, 8, 0),
                VerticalAlignment = VerticalAlignment.Center
            });
            l.Children.Add(KclUi.Label(title, 14.2, true, false, false));
            g.Children.Add(l);
            var r = KclUi.Label(right, 10, false, true, false);
            r.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(r, 1);
            g.Children.Add(r);
            return g;
        }

        private static UIElement BuildToolGrid()
        {
            var grid = new UniformGrid { Columns = 3, Margin = new Thickness(-4, 0, -4, -4) };

            AddTool(grid, "图", KclL.T("存档地图", "World Map"), KclL.T("2D / 3D 地形", "2D / 3D terrain"), Ice,
                () => KclHub.OpenWorldMap(null, false));
            AddTool(grid, "种", KclL.T("种子探索", "Seed Finder"), KclL.T("群系与结构预测", "Biomes & structures"), Mint,
                () => KclHub.Open("seed"));
            AddTool(grid, "投", KclL.T("投影预览", "Schematic 3D"), KclL.T("3D 建筑投影", "3D blueprint"), Gold,
                () => KclHub.Open("schematic"));
            AddTool(grid, "号", KclL.T("账号中心", "Accounts"), KclL.T("多账号切换", "Switch accounts"), Blue,
                () => KclHub.Open("accounts"));

            AddTool(grid, "肤", KclL.T("皮肤库", "Skin Library"), KclL.T("皮肤与披风", "Skins & capes"), Violet,
                () => KclHub.Open("skins"));
            AddTool(grid, "J", KclL.T("Java 管理", "Java Manager"), KclL.T("扫描与安装", "Scan & install"), Gold,
                () => KclHub.Open("java"));
            AddTool(grid, "联", KclL.T("联机大厅", "Multiplayer"), KclL.T("陶瓦联机", "Terracotta rooms"), Mint,
                () => KclHub.Open("terracotta"));
            AddTool(grid, "AI", KclL.T("AI 工坊", "AI Studio"), KclL.T("多模型对话", "Models & tools"), Ice,
                () => KclHub.Open("ai"));

            AddTool(grid, "启", KclL.T("启动与内存", "Launch & RAM"), KclL.T("内存与参数", "Launch options"), Blue,
                () => KclHub.Open("launch"));
            AddTool(grid, "版", KclL.T("版本管理", "Instances"), KclL.T("搜索与切换", "Search & switch"), Violet,
                () => KclHub.Open("instances"));
            AddTool(grid, "壁", KclL.T("壁纸与外观", "Wallpaper"), KclL.T("图片 / 视频", "Image / video"), Gold,
                () => KclHub.Open("appearance"));
            AddTool(grid, "⋯", KclL.T("全部功能", "All Tools"), KclL.T("工作台总览", "Workbench"), Mint,
                () => KclHub.Open("overview"));

            try
            {
                grid.Loaded += (s, e) =>
                {
                    try { KclMotion.StaggerIn(grid, 22, 10); } catch { }
                };
            }
            catch { }
            return grid;
        }

        private static void AddTool(Panel host, string badge, string title, string desc, Color color, Action click)
        {
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            var icon = Badge(badge, 30, color, badge.Length > 1 ? 10.4 : 12.6);
            icon.VerticalAlignment = VerticalAlignment.Center;
            g.Children.Add(icon);

            var txt = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0) };
            txt.Children.Add(KclUi.Label(title, 12.1, true, false, false));
            var d = KclUi.Label(desc, 9.4, false, true, false);
            d.Margin = new Thickness(0, 1, 0, 0);
            d.Opacity = 0.92;
            txt.Children.Add(d);
            Grid.SetColumn(txt, 1);
            g.Children.Add(txt);

            var normalBg = new SolidColorBrush(Color.FromArgb(0x1E, 0xFF, 0xFF, 0xFF));
            var hoverBg = new SolidColorBrush(Color.FromArgb(0x36, color.R, color.G, color.B));
            var normalBorder = new SolidColorBrush(Color.FromArgb(0x42, 0xFF, 0xFF, 0xFF));
            var hoverBorder = new SolidColorBrush(Color.FromArgb(0xAA, color.R, color.G, color.B));

            var card = new Border
            {
                CornerRadius = new CornerRadius(13),
                Padding = new Thickness(8, 8, 6, 8),
                Margin = new Thickness(4),
                Cursor = Cursors.Hand,
                Background = normalBg,
                BorderBrush = normalBorder,
                BorderThickness = new Thickness(1),
                Child = g
            };
            card.MouseEnter += (s, e) => { card.Background = hoverBg; card.BorderBrush = hoverBorder; };
            card.MouseLeave += (s, e) => { card.Background = normalBg; card.BorderBrush = normalBorder; };
            card.MouseLeftButtonUp += (s, e) =>
            {
                e.Handled = true;
                try { if (click != null) click(); } catch (Exception ex) { try { Boot.Log("home tool: " + ex.Message); } catch { } }
            };
            KclMotion.AttachPress(card, 2.0);
            host.Children.Add(card);
        }

        // ------------------------------------------------------------------ 公告 + 社区细条

        private static UIElement BuildFooter()
        {
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var tag = new Border
            {
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(8, 2, 8, 3),
                Background = new SolidColorBrush(Color.FromArgb(0x34, 0xFF, 0xC8, 0x6B)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(0x88, 0xFF, 0xD2, 0x8A)),
                BorderThickness = new Thickness(1),
                VerticalAlignment = VerticalAlignment.Center,
                Child = KclUi.Label(KclL.T("公告", "Notice"), 9.8, true, false, false)
            };
            g.Children.Add(tag);

            string ann = KclStore.GetString("HomeAnnouncement", "");
            if (string.IsNullOrWhiteSpace(ann)) ann = KclL.T("本软件由 KAZE17 制作，永久免费！", "Made by KAZE17 — free forever!");
            var annLbl = KclUi.Label(ann, 11, false, false, false);
            annLbl.Margin = new Thickness(9, 0, 8, 0);
            annLbl.VerticalAlignment = VerticalAlignment.Center;
            annLbl.TextTrimming = TextTrimming.CharacterEllipsis;
            Grid.SetColumn(annLbl, 1);
            g.Children.Add(annLbl);

            if (KclStore.GetBool("HomeShowCommunity", true))
            {
                var links = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                links.Children.Add(KclUi.LinkButton(KclL.T("QQ 群 ↗", "QQ Group ↗"), () => HomePreset.OpenLink(QqUrl, KclL.T("正在打开 KCL PRO 官方 QQ 群……", "Opening the official QQ group…")), 10.4));
                var l2 = KclUi.LinkButton(KclL.T("作者 QQ ↗", "Author QQ ↗"), () => HomePreset.OpenLink(AuthorQqUrl, KclL.T("正在打开作者 QQ……", "Opening author QQ…")), 10.4);
                l2.Margin = new Thickness(10, 0, 0, 0);
                links.Children.Add(l2);
                Grid.SetColumn(links, 2);
                g.Children.Add(links);
            }

            return new Border
            {
                CornerRadius = new CornerRadius(12),
                Padding = new Thickness(11, 7, 11, 8),
                Background = new SolidColorBrush(Color.FromArgb(0x16, 0xFF, 0xFF, 0xFF)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(0x36, 0xFF, 0xFF, 0xFF)),
                BorderThickness = new Thickness(1),
                Child = g
            };
        }

        // ------------------------------------------------------------------ 小控件

        private static Border Badge(string glyph, double size, Color color, double fontSize = 12.6)
        {
            var tb = new TextBlock
            {
                Text = glyph,
                FontFamily = KclUi.Font,
                FontSize = fontSize,
                FontWeight = FontWeights.Bold,
                Foreground = Brushes.White,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            KclUi.Shadow(tb, 0.62, 4, 0.8);
            return new Border
            {
                Width = size,
                Height = size,
                CornerRadius = new CornerRadius(size * 0.32),
                Background = new SolidColorBrush(Color.FromArgb(0x58, color.R, color.G, color.B)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(0xC0, color.R, color.G, color.B)),
                BorderThickness = new Thickness(1),
                Child = tb,
                HorizontalAlignment = HorizontalAlignment.Left
            };
        }

        private static Ellipse Dot(Color c, double size, Thickness margin)
        {
            return new Ellipse
            {
                Width = size,
                Height = size,
                Fill = new SolidColorBrush(c),
                Margin = margin,
                VerticalAlignment = VerticalAlignment.Center
            };
        }

        private static Border Gap(double h)
        {
            return new Border { Height = h, Background = Brushes.Transparent, IsHitTestVisible = false };
        }

        /// <summary>与 HomePreset 同款的大玻璃外框：极高透明度 + 实时折射 + 高光描边。</summary>
        private static Grid GlassCard(Thickness padding, double radius, out Grid body)
        {
            var root = new Grid
            {
                Margin = new Thickness(0),
                Background = Brushes.Transparent,
                Tag = "KCL_HOME_BOARD_GLASS"
            };
            var glass = new System.Windows.Shapes.Rectangle
            {
                Fill = new SolidColorBrush(Color.FromArgb(0x10, 0x0C, 0x12, 0x22)),
                RadiusX = radius,
                RadiusY = radius,
                IsHitTestVisible = false,
                Tag = "KCL_GLASS_BG"
            };
            root.Children.Add(glass);
            root.Children.Add(new Border
            {
                CornerRadius = new CornerRadius(radius),
                IsHitTestVisible = false,
                Background = new SolidColorBrush(Color.FromArgb(0x20, 0x08, 0x0F, 0x1E))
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
                        new GradientStop(Color.FromArgb(0xAA, 0xFF, 0xFF, 0xFF), 0.0),
                        new GradientStop(Color.FromArgb(0x30, 0xFF, 0xFF, 0xFF), 0.42),
                        new GradientStop(Color.FromArgb(0x72, 0xFF, 0xFF, 0xFF), 1.0)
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
            body = new Grid { Margin = padding, Background = Brushes.Transparent };
            root.Children.Add(body);
            try { Boot.RegisterCustomCardGlass(glass, radius); } catch { }
            root.Loaded += (s, e) =>
            {
                try { Boot.RegisterCustomCardGlass(glass, radius); Boot.DeferRefreshCard(root); }
                catch (Exception ex) { try { Boot.Log("home dashboard card: " + ex.Message); } catch { } }
            };
            return root;
        }
    }
}