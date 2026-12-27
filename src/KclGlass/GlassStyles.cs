using System;
using System.Windows;
using System.Windows.Media;

namespace KclGlass;

internal static class GlassStyles
{
	public static Color WallTop = Color.FromRgb(126, 182, byte.MaxValue);

	public static Color WallMid = Color.FromRgb(110, 168, 245);

	public static Color WallBottom = Color.FromRgb(192, 140, 232);

	public static double WallLum = 0.5;

	public static Color C(uint argb)
	{
		return Color.FromArgb((byte)((argb >> 24) & 0xFF), (byte)((argb >> 16) & 0xFF), (byte)((argb >> 8) & 0xFF), (byte)(argb & 0xFF));
	}

	public static void SetWallpaper(Color top, Color mid, Color bottom, double lum)
	{
		WallTop = top;
		WallMid = mid;
		WallBottom = bottom;
		WallLum = lum;
	}

	public static Color Mix(Color a, Color b, double t)
	{
		if (t < 0.0)
		{
			t = 0.0;
		}
		if (t > 1.0)
		{
			t = 1.0;
		}
		return Color.FromRgb((byte)Math.Round((double)(int)a.R + (double)(b.R - a.R) * t), (byte)Math.Round((double)(int)a.G + (double)(b.G - a.G) * t), (byte)Math.Round((double)(int)a.B + (double)(b.B - a.B) * t));
	}

	public static Color Light(Color c, double t)
	{
		return Mix(c, Colors.White, t);
	}

	public static Color Dark(Color c, double t)
	{
		return Mix(c, Colors.Black, t);
	}

	public static Color A(byte alpha, Color c)
	{
		return Color.FromArgb(alpha, c.R, c.G, c.B);
	}

	public static Brush BodyBrush()
	{
		LinearGradientBrush linearGradientBrush = new LinearGradientBrush();
		linearGradientBrush.StartPoint = new Point(0.0, 0.0);
		linearGradientBrush.EndPoint = new Point(1.0, 1.0);
		linearGradientBrush.GradientStops.Add(new GradientStop(C(2298478591u), 0.0));
		linearGradientBrush.GradientStops.Add(new GradientStop(C(1693776383u), 0.45));
		linearGradientBrush.GradientStops.Add(new GradientStop(C(1357378303u), 1.0));
		linearGradientBrush.Freeze();
		return linearGradientBrush;
	}

	public static Brush TitleBrush()
	{
		Color color = Dark(Mix(WallTop, WallMid, 0.35), 0.42);
		LinearGradientBrush linearGradientBrush = new LinearGradientBrush();
		linearGradientBrush.StartPoint = new Point(0.0, 0.0);
		linearGradientBrush.EndPoint = new Point(0.0, 1.0);
		linearGradientBrush.GradientStops.Add(new GradientStop(A(224, Light(color, 0.55)), 0.0));
		linearGradientBrush.GradientStops.Add(new GradientStop(A(204, Light(color, 0.22)), 0.14));
		linearGradientBrush.GradientStops.Add(new GradientStop(A(188, color), 0.46));
		linearGradientBrush.GradientStops.Add(new GradientStop(A(192, Dark(color, 0.08)), 0.78));
		linearGradientBrush.GradientStops.Add(new GradientStop(A(208, Mix(color, Light(color, 0.25), 0.5)), 1.0));
		linearGradientBrush.Freeze();
		return linearGradientBrush;
	}

	public static Brush SidebarBrush()
	{
		LinearGradientBrush linearGradientBrush = new LinearGradientBrush();
		linearGradientBrush.StartPoint = new Point(0.1, 0.0);
		linearGradientBrush.EndPoint = new Point(0.9, 1.0);
		linearGradientBrush.GradientStops.Add(new GradientStop(C(3305111551u), 0.0));
		linearGradientBrush.GradientStops.Add(new GradientStop(C(2800218879u), 0.36));
		linearGradientBrush.GradientStops.Add(new GradientStop(C(2363091455u), 0.7));
		linearGradientBrush.GradientStops.Add(new GradientStop(C(2683041535u), 1.0));
		linearGradientBrush.Freeze();
		return linearGradientBrush;
	}

