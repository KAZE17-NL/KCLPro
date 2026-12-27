using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using PCL;

namespace KclGlass
{
    internal sealed class SchemData
    {
        public string Name, Path, Format, Author, VersionName, CreatedBy;
        public int Width, Height, Length, Volume, DataVersion;
        public string[] Palette = new string[0];
        public int[] Blocks = new int[0]; // 方块索引，-1 为空气
        public Dictionary<int, int> Counts = new Dictionary<int, int>();
        public int NonAir;
        public List<string> NonVanillaNamespaces = new List<string>();
        public bool Sponge;
    }

    internal static class SchematicPage
    {
        private static string _selectedPath;
        private static SchemData _data;
        private static double _yaw = -35, _pitch = 35, _zoom = 1.0, _panX, _panY;
        private static int _maxLayer = -1;

        public static UIElement Build()
        {
            var sp = KclUi.PageStack();
            sp.Children.Add(KclUi.Header(
                KclL.T("投影与原理图 3D 预览", "Schematic 3D Preview"),
                KclL.T("按实例管理 · 3D 旋转 / 平移 / 缩放 · 分层查看 · 方块统计与 Mod 方块提示", "Per-instance schematics · orbit/pan/zoom · layers · block stats & mod hints")));

            var inst = KclUtil.Selected;
            var dirs = GetSchemDirs(inst);
            var files = new List<string>();
            foreach (var d in dirs)
            {
                try { if (Directory.Exists(d)) files.AddRange(Directory.GetFiles(d).Where(f => IsSchematic(f))); } catch { }
            }
            files = files.Distinct(StringComparer.OrdinalIgnoreCase).OrderByDescending(f => { try { return File.GetLastWriteTime(f); } catch { return DateTime.MinValue; } }).ToList();

            var toolbar = new WrapPanel();
            toolbar.Children.Add(KclUi.Button(KclL.T("打开投影目录", "Open schematics folder"), () =>
            {
                var dir = dirs[0];
                try { Directory.CreateDirectory(dir); KclUtil.OpenPath(dir); } catch { }
            }, true, 12));
            toolbar.Children.Add(Margin(KclUi.Button(KclL.T("刷新列表", "Refresh"), () => KclHub.Open("schematic", false, true), false, 12), 8));
            var instLbl = KclUi.Label(inst != null ? KclL.T("实例：", "Instance: ") + inst.Name : KclL.T("未选中实例", "No instance selected"), 11, false, true);
            instLbl.VerticalAlignment = VerticalAlignment.Center;
            instLbl.Margin = new Thickness(8, 0, 0, 0);
            toolbar.Children.Add(instLbl);
            sp.Children.Add(KclUi.AddClickPadding(toolbar, 0));

            if (files.Count == 0)
            {
                var em = new StackPanel();
                em.Children.Add(KclUi.Label(KclL.T("这个实例的 schematics 目录里没有投影文件。支持 .schematic（经典 MCEdit）与 .schem（Sponge）。", "No schematics found in this instance. Supports .schematic (classic) and .schem (Sponge)."), 12.5, false, true));
                var pathLbl = KclUi.Label(string.Join("\n", dirs.ToArray()), 10.3, false, true);
                pathLbl.Margin = new Thickness(0, 6, 0, 0);
                em.Children.Add(pathLbl);
                sp.Children.Add(KclUi.GlassCard(em, 18, new Thickness(16, 14, 16, 14)));
                return sp;
            }

            string wanted = _selectedPath;
            if (wanted == null || !files.Contains(wanted, StringComparer.OrdinalIgnoreCase)) wanted = files[0];

            var layout = new Grid();
            layout.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            layout.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            // 左侧 3D 舞台
            var left = new StackPanel();
            var host = new Canvas
            {
                Width = 560, Height = 500, ClipToBounds = true, Focusable = true,
                Background = new SolidColorBrush(Color.FromArgb(0x30, 0x06, 0x10, 0x22)), Cursor = Cursors.SizeAll
            };
            var img = new Image { Width = 560, Height = 500, Stretch = Stretch.Fill, IsHitTestVisible = false };
            host.Children.Add(img);
            var hint = KclUi.Label(KclL.T("正在读取投影…", "Loading schematic…"), 13.5, true);
            hint.HorizontalAlignment = HorizontalAlignment.Center; hint.VerticalAlignment = VerticalAlignment.Center;
            var hintHost = new Grid { Width = 560, Height = 500, IsHitTestVisible = false };
            hintHost.Children.Add(hint);
            Canvas.SetLeft(hintHost, 0); Canvas.SetTop(hintHost, 0);
            host.Children.Add(hintHost);
            var hostCard = KclUi.GlassCard(host, 20, new Thickness(0), 0x24, 0x10);
            hostCard.Width = 560; hostCard.Height = 500;
            left.Children.Add(hostCard);
            var ctrlLbl = KclUi.Label(KclL.T("左键拖动旋转 · 右键拖动平移 · 滚轮缩放 · WASD 平移 · Q/E 缩放 · R 还原视角", "Drag rotate · right-drag pan · wheel zoom · WASD pan · Q/E zoom · R reset"), 10.4, false, true);
            ctrlLbl.Margin = new Thickness(5, 6, 0, 0);
            left.Children.Add(ctrlLbl);
            Grid.SetColumn(left, 0);
            layout.Children.Add(left);

            // 右侧控制栏
            var side = new StackPanel { Margin = new Thickness(14, 0, 0, 0), Width = 304 };
            side.Children.Add(KclUi.Label(KclL.T("投影文件", "Schematic file"), 11, false, true));
            var combo = new ComboBox { FontSize = 12, HorizontalAlignment = HorizontalAlignment.Stretch };
            foreach (var f in files) combo.Items.Add(Path.GetFileName(f));
            int idx = files.FindIndex(f => string.Equals(f, wanted, StringComparison.OrdinalIgnoreCase));
            combo.SelectedIndex = idx >= 0 ? idx : 0;
            bool guard = false;
            combo.SelectionChanged += (s, e) =>
            {
                if (guard || combo.SelectedIndex < 0 || combo.SelectedIndex >= files.Count) return;
                guard = true;
                _selectedPath = files[combo.SelectedIndex];
                _data = null; _maxLayer = -1; _zoom = 1; _panX = 0; _panY = 0; _yaw = -35; _pitch = 35;
                KclHub.Open("schematic", false, true);
            };
            side.Children.Add(combo);
            KclUi.AddGap(side, 8);

            // 动态区域
            var layerPanel = new StackPanel();
            var infoPanel = new StackPanel();
            var statsPanel = new StackPanel();
            var detailPanel = new StackPanel();
            side.Children.Add(layerPanel);
            KclUi.AddGap(side, 6);
            side.Children.Add(infoPanel);
            KclUi.AddGap(side, 8);
            side.Children.Add(statsPanel);
            KclUi.AddGap(side, 8);
            side.Children.Add(detailPanel);
            var sideScroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Hidden, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Height = 515, Content = side, Padding = new Thickness(0, 0, 8, 0) };
            Grid.SetColumn(sideScroll, 1);
            layout.Children.Add(sideScroll);
            sp.Children.Add(layout);

