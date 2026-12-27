using System;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace KclGlass
{
    /// <summary>
    /// Minecraft 原版方块字体（assets/minecraft/textures/font/ascii.png 的 8x8 像素字形），
    /// 逐像素绘制成矢量小方块，整数倍缩放保证边缘锐利，带原版风格的右下 1 像素深色字影。
    /// </summary>
    internal sealed class McPixelText : FrameworkElement
    {
        private static readonly bool[,] Ink;
        private static readonly int[] Advances = new int[128];

        static McPixelText()
        {
            for (int i = 0; i < Advances.Length; i++) Advances[i] = 4;
            bool[,] ink = new bool[128, 128];
            try
            {
                using (Stream s = typeof(McPixelText).Assembly.GetManifestResourceStream("KclGlass.mc_ascii.png"))
                {
                    if (s != null)
                    {
                        BitmapDecoder dec = BitmapDecoder.Create(s, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
                        BitmapSource bmp = dec.Frames[0];
                        if (bmp.Format != PixelFormats.Bgra32 && bmp.Format != PixelFormats.Pbgra32)
                            bmp = new FormatConvertedBitmap(bmp, PixelFormats.Bgra32, null, 0);
                        int w = Math.Min(128, bmp.PixelWidth);
                        int h = Math.Min(128, bmp.PixelHeight);
                        int stride = bmp.PixelWidth * 4;
                        byte[] px = new byte[stride * bmp.PixelHeight];
                        bmp.CopyPixels(px, stride, 0);
                        for (int y = 0; y < h; y++)
                        {
                            for (int x = 0; x < w; x++)
                            {
                                byte a = px[y * stride + x * 4 + 3];
                                if (a > 64) ink[x, y] = true;
                            }
                        }
                    }
                }
            }
            catch { }
            Ink = ink;
            for (int c = 32; c <= 126; c++)
            {
                int col = c % 16, row = c / 16;
                int maxCol = -1;
                for (int y = 0; y < 8; y++)
                {
                    for (int x = 0; x < 8; x++)
                    {
                        int ax = col * 8 + x, ay = row * 8 + y;
                        if (ax < 128 && ay < 128 && ink[ax, ay] && x > maxCol) maxCol = x;
                    }
                }
                Advances[c] = maxCol < 0 ? (c == 32 ? 4 : 2) : maxCol + 2; // 字形宽 + 1 像素字距
            }
        }

        private string _text = "";
        private int _scale = 3;
        private Brush _fill = Brushes.White;
        private Brush _shadow = new SolidColorBrush(Color.FromArgb(0xD6, 0x08, 0x11, 0x24));

        public McPixelText()
        {
            SnapsToDevicePixels = true;
            UseLayoutRounding = true;
            IsHitTestVisible = false;
            RenderOptions.SetEdgeMode(this, EdgeMode.Aliased);
            if (_shadow.CanFreeze) _shadow.Freeze();
        }

        public string Text
        {
            get { return _text; }
            set
            {
                string v = value ?? "";
                if (_text == v) return;
                _text = v;
                InvalidateMeasure();
                InvalidateVisual();
            }
        }

        public int Scale
        {
            get { return _scale; }
            set
            {
                int v = Math.Max(1, value);
                if (_scale == v) return;
                _scale = v;
                InvalidateMeasure();
                InvalidateVisual();
            }
        }

        public Brush Fill
        {
            get { return _fill; }
            set { _fill = value ?? Brushes.White; InvalidateVisual(); }
        }

        public Brush Shadow
        {
            get { return _shadow; }
            set { _shadow = value ?? Brushes.Transparent; InvalidateVisual(); }
        }

        public double TextHeight
        {
            get { return 8.0 * _scale; }
        }

        public double TextWidth
        {
            get { return MeasureWidth(_text, _scale); }
        }

        public static double WidthAt(string text, int scale)
        {
            return MeasureWidth(text ?? "", Math.Max(1, scale));
        }

        private static double MeasureWidth(string text, int scale)
        {
            if (string.IsNullOrEmpty(text)) return 0;
            int sum = 0;
            for (int i = 0; i < text.Length; i++)
            {
                int c = text[i];
                if (c < 32 || c > 126) c = 63;
                sum += Advances[c];
            }
            sum -= 1; // 末尾不需要字距
            if (sum < 1) sum = 1;
            return sum * (double)scale;
        }

        protected override Size MeasureOverride(Size availableSize)
        {
            return new Size(TextWidth, TextHeight);
        }

        protected override void OnRender(DrawingContext dc)
        {
            string text = _text;
            if (string.IsNullOrEmpty(text)) return;
            int scale = _scale;
            double x = 0;
            // 先画全部字影，再画正文，避免字影压住前一像素
            for (int pass = 0; pass < 2; pass++)
            {
                Brush brush = pass == 0 ? _shadow : _fill;
                if (brush == null) continue;
                double off = pass == 0 ? scale : 0;
                double cx = x;
                for (int i = 0; i < text.Length; i++)
                {
                    int c = text[i];
                    if (c < 32 || c > 126) c = 63;
                    int col = c % 16, row = c / 16;
                    int adv = Advances[c];
                    int inkW = c == 32 ? 0 : Math.Max(0, adv - 1);
                    for (int gy = 0; gy < 8; gy++)
                    {
                        for (int gx = 0; gx < inkW; gx++)
                        {
                            int ax = col * 8 + gx, ay = row * 8 + gy;
                            if (ax >= 128 || ay >= 128 || !Ink[ax, ay]) continue;
                            dc.DrawRectangle(brush, null, new Rect(cx + gx * scale + off, gy * scale + off, scale, scale));
                        }
                    }
                    cx += adv * scale;
                }
            }
        }
    }
}