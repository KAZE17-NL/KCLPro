using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Shell;
using System.Windows.Threading;
using PCL;
using McInstance = PCL.ModMinecraft.McInstance;
using McInstanceState = PCL.ModMinecraft.McInstanceState;
using PreviewClickEventHandler = PCL.MyRadioButton.PreviewClickEventHandler;
using RouteEventArgs = PCL.ModBase.RouteEventArgs;
using HintType = PCL.ModMain.HintType;
using Application = System.Windows.Application;

namespace KclGlass;

public static class Boot
{
	private enum GlassKind
	{
		Card,
		Sidebar,
		Dialog,
		Body,
		Title,
		Popup,
		NavRail
	}

	private sealed class GlassTarget
	{
		public FrameworkElement El;

		public GlassKind Kind;

		public double RadiusPx;

		public double Zoom = 1.12;

		public double Refract = 0.1;

		public double Chroma = 0.02;

		public double Frost = 0.5;

		public double Highlight = 0.9;

		public double WaveAmp = 0.02;

		public double WaveScale = 5.0;

		public double WaveSpeed = 1.0;

		public double EdgeBevel = 0.16;

		public double Veil = 0.25;

		public double TintStrength = -1.0;

		public double PadPx = 104.0;

		public double LastPad = -1.0;

		public ImageBrush LastBrush;

		public BitmapSource LastBmp;

		public double MapX;

		public double MapY;

		public double MapW;

		public double MapH;

		public double LastW;

		public double LastH;

		public int LastPalette = -1;

		public bool ShaderApplied;
	}

	private struct MARGINS
	{
		public int Left;

		public int Right;

		public int Top;

		public int Bottom;
	}

	[Serializable]
	[CompilerGenerated]
	private sealed class _003C_003Ec
	{
		public static readonly _003C_003Ec _003C_003E9 = new _003C_003Ec();

		public static SizeChangedEventHandler _003C_003E9__84_0;

		public static EventHandler _003C_003E9__85_1;

		public static SizeChangedEventHandler _003C_003E9__97_0;

		public static SizeChangedEventHandler _003C_003E9__105_0;

		public static SizeChangedEventHandler _003C_003E9__107_0;

		public static Action _003C_003E9__117_0;

		public static Action _003C_003E9__121_0;

		public static EventHandler _003C_003E9__136_0;

		public static Func<Brush> _003C_003E9__144_1;

		public static SizeChangedEventHandler _003C_003E9__145_0;

		public static SizeChangedEventHandler _003C_003E9__145_1;

		public static EventHandler _003C_003E9__145_2;

		public static SizeChangedEventHandler _003C_003E9__145_3;

		public static SizeChangedEventHandler _003C_003E9__145_4;

		public static SizeChangedEventHandler _003C_003E9__145_5;

		public static ScrollChangedEventHandler _003C_003E9__145_6;

		public static Func<double, double, byte> _003C_003E9__150_0;

		public static PreviewClickEventHandler _003C_003E9__172_0;

		public static EventHandler _003C_003E9__174_0;

		public static DependencyPropertyChangedEventHandler _003C_003E9__174_4;

		public static SizeChangedEventHandler _003C_003E9__199_0;

		public static EventHandler _003C_003E9__199_1;

		public static Func<MethodInfo, bool> _003C_003E9__207_0;

		public static Func<MethodInfo, bool> _003C_003E9__207_1;

		public static EventHandler _003C_003E9__207_2;

		public static EventHandler _003C_003E9__207_3;

		public static EventHandler _003C_003E9__207_4;

		public static Action _003C_003E9__208_0;

		internal void _003CStyleDialog_003Eb__84_0(object s, SizeChangedEventArgs e)
		{
			ScheduleGlassRefresh();
		}

		internal void _003CHookComboBox_003Eb__85_1(object s, EventArgs e)
		{
			HideComboGlass();
		}

		internal void _003CRegisterDialogGlass_003Eb__97_0(object s, SizeChangedEventArgs e)
		{
			ScheduleGlassRefresh();
		}

		internal void _003CRegisterCustomCardGlass_003Eb__105_0(object s, SizeChangedEventArgs e)
		{
			ScheduleGlassRefresh();
		}

		internal void _003CStyleMyCard_003Eb__107_0(object s, SizeChangedEventArgs e)
		{
			ScheduleGlassRefresh();
		}

		internal void _003CReplaceSplash_003Eb__117_0()
		{
			_splashSkipRequested = true;
			DispatcherTimer mainShowTimer = _mainShowTimer;
			if (mainShowTimer != null && _kclSplash != null && !_splashClosing)
			{
				try
				{
					mainShowTimer.Stop();
					mainShowTimer.Interval = TimeSpan.FromMilliseconds(40.0);
					mainShowTimer.Start();
				}
				catch
				{
				}
			}
		}