            // 渲染器与状态
            var renderer = new CoalescedRenderer();
            SchemData data = null;
            string selectedBlockName = null;
            var layerLbl = KclUi.Label(KclL.T("最高可见层：全部", "Top visible layer: all"), 12, true);

            Action requestRender = null;
            requestRender = () =>
            {
                if (data == null) return;
                var d = data; double yaw = _yaw, pitch = _pitch, zoom = _zoom, px = _panX, py = _panY; int ml = _maxLayer;
                renderer.Request(
                    () => SchemRenderer.Render(d, yaw, pitch, zoom, px, py, ml, 560, 500),
                    bmp => { img.Source = bmp; hint.Visibility = Visibility.Collapsed; });
            };

            Action rebuildLayers = null;
            rebuildLayers = () =>
            {
                layerPanel.Children.Clear();
                if (data == null) return;
                int shown = _maxLayer < 0 ? data.Height - 1 : Math.Min(_maxLayer, data.Height - 1);
                layerLbl.Text = _maxLayer < 0 ? KclL.T("最高可见层：全部", "Top visible layer: all") + " (0–" + (data.Height - 1) + ")" : KclL.T("最高可见层：", "Top visible layer: ") + shown + " / " + (data.Height - 1);
                var row = new WrapPanel();
                row.Children.Add(KclUi.Button(KclL.T("下层 −", "Layer −"), () =>
                {
                    if (_maxLayer < 0) _maxLayer = data.Height - 1;
                    _maxLayer = Math.Max(0, _maxLayer - 1);
                    rebuildLayers(); requestRender();
                }, false, 10.8, true));
                var all = KclUi.Button(KclL.T("全部", "All"), () => { _maxLayer = -1; rebuildLayers(); requestRender(); }, false, 10.8, true);
                all.Margin = new Thickness(5, 0, 0, 0);
                row.Children.Add(all);
                var up = KclUi.Button(KclL.T("上层 +", "Layer +"), () =>
                {
                    if (_maxLayer < 0) _maxLayer = data.Height - 1;
                    _maxLayer = Math.Min(data.Height - 1, _maxLayer + 1);
                    rebuildLayers(); requestRender();
                }, false, 10.8, true);
                up.Margin = new Thickness(5, 0, 0, 0);
                row.Children.Add(up);
                var top = KclUi.Button(KclL.T("仅最高层", "Top only"), () => { _maxLayer = data.Height - 1; rebuildLayers(); requestRender(); }, false, 10.8, true);
                top.Margin = new Thickness(5, 0, 0, 0);
                row.Children.Add(top);
                layerPanel.Children.Add(KclUi.Label(KclL.T("分层查看", "Layer view"), 11.5, true));
                var ll = layerLbl; ll.Margin = new Thickness(0, 3, 0, 5);
                layerPanel.Children.Add(ll);
                layerPanel.Children.Add(row);
            };

