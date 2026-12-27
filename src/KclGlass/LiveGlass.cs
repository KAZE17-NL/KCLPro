using System;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;

namespace KclGlass;

public sealed class LiquidGlassEffect : ShaderEffect
{
	private static PixelShader _shader;

	private static bool _tried;

	public static readonly DependencyProperty InputProperty = ShaderEffect.RegisterPixelShaderSamplerProperty("Input", typeof(LiquidGlassEffect), 0);

	public static readonly DependencyProperty TimeProperty = DependencyProperty.Register("Time", typeof(double), typeof(LiquidGlassEffect), new UIPropertyMetadata(0.0, ShaderEffect.PixelShaderConstantCallback(0)));

	public static readonly DependencyProperty AspectProperty = DependencyProperty.Register("Aspect", typeof(double), typeof(LiquidGlassEffect), new UIPropertyMetadata(1.0, ShaderEffect.PixelShaderConstantCallback(1)));

	public static readonly DependencyProperty RadiusProperty = DependencyProperty.Register("Radius", typeof(double), typeof(LiquidGlassEffect), new UIPropertyMetadata(0.0, ShaderEffect.PixelShaderConstantCallback(2)));

	public static readonly DependencyProperty BaseZoomProperty = DependencyProperty.Register("BaseZoom", typeof(double), typeof(LiquidGlassEffect), new UIPropertyMetadata(1.0, ShaderEffect.PixelShaderConstantCallback(3)));

	public static readonly DependencyProperty RefractProperty = DependencyProperty.Register("Refract", typeof(double), typeof(LiquidGlassEffect), new UIPropertyMetadata(0.0, ShaderEffect.PixelShaderConstantCallback(4)));

	public static readonly DependencyProperty ChromaProperty = DependencyProperty.Register("Chroma", typeof(double), typeof(LiquidGlassEffect), new UIPropertyMetadata(0.0, ShaderEffect.PixelShaderConstantCallback(5)));

	public static readonly DependencyProperty FrostProperty = DependencyProperty.Register("Frost", typeof(double), typeof(LiquidGlassEffect), new UIPropertyMetadata(0.0, ShaderEffect.PixelShaderConstantCallback(6)));

	public static readonly DependencyProperty HighlightProperty = DependencyProperty.Register("Highlight", typeof(double), typeof(LiquidGlassEffect), new UIPropertyMetadata(0.0, ShaderEffect.PixelShaderConstantCallback(7)));

	public static readonly DependencyProperty WaveAmpProperty = DependencyProperty.Register("WaveAmp", typeof(double), typeof(LiquidGlassEffect), new UIPropertyMetadata(0.0, ShaderEffect.PixelShaderConstantCallback(8)));

	public static readonly DependencyProperty WaveScaleProperty = DependencyProperty.Register("WaveScale", typeof(double), typeof(LiquidGlassEffect), new UIPropertyMetadata(1.0, ShaderEffect.PixelShaderConstantCallback(9)));

	public static readonly DependencyProperty WaveSpeedProperty = DependencyProperty.Register("WaveSpeed", typeof(double), typeof(LiquidGlassEffect), new UIPropertyMetadata(1.0, ShaderEffect.PixelShaderConstantCallback(10)));

	public static readonly DependencyProperty EdgeBevelProperty = DependencyProperty.Register("EdgeBevel", typeof(double), typeof(LiquidGlassEffect), new UIPropertyMetadata(0.15, ShaderEffect.PixelShaderConstantCallback(11)));

	public static readonly DependencyProperty VeilProperty = DependencyProperty.Register("Veil", typeof(double), typeof(LiquidGlassEffect), new UIPropertyMetadata(0.0, ShaderEffect.PixelShaderConstantCallback(12)));

	public static readonly DependencyProperty TintProperty = DependencyProperty.Register("Tint", typeof(Color), typeof(LiquidGlassEffect), new UIPropertyMetadata(Colors.White, ShaderEffect.PixelShaderConstantCallback(13)));

	public static readonly DependencyProperty BlurSpreadProperty = DependencyProperty.Register("BlurSpread", typeof(double), typeof(LiquidGlassEffect), new UIPropertyMetadata(0.05, ShaderEffect.PixelShaderConstantCallback(14)));

	public static readonly DependencyProperty SaturationProperty = DependencyProperty.Register("Saturation", typeof(double), typeof(LiquidGlassEffect), new UIPropertyMetadata(1.2, ShaderEffect.PixelShaderConstantCallback(15)));

	public static readonly DependencyProperty PadProperty = DependencyProperty.Register("Pad", typeof(double), typeof(LiquidGlassEffect), new UIPropertyMetadata(0.0, ShaderEffect.PixelShaderConstantCallback(16)));

	public static bool Available
	{
		get
		{
			EnsureShader();
			return _shader != null;
		}
	}

	public Brush Input
	{
		get
		{
			return (Brush)GetValue(InputProperty);
		}
		set
		{
			SetValue(InputProperty, value);
		}
	}

	public double Time
	{
		get
		{
			return (double)GetValue(TimeProperty);
		}
		set
		{
			SetValue(TimeProperty, value);
		}
	}

	public double Aspect
	{
		get
		{
			return (double)GetValue(AspectProperty);
		}
		set
		{
			SetValue(AspectProperty, value);
		}
	}

	public double Radius
	{
		get
		{
			return (double)GetValue(RadiusProperty);
		}
		set
		{
			SetValue(RadiusProperty, value);
		}
	}

	public double BaseZoom
	{
		get
		{
			return (double)GetValue(BaseZoomProperty);
		}
		set
		{
			SetValue(BaseZoomProperty, value);
		}
	}