	public static Brush SidebarGlossBrush()
	{
		LinearGradientBrush linearGradientBrush = new LinearGradientBrush();
		linearGradientBrush.StartPoint = new Point(0.0, 0.0);
		linearGradientBrush.EndPoint = new Point(1.0, 1.0);
		linearGradientBrush.GradientStops.Add(new GradientStop(C(1308622847u), 0.0));
		linearGradientBrush.GradientStops.Add(new GradientStop(C(318767103u), 0.24));
		linearGradientBrush.GradientStops.Add(new GradientStop(C(16777215u), 0.42));
		linearGradientBrush.GradientStops.Add(new GradientStop(C(536870911u), 0.66));
		linearGradientBrush.GradientStops.Add(new GradientStop(C(150994943u), 0.8));
		linearGradientBrush.GradientStops.Add(new GradientStop(C(620756991u), 1.0));
		linearGradientBrush.Freeze();
		return linearGradientBrush;
	}

	public static Brush CardBrush()
	{
		GradientStop band;
		return CardBrush(out band);
	}

	public static Brush CardBrush(out GradientStop band)
	{
		LinearGradientBrush obj = new LinearGradientBrush
		{
			StartPoint = new Point(0.05, 0.0),
			EndPoint = new Point(0.95, 1.0),
			GradientStops = 
			{
				new GradientStop(C(3372220415u), 0.0),
				new GradientStop(C(2599351807u), 0.4)
			}
		};
		band = new GradientStop(C(1560281087u), 0.5);
		obj.GradientStops.Add(band);
		obj.GradientStops.Add(new GradientStop(C(2464345599u), 0.72));
		obj.GradientStops.Add(new GradientStop(C(2800875519u), 1.0));
		return obj;
	}

	public static Brush VeilBrush()
	{
		double num = ((WallLum > 0.58) ? 1.12 : ((WallLum < 0.3) ? 0.82 : 1.0));
		LinearGradientBrush linearGradientBrush = new LinearGradientBrush();
		linearGradientBrush.StartPoint = new Point(0.0, 0.0);
		linearGradientBrush.EndPoint = new Point(1.0, 1.0);
		linearGradientBrush.GradientStops.Add(new GradientStop(A((byte)Math.Min(255.0, 156.0 * num), Light(WallTop, 0.72)), 0.0));
		linearGradientBrush.GradientStops.Add(new GradientStop(A((byte)Math.Min(255.0, 116.0 * num), Light(WallMid, 0.66)), 0.45));
		linearGradientBrush.GradientStops.Add(new GradientStop(A((byte)Math.Min(255.0, 98.0 * num), Light(WallBottom, 0.66)), 1.0));
		linearGradientBrush.Freeze();
		return linearGradientBrush;
	}

	public static Brush CardTint(out GradientStop band)
	{
		Color c = Light(WallMid, 0.72);
		LinearGradientBrush obj = new LinearGradientBrush
		{
			StartPoint = new Point(0.05, 0.0),
			EndPoint = new Point(0.95, 1.0),
			GradientStops = 
			{
				new GradientStop(C(1728053247u), 0.0),
				new GradientStop(A(48, c), 0.38)
			}
		};
		band = new GradientStop(C(1392508927u), 0.5);
		obj.GradientStops.Add(band);
		obj.GradientStops.Add(new GradientStop(A(60, Light(WallMid, 0.58)), 0.7));
		obj.GradientStops.Add(new GradientStop(A(90, Light(WallMid, 0.85)), 1.0));
		return obj;
	}

	public static Brush SidebarTint(out GradientStop band)
	{
		Color c = Light(WallTop, 0.72);
		Color c2 = Light(WallBottom, 0.72);
		LinearGradientBrush obj = new LinearGradientBrush
		{
			StartPoint = new Point(0.1, 0.0),
			EndPoint = new Point(0.9, 1.0),
			GradientStops = 
			{
				new GradientStop(C(2164260863u), 0.0),
				new GradientStop(A(64, c), 0.4)
			}
		};
		band = new GradientStop(C(1291845631u), 0.52);
		obj.GradientStops.Add(band);
		obj.GradientStops.Add(new GradientStop(A(54, c2), 1.0));
		return obj;
	}