            Action rebuildStats = null;
            rebuildStats = () =>
            {
                statsPanel.Children.Clear();
                detailPanel.Children.Clear();
                if (data == null) return;
                statsPanel.Children.Add(KclUi.Label(KclL.T("方块种类与数量", "Block statistics") + " (" + data.Counts.Count + " " + KclL.T("种", "types") + ")", 12, true));
                foreach (var kv in data.Counts.OrderByDescending(x => x.Value).Take(12))
                {
                    int id = kv.Key; int cnt = kv.Value;
                    string raw = id >= 0 && id < data.Palette.Length ? data.Palette[id] : "?";
                    string shortName = MapPalette.Short(raw);
                    var link = KclUi.LinkButton("• " + shortName + "  ×" + cnt, () =>
                    {
                        selectedBlockName = raw;
                        detailPanel.Children.Clear();
                        detailPanel.Children.Add(KclUi.Label(KclL.T("方块详情", "Block detail"), 11.5, true));
                        detailPanel.Children.Add(KclUi.Label(raw ?? "?", 11.5, true));
                        detailPanel.Children.Add(KclUi.Label(KclL.T("数量：", "Count: ") + cnt + "   ·   " + KclL.T("调色板索引 ", "Palette #") + id, 10.6, false, true));
                        detailPanel.Children.Add(KclUi.Label(KclL.T("命名空间：", "Namespace: ") + (raw != null && raw.Contains(":") ? raw.Substring(0, raw.IndexOf(':')) : "minecraft"), 10.6, false, true));
                    }, 10.6);
                    link.Margin = new Thickness(0, 1, 0, 1);
                    statsPanel.Children.Add(link);
                }
                detailPanel.Children.Add(KclUi.Label(KclL.T("点击方块名称查看详情。", "Click a block name to see details."), 10.3, false, true));
            };

            Action fillInfo = () =>
            {
                infoPanel.Children.Clear();
                if (data == null) return;
                var head = new StackPanel();
                var t = KclUi.Label(data.Name ?? "?", 15, true, false, false);
                head.Children.Add(t);
                head.Children.Add(KclUi.Label(data.Format + "  ·  " + (data.Author ?? KclL.T("未知作者", "unknown author")), 10.5, false, true));
                head.Children.Add(KclUi.Label(KclL.T("尺寸 ", "Size ") + data.Width + " × " + data.Height + " × " + data.Length + "  ·  " + KclL.T("体积 ", "Volume ") + data.Volume.ToString("N0") + "  ·  " + KclL.T("非空气方块 ", "non-air ") + data.NonAir.ToString("N0"), 10.6, false, true));
                head.Children.Add(KclUi.Label(KclL.T("版本：", "Version: ") + (data.VersionName ?? "—") + "  ·  DataVersion " + data.DataVersion, 10.3, false, true));
                var pathTb = new TextBlock { Text = data.Path ?? "", FontFamily = KclUi.Font, FontSize = 9.6, Foreground = KclUi.B(0xC8, 0xFF, 0xFF, 0xFF), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 3, 0, 0), MaxHeight = 42 };
                head.Children.Add(pathTb);
                if (data.NonVanillaNamespaces.Count > 0 || data.Palette.Any(p => p != null && p.Contains(":") && !p.StartsWith("minecraft:", StringComparison.OrdinalIgnoreCase)))
                {
                    var warn = new StackPanel();
                    var wt = KclUi.Label(KclL.T("缺失 Mod 方块提示", "Missing mod block warning"), 11.5, true);
                    wt.Foreground = new SolidColorBrush(Color.FromArgb(0xFF, 0xFF, 0xD0, 0x8A));
                    warn.Children.Add(wt);
                    var namespaces = data.Palette.Where(p => p != null && p.Contains(":") && !p.StartsWith("minecraft:", StringComparison.OrdinalIgnoreCase))
                        .Select(p => p.Substring(0, p.IndexOf(':'))).Distinct().ToList();
                    string nsMemo = namespaces.Count > 0 ? string.Join(", ", namespaces.Take(5)) : "—";
                    warn.Children.Add(KclUi.Label(KclL.T("该投影包含非原版方块（命名空间：", "This schematic contains non-vanilla blocks (namespaces: ") + nsMemo + KclL.T("）。请确认对应 Mod 已安装，否则游戏内可能缺失或替换这些方块。", "). Make sure the mods are installed, otherwise blocks may be missing in game."), 10.3, false, true));
                    var wcard = KclUi.GlassCard(warn, 12, new Thickness(9, 7, 9, 7), 0x36, 0x14);
                    wcard.Margin = new Thickness(0, 6, 0, 0);
                    head.Children.Add(wcard);
                }
                var card = KclUi.GlassCard(head, 15, new Thickness(12, 10, 12, 10), 0x22, 0x10);
                infoPanel.Children.Add(card);
            };