	public double Refract
	{
		get
		{
			return (double)GetValue(RefractProperty);
		}
		set
		{
			SetValue(RefractProperty, value);
		}
	}

	public double Chroma
	{
		get
		{
			return (double)GetValue(ChromaProperty);
		}
		set
		{
			SetValue(ChromaProperty, value);
		}
	}

	public double Frost
	{
		get
		{
			return (double)GetValue(FrostProperty);
		}
		set
		{
			SetValue(FrostProperty, value);
		}
	}

	public double Highlight
	{
		get
		{
			return (double)GetValue(HighlightProperty);
		}
		set
		{
			SetValue(HighlightProperty, value);
		}
	}

	public double WaveAmp
	{
		get
		{
			return (double)GetValue(WaveAmpProperty);
		}
		set
		{
			SetValue(WaveAmpProperty, value);
		}
	}

	public double WaveScale
	{
		get
		{
			return (double)GetValue(WaveScaleProperty);
		}
		set
		{
			SetValue(WaveScaleProperty, value);
		}
	}

	public double WaveSpeed
	{
		get
		{
			return (double)GetValue(WaveSpeedProperty);
		}
		set
		{
			SetValue(WaveSpeedProperty, value);
		}
	}

	public double EdgeBevel
	{
		get
		{
			return (double)GetValue(EdgeBevelProperty);
		}
		set
		{
			SetValue(EdgeBevelProperty, value);
		}
	}

	public double Veil
	{
		get
		{
			return (double)GetValue(VeilProperty);
		}
		set
		{
			SetValue(VeilProperty, value);
		}
	}

	public Color Tint
	{
		get
		{
			return (Color)GetValue(TintProperty);
		}
		set
		{
			SetValue(TintProperty, value);
		}
	}

	public double BlurSpread
	{
		get { return (double)GetValue(BlurSpreadProperty); }
		set { SetValue(BlurSpreadProperty, value); }
	}

	public double Saturation
	{
		get { return (double)GetValue(SaturationProperty); }
		set { SetValue(SaturationProperty, value); }
	}

	public double Pad
	{
		get { return (double)GetValue(PadProperty); }
		set { SetValue(PadProperty, value); }
	}

	private static void EnsureShader()
	{
		if (_tried)
		{
			return;
		}
		_tried = true;
		try
		{
			using Stream stream = typeof(LiquidGlassEffect).Assembly.GetManifestResourceStream("KclGlass.LiquidGlass.ps");
			if (stream == null)
			{
				Boot.Log("shader: resource missing");
				return;
			}
			PixelShader pixelShader = new PixelShader();
			pixelShader.SetStreamSource(stream);
			_shader = pixelShader;
			Boot.Log("shader: loaded bytes=" + stream.Length);
		}
		catch (Exception ex)
		{
			Boot.Log("shader: load failed " + ex);
		}
	}

	public LiquidGlassEffect()
	{
		EnsureShader();
		if (_shader != null)
		{
			base.PixelShader = _shader;
		}
		UpdateShaderValue(InputProperty);
		UpdateShaderValue(TimeProperty);
		UpdateShaderValue(AspectProperty);
		UpdateShaderValue(RadiusProperty);
		UpdateShaderValue(BaseZoomProperty);
		UpdateShaderValue(RefractProperty);
		UpdateShaderValue(ChromaProperty);
		UpdateShaderValue(FrostProperty);
		UpdateShaderValue(HighlightProperty);
		UpdateShaderValue(WaveAmpProperty);
		UpdateShaderValue(WaveScaleProperty);
		UpdateShaderValue(WaveSpeedProperty);
		UpdateShaderValue(EdgeBevelProperty);
		UpdateShaderValue(VeilProperty);
		UpdateShaderValue(TintProperty);
		UpdateShaderValue(BlurSpreadProperty);
		UpdateShaderValue(SaturationProperty);
		UpdateShaderValue(PadProperty);
	}

	public void Configure(double aspect, double radiusNorm, double baseZoom, double refract, double chroma, double frost, double highlight, double waveAmp, double waveScale, double waveSpeed, double edgeBevel, double veil, Color tint, double tintStrength, double blurSpread = 0.0, double saturation = 1.2, double pad = 0.0)
	{
		if (double.IsNaN(aspect) || aspect <= 0.0)
		{
			aspect = 1.0;
		}
		if (double.IsNaN(radiusNorm) || radiusNorm < 0.0)
		{
			radiusNorm = 0.0;
		}
		if (double.IsNaN(baseZoom) || baseZoom < 0.5)
		{
			baseZoom = 1.0;
		}
		if (double.IsNaN(edgeBevel) || edgeBevel < 0.0005)
		{
			edgeBevel = 0.0005;
		}
		Aspect = aspect;
		Radius = radiusNorm;
		BaseZoom = baseZoom;
		Refract = refract;
		Chroma = chroma;
		Frost = frost;
		Highlight = highlight;
		WaveAmp = waveAmp;
		WaveScale = waveScale;
		WaveSpeed = waveSpeed;
		EdgeBevel = edgeBevel;
		Veil = veil;
		byte a = (byte)Math.Round(Math.Max(0.0, Math.Min(1.0, tintStrength)) * 255.0);
		Tint = Color.FromArgb(a, tint.R, tint.G, tint.B);
		BlurSpread = Math.Max(0.0, blurSpread);
		Saturation = Math.Max(0.0, saturation);
		Pad = Math.Max(0.0, pad);
	}

	public void StartTime()
	{
		DoubleAnimation animation = new DoubleAnimation(0.0, 3600.0, new Duration(TimeSpan.FromSeconds(3600.0)))
		{
			RepeatBehavior = RepeatBehavior.Forever
		};
		BeginAnimation(TimeProperty, animation);
	}
}
