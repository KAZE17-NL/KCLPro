using System;
using System.Collections.Generic;
using System.IO;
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
    internal sealed class MapMarker
    {
        public string World;
        public string Dim;
        public string Label;
        public int X, Y, Z;
    }

    internal sealed class SimStruct
    {
        public string Type, Label;
        public int X, Y, Z;
    }

    internal static class MapPages
    {
        public static string PendingWorldPath;
        public static bool PendingThreeD;
        private static string _lastWorldPath;

        private static string _dim = "overworld";
        private static MapData _mapData;
        private static string _mapKey;
        private static bool _view3D, _biomeMode, _hillshade = true, _chunkGrid = true, _slimeOverlay, _structuresOn = true, _boundsOn;
        private static int _sliceY = -1;
        private static double _yaw = -42, _pitch = 38, _zoom3D = 1.0, _pan3DX, _pan3DY;
        private static readonly string MarkerFile = Path.Combine(KclStore.DataDir, "markers.json");

        private static List<MapMarker> LoadMarkers()
        {
            var l = KclStore.ReadJson<List<MapMarker>>(MarkerFile, new List<MapMarker>());
            return l ?? new List<MapMarker>();
        }

        private static void SaveMarkers(List<MapMarker> l) { KclStore.WriteJson(MarkerFile, l ?? new List<MapMarker>()); }

        // ================================================================== 世界探索器（29）

        public static UIElement BuildWorld()
        {
            var sp = KclUi.PageStack();
            var worlds = WorldData.AllWorlds();
            string wanted = PendingWorldPath;
            PendingWorldPath = null;
            if (wanted == null && !string.IsNullOrEmpty(_lastWorldPath)) wanted = _lastWorldPath;

            WorldInfo w = null;
            if (worlds.Count > 0)
            {
                if (!string.IsNullOrEmpty(wanted)) w = worlds.FirstOrDefault(x => string.Equals(x.Path, wanted, StringComparison.OrdinalIgnoreCase));
                if (w == null) w = worlds.FirstOrDefault(x => string.Equals(x.Path, _lastWorldPath, StringComparison.OrdinalIgnoreCase)) ?? worlds[0];
                _lastWorldPath = w.Path;
            }

            sp.Children.Add(KclUi.Header(
                KclL.T("世界探索器", "World Explorer"),
                KclL.T("存档 2D / 3D 地图 · 群系结构与史莱姆区块 · 自由飞行查看（只读）", "2D/3D save map · biomes, structures, slime chunks · read-only")));

            if (w == null)
            {
                var empty = new StackPanel();
                empty.Children.Add(KclUi.Label(KclL.T("还没有找到任何存档。先安装或进入一个世界，再回来查看地图。", "No worlds found yet. Create or enter a world first."), 13, false, true));
                KclUi.AddGap(empty, 10);
                var er = new WrapPanel();
                er.Children.Add(KclUi.Button(KclL.T("刷新存档列表", "Refresh worlds"), () => { WorldData.Invalidate(); KclHub.Open("world", false, true); }, true, 12));
                er.Children.Add(Margin(KclUi.Button(KclL.T("打开存档列表", "Open saves"), () => KclHub.Open("saves"), false, 12), 8));
                empty.Children.Add(er);
                sp.Children.Add(KclUi.GlassCard(empty, 20, new Thickness(18, 14, 18, 14)));
                return KclUi.Scroll(sp, 10);
            }

            if (PendingThreeD) { _view3D = true; PendingThreeD = false; }
            string key = w.Path + "|" + _dim;
            bool needLoad = _mapData == null || _mapKey != key;
            int spawnCX = FloorDiv(w.SpawnX, 16), spawnCZ = FloorDiv(w.SpawnZ, 16);

            var layout = new StackPanel();

            // ---------------- 舞台
            var left = new StackPanel();
            // 舞台自适应：窄窗口（819 宽）下地图不再被右侧裁掉
            const double stageHostSize = 360;
            var stageHost = new Canvas
            {
                Width = stageHostSize, Height = stageHostSize, ClipToBounds = true, Focusable = true,
                Background = new SolidColorBrush(Color.FromArgb(0x30, 0x06, 0x10, 0x22)),
                Cursor = Cursors.Cross
            };
            var stageBorder = KclUi.GlassCard(stageHost, 20, new Thickness(0), 0x24, 0x10);
            stageBorder.Width = stageHostSize; stageBorder.Height = stageHostSize;
            var stage = new Grid { Width = 512, Height = 512 };
            stage.LayoutTransform = new ScaleTransform((stageHostSize - 24) / 512.0, (stageHostSize - 24) / 512.0);
            Canvas.SetLeft(stage, 12); Canvas.SetTop(stage, 12);
            stage.Children.Add(new Border { Background = new SolidColorBrush(Color.FromArgb(0xAA, 0x07, 0x0F, 0x1E)), CornerRadius = new CornerRadius(2) });
            var mapImg = new Image { Stretch = Stretch.Fill };
            RenderOptions.SetBitmapScalingMode(mapImg, BitmapScalingMode.NearestNeighbor);
            var overlayImg = new Image { Stretch = Stretch.Fill, IsHitTestVisible = false };
            RenderOptions.SetBitmapScalingMode(overlayImg, BitmapScalingMode.NearestNeighbor);
            var terrainImg = new Image { Stretch = Stretch.Uniform, Visibility = Visibility.Collapsed, IsHitTestVisible = false };
            stage.Children.Add(mapImg);
            stage.Children.Add(terrainImg);
            stage.Children.Add(overlayImg);
            stageHost.Children.Add(stage);
            var loading = KclUi.Label(KclL.T("正在读取存档区域…", "Reading save regions…"), 14, true);
            Canvas.SetLeft(loading, 108); Canvas.SetTop(loading, 170);
            loading.Visibility = Visibility.Collapsed;
            stageHost.Children.Add(loading);
            left.Children.Add(stageBorder);
            var statusLbl = KclUi.Label(KclL.T("点击地图选择方块，滚轮缩放，左键拖动平移；WASD 移动、Q/E 缩放、R 复位。", "Click a block, wheel to zoom, drag to pan; WASD move, Q/E zoom, R reset."), 10.5, false, true);
            statusLbl.Margin = new Thickness(6, 5, 0, 0);
            left.Children.Add(statusLbl);
            layout.Children.Add(left);

            // ---------------- 侧栏
            var side = new StackPanel { Margin = new Thickness(14, 0, 0, 0), Width = 300 };
            // 世界选择
            var wCombo = new ComboBox { FontSize = 12, HorizontalAlignment = HorizontalAlignment.Stretch };
            bool comboGuard = false;
            foreach (var ww in worlds) wCombo.Items.Add(ww.Name + (ww.Instance != null ? " · " + ww.Instance.Name : ""));
            int wIdx = worlds.IndexOf(w); wCombo.SelectedIndex = wIdx >= 0 ? wIdx : 0;
            wCombo.SelectionChanged += (s, e) =>
            {
                if (comboGuard || wCombo.SelectedIndex < 0 || wCombo.SelectedIndex >= worlds.Count) return;
                comboGuard = true;
                _lastWorldPath = worlds[wCombo.SelectedIndex].Path;
                _mapData = null; _mapKey = null;
                KclHub.Open("world", false, true);
            };
            side.Children.Add(KclUi.Label(KclL.T("存档世界", "Save world"), 10.8, false, true));
            side.Children.Add(wCombo);
            var wl = KclUi.Label((w.GameMode ?? "") + " · " + (w.LastWrite.ToString("yyyy-MM-dd HH:mm")) + " · " + (w.Instance != null ? w.Instance.Name : ""), 10.2, false, true);
            wl.Margin = new Thickness(0, 3, 0, 0);
            side.Children.Add(wl);
            KclUi.AddGap(side, 8);

            // 维度
            var dimRow = new WrapPanel();
            string[] dims = { "overworld", "nether", "end" };
            string[] dimZh = { "主世界", "下界", "末地" };
            string[] dimEn = { "Overworld", "Nether", "End" };
            for (int i = 0; i < 3; i++)
            {
                string dd = dims[i];
                var b = KclUi.Button(KclL.T(dimZh[i], dimEn[i]), () =>
                {
                    if (_dim == dd) return;
                    _dim = dd; _mapData = null; _mapKey = null;
                    KclHub.Open("world", false, true);
                }, false, 11.2, true);
                if (_dim == dd) b.Background = new SolidColorBrush(Color.FromArgb(0xCC, 0x2D, 0x7A, 0xEE));
                b.Margin = new Thickness(0, 0, 6, 0);
                dimRow.Children.Add(b);
            }
            side.Children.Add(dimRow);
            KclUi.AddGap(side, 8);

            // 视图切换
            var viewRow = new PushPanel();
            var b2d = KclUi.Button("2D 地图", () => { _view3D = false; KclHub.Open("world", false, true); }, false, 11.5, true);
            if (!_view3D) b2d.Background = new SolidColorBrush(Color.FromArgb(0xCC, 0x2D, 0x7A, 0xEE));
            var b3d = KclUi.Button("3D 地形", () => { _view3D = true; KclHub.Open("world", false, true); }, false, 11.5, true);
            if (_view3D) b3d.Background = new SolidColorBrush(Color.FromArgb(0xCC, 0x2D, 0x7A, 0xEE));
            b3d.Margin = new Thickness(6, 0, 0, 0);
            viewRow.Children.Add(b2d); viewRow.Children.Add(b3d);
            side.Children.Add(viewRow);
            KclUi.AddGap(side, 8);

            var leftCtl = new StackPanel();
            var rightHost = new StackPanel();
            side.Children.Add(leftCtl);
            side.Children.Add(rightHost);
            var sideScroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Hidden, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Height = 360, Width = 460, Margin = new Thickness(0, 10, 0, 0), Content = side, Padding = new Thickness(0, 0, 8, 0) };
            side.Margin = new Thickness(14, 0, 0, 0); side.Width = 440;
            layout.Children.Add(sideScroll);
            sp.Children.Add(layout);

            // 本地状态
            double sx = 1.0, tx = 0, ty = 0;
            bool dragging = false, rDragging = false, moved = false;
            Point dragStart = new Point();
            double startTx = 0, startTy = 0, startYaw = 0, startPitch = 0, startPanX = 0, startPanY = 0;
            int selX = w.SpawnX, selY = w.SpawnY, selZ = w.SpawnZ;
            string selBlock = "—", selBiome = "—";
            bool hasSel = false;
            var renderer3D = new CoalescedRenderer();

            Action updateTransform = () =>
            {
                var tg = new TransformGroup();
                tg.Children.Add(new ScaleTransform(sx, sx));
                tg.Children.Add(new TranslateTransform(tx, ty));
                stage.RenderTransform = tg;
            };
            updateTransform();

            Action<int, int> setSizeText = null;

            Action drawOverlay = () =>
            {
                if (_mapData == null || _view3D) { overlayImg.Source = null; return; }
                try
                {
                    int size = _mapData.Size;
                    var dv = new DrawingVisual();
                    using (var dc = dv.RenderOpen())
                    {
                        // 未探索区域种子预测叠加
                        if (KclStore.GetBool("SeedOverlay", false))
                        {
                            long seed = w.Seed;
                            for (int cz = _mapData.MinCZ; cz < _mapData.MinCZ + _mapData.ChunkRadius * 2; cz++)
                            {
                                for (int cx = _mapData.MinCX; cx < _mapData.MinCX + _mapData.ChunkRadius * 2; cx++)
                                {
                                    if (_mapData.Get(cx, cz) != null) continue;
                                    string bname;
                                    var c = SeedEngine.BiomeColorAt(seed, cx * 16 + 8, cz * 16 + 8, out bname);
                                    var br = new SolidColorBrush(Color.FromArgb(0x58, c.R, c.G, c.B));
                                    dc.DrawRectangle(br, null, new Rect((cx - _mapData.MinCX) * 16, (cz - _mapData.MinCZ) * 16, 16, 16));
                                }
                            }
                        }
                        // 区块网格
                        if (_chunkGrid)
                        {
                            var pen = new Pen(new SolidColorBrush(Color.FromArgb(0x30, 0xFF, 0xFF, 0xFF)), 1);
                            int n = size / 16;
                            for (int i = 0; i <= n; i++)
                            {
                                double p = i * 16;
                                dc.DrawLine(pen, new Point(p, 0), new Point(p, size));
                                dc.DrawLine(pen, new Point(0, p), new Point(size, p));
                            }
                        }
                        // 区块边界（区域线）/ 世界边界标记
                        if (_boundsOn)
                        {
                            var pen2 = new Pen(new SolidColorBrush(Color.FromArgb(0xCC, 0x8A, 0xE0, 0xFF)), 1.6);
                            int step = 512; // 32 区块 = 1 个区域文件
                            int start = FloorDiv(_mapData.MinCX, 32) * 32;
                            for (int cx = start; cx <= _mapData.MinCX + _mapData.ChunkRadius * 2; cx += 32)
                            {
                                double px = (cx - _mapData.MinCX) * 16;
                                dc.DrawLine(pen2, new Point(px, 0), new Point(px, size));
                            }
                            int startZ = FloorDiv(_mapData.MinCZ, 32) * 32;
                            for (int cz = startZ; cz <= _mapData.MinCZ + _mapData.ChunkRadius * 2; cz += 32)
                            {
                                double pz = (cz - _mapData.MinCZ) * 16;
                                dc.DrawLine(pen2, new Point(0, pz), new Point(size, pz));
                            }
                        }
                        // 史莱姆区块
                        if (_slimeOverlay)
                        {
                            var slimeFill = new SolidColorBrush(Color.FromArgb(0x70, 0x4D, 0xF0, 0x6A));
                            for (int cz = _mapData.MinCZ; cz < _mapData.MinCZ + _mapData.ChunkRadius * 2; cz++)
                            {
                                for (int cx = _mapData.MinCX; cx < _mapData.MinCX + _mapData.ChunkRadius * 2; cx++)
                                {
                                    if (_mapData.Get(cx, cz) == null) continue;
                                    if (SeedEngine.IsSlimeChunk(w.Seed, cx, cz))
                                        dc.DrawRectangle(slimeFill, null, new Rect((cx - _mapData.MinCX) * 16 + 1, (cz - _mapData.MinCZ) * 16 + 1, 14, 14));
                                }
                            }
                        }
                        // 结构标记
                        if (_structuresOn)
                        {
                            foreach (var kv in _mapData.Chunks)
                            {
                                var mc = kv.Value;
                                if (mc.Structures == null || mc.Structures.Count == 0) continue;
                                double px = (mc.CX - _mapData.MinCX) * 16 + 8;
                                double pz = (mc.CZ - _mapData.MinCZ) * 16 + 8;
                                var dot = new SolidColorBrush(Color.FromArgb(0xEE, 0xFF, 0xD0, 0x6A));
                                dc.DrawEllipse(dot, new Pen(Brushes.Black, 1), new Point(px, pz), 3.4, 3.4);
                                string label = ShortStructureName(mc.Structures[0]);
                                var ft = new FormattedText(label, System.Globalization.CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
                                    new Typeface("Microsoft YaHei UI"), 8.4, Brushes.White, 1.25);
                                // 背景描边增强可读性
                                var ftBack = new FormattedText(label, System.Globalization.CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
                                    new Typeface(new FontFamily("Microsoft YaHei UI"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal), 8.4, Brushes.Black, 1.25);
                                dc.DrawText(ftBack, new Point(px + 5, pz - 6 + 1));
                                dc.DrawText(ft, new Point(px + 5, pz - 6));
                            }
                        }
                        // 收藏标记
                        var markers = LoadMarkers().Where(mk => string.Equals(mk.World, w.Path, StringComparison.OrdinalIgnoreCase) && mk.Dim == _dim).ToList();
                        foreach (var mk in markers)
                        {
                            int cx = FloorDiv(mk.X, 16), cz = FloorDiv(mk.Z, 16);
                            if (cx < _mapData.MinCX || cx >= _mapData.MinCX + _mapData.ChunkRadius * 2 || cz < _mapData.MinCZ || cz >= _mapData.MinCZ + _mapData.ChunkRadius * 2) continue;
                            double px = (mk.X - _mapData.MinCX * 16) + 0.5;
                            double pz = (mk.Z - _mapData.MinCZ * 16) + 0.5;
                            var pen = new Pen(new SolidColorBrush(Color.FromArgb(0xFF, 0xFF, 0x6B, 0x8A)), 2);
                            dc.DrawLine(pen, new Point(px, pz - 7), new Point(px, pz));
                            dc.DrawEllipse(new SolidColorBrush(Color.FromArgb(0xE6, 0xFF, 0x4F, 0x72)), new Pen(Brushes.White, 1.2), new Point(px, pz - 9), 4.4, 4.4);
                            var ft = new FormattedText(mk.Label ?? "收藏", System.Globalization.CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
                                new Typeface(new FontFamily("Microsoft YaHei UI"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal), 9, Brushes.White, 1.25);
                            dc.DrawText(ft, new Point(px + 7, pz - 16));
                        }
                        // 当前选择
                        if (hasSel)
                        {
                            double px = (selX - _mapData.MinCX * 16);
                            double pz = (selZ - _mapData.MinCZ * 16);
                            if (px >= 0 && pz >= 0 && px < size && pz < size)
                            {
                                var pen = new Pen(Brushes.White, 1.8);
                                dc.DrawRectangle(null, pen, new Rect(px - 0.5, pz - 0.5, 17, 17));
                            }
                        }
                    }
                    var rtb = new RenderTargetBitmap(_mapData.Size, _mapData.Size, 96, 96, PixelFormats.Pbgra32);
                    rtb.Render(dv); rtb.Freeze();
                    overlayImg.Source = rtb;
                }
                catch { }
            };

            Action apply2D = () =>
            {
                if (_mapData == null) return;
                try
                {
                    var bytes = NbtMap.BuildBitmapBytes(_mapData, _biomeMode, _hillshade, _sliceY);
                    mapImg.Source = NbtMap.ToBitmap(bytes, _mapData.Size);
                }
                catch { }
                drawOverlay();
            };

            Action request3D = () =>
            {
                if (_mapData == null) return;
                var data = _mapData;
                bool bm = _biomeMode; double yaw = _yaw, pitch = _pitch, zoom = _zoom3D, panX = _pan3DX, panY = _pan3DY; int slice = _sliceY; bool shade = _hillshade;
                renderer3D.Request(
                    () => TerrainIsoRenderer.Render(data, bm, yaw, pitch, zoom, panX, panY, 560, 560, slice, shade),
                    bmp => { terrainImg.Source = bmp; });
            };

            Action updateModeUi = () =>
            {
                mapImg.Visibility = _view3D ? Visibility.Collapsed : Visibility.Visible;
                overlayImg.Visibility = _view3D ? Visibility.Collapsed : Visibility.Visible;
                terrainImg.Visibility = _view3D ? Visibility.Visible : Visibility.Collapsed;
            };

            Action rebuildSideControls = null;
            rebuildSideControls = () =>
            {
                rightHost.Children.Clear();
                KclUi.AddGap(rightHost, 4);
                if (!_view3D)
                {
                    // 显示样式
                    rightHost.Children.Add(KclUi.SettingRow(KclL.T("群系着色", "Biome colors"), KclL.T("关闭则按地表方块着色。", "Off uses top block colors."),
                        KclUi.Toggle(_biomeMode, v => { _biomeMode = v; apply2D(); })));
                    rightHost.Children.Add(KclUi.SettingRow(KclL.T("光照阴影", "Hill shading"), KclL.T("根据高度差模拟西北光照。", "Northwest height shading."),
                        KclUi.Toggle(_hillshade, v => { _hillshade = v; apply2D(); })));
                    rightHost.Children.Add(KclUi.SettingRow(KclL.T("区块网格", "Chunk grid"), KclL.T("16×16 区块边界线。", "16x16 chunk grid."),
                        KclUi.Toggle(_chunkGrid, v => { _chunkGrid = v; drawOverlay(); })));
                    rightHost.Children.Add(KclUi.SettingRow(KclL.T("区域边界", "Region borders"), KclL.T("高亮 32×32 区块（.mca 区域文件）边界。", "Highlight region borders."),
                        KclUi.Toggle(_boundsOn, v => { _boundsOn = v; drawOverlay(); })));
                    rightHost.Children.Add(KclUi.SettingRow(KclL.T("史莱姆区块", "Slime chunks"), KclL.T("按种子计算并叠加绿色区块。", "Overlay slime chunks by seed."),
                        KclUi.Toggle(_slimeOverlay, v => { _slimeOverlay = v; drawOverlay(); })));
                    rightHost.Children.Add(KclUi.SettingRow(KclL.T("结构标记", "Structure markers"), KclL.T("显示已探索区块中记录的结构。", "Show recorded structures."),
                        KclUi.Toggle(_structuresOn, v => { _structuresOn = v; drawOverlay(); })));
                    rightHost.Children.Add(KclUi.SettingRow(KclL.T("未知区域种子预测", "Seed prediction in unexplored"), KclL.T("用存档种子模拟未探索区块（仅示意）。", "Simulate unexplored chunks from seed (indicative)."),
                        KclUi.Toggle(KclStore.GetBool("SeedOverlay", false), v => { KclStore.Set("SeedOverlay", v); drawOverlay(); })));

                    // Y 层切片
                    var yRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                    var yLbl = KclUi.Label(_sliceY < 0 ? KclL.T("关闭", "Off") : "Y=" + _sliceY, 12, true);
                    yLbl.VerticalAlignment = VerticalAlignment.Center; yLbl.MinWidth = 52; yLbl.Margin = new Thickness(6, 0, 6, 0);
                    yRow.Children.Add(KclUi.Button("−", () => { _sliceY = _sliceY < 0 ? 63 : Math.Max(0, _sliceY - 16); yLbl.Text = _sliceY < 0 ? KclL.T("关闭", "Off") : "Y=" + _sliceY; apply2D(); }, false, 11, true));
                    yRow.Children.Add(yLbl);
                    yRow.Children.Add(KclUi.Button("+", () => { _sliceY = Math.Max(0, Math.Min(256, _sliceY + 16)); yLbl.Text = "Y=" + _sliceY; apply2D(); }, false, 11, true));
                    yRow.Children.Add(KclUi.Button(KclL.T("关", "Off"), () => { _sliceY = -1; yLbl.Text = KclL.T("关闭", "Off"); apply2D(); }, false, 11, true));
                    rightHost.Children.Add(KclUi.SettingRow(KclL.T("Y 层切片", "Y slice"), KclL.T("压暗地表低于该高度的列，便于寻找高差。", "Dim columns below selected height."), yRow, true));
                }
                else
                {
                    rightHost.Children.Add(KclUi.Label(KclL.T("3D 地形操作", "3D terrain controls"), 13, true));
                    var tips = KclUi.Label(KclL.T("左键拖动旋转 · 右键/中键拖动平移 · 滚轮缩放 · WASD 平移 · Q/E 缩放", "Drag to orbit · right-drag to pan · wheel zoom · WASD pan · Q/E zoom"), 10.5, false, true);
                    tips.Margin = new Thickness(0, 3, 0, 6);
                    rightHost.Children.Add(tips);
                    var r3 = new WrapPanel();
                    r3.Children.Add(KclUi.Button(KclL.T("锁定俯视", "Top-down lock"), () => { _pitch = 88.5; request3D(); }, true, 11.3, true));
                    var reset = KclUi.Button(KclL.T("复位视角", "Reset view"), () => { _yaw = -42; _pitch = 38; _zoom3D = 1; _pan3DX = 0; _pan3DY = 0; request3D(); }, false, 11.3, true);
                    reset.Margin = new Thickness(6, 0, 0, 0);
                    r3.Children.Add(reset);
                    rightHost.Children.Add(KclUi.AddClickPadding(r3, 4));
                    rightHost.Children.Add(KclUi.SettingRow(KclL.T("群系着色", "Biome colors"), "", KclUi.Toggle(_biomeMode, v => { _biomeMode = v; request3D(); })));
                    rightHost.Children.Add(KclUi.SettingRow(KclL.T("光照阴影", "Hill shading"), "", KclUi.Toggle(_hillshade, v => { _hillshade = v; request3D(); })));
                    if (_sliceY >= 0)
                    {
                        var yr = new WrapPanel();
                        yr.Children.Add(KclUi.Button(KclL.T("取消 Y 切片", "Clear Y slice") + " (Y=" + _sliceY + ")", () => { _sliceY = -1; request3D(); rebuildSideControls(); }, false, 11.2, true));
                        rightHost.Children.Add(KclUi.AddClickPadding(yr, 4));
                    }
                }
                KclUi.AddGap(rightHost, 4);
                rightHost.Children.Add(KclUi.Divider());
                KclUi.AddGap(rightHost, 4);

                // 选中信息
                var info = new StackPanel();
                info.Children.Add(KclUi.Label(KclL.T("选中方块", "Selected column"), 12.5, true));
                info.Children.Add(KclUi.Label(hasSel ? ("X " + selX + "  Y " + selY + "  Z " + selZ) : KclL.T("点击地图选择一列", "Click the map to pick"), 11.5, true));
                var info2 = KclUi.Label(hasSel ? (MapPalette.Short(selBlock) + "  ·  " + KclL.T("群系 ", "Biome ") + MapPalette.Short(selBiome)) : KclL.T("群系与地表方块会显示在这里", "Biome and surface block appear here"), 10.7, false, true);
                info.Children.Add(info2);
                var irow = new WrapPanel { Margin = new Thickness(0, 6, 0, 0) };
                irow.Children.Add(KclUi.Button(KclL.T("复制 /tp", "Copy /tp"), () =>
                {
                    try
                    {
                        string tp = "/tp @s " + selX + " " + selY + " " + selZ;
                        Clipboard.SetText(tp);
                        KclMotion.Toast(KclL.T("已复制：", "Copied: ") + tp);
                    }
                    catch (Exception ex) { KclMotion.Toast(KclUtil.CleanError(ex), true); }
                }, true, 11, true));
                var addMk = KclUi.Button(KclL.T("添加标记", "Add marker"), () =>
                {
                    string def = KclL.T("标记 ", "Pin ") + (LoadMarkers().Count + 1);
                    string label = KclUi.Prompt(KclL.T("为这个位置添加收藏标记", "Add a favorite marker"), (hasSel ? "X" + selX + " Z" + selZ : "X" + w.SpawnX + " Z" + w.SpawnZ), def);
                    if (string.IsNullOrWhiteSpace(label)) return;
                    var list = LoadMarkers();
                    list.Add(new MapMarker { World = w.Path, Dim = _dim, Label = label.Trim(), X = selX, Y = selY, Z = selZ });
                    SaveMarkers(list);
                    drawOverlay();
                    rebuildSideControls();
                    KclMotion.Toast(KclL.T("已添加标记：", "Marker added: ") + label.Trim());
                }, false, 11, true);
                addMk.Margin = new Thickness(6, 0, 0, 0);
                irow.Children.Add(addMk);
                var shot = KclUi.Button(KclL.T("保存截图", "Save screenshot"), () =>
                {
                    try
                    {
                        var dlg = new Microsoft.Win32.SaveFileDialog { Filter = "PNG 图片|*.png", FileName = (w.Name ?? "world") + "_" + _dim + ".png" };
                        if (dlg.ShowDialog() != true) return;
                        var rtb = new RenderTargetBitmap(512, 512, 96, 96, PixelFormats.Pbgra32);
                        rtb.Render(stage);
                        var enc = new PngBitmapEncoder(); enc.Frames.Add(BitmapFrame.Create(rtb));
                        using (var fs = File.Create(dlg.FileName)) enc.Save(fs);
                        KclMotion.Toast(KclL.T("地图截图已保存", "Map screenshot saved"));
                    }
                    catch (Exception ex) { KclMotion.Toast(KclL.T("截图失败：", "Screenshot failed: ") + KclUtil.CleanError(ex), true); }
                }, false, 11, true);
                shot.Margin = new Thickness(6, 0, 0, 0);
                irow.Children.Add(shot);
                info.Children.Add(irow);
                rightHost.Children.Add(KclUi.GlassCard(info, 14, new Thickness(11, 9, 11, 9), 0x20, 0x10));

                // 标记列表
                var mks = LoadMarkers().Where(mk => string.Equals(mk.World, w.Path, StringComparison.OrdinalIgnoreCase) && mk.Dim == _dim).ToList();
                if (mks.Count > 0)
                {
                    KclUi.AddGap(rightHost, 8);
                    rightHost.Children.Add(KclUi.Label(KclL.T("收藏标记", "Favorites") + " (" + mks.Count + ")", 11.8, true));
                    foreach (var mk in mks.Take(8))
                    {
                        var mr = new Grid { Margin = new Thickness(0, 3, 0, 3) };
                        mr.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                        mr.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                        var ml = new StackPanel();
                        ml.Children.Add(KclUi.Label(mk.Label ?? "?", 11.3, true, false, false));
                        ml.Children.Add(KclUi.Label("X " + mk.X + " Y " + mk.Y + " Z " + mk.Z, 9.3, false, true));
                        mr.Children.Add(ml);
                        var mbtns = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                        var cp = KclUi.LinkButton(KclL.T("复制tp", "tp"), () => { try { Clipboard.SetText("/tp @s " + mk.X + " " + mk.Y + " " + mk.Z); KclMotion.Toast(KclL.T("已复制 /tp", "/tp copied")); } catch { } }, 10);
                        var delm = KclUi.LinkButton("删除", () =>
                        {
                            var all = LoadMarkers(); all.RemoveAll(x => x.World == mk.World && x.Dim == mk.Dim && x.Label == mk.Label && x.X == mk.X && x.Z == mk.Z);
                            SaveMarkers(all); drawOverlay(); rebuildSideControls();
                        }, 10);
                        delm.Margin = new Thickness(6, 0, 0, 0);
                        mbtns.Children.Add(cp); mbtns.Children.Add(delm);
                        Grid.SetColumn(mbtns, 1);
                        mr.Children.Add(mbtns);
                        rightHost.Children.Add(mr);
                    }
                }

                // 结构摘要
                if (_mapData != null)
                {
                    KclUi.AddGap(rightHost, 8);
                    var counts = new Dictionary<string, int>();
                    foreach (var mc in _mapData.Chunks.Values)
                        if (mc.Structures != null)
                            foreach (var st in mc.Structures) { counts[st] = counts.ContainsKey(st) ? counts[st] + 1 : 1; }
                    rightHost.Children.Add(KclUi.Label(KclL.T("本区域结构", "Structures in view") + " (" + _mapData.Chunks.Count + " " + KclL.T("区块已读取", "chunks read") + ")", 11.8, true));
                    if (counts.Count == 0)
                        rightHost.Children.Add(KclUi.Label(KclL.T("已读取区块内没有结构记录（可能未探索，或该版本不记录结构）。", "No structures recorded in loaded chunks."), 10.3, false, true));
                    else
                    {
                        foreach (var kv in counts.OrderByDescending(k => k.Value).Take(8))
                            rightHost.Children.Add(KclUi.Label("• " + ShortStructureName(kv.Key) + "  ×" + kv.Value, 10.6, false, true));
                    }
                }
            };

            Action updateStageMode = () =>
            {
                updateModeUi();
                rebuildSideControls();
            };

            // 切换 2D/3D 后重建侧栏引用
            Action refreshAllViews = () =>
            {
                updateModeUi();
                if (_view3D) request3D();
                else if (_mapData != null) apply2D();
                rebuildSideControls();
            };

            // ---------------- 事件
            stageHost.MouseLeftButtonDown += (s, e) =>
            {
                stageHost.Focus();
                var p = e.GetPosition(stageHost);
                dragging = true; rDragging = false; moved = false;
                dragStart = p;
                startTx = tx; startTy = ty; startYaw = _yaw; startPitch = _pitch; startPanX = _pan3DX; startPanY = _pan3DY;
                stageHost.CaptureMouse();
            };
            stageHost.MouseRightButtonDown += (s, e) =>
            {
                stageHost.Focus();
                var p = e.GetPosition(stageHost);
                rDragging = true; dragging = false; moved = false;
                dragStart = p; startTx = tx; startTy = ty; startPanX = _pan3DX; startPanY = _pan3DY;
                stageHost.CaptureMouse(); e.Handled = true;
            };
            stageHost.MouseMove += (s, e) =>
            {
                if (!dragging && !rDragging) return;
                var p = e.GetPosition(stageHost);
                double dx = p.X - dragStart.X, dy = p.Y - dragStart.Y;
                if (Math.Abs(dx) + Math.Abs(dy) > 3) moved = true;
                if (_view3D)
                {
                    if (dragging)
                    {
                        _yaw = startYaw + dx * 0.45;
                        _pitch = Math.Max(12, Math.Min(88.5, startPitch + dy * 0.35));
                        request3D();
                    }
                    else if (rDragging)
                    {
                        _pan3DX = startPanX + dx; _pan3DY = startPanY + dy;
                        request3D();
                    }
                }
                else
                {
                    tx = startTx + dx; ty = startTy + dy;
                    updateTransform();
                }
            };
            stageHost.MouseLeftButtonUp += (s, e) =>
            {
                bool wasDrag = dragging; dragging = false; rDragging = false;
                try { stageHost.ReleaseMouseCapture(); } catch { }
                if (wasDrag && !moved && !_view3D)
                {
                    var p = e.GetPosition(stageHost);
                    if (_mapData != null)
                    {
                        double px = (p.X - 24 - tx) / sx, pz = (p.Y - 24 - ty) / sx;
                        if (px >= 0 && pz >= 0 && px < _mapData.Size && pz < _mapData.Size)
                        {
                            int cx = _mapData.MinCX + (int)(px / 16), cz = _mapData.MinCZ + (int)(pz / 16);
                            int lx = (int)px & 15, lz = (int)pz & 15;
                            var mc = _mapData.Get(cx, cz);
                            selX = cx * 16 + lx; selZ = cz * 16 + lz;
                            if (mc != null && mc.Heights[lz * 16 + lx] >= 0)
                            {
                                selY = mc.Heights[lz * 16 + lx];
                                selBlock = MapPalette.BlockName(mc.TopIds[lz * 16 + lx]);
                                selBiome = MapPalette.BiomeName(mc.BiomeIds[lz * 16 + lx]);
                                hasSel = true;
                            }
                            else { selBlock = "未探索"; selBiome = "—"; hasSel = true; }
                            drawOverlay();
                            rebuildSideControls();
                        }
                    }
                }
            };
            stageHost.MouseRightButtonUp += (s, e) =>
            {
                rDragging = false; dragging = false;
                try { stageHost.ReleaseMouseCapture(); } catch { }
                e.Handled = true;
            };
            stageHost.MouseWheel += (s, e) =>
            {
                if (_view3D)
                {
                    _zoom3D = Math.Max(0.25, Math.Min(4.5, _zoom3D * (e.Delta > 0 ? 1.12 : 0.89)));
                    request3D();
                }
                else
                {
                    var p = e.GetPosition(stageHost);
                    double stageScale = (stageHostSize - 24) / 512.0;
                    double hx = (p.X - 12) / stageScale, hy = (p.Y - 12) / stageScale;
                    double old = sx;
                    sx = Math.Max(0.5, Math.Min(8.0, sx * (e.Delta > 0 ? 1.16 : 0.86)));
                    double lx = (hx - tx) / old, ly = (hy - ty) / old;
                    tx = hx - lx * sx;
                    ty = hy - ly * sx;
                    updateTransform();
                }
                e.Handled = true;
            };
            stageHost.KeyDown += (s, e) =>
            {
                bool handled = true;
                if (_view3D)
                {
                    double step = 28 / Math.Max(0.3, _zoom3D);
                    if (e.Key == Key.W) _pan3DY += step;
                    else if (e.Key == Key.S) _pan3DY -= step;
                    else if (e.Key == Key.A) _pan3DX += step;
                    else if (e.Key == Key.D) _pan3DX -= step;
                    else if (e.Key == Key.Q) _zoom3D = Math.Max(0.25, _zoom3D * 0.9);
                    else if (e.Key == Key.E) _zoom3D = Math.Min(4.5, _zoom3D * 1.1);
                    else if (e.Key == Key.R) { _yaw = -42; _pitch = 38; _zoom3D = 1; _pan3DX = 0; _pan3DY = 0; }
                    else handled = false;
                    if (handled) { request3D(); e.Handled = true; }
                }
                else
                {
                    double step = 42 / sx;
                    if (e.Key == Key.W) ty += 42;
                    else if (e.Key == Key.S) ty -= 42;
                    else if (e.Key == Key.A) tx += 42;
                    else if (e.Key == Key.D) tx -= 42;
                    else if (e.Key == Key.Q) sx = Math.Max(0.5, sx * 0.88);
                    else if (e.Key == Key.E) sx = Math.Min(8.0, sx * 1.14);
                    else if (e.Key == Key.R) { sx = 1; tx = 0; ty = 0; }
                    else handled = false;
                    if (handled) { updateTransform(); e.Handled = true; }
                }
            };

            // 初始化视图
            updateModeUi();
            rebuildSideControls();

            if (needLoad)
            {
                loading.Visibility = Visibility.Visible;
                statusLbl.Text = KclL.T("正在读取存档区域：", "Loading regions: ") + (w.Name ?? "") + " · " + _dim;
                string dimCapture = _dim;
                string worldPath = w.Path;
                var mapWatch = System.Diagnostics.Stopwatch.StartNew();
                Boot.Log("map: load start " + worldPath + " " + dimCapture);
                var task = Task.Run(() =>
                {
                    var loaded = NbtMap.LoadMap(worldPath, dimCapture, spawnCX, spawnCZ, 12);
                    Boot.Log("map: LoadMap done chunks=" + (loaded != null ? loaded.Chunks.Count : -1) + " ms=" + mapWatch.ElapsedMilliseconds);
                    byte[] bytes = NbtMap.BuildBitmapBytes(loaded, _biomeMode, _hillshade, _sliceY);
                    Boot.Log("map: bitmap done ms=" + mapWatch.ElapsedMilliseconds);
                    return new KeyValuePair<MapData, byte[]>(loaded, bytes);
                });
                task.ContinueWith(t =>
                {
                    Boot.Log("map: continue faulted=" + t.IsFaulted + " canceled=" + t.IsCanceled + " ms=" + mapWatch.ElapsedMilliseconds + (t.Exception != null ? " err=" + KclUtil.CleanError(t.Exception) : ""));
                    try
                    {
                        stageHost.Dispatcher.BeginInvoke(new Action(() =>
                        {
                            loading.Visibility = Visibility.Collapsed;
                            if (t.IsFaulted || t.Result.Key == null)
                            {
                                statusLbl.Text = KclL.T("读取地图失败：", "Failed to read map: ") + (t.Exception != null ? KclUtil.CleanError(t.Exception) : "?");
                                return;
                            }
                            _mapData = t.Result.Key;
                            _mapKey = worldPath + "|" + dimCapture;
                            int chunks = _mapData.Chunks.Count;
                            if (chunks == 0)
                                statusLbl.Text = KclL.T("这个维度没有已探索的区块（", "No explored chunks in this dimension (") + NbtMap.ResolveRegionDir(worldPath, dimCapture) + "）";
                            else
                                statusLbl.Text = KclL.T("已读取 ", "Loaded ") + chunks + KclL.T(" 个区块 · 点击地图选择方块 · 滚轮缩放 · 拖动平移 · WASD/QE 自由查看", " chunks · click to pick · wheel zoom · drag pan · WASD/QE");
                            if (_view3D) request3D();
                            else
                            {
                                mapImg.Source = NbtMap.ToBitmap(t.Result.Value, _mapData.Size);
                                drawOverlay();
                            }
                            rebuildSideControls();
                        }));
                    }
                    catch (Exception mapEx) { Boot.Log("map: continue error " + KclUtil.CleanError(mapEx)); }
                });
            }
            else
            {
                if (_view3D) request3D();
                else { apply2D(); }
            }
            if (_mapData != null && !needLoad)
                statusLbl.Text = KclL.T("已读取 ", "Loaded ") + _mapData.Chunks.Count + KclL.T(" 个区块 · 点击地图选择方块 · 滚轮缩放 · 拖动平移 · WASD/QE 自由查看", " chunks · click to pick · wheel zoom · drag pan · WASD/QE");

            return sp;
        }

        private static int FloorDiv(int a, int b)
        {
            int q = a / b;
            if ((a % b != 0) && ((a < 0) ^ (b < 0))) q--;
            return q;
        }

        private static Border Margin(Border b, double left) { b.Margin = new Thickness(left, 0, 0, 0); return b; }

        private static string ShortStructureName(string raw)
        {
            string s = MapPalette.Short(raw ?? "").ToLowerInvariant();
            if (s.Contains("village")) return "村庄";
            if (s.Contains("fortress")) return "下界要塞";
            if (s.Contains("bastion")) return "堡垒遗迹";
            if (s.Contains("stronghold")) return "要塞";
            if (s.Contains("mansion")) return "林地府邸";
            if (s.Contains("monument")) return "海底神殿";
            if (s.Contains("mineshaft")) return "废弃矿井";
            if (s.Contains("ancient_city")) return "远古城市";
            if (s.Contains("ruined_portal")) return "废弃传送门";
            if (s.Contains("temple")) return s.Contains("jungle") ? "丛林神庙" : "沙漠神殿";
            if (s.Contains("witch")) return "女巫小屋";
            if (s.Contains("igloo")) return "雪屋";
            if (s.Contains("pillager") || s.Contains("outpost")) return "掠夺者前哨";
            if (s.Contains("shipwreck")) return "沉船";
            if (s.Contains("buried_treasure")) return "埋藏的宝藏";
            if (s.Contains("ocean_ruin")) return "海底废墟";
            if (s.Contains("trail_ruins")) return "古迹废墟";
            if (s.Contains("trial_chambers")) return "试炼密室";
            if (s.Contains("end_city")) return "末地城";
            return s.Length > 12 ? s.Substring(0, 12) : s;
        }

        // ================================================================== 存档列表预览（31）

        public static UIElement BuildSaves()
        {
            var sp = KclUi.PageStack();
            sp.Children.Add(KclUi.Header(
                KclL.T("世界与存档", "Worlds & Saves"),
                KclL.T("存档列表直接预览地图 · 一键启动对应版本并进入存档", "Map previews in the save list · one-click launch into a world")));
            var worlds = WorldData.AllWorlds();
            var toolbar = new WrapPanel();
            toolbar.Children.Add(KclUi.Button(KclL.T("刷新存档列表", "Refresh worlds"), () => { WorldData.Invalidate(); KclHub.Open("saves", false, true); }, true, 12));
            toolbar.Children.Add(Margin(KclUi.Button(KclL.T("打开世界探索器", "Open World Explorer"), () => KclHub.OpenWorldMap(null, false), false, 12), 8));
            var sel = KclUtil.Selected;
            var info = KclUi.Label(sel != null ? KclL.T("当前选中版本：", "Selected instance: ") + sel.Name : KclL.T("未选中版本", "No instance selected"), 11, false, true);
            info.VerticalAlignment = VerticalAlignment.Center;
            info.Margin = new Thickness(8, 0, 0, 0);
            toolbar.Children.Add(info);
            sp.Children.Add(KclUi.AddClickPadding(toolbar, 0));

            // 存档参数修改（难度 / 游戏模式）
            if (worlds.Count > 0)
            {
                var pn = new StackPanel();
                pn.Children.Add(KclUi.Label(KclL.T("存档参数修改", "Save parameter editor"), 14.5, true));
                pn.Children.Add(KclUi.Label(KclL.T("直接修改 level.dat 中的难度与游戏模式（修改前自动保留 level.dat.kclbak 备份）。", "Edits difficulty & game mode in level.dat (keeps a level.dat.kclbak backup first)."), 10.6, false, true));
                var pr = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 8, 0, 0) };
                var wCombo = new System.Windows.Controls.ComboBox { Width = 240, HorizontalAlignment = HorizontalAlignment.Left, FontSize = 12 };
                foreach (var w in worlds) wCombo.Items.Add(w.Name + "  ·  " + w.FolderName);
                wCombo.SelectedIndex = 0;
                pr.Children.Add(wCombo);
                var curLabel = KclUi.Label("", 11.5, true);
                curLabel.VerticalAlignment = VerticalAlignment.Center;
                curLabel.Margin = new Thickness(12, 0, 0, 0);
                pr.Children.Add(curLabel);
                pn.Children.Add(pr);
                var picked = worlds[0];
                int curDiff = -1, curGm = -1;
                Action refreshParams = () =>
                {
                    int d, g;
                    SaveParamEditor.TryGetParams(picked.Path, out d, out g);
                    curDiff = d; curGm = g;
                    string ds = d >= 0 && d < 4 ? SaveParamEditor.DifficultyNames[d] : KclL.T("读取失败", "Unknown");
                    string gs = g >= 0 && g < 4 ? SaveParamEditor.GameModeNames[g] : KclL.T("读取失败", "Unknown");
                    curLabel.Text = KclL.T("当前：", "Current: ") + ds + "  ·  " + gs;
                };
                wCombo.SelectionChanged += (s, e) =>
                {
                    int idx = wCombo.SelectedIndex;
                    if (idx >= 0 && idx < worlds.Count) { picked = worlds[idx]; refreshParams(); }
                };
                refreshParams();
                var diffRow = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) };
                diffRow.Children.Add(KclUi.Label(KclL.T("难度：", "Difficulty: "), 11.5, true));
                for (int i = 0; i < 4; i++)
                {
                    int val = i;
                    var b = KclUi.Button(SaveParamEditor.DifficultyNames[i], () =>
                    {
                        if (SaveParamEditor.SetParam(picked.Path, "Difficulty", val)) { refreshParams(); WorldData.Invalidate(); KclHub.ShowToast(KclL.T("难度已修改为：", "Difficulty set to ") + SaveParamEditor.DifficultyNames[val]); }
                        else KclHub.ShowToast(KclL.T("修改失败：未找到 level.dat 或字段", "Edit failed"), true);
                    }, false, 11.2, true);
                    b.Margin = new Thickness(6, 0, 0, 0);
                    diffRow.Children.Add(b);
                }
                pn.Children.Add(diffRow);
                var gmRow = new WrapPanel { Margin = new Thickness(0, 6, 0, 0) };
                gmRow.Children.Add(KclUi.Label(KclL.T("模式：", "Game mode: "), 11.5, true));
                for (int i = 0; i < 4; i++)
                {
                    int val = i;
                    var b = KclUi.Button(SaveParamEditor.GameModeNames[i], () =>
                    {
                        if (SaveParamEditor.SetParam(picked.Path, "GameType", val)) { refreshParams(); WorldData.Invalidate(); KclHub.ShowToast(KclL.T("游戏模式已修改为：", "Game mode set to ") + SaveParamEditor.GameModeNames[val]); }
                        else KclHub.ShowToast(KclL.T("修改失败：未找到 level.dat 或字段", "Edit failed"), true);
                    }, false, 11.2, true);
                    b.Margin = new Thickness(6, 0, 0, 0);
                    gmRow.Children.Add(b);
                }
                pn.Children.Add(gmRow);
                var pcard = KclUi.GlassCard(pn, 18, new Thickness(16, 12, 16, 12), 0x24, 0x10);
                pcard.Margin = new Thickness(0, 4, 0, 8);
                sp.Children.Add(pcard);
            }

            if (worlds.Count == 0)
            {
                var em = KclUi.GlassCard(KclUi.Label(KclL.T("没有找到存档。请先在游戏中创建或进入一个世界。", "No worlds found. Create or enter a world first."), 12.5, false, true), 18, new Thickness(16, 14, 16, 14));
                sp.Children.Add(em);
                return KclUi.Scroll(sp, 10);
            }

            foreach (var w in worlds)
            {
                var row = new Grid();
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                var previewBorder = new Border
                {
                    Width = 104, Height = 104, CornerRadius = new CornerRadius(12),
                    Margin = new Thickness(0, 0, 10, 0), Background = new SolidColorBrush(Color.FromArgb(0x50, 0x07, 0x10, 0x20)),
                    BorderBrush = new SolidColorBrush(Color.FromArgb(0x44, 0xFF, 0xFF, 0xFF)), BorderThickness = new Thickness(1)
                };
                var pImg = new Image { Stretch = Stretch.UniformToFill };
                RenderOptions.SetBitmapScalingMode(pImg, BitmapScalingMode.HighQuality);
                var pHint = KclUi.Label("预览…", 10.2, false, true);
                pHint.HorizontalAlignment = HorizontalAlignment.Center;
                pHint.VerticalAlignment = VerticalAlignment.Center;
                var pGrid = new Grid();
                pGrid.Children.Add(pImg);
                pGrid.Children.Add(pHint);
                previewBorder.Child = pGrid;
                row.Children.Add(previewBorder);

                var mid = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) };
                var tr = new StackPanel { Orientation = Orientation.Horizontal };
                tr.Children.Add(KclUi.Label(w.Name ?? "?", 16, true));
                var gm = KclUi.Pill(w.GameMode ?? "?", w.GameMode != null && w.GameMode.Contains("极限") ? KclUi.Bad : KclUi.Good, 9.4);
                gm.Margin = new Thickness(8, 0, 0, 0);
                tr.Children.Add(gm);
                mid.Children.Add(tr);
                string vline = (w.Instance != null ? w.Instance.Name : "") + (string.IsNullOrEmpty(w.LevelVersion) ? "" : "  ·  " + w.LevelVersion) + "  ·  " + w.LastWrite.ToString("yyyy-MM-dd HH:mm");
                mid.Children.Add(KclUi.Label(vline, 10.8, false, true));
                mid.Children.Add(KclUi.Label(KclL.T("种子 ", "Seed ") + w.Seed + "  ·  " + KclL.T("出生点 ", "Spawn ") + w.SpawnX + ", " + w.SpawnY + ", " + w.SpawnZ, 10.5, false, true));
                mid.Children.Add(KclUi.Label(w.FolderName ?? "", 10.0, false, true, false));
                Grid.SetColumn(mid, 1);
                row.Children.Add(mid);

                var acts = new WrapPanel { Width = 196, VerticalAlignment = VerticalAlignment.Center };
                acts.Children.Add(KclUi.Button(KclL.T("继续游玩", "Continue"), () =>
                {
                    KclHub.Close();
                    KclUtil.QuickPlaySave(w.Instance, w.FolderName);
                }, true, 10.8, true));
                acts.Children.Add(Margin(KclUi.Button(KclL.T("查看地图", "Map"), () => KclHub.OpenWorldMap(w.Path, false), false, 10.8, true), 6));
                acts.Children.Add(Margin(KclUi.Button("3D", () => KclHub.OpenWorldMap(w.Path, true), false, 10.8, true), 6));
                acts.Children.Add(Margin(KclUi.Button(KclL.T("目录", "Folder"), () => KclUtil.OpenPath(w.Path), false, 10.8, true), 6));
                Grid.SetColumn(acts, 2);
                row.Children.Add(acts);

                var card = KclUi.GlassCard(row, 18, new Thickness(12, 10, 14, 10), 0x24, 0x10);
                card.Margin = new Thickness(0, 5, 0, 5);
                sp.Children.Add(card);

                // 异步地图预览
                string path = w.Path; string dimName = "overworld"; int scx = FloorDiv(w.SpawnX, 16), scz = FloorDiv(w.SpawnZ, 16);
                Task.Run(() =>
                {
                    try
                    {
                        int radius = 4; // 128 格方块，够做缩略图
                        var data = NbtMap.LoadMap(path, dimName, scx, scz, radius);
                        if (data.Chunks.Count == 0) return null;
                        byte[] bytes = NbtMap.BuildBitmapBytes(data, false, true, -1);
                        return NbtMap.ToBitmap(bytes, data.Size);
                    }
                    catch { return null; }
                }).ContinueWith(t =>
                {
                    try
                    {
                        pImg.Dispatcher.BeginInvoke(new Action(() =>
                        {
                            if (!t.IsFaulted && t.Result != null) { pImg.Source = t.Result; pHint.Visibility = Visibility.Collapsed; }
                            else pHint.Text = KclL.T("无预览", "No preview");
                        }));
                    }
                    catch { }
                });
            }
            return KclUi.Scroll(sp, 10);
        }

        // ================================================================== 种子探索器（30）

        public static UIElement BuildSeed()
        {
            var sp = KclUi.PageStack();
            sp.Children.Add(KclUi.Header(
                KclL.T("种子探索器", "Seed Explorer"),
                KclL.T("种子地形模拟预览 · 结构与群系估算 · 出生点定位与未探索区域叠加", "Simulated terrain preview · structure & biome estimates · spawn & overlay")));

            var banner = new StackPanel();
            var bl = KclUi.Label(KclL.T("模拟预览：以下地形、群系与结构位置由确定性噪声与近似规则生成，仅用于寻找灵感，不等同于游戏真实世界生成。", "Simulation notice: terrain, biomes and structure positions below are generated with deterministic noise and approximations; not identical to actual world generation."), 11.2, true);
            bl.Foreground = new SolidColorBrush(Color.FromArgb(0xFF, 0xFF, 0xE2, 0xA8));
            banner.Children.Add(bl);
            sp.Children.Add(KclUi.GlassCard(banner, 14, new Thickness(14, 9, 14, 9), 0x40, 0x18));
            KclUi.AddGap(sp, 10);

            var recent = WorldData.RecentWorlds(1);
            string defSeed = recent.Count > 0 ? recent[0].Seed.ToString() : "123456789";
            string seedText = KclStore.GetString("SeedText", defSeed);
            string dim = KclStore.GetString("SeedDim", "overworld");
            bool colorBiome = KclStore.GetBool("SeedBiome", true);
            bool showStructures = KclStore.GetBool("SeedStructsOn", true);
            long currentSeed = SeedEngine.ParseSeed(seedText);
            List<SimStruct> structures = new List<SimStruct>();

            // 竖排：地图在上，侧栏在下，窄窗口（819 宽）也能完整显示
            var layout = new StackPanel();

            var left = new StackPanel();
            var mapHolder = new Grid { Width = 420, Height = 420, Background = new SolidColorBrush(Color.FromArgb(0x55, 0x06, 0x10, 0x22)), ClipToBounds = true };
            var seedImg = new Image { Width = 420, Height = 420, Stretch = Stretch.Fill };
            RenderOptions.SetBitmapScalingMode(seedImg, BitmapScalingMode.HighQuality);
            var structCanvas = new Canvas { Width = 420, Height = 420, IsHitTestVisible = true, Background = Brushes.Transparent };
            var seedHint = KclUi.Label(KclL.T("点击「生成预览」开始模拟", "Click Generate to simulate"), 13, true);
            seedHint.HorizontalAlignment = HorizontalAlignment.Center; seedHint.VerticalAlignment = VerticalAlignment.Center;
            var seedLoading = KclUi.Label("", 12, true);
            seedLoading.HorizontalAlignment = HorizontalAlignment.Center; seedLoading.VerticalAlignment = VerticalAlignment.Bottom; seedLoading.Margin = new Thickness(0, 0, 0, 12);
            mapHolder.Children.Add(seedImg); mapHolder.Children.Add(structCanvas); mapHolder.Children.Add(seedHint); mapHolder.Children.Add(seedLoading);
            var holderCard = KclUi.GlassCard(mapHolder, 20, new Thickness(0), 0x20, 0x10);
            holderCard.Width = 420; holderCard.Height = 420;
            left.Children.Add(holderCard);
            var coordLbl = KclUi.Label(KclL.T("把鼠标移到地图上查看方块坐标；点击结构点复制 /tp。", "Hover to inspect coordinates; click a structure dot to copy /tp."), 10.5, false, true);
            coordLbl.Margin = new Thickness(4, 6, 0, 0);
            left.Children.Add(coordLbl);
            layout.Children.Add(left);

            var side = new StackPanel { Margin = new Thickness(14, 0, 0, 0), Width = 300 };
            side.Children.Add(KclUi.Label(KclL.T("世界种子", "World seed"), 11, false, true));
            var seedBox = KclUi.InputBox(seedText, KclL.T("数字或任意文本种子", "Number or text seed"), false, double.NaN, 34);
            side.Children.Add(seedBox);
            var sbTb = FindTb(seedBox);
            KclUi.AddGap(side, 8);
            var dimRow = new WrapPanel();
            string[] dims = { "overworld", "nether", "end" };
            string[] dimZh = { "主世界", "下界", "末地" };
            for (int i = 0; i < 3; i++)
            {
                string dd = dims[i];
                var b = KclUi.Button(KclL.T(dimZh[i], dims[i]), () =>
                {
                    KclStore.Set("SeedDim", dd);
                    KclHub.Open("seed", false, true);
                }, false, 11, true);
                if (dd == dim) b.Background = new SolidColorBrush(Color.FromArgb(0xCC, 0x2D, 0x7A, 0xEE));
                b.Margin = new Thickness(0, 0, 6, 0);
                dimRow.Children.Add(b);
            }
            side.Children.Add(dimRow);
            KclUi.AddGap(side, 8);
            var goRow = new WrapPanel();
            goRow.Children.Add(KclUi.Button(KclL.T("生成预览", "Generate"), () =>
            {
                seedText = sbTb != null ? (sbTb.Text ?? "").Trim() : "0";
                if (seedText.Length == 0) seedText = "0";
                KclStore.Set("SeedText", seedText);
                KclStore.Set("SeedDim", dim);
                KclHub.Open("seed", false, true);
            }, true, 12));
            var randBtn = KclUi.Button(KclL.T("随机种子", "Random seed"), () =>
            {
                long r = new Random().Next(1, int.MaxValue);
                if (sbTb != null) sbTb.Text = r.ToString();
                KclStore.Set("SeedText", r.ToString());
                KclStore.Set("SeedDim", dim);
                KclHub.Open("seed", false, true);
            }, false, 12);
            randBtn.Margin = new Thickness(6, 0, 0, 0);
            goRow.Children.Add(randBtn);
            var copySeed = KclUi.Button(KclL.T("复制种子", "Copy seed"), () => { try { Clipboard.SetText(seedText); KclMotion.Toast(KclL.T("种子已复制", "Seed copied")); } catch { } }, false, 12);
            copySeed.Margin = new Thickness(6, 0, 0, 0);
            goRow.Children.Add(copySeed);
            side.Children.Add(goRow);
            KclUi.AddGap(side, 8);

            side.Children.Add(KclUi.Label(KclL.T("预览与叠加", "Preview & overlays"), 11.5, true));
            side.Children.Add(KclUi.SettingRow(KclL.T("群系着色", "Biome colors"), KclL.T("关闭后按地形高度着色。", "Off colors by elevation."),
                KclUi.Toggle(colorBiome, v => { KclStore.Set("SeedBiome", v); KclHub.Open("seed", false, true); })));
            side.Children.Add(KclUi.SettingRow(KclL.T("在存档地图叠加未探索预测", "Overlay on world map"), KclL.T("打开世界探索器时，未知区块会显示模拟预测底色。", "Show simulated tint in unexplored chunks on World Map."),
                KclUi.Toggle(KclStore.GetBool("SeedOverlay", false), v => { KclStore.Set("SeedOverlay", v); KclMotion.Toast(v ? KclL.T("已开启地图预测叠加", "Map overlay enabled") : KclL.T("已关闭地图预测叠加", "Map overlay disabled")); })));
            side.Children.Add(KclUi.SettingRow(KclL.T("显示结构标记", "Show structure dots"), KclL.T("在预览图上标出估算结构。", "Draw estimated structures."),
                KclUi.Toggle(showStructures, v => { KclStore.Set("SeedStructsOn", v); KclHub.Open("seed", false, true); })));
            KclUi.AddGap(side, 6);

            // 出生点
            var spawnInfo = new StackPanel();
            double sy0 = SeedEngine.SurfaceY(currentSeed, 0, 0);
            spawnInfo.Children.Add(KclUi.Label(KclL.T("估算出生点", "Estimated spawn"), 12.5, true));
            spawnInfo.Children.Add(KclUi.Label("X 0  ·  Y " + sy0.ToString("0") + "  ·  Z 0", 12, true));
            var spawnRow = new WrapPanel { Margin = new Thickness(0, 5, 0, 0) };
            spawnRow.Children.Add(KclUi.Button(KclL.T("复制出生点 /tp", "Copy spawn /tp"), () =>
            {
                string tp = "/tp @s 0 " + sy0.ToString("0") + " 0";
                try { Clipboard.SetText(tp); KclMotion.Toast(KclL.T("已复制：", "Copied: ") + tp); } catch { }
            }, false, 11, true));
            spawnInfo.Children.Add(spawnRow);
            side.Children.Add(spawnInfo);
            KclUi.AddGap(side, 8);

            // 结构列表
            var structList = new StackPanel();
            side.Children.Add(structList);
            KclUi.AddGap(side, 6);

            // 模组/数据包预测
            var modPanel = new StackPanel();
            modPanel.Children.Add(KclUi.Label(KclL.T("模组 / 数据包预测", "Mod / datapack prediction"), 12, true));
            var inst = KclUtil.Selected;
            var modHits = ScanStructureAddons(inst, recent.Count > 0 ? recent[0].Path : null);
            var modTxt = modHits.Count == 0
                ? KclL.T("未发现结构类模组或数据包；以上估算仅基于原版规则。", "No structure mods/datapacks detected; estimates use vanilla-like rules.")
                : KclL.T("检测到可能增加结构的模组/数据包：", "Structure-affecting mods/datapacks detected: ") + string.Join("、", modHits.Take(6)) + KclL.T("。这些内容不在模拟预览中，请以游戏实际为准。", ". Not simulated here.");
            modPanel.Children.Add(KclUi.Label(modTxt, 10.4, false, true));
            side.Children.Add(modPanel);

            var sideScroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Hidden, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Height = 380, Width = 460, Margin = new Thickness(0, 10, 0, 0), Content = side, Padding = new Thickness(0, 0, 8, 0) };
            side.Margin = new Thickness(14, 4, 0, 0); side.Width = 440;
            layout.Children.Add(sideScroll);
            sp.Children.Add(layout);

            // 生成模拟地形与结构
            const int size = 420;
            const int regionBlocks = 2400; // ±1200 方块
            structures = SeedEngine.FindStructures(currentSeed, dim);
            Dictionary<SimStruct, Border> dots = new Dictionary<SimStruct, Border>();
            Action drawStructDots = () =>
            {
                structCanvas.Children.Clear();
                dots.Clear();
                if (!showStructures) return;
                foreach (var s in structures)
                {
                    double px = 210 + s.X * (210.0 / (regionBlocks / 2.0));
                    double pz = 210 + s.Z * (210.0 / (regionBlocks / 2.0));
                    if (px < 4 || pz < 4 || px > size - 4 || pz > size - 4) continue;
                    var col = SeedEngine.StructureColor(s.Type);
                    var dot = new Border
                    {
                        Width = 13, Height = 13, CornerRadius = new CornerRadius(7),
                        Background = new SolidColorBrush(col), BorderBrush = Brushes.White, BorderThickness = new Thickness(1.5),
                        Cursor = Cursors.Hand, Tag = s
                    };
                    dot.ToolTip = s.Label + "\nX " + s.X + "  Y " + s.Y + "  Z " + s.Z;
                    dot.MouseLeftButtonUp += (ss, ee) =>
                    {
                        ee.Handled = true;
                        string tp = "/tp @s " + s.X + " " + s.Y + " " + s.Z;
                        try { Clipboard.SetText(tp); KclMotion.Toast(s.Label + "  " + tp); } catch { }
                    };
                    Canvas.SetLeft(dot, px - 6.5); Canvas.SetTop(dot, pz - 6.5);
                    structCanvas.Children.Add(dot);
                    dots[s] = dot;
                }
            };

            // 侧栏结构条目
            if (structures.Count == 0)
                structList.Children.Add(KclUi.Label(KclL.T("在附近范围内没有估算出结构。", "No structures estimated nearby."), 10.5, false, true));
            else
            {
                structList.Children.Add(KclUi.Label(KclL.T("估算结构", "Estimated structures") + " (" + structures.Count + ")", 11.5, true));
                foreach (var g in structures.GroupBy(s => s.Label).Take(12))
                {
                    var first = g.First();
                    var link = KclUi.LinkButton("• " + g.Key + " ×" + g.Count() + "  (" + first.X + ", " + first.Z + ")", () =>
                    {
                        try { Clipboard.SetText("/tp @s " + first.X + " " + first.Y + " " + first.Z); KclMotion.Toast(KclL.T("已复制：", "Copied: ") + g.Key); } catch { }
                    }, 10.6);
                    link.Margin = new Thickness(0, 2, 0, 2);
                    structList.Children.Add(link);
                }
            }

            // 后台生成位图
            seedHint.Visibility = Visibility.Collapsed;
            seedLoading.Text = KclL.T("正在生成模拟预览…", "Generating simulated preview…");
            long seedForTask = currentSeed; bool cMode = colorBiome;
            Task.Run(() =>
            {
                int pixels = 384;
                return SeedEngine.RenderSeedBitmap(seedForTask, pixels, regionBlocks, cMode);
            }).ContinueWith(t =>
            {
                try
                {
                    seedImg.Dispatcher.BeginInvoke(new Action(() =>
                    {
                        seedLoading.Text = "";
                        if (!t.IsFaulted && t.Result != null)
                        {
                            seedImg.Source = t.Result;
                            drawStructDots();
                            coordLbl.Text = KclL.T("种子 ", "Seed ") + seedText + "  ·  " + KclL.T("模拟范围约 ±", "Simulated range ±") + (regionBlocks / 2) + KclL.T(" 方块（预测预览）", " blocks (simulation)");
                        }
                        else seedHint.Visibility = Visibility.Visible;
                    }));
                }
                catch { }
            });

            structCanvas.MouseMove += (s, e) =>
            {
                var p = e.GetPosition(structCanvas);
                double wx = (p.X - 210) / (210.0 / (regionBlocks / 2.0));
                double wz = (p.Y - 210) / (210.0 / (regionBlocks / 2.0));
                string biome;
                SeedEngine.BiomeColorAt(seedForTask, wx, wz, out biome);
                coordLbl.Text = "X " + wx.ToString("0") + "   Z " + wz.ToString("0") + "   ·   " + KclL.T("模拟群系 ", "Simulated biome ") + MapPalette.Short(biome) + KclL.T("  ·  点击结构点复制 /tp", "  ·  click structure dot to copy /tp");
            };
            return sp;
        }

        private static TextBox FindTb(DependencyObject root)
        {
            if (root == null) return null;
            var t = root as TextBox;
            if (t != null) return t;
            int n = 0; try { n = VisualTreeHelper.GetChildrenCount(root); } catch { }
            for (int i = 0; i < n; i++) { var r = FindTb(VisualTreeHelper.GetChild(root, i)); if (r != null) return r; }
            return null;
        }

        private static List<string> ScanStructureAddons(ModMinecraft.McInstance inst, string worldPath)
        {
            var hits = new List<string>();
            try
            {
                if (inst != null)
                {
                    var dirs = new List<string>();
                    if (!string.IsNullOrEmpty(inst.PathIndie)) dirs.Add(Path.Combine(inst.PathIndie, "mods"));
                    if (!string.IsNullOrEmpty(inst.PathVersion)) dirs.Add(Path.Combine(inst.PathVersion, "mods"));
                    string[] keys = { "structure", "yung", "terralith", "repurposed", "towns", "village", "dungeon", "incendium", "nullscape", "starmute", "ecology", "mvs" };
                    foreach (var d in dirs.Distinct(StringComparer.OrdinalIgnoreCase))
                    {
                        if (!Directory.Exists(d)) continue;
                        foreach (var f in Directory.GetFiles(d, "*.jar"))
                        {
                            string n = Path.GetFileNameWithoutExtension(f).ToLowerInvariant();
                            if (keys.Any(k => n.Contains(k))) hits.Add(Path.GetFileNameWithoutExtension(f));
                        }
                    }
                }
                if (!string.IsNullOrEmpty(worldPath))
                {
                    string dp = Path.Combine(worldPath, "datapacks");
                    if (Directory.Exists(dp))
                    {
                        foreach (var f in Directory.GetFiles(dp).Take(6))
                            hits.Add(Path.GetFileNameWithoutExtension(f) + KclL.T("（数据包）", " (datapack)"));
                    }
                }
            }
            catch { }
            return hits.Distinct().Take(8).ToList();
        }

        public static UIElement BuildSchematics()
        {
            return SchematicPage.Build();
        }
    }

    /// <summary>简单横向流式面板（避免引入额外命名空间冲突）。</summary>
    internal sealed class PushPanel : StackPanel
    {
        public PushPanel() { Orientation = Orientation.Horizontal; }
    }

    /// <summary>合并高频位图渲染任务：只保留最新请求。</summary>
    internal sealed class CoalescedRenderer
    {
        private bool _running;
        private bool _pending;
        private Func<BitmapSource> _work;
        private Action<BitmapSource> _apply;

        public void Request(Func<BitmapSource> work, Action<BitmapSource> apply)
        {
            _work = work; _apply = apply; _pending = true;
            if (_running) return;
            _running = true;
            Pump();
        }

        private void Pump()
        {
            if (!_pending) { _running = false; return; }
            var work = _work; var apply = _apply; _pending = false;
            Task.Run(() =>
            {
                BitmapSource bmp = null;
                try { bmp = work(); } catch { }
                try
                {
                    if (apply != null)
                    {
                        var d = System.Windows.Application.Current != null ? System.Windows.Application.Current.Dispatcher : null;
                        if (d != null) d.BeginInvoke(new Action(() => { try { apply(bmp); } catch { } }));
                    }
                }
                catch { }
            }).ContinueWith(t => { Pump(); });
        }
    }

    /// <summary>世界与投影 3D 预览共用的等轴测软件渲染器。</summary>
    internal static class TerrainIsoRenderer
    {
        public static BitmapSource Render(MapData data, bool biomeMode, double yawDeg, double pitchDeg, double zoom, double panX, double panY, int width, int height, int sliceY, bool shade)
        {
            try
            {
                int size = data.Size;
                int N = 96;
                int step = Math.Max(1, size / N);
                int grid = size / step;
                double[,] hs = new double[grid, grid];
                bool[,] has = new bool[grid, grid];
                Color[,] cols = new Color[grid, grid];
                double minH = double.MaxValue, maxH = double.MinValue;
                for (int gz = 0; gz < grid; gz++)
                {
                    for (int gx = 0; gx < grid; gx++)
                    {
                        int px = Math.Min(size - 1, gx * step + step / 2);
                        int pz = Math.Min(size - 1, gz * step + step / 2);
                        int cx = data.MinCX + (px >> 4), cz = data.MinCZ + (pz >> 4);
                        var mc = data.Get(cx, cz);
                        if (mc == null) continue;
                        int col = (pz & 15) * 16 + (px & 15);
                        short h = mc.Heights[col];
                        if (h < 0) continue;
                        if (sliceY >= 0 && h < sliceY) { has[gx, gz] = false; continue; }
                        has[gx, gz] = true;
                        hs[gx, gz] = h;
                        if (h < minH) minH = h;
                        if (h > maxH) maxH = h;
                        cols[gx, gz] = biomeMode ? MapPalette.BiomeColor(MapPalette.BiomeName(mc.BiomeIds[col])) : MapPalette.BlockColor(MapPalette.BlockName(mc.TopIds[col]));
                    }
                }
                if (minH == double.MaxValue) minH = 0;
                if (maxH == double.MinValue) maxH = 64;

                double yaw = yawDeg * Math.PI / 180.0;
                double pitch = Math.Max(8, Math.Min(90, pitchDeg)) * Math.PI / 180.0;
                double cy = Math.Cos(yaw), sy = Math.Sin(yaw);
                double sp = Math.Sin(pitch), cp = Math.Cos(pitch);
                double halfW = size / 2.0, halfD = size / 2.0;
                double scaleX = Math.Max(1, width - 60), scaleY = Math.Max(1, height - 60);
                // 以地形中心为基准；先计算缩放
                double extX = 0, extZ = 0, extY = 0;
                for (int gz = 0; gz < grid; gz += 4)
                    for (int gx = 0; gx < grid; gx += 4)
                    {
                        double wx = (gx + 0.5) * step - halfW;
                        double wz = (gz + 0.5) * step - halfD;
                        double x1 = wx * cy - wz * sy;
                        double z1 = (wx * sy + wz * cy) * sp - (hs[gx, gz] - minH) * cp * 1.15;
                        if (Math.Abs(x1) > extX) extX = Math.Abs(x1);
                        if (Math.Abs(z1) > extZ) extZ = Math.Abs(z1);
                    }
                extX = Math.Max(extX * 2, size * 0.35);
                extZ = Math.Max(extZ * 2, 60);
                double scale = Math.Min(scaleX / extX, scaleY / extZ) * zoom;
                double ox = width / 2.0 + panX;
                double oy = height / 2.0 + panY;

                Func<double, double, double, Point> project = (wx, wz, y) =>
                {
                    double x1 = wx * cy - wz * sy;
                    double z1 = (wx * sy + wz * cy) * sp - y * cp * 1.15;
                    return new Point(ox + x1 * scale, oy + z1 * scale);
                };

                // 收集四边形
                var quads = new List<IsoQuad>(grid * grid);
                for (int gz = 0; gz < grid - 1; gz++)
                {
                    for (int gx = 0; gx < grid - 1; gx++)
                    {
                        if (!has[gx, gz] || !has[gx + 1, gz] || !has[gx + 1, gz + 1] || !has[gx, gz + 1]) continue;
                        double wx0 = gx * step - halfW, wz0 = gz * step - halfD;
                        double wx1 = (gx + 1) * step - halfW, wz1 = (gz + 1) * step - halfD;
                        double y0 = hs[gx, gz], y1 = hs[gx + 1, gz], y2 = hs[gx + 1, gz + 1], y3 = hs[gx, gz + 1];
                        Point p0 = project(wx0, wz0, y0 - minH);
                        Point p1 = project(wx1, wz0, y1 - minH);
                        Point p2 = project(wx1, wz1, y2 - minH);
                        Point p3 = project(wx0, wz1, y3 - minH);
                        double midX = (wx0 + wx1) / 2, midZ = (wz0 + wz1) / 2;
                        double depth = midX * sy + midZ * cy;
                        Color c = cols[gx, gz];
                        double f = 1.0;
                        if (shade)
                        {
                            double slope = (y0 + y2) - (y1 - 0) - (y3 - 0);
                            // 光源来自西北：计算相邻高度差
                            f = 0.88 + Math.Max(-0.28, Math.Min(0.28, (y0 - y1 + y0 - y3) * 0.015));
                            f += (y0 - minH) / Math.Max(1, (maxH - minH)) * 0.14;
                        }
                        quads.Add(new IsoQuad
                        {
                            P0 = p0, P1 = p1, P2 = p2, P3 = p3, Depth = depth,
                            Color = Color.FromRgb((byte)Math.Min(255, c.R * f), (byte)Math.Min(255, c.G * f), (byte)Math.Min(255, c.B * f))
                        });
                    }
                }
                quads.Sort((a, b) => b.Depth.CompareTo(a.Depth));
                var dv = new DrawingVisual();
                using (var dc = dv.RenderOpen())
                {
                    dc.DrawRectangle(new LinearGradientBrush(Color.FromRgb(0x0A, 0x1A, 0x30), Color.FromRgb(0x11, 0x2C, 0x4E), 90), null, new Rect(0, 0, width, height));
                    foreach (var q in quads)
                    {
                        var geo = new StreamGeometry();
                        using (var gc = geo.Open())
                        {
                            gc.BeginFigure(q.P0, true, true);
                            gc.LineTo(q.P1, true, true);
                            gc.LineTo(q.P2, true, true);
                            gc.LineTo(q.P3, true, true);
                        }
                        geo.Freeze();
                        var fill = new SolidColorBrush(q.Color); fill.Freeze();
                        dc.DrawGeometry(fill, null, geo);
                    }
                }
                var rtb = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
                rtb.Render(dv); rtb.Freeze();
                return rtb;
            }
            catch { return null; }
        }

        private struct IsoQuad
        {
            public Point P0, P1, P2, P3;
            public double Depth;
            public Color Color;
        }
    }

    /// <summary>确定性种子模拟引擎（标注为模拟预览）。</summary>
    internal static class SeedEngine
    {
        public static long ParseSeed(string s)
        {
            if (string.IsNullOrEmpty(s)) return 0;
            s = s.Trim();
            long l;
            if (long.TryParse(s, out l)) return l;
            unchecked
            {
                int h = 0;
                foreach (char c in s) h = 31 * h + c;
                return h;
            }
        }

        public static bool IsSlimeChunk(long seed, int cx, int cz)
        {
            unchecked
            {
                long k = seed + (long)(cx * cx * 0x4c1906) + (long)(cx * 0x5ac0db) + (long)(cz * cz * 0x4307a7L) + (long)(cz * 0x5f24f) ^ 0x3ad8025fL;
                var r = new Random((int)(k ^ (k >> 32)));
                return r.Next(10) == 0;
            }
        }

        private static double Hash2(long seed, int x, int z)
        {
            unchecked
            {
                ulong h = (ulong)seed ^ ((ulong)(uint)x * 0x9E3779B97F4A7C15UL) ^ ((ulong)(uint)z * 0xC2B2AE3D27D4EB4FUL);
                h += 0x9E3779B97F4A7C15UL;
                h = (h ^ (h >> 30)) * 0xBF58476D1CE4E5B9UL;
                h = (h ^ (h >> 27)) * 0x94D049BB133111EBUL;
                h ^= h >> 31;
                return (h & 0xFFFFFFUL) / (double)0x1000000UL;
            }
        }

        private static double ValueNoise(long seed, double x, double z)
        {
            int xi = (int)Math.Floor(x), zi = (int)Math.Floor(z);
            double fx = x - xi, fz = z - zi;
            double u = fx * fx * (3 - 2 * fx), v = fz * fz * (3 - 2 * fz);
            double a = Hash2(seed, xi, zi), b = Hash2(seed, xi + 1, zi), c = Hash2(seed, xi, zi + 1), d = Hash2(seed, xi + 1, zi + 1);
            return (a + (b - a) * u) + ((c + (d - c) * u) - (a + (b - a) * u)) * v;
        }

        private static double Noise(long seed, double wx, double wz, double scale, int octaves)
        {
            double total = 0, amp = 1, norm = 0, f = 1.0 / scale;
            for (int i = 0; i < octaves; i++)
            {
                total += ValueNoise(seed + i * 9187L, wx * f, wz * f) * amp;
                norm += amp; amp *= 0.5; f *= 2.0;
            }
            return total / norm; // 0..1
        }

        public static double Elevation(long seed, double wx, double wz)
        {
            double n = Noise(seed, wx, wz, 260, 4);
            double n2 = Noise(seed ^ 0x51A7L, wx, wz, 70, 2);
            return (n - 0.5) * 1.8 + (n2 - 0.5) * 0.35; // 约 -1..1
        }

        public static double SurfaceY(long seed, double wx, double wz)
        {
            double e = Elevation(seed, wx, wz);
            return Math.Round(Math.Max(32, Math.Min(220, 63 + e * 42)));
        }

        public static Color BiomeColorAt(long seed, double wx, double wz, out string biome)
        {
            double e = Elevation(seed, wx, wz);
            double temp = Noise(seed ^ 0xA53L, wx, wz, 520, 3) - 0.5;
            double hum = Noise(seed ^ 0x77CL, wx, wz, 430, 3) - 0.5;
            if (e < -0.33) biome = "minecraft:deep_ocean";
            else if (e < -0.22) biome = "minecraft:ocean";
            else if (e < -0.17) biome = "minecraft:beach";
            else if (e > 0.46) biome = temp < -0.08 ? "minecraft:jagged_peaks" : "minecraft:windswept_hills";
            else if (temp < -0.22) biome = hum > 0.05 ? "minecraft:taiga" : "minecraft:snowy_plains";
            else if (temp > 0.2 && hum < -0.08) biome = "minecraft:desert";
            else if (temp > 0.16 && hum < 0.06) biome = "minecraft:badlands";
            else if (hum > 0.16) biome = temp > 0.12 ? "minecraft:jungle" : "minecraft:dark_forest";
            else if (hum > 0.02) biome = "minecraft:forest";
            else if (hum > -0.08) biome = "minecraft:plains";
            else biome = "minecraft:savanna";
            return MapPalette.BiomeColor(biome);
        }

        public static BitmapSource RenderSeedBitmap(long seed, int pixels, int regionBlocks, bool colorBiome)
        {
            try
            {
                var pixelsBuf = new byte[pixels * pixels * 4];
                double scale = (double)regionBlocks / pixels;
                double half = pixels / 2.0;
                double[,] elev = new double[pixels, pixels];
                for (int pz = 0; pz < pixels; pz++)
                {
                    double wz = (pz - half) * scale;
                    for (int px = 0; px < pixels; px++)
                    {
                        double wx = (px - half) * scale;
                        double e = Elevation(seed, wx, wz);
                        elev[px, pz] = e;
                        Color c;
                        if (colorBiome || e < -0.2)
                        {
                            string b;
                            c = BiomeColorAt(seed, wx, wz, out b);
                        }
                        else
                        {
                            double h = Math.Max(0, Math.Min(1, (e + 0.3) / 0.9));
                            c = Color.FromRgb((byte)(90 + 80 * h), (byte)(120 + 70 * h), (byte)(80 + 60 * h));
                        }
                        // 高度光照
                        if (px > 0 && pz > 0)
                        {
                            double dh = e - elev[px - 1, pz - 1];
                            double f = 1.0 + Math.Max(-0.3, Math.Min(0.3, -dh * 2.2));
                            c = Color.FromRgb((byte)Math.Min(255, c.R * f), (byte)Math.Min(255, c.G * f), (byte)Math.Min(255, c.B * f));
                        }
                        int idx = (pz * pixels + px) * 4;
                        pixelsBuf[idx] = c.B; pixelsBuf[idx + 1] = c.G; pixelsBuf[idx + 2] = c.R; pixelsBuf[idx + 3] = 0xFF;
                    }
                }
                var wb = new WriteableBitmap(pixels, pixels, 96, 96, PixelFormats.Bgra32, null);
                wb.WritePixels(new Int32Rect(0, 0, pixels, pixels), pixelsBuf, pixels * 4, 0);
                wb.Freeze();
                return wb;
            }
            catch { return null; }
        }

        private static readonly string[][] StructDefs =
        {
            new[] { "village", "村庄", "34", "8", "10387312", "land", "63" },
            new[] { "desert_pyramid", "沙漠神殿", "32", "8", "14357617", "desert", "63" },
            new[] { "jungle_temple", "丛林神庙", "32", "8", "14357619", "jungle", "63" },
            new[] { "witch_hut", "女巫小屋", "32", "8", "14357620", "swamp", "63" },
            new[] { "igloo", "雪屋", "32", "8", "14357618", "snow", "63" },
            new[] { "pillager_outpost", "掠夺者前哨", "32", "8", "165745296", "land", "63" },
            new[] { "ocean_monument", "海底神殿", "32", "5", "10387313", "ocean", "50" },
            new[] { "ruined_portal", "废弃传送门", "40", "15", "34222645", "land", "63" },
            new[] { "ancient_city", "远古城市", "24", "8", "20083232", "land", "-51" },
            new[] { "mineshaft", "废弃矿井", "18", "6", "5452361", "land", "30" },
            new[] { "stronghold", "要塞", "0", "0", "0", "stronghold", "30" }
        };

        private static readonly string[][] NetherDefs =
        {
            new[] { "fortress", "下界要塞", "27", "4", "30084232", "nether", "60" },
            new[] { "bastion_remnant", "堡垒遗迹", "27", "4", "30084233", "nether", "60" },
            new[] { "ruined_portal_nether", "废弃传送门", "40", "15", "34222645", "nether", "60" }
        };

        private static readonly string[][] EndDefs =
        {
            new[] { "end_city", "末地城", "20", "9", "10387313", "end", "70" }
        };

        public static List<SimStruct> FindStructures(long seed, string dim)
        {
            var result = new List<SimStruct>();
            int radius = 1250;
            string[][] defs = dim == "nether" ? NetherDefs : dim == "end" ? EndDefs : StructDefs;
            foreach (var def in defs)
            {
                string type = def[0], zh = def[1];
                if (type == "stronghold")
                {
                    for (int i = 0; i < 3; i++)
                    {
                        double angle = Hash2(seed ^ 0x5EEDL, i, 17) * Math.PI * 2;
                        double dist = 1250 + Hash2(seed ^ 0x5EEDL, i, 91) * 1000;
                        int x = (int)(Math.Cos(angle) * dist), z = (int)(Math.Sin(angle) * dist);
                        result.Add(new SimStruct { Type = type, Label = zh, X = x, Z = z, Y = 30 });
                    }
                    continue;
                }
                int spacing = int.Parse(def[2]) * 16;
                int sep = int.Parse(def[3]) * 16;
                long salt = long.Parse(def[4]);
                string filter = def[5];
                int y = int.Parse(def[6]);
                int rmin = FloorDiv(-radius, spacing), rmax = FloorDiv(radius, spacing);
                for (int rx = rmin; rx <= rmax; rx++)
                {
                    for (int rz = rmin; rz <= rmax; rz++)
                    {
                        long rs = seed ^ salt ^ ((long)rx * 341873128712L) ^ ((long)rz * 132897987541L);
                        double ox = Hash2(rs, 1, 7), oz = Hash2(rs, 5, 13);
                        int x = rx * spacing + (int)(ox * Math.Max(1, spacing - sep)) + sep / 2;
                        int z = rz * spacing + (int)(oz * Math.Max(1, spacing - sep)) + sep / 2;
                        if (Math.Abs(x) > radius || Math.Abs(z) > radius) continue;
                        string biome;
                        BiomeColorAt(seed, x, z, out biome);
                        bool ok = true;
                        switch (filter)
                        {
                            case "land": ok = !biome.Contains("ocean") && !biome.Contains("river"); break;
                            case "desert": ok = biome.Contains("desert") || biome.Contains("badlands"); break;
                            case "jungle": ok = biome.Contains("jungle"); break;
                            case "swamp": ok = biome.Contains("swamp") || biome.Contains("dark_forest"); break;
                            case "snow": ok = biome.Contains("snow") || biome.Contains("frozen") || biome.Contains("taiga"); break;
                            case "ocean": ok = biome.Contains("ocean"); break;
                            case "nether": case "end": ok = true; break;
                        }
                        if (!ok) continue;
                        int sy = y;
                        if (filter != "nether" && filter != "end" && type != "ancient_city" && type != "ocean_monument" && type != "mineshaft")
                            sy = (int)SurfaceY(seed, x, z);
                        result.Add(new SimStruct { Type = type, Label = zh, X = x, Z = z, Y = sy });
                    }
                }
            }
            return result.OrderBy(s => s.X * s.X + s.Z * s.Z).ToList();
        }

        public static Color StructureColor(string type)
        {
            if (type.Contains("village")) return Color.FromRgb(0x7D, 0xDF, 0x8A);
            if (type.Contains("temple") || type.Contains("pyramid")) return Color.FromRgb(0xF0, 0xC0, 0x50);
            if (type.Contains("fortress") || type.Contains("bastion")) return Color.FromRgb(0xE0, 0x6A, 0x5A);
            if (type.Contains("monument")) return Color.FromRgb(0x5C, 0xD8, 0xE8);
            if (type.Contains("stronghold")) return Color.FromRgb(0xB5, 0x9C, 0xFF);
            if (type.Contains("ancient")) return Color.FromRgb(0x4A, 0xC8, 0xC0);
            if (type.Contains("end_city")) return Color.FromRgb(0xE8, 0x9A, 0xF0);
            if (type.Contains("witch")) return Color.FromRgb(0xA0, 0xE0, 0x60);
            if (type.Contains("portal")) return Color.FromRgb(0xC0, 0x8A, 0xFF);
            if (type.Contains("mineshaft")) return Color.FromRgb(0xC8, 0xB8, 0x90);
            return Color.FromRgb(0xFF, 0xC8, 0x80);
        }

        private static int FloorDiv(int a, int b)
        {
            int q = a / b;
            if ((a % b != 0) && ((a < 0) ^ (b < 0))) q--;
            return q;
        }
    }
}