            // 交互
            bool dragging = false, rdrag = false, moved = false;
            Point start = new Point();
            double sYaw = 0, sPitch = 0, sPanX = 0, sPanY = 0;
            host.MouseLeftButtonDown += (s, e) =>
            {
                host.Focus();
                dragging = true; rdrag = false; moved = false; start = e.GetPosition(host);
                sYaw = _yaw; sPitch = _pitch; sPanX = _panX; sPanY = _panY;
                host.CaptureMouse();
            };
            host.MouseRightButtonDown += (s, e) =>
            {
                host.Focus();
                rdrag = true; dragging = false; moved = false; start = e.GetPosition(host);
                sPanX = _panX; sPanY = _panY;
                host.CaptureMouse(); e.Handled = true;
            };
            host.MouseMove += (s, e) =>
            {
                if (!dragging && !rdrag) return;
                var p = e.GetPosition(host);
                double dx = p.X - start.X, dy = p.Y - start.Y;
                if (Math.Abs(dx) + Math.Abs(dy) > 2) moved = true;
                if (dragging)
                {
                    _yaw = sYaw + dx * 0.5;
                    _pitch = Math.Max(6, Math.Min(90, sPitch + dy * 0.4));
                }
                else if (rdrag)
                {
                    _panX = sPanX + dx; _panY = sPanY + dy;
                }
                requestRender();
            };
            host.MouseLeftButtonUp += (s, e) => { dragging = false; rdrag = false; try { host.ReleaseMouseCapture(); } catch { } };
            host.MouseRightButtonUp += (s, e) => { dragging = false; rdrag = false; try { host.ReleaseMouseCapture(); } catch { } e.Handled = true; };
            host.MouseWheel += (s, e) =>
            {
                _zoom = Math.Max(0.25, Math.Min(6.0, _zoom * (e.Delta > 0 ? 1.12 : 0.89)));
                requestRender(); e.Handled = true;
            };
            host.KeyDown += (s, e) =>
            {
                bool ok = true;
                if (e.Key == Key.W) _panY += 24;
                else if (e.Key == Key.S) _panY -= 24;
                else if (e.Key == Key.A) _panX += 24;
                else if (e.Key == Key.D) _panX -= 24;
                else if (e.Key == Key.Q) _zoom = Math.Max(0.25, _zoom * 0.9);
                else if (e.Key == Key.E) _zoom = Math.Min(6.0, _zoom * 1.1);
                else if (e.Key == Key.R) { _yaw = -35; _pitch = 35; _zoom = 1; _panX = 0; _panY = 0; }
                else ok = false;
                if (ok) { requestRender(); e.Handled = true; }
            };