		internal void _003COnDeactivated_003Eb__121_0()
		{
			try
			{
				if (!(DateTime.UtcNow < _entranceUntil))
				{
					bool num = _win != null && _win.IsActive;
					bool flag = _railWin != null && _railWin.IsActive;
					if (!num && !flag && _panForm != null)
					{
						_panForm.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0.86, TimeSpan.FromMilliseconds(160.0))
						{
							EasingFunction = new CubicEase
							{
								EasingMode = EasingMode.EaseOut
							}
						});
					}
				}
			}
			catch
			{
			}
		}

		internal void _003CStartPreSkinHideGuard_003Eb__136_0(object s, EventArgs e)
		{
			try
			{
				if (_mainRevealApproved)
				{
					_preSkinHideTimer.Stop();
					return;
				}
				if ((DateTime.UtcNow - _preSkinHideSince).TotalSeconds > 12.0)
				{
					_mainRevealApproved = true;
					_preSkinHideTimer.Stop();
					return;
				}
				Window preSkinHideWindow = _preSkinHideWindow;
				if (preSkinHideWindow != null)
				{
					IntPtr handle = new WindowInteropHelper(preSkinHideWindow).Handle;
					if (handle != IntPtr.Zero && IsWindowVisible(handle))
					{
						ShowWindow(handle, 0);
					}
				}
			}
			catch
			{
			}
		}

		internal Brush _003CApply_003Eb__144_1()
		{
			return Brushes.Transparent;
		}

		internal void _003CSetupGlassBackdrop_003Eb__145_0(object s, SizeChangedEventArgs e)
		{
			ScheduleGlassRefresh();
		}

		internal void _003CSetupGlassBackdrop_003Eb__145_1(object s, SizeChangedEventArgs e)
		{
			ScheduleGlassRefresh();
		}

		internal void _003CSetupGlassBackdrop_003Eb__145_2(object s, EventArgs e)
		{
			_glassRefreshTimer.Stop();
			try
			{
				ApplyAllGlassTargets();
			}
			catch (Exception ex)
			{
				Log("glass refresh: " + ex.Message);
			}
		}

		internal void _003CSetupGlassBackdrop_003Eb__145_3(object s, SizeChangedEventArgs e)
		{
			ScheduleGlassRefresh();
		}

		internal void _003CSetupGlassBackdrop_003Eb__145_4(object s, SizeChangedEventArgs e)
		{
			ScheduleGlassRefresh();
		}

		internal void _003CSetupGlassBackdrop_003Eb__145_5(object s, SizeChangedEventArgs e)
		{
			ScheduleGlassRefresh();
		}

		internal void _003CSetupGlassBackdrop_003Eb__145_6(object s, ScrollChangedEventArgs e)
		{
			ScheduleGlassRefresh();
		}

		internal byte _003CComputePalette_003Eb__150_0(double sum, double n)
		{
			return (byte)Math.Min(255.0, Math.Max(0.0, sum / Math.Max(1.0, n)));
		}

		internal void _003CHookHubTab_003Eb__172_0(object s, RouteEventArgs e)
		{
			e.Handled = true;
			try
			{
				KclHub.Open();
			}
			catch (Exception ex)
			{
				Log("hub tab: " + ex.Message);
			}
		}

		internal void _003CAddNavRail_003Eb__174_0(object s, EventArgs e)
		{
			DeferGlassRefresh(30);
			DeferGlassRefresh(150);
		}

		internal void _003CAddNavRail_003Eb__174_4(object s, DependencyPropertyChangedEventArgs e)
		{
			if (s is Window owner)
			{
				SyncRailWindowVisibility(owner);
			}
		}

		internal void _003CHookWallpaper_003Eb__199_0(object s, SizeChangedEventArgs e)
		{
			AttachWallpaperMotionToBackground();
		}

		internal void _003CHookWallpaper_003Eb__199_1(object s, EventArgs e)
		{
			if (_wallpaperGuard || (_customWallpaperActive && _customWallpaperBrush != null && _imgBack.Background == _customWallpaperBrush) || (_defaultWallpaperBrush != null && _imgBack.Background == _defaultWallpaperBrush))
			{
				return;
			}
			Log("wallpaper changed by PCL -> restore");
			try
			{
				if (_customWallpaperActive)
				{
					ApplyCustomWallpaperAppearance();
				}
				else
				{
					ApplyDefaultWallpaper();
				}
				RefreshBackdropInfo();
				ScheduleGlassRefresh();
			}
			catch (Exception ex)
			{
				Log("HookWallpaper restore: " + ex.Message);
			}
		}

		internal bool _003CApplyBranding_003Eb__207_0(MethodInfo m)
		{
			if (m.Name == "Set" && m.GetParameters().Length == 3)
			{
				return m.GetParameters()[0].ParameterType == typeof(string);
			}
			return false;
		}

		internal bool _003CApplyBranding_003Eb__207_1(MethodInfo m)
		{
			if (m.Name == "Get" && m.GetParameters().Length == 2 && m.GetParameters()[0].ParameterType == typeof(string))
			{
				return m.IsGenericMethodDefinition;
			}
			return false;
		}

		internal void _003CApplyBranding_003Eb__207_2(object s, EventArgs e)
		{
			if (_titleShape.Visibility == Visibility.Visible)
			{
				ScheduleTitleApply();
			}
		}

		internal void _003CApplyBranding_003Eb__207_3(object s, EventArgs e)
		{
			if (_titleLab.Text != "KCL PRO")
			{
				ScheduleTitleApply();
			}
		}

		internal void _003CApplyBranding_003Eb__207_4(object s, EventArgs e)
		{
			if (_titleLab.Visibility != Visibility.Visible)
			{
				ScheduleTitleApply();
			}
		}

		internal void _003CScheduleTitleApply_003Eb__208_0()
		{
			_titleApplyPending = false;
			ApplyKclDefaultTitle();
		}
	}

	private static readonly string LogPath = System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "PCL", "KclGlass.log");

	private static bool _applied;

	private static bool _bgGuard;

	private static bool _pendingApply;

	private static Grid _panForm;

	private static Canvas _imgBack;

	private static Shape _rectLeftBg;

	private static Grid _blobLayer;

	private static Rectangle _bodyGlass;

	private static Rectangle _titleGlass;

	private static BitmapSource _bgBmp;

	private static BitmapSource _bgExtBmp;

	private static BitmapSource _bgExtKey;

	private static double _bgScale = 1.0;

	private static double _bgOffX;

	private static double _bgOffY;

	private static bool _paletteDone;

	private static int _paletteVersion;
	private static BitmapSource _paletteBmp;
	private static DateTime _paletteCalcAt = DateTime.MinValue;

	private static DispatcherTimer _glassRefreshTimer;

	private static DateTime _glassAnimUntil = DateTime.MinValue;

	private static bool _glassRenderingHooked;

	private static readonly List<GlassTarget> _glassTargets = new List<GlassTarget>();

	private static Window _kclSplash;

	private static DateTime _splashShownAt = DateTime.MinValue;

	private static DateTime _entranceUntil = DateTime.MinValue;

	private static ScaleTransform _splashCardScale;

	private static ScaleTransform _panFormScale;

	private static bool _splashClosing;

	private static DispatcherTimer _mainShowTimer;

	private static bool _splashSkipRequested;

	private static DispatcherTimer _preSkinHideTimer;

	private static Window _preSkinHideWindow;

	private static bool _mainRevealApproved;

	private static DateTime _preSkinHideSince = DateTime.MinValue;

	private static BitmapSource _kclIconBitmap;

	private static bool _mainLoadedHooked;

	private static readonly ConditionalWeakTable<object, object> _comboHooked = new ConditionalWeakTable<object, object>();

	private static readonly ConditionalWeakTable<object, object> _cardClickHooked = new ConditionalWeakTable<object, object>();

	private static Border _comboGlassHost;

	private static Rectangle _comboGlassRect;

	private static GlassTarget _comboGlassTarget;

	private static DispatcherTimer _comboGlassTimer;

	private static BitmapSource _defaultWallpaper;

	private static ImageBrush _defaultWallpaperBrush;

	private static bool _wallpaperGuard;

	private static BitmapSource _customWallpaperSource;

	private static ImageBrush _customWallpaperBrush;

	private static bool _customWallpaperActive;

	private static readonly RotateTransform _wallRot = new RotateTransform(0.0);

	private static readonly ScaleTransform _wallScale = new ScaleTransform(1.0, 1.0);

	private static bool _wallMotionStarted;

	private const double NavRailInset = 10.0;

	private const double NavRailWidth = 58.0;

	private const double NavRailGap = 16.0;

	private const double NavRailShift = 74.0;

	private static Grid _navRail;

	private static readonly Dictionary<string, Border> _railQuickHosts = new Dictionary<string, Border>();

	private static string _railQuickActiveKey;

	private static Window _railWin;

	private static bool _mainShown;

	private static Rectangle _navGlass;

	private static bool _railVisualGuard;

	private static readonly Brush RailIconBrush = RailBrush(247, byte.MaxValue, byte.MaxValue, byte.MaxValue);

	private static readonly Brush RailActiveBg = RailBrush(89, byte.MaxValue, byte.MaxValue, byte.MaxValue);

	private static readonly Brush RailActiveBorder = RailBrush(140, byte.MaxValue, byte.MaxValue, byte.MaxValue);

	private static readonly Brush RailHoverBg = RailBrush(31, byte.MaxValue, byte.MaxValue, byte.MaxValue);

	private static readonly Brush RailHoverBorder = RailBrush(51, byte.MaxValue, byte.MaxValue, byte.MaxValue);

	private static readonly Brush RailIdleBg = RailBrush(0, 0, 0, 0);

	private static readonly Brush RailIdleBorder = RailBrush(0, byte.MaxValue, byte.MaxValue, byte.MaxValue);

	private static bool _classHandlers;

	private static Window _win;

	private static Dictionary<string, Effect> _savedEffects;

	private static bool _backdropBlurred;

	private const int SW_HIDE = 0;

	private const int SW_SHOW = 5;

	private const int GWL_STYLE = -16;

	private const int WS_THICKFRAME = 262144;

	private static readonly string[] ResizerNames = new string[8] { "ResizerT", "ResizerB", "ResizerL", "ResizerR", "ResizerLT", "ResizerLB", "ResizerRB", "ResizerRT" };

	private static readonly HashSet<FrameworkElement> _microHosts = new HashSet<FrameworkElement>();

	private static TerracottaPage _terraPage;

	private static bool _terraHooked;

	private static StackPanel _terraTabs;

	private static MyRadioButton _terraTab2;

	private static bool _hubTabHooked;

	private static UIElement _titleShape;

	private static UIElement _titleImg;

	private static TextBlock _titleLab;

	private static bool _titleGuard;

	private static bool _titleApplyPending;

	private static MethodInfo _settingsGetMi;

	private static Grid _titleBrand;

	internal static Grid MainPanForm => _panForm;

	internal static bool CustomWallpaperActive => _customWallpaperActive;

	private static void EnsureWallpaperMotion()
	{
		if (_wallMotionStarted)
		{
			return;
		}
		_wallMotionStarted = true;
		try
		{
			DoubleAnimation animation = new DoubleAnimation(1.0, 1.075, new Duration(TimeSpan.FromSeconds(22.0)))
			{
				AutoReverse = true,
				RepeatBehavior = RepeatBehavior.Forever,
				EasingFunction = new SineEase
				{
					EasingMode = EasingMode.EaseInOut
				}
			};
			DoubleAnimation animation2 = new DoubleAnimation(1.0, 1.075, new Duration(TimeSpan.FromSeconds(22.0)))
			{
				AutoReverse = true,
				RepeatBehavior = RepeatBehavior.Forever,
				EasingFunction = new SineEase
				{
					EasingMode = EasingMode.EaseInOut
				}
			};
			DoubleAnimation animation3 = new DoubleAnimation(-0.45, 0.45, new Duration(TimeSpan.FromSeconds(30.0)))
			{
				AutoReverse = true,
				RepeatBehavior = RepeatBehavior.Forever,
				EasingFunction = new SineEase
				{
					EasingMode = EasingMode.EaseInOut
				}
			};
			_wallScale.BeginAnimation(ScaleTransform.ScaleXProperty, animation);
			_wallScale.BeginAnimation(ScaleTransform.ScaleYProperty, animation2);
			_wallRot.BeginAnimation(RotateTransform.AngleProperty, animation3);
			Log("wallpaper motion started");
		}
		catch (Exception ex)
		{
			Log("EnsureWallpaperMotion: " + ex.Message);
		}
	}

	private static Transform CreateWallpaperMotion(double W, double H, double x0, double y0, double w0, double h0, double cx, double cy)
	{
		EnsureWallpaperMotion();
		double num = W / Math.Max(1E-06, w0);
		double num2 = H / Math.Max(1E-06, h0);
		double num3 = num * (cx - x0);
		double num4 = num2 * (cy - y0);
		return new TransformGroup
		{
			Children = 
			{
				(Transform)new TranslateTransform(0.0 - num3, 0.0 - num4),
				(Transform)_wallRot,
				(Transform)_wallScale,
				(Transform)new TranslateTransform(num3, num4)
			}
		};
	}

	private static void AttachWallpaperMotionToBackground()
	{
		try
		{
			if (_defaultWallpaperBrush != null && _defaultWallpaper != null && _imgBack != null)
			{
				double actualWidth = _imgBack.ActualWidth;
				double actualHeight = _imgBack.ActualHeight;
				if (!(actualWidth < 2.0) && !(actualHeight < 2.0))
				{
					double num = _defaultWallpaper.PixelWidth;
					double num2 = _defaultWallpaper.PixelHeight;
					double num3 = Math.Max(actualWidth / num, actualHeight / num2);
					double num4 = (actualWidth - num * num3) / 2.0;
					double num5 = (actualHeight - num2 * num3) / 2.0;
					_defaultWallpaperBrush.Transform = CreateWallpaperMotion(actualWidth, actualHeight, (0.0 - num4) / num3, (0.0 - num5) / num3, actualWidth / num3, actualHeight / num3, num * 0.5, num2 * 0.5);
				}
			}
		}
		catch (Exception ex)
		{
			Log("AttachWallpaperMotionToBackground: " + ex.Message);
		}
	}

	private static Brush RailBrush(byte a, byte r, byte g, byte b)
	{
		SolidColorBrush solidColorBrush = new SolidColorBrush(Color.FromArgb(a, r, g, b));
		solidColorBrush.Freeze();
		return solidColorBrush;
	}

	public static void Log(string msg)
	{
		try
		{
			Directory.CreateDirectory(System.IO.Path.GetDirectoryName(LogPath));
			File.AppendAllText(LogPath, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff") + "  " + msg + "\r\n");
		}
		catch
		{
		}
	}

	public static void Attach()
	{
		try
		{
			Log("Attach");
			Application current = Application.Current;
			if (current == null)
			{
				Log("Attach: Application.Current == null");
				return;
			}
			RegisterClassHandlers();
			current.Startup += OnStartup;
			current.Activated += OnActivated;
			current.Deactivated += OnDeactivated;
		}
		catch (Exception ex)
		{
			Log("Attach failed: " + ex);
		}
	}

	private static void RegisterClassHandlers()
	{
		if (!_classHandlers)
		{
			_classHandlers = true;
			EventManager.RegisterClassHandler(typeof(FrameworkElement), FrameworkElement.LoadedEvent, new RoutedEventHandler(ElementLoaded), handledEventsToo: true);
			Log("class handlers registered");
		}
	}

	private static void ElementLoaded(object sender, RoutedEventArgs e)
	{
		try
		{
			if (sender is FrameworkElement frameworkElement)
			{
				switch (frameworkElement.GetType().FullName)
				{
				case "PCL.MyButton":
					StyleMyButton(frameworkElement);
					break;
				case "PCL.MyCard":
					StyleMyCard(frameworkElement);
					HookMyCardClick(frameworkElement);
					break;
				case "PCL.MyHint":
					StyleMyHint(frameworkElement);
					break;
				case "PCL.MyComboBox":
					HookComboBox(frameworkElement);
					break;
				case "PCL.PageOtherAbout":
					StyleAboutPage(frameworkElement);
					KclProTools.AttachToAboutPage(frameworkElement);
					break;
				case "PCL.PageDownloadResourceDetail":
					ModDeps.HookDetailPage(frameworkElement);
					break;
				case "PCL.PageDownloadLeft":
					MapDownload.HookDownloadLeft(frameworkElement);
					break;
				case "PCL.PageSpeedLeft":
					DownloadTaskCenter.Hook(frameworkElement);
					break;
				case "PCL.PageSetupUI":
					HomePreset.HookSetupPage(frameworkElement);
					break;
				case "PCL.PageLaunchLeft":
					LaunchPopup.Hook(frameworkElement);
					Skin3D.Hook(frameworkElement);
					break;
				case "PCL.PageLaunchRight":
					HomePreset.HookLaunchRight(frameworkElement);
					break;
				case "PCL.PageOtherLeft":
					Feedback.HookPage(frameworkElement);
					break;
				case "PCL.MyMsgText":
				case "PCL.MyMsgSelect":
				case "PCL.MyMsgInput":
				case "PCL.MyMsgLogin":
					StyleDialog(frameworkElement);
					break;
				}
			}
		}
		catch (Exception ex)
		{
			Log("ElementLoaded: " + ex.Message);
		}
	}

	private static object GetElem(string name)
	{
		if (_win == null)
		{
			return null;
		}
		PropertyInfo property = _win.GetType().GetProperty(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
		if (!(property == null))
		{
			return property.GetValue(_win, null);
		}
		return null;
	}

	private static void UpdateDialogBackdrop(bool on)
	{
		if (_win == null || on == _backdropBlurred)
		{
			return;
		}
		_backdropBlurred = on;
		string[] array = new string[4] { "ImgBack", "PanTitle", "PanLeft", "PanMain" };
		string[] array2;
		if (on)
		{
			if (_savedEffects == null)
			{
				_savedEffects = new Dictionary<string, Effect>();
			}
			array2 = array;
			foreach (string text in array2)
			{
				if (GetElem(text) is UIElement uIElement)
				{
					_savedEffects[text] = uIElement.Effect;
					uIElement.Effect = new BlurEffect
					{
						Radius = 18.0,
						KernelType = KernelType.Gaussian,
						RenderingBias = RenderingBias.Performance
					};
				}
			}
			Log("dialog backdrop blur ON");
			return;
		}
		array2 = array;
		foreach (string text2 in array2)
		{
			if (GetElem(text2) is UIElement uIElement2)
			{
				Effect value = null;
				if (_savedEffects != null)
				{
					_savedEffects.TryGetValue(text2, out value);
				}
				uIElement2.Effect = value;
			}
		}
		_savedEffects = null;
		Log("dialog backdrop blur OFF");
	}

	private static void StyleDialog(FrameworkElement fe)
	{
		Border border = null;
		Panel panel = fe as Panel;
		if (panel != null)
		{
			foreach (object child in panel.Children)
			{
				border = child as Border;
				if (border != null)
				{
					break;
				}
			}
		}
		if (border == null)
		{
			try
			{
				border = fe.FindName("PanBorder") as Border;
			}
			catch
			{
			}
		}
		if (border == null)
		{
			Log("dialog: PanBorder not found for " + fe.GetType().Name);
			return;
		}
		border.CornerRadius = new CornerRadius(22.0);
		border.Background = Brushes.Transparent;
		border.BorderThickness = new Thickness(0.0);
		border.BorderBrush = null;
		border.Effect = null;
		if (panel == null)
		{
			Log("dialog: root is not a Panel, skip glass");
			return;
		}
		Rectangle glass = null;
		for (int i = 0; i < panel.Children.Count; i++)
		{
			if (panel.Children[i] is Border border2 && border2.Tag as string == "KCL_GLASS")
			{
				glass = border2.Child as Rectangle;
				break;
			}
		}
		if (glass == null)
		{
			glass = new Rectangle
			{
				IsHitTestVisible = false,
				Fill = Brushes.Transparent
			};
			Border element = new Border
			{
				Child = glass,
				IsHitTestVisible = false,
				HorizontalAlignment = HorizontalAlignment.Stretch,
				VerticalAlignment = VerticalAlignment.Stretch,
				Tag = "KCL_GLASS",
				Effect = new DropShadowEffect
				{
					BlurRadius = 26.0,
					ShadowDepth = 2.0,
					Opacity = 0.32,
					Color = Color.FromRgb(0, 0, 0),
					RenderingBias = RenderingBias.Performance
				}
			};
			int num = panel.Children.IndexOf(border);
			if (num < 0)
			{
				num = 0;
			}
			Panel.SetZIndex(element, num);
			panel.Children.Insert(num, element);
		}
		GlassTarget t = new GlassTarget
		{
			Kind = GlassKind.Dialog,
			El = glass,
			RadiusPx = 22.0,
			Zoom = 1.1,
			Refract = 0.1,
			Chroma = 0.02,
			Frost = 0.45,
			Highlight = 1.0,
			WaveAmp = 0.007,
			WaveScale = 5.0,
			WaveSpeed = 0.0,
			EdgeBevel = 0.18,
			Veil = 0.32
		};
		_glassTargets.Add(t);
		glass.SizeChanged += delegate
		{
			ScheduleGlassRefresh();
		};
		try
		{
			if (_panForm != null && _bgBmp != null)
			{
				ApplyGlassTarget(t);
			}
		}
		catch (Exception ex)
		{
			Log("dialog glass: " + ex.Message);
		}
		int ticks = 0;
		DispatcherTimer timer = new DispatcherTimer(DispatcherPriority.Render)
		{
			Interval = TimeSpan.FromMilliseconds(55.0)
		};
		timer.Tick += delegate
		{
			ticks++;
			try
			{
				if (glass.IsLoaded)
				{
					ApplyGlassTarget(t);
				}
				if (ticks >= 10 || !glass.IsLoaded)
				{
					timer.Stop();
				}
			}
			catch
			{
				timer.Stop();
			}
		};
		timer.Start();
		Log("dialog styled: " + fe.GetType().Name + " (live glass)");
	}

	private static void HookComboBox(FrameworkElement fe)
	{
		ComboBox combo = fe as ComboBox;
		if (combo != null && !_comboHooked.TryGetValue(combo, out var _))
		{
			_comboHooked.Add(combo, combo);
			combo.DropDownOpened += delegate
			{
				ShowComboGlass(combo);
			};
			combo.DropDownClosed += delegate
			{
				HideComboGlass();
			};
			// Editable PCL combos (e.g. the resource-page "版本" filter) put a
			// MyTextBox over the whole button, so the native ToggleButton only
			// gets clicks on the last 22px arrow. Open the list from any click
			// on the field body as well.
			if (combo.IsEditable)
			{
				// Keep the list open when focus lands in the editable text box;
				// otherwise WPF closes it right after our body-click open.
				combo.StaysOpenOnEdit = true;
				combo.AddHandler(UIElement.PreviewMouseLeftButtonDownEvent, new MouseButtonEventHandler(delegate(object s, MouseButtonEventArgs e)
				{
					try
					{
						Point point = e.GetPosition(combo);
						if (!combo.IsDropDownOpen && point.X >= 0.0 && point.Y >= 0.0 && point.X <= combo.ActualWidth - 20.0 && point.Y <= combo.ActualHeight)
						{
							combo.IsDropDownOpen = true;
						}
					}
					catch
					{
					}
				}), true);
			}
		}
	}

	private static void EnsureComboGlassLayer()
	{
		if (_comboGlassHost == null && _panForm != null)
		{
			Rectangle rectangle = new Rectangle
			{
				IsHitTestVisible = false,
				Fill = Brushes.Transparent
			};
			Border border = new Border
			{
				Child = rectangle,
				IsHitTestVisible = false,
				HorizontalAlignment = HorizontalAlignment.Left,
				VerticalAlignment = VerticalAlignment.Top,
				Visibility = Visibility.Collapsed,
				Opacity = 0.0,
				Effect = new DropShadowEffect
				{
					BlurRadius = 22.0,
					ShadowDepth = 2.0,
					Opacity = 0.3,
					Color = Color.FromRgb(0, 0, 0),
					RenderingBias = RenderingBias.Performance
				}
			};
			if (_panForm.RowDefinitions.Count > 1)
			{
				Grid.SetRowSpan(border, _panForm.RowDefinitions.Count);
			}
			if (_panForm.ColumnDefinitions.Count > 1)
			{
				Grid.SetColumnSpan(border, _panForm.ColumnDefinitions.Count);
			}
			Panel.SetZIndex(border, 45);
			_panForm.Children.Add(border);
			_comboGlassHost = border;
			_comboGlassRect = rectangle;
			_comboGlassTarget = new GlassTarget
			{
				Kind = GlassKind.Popup,
				El = rectangle,
				RadiusPx = 10.0,
				Zoom = 1.09,
				Refract = 0.1,
				Chroma = 0.016,
				Frost = 0.48,
				Highlight = 0.9,
				WaveAmp = 0.006,
				WaveScale = 5.0,
				WaveSpeed = 0.0,
				EdgeBevel = 0.26,
				Veil = 0.34
			};
			_glassTargets.Add(_comboGlassTarget);
			Log("combo glass layer added");
		}
	}

	private static void ShowComboGlass(ComboBox combo)
	{
		try
		{
			Grid popup = combo.Template.FindName("PanPopup", combo) as Grid;
			if (popup == null)
			{
				Log("combo popup: PanPopup not found");
				return;
			}
			Border border = combo.Template.FindName("dropDownBorder", combo) as Border;
			Border border2 = null;
			foreach (object child in popup.Children)
			{
				if (child is Border border3 && (border == null || border3 != border))
				{
					border2 = border3;
					break;
				}
			}
			if (border2 == null)
			{
				Log("combo popup: bg border not found");
				return;
			}
			// The version list is a compact, text-dense popup. Live wallpaper
			// refraction on such a small surface zooms the backdrop into an
			// unreadable blurred slice, so use a clean deep-navy translucency
			// instead: crisp rows, no stretched backdrop, still in the glass family.
			HideComboGlass();
			popup.Opacity = 1.0;
			SolidColorBrush solidColorBrush = new SolidColorBrush(Color.FromArgb(250, 12, 19, 33));
			solidColorBrush.Freeze();
			border2.Background = solidColorBrush;
			border2.BorderThickness = new Thickness(0.0);
			border2.BorderBrush = null;
			border2.CornerRadius = new CornerRadius(10.0);
			if (border != null)
			{
				border.CornerRadius = new CornerRadius(10.0);
				border.BorderThickness = new Thickness(1.0);
				border.BorderBrush = new SolidColorBrush(Color.FromArgb(72, 255, 255, 255));
				border.Background = solidColorBrush;
			}
			// Belt-and-braces: some PCL templates keep the scroll host's own
			// background transparent, so give the Popup grid itself an explicit
			// opaque dark layer as its first child too.
			bool hasDarkBack = false;
			foreach (object child in popup.Children)
			{
				if (child is Border existing && (existing.Tag as string) == "KCL_DARK_BACK")
				{
					hasDarkBack = true;
					break;
				}
			}
			if (!hasDarkBack)
			{
				Border darkBack = new Border
				{
					Background = new SolidColorBrush(Color.FromArgb(252, 12, 19, 33)),
					CornerRadius = new CornerRadius(10.0),
					Tag = "KCL_DARK_BACK"
				};
				popup.Children.Insert(0, darkBack);
			}
			return;
			EnsureComboGlassLayer();
			if (_comboGlassHost == null || _comboGlassTarget == null)
			{
				return;
			}
			UpdateComboGlassRect(combo, popup);
			_comboGlassHost.Visibility = Visibility.Visible;
			DoubleAnimation animation = new DoubleAnimation(0.0, 1.0, new Duration(TimeSpan.FromMilliseconds(150.0)))
			{
				EasingFunction = new CubicEase
				{
					EasingMode = EasingMode.EaseOut
				}
			};
			_comboGlassHost.BeginAnimation(UIElement.OpacityProperty, animation);
			ApplyComboGlassNow();
			if (_comboGlassTimer != null)
			{
				_comboGlassTimer.Stop();
			}
			DispatcherTimer timer = new DispatcherTimer(DispatcherPriority.Render)
			{
				Interval = TimeSpan.FromMilliseconds(50.0)
			};
			int ticks = 0;
			timer.Tick += delegate
			{
				ticks++;
				try
				{
					if (!combo.IsDropDownOpen || _comboGlassHost == null || _comboGlassHost.Visibility != Visibility.Visible)
					{
						timer.Stop();
					}
					else
					{
						UpdateComboGlassRect(combo, popup);
						ApplyComboGlassNow();
						if (ticks >= 6)
						{
							timer.Stop();
						}
					}
				}
				catch
				{
					timer.Stop();
				}
			};
			_comboGlassTimer = timer;
			timer.Start();
			Log("combo popup glass on: " + combo.Name);
		}
		catch (Exception ex)
		{
			Log("combo popup glass: " + ex.Message);
		}
	}

	private static void UpdateComboGlassRect(ComboBox combo, FrameworkElement popup)
	{
		if (_comboGlassHost == null || popup == null || _panForm == null)
		{
			return;
		}
		double actualWidth = popup.ActualWidth;
		double actualHeight = popup.ActualHeight;
		if (actualWidth < 2.0 || actualHeight < 2.0)
		{
			return;
		}
		try
		{
			Point point;
			try
			{
				point = popup.PointToScreen(new Point(0.0, 0.0));
			}
			catch
			{
				point = combo.PointToScreen(new Point(0.0, combo.ActualHeight));
				point.Y -= 1.5;
			}
			Point point2 = _panForm.PointToScreen(new Point(0.0, 0.0));
			DpiScale dpi = VisualTreeHelper.GetDpi(_panForm);
			double a = (point.X - point2.X) / ((dpi.DpiScaleX > 0.0) ? dpi.DpiScaleX : 1.0);
			double a2 = (point.Y - point2.Y) / ((dpi.DpiScaleY > 0.0) ? dpi.DpiScaleY : 1.0);
			_comboGlassHost.Width = actualWidth;
			_comboGlassHost.Height = actualHeight;
			_comboGlassHost.Margin = new Thickness(Math.Round(a), Math.Round(a2), 0.0, 0.0);
		}
		catch (Exception ex)
		{
			Log("combo rect: " + ex.Message);
		}
	}

	private static void ApplyComboGlassNow()
	{
		if (_comboGlassTarget == null || _panForm == null)
		{
			return;
		}
		try
		{
			RefreshBackdropInfo();
			if (_bgBmp != null)
			{
				ApplyGlassTarget(_comboGlassTarget);
			}
		}
		catch (Exception ex)
		{
			Log("combo glass apply: " + ex.Message);
		}
	}

	private static void HideComboGlass()
	{
		try
		{
			if (_comboGlassTimer != null)
			{
				_comboGlassTimer.Stop();
			}
			if (_comboGlassHost != null)
			{
				_comboGlassHost.BeginAnimation(UIElement.OpacityProperty, null);
				_comboGlassHost.Opacity = 0.0;
				_comboGlassHost.Visibility = Visibility.Collapsed;
			}
		}
		catch
		{
		}
	}

	private static BitmapSource LoadEmbeddedBitmap(string resourceName)
	{
		try
		{
			using Stream stream = typeof(Boot).Assembly.GetManifestResourceStream(resourceName);
			if (stream == null)
			{
				return null;
			}
			BitmapImage bitmapImage = new BitmapImage();
			bitmapImage.BeginInit();
			bitmapImage.CacheOption = BitmapCacheOption.OnLoad;
			bitmapImage.StreamSource = stream;
			bitmapImage.EndInit();
			bitmapImage.Freeze();
			return bitmapImage;
		}
		catch (Exception ex)
		{
			Log("embedded bitmap: " + ex.Message);
			return null;
		}
	}

	private static FrameworkElement FindByTitle(DependencyObject root, string title)
	{
		if (root == null)
		{
			return null;
		}
		if (root is FrameworkElement frameworkElement)
		{
			PropertyInfo property = frameworkElement.GetType().GetProperty("Title", BindingFlags.Instance | BindingFlags.Public);
			if (property != null && property.PropertyType == typeof(string))
			{
				try
				{
					if (property.GetValue(frameworkElement, null) as string == title)
					{
						return frameworkElement;
					}
				}
				catch
				{
				}
			}
		}
		try
		{
			foreach (object child in LogicalTreeHelper.GetChildren(root))
			{
				if (child is DependencyObject root2)
				{
					FrameworkElement frameworkElement2 = FindByTitle(root2, title);
					if (frameworkElement2 != null)
					{
						return frameworkElement2;
					}
				}
			}
		}
		catch
		{
		}
		return null;
	}

	private static void SetStringProperty(object o, string name, string val)
	{
		if (o == null)
		{
			return;
		}
		try
		{
			PropertyInfo property = o.GetType().GetProperty(name, BindingFlags.Instance | BindingFlags.Public);
			if (property != null && property.CanWrite)
			{
				property.SetValue(o, val, null);
			}
		}
		catch (Exception ex)
		{
			Log("set prop " + name + ": " + ex.Message);
		}
	}

	private static void StyleAboutPage(FrameworkElement page)
	{
		try
		{
			FrameworkElement frameworkElement = FindByTitle(page, "龙腾猫跃");
			if (frameworkElement == null)
			{
				Log("about: 龙腾猫跃 row not found");
				return;
			}
			Grid grid = (frameworkElement.Parent as Grid) ?? (VisualTreeHelper.GetParent(frameworkElement) as Grid);
			if (grid == null)
			{
				Log("about: grid not found");
			}
			else
			{
				if (grid.Tag as string == "KCL_ABOUT_DONE")
				{
					return;
				}
				grid.Tag = "KCL_ABOUT_DONE";
				FrameworkElement itemPcl = null;
				try
				{
					FieldInfo field = page.GetType().GetField("ItemAboutPcl", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
					if (field != null)
					{
						itemPcl = field.GetValue(page) as FrameworkElement;
					}
				}
				catch
				{
				}
				if (itemPcl == null)
				{
					itemPcl = FindByTitle(page, "Plain Craft Launcher 2");
				}
				List<UIElement> list = new List<UIElement>();
				foreach (object child in grid.Children)
				{
					if (!(child is FrameworkElement frameworkElement2) || frameworkElement2.GetType().FullName != "PCL.MyButton")
					{
						continue;
					}
					string text = null;
					try
					{
						PropertyInfo property = frameworkElement2.GetType().GetProperty("Text", BindingFlags.Instance | BindingFlags.Public);
						if (property != null)
						{
							text = property.GetValue(frameworkElement2, null) as string;
						}
					}
					catch
					{
					}
					if (!string.IsNullOrEmpty(text) && text.IndexOf("赞助", StringComparison.Ordinal) >= 0)
					{
						list.Add(frameworkElement2);
					}
				}
				foreach (UIElement item in list)
				{
					grid.Children.Remove(item);
				}
				if (itemPcl != null)
				{
					SetStringProperty(itemPcl, "Title", KclProTools.LauncherName);
					SetStringProperty(itemPcl, "Info", KclProTools.VersionText);
				}
				foreach (object child2 in grid.Children)
				{
					if (child2 is UIElement element)
					{
						int num = Grid.GetRow(element);
						if (num < 0)
						{
							num = 0;
						}
						Grid.SetRow(element, num + 1);
					}
				}
				grid.RowDefinitions.Insert(0, new RowDefinition
				{
					Height = new GridLength(45.0)
				});
				Type type = frameworkElement.GetType();
				FrameworkElement kaze = (FrameworkElement)Activator.CreateInstance(type);
				SetStringProperty(kaze, "Title", KclProTools.CreatorName);
				SetStringProperty(kaze, "Info", KclProTools.CreatorInfo);
				kaze.Margin = new Thickness(-5.0, 0.0, 15.0, 0.0);
				kaze.IsHitTestVisible = false;
				Grid.SetRow(kaze, 0);
				Grid.SetColumn(kaze, 1);
				grid.Children.Add(kaze);
				BitmapSource bitmapSource = LoadEmbeddedBitmap("KclGlass.kaze17.png");
				if (bitmapSource != null)
				{
					Image element2 = new Image
					{
						Source = bitmapSource,
						Margin = new Thickness(3.0),
						Clip = new EllipseGeometry(new Point(17.0, 17.0), 17.0, 17.0)
					};
					Grid.SetRow(element2, 0);
					Grid.SetColumn(element2, 0);
					grid.Children.Add(element2);
				}
				else
				{
					Log("about: KAZE17 avatar resource missing");
				}
				try
				{
					page.Dispatcher.BeginInvoke((Action)delegate
					{
						try
						{
							SetStringProperty(kaze, "Title", KclProTools.CreatorName);
							SetStringProperty(kaze, "Info", KclProTools.CreatorInfo);
							if (itemPcl != null)
							{
								SetStringProperty(itemPcl, "Title", KclProTools.LauncherName);
								SetStringProperty(itemPcl, "Info", KclProTools.VersionText);
							}
						}
						catch (Exception ex2)
						{
							Log("about reapply: " + ex2.Message);
						}
					}, DispatcherPriority.Loaded);
				}
				catch
				{
				}
				Log("about styled: KAZE17 added, sponsor removed=" + list.Count + ", pcl->KCLPro=" + (itemPcl != null));
			}
		}
		catch (Exception ex)
		{
			Log("StyleAboutPage: " + ex.Message);
		}
	}

	private static void StyleMyHint(FrameworkElement fe)
	{
		if (fe is Border border)
		{
			border.CornerRadius = new CornerRadius(10.0);
			if (border.Background is SolidColorBrush solidColorBrush)
			{
				border.Background = new SolidColorBrush(Color.FromArgb(230, solidColorBrush.Color.R, solidColorBrush.Color.G, solidColorBrush.Color.B));
			}
		}
	}

	private static void StyleMyButton(FrameworkElement fe)
	{
		if (fe is Border { Child: Border child } border)
		{
			double num = ((!double.IsNaN(border.Height)) ? border.Height : border.ActualHeight);
			double num2 = ((num >= 44.0) ? Math.Round(num / 2.0) : ((num >= 28.0) ? 10.0 : 7.0));
			if (child.CornerRadius.TopLeft < num2)
			{
				child.CornerRadius = new CornerRadius(num2);
			}
		}
	}

	internal static bool RegisterDialogGlass(Rectangle glass, double radiusPx, double zoom = 1.1, double refract = 0.1, double chroma = 0.02, double frost = 0.45, double highlight = 1.0, double veil = 0.32)
	{
		if (glass == null || _panForm == null || HasTarget(glass))
		{
			return false;
		}
		GlassTarget glassTarget = new GlassTarget
		{
			Kind = GlassKind.Dialog,
			El = glass,
			RadiusPx = radiusPx,
			Zoom = zoom,
			Refract = refract,
			Chroma = chroma,
			Frost = frost,
			Highlight = highlight,
			WaveAmp = 0.007,
			WaveScale = 5.0,
			WaveSpeed = 0.0,
			EdgeBevel = 0.18,
			Veil = veil
		};
		_glassTargets.Add(glassTarget);
		try
		{
			if (_bgBmp != null)
			{
				ApplyGlassTarget(glassTarget);
			}
		}
		catch (Exception ex)
		{
			Log("dialog glass reg: " + ex.Message);
		}
		glass.SizeChanged += delegate
		{
			ScheduleGlassRefresh();
		};
		ArmGlassAnimation(700);
		return true;
	}

	internal static void KickGlass(int ms)
	{
		ArmGlassAnimation(ms);
	}

	internal static void ResetPaletteFromWallpaper()
	{
		try
		{
			if (_bgBmp != null)
			{
				ComputePalette(_bgBmp);
			}
		}
		catch
		{
		}
	}

	internal static void RefreshTheme()
	{
		try
		{
			_paletteVersion++;
			ApplyAllGlassTargets();
			ArmGlassAnimation(700);
		}
		catch (Exception ex)
		{
			Log("RefreshTheme: " + ex.Message);
		}
	}

	internal static void DeferRefreshCard(FrameworkElement card)
	{
		DeferGlassRefresh(120);
		DeferGlassRefresh(360);
		DeferGlassRefresh(800);
	}

	internal static void RegisterCustomCardGlass(Rectangle glassRect)
	{
		RegisterCustomCardGlass(glassRect, 18.0);
	}

	internal static void RegisterCustomCardGlass(Rectangle glassRect, double radiusPx)
	{
		if (glassRect == null || HasTarget(glassRect))
		{
			return;
		}
		GlassTarget glassTarget = new GlassTarget
		{
			Kind = GlassKind.Card,
			El = glassRect,
			RadiusPx = Math.Max(6.0, radiusPx),
			Zoom = 1.075,
			Refract = 0.22,
			Chroma = 0.025,
			Frost = 0.25,
			Highlight = 0.92,
			WaveAmp = 0.004,
			WaveScale = 5.0,
			WaveSpeed = 0.0,
			EdgeBevel = 0.14,
			Veil = 0.08,
			TintStrength = 0.62,
			PadPx = 104.0
		};
		_glassTargets.Add(glassTarget);
		try
		{
			if (_panForm != null && _bgBmp != null)
			{
				ApplyGlassTarget(glassTarget);
			}
		}
		catch (Exception ex)
		{
			Log("custom card glass: " + ex.Message);
		}
		glassRect.SizeChanged += delegate
		{
			ScheduleGlassRefresh();
		};
		DeferGlassRefresh(140);
		DeferGlassRefresh(380);
		DeferGlassRefresh(760);
	}

	internal static void UnregisterGlassTargets(DependencyObject root)
	{
		if (root == null)
		{
			return;
		}
		for (int num = _glassTargets.Count - 1; num >= 0; num--)
		{
			DependencyObject el = _glassTargets[num].El;
			if (el != null)
			{
				DependencyObject dependencyObject = el;
				while (dependencyObject != null)
				{
					if (dependencyObject == root)
					{
						_glassTargets.RemoveAt(num);
						break;
					}
					DependencyObject dependencyObject2 = null;
					try
					{
						dependencyObject2 = VisualTreeHelper.GetParent(dependencyObject);
					}
					catch
					{
					}
					if (dependencyObject2 == null)
					{
						try
						{
							dependencyObject2 = LogicalTreeHelper.GetParent(dependencyObject);
						}
						catch
						{
						}
					}
					dependencyObject = dependencyObject2;
				}
			}
		}
	}

	private static int RecolorDarkText(DependencyObject root)
	{
		if (root == null)
		{
			return 0;
		}
		int changed = 0;
		if (root is TextBlock textBlock)
		{
			changed += TryLightenBrush(textBlock, TextBlock.ForegroundProperty);
			return changed;
		}
		if (root is Control control)
		{
			changed += TryLightenBrush(control, Control.ForegroundProperty);
		}
		int count = 0;
		try
		{
			count = VisualTreeHelper.GetChildrenCount(root);
		}
		catch
		{
			return changed;
		}
		for (int i = 0; i < count; i++)
		{
			changed += RecolorDarkText(VisualTreeHelper.GetChild(root, i));
		}
		return changed;
	}

	private static int TryLightenBrush(DependencyObject target, DependencyProperty property)
	{
		try
		{
			if (target.GetValue(property) is SolidColorBrush brush)
			{
				Color c = brush.Color;
				int max = Math.Max(c.R, Math.Max(c.G, c.B));
				int min = Math.Min(c.R, Math.Min(c.G, c.B));
				double lum = (0.2126 * c.R + 0.7152 * c.G + 0.0722 * c.B) / 255.0;
				// Dark, low-saturation texts (e.g. #333 labels on PCL light cards)
				// become near-white so they stay readable on dark liquid glass.
				// Very dark saturated accents (blue "启动游戏") are lifted toward a
				// bright tint while keeping their hue.
				bool lowSat = (lum < 0.62 && (max - min) < 58) || (lum < 0.74 && (max - min) < 28);
				bool tooDark = lum < 0.44;
				if (lowSat || tooDark)
				{
					Color light;
					if (tooDark && !lowSat && lum > 0.001)
					{
						double k = Math.Max(0.0, Math.Min(1.0, (0.80 - lum) / (1.0 - lum)));
						light = Color.FromRgb((byte)Math.Min(255.0, c.R + (255 - c.R) * k), (byte)Math.Min(255.0, c.G + (255 - c.G) * k), (byte)Math.Min(255.0, c.B + (255 - c.B) * k));
					}
					else
					{
						light = Color.FromRgb(240, 245, 255);
					}
					target.SetValue(property, new SolidColorBrush(light));
					if (target is TextBlock lightened && lightened.Effect == null)
					{
						lightened.Effect = new DropShadowEffect
						{
							Color = Color.FromRgb(6, 12, 30),
							BlurRadius = 2.4,
							ShadowDepth = 0.9,
							Direction = 270.0,
							Opacity = 0.7,
							RenderingBias = RenderingBias.Performance
						};
					}
					return 1;
				}
			}
		}
		catch
		{
		}
		return 0;
	}

	// Native PCL labels sit outside MyCard (buttons, sidebar, etc.) and stay dark
	// #333 from the light theme. On clear glass that is unreadable over dark live
	// wallpapers, while forcing white makes them vanish over bright ones. Remember
	// each originally-dark TextBlock and switch its ink with wallpaper luminance:
	// bright wallpaper -> original dark ink, dark wallpaper -> lifted ink + shadow.
	private sealed class AdaptiveInk
	{
		public Color Original;
		public bool LowSat;
	}

	private static readonly ConditionalWeakTable<TextBlock, AdaptiveInk> AdaptiveInks = new ConditionalWeakTable<TextBlock, AdaptiveInk>();

	private static void RecolorAdaptiveText(DependencyObject root, double wallLum)
	{
		bool bright = wallLum > 0.58;
		RecolorAdaptiveTextWalk(root, bright);
	}

	private static void RecolorAdaptiveTextWalk(DependencyObject root, bool bright)
	{
		if (root == null)
		{
			return;
		}
		if (root is TextBlock tb)
		{
			AdaptiveInk info;
			if (!AdaptiveInks.TryGetValue(tb, out info) && tb.Foreground is SolidColorBrush sb)
			{
				Color c = sb.Color;
				int max = Math.Max(c.R, Math.Max(c.G, c.B));
				int min = Math.Min(c.R, Math.Min(c.G, c.B));
				double lum = (0.2126 * c.R + 0.7152 * c.G + 0.0722 * c.B) / 255.0;
				bool lowSat = (lum < 0.62 && (max - min) < 58) || (lum < 0.74 && (max - min) < 28);
				if (lowSat)
				{
					info = new AdaptiveInk { Original = c, LowSat = true };
					AdaptiveInks.Add(tb, info);
				}
			}
			if (info != null)
			{
				Brush ink;
				if (bright)
				{
					ink = new SolidColorBrush(info.Original);
					tb.Effect = null;
				}
				else
				{
					ink = new SolidColorBrush(Color.FromRgb(240, 245, 255));
					if (tb.Effect == null)
					{
						tb.Effect = new DropShadowEffect
						{
							Color = Color.FromRgb(6, 12, 30),
							BlurRadius = 2.4,
							ShadowDepth = 0.9,
							Direction = 270.0,
							Opacity = 0.72,
							RenderingBias = RenderingBias.Performance
						};
					}
				}
				tb.Foreground = ink;
			}
		}
		int count = 0;
		try
		{
			count = VisualTreeHelper.GetChildrenCount(root);
		}
		catch
		{
			return;
		}
		for (int i = 0; i < count; i++)
		{
			RecolorAdaptiveTextWalk(VisualTreeHelper.GetChild(root, i), bright);
		}
	}

	private static void HookMyCardClick(FrameworkElement card)
	{
		if (card == null || _cardClickHooked.TryGetValue(card, out var _))
		{
			return;
		}
		_cardClickHooked.Add(card, card);
		try
		{
			Type type = card.GetType();
			PropertyInfo propSwapped = type.GetProperty("IsSwapped", BindingFlags.Instance | BindingFlags.Public);
			PropertyInfo propSwapControl = type.GetProperty("SwapControl", BindingFlags.Instance | BindingFlags.Public);
			PropertyInfo propCanSwap = type.GetProperty("CanSwap", BindingFlags.Instance | BindingFlags.Public);
			PropertyInfo propTitle = type.GetProperty("Title", BindingFlags.Instance | BindingFlags.Public);
			if (propSwapped == null)
			{
				return;
			}
			bool down = false;
			bool swappedAtDown = false;
			card.AddHandler(UIElement.PreviewMouseLeftButtonDownEvent, new MouseButtonEventHandler(delegate(object s, MouseButtonEventArgs e)
			{
				down = false;
				try
				{
					if (e.ChangedButton != MouseButton.Left)
					{
						return;
					}
					bool swapped = (bool)propSwapped.GetValue(card);
					FrameworkElement swapControl = propSwapControl?.GetValue(card) as FrameworkElement;
					bool canSwap = propCanSwap != null && (bool)propCanSwap.GetValue(card);
					if (swapControl == null && !canSwap)
					{
						return;
					}
					double y = e.GetPosition(card).Y;
					double limit = swapped ? 40.0 : 34.0;
					if (y >= 0.0 && y <= limit)
					{
						down = true;
						swappedAtDown = swapped;
					}
				}
				catch
				{
					down = false;
				}
			}), true);
			// PCL's MyCard bubble handler is swallowed by child glass layers on
			// some headers, so the arrow was the only clickable spot. After the
			// native handler has had its chance, if IsSwapped did not change we
			// perform the toggle ourselves. Arrow clicks still take the normal path.
			card.AddHandler(UIElement.MouseLeftButtonUpEvent, new MouseButtonEventHandler(delegate(object s, MouseButtonEventArgs e)
			{
				if (!down)
				{
					return;
				}
				down = false;
				try
				{
					double y = e.GetPosition(card).Y;
					bool swappedNow = (bool)propSwapped.GetValue(card);
					double limit = swappedNow ? 40.0 : 34.0;
					if (y >= 0.0 && y <= limit && swappedNow == swappedAtDown)
					{
						propSwapped.SetValue(card, !swappedAtDown);
						Log("card header click toggle: " + (propTitle?.GetValue(card) as string ?? "?"));
					}
				}
				catch (Exception ex)
				{
					Log("card header click err: " + ex.Message);
				}
			}), true);
		}
		catch (Exception ex)
		{
			Log("HookMyCardClick: " + ex.Message);
		}
	}

	private static void StyleMyCard(FrameworkElement fe)
	{
		if (!(fe is Panel panel) || panel.Children.Count < 2 || !(panel.Children[1] is Border { CornerRadius: var cornerRadius } border))
		{
			return;
		}
		if (cornerRadius.TopLeft <= 6.0)
		{
			border.CornerRadius = new CornerRadius(14.0);
		}
		// Every PCL.MyCard gets the glass treatment (some version-list cards use a
		// semi-transparent native background, so don't filter by alpha).
		if (border.CornerRadius.TopLeft < 16.0)
		{
			border.CornerRadius = new CornerRadius(18.0);
		}
		Rectangle rectangle = null;
		foreach (object child in panel.Children)
		{
			if (child is Rectangle rectangle2 && rectangle2.Tag as string == "KCL_GLASS_BG")
			{
				rectangle = rectangle2;
				break;
			}
		}
		if (rectangle == null)
		{
			rectangle = new Rectangle
			{
				Tag = "KCL_GLASS_BG",
				IsHitTestVisible = false,
				Fill = Brushes.Transparent
			};
			int num = panel.Children.IndexOf(border);
			if (num < 0)
			{
				num = 0;
			}
			panel.Children.Insert(num, rectangle);
		}
		// We hide PCL's MainChrome shadow layer (child[0]) in StyleMyCard. That layer
		// was the only hit-testable surface on collapsed MyCard headers: the border
		// is IsHitTestVisible=false and the title TextBlock is too. Without it,
		// clicks on the header fall through to the page underneath and only the
		// arrow Path (still hit-testable) can expand a version-group card.
		panel.Background = Brushes.Transparent;
		border.Tag = "KCL_GLASS_CARD";
		border.Background = Brushes.Transparent;
		border.BorderThickness = new Thickness(0.0);
		border.BorderBrush = null;
		border.Effect = null;
		border.CornerRadius = new CornerRadius(0.0);
		// PCL's MyCard keeps an extra shadow layer as another child; on bright
		// wallpapers it shows up as a hard black band under the glass card.
		try
		{
			if (panel.Effect is DropShadowEffect || panel.Effect is System.Windows.Media.Effects.Effect)
			{
				panel.Effect = null;
			}
			for (int i = 0; i < panel.Children.Count; i++)
			{
				UIElement sibling = panel.Children[i];
				if (sibling == border || sibling == rectangle)
				{
					continue;
				}
				if (sibling.GetType().Name == "MyDropShadow")
				{
					// PCL's custom hard shadow controller (child[0], margin -3/-4).
					// It paints a black rounded band under the card; hide it so the
					// shader border and glow are the only edge treatment.
					if (sibling is UIElement shadowEl)
					{
						shadowEl.Visibility = Visibility.Collapsed;
						shadowEl.IsHitTestVisible = false;
					}
					continue;
				}
				if (sibling is Border shadowBorder && shadowBorder.Child == null)
				{
					shadowBorder.Background = Brushes.Transparent;
					shadowBorder.BorderBrush = null;
					shadowBorder.BorderThickness = new Thickness(0);
					shadowBorder.Effect = null;
					shadowBorder.Visibility = Visibility.Collapsed;
				}
				else if (sibling is Shape shadowShape)
				{
					shadowShape.Fill = Brushes.Transparent;
					shadowShape.Stroke = null;
					shadowShape.Effect = null;
				}
			}
			// Text/content siblings live outside Border (Grid/StackPanel), so recolor
			// the whole MyCard panel; skip the transparent helper layers.
			RecolorDarkText(panel);
		}
		catch (Exception ex)
		{
			Log("card shadow/text: " + ex.Message);
		}
		if (HasTarget(rectangle))
		{
			return;
		}
		GlassTarget glassTarget = new GlassTarget
		{
			Kind = GlassKind.Card,
			El = rectangle,
			RadiusPx = 18.0,
			Zoom = 1.075,
			Refract = 0.2,
			Chroma = 0.024,
			Frost = 0.28,
			Highlight = 0.9,
			WaveAmp = 0.004,
			WaveScale = 5.0,
			WaveSpeed = 0.0,
			EdgeBevel = 0.14,
			Veil = 0.08,
			TintStrength = 0.62,
			PadPx = 104.0
		};
		_glassTargets.Add(glassTarget);
		try
		{
			if (_panForm != null && _bgBmp != null)
			{
				ApplyGlassTarget(glassTarget);
			}
		}
		catch (Exception ex)
		{
			Log("card glass: " + ex.Message);
		}
		rectangle.SizeChanged += delegate
		{
			ScheduleGlassRefresh();
		};
		DeferGlassRefresh(140);
		DeferGlassRefresh(380);
		DeferGlassRefresh(760);
	}

	internal static void DeferGlassRefresh(int ms)
	{
		DispatcherTimer timer = new DispatcherTimer(DispatcherPriority.Background)
		{
			Interval = TimeSpan.FromMilliseconds(ms)
		};
		timer.Tick += delegate
		{
			timer.Stop();
			try
			{
				ApplyAllGlassTargets();
				ArmGlassAnimation(520);
			}
			catch (Exception ex)
			{
				Log("defer glass: " + ex.Message);
			}
		};
		timer.Start();
	}

	private static bool HasTarget(FrameworkElement el)
	{
		for (int i = 0; i < _glassTargets.Count; i++)
		{
			if (_glassTargets[i].El == el)
			{
				return true;
			}
		}
		return false;
	}

	private static void OnStartup(object sender, StartupEventArgs e)
	{
		Log("Startup");
		try
		{
			ReplaceSplash();
		}
		catch (Exception ex)
		{
			Log("ReplaceSplash: " + ex.Message);
		}
		WatchForMainWindow();
		try
		{
			KclAutoUpdate.Start();
		}
		catch (Exception ex)
		{
			Log("KclAutoUpdate.Start: " + ex.Message);
		}
	}

	internal static FrameworkElement CreateKclBadge(double size)
	{
		BitmapSource kclIconBitmap = GetKclIconBitmap();
		if (kclIconBitmap != null)
		{
			return new Image
			{
				Source = kclIconBitmap,
				Width = size,
				Height = size,
				Stretch = Stretch.Uniform,
				IsHitTestVisible = false
			};
		}
		return new TextBlock
		{
			Text = "KCL",
			Foreground = Brushes.White,
			FontFamily = new FontFamily("Segoe UI"),
			FontWeight = FontWeights.Bold,
			FontSize = size * 0.34,
			Width = size,
			Height = size,
			TextAlignment = TextAlignment.Center
		};
	}

	private static BitmapSource GetKclIconBitmap()
	{
		if (_kclIconBitmap != null)
		{
			return _kclIconBitmap;
		}
		try
		{
			using Stream stream = typeof(Boot).Assembly.GetManifestResourceStream("KclGlass.icon.png");
			if (stream == null)
			{
				return null;
			}
			BitmapImage bitmapImage = new BitmapImage();
			bitmapImage.BeginInit();
			bitmapImage.CacheOption = BitmapCacheOption.OnLoad;
			bitmapImage.StreamSource = stream;
			bitmapImage.EndInit();
			bitmapImage.Freeze();
			_kclIconBitmap = bitmapImage;
		}
		catch (Exception ex)
		{
			Log("icon bitmap: " + ex.Message);
		}
		return _kclIconBitmap;
	}

	private static BitmapSource CreateKclIconSource(int px)
	{
		try
		{
			FrameworkElement frameworkElement = CreateKclBadge(px);
			frameworkElement.Measure(new Size(px, px));
			frameworkElement.Arrange(new Rect(0.0, 0.0, px, px));
			frameworkElement.UpdateLayout();
			RenderTargetBitmap renderTargetBitmap = new RenderTargetBitmap(px, px, 96.0, 96.0, PixelFormats.Pbgra32);
			renderTargetBitmap.Render(frameworkElement);
			renderTargetBitmap.Freeze();
			return renderTargetBitmap;
		}
		catch (Exception ex)
		{
			Log("icon source: " + ex.Message);
			return null;
		}
	}

	private static void AnimFade(UIElement el, double from, double to, int ms, int delay, IEasingFunction ease)
	{
		if (el != null)
		{
			DoubleAnimation animation = new DoubleAnimation(from, to, new Duration(TimeSpan.FromMilliseconds(ms)))
			{
				BeginTime = TimeSpan.FromMilliseconds(delay),
				EasingFunction = (ease ?? new CubicEase
				{
					EasingMode = EasingMode.EaseOut
				})
			};
			el.BeginAnimation(UIElement.OpacityProperty, animation);
		}
	}

	private static void AnimScale(ScaleTransform st, double from, double to, int ms, int delay, IEasingFunction ease)
	{
		if (st != null)
		{
			IEasingFunction easingFunction = ease ?? new CubicEase
			{
				EasingMode = EasingMode.EaseOut
			};
			DoubleAnimation animation = new DoubleAnimation(from, to, new Duration(TimeSpan.FromMilliseconds(ms)))
			{
				BeginTime = TimeSpan.FromMilliseconds(delay),
				EasingFunction = easingFunction
			};
			DoubleAnimation animation2 = new DoubleAnimation(from, to, new Duration(TimeSpan.FromMilliseconds(ms)))
			{
				BeginTime = TimeSpan.FromMilliseconds(delay),
				EasingFunction = easingFunction
			};
			st.BeginAnimation(ScaleTransform.ScaleXProperty, animation);
			st.BeginAnimation(ScaleTransform.ScaleYProperty, animation2);
		}
	}

	private static void AnimY(TranslateTransform tt, double from, double to, int ms, int delay, IEasingFunction ease)
	{
		if (tt != null)
		{
			DoubleAnimation animation = new DoubleAnimation(from, to, new Duration(TimeSpan.FromMilliseconds(ms)))
			{
				BeginTime = TimeSpan.FromMilliseconds(delay),
				EasingFunction = (ease ?? new CubicEase
				{
					EasingMode = EasingMode.EaseOut
				})
			};
			tt.BeginAnimation(TranslateTransform.YProperty, animation);
		}
	}

	private static void ReplaceSplash()
	{
		try
		{
			Assembly assembly = ((Application.Current != null) ? Application.Current.GetType().Assembly : null);
			Type type = ((assembly != null) ? assembly.GetType("PCL.ModMain") : null);
			FieldInfo fieldInfo = ((type != null) ? type.GetField("FrmStart", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic) : null);
			if (fieldInfo != null && fieldInfo.GetValue(null) is SplashScreen splashScreen)
			{
				try
				{
					splashScreen.Close(TimeSpan.Zero);
				}
				catch
				{
				}
				fieldInfo.SetValue(null, null);
				Log("old splash closed");
			}
		}
		catch (Exception ex)
		{
			Log("close old splash: " + ex.Message);
		}
		try
		{
			if (_kclSplash != null)
			{
				return;
			}
			SplashOrbit.Show();
			_kclSplash = SplashOrbit.Window;
			_splashClosing = false;
			_splashSkipRequested = false;
			_splashShownAt = SplashOrbit.ShownAtUtc;
			SplashOrbit.SkipRequested = delegate
			{
				_splashSkipRequested = true;
				DispatcherTimer mainShowTimer = _mainShowTimer;
				if (mainShowTimer != null && _kclSplash != null && !_splashClosing)
				{
					try
					{
						mainShowTimer.Stop();
						mainShowTimer.Interval = TimeSpan.FromMilliseconds(40.0);
						mainShowTimer.Start();
					}
					catch
					{
					}
				}
			};
		}
		catch (Exception ex2)
		{
			Log("show kcl splash: " + ex2.Message);
		}
	}

	private static void CloseKclSplashDelayed(int ms)
	{
		if (_kclSplash == null)
		{
			return;
		}
		try
		{
			if (ms < 0)
			{
				ms = 0;
			}
			DispatcherTimer timer = new DispatcherTimer(DispatcherPriority.Background)
			{
				Interval = TimeSpan.FromMilliseconds(ms)
			};
			timer.Tick += delegate
			{
				timer.Stop();
				BeginCloseKclSplash();
			};
			timer.Start();
		}
		catch
		{
		}
	}

	private static void BeginCloseKclSplash(Action onClosed = null)
	{
		Window sw = _kclSplash;
		if (sw == null)
		{
			if (onClosed != null)
			{
				try
				{
					onClosed();
				}
				catch (Exception ex0)
				{
					Log("splash closed callback: " + ex0.Message);
				}
			}
			return;
		}
		if (_splashClosing)
		{
			if (onClosed != null)
			{
				DispatcherTimer wait = new DispatcherTimer(DispatcherPriority.Render)
				{
					Interval = TimeSpan.FromMilliseconds(260.0)
				};
				wait.Tick += delegate
				{
					wait.Stop();
					try
					{
						onClosed();
					}
					catch (Exception exW)
					{
						Log("splash wait callback: " + exW.Message);
					}
				};
				wait.Start();
			}
			return;
		}
		_splashClosing = true;
		try
		{
			SplashOrbit.BeginClose(delegate
			{
				if (_kclSplash == sw)
				{
					_kclSplash = null;
				}
				if (onClosed != null)
				{
					try
					{
						onClosed();
					}
					catch (Exception ex2)
					{
						Log("splash close callback: " + ex2.Message);
					}
				}
			});
		}
		catch (Exception ex)
		{
			try
			{
				sw.Close();
				_kclSplash = null;
				Log("kcl splash closed (fallback)");
			}
			catch
			{
			}
			Log("close kcl splash: " + ex.Message);
			if (onClosed != null)
			{
				try
				{
					onClosed();
				}
				catch (Exception ex3)
				{
					Log("splash fallback callback: " + ex3.Message);
				}
			}
		}
	}

	private static void RevealMainWindowEntrance(Window w)
	{
		try
		{
			if (_mainShown)
			{
				return;
			}
			_mainShown = true;
			IntPtr handle = new WindowInteropHelper(w).Handle;
			if (handle != IntPtr.Zero)
			{
				int cloak = 0;
				DwmSetWindowAttribute(handle, 13, ref cloak, 4);
				ShowWindow(handle, 5);
				SetForegroundWindow(handle);
			}
			if (_railWin != null && !_railWin.IsVisible)
			{
				ShowRailWindow();
			}
			StartMainEntrance(w);
			Log("main shown after skin");
			Log("main entrance started");
		}
		catch (Exception ex)
		{
			Log("reveal main entrance: " + ex.Message);
			try
			{
				EntranceFx.RestoreImmediately(w);
				_entranceUntil = DateTime.MinValue;
				if (_panForm != null)
				{
					_panForm.Opacity = 1.0;
				}
				IntPtr handle2 = new WindowInteropHelper(w).Handle;
				if (handle2 != IntPtr.Zero)
				{
					int cloak2 = 0;
					DwmSetWindowAttribute(handle2, 13, ref cloak2, 4);
					ShowWindow(handle2, 5);
				}
				SetDwmBackdrop(w);
				_mainShown = true;
				ShowRailWindow();
			}
			catch
			{
			}
		}
	}

	private static void OnActivated(object sender, EventArgs e)
	{
		if (!_applied)
		{
			WatchForMainWindow();
		}
		try
		{
			if (!(DateTime.UtcNow < _entranceUntil) && _panForm != null && _panForm.Opacity < 0.999)
			{
				_panForm.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(1.0, TimeSpan.FromMilliseconds(160.0))
				{
					EasingFunction = new CubicEase
					{
						EasingMode = EasingMode.EaseOut
					}
				});
			}
		}
		catch
		{
		}
	}

	private static void OnDeactivated(object sender, EventArgs e)
	{
		try
		{
			Application.Current.Dispatcher.BeginInvoke((Action)delegate
			{
				try
				{
					if (!(DateTime.UtcNow < _entranceUntil))
					{
						bool num = _win != null && _win.IsActive;
						bool flag = _railWin != null && _railWin.IsActive;
						if (!num && !flag && _panForm != null)
						{
							_panForm.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0.86, TimeSpan.FromMilliseconds(160.0))
							{
								EasingFunction = new CubicEase
								{
									EasingMode = EasingMode.EaseOut
								}
							});
						}
					}
				}
				catch
				{
				}
			});
		}
		catch
		{
		}
	}

	private static void WatchForMainWindow()
	{
		if (_pendingApply)
		{
			return;
		}
		_pendingApply = true;
		try
		{
			DispatcherTimer timer = new DispatcherTimer(DispatcherPriority.Send)
			{
				Interval = TimeSpan.FromMilliseconds(70.0)
			};
			int ticks = 0;
			timer.Tick += delegate
			{
				try
				{
					ticks++;
					Window w = ((Application.Current != null) ? Application.Current.MainWindow : null);
					if (w == null || w.GetType().FullName != "PCL.FormMain")
					{
						if (ticks > 400)
						{
							timer.Stop();
						}
					}
					else
					{
						timer.Stop();
						if (!_applied)
						{
							if (w.IsLoaded)
							{
								_applied = true;
								Apply(w);
							}
							else if (!_mainLoadedHooked)
							{
								w.Loaded += delegate
								{
									if (_applied)
									{
										return;
									}
									_applied = true;
									try
									{
										Apply(w);
									}
									catch (Exception ex3)
									{
										Log("Apply(loaded) failed: " + ex3);
									}
								};
							}
						}
					}
				}
				catch (Exception ex2)
				{
					timer.Stop();
					Log("watch tick failed: " + ex2);
				}
			};
			timer.Start();
		}
		catch (Exception ex)
		{
			Log("WatchForMainWindow failed: " + ex);
		}
	}

	[DllImport("dwmapi.dll")]
	private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

	[DllImport("dwmapi.dll")]
	private static extern int DwmExtendFrameIntoClientArea(IntPtr hwnd, ref MARGINS margins);

	[DllImport("user32.dll")]
	private static extern int GetWindowLong(IntPtr hwnd, int index);

	[DllImport("user32.dll")]
	private static extern int SetWindowLong(IntPtr hwnd, int index, int value);

	[DllImport("user32.dll")]
	private static extern bool ShowWindow(IntPtr hwnd, int nCmdShow);

	[DllImport("user32.dll")]
	private static extern bool IsWindowVisible(IntPtr hwnd);

	[DllImport("user32.dll")]
	private static extern bool SetForegroundWindow(IntPtr hwnd);

	public static void PrepareWindow(Window w)
	{
		try
		{
			if (w == null)
			{
				return;
			}
			Log("PrepareWindow: " + w.GetType().FullName);
			_mainRevealApproved = false;
			_preSkinHideWindow = w;
			_preSkinHideSince = DateTime.UtcNow;
			StartPreSkinHideGuard();
			w.AllowsTransparency = false;
			w.Background = Brushes.Transparent;
			try
			{
				BitmapSource bitmapSource = CreateKclIconSource(64);
				if (bitmapSource != null)
				{
					w.Icon = bitmapSource;
				}
			}
			catch (Exception ex)
			{
				Log("PrepareWindow icon: " + ex.Message);
			}
			if (!_mainLoadedHooked)
			{
				_mainLoadedHooked = true;
				w.Loaded += OnMainWindowLoadedEarly;
				w.IsVisibleChanged += OnMainVisibleChangedEarly;
			}
			WindowChrome.SetWindowChrome(w, new WindowChrome
			{
				CaptionHeight = 0.0,
				ResizeBorderThickness = new Thickness(0.0),
				GlassFrameThickness = new Thickness(-1.0),
				CornerRadius = new CornerRadius(0.0),
				UseAeroCaptionButtons = false
			});
			w.SourceInitialized += delegate
			{
				try
				{
					InitDwm(w);
				}
				catch (Exception ex3)
				{
					Log("InitDwm failed: " + ex3);
				}
			};
		}
		catch (Exception ex2)
		{
			Log("PrepareWindow failed: " + ex2);
		}
	}

	private static void StartPreSkinHideGuard()
	{
		try
		{
			if (_preSkinHideTimer != null)
			{
				_preSkinHideTimer.Stop();
				_preSkinHideTimer = null;
			}
			_preSkinHideTimer = new DispatcherTimer(DispatcherPriority.Send)
			{
				Interval = TimeSpan.FromMilliseconds(16.0)
			};
			_preSkinHideTimer.Tick += delegate
			{
				try
				{
					if (_mainRevealApproved)
					{
						_preSkinHideTimer.Stop();
					}
					else if ((DateTime.UtcNow - _preSkinHideSince).TotalSeconds > 12.0)
					{
						_mainRevealApproved = true;
						_preSkinHideTimer.Stop();
					}
					else
					{
						Window preSkinHideWindow = _preSkinHideWindow;
						if (preSkinHideWindow != null)
						{
							IntPtr handle = new WindowInteropHelper(preSkinHideWindow).Handle;
							if (handle != IntPtr.Zero && IsWindowVisible(handle))
							{
								ShowWindow(handle, 0);
							}
						}
					}
				}
				catch
				{
				}
			};
			_preSkinHideTimer.Start();
		}
		catch
		{
		}
	}

	private static void OnMainVisibleChangedEarly(object sender, DependencyPropertyChangedEventArgs e)
	{
		Window w = sender as Window;
		if (w == null || _applied || _mainRevealApproved || !w.IsVisible)
		{
			return;
		}
		try
		{
			IntPtr handle = new WindowInteropHelper(w).Handle;
			if (!(handle != IntPtr.Zero))
			{
				return;
			}
			ShowWindow(handle, 0);
			Dispatcher.CurrentDispatcher.BeginInvoke((Action)delegate
			{
				try
				{
					if (!_mainRevealApproved && !_applied)
					{
						IntPtr handle2 = new WindowInteropHelper(w).Handle;
						if (handle2 != IntPtr.Zero && IsWindowVisible(handle2))
						{
							ShowWindow(handle2, 0);
						}
					}
				}
				catch
				{
				}
			}, DispatcherPriority.Loaded);
			Log("main visibility suppressed before skin");
		}
		catch (Exception ex)
		{
			Log("suppress visibility: " + ex.Message);
		}
	}

	private static void OnMainWindowLoadedEarly(object sender, RoutedEventArgs e)
	{
		Window w = sender as Window;
		if (w == null || _applied)
		{
			return;
		}
		_applied = true;
		try
		{
			w.Left += 74.0;
			Log("main shifted: " + w.Left + "," + w.Top + " size " + w.Width + "x" + w.Height);
		}
		catch (Exception ex)
		{
			Log("main shift: " + ex.Message);
		}
		Log("main loaded early -> apply");
		try
		{
			Apply(w);
		}
		catch (Exception ex2)
		{
			Log("Apply(early) failed: " + ex2);
		}
		finally
		{
			try
			{
				int num = 120;
				try
				{
					if (_splashShownAt != DateTime.MinValue)
					{
						double totalMilliseconds = (DateTime.UtcNow - _splashShownAt).TotalMilliseconds;
						num = (int)Math.Max(120.0, 2050.0 - totalMilliseconds);
					}
				}
				catch
				{
				}
				if (_splashSkipRequested)
				{
					num = 50;
				}
				DispatcherTimer timer = new DispatcherTimer(DispatcherPriority.Background)
				{
					Interval = TimeSpan.FromMilliseconds(num)
				};
				_mainShowTimer = timer;
				timer.Tick += delegate
				{
					timer.Stop();
					_mainShowTimer = null;
					try
					{
						_mainRevealApproved = true;
						if (_preSkinHideTimer != null)
						{
							_preSkinHideTimer.Stop();
							_preSkinHideTimer = null;
						}
						w.UpdateLayout();
						w.InvalidateVisual();
						SetDwmBackdrop(w);
						PrepareMainEntrance(w);
						if (_railWin != null)
						{
							_railWin.Opacity = 0.0;
						}
						// 主窗口先保持隐藏：等星轨启动窗快速收束完成后，再显示并从右侧滑入（避免空白窗体闪一下）
						Log("main ready, waiting splash handoff");
						BeginCloseKclSplash(delegate
						{
							RevealMainWindowEntrance(w);
						});
					}
					catch (Exception ex3)
					{
						Log("show main: " + ex3.Message);
						try
						{
							_mainRevealApproved = true;
							if (_preSkinHideTimer != null)
							{
								_preSkinHideTimer.Stop();
								_preSkinHideTimer = null;
							}
							EntranceFx.RestoreImmediately(w);
							_entranceUntil = DateTime.MinValue;
							if (_panForm != null)
							{
								_panForm.Opacity = 1.0;
							}
							IntPtr handle2 = new WindowInteropHelper(w).Handle;
							if (handle2 != IntPtr.Zero)
							{
								int cloak2 = 0;
								DwmSetWindowAttribute(handle2, 13, ref cloak2, 4);
								ShowWindow(handle2, 5);
							}
						}
						catch
						{
						}
						CloseKclSplashDelayed(80);
					}
				};
				timer.Start();
			}
			catch
			{
				_mainRevealApproved = true;
				if (_preSkinHideTimer != null)
				{
					_preSkinHideTimer.Stop();
					_preSkinHideTimer = null;
				}
				CloseKclSplashDelayed(120);
			}
		}
	}

	private static void PrepareMainEntrance(Window w)
	{
		try
		{
			if (_panForm != null)
			{
				_panForm.Opacity = 0.86;
				_panForm.RenderTransformOrigin = new Point(0.5, 0.5);
				_panFormScale = new ScaleTransform(0.992, 0.992);
				_panForm.RenderTransform = _panFormScale;
				_entranceUntil = DateTime.UtcNow.AddMilliseconds(1650.0);
			}
			EntranceFx.Prepare(w);
			// 在星轨启动窗收尾的 ~400ms 里把侧栏窗和拖影窗预热好（均为透明不可见状态），主窗落地即可零延迟开始滑入
			if (_railWin != null)
			{
				_railWin.Opacity = 0.0;
				_railWin.IsHitTestVisible = false;
				try
				{
					ShowRailWindow();
				}
				catch (Exception exRail)
				{
					Log("rail pre-show: " + exRail.Message);
				}
			}
			try
			{
				EntranceFx.PrewarmTrail(w);
			}
			catch (Exception exTrail)
			{
				Log("trail prewarm: " + exTrail.Message);
			}
			// 在星轨启动窗收尾的 ~250ms 里把主窗 Show 出来预渲染：先用 DWM cloak 让窗口不可见，WPF 仍完成内容绘制；落地时解除 cloak 直接带着完整画面滑入，避免首帧灰色 Acrylic 空板
			try
			{
				IntPtr offHandle = new WindowInteropHelper(w).Handle;
				if (offHandle != IntPtr.Zero)
				{
					int cloak = 1;
					int hrCloak = DwmSetWindowAttribute(offHandle, 13, ref cloak, 4);
					ShowWindow(offHandle, 4);
					Log("main pre-show cloaked hr=" + hrCloak + " at " + w.Left.ToString("F0"));
				}
			}
			catch (Exception exPre)
			{
				Log("main pre-show: " + exPre.Message);
			}
		}
		catch (Exception ex)
		{
			Log("prepare entrance: " + ex.Message);
		}
	}

	private static void StartMainEntrance(Window w)
	{
		try
		{
			if (_panForm != null)
			{
				_panForm.Opacity = 0.86;
				AnimFade(_panForm, 0.86, 1.0, 320, 0, new QuarticEase
				{
					EasingMode = EasingMode.EaseOut
				});
				if (_panFormScale != null)
				{
					AnimScale(_panFormScale, 0.992, 1.0, 620, 0, new QuarticEase
					{
						EasingMode = EasingMode.EaseOut
					});
				}
			}
			if (_railWin != null)
			{
				_railWin.IsHitTestVisible = true;
				_railWin.Opacity = 0.0;
				DoubleAnimation animation = new DoubleAnimation(0.0, 1.0, new Duration(TimeSpan.FromMilliseconds(400.0)))
				{
					BeginTime = TimeSpan.FromMilliseconds(90.0),
					EasingFunction = new CubicEase
					{
						EasingMode = EasingMode.EaseOut
					}
				};
				_railWin.BeginAnimation(UIElement.OpacityProperty, animation);
			}
			EntranceFx.Start(w);
		}
		catch (Exception ex)
		{
			Log("start entrance: " + ex.Message);
		}
	}

	private static void InitDwm(Window w)
	{
		IntPtr handle = new WindowInteropHelper(w).Handle;
		if (handle == IntPtr.Zero)
		{
			return;
		}
		try
		{
			MARGINS margins = new MARGINS
			{
				Left = -1,
				Right = -1,
				Top = -1,
				Bottom = -1
			};
			DwmExtendFrameIntoClientArea(handle, ref margins);
		}
		catch (Exception ex)
		{
			Log("ExtendFrame: " + ex.Message);
		}
		int value = 0;
		DwmSetWindowAttribute(handle, 20, ref value, 4);
		try
		{
			int windowLong = GetWindowLong(handle, -16);
			if ((windowLong & 0x40000) == 0)
			{
				SetWindowLong(handle, -16, windowLong | 0x40000);
				Log("style updated: 0x" + windowLong.ToString("X8") + " -> 0x" + (windowLong | 0x40000).ToString("X8"));
			}
		}
		catch (Exception ex2)
		{
			Log("style: " + ex2.Message);
		}
		int value2 = 2;
		DwmSetWindowAttribute(handle, 33, ref value2, 4);
		int value3 = -2;
		DwmSetWindowAttribute(handle, 34, ref value3, 4);
		if (!_applied)
		{
			ShowWindow(handle, 0);
		}
		Log("InitDwm ready hwnd=" + handle.ToInt64());
	}

	private static void SetDwmBackdrop(Window w)
	{
		try
		{
			IntPtr handle = new WindowInteropHelper(w).Handle;
			if (!(handle == IntPtr.Zero))
			{
				int value = 3;
				Log("Dwm backdrop enabled hr=" + DwmSetWindowAttribute(handle, 38, ref value, 4));
			}
		}
		catch (Exception ex)
		{
			Log("SetDwmBackdrop: " + ex.Message);
		}
	}

	private static void Apply(Window w)
	{
		Log("Apply begin");
		Type t = w.GetType();
		Func<string, object> func = delegate(string n)
		{
			PropertyInfo property = t.GetProperty(n, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
			return (!(property == null)) ? property.GetValue(w, null) : null;
		};
		FrameworkElement frameworkElement = func("PanBack") as FrameworkElement;
		Border border = func("BorderForm") as Border;
		Grid grid = func("PanForm") as Grid;
		Grid grid2 = func("PanTitle") as Grid;
		Grid grid3 = func("PanLeft") as Grid;
		Shape shape = func("RectLeftBackground") as Shape;
		RectangleGeometry rectangleGeometry = func("RectForm") as RectangleGeometry;
		Log("elements: panBack=" + (frameworkElement != null) + " borderForm=" + (border != null) + " panForm=" + (grid != null) + " panTitle=" + (grid2 != null) + " panLeft=" + (grid3 != null) + " rectLeft=" + (shape != null));
		if (grid == null || grid2 == null)
		{
			return;
		}
		_win = w;
		_panForm = grid;
		_imgBack = func("ImgBack") as Canvas;
		_rectLeftBg = shape;
		try
		{
			LoadDefaultWallpaper();
			ApplyDefaultWallpaper();
			HookWallpaper();
		}
		catch (Exception ex)
		{
			Log("default wallpaper: " + ex.Message);
		}
		try
		{
			Grid panMsg = func("PanMsg") as Grid;
			if (panMsg != null)
			{
				DependencyPropertyDescriptor.FromProperty(UIElement.VisibilityProperty, typeof(UIElement)).AddValueChanged(panMsg, delegate
				{
					try
					{
						UpdateDialogBackdrop(panMsg.Visibility == Visibility.Visible);
					}
					catch (Exception ex21)
					{
						Log("dialog backdrop: " + ex21.Message);
					}
				});
				Log("PanMsg hooked");
				Panel.SetZIndex(panMsg, 100);
			}
			if (func("PanHint") is FrameworkElement element)
			{
				Panel.SetZIndex(element, 4);
			}
		}
		catch (Exception ex2)
		{
			Log("hook PanMsg: " + ex2.Message);
		}
		if (frameworkElement != null)
		{
			frameworkElement.Margin = new Thickness(0.0);
		}
		if (border != null)
		{
			border.Margin = new Thickness(0.0);
		}
		if (rectangleGeometry != null)
		{
			rectangleGeometry.RadiusX = 0.0;
			rectangleGeometry.RadiusY = 0.0;
		}
		string[] resizerNames = ResizerNames;
		foreach (string arg in resizerNames)
		{
			if (func(arg) is Shape shape2)
			{
				shape2.Fill = Brushes.Transparent;
			}
		}
		try
		{
			w.UpdateLayout();
			MethodInfo method = t.GetMethod("FormMain_SizeChanged", BindingFlags.Instance | BindingFlags.NonPublic);
			if (method != null)
			{
				method.Invoke(w, null);
			}
			else
			{
				Log("FormMain_SizeChanged not found");
			}
		}
		catch (Exception ex3)
		{
			Log("size refresh: " + ex3.Message);
		}
		try
		{
			RefreshBackdropInfo();
			if (_bgBmp != null && !_paletteDone)
			{
				ComputePalette(_bgBmp);
				_paletteDone = true;
			}
			Log("palette ready=" + _paletteDone);
		}
		catch (Exception ex4)
		{
			Log("palette: " + ex4.Message);
		}
		HookBackground(grid, GlassStyles.BodyBrush);
		HookBackground(grid2, () => Brushes.Transparent);
		_bgGuard = true;
		try
		{
			grid.Background = GlassStyles.BodyBrush();
			grid2.Background = Brushes.Transparent;
			if (shape != null)
			{
				shape.Fill = GlassStyles.SidebarBrush();
			}
		}
		finally
		{
			_bgGuard = false;
		}
		try
		{
			AddBlobLayer(grid);
		}
		catch (Exception ex5)
		{
			Log("blob: " + ex5.Message);
		}
		try
		{
			AddBodyGlass(grid);
		}
		catch (Exception ex6)
		{
			Log("bodyGlass: " + ex6.Message);
		}
		try
		{
			AddTitleGlass(grid2);
		}
		catch (Exception ex7)
		{
			Log("titleGlass: " + ex7.Message);
		}
		try
		{
			AddTitleLines(grid2);
		}
		catch (Exception ex8)
		{
			Log("titleLines: " + ex8.Message);
		}
		try
		{
			AddSidebarLine(grid3);
		}
		catch (Exception ex9)
		{
			Log("sideLine: " + ex9.Message);
		}
		try
		{
			AddSidebarGlass(grid3, shape);
		}
		catch (Exception ex10)
		{
			Log("sideGlass: " + ex10.Message);
		}
		try
		{
			AddRim(grid);
		}
		catch (Exception ex11)
		{
			Log("rim: " + ex11.Message);
		}
		try
		{
			AddSpotlight(w, grid);
		}
		catch (Exception ex12)
		{
			Log("spot: " + ex12.Message);
		}
		try
		{
			AddNavRail(grid, grid2);
		}
		catch (Exception ex13)
		{
			Log("navrail: " + ex13.Message);
		}
		try
		{
			ApplyBranding(w, t, func);
		}
		catch (Exception ex14)
		{
			Log("branding: " + ex14);
		}
		try
		{
			SetupGlassBackdrop(grid);
		}
		catch (Exception ex15)
		{
			Log("backdrop: " + ex15.Message);
		}
		Log("Apply done");
		try
		{
			KclProTools.ApplySavedTheme();
		}
		catch (Exception ex16)
		{
			Log("theme init: " + ex16.Message);
		}
		try
		{
			KclHub.Init(grid, w);
		}
		catch (Exception ex17)
		{
			Log("hub init: " + ex17.Message);
		}
		try
		{
			MainTrayGuard.Install(w);
		}
		catch (Exception exTrayGuard)
		{
			Log("tray guard init: " + exTrayGuard.Message);
		}
		try
		{
			PlayStats.Init();
		}
		catch (Exception ex18)
		{
			Log("play stats init: " + ex18.Message);
		}
		try
		{
			MiniLaunchFloat.Init(grid, w);
		}
		catch (Exception ex19)
		{
			Log("mini float init: " + ex19.Message);
		}
		try
		{
			WallpaperPro.RestoreOnStartup();
		}
		catch (Exception ex20)
		{
			Log("wallpaper restore: " + ex20.Message);
		}
	}

	private static void ApplyWallpaperOverlay()
	{
		if (_bodyGlass == null)
		{
			return;
		}
		try
		{
			double b = Math.Max(0.0, Math.Min(1.0, (GlassStyles.WallLum - 0.45) / 0.35));
			// Adapt the page overlay to wallpaper brightness: bright custom wallpapers keep
			// most of their color, dark/live wallpapers keep the reference tint strength.
			double wear = 1.0 - 0.55 * b;
			LinearGradientBrush gb = new LinearGradientBrush
			{
				StartPoint = new Point(0.5, 0.0),
				EndPoint = new Point(0.5, 1.0)
			};
			gb.GradientStops.Add(new GradientStop(Color.FromArgb(ClampAlpha(0.10 * wear), 0, 0, 0), 0.0));
			gb.GradientStops.Add(new GradientStop(Color.FromArgb(ClampAlpha(0.02 * wear), 0, 0, 0), 0.24));
			gb.GradientStops.Add(new GradientStop(Color.FromArgb(ClampAlpha(0.04 * wear), 0, 0, 0), 0.62));
			gb.GradientStops.Add(new GradientStop(Color.FromArgb(ClampAlpha(0.12 * wear), 0, 0, 0), 1.0));
			gb.Freeze();
			_bodyGlass.Fill = gb;
			_bodyGlass.Effect = null;
			_bodyGlass.IsHitTestVisible = false;
		}
		catch (Exception ex)
		{
			Log("ApplyWallpaperOverlay: " + ex.Message);
		}
	}

	private static byte ClampAlpha(double a)
	{
		return (byte)Math.Max(0, Math.Min(255, Math.Round(a * 255.0)));
	}

	private static void SetupGlassBackdrop(Grid panForm)
	{
		RefreshBackdropInfo();
		if (_bgBmp != null && !_paletteDone)
		{
			ComputePalette(_bgBmp);
			_paletteDone = true;
		}
		Log("backdrop: bmp=" + (_bgBmp != null) + " scale=" + _bgScale.ToString("0.###") + " shader=" + LiquidGlassEffect.Available);
		if (_rectLeftBg != null && !HasTarget(_rectLeftBg))
		{
			_glassTargets.Add(new GlassTarget
			{
				Kind = GlassKind.Sidebar,
				El = _rectLeftBg,
				RadiusPx = 0.0,
				Zoom = 1.06,
				Refract = 0.05,
				Chroma = 0.012,
				Frost = 0.35,
				Highlight = 0.55,
				WaveAmp = 0.005,
				WaveScale = 4.2,
				WaveSpeed = 0.0,
				EdgeBevel = 0.1,
				Veil = 0.28
			});
		}
		if (_rectLeftBg != null)
		{
			_rectLeftBg.SizeChanged += delegate
			{
				ScheduleGlassRefresh();
			};
		}
		if (_bodyGlass != null && !HasTarget(_bodyGlass))
		{
			// Wallpaper stays sharp behind the page; _bodyGlass becomes the subtle dark
			// overlay (like 千咲工具箱 .bg-wallpaper-tint) instead of blurring everything.
			ApplyWallpaperOverlay();
		}
		if (_titleGlass != null && !HasTarget(_titleGlass))
		{
			_glassTargets.Add(new GlassTarget
			{
				Kind = GlassKind.Title,
				El = _titleGlass,
				RadiusPx = 0.0,
				Zoom = 1.04,
				Refract = 0.05,
				Chroma = 0.008,
				Frost = 0.6,
				Highlight = 0.45,
				WaveAmp = 0.003,
				WaveScale = 1.2,
				WaveSpeed = 0.0,
				EdgeBevel = 0.35,
				Veil = 0.1
			});
		}
		if (_navGlass != null && !HasTarget(_navGlass))
		{
			_glassTargets.Add(new GlassTarget
			{
				Kind = GlassKind.NavRail,
				El = _navGlass,
				RadiusPx = 16.0,
				Zoom = 1.04,
				Refract = 0.05,
				Chroma = 0.012,
				Frost = 0.45,
				Highlight = 0.36,
				WaveAmp = 0.0008,
				WaveScale = 2.0,
				WaveSpeed = 0.0,
				EdgeBevel = 0.03,
				Veil = 0.1
			});
		}
		if (_navGlass != null)
		{
			_navGlass.SizeChanged += delegate
			{
				ScheduleGlassRefresh();
			};
		}
		ApplyAllGlassTargets();
		if (_glassRefreshTimer == null)
		{
			_glassRefreshTimer = new DispatcherTimer
			{
				Interval = TimeSpan.FromMilliseconds(100.0)
			};
			_glassRefreshTimer.Tick += delegate
			{
				_glassRefreshTimer.Stop();
				try
				{
					ApplyAllGlassTargets();
				}
				catch (Exception ex)
				{
					Log("glass refresh: " + ex.Message);
				}
			};
			panForm.SizeChanged += delegate
			{
				ScheduleGlassRefresh();
			};
			if (_imgBack != null)
			{
				_imgBack.SizeChanged += delegate
				{
					ScheduleGlassRefresh();
				};
			}
			if (_titleGlass != null)
			{
				_titleGlass.SizeChanged += delegate
				{
					ScheduleGlassRefresh();
				};
			}
			try
			{
				panForm.AddHandler(ScrollViewer.ScrollChangedEvent, (ScrollChangedEventHandler)delegate
				{
					ScheduleGlassRefresh();
				}, handledEventsToo: true);
			}
			catch
			{
			}
		}
		DispatcherTimer once = new DispatcherTimer
		{
			Interval = TimeSpan.FromMilliseconds(800.0)
		};
		once.Tick += delegate
		{
			once.Stop();
			try
			{
				ApplyAllGlassTargets();
			}
			catch (Exception ex)
			{
				Log("glass once: " + ex.Message);
			}
		};
		once.Start();
	}

	private static void ScheduleGlassRefresh()
	{
		ArmGlassAnimation(620);
	}

	private static void ArmGlassAnimation(int ms)
	{
		_glassAnimUntil = DateTime.UtcNow.AddMilliseconds(ms);
		if (!_glassRenderingHooked)
		{
			_glassRenderingHooked = true;
			CompositionTarget.Rendering += OnGlassRendering;
		}
	}

	private static void OnGlassRendering(object sender, EventArgs e)
	{
		try
		{
			if (DateTime.UtcNow > _glassAnimUntil)
			{
				CompositionTarget.Rendering -= OnGlassRendering;
				_glassRenderingHooked = false;
				ApplyAllGlassTargets();
			}
			else
			{
				ApplyAllGlassTargets();
			}
		}
		catch (Exception ex)
		{
			try
			{
				CompositionTarget.Rendering -= OnGlassRendering;
			}
			catch
			{
			}
			_glassRenderingHooked = false;
			Log("glass rendering: " + ex.Message);
		}
	}

	private static void RefreshBackdropInfo()
	{
		try
		{
			_bgBmp = null;
			if (_imgBack != null && _imgBack.Visibility == Visibility.Visible && _imgBack.Background is ImageBrush { ImageSource: BitmapSource imageSource })
			{
				double actualWidth = _imgBack.ActualWidth;
				double actualHeight = _imgBack.ActualHeight;
				if (!(actualWidth < 2.0) && !(actualHeight < 2.0))
				{
					double num = imageSource.PixelWidth;
					double num2 = imageSource.PixelHeight;
					double num3 = (_bgScale = Math.Max(actualWidth / num, actualHeight / num2));
					_bgOffX = (actualWidth - num * num3) / 2.0;
					_bgOffY = (actualHeight - num2 * num3) / 2.0;
					_bgBmp = imageSource;
					bool paletteStale = _paletteBmp == null || !ReferenceEquals(_paletteBmp, imageSource);
					if (paletteStale && DateTime.UtcNow - _paletteCalcAt > TimeSpan.FromSeconds(1.5))
					{
						_paletteCalcAt = DateTime.UtcNow;
						_paletteBmp = imageSource;
						ComputePalette(imageSource);
					}
				}
			}
		}
		catch (Exception ex)
		{
			Log("RefreshBackdropInfo: " + ex.Message);
			_bgBmp = null;
		}
	}

	private static void ComputePalette(BitmapSource bmp)
	{
		try
		{
			BitmapSource bitmapSource = bmp;
			if (bitmapSource.Format != PixelFormats.Bgra32)
			{
				bitmapSource = new FormatConvertedBitmap(bmp, PixelFormats.Bgra32, null, 0.0);
			}
			int pixelWidth = bitmapSource.PixelWidth;
			int pixelHeight = bitmapSource.PixelHeight;
			if (pixelWidth < 2 || pixelHeight < 2)
			{
				return;
			}
			int num = pixelWidth * 4;
			byte[] array = new byte[num * pixelHeight];
			bitmapSource.CopyPixels(array, num, 0);
			int num2 = Math.Max(1, pixelWidth / 64);
			int num3 = Math.Max(1, pixelHeight / 64);
			double num4 = 0.0;
			double num5 = 0.0;
			double num6 = 0.0;
			double num7 = 0.0;
			double num8 = 0.0;
			double num9 = 0.0;
			double num10 = 0.0;
			double num11 = 0.0;
			double num12 = 0.0;
			double num13 = 0.0;
			double num14 = 0.0;
			double num15 = 0.0;
			double num16 = 0.0;
			double num17 = 0.0;
			for (int i = 0; i < pixelHeight; i += num3)
			{
				double num18 = (double)i / (double)pixelHeight;
				for (int j = 0; j < pixelWidth; j += num2)
				{
					int num19 = i * num + j * 4;
					double num20 = (int)array[num19];
					double num21 = (int)array[num19 + 1];
					double num22 = (int)array[num19 + 2];
					if (num18 < 0.3)
					{
						num4 += num22;
						num5 += num21;
						num6 += num20;
						num7 += 1.0;
					}
					else if (num18 < 0.62)
					{
						num8 += num22;
						num9 += num21;
						num10 += num20;
						num11 += 1.0;
					}
					else
					{
						num12 += num22;
						num13 += num21;
						num14 += num20;
						num15 += 1.0;
					}
					num16 += (0.2126 * num22 + 0.7152 * num21 + 0.0722 * num20) / 255.0;
					num17 += 1.0;
				}
			}
			Func<double, double, byte> func = (double sum, double n) => (byte)Math.Min(255.0, Math.Max(0.0, sum / Math.Max(1.0, n)));
			Color color = Color.FromRgb(func(num4, num7), func(num5, num7), func(num6, num7));
			Color color2 = Color.FromRgb(func(num8, num11), func(num9, num11), func(num10, num11));
			Color color3 = Color.FromRgb(func(num12, num15), func(num13, num15), func(num14, num15));
			double lum = num16 / Math.Max(1.0, num17);
			GlassStyles.SetWallpaper(color, color2, color3, lum);
			ApplyWallpaperOverlay();
			try
			{
				if (_panForm != null)
				{
					RecolorAdaptiveText(_panForm, lum);
					KclUi.SetHeaderInk(lum > 0.58);
				}
			}
			catch
			{
			}
			_paletteVersion++;
			string[] obj = new string[8] { "palette top=", null, null, null, null, null, null, null };
			Color color4 = color;
			obj[1] = color4.ToString();
			obj[2] = " mid=";
			color4 = color2;
			obj[3] = color4.ToString();
			obj[4] = " bot=";
			color4 = color3;
			obj[5] = color4.ToString();
			obj[6] = " lum=";
			obj[7] = lum.ToString("0.00");
			Log(string.Concat(obj));
		}
		catch (Exception ex)
		{
			Log("ComputePalette: " + ex.Message);
		}
	}

	private static void ApplyAllGlassTargets()
	{
		if (_panForm == null)
		{
			return;
		}
		RefreshBackdropInfo();
		int num = 0;
		for (int num2 = _glassTargets.Count - 1; num2 >= 0; num2--)
		{
			GlassTarget glassTarget = _glassTargets[num2];
			if (glassTarget.Kind != GlassKind.Popup || (_comboGlassHost != null && _comboGlassHost.Visibility == Visibility.Visible))
			{
				if (glassTarget.El == null || !glassTarget.El.IsLoaded)
				{
					if (glassTarget.Kind == GlassKind.Dialog && (glassTarget.El == null || PresentationSource.FromVisual(glassTarget.El) == null))
					{
						_glassTargets.RemoveAt(num2);
					}
				}
				else
				{
					try
					{
						ApplyGlassTarget(glassTarget);
						num++;
					}
					catch (Exception ex)
					{
						Log("ApplyGlassTarget(" + glassTarget.Kind.ToString() + "): " + ex.Message);
					}
				}
			}
		}
	}

	private static void EnsureExtendedBackdrop(double needRows = 0.0)
	{
		try
		{
			if (_bgBmp == null)
			{
				return;
			}
			BitmapSource bitmapSource = _bgBmp;
			if (bitmapSource.Format != PixelFormats.Bgra32 && bitmapSource.Format != PixelFormats.Pbgra32)
			{
				bitmapSource = new FormatConvertedBitmap(bitmapSource, PixelFormats.Bgra32, null, 0.0);
			}
			int pixelWidth = bitmapSource.PixelWidth;
			int pixelHeight = bitmapSource.PixelHeight;
			if (pixelWidth < 2 || pixelHeight < 2)
			{
				return;
			}
			int num = pixelHeight * 4;
			if (needRows > 0.0)
			{
				int val = (int)Math.Ceiling((needRows + (double)pixelHeight) / 1024.0) * 1024 + pixelHeight;
				num = Math.Min(pixelHeight * 16, Math.Max(num, val));
			}
			if (_bgExtBmp != null && _bgExtKey == _bgBmp && _bgExtBmp.PixelHeight >= num)
			{
				return;
			}
			int num2 = pixelWidth * 4;
			byte[] array = new byte[num2 * pixelHeight];
			bitmapSource.CopyPixels(array, num2, 0);
			int num3 = Math.Max(1, 2 * (pixelHeight - 1));
			byte[] array2 = new byte[num2 * num];
			for (int i = 0; i < num; i++)
			{
				int num4 = (i - pixelHeight) % num3;
				if (num4 < 0)
				{
					num4 += num3;
				}
				int num5 = ((num4 < pixelHeight) ? num4 : (num3 - num4));
				Buffer.BlockCopy(array, num5 * num2, array2, i * num2, num2);
			}
			BitmapSource bitmapSource2 = BitmapSource.Create(pixelWidth, num, 96.0, 96.0, PixelFormats.Bgra32, null, array2, num2);
			bitmapSource2.Freeze();
			_bgExtBmp = bitmapSource2;
			_bgExtKey = _bgBmp;
		}
		catch (Exception ex)
		{
			Log("EnsureExtendedBackdrop: " + ex.Message);
		}
	}

	private static ImageBrush MakeBackdropBrush(Rect r, bool mirrorStretchedList = false)
	{
		if (_bgBmp == null || _bgScale <= 0.0 || r.Width < 1.0 || r.Height < 1.0)
		{
			return null;
		}
		int pixelWidth = _bgBmp.PixelWidth;
		int pixelHeight = _bgBmp.PixelHeight;
		double num = (r.X - _bgOffX) / _bgScale;
		double num2 = (r.Y - _bgOffY) / _bgScale;
		double num3 = r.Width / _bgScale;
		double num4 = r.Height / _bgScale;
		if (num < -0.5 || num2 < -0.5 || num + num3 > (double)pixelWidth + 0.5 || num2 + num4 > (double)pixelHeight + 0.5)
		{
			// Only stretched list cards (expanded version groups, Mod / modpack /
			// resource result lists) enter this branch: their rect extends past one
			// wallpaper height. Mirror-tile the same bitmap 1:1 in window space so
			// the list never smears into vertical streaks. Collapsed bars and every
			// in-bounds card keep the original sampling untouched.
			if (mirrorStretchedList)
			{
				try
				{
					double dispW = (double)pixelWidth * _bgScale;
					double dispH = (double)pixelHeight * _bgScale;
					ImageBrush imageBrush = new ImageBrush(_bgBmp)
					{
						Viewbox = new Rect(0.0, 0.0, pixelWidth, pixelHeight),
						ViewboxUnits = BrushMappingMode.Absolute,
						Viewport = new Rect(_bgOffX - r.X, _bgOffY - r.Y, dispW, dispH),
						ViewportUnits = BrushMappingMode.Absolute,
						Stretch = Stretch.Fill,
						TileMode = TileMode.FlipY,
						AlignmentX = AlignmentX.Left,
						AlignmentY = AlignmentY.Top
					};
					return imageBrush;
				}
				catch (Exception ex)
				{
					Log("MakeBackdropBrush mirror: " + ex.Message);
				}
			}
			EnsureExtendedBackdrop(num2 + num4 + 8.0);
			if (_bgExtBmp != null)
			{
				double num5 = num;
				double num6 = num3;
				double num7 = num4;
				double num8 = num2 + (double)pixelHeight;
				if (num5 < 0.0)
				{
					double num9 = 0.0 - num5;
					num6 -= num9;
					num5 = 0.0;
				}
				if (num5 + num6 > (double)pixelWidth)
				{
					double num10 = (num5 + num6) / (double)pixelWidth;
					if (num10 > 1.0)
					{
						num6 /= num10;
						num7 /= num10;
					}
				}
				if (num6 >= 2.0 && num7 >= 2.0 && num5 >= 0.0 && num5 + num6 <= (double)pixelWidth + 0.05 && num8 >= 0.0 && num8 + num7 <= (double)_bgExtBmp.PixelHeight + 0.05)
				{
					return new ImageBrush(_bgExtBmp)
					{
						Viewbox = new Rect(num5, num8, num6, num7),
						ViewboxUnits = BrushMappingMode.Absolute,
						Stretch = Stretch.Fill,
						TileMode = TileMode.None,
						AlignmentX = AlignmentX.Center,
						AlignmentY = AlignmentY.Center,
						Transform = CreateWallpaperMotion(r.Width, r.Height, num5, num8, num6, num7, (double)pixelWidth * 0.5, (double)pixelHeight * 1.5)
					};
				}
			}
			Log($"bg ext fallback r=({r.X:F0},{r.Y:F0},{r.Width:F0}x{r.Height:F0}) scale={_bgScale:F3} raw=({num:F0},{num2:F0},{num3:F0}x{num4:F0})");
			double num11 = Math.Max(num3 / (double)pixelWidth, num4 / (double)pixelHeight);
			if (num11 > 1.0)
			{
				num3 /= num11;
				num4 /= num11;
			}
			double num12 = (r.X + r.Width / 2.0 - _bgOffX) / _bgScale;
			double num13 = (r.Y + r.Height / 2.0 - _bgOffY) / _bgScale;
			num = num12 - num3 / 2.0;
			num2 = num13 - num4 / 2.0;
			if (num < 0.0)
			{
				num = 0.0;
			}
			if (num2 < 0.0)
			{
				num2 = 0.0;
			}
			if (num + num3 > (double)pixelWidth)
			{
				num = (double)pixelWidth - num3;
			}
			if (num2 + num4 > (double)pixelHeight)
			{
				num2 = (double)pixelHeight - num4;
			}
		}
		if (num3 < 2.0 || num4 < 2.0)
		{
			return null;
		}
		return new ImageBrush(_bgBmp)
		{
			Viewbox = new Rect(num, num2, num3, num4),
			ViewboxUnits = BrushMappingMode.Absolute,
			Stretch = Stretch.Fill,
			TileMode = TileMode.None,
			AlignmentX = AlignmentX.Center,
			AlignmentY = AlignmentY.Center,
			Transform = CreateWallpaperMotion(r.Width, r.Height, num, num2, num3, num4, (double)pixelWidth * 0.5, (double)pixelHeight * 0.5)
		};
	}

	private static LiquidGlassEffect EnsureGlassEffect(UIElement el)
	{
		if (el.Effect is LiquidGlassEffect result)
		{
			return result;
		}
		if (!LiquidGlassEffect.Available)
		{
			return null;
		}
		return (LiquidGlassEffect)(el.Effect = new LiquidGlassEffect());
	}

	private static void ApplyGlassTarget(GlassTarget t)
	{
		if (t.El == null)
		{
			return;
		}
		double actualWidth = t.El.ActualWidth;
		double actualHeight = t.El.ActualHeight;
		if (actualWidth < 2.0 || actualHeight < 2.0)
		{
			return;
		}
		Rect r = new Rect(0.0, 0.0, actualWidth, actualHeight);
		bool flag = false;
		if (t.Kind == GlassKind.Body)
		{
			if (_imgBack != null)
			{
				r = new Rect(0.0, 0.0, _imgBack.ActualWidth, _imgBack.ActualHeight);
				flag = true;
			}
		}
		else if (t.Kind == GlassKind.Title)
		{
			double width = ((_imgBack != null) ? _imgBack.ActualWidth : actualWidth);
			r = new Rect(0.0, 0.0, width, actualHeight);
			flag = true;
		}
		else if (t.Kind == GlassKind.NavRail)
		{
			try
			{
				double val = ((_imgBack != null) ? _imgBack.ActualHeight : actualHeight);
				double height = Math.Min(actualHeight, Math.Max(2.0, val));
				r = new Rect(0.0, 0.0, actualWidth, height);
				flag = true;
			}
			catch
			{
			}
		}
		else
		{
			try
			{
				r = t.El.TransformToAncestor(_panForm).TransformBounds(new Rect(0.0, 0.0, actualWidth, actualHeight));
				Point point = _imgBack.TranslatePoint(new Point(0.0, 0.0), _panForm);
				r.X -= point.X;
				r.Y -= point.Y;
				flag = true;
			}
			catch
			{
			}
		}
		double padNorm = 0.0;
		if (flag && _bgBmp != null && _imgBack != null)
		{
			double bgW = _imgBack.ActualWidth;
			double bgH = _imgBack.ActualHeight;
			if (bgW > 2.0 && bgH > 2.0)
			{
				// Pages kept alive off-screen can report huge layout rects; never feed them to the shader.
				if (r.X > bgW + 48.0 || r.Y > bgH + 48.0 || r.X + r.Width < -48.0 || r.Y + r.Height < -48.0)
				{
					return;
				}
				// Only tall list cards (Mod / modpack / resource / expanded version
				// groups) may be many screens high. Let them reach the mirror-tiled
				// backdrop path; otherwise they keep the first brush assigned while
				// collapsed and WPF stretches it into vertical stripes.
				double maxHeightFactor = t.Kind == GlassKind.Card ? 60.0 : 2.5;
				if (r.Width > bgW * 2.0 || r.Height > bgH * maxHeightFactor)
				{
					return;
				}
				if (t.Kind == GlassKind.Card || t.Kind == GlassKind.Dialog || t.Kind == GlassKind.Popup)
				{
					double avail = Math.Min(Math.Min(r.X, r.Y), Math.Min(bgW - (r.X + r.Width), bgH - (r.Y + r.Height)));
					double padPx = Math.Max(0.0, Math.Min(Math.Max(t.PadPx, 0.0), avail - 1.0));
					if (padPx > 0.5)
					{
						r = new Rect(r.X - padPx, r.Y - padPx, r.Width + padPx * 2.0, r.Height + padPx * 2.0);
						padNorm = padPx / Math.Max(1.0, actualHeight);
					}
				}
			}
		}
		ImageBrush imageBrush = null;
		bool flag2 = false;
		if (flag && _bgBmp != null)
		{
			if (t.LastBrush != null && t.LastBmp == _bgBmp && Math.Abs(t.MapX - r.X) < 0.4 && Math.Abs(t.MapY - r.Y) < 0.4 && Math.Abs(t.MapW - r.Width) < 0.4 && Math.Abs(t.MapH - r.Height) < 0.4)
			{
				imageBrush = t.LastBrush;
			}
			else
			{
				imageBrush = MakeBackdropBrush(r, t.Kind == GlassKind.Card);
				if (imageBrush != null)
				{
					t.LastBrush = imageBrush;
					t.LastBmp = _bgBmp;
					t.MapX = r.X;
					t.MapY = r.Y;
					t.MapW = r.Width;
					t.MapH = r.Height;
					flag2 = true;
				}
			}
		}
		LiquidGlassEffect liquidGlassEffect = ((imageBrush != null) ? EnsureGlassEffect(t.El) : null);
		if (liquidGlassEffect != null)
		{
			// Adaptive tint: reference-like dark navy glass everywhere, but lighter on
			// dark wallpapers and slightly denser on bright ones so white text stays
			// readable (same idea as 千咲工具箱's jishi light-wallpaper override).
			double brightBoost = Math.Max(0.0, Math.Min(1.0, (GlassStyles.WallLum - 0.42) / 0.38));
			double shorter = Math.Min(actualWidth, actualHeight);
			double edgePushPx = Math.Min(100.0, Math.Max(78.0, 1.25 * shorter));
			double edgePushNorm = edgePushPx / Math.Max(1.0, actualHeight);
			// Wider refraction decay than the CSS reference so the bent edge band is
			// clearly visible like thick crystal glass instead of a 1px rim.
			double decayPx = Math.Min(18.0, 0.16 * shorter);
			double decayNorm = decayPx / Math.Max(1.0, actualHeight);
			double borderNorm = 1.0 / Math.Max(1.0, actualHeight);
			double glowWidthNorm = 8.0 / Math.Max(1.0, actualHeight);
			Color tint;
			double tintStrength;
			double glowStrength;
			double blurPx;
			switch (t.Kind)
			{
			case GlassKind.Sidebar:
				tint = Color.FromRgb(196, 210, 234);
				tintStrength = 0.045;
				glowStrength = 0.26;
				blurPx = 1.4;
				break;
			case GlassKind.Dialog:
			case GlassKind.Popup:
				tint = Color.FromRgb(204, 216, 238);
				tintStrength = 0.06;
				glowStrength = 0.34;
				blurPx = 1.6;
				break;
			case GlassKind.Body:
				tint = Color.FromRgb(30, 36, 52);
				tintStrength = 0.03;
				glowStrength = 0.0;
				blurPx = 1.6;
				break;
			case GlassKind.Title:
			case GlassKind.NavRail:
				tint = Color.FromRgb(200, 212, 234);
				tintStrength = 0.035;
				glowStrength = 0.18;
				blurPx = 1.4;
				break;
			default:
				tint = Color.FromRgb(204, 216, 238);
				tintStrength = 0.05;
				glowStrength = 0.32;
				blurPx = 1.6;
				break;
			}
			double blurSpread = Math.Max(0.003, Math.Min(0.085, blurPx / Math.Max(1.0, actualHeight)));
			double saturation = 1.0;
			if (Math.Abs(t.LastW - actualWidth) > 0.1 || Math.Abs(t.LastH - actualHeight) > 0.1 || Math.Abs(t.LastPad - padNorm) > 0.0005 || t.LastPalette != _paletteVersion || !t.ShaderApplied)
			{
				double aspect = actualWidth / actualHeight;
				double radiusNorm = Math.Min(t.RadiusPx, shorter * 0.5) / Math.Max(1.0, actualHeight);
				// Configure(aspect, radius, unusedZoom, EdgePush, Chroma, GlowWidth, Highlight, Decay, ..., BorderWidth, GlowStrength, ...)
				liquidGlassEffect.Configure(aspect, radiusNorm, 1.0, edgePushNorm, 0.0, glowWidthNorm, 1.45, decayNorm, 1.0, 0.0, borderNorm, glowStrength, tint, tintStrength, blurSpread, saturation, padNorm);
				t.LastW = actualWidth;
				t.LastH = actualHeight;
				t.LastPad = padNorm;
				t.LastPalette = _paletteVersion;
			}
			if (!flag2 && t.ShaderApplied)
			{
				return;
			}
			if (t.El is Border border)
			{
				border.Background = imageBrush;
				border.CornerRadius = new CornerRadius(0.0);
				border.BorderThickness = new Thickness(0.0);
				border.BorderBrush = null;
			}
			else if (t.El is Shape shape)
			{
				if (shape is Rectangle rectangle && (rectangle.RadiusX > 0.0 || rectangle.RadiusY > 0.0))
				{
					rectangle.RadiusX = 0.0;
					rectangle.RadiusY = 0.0;
				}
				shape.Fill = imageBrush;
			}
			t.ShaderApplied = true;
			EnsureMicro(t);
			return;
		}
		t.ShaderApplied = false;
		t.LastBrush = null;
		t.LastBmp = null;
		t.LastPalette = -1;
		t.LastW = 0.0;
		t.LastH = 0.0;
		Brush brush = t.Kind switch
		{
			GlassKind.Sidebar => GlassStyles.SidebarBrush(), 
			GlassKind.Dialog => GlassStyles.DialogBrush(), 
			GlassKind.Popup => GlassStyles.DialogBrush(), 
			GlassKind.Body => GlassStyles.VeilBrush(), 
			GlassKind.Title => GlassStyles.TitleBrush(), 
			GlassKind.NavRail => GlassStyles.TitleBrush(), 
			_ => GlassStyles.CardBrush(), 
		};
		if (t.El is Border border2)
		{
			if (t.El.Effect is LiquidGlassEffect)
			{
				t.El.Effect = null;
			}
			border2.CornerRadius = new CornerRadius(Math.Max(t.RadiusPx, 0.0));
			border2.BorderThickness = new Thickness(1.0);
			border2.BorderBrush = GlassStyles.RimBrush();
			border2.Background = brush;
		}
		else if (t.El is Shape shape2)
		{
			if (t.El.Effect is LiquidGlassEffect)
			{
				t.El.Effect = null;
			}
			if (shape2 is Rectangle rectangle2 && t.RadiusPx > 0.0)
			{
				rectangle2.RadiusX = t.RadiusPx;
				rectangle2.RadiusY = t.RadiusPx;
			}
			shape2.Fill = brush;
		}
	}

	private static void EnsureMicro(GlassTarget t)
	{
		try
		{
			if (t == null || t.El == null || (t.Kind != GlassKind.Card && t.Kind != GlassKind.Dialog && t.Kind != GlassKind.Sidebar))
			{
				return;
			}
			DependencyObject dependencyObject = t.El;
			FrameworkElement frameworkElement = null;
			for (int i = 0; i < 4; i++)
			{
				if (dependencyObject == null)
				{
					break;
				}
				dependencyObject = VisualTreeHelper.GetParent(dependencyObject) ?? LogicalTreeHelper.GetParent(dependencyObject);
				if (dependencyObject is FrameworkElement { IsHitTestVisible: not false } frameworkElement2)
				{
					frameworkElement = frameworkElement2;
					break;
				}
			}
			if (frameworkElement == null || !_microHosts.Add(frameworkElement))
			{
				return;
			}
			Action<bool> apply = delegate(bool hovered)
			{
				try
				{
					if (t.El.Effect is LiquidGlassEffect liquidGlassEffect)
					{
						DoubleAnimation animation = new DoubleAnimation(hovered ? (t.Highlight * 1.35 + 0.12) : t.Highlight, TimeSpan.FromMilliseconds(160.0))
						{
							EasingFunction = new CubicEase
							{
								EasingMode = EasingMode.EaseOut
							}
						};
						liquidGlassEffect.BeginAnimation(LiquidGlassEffect.HighlightProperty, animation);
					}
				}
				catch
				{
				}
			};
			frameworkElement.MouseEnter += delegate
			{
				apply(obj: true);
			};
			frameworkElement.MouseLeave += delegate
			{
				try
				{
					if (t.El.Effect is LiquidGlassEffect liquidGlassEffect)
					{
						liquidGlassEffect.BeginAnimation(LiquidGlassEffect.HighlightProperty, new DoubleAnimation(t.Highlight, TimeSpan.FromMilliseconds(180.0))
						{
							EasingFunction = new CubicEase
							{
								EasingMode = EasingMode.EaseOut
							}
						});
						liquidGlassEffect.BeginAnimation(LiquidGlassEffect.VeilProperty, new DoubleAnimation(t.Veil, TimeSpan.FromMilliseconds(140.0)));
					}
				}
				catch
				{
				}
			};
			frameworkElement.PreviewMouseLeftButtonDown += delegate
			{
				try
				{
					if (t.El.Effect is LiquidGlassEffect liquidGlassEffect)
					{
						liquidGlassEffect.BeginAnimation(LiquidGlassEffect.VeilProperty, new DoubleAnimation(t.Veil + 0.07, TimeSpan.FromMilliseconds(90.0)));
					}
				}
				catch
				{
				}
			};
			frameworkElement.PreviewMouseLeftButtonUp += delegate
			{
				try
				{
					if (t.El.Effect is LiquidGlassEffect liquidGlassEffect)
					{
						liquidGlassEffect.BeginAnimation(LiquidGlassEffect.VeilProperty, new DoubleAnimation(t.Veil, TimeSpan.FromMilliseconds(150.0))
						{
							EasingFunction = new CubicEase
							{
								EasingMode = EasingMode.EaseOut
							}
						});
					}
				}
				catch
				{
				}
			};
		}
		catch
		{
		}
	}

	private static void AddBodyGlass(Grid panForm)
	{
		if (_imgBack != null)
		{
			Rectangle rectangle = new Rectangle
			{
				IsHitTestVisible = false,
				Fill = Brushes.Transparent
			};
			if (panForm.RowDefinitions.Count > 1)
			{
				Grid.SetRow(rectangle, 1);
			}
			Panel.SetZIndex(rectangle, 0);
			int num = panForm.Children.IndexOf(_imgBack);
			int index = ((num >= 0) ? (num + 1) : 0);
			panForm.Children.Insert(index, rectangle);
			_bodyGlass = rectangle;
		}
	}

	private static void AddTitleGlass(Grid panTitle)
	{
		if (panTitle != null)
		{
			Rectangle rectangle = new Rectangle
			{
				IsHitTestVisible = false,
				Fill = Brushes.Transparent
			};
			Panel.SetZIndex(rectangle, 0);
			panTitle.Children.Insert(0, rectangle);
			_titleGlass = rectangle;
		}
	}

	private static object GetMember(object o, string name)
	{
		if (o == null)
		{
			return null;
		}
		try
		{
			Type type = o.GetType();
			PropertyInfo property = type.GetProperty(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
			if (property != null)
			{
				return property.GetValue(o, null);
			}
			FieldInfo field = type.GetField(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
			if (field != null)
			{
				return field.GetValue(o);
			}
		}
		catch
		{
		}
		return null;
	}

	private static void ForceRailIcon(FrameworkElement logo)
	{
		if (logo == null || _railVisualGuard)
		{
			return;
		}
		_railVisualGuard = true;
		try
		{
			if (logo is Shape shape)
			{
				shape.Fill = RailIconBrush;
			}
		}
		catch
		{
		}
		finally
		{
			_railVisualGuard = false;
		}
	}

	private static void ApplyRailVisual(FrameworkElement btn, FrameworkElement logo)
	{
		if (btn == null || _railVisualGuard)
		{
			return;
		}
		_railVisualGuard = true;
		try
		{
			bool flag = false;
			object member = GetMember(btn, "Checked");
			if (member is bool)
			{
				flag = (bool)member;
			}
			bool isMouseOver = btn.IsMouseOver;
			if (flag)
			{
				btn.SetValue(Border.BackgroundProperty, RailActiveBg);
				btn.SetValue(Border.BorderBrushProperty, RailActiveBorder);
				btn.SetValue(UIElement.EffectProperty, CreateRailGlow());
				if (logo != null)
				{
					logo.Opacity = 1.0;
				}
			}
			else if (isMouseOver)
			{
				btn.SetValue(Border.BackgroundProperty, RailHoverBg);
				btn.SetValue(Border.BorderBrushProperty, RailHoverBorder);
				btn.SetValue(UIElement.EffectProperty, null);
				if (logo != null)
				{
					logo.Opacity = 1.0;
				}
			}
			else
			{
				btn.SetValue(Border.BackgroundProperty, RailIdleBg);
				btn.SetValue(Border.BorderBrushProperty, RailIdleBorder);
				btn.SetValue(UIElement.EffectProperty, null);
				if (logo != null)
				{
					logo.Opacity = 0.86;
				}
			}
			if (logo is Shape shape)
			{
				shape.Fill = RailIconBrush;
			}
		}
		catch
		{
		}
		finally
		{
			_railVisualGuard = false;
		}
	}

	private static DropShadowEffect CreateRailGlow()
	{
		return new DropShadowEffect
		{
			Color = Color.FromRgb(byte.MaxValue, 236, 218),
			BlurRadius = 18.0,
			ShadowDepth = 0.0,
			Opacity = 0.5,
			RenderingBias = RenderingBias.Performance
		};
	}

	private static void StyleNavTab(StackPanel tabs)
	{
		if (tabs == null)
		{
			return;
		}
		foreach (object child in tabs.Children)
		{
			Border btn = child as Border;
			if (btn == null)
			{
				continue;
			}
			btn.Width = 40.0;
			btn.Height = 40.0;
			btn.MinWidth = 40.0;
			btn.MaxWidth = 40.0;
			btn.MinHeight = 40.0;
			btn.MaxHeight = 40.0;
			btn.CornerRadius = new CornerRadius(11.5);
			btn.BorderThickness = new Thickness(1.0);
			btn.Margin = new Thickness(0.0, 5.0, 0.0, 5.0);
			btn.HorizontalAlignment = HorizontalAlignment.Center;
			btn.VerticalAlignment = VerticalAlignment.Center;
			btn.Background = RailIdleBg;
			btn.BorderBrush = RailIdleBorder;
			btn.Cursor = Cursors.Hand;
			if (btn.Child is StackPanel stackPanel)
			{
				stackPanel.Orientation = Orientation.Vertical;
				stackPanel.HorizontalAlignment = HorizontalAlignment.Center;
				stackPanel.VerticalAlignment = VerticalAlignment.Center;
			}
			FrameworkElement logo = GetMember(btn, "ShapeLogo") as FrameworkElement;
			if (logo != null)
			{
				logo.Width = 20.0;
				logo.Height = 20.0;
				logo.MaxWidth = 20.0;
				logo.MaxHeight = 20.0;
				logo.Margin = new Thickness(0.0);
				logo.HorizontalAlignment = HorizontalAlignment.Center;
				logo.VerticalAlignment = VerticalAlignment.Center;
				logo.Opacity = 0.86;
				if (logo is Shape shape)
				{
					shape.Fill = RailIconBrush;
				}
			}
			if (GetMember(btn, "LabText") is TextBlock textBlock)
			{
				textBlock.Visibility = Visibility.Collapsed;
			}
			DependencyPropertyDescriptor.FromProperty(Border.BackgroundProperty, typeof(Border)).AddValueChanged(btn, delegate
			{
				ApplyRailVisual(btn, logo);
			});
			if (logo is Shape)
			{
				DependencyPropertyDescriptor.FromProperty(Shape.FillProperty, typeof(Shape)).AddValueChanged(logo, delegate
				{
					ForceRailIcon(logo);
				});
			}
			btn.MouseEnter += delegate
			{
				ApplyRailVisual(btn, logo);
			};
			btn.MouseLeave += delegate
			{
				ApplyRailVisual(btn, logo);
			};
			ApplyRailVisual(btn, logo);
		}
	}

	internal static void OpenTerraPage()
	{
		try
		{
			KclHub.Open("terracotta");
		}
		catch (Exception ex)
		{
			Log("OpenTerraPage: " + ex.Message);
		}
	}

	private static void HookTerracottaTab(StackPanel tabs)
	{
		//IL_00ab: Unknown result type (might be due to invalid IL or missing references)
		//IL_00b5: Expected O, but got Unknown
		if (_terraHooked || tabs == null || tabs.Children.Count < 3)
		{
			return;
		}
		MyRadioButton tab2 = default(MyRadioButton);
		ref MyRadioButton reference = ref tab2;
		UIElement uIElement = tabs.Children[2];
		reference = (MyRadioButton)(object)((uIElement is MyRadioButton) ? uIElement : null);
		if (tab2 == null)
		{
			Log("terra: tab2 is not MyRadioButton");
			return;
		}
		_terraHooked = true;
		_terraTabs = tabs;
		_terraTab2 = tab2;
		try
		{
			((UIElement)(object)tab2).Visibility = Visibility.Visible;
			((UIElement)(object)tab2).IsVisibleChanged += delegate
			{
				if (((UIElement)(object)tab2).Visibility != Visibility.Visible)
				{
					((UIElement)(object)tab2).Visibility = Visibility.Visible;
				}
			};
			tab2.PreviewClick += (PreviewClickEventHandler)delegate(object s, RouteEventArgs e)
			{
				e.Handled = true;
				try
				{
					ShowTerracottaPage(tabs, tab2);
				}
				catch (Exception ex2)
				{
					Log("terra preview click: " + ex2);
				}
			};
			Log("terra: tab2 hook installed");
		}
		catch (Exception ex)
		{
			Log("terra hook: " + ex.Message);
		}
	}

	private static void HookHubTab(StackPanel tabs)
	{
		//IL_0054: Unknown result type (might be due to invalid IL or missing references)
		//IL_0059: Unknown result type (might be due to invalid IL or missing references)
		//IL_005f: Expected O, but got Unknown
		if (_hubTabHooked || tabs == null || tabs.Children.Count < 5)
		{
			return;
		}
		UIElement uIElement = tabs.Children[4];
		MyRadioButton val = (MyRadioButton)(object)((uIElement is MyRadioButton) ? uIElement : null);
		if (val == null)
		{
			Log("hub: tab4 is not MyRadioButton");
			return;
		}
		_hubTabHooked = true;
		try
		{
			object obj = _003C_003Ec._003C_003E9__172_0;
			if (obj == null)
			{
				PreviewClickEventHandler val2 = delegate(object s, RouteEventArgs e)
				{
					e.Handled = true;
					try
					{
						KclHub.Open();
					}
					catch (Exception ex2)
					{
						Log("hub tab: " + ex2.Message);
					}
				};
				_003C_003Ec._003C_003E9__172_0 = val2;
				obj = (object)val2;
			}
			val.PreviewClick += (PreviewClickEventHandler)obj;
			Log("hub: more tab hook installed");
		}
		catch (Exception ex)
		{
			Log("hub tab hook: " + ex.Message);
		}
	}

	private static void ShowTerracottaPage(StackPanel tabs, MyRadioButton tab2)
	{
		try
		{
			KclHub.Open("terracotta");
		}
		catch
		{
		}
	}

	private static void AddNavRail(Grid panForm, Grid panTitle)
	{
		if (panForm == null || panTitle == null || _navRail != null)
		{
			return;
		}
		Window owner = Window.GetWindow(panForm);
		if (owner == null)
		{
			Log("navrail: owner window missing");
			return;
		}
		Grid grid = new Grid
		{
			Tag = "KCL_NAV_RAIL",
			Width = 58.0,
			Margin = new Thickness(0.0, 10.0, 0.0, 10.0),
			HorizontalAlignment = HorizontalAlignment.Center,
			VerticalAlignment = VerticalAlignment.Stretch
		};
		_navGlass = new Rectangle
		{
			IsHitTestVisible = false,
			HorizontalAlignment = HorizontalAlignment.Stretch,
			VerticalAlignment = VerticalAlignment.Stretch,
			Fill = Brushes.Transparent
		};
		grid.Children.Add(_navGlass);
		grid.Children.Add(new Border
		{
			CornerRadius = new CornerRadius(16.0),
			BorderThickness = new Thickness(1.0),
			BorderBrush = GlassStyles.RimBrush(),
			IsHitTestVisible = false
		});
		try
		{
			FrameworkElement frameworkElement = CreateKclBadge(30.0);
			frameworkElement.HorizontalAlignment = HorizontalAlignment.Center;
			frameworkElement.VerticalAlignment = VerticalAlignment.Top;
			frameworkElement.Margin = new Thickness(0.0, 11.0, 0.0, 0.0);
			Panel.SetZIndex(frameworkElement, 5);
			grid.Children.Add(frameworkElement);
		}
		catch (Exception ex)
		{
			Log("rail badge: " + ex.Message);
		}
		if (GetElem("PanTitleSelect") is StackPanel stackPanel)
		{
			if (stackPanel.Parent is Panel panel)
			{
				panel.Children.Remove(stackPanel);
			}
			stackPanel.Orientation = Orientation.Vertical;
			stackPanel.HorizontalAlignment = HorizontalAlignment.Center;
			stackPanel.VerticalAlignment = VerticalAlignment.Top;
			stackPanel.Height = double.NaN;
			stackPanel.Margin = new Thickness(0.0, 62.0, 0.0, 0.0);
			StyleNavTab(stackPanel);
			grid.Children.Add(stackPanel);
			HookTerracottaTab(stackPanel);
			HookHubTab(stackPanel);
			try
			{
				AddRailQuickActions(grid, 62 + Math.Max(0, stackPanel.Children.Count) * 50 - 2);
			}
			catch (Exception ex2)
			{
				Log("rail quick: " + ex2.Message);
			}
			Log("navrail: tabs reparented children=" + stackPanel.Children.Count);
		}
		else
		{
			Log("navrail: PanTitleSelect not found");
		}
		double val = ((owner.ActualHeight > 0.0) ? owner.ActualHeight : owner.Height);
		Window window = (_railWin = new Window
		{
			WindowStyle = WindowStyle.None,
			AllowsTransparency = true,
			Background = Brushes.Transparent,
			ShowInTaskbar = false,
			ShowActivated = false,
			ResizeMode = ResizeMode.NoResize,
			WindowStartupLocation = WindowStartupLocation.Manual,
			SizeToContent = SizeToContent.Manual,
			Width = 58.0,
			Height = Math.Max(120.0, val),
			Left = owner.Left - 16.0 - 58.0,
			Top = owner.Top,
			Content = grid,
			Title = "KCL PRO Rail"
		});
		try
		{
			window.Owner = owner;
		}
		catch (Exception ex3)
		{
			Log("rail owner deferred: " + ex3.Message);
		}
		window.ContentRendered += delegate
		{
			DeferGlassRefresh(30);
			DeferGlassRefresh(150);
		};
		owner.LocationChanged += delegate
		{
			UpdateRailWindowBounds(owner);
		};
		owner.SizeChanged += delegate
		{
			UpdateRailWindowBounds(owner);
		};
		owner.StateChanged += delegate
		{
			SyncRailWindowVisibility(owner);
		};
		owner.IsVisibleChanged += delegate(object s, DependencyPropertyChangedEventArgs e)
		{
			if (s is Window owner2)
			{
				SyncRailWindowVisibility(owner2);
			}
		};
		_navRail = grid;
		Log("navrail: separate window created at " + window.Left + "," + window.Top + " size " + 58.0 + "x" + window.Height);
		DeferGlassRefresh(60);
		DeferGlassRefresh(200);
		DeferGlassRefresh(500);
	}

	private static void AddRailQuickActions(Grid rail, double top)
	{
		if (rail != null)
		{
			_railQuickHosts.Clear();
			_railQuickActiveKey = null;
			StackPanel stackPanel = new StackPanel
			{
				HorizontalAlignment = HorizontalAlignment.Center,
				VerticalAlignment = VerticalAlignment.Top,
				Margin = new Thickness(0.0, top, 0.0, 0.0)
			};
			AddRailQuickAction(stackPanel, "skins", "皮肤与披风", "M21.6,18.2L13,11.75v-0.91c1.65,-0.49 2.8,-2.06 2.43,-3.77c-0.27,-1.26 -1.29,-2.29 -2.55,-2.57c-2.26,-0.49 -4.33,1.11 -4.79,3.28l1.96,0.39c0.24,-1.09 1.28,-1.88 2.42,-1.65c0.96,0.2 1.67,1.09 1.64,2.07c-0.04,1.14 -1.03,2.01 -2.17,2.01c-0.55,0 -1,0.45 -1,1v2.33L2.4,18.2c-0.75,0.55 -0.46,1.8 0.46,1.8h18.28c0.92,0 1.21,-1.25 0.46,-1.8zM5.43,18L12,13.07 18.57,18H5.43z");
			AddRailQuickAction(stackPanel, "ai", "AI 工坊", "M19,9l1.25,-2.75L23,5l-2.75,-1.25L19,1l-1.25,2.75L15,5l2.75,1.25L19,9zM9.5,9.5L7,4 4.5,9.5 0,12l4.5,2.5L7,20l2.5,-5.5L14,12 9.5,9.5zM19,15l-1.25,2.75L15,19l2.75,1.25L19,23l1.25,-2.75L23,19l-2.75,-1.25L19,15z");
			AddRailQuickAction(stackPanel, "launch", "启动与内存", "M15,9H9v6h6V9zm-2,4h-2v-2h2v2zm8,-2V9h-2V7c0,-1.1 -0.9,-2 -2,-2h-2V3h-2v2h-2V3H9v2H7c-1.1,0 -2,0.9 -2,2v2H3v2h2v2H3v2h2v2c0,1.1 0.9,2 2,2h2v2h2v-2h2v2h2v-2h2c1.1,0 2,-0.9 2,-2v-2h2v-2h-2v-2h2zm-4,6H7V7h10v10z");
			AddRailQuickAction(stackPanel, "stats", "时长与相册", "M22,16V4c0,-1.1 -0.9,-2 -2,-2H8c-1.1,0 -2,0.9 -2,2v12c0,1.1 0.9,2 2,2h12c1.1,0 2,-0.9 2,-2zM11,12l2.03,2.71L16,11l4,5H8l3,-4zM2,6v14c0,1.1 0.9,2 2,2h14v-2H4V6H2z");
			AddRailQuickAction(stackPanel, "world", "存档地图", "M20.5,3l-0.16,0.03L15,5.1 9,3 3.36,4.9c-0.21,0.07 -0.36,0.25 -0.36,0.48V20.5c0,0.28 0.22,0.5 0.5,0.5l0.16,-0.03L9,18.9l6,2.1 5.64,-1.9c0.21,-0.07 0.36,-0.25 0.36,-0.48V3.5c0,-0.28 -0.22,-0.5 -0.5,-0.5zM15,19l-6,-2.11V5l6,2.11V19z");
			AddRailQuickAction(stackPanel, "appearance", "壁纸与外观", "M12,2C6.49,2 2,6.49 2,12s4.49,10 10,10c1.38,0 2.5,-1.12 2.5,-2.5 0,-0.61 -0.23,-1.2 -0.64,-1.67 -0.08,-0.1 -0.13,-0.21 -0.13,-0.33 0,-0.28 0.22,-0.5 0.5,-0.5H16c3.31,0 6,-2.69 6,-6 0,-4.96 -4.49,-9 -10,-9zM6.5,13C5.67,13 5,12.33 5,11.5S5.67,10 6.5,10 8,10.67 8,11.5 7.33,13 6.5,13zM9.5,9C8.67,9 8,8.33 8,7.5S8.67,6 9.5,6 11,6.67 11,7.5 10.33,9 9.5,9zM14.5,9c-0.83,0 -1.5,-0.67 -1.5,-1.5S13.67,6 14.5,6 16,6.67 16,7.5 15.33,9 14.5,9zM17.5,13c-0.83,0 -1.5,-0.67 -1.5,-1.5s0.67,-1.5 1.5,-1.5 1.5,0.67 1.5,1.5 -0.67,1.5 -1.5,1.5z");
			Panel.SetZIndex(stackPanel, 6);
			rail.Children.Add(stackPanel);
		}
	}

	private static void AddRailQuickAction(StackPanel quick, string key, string tooltip, string pathData)
	{
		System.Windows.Shapes.Path icon;
		try
		{
			icon = new System.Windows.Shapes.Path
			{
				Data = Geometry.Parse(pathData),
				Fill = RailIconBrush,
				Width = 20.0,
				Height = 20.0,
				MaxWidth = 20.0,
				MaxHeight = 20.0,
				Stretch = Stretch.Uniform,
				HorizontalAlignment = HorizontalAlignment.Center,
				VerticalAlignment = VerticalAlignment.Center,
				Opacity = 0.86,
				IsHitTestVisible = false
			};
		}
		catch (Exception ex)
		{
			Log("rail quick icon " + key + ": " + ex.Message);
			icon = new System.Windows.Shapes.Path
			{
				Width = 20.0,
				Height = 20.0,
				Fill = RailIconBrush,
				Opacity = 0.86
			};
		}
		Border host = new Border
		{
			Width = 40.0,
			Height = 40.0,
			MinWidth = 40.0,
			MaxWidth = 40.0,
			MinHeight = 40.0,
			MaxHeight = 40.0,
			CornerRadius = new CornerRadius(11.5),
			Background = RailIdleBg,
			BorderBrush = RailIdleBorder,
			BorderThickness = new Thickness(1.0),
			Margin = new Thickness(0.0, 3.0, 0.0, 3.0),
			HorizontalAlignment = HorizontalAlignment.Center,
			VerticalAlignment = VerticalAlignment.Center,
			Cursor = Cursors.Hand,
			Child = icon,
			ToolTip = tooltip + " · 打开工作台"
		};
		ToolTipService.SetInitialShowDelay(host, 260);
		ToolTipService.SetShowDuration(host, 4000);
		host.MouseEnter += delegate
		{
			if (!(_railQuickActiveKey == key))
			{
				host.Background = RailHoverBg;
				host.BorderBrush = RailHoverBorder;
				host.Effect = null;
				icon.Opacity = 1.0;
			}
		};
		host.MouseLeave += delegate
		{
			if (!(_railQuickActiveKey == key))
			{
				host.Background = RailIdleBg;
				host.BorderBrush = RailIdleBorder;
				host.Effect = null;
				icon.Opacity = 0.86;
			}
		};
		host.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e)
		{
			e.Handled = true;
			try
			{
				KclHub.Open(key);
			}
			catch (Exception ex2)
			{
				Log("rail quick open: " + ex2.Message);
			}
		};
		_railQuickHosts[key] = host;
		quick.Children.Add(host);
	}

	internal static void SetRailQuickActive(string key)
	{
		_railQuickActiveKey = key;
		foreach (KeyValuePair<string, Border> railQuickHost in _railQuickHosts)
		{
			bool flag = railQuickHost.Key == key;
			Border value = railQuickHost.Value;
			System.Windows.Shapes.Path path = value.Child as System.Windows.Shapes.Path;
			value.Background = (flag ? RailActiveBg : RailIdleBg);
			value.BorderBrush = (flag ? RailActiveBorder : RailIdleBorder);
			value.Effect = (flag ? CreateRailGlow() : null);
			if (path != null)
			{
				path.Opacity = (flag ? 1.0 : 0.86);
			}
		}
	}

	private static void UpdateRailWindowBounds(Window owner)
	{
		if (_railWin == null || owner == null)
		{
			return;
		}
		try
		{
			double num = ((owner.ActualHeight > 0.0) ? owner.ActualHeight : owner.Height);
			if (num > 1.0)
			{
				_railWin.Height = num;
			}
			_railWin.Left = owner.Left - 16.0 - 58.0;
			_railWin.Top = owner.Top;
		}
		catch (Exception ex)
		{
			Log("UpdateRailWindowBounds: " + ex.Message);
		}
	}

	private static void SyncRailWindowVisibility(Window owner)
	{
		if (_railWin == null || owner == null)
		{
			return;
		}
		try
		{
			if (!owner.IsVisible || owner.WindowState == WindowState.Minimized)
			{
				if (_railWin.IsVisible)
				{
					_railWin.Hide();
				}
			}
			else if (_mainShown)
			{
				UpdateRailWindowBounds(owner);
				if (!_railWin.IsVisible)
				{
					ShowRailWindow();
				}
			}
		}
		catch (Exception ex)
		{
			Log("SyncRailWindowVisibility: " + ex.Message);
		}
	}

	private static void ShowRailWindow()
	{
		if (_railWin == null)
		{
			return;
		}
		try
		{
			Window window = _railWin.Owner ?? Application.Current.MainWindow;
			if (window != null)
			{
				try
				{
					if (_railWin.Owner == null)
					{
						_railWin.Owner = window;
					}
				}
				catch
				{
				}
				UpdateRailWindowBounds(window);
			}
			if (!_railWin.IsVisible)
			{
				_railWin.Show();
			}
			if (window != null)
			{
				UpdateRailWindowBounds(window);
			}
			Log("rail window shown at " + _railWin.Left + "," + _railWin.Top + " size " + _railWin.ActualWidth + "x" + _railWin.ActualHeight);
			DeferGlassRefresh(30);
			DeferGlassRefresh(140);
		}
		catch (Exception ex)
		{
			Log("ShowRailWindow: " + ex.Message);
		}
	}

	private static void HookBackground(Panel element, Func<Brush> factory)
	{
		DependencyPropertyDescriptor.FromProperty(Panel.BackgroundProperty, typeof(Panel)).AddValueChanged(element, delegate
		{
			if (_bgGuard)
			{
				return;
			}
			_bgGuard = true;
			try
			{
				element.Background = factory();
			}
			catch (Exception ex)
			{
				Log("hook bg: " + ex.Message);
			}
			finally
			{
				_bgGuard = false;
			}
		});
	}

	private static void AddBlobLayer(Grid panForm)
	{
		Grid grid = new Grid
		{
			IsHitTestVisible = false
		};
		if (panForm.RowDefinitions.Count > 1)
		{
			Grid.SetRowSpan(grid, panForm.RowDefinitions.Count);
		}
		if (panForm.ColumnDefinitions.Count > 1)
		{
			Grid.SetColumnSpan(grid, panForm.ColumnDefinitions.Count);
		}
		Color color = GlassStyles.Light(GlassStyles.WallTop, 0.4);
		Ellipse ellipse = MakeBlob(640.0, HorizontalAlignment.Right, VerticalAlignment.Top, new Thickness(0.0, -260.0, -200.0, 0.0), Color.FromArgb(80, color.R, color.G, color.B));
		AddDrift(ellipse, 22.0, 26.0, 19.0);
		grid.Children.Add(ellipse);
		Color color2 = GlassStyles.Light(GlassStyles.WallBottom, 0.32);
		Ellipse ellipse2 = MakeBlob(520.0, HorizontalAlignment.Left, VerticalAlignment.Bottom, new Thickness(-170.0, 0.0, 0.0, -190.0), Color.FromArgb(70, color2.R, color2.G, color2.B));
		AddDrift(ellipse2, 18.0, 16.0, 23.0);
		grid.Children.Add(ellipse2);
		Color color3 = GlassStyles.Light(GlassStyles.WallMid, 0.45);
		Ellipse ellipse3 = MakeBlob(420.0, HorizontalAlignment.Right, VerticalAlignment.Bottom, new Thickness(0.0, 0.0, 90.0, -120.0), Color.FromArgb(64, color3.R, color3.G, color3.B));
		AddDrift(ellipse3, 16.0, 14.0, 17.0);
		grid.Children.Add(ellipse3);
		_blobLayer = grid;
		Panel.SetZIndex(grid, 0);
		int index = 0;
		if (_imgBack != null)
		{
			int num = panForm.Children.IndexOf(_imgBack);
			if (num >= 0)
			{
				index = num + 1;
			}
		}
		panForm.Children.Insert(index, grid);
	}

	private static void AddDrift(UIElement el, double dx, double dy, double seconds)
	{
	}

	private static void AddTitleSheen(Grid panTitle)
	{
		Canvas canvas = new Canvas
		{
			IsHitTestVisible = false,
			ClipToBounds = true
		};
		Panel.SetZIndex(canvas, 6);
		Rectangle rectangle = new Rectangle
		{
			Width = 170.0,
			Height = 64.0,
			Fill = GlassStyles.SheenBrush(),
			IsHitTestVisible = false,
			RenderTransform = new SkewTransform(-22.0, 0.0)
		};
		Canvas.SetTop(rectangle, -8.0);
		Canvas.SetLeft(rectangle, 0.0);
		canvas.Children.Add(rectangle);
		panTitle.Children.Add(canvas);
		DoubleAnimationUsingKeyFrames doubleAnimationUsingKeyFrames = new DoubleAnimationUsingKeyFrames
		{
			Duration = TimeSpan.FromSeconds(9.0),
			RepeatBehavior = RepeatBehavior.Forever
		};
		doubleAnimationUsingKeyFrames.KeyFrames.Add(new DiscreteDoubleKeyFrame(-300.0, KeyTime.FromTimeSpan(TimeSpan.Zero)));
		doubleAnimationUsingKeyFrames.KeyFrames.Add(new EasingDoubleKeyFrame(1600.0, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(1.6)), new CubicEase
		{
			EasingMode = EasingMode.EaseInOut
		}));
		doubleAnimationUsingKeyFrames.KeyFrames.Add(new DiscreteDoubleKeyFrame(1600.0, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(8.9))));
		TranslateTransform translateTransform = new TranslateTransform();
		TransformGroup transformGroup = new TransformGroup();
		transformGroup.Children.Add(rectangle.RenderTransform);
		transformGroup.Children.Add(translateTransform);
		rectangle.RenderTransform = transformGroup;
		translateTransform.BeginAnimation(TranslateTransform.XProperty, doubleAnimationUsingKeyFrames);
	}

	private static Ellipse MakeBlob(double size, HorizontalAlignment h, VerticalAlignment v, Thickness margin, Color c)
	{
		return new Ellipse
		{
			Width = size,
			Height = size,
			HorizontalAlignment = h,
			VerticalAlignment = v,
			Margin = margin,
			Fill = GlassStyles.BlobBrush(c),
			IsHitTestVisible = false
		};
	}

	private static void AddTitleLines(Grid panTitle)
	{
		Border element = new Border
		{
			Height = 1.0,
			VerticalAlignment = VerticalAlignment.Top,
			Background = new SolidColorBrush(Color.FromArgb(166, byte.MaxValue, byte.MaxValue, byte.MaxValue)),
			IsHitTestVisible = false
		};
		Panel.SetZIndex(element, 5);
		panTitle.Children.Add(element);
		Border element2 = new Border
		{
			Height = 1.0,
			VerticalAlignment = VerticalAlignment.Bottom,
			Background = new SolidColorBrush(Color.FromArgb(77, byte.MaxValue, byte.MaxValue, byte.MaxValue)),
			IsHitTestVisible = false
		};
		Panel.SetZIndex(element2, 5);
		panTitle.Children.Add(element2);
	}

	private static void AddSidebarLine(Grid panLeft)
	{
		if (panLeft != null)
		{
			Border element = new Border
			{
				Width = 1.0,
				HorizontalAlignment = HorizontalAlignment.Right,
				VerticalAlignment = VerticalAlignment.Stretch,
				Background = new LinearGradientBrush(Color.FromArgb(140, byte.MaxValue, byte.MaxValue, byte.MaxValue), Color.FromArgb(26, byte.MaxValue, byte.MaxValue, byte.MaxValue), 90.0),
				IsHitTestVisible = false
			};
			Grid.SetColumn(element, 0);
			Panel.SetZIndex(element, 20);
			panLeft.Children.Add(element);
		}
	}

	private static void AddSidebarGlass(Grid panLeft, FrameworkElement rectLeft)
	{
		if (panLeft != null)
		{
			Grid grid = new Grid
			{
				IsHitTestVisible = false,
				ClipToBounds = true
			};
			Grid.SetColumn(grid, 0);
			Panel.SetZIndex(grid, 12);
			if (rectLeft != null)
			{
				grid.SetBinding(FrameworkElement.WidthProperty, new Binding("Width")
				{
					Source = rectLeft,
					Mode = BindingMode.OneWay
				});
			}
			Ellipse ellipse = new Ellipse
			{
				Width = 280.0,
				Height = 280.0,
				HorizontalAlignment = HorizontalAlignment.Left,
				VerticalAlignment = VerticalAlignment.Top,
				Margin = new Thickness(-110.0, 70.0, 0.0, 0.0),
				Fill = GlassStyles.BlobBrush(Color.FromArgb(120, 134, 196, byte.MaxValue)),
				IsHitTestVisible = false
			};
			AddDrift(ellipse, 34.0, 46.0, 15.0);
			grid.Children.Add(ellipse);
			Ellipse ellipse2 = new Ellipse
			{
				Width = 260.0,
				Height = 260.0,
				HorizontalAlignment = HorizontalAlignment.Left,
				VerticalAlignment = VerticalAlignment.Bottom,
				Margin = new Thickness(-70.0, 0.0, 0.0, 40.0),
				Fill = GlassStyles.BlobBrush(Color.FromArgb(102, 178, 154, 250)),
				IsHitTestVisible = false
			};
			AddDrift(ellipse2, 26.0, -36.0, 19.0);
			grid.Children.Add(ellipse2);
			grid.Children.Add(new Rectangle
			{
				Fill = GlassStyles.SidebarGlossBrush(),
				IsHitTestVisible = false
			});
			panLeft.Children.Add(grid);
			Log("sidebar glass added");
		}
	}

	private static void AddRim(Grid panForm)
	{
		Border element = new Border
		{
			BorderThickness = new Thickness(1.0),
			CornerRadius = new CornerRadius(8.0),
			BorderBrush = GlassStyles.RimBrush(),
			IsHitTestVisible = false
		};
		if (panForm.RowDefinitions.Count > 1)
		{
			Grid.SetRowSpan(element, panForm.RowDefinitions.Count);
		}
		if (panForm.ColumnDefinitions.Count > 1)
		{
			Grid.SetColumnSpan(element, panForm.ColumnDefinitions.Count);
		}
		Panel.SetZIndex(element, 50);
		panForm.Children.Add(element);
	}

	private static void AddSpotlight(Window w, Grid panForm)
	{
		Canvas canvas = new Canvas
		{
			IsHitTestVisible = false,
			ClipToBounds = true
		};
		if (panForm.RowDefinitions.Count > 1)
		{
			Grid.SetRowSpan(canvas, panForm.RowDefinitions.Count);
		}
		if (panForm.ColumnDefinitions.Count > 1)
		{
			Grid.SetColumnSpan(canvas, panForm.ColumnDefinitions.Count);
		}
		Panel.SetZIndex(canvas, 60);
		Ellipse spot = new Ellipse
		{
			Width = 520.0,
			Height = 520.0,
			Fill = GlassStyles.SpotBrush(),
			IsHitTestVisible = false,
			Opacity = 0.0
		};
		canvas.Children.Add(spot);
		panForm.Children.Add(canvas);
		Point target = new Point(panForm.ActualWidth * 0.6, panForm.ActualHeight * 0.3);
		Point cur = target;
		bool over = false;
		bool running = false;
		bool primed = false;
		double opacity = 0.0;
		DispatcherTimer timer = new DispatcherTimer(DispatcherPriority.Render)
		{
			Interval = TimeSpan.FromMilliseconds(15.0)
		};
		timer.Tick += delegate
		{
			try
			{
				cur.X += (target.X - cur.X) * 0.18;
				cur.Y += (target.Y - cur.Y) * 0.18;
				Canvas.SetLeft(spot, cur.X - 260.0);
				Canvas.SetTop(spot, cur.Y - 260.0);
				double num = (over ? 0.85 : 0.0);
				opacity += (num - opacity) * 0.12;
				spot.Opacity = opacity;
				if (Math.Abs(target.X - cur.X) < 0.25 && Math.Abs(target.Y - cur.Y) < 0.25 && Math.Abs(num - opacity) < 0.004)
				{
					cur = target;
					opacity = num;
					Canvas.SetLeft(spot, cur.X - 260.0);
					Canvas.SetTop(spot, cur.Y - 260.0);
					spot.Opacity = opacity;
					timer.Stop();
					running = false;
				}
			}
			catch
			{
				timer.Stop();
				running = false;
			}
		};
		Action kick = delegate
		{
			if (!running)
			{
				running = true;
				timer.Start();
			}
		};
		w.PreviewMouseMove += delegate(object s, MouseEventArgs e)
		{
			try
			{
				target = e.GetPosition(panForm);
				if (!primed)
				{
					cur = target;
					primed = true;
				}
				over = true;
				kick();
			}
			catch
			{
			}
		};
		w.MouseLeave += delegate
		{
			over = false;
			kick();
		};
	}

	private static void LoadDefaultWallpaper()
	{
		if (_defaultWallpaper != null)
		{
			return;
		}
		try
		{
			using (Stream stream = typeof(Boot).Assembly.GetManifestResourceStream("KclGlass.wallpaper.png"))
			{
				if (stream == null)
				{
					Log("wallpaper resource missing");
					return;
				}
				BitmapImage bitmapImage = new BitmapImage();
				bitmapImage.BeginInit();
				bitmapImage.CacheOption = BitmapCacheOption.OnLoad;
				bitmapImage.StreamSource = stream;
				bitmapImage.EndInit();
				bitmapImage.Freeze();
				_defaultWallpaper = bitmapImage;
				Log("wallpaper loaded " + bitmapImage.PixelWidth + "x" + bitmapImage.PixelHeight);
			}
			try
			{
				string text = System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "PCL", "Pictures");
				Directory.CreateDirectory(text);
				string text2 = System.IO.Path.Combine(text, "KCL_sunset_wallpaper.png");
				if (File.Exists(text2))
				{
					return;
				}
				using (Stream stream2 = typeof(Boot).Assembly.GetManifestResourceStream("KclGlass.wallpaper.png"))
				{
					using FileStream destination = new FileStream(text2, FileMode.Create, FileAccess.Write);
					stream2.CopyTo(destination);
				}
				Log("wallpaper written: " + text2);
			}
			catch (Exception ex)
			{
				Log("wallpaper copy: " + ex.Message);
			}
		}
		catch (Exception ex2)
		{
			Log("LoadDefaultWallpaper: " + ex2);
		}
	}

	private static void ApplyDefaultWallpaper()
	{
		if (_defaultWallpaper == null || _imgBack == null)
		{
			return;
		}
		try
		{
			if (_defaultWallpaperBrush == null)
			{
				_defaultWallpaperBrush = new ImageBrush(_defaultWallpaper)
				{
					Stretch = Stretch.UniformToFill,
					TileMode = TileMode.None,
					Viewport = new Rect(0.0, 0.0, 1.0, 1.0),
					ViewportUnits = BrushMappingMode.RelativeToBoundingBox,
					AlignmentX = AlignmentX.Center,
					AlignmentY = AlignmentY.Center
				};
			}
			_wallpaperGuard = true;
			try
			{
				if (_imgBack.Background != _defaultWallpaperBrush)
				{
					_imgBack.Background = _defaultWallpaperBrush;
				}
				if (_imgBack.Opacity < 0.999)
				{
					_imgBack.Opacity = 1.0;
				}
				if (_imgBack.Effect != null)
				{
					_imgBack.Effect = null;
				}
				if (_imgBack.Margin != new Thickness(0.0))
				{
					_imgBack.Margin = new Thickness(0.0);
				}
			}
			finally
			{
				_wallpaperGuard = false;
			}
			AttachWallpaperMotionToBackground();
		}
		catch (Exception ex)
		{
			Log("ApplyDefaultWallpaper: " + ex.Message);
		}
	}

	internal static void ApplyCustomWallpaperImage(BitmapSource bmp, bool reuseBrush)
	{
		if (_imgBack == null || bmp == null)
		{
			return;
		}
		try
		{
			_customWallpaperActive = true;
			_customWallpaperSource = bmp;
			if (_customWallpaperBrush == null || !reuseBrush)
			{
				_customWallpaperBrush = new ImageBrush(bmp)
				{
					Stretch = Stretch.UniformToFill,
					TileMode = TileMode.None,
					Viewport = new Rect(0.0, 0.0, 1.0, 1.0),
					ViewportUnits = BrushMappingMode.RelativeToBoundingBox,
					AlignmentX = AlignmentX.Center,
					AlignmentY = AlignmentY.Center
				};
			}
			else
			{
				try
				{
					_customWallpaperBrush.ImageSource = bmp;
				}
				catch
				{
				}
			}
			ApplyCustomWallpaperAppearance();
		}
		catch (Exception ex)
		{
			Log("ApplyCustomWallpaperImage: " + ex.Message);
		}
	}

	internal static void RefreshPaletteNow()
	{
		try
		{
			if (_bgBmp != null)
			{
				_paletteBmp = _bgBmp;
				_paletteCalcAt = DateTime.UtcNow;
				ComputePalette(_bgBmp);
			}
		}
		catch (Exception ex)
		{
			Log("RefreshPaletteNow: " + ex.Message);
		}
	}

	internal static void ApplyCustomWallpaperAppearance()
	{
		if (_imgBack == null || !_customWallpaperActive || _customWallpaperBrush == null)
		{
			return;
		}
		try
		{
			int num = KclStore.GetInt("WallpaperFit");
			_customWallpaperBrush.Stretch = num switch
			{
				2 => Stretch.Fill, 
				1 => Stretch.Uniform, 
				_ => Stretch.UniformToFill, 
			};
			_customWallpaperBrush.Opacity = Math.Max(0.1, Math.Min(1.0, KclStore.GetDouble("WallpaperOpacity", 100.0) / 100.0));
			double num2 = KclStore.GetDouble("WallpaperBlur");
			_wallpaperGuard = true;
			try
			{
				_imgBack.Effect = ((num2 > 0.1) ? new BlurEffect
				{
					Radius = num2,
					RenderingBias = RenderingBias.Performance
				} : null);
				if (_imgBack.Background != _customWallpaperBrush)
				{
					_imgBack.Background = _customWallpaperBrush;
				}
				if (_imgBack.Opacity < 0.999)
				{
					_imgBack.Opacity = 1.0;
				}
				if (_imgBack.Margin != new Thickness(0.0))
				{
					_imgBack.Margin = new Thickness(0.0);
				}
			}
			finally
			{
				_wallpaperGuard = false;
			}
			RefreshBackdropInfo();
			RefreshPaletteNow();
			ScheduleGlassRefresh();
		}
		catch (Exception ex)
		{
			Log("ApplyCustomWallpaperAppearance: " + ex.Message);
		}
	}

	internal static void UpdateCustomWallpaperFrame(BitmapSource frame)
	{
		if (_imgBack == null || frame == null)
		{
			return;
		}
		try
		{
			_customWallpaperActive = true;
			_customWallpaperSource = frame;
			if (_customWallpaperBrush == null)
			{
				_customWallpaperBrush = new ImageBrush(frame)
				{
					Stretch = Stretch.UniformToFill,
					TileMode = TileMode.None,
					Viewport = new Rect(0.0, 0.0, 1.0, 1.0),
					ViewportUnits = BrushMappingMode.RelativeToBoundingBox,
					AlignmentX = AlignmentX.Center,
					AlignmentY = AlignmentY.Center
				};
				ApplyCustomWallpaperAppearance();
				return;
			}
			_wallpaperGuard = true;
			try
			{
				_customWallpaperBrush.ImageSource = frame;
				if (_imgBack.Background != _customWallpaperBrush)
				{
					_imgBack.Background = _customWallpaperBrush;
				}
			}
			finally
			{
				_wallpaperGuard = false;
			}
			RefreshBackdropInfo();
			ScheduleGlassRefresh();
		}
		catch (Exception ex)
		{
			Log("UpdateCustomWallpaperFrame: " + ex.Message);
		}
	}

	internal static void ResetCustomWallpaper()
	{
		_customWallpaperActive = false;
		_customWallpaperSource = null;
		_customWallpaperBrush = null;
		try
		{
			_wallpaperGuard = true;
			try
			{
				if (_imgBack != null)
				{
					if (_defaultWallpaperBrush != null)
					{
						_imgBack.Background = _defaultWallpaperBrush;
					}
					_imgBack.Effect = null;
					_imgBack.Opacity = 1.0;
				}
			}
			finally
			{
				_wallpaperGuard = false;
			}
			ApplyDefaultWallpaper();
			RefreshBackdropInfo();
			ScheduleGlassRefresh();
		}
		catch (Exception ex)
		{
			Log("ResetCustomWallpaper: " + ex.Message);
		}
	}

	private static void HookWallpaper()
	{
		if (_imgBack == null)
		{
			return;
		}
		try
		{
			_imgBack.SizeChanged += delegate
			{
				AttachWallpaperMotionToBackground();
			};
			DependencyPropertyDescriptor.FromProperty(Panel.BackgroundProperty, typeof(Panel)).AddValueChanged(_imgBack, delegate
			{
				if (_wallpaperGuard || (_customWallpaperActive && _customWallpaperBrush != null && _imgBack.Background == _customWallpaperBrush) || (_defaultWallpaperBrush != null && _imgBack.Background == _defaultWallpaperBrush))
				{
					return;
				}
				Log("wallpaper changed by PCL -> restore");
				try
				{
					if (_customWallpaperActive)
					{
						ApplyCustomWallpaperAppearance();
					}
					else
					{
						ApplyDefaultWallpaper();
					}
					RefreshBackdropInfo();
					ScheduleGlassRefresh();
				}
				catch (Exception ex2)
				{
					Log("HookWallpaper restore: " + ex2.Message);
				}
			});
		}
		catch (Exception ex)
		{
			Log("HookWallpaper: " + ex.Message);
		}
	}

	private static int GetLogoTypeSetting()
	{
		try
		{
			if (_settingsGetMi != null)
			{
				return Convert.ToInt32(_settingsGetMi.MakeGenericMethod(typeof(int)).Invoke(null, new object[2] { "UiLogoType", null }));
			}
		}
		catch
		{
		}
		return 1;
	}

	private static void ApplyBranding(Window w, Type t, Func<string, object> get)
	{
		try
		{
			Type type = t.Assembly.GetType("PCL.Settings");
			if (type != null)
			{
				MethodInfo methodInfo = type.GetMethods(BindingFlags.Static | BindingFlags.Public).FirstOrDefault((MethodInfo m) => m.Name == "Set" && m.GetParameters().Length == 3 && m.GetParameters()[0].ParameterType == typeof(string));
				_settingsGetMi = type.GetMethods(BindingFlags.Static | BindingFlags.Public).FirstOrDefault((MethodInfo m) => m.Name == "Get" && m.GetParameters().Length == 2 && m.GetParameters()[0].ParameterType == typeof(string) && m.IsGenericMethodDefinition);
				if (methodInfo != null)
				{
					try
					{
						methodInfo.Invoke(null, new object[3] { "UiLogoType", 1, null });
					}
					catch (Exception ex)
					{
						Log("set UiLogoType: " + ex.Message);
					}
					try
					{
						methodInfo.Invoke(null, new object[3] { "UiLogoText", "", null });
					}
					catch (Exception ex2)
					{
						Log("set UiLogoText: " + ex2.Message);
					}
					try
					{
						methodInfo.Invoke(null, new object[3] { "UiLogoLeft", false, null });
					}
					catch (Exception ex3)
					{
						Log("set UiLogoLeft: " + ex3.Message);
					}
				}
			}
		}
		catch (Exception ex4)
		{
			Log("settings: " + ex4.Message);
		}
		try
		{
			MethodInfo method = t.GetMethod("UpdateBackgroundAndTitleBar", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
			if (method != null)
			{
				method.Invoke(w, null);
			}
		}
		catch (Exception ex5)
		{
			Log("UpdateBackgroundAndTitleBar: " + ex5.Message);
		}
		_titleShape = get("ShapeTitleLogo") as UIElement;
		_titleImg = get("ImageTitleLogo") as UIElement;
		_titleLab = get("LabTitleLogo") as TextBlock;
		ApplyKclDefaultTitle();
		try
		{
			if (_titleShape != null)
			{
				DependencyPropertyDescriptor.FromProperty(UIElement.VisibilityProperty, typeof(UIElement)).AddValueChanged(_titleShape, delegate
				{
					if (_titleShape.Visibility == Visibility.Visible)
					{
						ScheduleTitleApply();
					}
				});
			}
			if (_titleLab == null)
			{
				return;
			}
			DependencyPropertyDescriptor.FromProperty(TextBlock.TextProperty, typeof(TextBlock)).AddValueChanged(_titleLab, delegate
			{
				if (_titleLab.Text != "KCL PRO")
				{
					ScheduleTitleApply();
				}
			});
			DependencyPropertyDescriptor.FromProperty(UIElement.VisibilityProperty, typeof(UIElement)).AddValueChanged(_titleLab, delegate
			{
				if (_titleLab.Visibility != Visibility.Visible)
				{
					ScheduleTitleApply();
				}
			});
		}
		catch (Exception ex6)
		{
			Log("title hooks: " + ex6.Message);
		}
	}

	private static void ScheduleTitleApply()
	{
		if (_titleApplyPending)
		{
			return;
		}
		_titleApplyPending = true;
		try
		{
			Application.Current.Dispatcher.BeginInvoke((Action)delegate
			{
				_titleApplyPending = false;
				ApplyKclDefaultTitle();
			}, DispatcherPriority.Loaded);
		}
		catch
		{
			_titleApplyPending = false;
		}
	}

	private static void EnsureTitleBrand(Grid panTitle)
	{
		if (panTitle == null || _titleBrand != null)
		{
			return;
		}
		try
		{
			foreach (UIElement child in panTitle.Children)
			{
				if (child is FrameworkElement frameworkElement && frameworkElement.Tag as string == "KCL_TITLE_BRAND")
				{
					_titleBrand = frameworkElement as Grid;
					return;
				}
			}
			Grid grid = new Grid
			{
				HorizontalAlignment = HorizontalAlignment.Left,
				VerticalAlignment = VerticalAlignment.Center,
				Margin = new Thickness(17.0, 0.0, 0.0, 0.0),
				IsHitTestVisible = false,
				Tag = "KCL_TITLE_BRAND"
			};
			TextOptions.SetTextFormattingMode(grid, TextFormattingMode.Display);
			StackPanel stackPanel = new StackPanel
			{
				Orientation = Orientation.Horizontal,
				VerticalAlignment = VerticalAlignment.Center
			};
			FrameworkElement frameworkElement2 = CreateKclBadge(22.0);
			frameworkElement2.Margin = new Thickness(0.0, 0.0, 9.0, 0.0);
			frameworkElement2.VerticalAlignment = VerticalAlignment.Center;
			stackPanel.Children.Add(frameworkElement2);
			stackPanel.Children.Add(new TextBlock
			{
				Text = "KCL",
				FontFamily = new FontFamily("Segoe UI, Microsoft YaHei UI"),
				FontSize = 16.0,
				FontWeight = FontWeights.Bold,
				Foreground = Brushes.White,
				VerticalAlignment = VerticalAlignment.Center
			});
			stackPanel.Children.Add(new Border
			{
				CornerRadius = new CornerRadius(5.0),
				BorderThickness = new Thickness(1.0),
				BorderBrush = new SolidColorBrush(Color.FromArgb(153, 95, 168, byte.MaxValue)),
				Background = new SolidColorBrush(Color.FromArgb(51, 47, 127, 246)),
				Padding = new Thickness(5.0, 1.0, 5.0, 2.0),
				Margin = new Thickness(6.0, 1.0, 0.0, 0.0),
				VerticalAlignment = VerticalAlignment.Center,
				Child = new TextBlock
				{
					Text = "PRO",
					FontFamily = new FontFamily("Segoe UI"),
					FontSize = 8.5,
					FontWeight = FontWeights.Bold,
					Foreground = new SolidColorBrush(Color.FromRgb(201, 226, byte.MaxValue)),
					VerticalAlignment = VerticalAlignment.Center
				}
			});
			stackPanel.Children.Add(new Border
			{
				Width = 1.0,
				Height = 13.0,
				Background = new SolidColorBrush(Color.FromArgb(48, byte.MaxValue, byte.MaxValue, byte.MaxValue)),
				Margin = new Thickness(11.0, 0.0, 10.0, 0.0),
				VerticalAlignment = VerticalAlignment.Center
			});
			stackPanel.Children.Add(new TextBlock
			{
				Text = "LAUNCHER",
				FontFamily = new FontFamily("Segoe UI"),
				FontSize = 8.5,
				FontWeight = FontWeights.SemiBold,
				Foreground = new SolidColorBrush(Color.FromArgb(115, byte.MaxValue, byte.MaxValue, byte.MaxValue)),
				VerticalAlignment = VerticalAlignment.Center,
				Margin = new Thickness(0.0, 1.0, 0.0, 0.0)
			});
			grid.Children.Add(stackPanel);
			Panel.SetZIndex(grid, 4);
			panTitle.Children.Add(grid);
			_titleBrand = grid;
			Log("title brand installed");
		}
		catch (Exception ex)
		{
			Log("EnsureTitleBrand: " + ex.Message);
		}
	}

	private static void ApplyKclDefaultTitle()
	{
		if (_titleGuard || GetLogoTypeSetting() != 1)
		{
			return;
		}
		_titleGuard = true;
		try
		{
			if (_titleShape != null && _titleShape.Visibility != Visibility.Collapsed)
			{
				_titleShape.Visibility = Visibility.Collapsed;
			}
			if (_titleImg != null && _titleImg.Visibility != Visibility.Collapsed)
			{
				_titleImg.Visibility = Visibility.Collapsed;
			}
			if (_titleLab == null)
			{
				return;
			}
			if (_titleLab.Text != "KCL PRO")
			{
				_titleLab.Text = "KCL PRO";
			}
			if (_titleLab.Visibility != Visibility.Visible)
			{
				_titleLab.Visibility = Visibility.Visible;
			}
			_titleLab.HorizontalAlignment = HorizontalAlignment.Left;
			_titleLab.VerticalAlignment = VerticalAlignment.Center;
			_titleLab.Margin = new Thickness(20.0, 0.0, 0.0, 0.0);
			_titleLab.FontSize = 20.0;
			_titleLab.FontWeight = FontWeights.Bold;
			_titleLab.Foreground = Brushes.White;
			try
			{
				_titleLab.Effect = new DropShadowEffect
				{
					Color = Color.FromRgb(220, 238, byte.MaxValue),
					BlurRadius = 12.0,
					ShadowDepth = 0.0,
					Opacity = 0.55,
					RenderingBias = RenderingBias.Performance
				};
			}
			catch
			{
			}
		}
		finally
		{
			_titleGuard = false;
		}
		Log("Branding done: KCL PRO (default title)");
	}
}