	public static Brush DialogBrush()
	{
		LinearGradientBrush linearGradientBrush = new LinearGradientBrush();
		linearGradientBrush.StartPoint = new Point(0.0, 0.0);
		linearGradientBrush.EndPoint = new Point(0.0, 1.0);
		linearGradientBrush.GradientStops.Add(new GradientStop(C(3875536895u), 0.0));
		linearGradientBrush.GradientStops.Add(new GradientStop(C(3489398527u), 0.45));
		linearGradientBrush.GradientStops.Add(new GradientStop(C(3102668543u), 1.0));
		linearGradientBrush.Freeze();
		return linearGradientBrush;
	}

	public static Brush SheenBrush()
	{
		LinearGradientBrush linearGradientBrush = new LinearGradientBrush();
		linearGradientBrush.StartPoint = new Point(0.0, 0.0);
		linearGradientBrush.EndPoint = new Point(1.0, 0.0);
		linearGradientBrush.GradientStops.Add(new GradientStop(C(16777215u), 0.0));
		linearGradientBrush.GradientStops.Add(new GradientStop(C(788529151u), 0.5));
		linearGradientBrush.GradientStops.Add(new GradientStop(C(16777215u), 1.0));
		linearGradientBrush.Freeze();
		return linearGradientBrush;
	}

	public static Brush RimBrush()
	{
		LinearGradientBrush linearGradientBrush = new LinearGradientBrush();
		linearGradientBrush.StartPoint = new Point(0.0, 0.0);
		linearGradientBrush.EndPoint = new Point(1.0, 1.0);
		linearGradientBrush.GradientStops.Add(new GradientStop(C(4076863487u), 0.0));
		linearGradientBrush.GradientStops.Add(new GradientStop(C(1509949439u), 0.32));
		linearGradientBrush.GradientStops.Add(new GradientStop(C(654311423u), 0.68));
		linearGradientBrush.GradientStops.Add(new GradientStop(C(2365587455u), 1.0));
		linearGradientBrush.Freeze();
		return linearGradientBrush;
	}

	public static Brush BlobBrush(Color c)
	{
		RadialGradientBrush radialGradientBrush = new RadialGradientBrush();
		radialGradientBrush.Center = new Point(0.5, 0.5);
		radialGradientBrush.GradientOrigin = new Point(0.5, 0.5);
		radialGradientBrush.RadiusX = 0.5;
		radialGradientBrush.RadiusY = 0.5;
		radialGradientBrush.GradientStops.Add(new GradientStop(Color.FromArgb(c.A, c.R, c.G, c.B), 0.0));
		radialGradientBrush.GradientStops.Add(new GradientStop(Color.FromArgb((byte)((double)(int)c.A * 0.45), c.R, c.G, c.B), 0.45));
		radialGradientBrush.GradientStops.Add(new GradientStop(Color.FromArgb(0, c.R, c.G, c.B), 1.0));
		radialGradientBrush.Freeze();
		return radialGradientBrush;
	}

	public static Brush SpotBrush()
	{
		RadialGradientBrush radialGradientBrush = new RadialGradientBrush();
		radialGradientBrush.Center = new Point(0.5, 0.5);
		radialGradientBrush.GradientOrigin = new Point(0.5, 0.5);
		radialGradientBrush.RadiusX = 0.5;
		radialGradientBrush.RadiusY = 0.5;
		radialGradientBrush.GradientStops.Add(new GradientStop(Color.FromArgb(51, byte.MaxValue, byte.MaxValue, byte.MaxValue), 0.0));
		radialGradientBrush.GradientStops.Add(new GradientStop(Color.FromArgb(20, 235, 246, byte.MaxValue), 0.55));
		radialGradientBrush.GradientStops.Add(new GradientStop(Color.FromArgb(0, byte.MaxValue, byte.MaxValue, byte.MaxValue), 1.0));
		radialGradientBrush.Freeze();
		return radialGradientBrush;
	}
}