            // 加载解析（若缓存匹配则直接使用）
            if (_data != null && string.Equals(_selectedPath, wanted, StringComparison.OrdinalIgnoreCase))
            {
                data = _data;
                fillInfo(); rebuildLayers(); rebuildStats(); requestRender();
            }
            else
            {
                string path = wanted;
                Task.Run(() =>
                {
                    try { return SchemParser.Parse(path); }
                    catch (Exception ex) { return new SchemData { Name = Path.GetFileName(path), Path = path, Format = KclL.T("解析失败：", "Parse failed: ") + ex.Message, Palette = new string[0], Blocks = new int[0], Width = 1, Height = 1, Length = 1 }; }
                }).ContinueWith(t =>
                {
                    try
                    {
                        host.Dispatcher.BeginInvoke(new Action(() =>
                        {
                            data = t.IsFaulted ? null : t.Result;
                            _data = data;
                            _selectedPath = path;
                            if (data == null)
                            {
                                hint.Text = KclL.T("读取失败", "Failed to load");
                                return;
                            }
                            fillInfo(); rebuildLayers(); rebuildStats();
                            if (data.Format != null && data.Format.StartsWith(KclL.T("解析失败：", "Parse failed:"), StringComparison.Ordinal))
                            {
                                hint.Text = data.Format;
                                hint.Visibility = Visibility.Visible;
                            }
                            else requestRender();
                        }));
                    }
                    catch { }
                });
            }

            // 侧栏持久按钮：视图复位
            var resetRow = new WrapPanel();
            resetRow.Children.Add(KclUi.Button(KclL.T("复位视角", "Reset view"), () => { _yaw = -35; _pitch = 35; _zoom = 1; _panX = 0; _panY = 0; requestRender(); }, false, 11.2, true));
            var topDown = KclUi.Button(KclL.T("俯视", "Top-down"), () => { _pitch = 90; requestRender(); }, false, 11.2, true);
            topDown.Margin = new Thickness(6, 0, 0, 0);
            resetRow.Children.Add(topDown);
            sp.Children.Add(KclUi.AddClickPadding(resetRow, 6));

            return sp;
        }

        private static Border Margin(Border b, double left) { b.Margin = new Thickness(left, 0, 0, 0); return b; }

        private static List<string> GetSchemDirs(ModMinecraft.McInstance inst)
        {
            var dirs = new List<string>();
            if (inst != null)
            {
                if (!string.IsNullOrEmpty(inst.PathIndie)) dirs.Add(Path.Combine(inst.PathIndie, "schematics"));
                if (!string.IsNullOrEmpty(inst.PathVersion)) dirs.Add(Path.Combine(inst.PathVersion, "schematics"));
            }
            if (dirs.Count == 0) dirs.Add(Path.Combine(KclStore.BaseDir, "schematics"));
            return dirs.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        }

        private static bool IsSchematic(string f)
        {
            string l = (f ?? "").ToLowerInvariant();
            return l.EndsWith(".schematic") || l.EndsWith(".schem");
        }
    }

    internal static class SchemParser
    {
        public static SchemData Parse(string path)
        {
            var d = new SchemData { Path = path, Name = Path.GetFileNameWithoutExtension(path) };
            NbtTag root = null;
            using (var fs = File.OpenRead(path))
            {
                // 自动识别 gzip 头 1F 8B；否则按普通 NBT 读取
                int b0 = fs.ReadByte(), b1 = fs.ReadByte();
                fs.Seek(0, SeekOrigin.Begin);
                if (b0 == 0x1F && b1 == 0x8B)
                {
                    using (var gz = new GZipStream(fs, CompressionMode.Decompress))
                    using (var r = new NbtReader(gz))
                        root = r.ReadRoot();
                }
                else
                {
                    using (var r = new NbtReader(fs))
                        root = r.ReadRoot();
                }
            }
            if (root == null) throw new Exception("不是有效的 NBT 投影文件");
            d.Width = GetIntAny(root, "Width", "WIDTH");
            d.Height = GetIntAny(root, "Height", "HEIGHT");
            d.Length = GetIntAny(root, "Length", "LENGTH");
            if (d.Width <= 0 || d.Height <= 0 || d.Length <= 0) throw new Exception("投影缺少有效的尺寸标签");
            if ((long)d.Width * d.Height * d.Length > 40000000L) throw new Exception("投影体积过大，暂不支持预览");
            d.Volume = d.Width * d.Height * d.Length;
            d.Author = GetStrAny(root, "Author", "author", "CreatedBy");
            d.VersionName = GetStrAny(root, "Version", "version", "SchematicVersion", "MinecraftVersion");
            d.CreatedBy = GetStrAny(root, "CreatedBy", "createdBy");
            d.DataVersion = GetIntAny(root, "DataVersion", "dataVersion");

            var paletteTag = root["Palette"] ?? root["palette"];
            if (paletteTag != null && paletteTag.Value is Dictionary<string, NbtTag>)
            {
                d.Sponge = true;
                d.Format = "Sponge .schem";
                var dict = (Dictionary<string, NbtTag>)paletteTag.Value;
                int maxId = -1;
                var tmp = new Dictionary<string, int>();
                foreach (var kv in dict)
                {
                    int id = kv.Value != null ? kv.Value.AsInt(-1) : -1;
                    if (id < 0) continue;
                    tmp[kv.Key] = id;
                    if (id > maxId) maxId = id;
                }
                var pal = new string[maxId + 1];
                foreach (var kv in tmp) pal[kv.Value] = kv.Key;
                d.Palette = pal;
                var bd = (root["BlockData"] ?? root["blockData"]);
                byte[] raw = bd != null ? bd.AsBytes() : null;
                if (raw == null) throw new Exception("Sponge 投影缺少 BlockData");
                d.Blocks = new int[d.Volume];
                int pos = 0;
                for (int idx = 0; idx < d.Volume; idx++)
                {
                    if (pos >= raw.Length) break;
                    int value = 0, shift = 0, b;
                    do
                    {
                        if (pos >= raw.Length) break;
                        b = raw[pos++] & 0xFF;
                        value |= (b & 0x7F) << shift;
                        shift += 7;
                    } while ((b & 0x80) != 0 && shift < 35);
                    if (value < 0 || value >= pal.Length || MapPalette.IsAir(pal[value] ?? "air")) d.Blocks[idx] = -1;
                    else d.Blocks[idx] = value;
                }
            }
            else
            {
                d.Format = "Classic MCEdit .schematic";
                var blocksTag = root["Blocks"] ?? root["blocks"];
                byte[] blocks = blocksTag != null ? blocksTag.AsBytes() : null;
                if (blocks == null) throw new Exception("经典投影缺少 Blocks 数据");
                byte[] add = (root["AddBlocks"] ?? root["Add"]) != null ? (root["AddBlocks"] ?? root["Add"]).AsBytes() : null;
                int start = Math.Min(d.Volume, blocks.Length);
                int maxId = 255;
                if (add != null)
                {
                    for (int i = 0; i < Math.Min(start, blocks.Length); i++)
                    {
                        int ai = i >> 1;
                        if (ai < add.Length)
                        {
                            int nib = (i & 1) == 0 ? (add[ai] & 0x0F) : ((add[ai] >> 4) & 0x0F);
                            int id = (blocks[i] & 0xFF) | (nib << 8);
                            if (id > maxId) maxId = id;
                        }
                    }
                }
                var pal = new string[maxId + 1];
                for (int i = 0; i < pal.Length; i++) pal[i] = MapPalette.LegacyBlockName(i);
                d.Palette = pal;
                d.Blocks = new int[d.Volume];
                for (int i = 0; i < d.Volume; i++) d.Blocks[i] = -1;
                for (int i = 0; i < start; i++)
                {
                    int id = blocks[i] & 0xFF;
                    if (add != null)
                    {
                        int ai = i >> 1;
                        if (ai < add.Length)
                        {
                            int nib = (i & 1) == 0 ? (add[ai] & 0x0F) : ((add[ai] >> 4) & 0x0F);
                            id |= nib << 8;
                        }
                    }
                    if (id == 0 || MapPalette.IsAir(pal[id] ?? "")) continue;
                    d.Blocks[i] = id;
                }
            }
            // 统计与命名空间
            var counts = new Dictionary<int, int>();
            var namespaces = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < d.Blocks.Length; i++)
            {
                int id = d.Blocks[i];
                if (id < 0) continue;
                counts[id] = counts.ContainsKey(id) ? counts[id] + 1 : 1;
                d.NonAir++;
            }
            foreach (var p in d.Palette)
            {
                if (string.IsNullOrEmpty(p)) continue;
                int ci = p.IndexOf(':');
                if (ci > 0)
                {
                    string ns = p.Substring(0, ci);
                    if (!ns.Equals("minecraft", StringComparison.OrdinalIgnoreCase)) namespaces.Add(ns);
                }
            }
            d.Counts = counts;
            d.NonVanillaNamespaces = namespaces.ToList();
            return d;
        }

        private static int GetIntAny(NbtTag root, params string[] keys)
        {
            foreach (var k in keys)
            {
                var t = root[k];
                if (t != null) return t.AsInt(0);
            }
            return 0;
        }

        private static string GetStrAny(NbtTag root, params string[] keys)
        {
            foreach (var k in keys)
            {
                var t = root[k];
                if (t != null) { string s = t.AsString(""); if (!string.IsNullOrEmpty(s)) return s; }
            }
            return "";
        }
    }

    internal static class SchemRenderer
    {
        private struct Vox
        {
            public double X, Y, Z, Depth;
            public Color Base;
            public int Size;
        }

        private struct Face
        {
            public Point[] Pts;
            public Color Color;
            public double Depth;
        }

        public static BitmapSource Render(SchemData s, double yawDeg, double pitchDeg, double zoom, double panX, double panY, int maxLayer, int width, int height)
        {
            try
            {
                if (s == null || s.Blocks == null || s.Width <= 0 || s.Height <= 0 || s.Length <= 0) return null;
                int W = s.Width, H = s.Height, L = s.Length;
                int topY = maxLayer < 0 ? H - 1 : Math.Max(0, Math.Min(H - 1, maxLayer));
                int totalInLayer = 0;
                for (int y = 0; y <= topY; y++)
                {
                    int baseIdx = y * W * L;
                    for (int z = 0; z < L; z++)
                    {
                        int bo = baseIdx + z * W;
                        for (int x = 0; x < W; x++)
                            if (s.Blocks[bo + x] >= 0) totalInLayer++;
                    }
                }
                int stride = 1;
                while (stride < 12 && (double)totalInLayer / (stride * stride * stride) > 9500) stride++;
                // 当只采一部分时，按最大余数法均匀采样：取每个 stride 格子的代表方块（优先非空气），尽量避免漏掉薄层
                var voxels = new List<Vox>(Math.Min(totalInLayer + 16, 12000));
                double yaw = yawDeg * Math.PI / 180.0;
                double pitch = Math.Max(5, Math.Min(90, pitchDeg)) * Math.PI / 180.0;
                double cy = Math.Cos(yaw), sy = Math.Sin(yaw), sp = Math.Sin(pitch), cp = Math.Cos(pitch);
                double cx = W / 2.0, cz = L / 2.0, cyy = H / 2.0;
                for (int gy = 0; gy <= topY; gy += stride)
                {
                    int yEnd = Math.Min(topY, gy + stride - 1);
                    for (int gz = 0; gz < L; gz += stride)
                    {
                        int zEnd = Math.Min(L - 1, gz + stride - 1);
                        for (int gx = 0; gx < W; gx += stride)
                        {
                            int xEnd = Math.Min(W - 1, gx + stride - 1);
                            int found = -1; int fy = gy, fz = gz, fx = gx;
                            for (int y = yEnd; y >= gy && found < 0; y--)
                            {
                                int baseIdx = y * W * L;
                                for (int z = gz; z <= zEnd && found < 0; z++)
                                {
                                    int bo = baseIdx + z * W;
                                    for (int x = gx; x <= xEnd; x++)
                                    {
                                        if (s.Blocks[bo + x] >= 0) { found = s.Blocks[bo + x]; fx = x; fy = y; fz = z; break; }
                                    }
                                }
                            }
                            if (found < 0) continue;
                            string raw = found < s.Palette.Length ? (s.Palette[found] ?? "") : "";
                            if (MapPalette.IsAir(raw)) continue;
                            double vx = gx + (stride - 1) * 0.5 - cx;
                            double vy = gy + (stride - 1) * 0.5 - cyy;
                            double vz = gz + (stride - 1) * 0.5 - cz;
                            double rx = vx * cy - vz * sy;
                            double rz = vx * sy + vz * cy;
                            voxels.Add(new Vox
                            {
                                X = gx, Y = gy, Z = gz, Size = stride,
                                Depth = rz,
                                Base = PaletteColor(s, found, raw)
                            });
                        }
                    }
                }
                // 投影函数
                Func<double, double, double, Point> proj = (x, y, z) =>
                {
                    double vx = x - cx, vy = y - cyy, vz = z - cz;
                    double rx = vx * cy - vz * sy;
                    double rz = vx * sy + vz * cy;
                    return new Point(rx, rz * sp - vy * cp * 1.35);
                };
                // 计算整个包围盒范围以适配缩放
                double minX = double.MaxValue, maxX = double.MinValue, minY = double.MaxValue, maxY = double.MinValue;
                for (int i = 0; i < 8; i++)
                {
                    double bx = (i & 1) == 0 ? 0 : W;
                    double by = (i & 2) == 0 ? 0 : H;
                    double bz = (i & 4) == 0 ? 0 : L;
                    var p = proj(bx, by, bz);
                    if (p.X < minX) minX = p.X; if (p.X > maxX) maxX = p.X;
                    if (p.Y < minY) minY = p.Y; if (p.Y > maxY) maxY = p.Y;
                }
                double spanX = Math.Max(1, maxX - minX), spanY = Math.Max(1, maxY - minY);
                double scale = Math.Min((width - 50) / spanX, (height - 50) / spanY) * zoom;
                double ox = width / 2.0 - (minX + maxX) / 2.0 * scale + panX;
                double oy = height / 2.0 - (minY + maxY) / 2.0 * scale + panY;

                // 按深度排序（远 → 近）：深度越大屏幕越靠下，视为更近，因此升序绘制
                voxels.Sort((a, b) => a.Depth.CompareTo(b.Depth));

                int signX = sy >= 0 ? 1 : -1; // 观察者方向的 x 面
                int signZ = cy >= 0 ? 1 : -1; // 观察者方向的 z 面
                var dv = new DrawingVisual();
                using (var dc = dv.RenderOpen())
                {
                    dc.DrawRectangle(new LinearGradientBrush(Color.FromRgb(0x0B, 0x1B, 0x33), Color.FromRgb(0x13, 0x30, 0x55), 90), null, new Rect(0, 0, width, height));
                    foreach (var v in voxels)
                    {
                        double x0 = v.X, x1 = v.X + v.Size, y0 = v.Y, y1 = v.Y + v.Size, z0 = v.Z, z1 = v.Z + v.Size;
                        // 顶面
                        Point topA = proj(x0, y1, z0), topB = proj(x1, y1, z0), topC = proj(x1, y1, z1), topD = proj(x0, y1, z1);
                        DrawFace(dc, topA, topB, topC, topD, Shade(v.Base, 1.14), ox, oy, scale);
                        // x 侧面
                        double xf = signX > 0 ? x1 : x0;
                        Point xa = proj(xf, y1, z0), xb = proj(xf, y1, z1), xc = proj(xf, y0, z1), xd = proj(xf, y0, z0);
                        DrawFace(dc, xa, xb, xc, xd, Shade(v.Base, signX > 0 ? 0.88 : 0.72), ox, oy, scale);
                        // z 侧面
                        double zf = signZ > 0 ? z1 : z0;
                        Point za = proj(x0, y1, zf), zb = proj(x1, y1, zf), zc = proj(x1, y0, zf), zd = proj(x0, y0, zf);
                        DrawFace(dc, za, zb, zc, zd, Shade(v.Base, signZ > 0 ? 0.68 : 0.82), ox, oy, scale);
                    }
                }
                var rtb = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
                rtb.Render(dv); rtb.Freeze();
                return rtb;
            }
            catch { return null; }
        }

        private static void DrawFace(DrawingContext dc, Point a, Point b, Point c, Point d, Color col, double ox, double oy, double scale)
        {
            var geo = new StreamGeometry();
            using (var gc = geo.Open())
            {
                gc.BeginFigure(new Point(ox + a.X * scale, oy + a.Y * scale), true, true);
                gc.LineTo(new Point(ox + b.X * scale, oy + b.Y * scale), true, true);
                gc.LineTo(new Point(ox + c.X * scale, oy + c.Y * scale), true, true);
                gc.LineTo(new Point(ox + d.X * scale, oy + d.Y * scale), true, true);
            }
            geo.Freeze();
            var br = new SolidColorBrush(col); br.Freeze();
            var pen = new Pen(new SolidColorBrush(Color.FromArgb(50, 0, 0, 0)), 0.6); pen.Freeze();
            dc.DrawGeometry(br, pen, geo);
        }

        private static Color Shade(Color c, double f)
        {
            return Color.FromRgb((byte)Math.Min(255, c.R * f), (byte)Math.Min(255, c.G * f), (byte)Math.Min(255, c.B * f));
        }

        private static Color PaletteColor(SchemData s, int id, string raw)
        {
            Color c = MapPalette.BlockColor(raw ?? "");
            // 给相邻不同 ID 一点色差，避免同一分类全部同色
            int h = (raw ?? "").GetHashCode() * 31 + id * 7;
            int delta = (h & 0xFF) - 128;
            if (string.IsNullOrEmpty(raw) || raw.StartsWith("legacy:", StringComparison.OrdinalIgnoreCase)) delta = 0;
            double f = 1.0 + delta / 128.0 * 0.12;
            return Color.FromRgb((byte)Math.Min(255, c.R * f), (byte)Math.Min(255, c.G * f), (byte)Math.Min(255, c.B * f));
        }
    }
}