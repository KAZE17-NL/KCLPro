using System;
using System.ComponentModel;
using System.Globalization;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace KclGlass;

internal static class LaunchPopup
{
	private static bool _hooked;

	private static Grid _overlay;

	private static FrameworkElement _page;

	private static Grid _panLaunching;

	private static TranslateTransform _cardShift;

	private static ScaleTransform _progressScale;

	private static double _shownProgress;

	private static DispatcherTimer _timer;

	private static TextBlock _txtTitle;

	private static TextBlock _txtName;

	private static TextBlock _valStage;

	private static TextBlock _valMethod;

	private static TextBlock _txtPct;

	private static TextBlock _txtSpeed;

	private static TextBlock _txtHint;

	private static DependencyPropertyDescriptor _visDpd;

	private static DependencyPropertyDescriptor _opDpd;

	private static int _hideToken;

	internal static bool IsShowing
	{
		get
		{
			try
			{
				return _overlay != null && _overlay.Visibility == Visibility.Visible;
			}
			catch
			{
				return false;
			}
		}
	}

	internal static string StatusTitle
	{
		get
		{
			try
			{
				return (_txtTitle != null) ? (_txtTitle.Text ?? "") : "";
			}
			catch
			{
				return "";
			}
		}
	}

	internal static string StatusName
	{
		get
		{
			try
			{
				return (_txtName != null) ? (_txtName.Text ?? "") : "";
			}
			catch
			{
				return "";
			}
		}
	}

	internal static string StatusStage
	{
		get
		{
			try
			{
				return (_valStage != null) ? (_valStage.Text ?? "") : "";
			}
			catch
			{
				return "";
			}
		}
	}

	internal static string StatusSpeed
	{
		get
		{
			try
			{
				return (_txtSpeed != null && _txtSpeed.Visibility == Visibility.Visible) ? (_txtSpeed.Text ?? "") : "";
			}
			catch
			{
				return "";
			}
		}
	}

	internal static string StatusPctText
	{
		get
		{
			try
			{
				return (_txtPct != null) ? (_txtPct.Text ?? "0.00 %") : "0.00 %";
			}
			catch
			{
				return "0.00 %";
			}
		}
	}

	internal static double StatusProgress
	{
		get
		{
			try
			{
				return Math.Max(0.0, Math.Min(100.0, _shownProgress * 100.0));
			}
			catch
			{
				return 0.0;
			}
		}
	}

	internal static void CancelFromMini()
	{
		InvokeCancel();
	}

	public static void Hook(FrameworkElement page)
	{
		try
		{
			if (_hooked || page == null)
			{
				return;
			}
			if (!(GetProp(page, "PanLaunching") is Grid grid))
			{
				Boot.Log("launch: PanLaunching not found");
				return;
			}
			if (Boot.MainPanForm == null)
			{
				Boot.Log("launch: MainPanForm null");
				return;
			}
			_hooked = true;
			_page = page;
			_panLaunching = grid;
			grid.OpacityMask = Brushes.Transparent;
			BuildOverlay(page, grid);
			Boot.Log("launch: popup glass window installed");
			_visDpd = DependencyPropertyDescriptor.FromProperty(UIElement.VisibilityProperty, typeof(UIElement));
			_visDpd.AddValueChanged(grid, delegate
			{
				UpdateVisible();
			});
			_opDpd = DependencyPropertyDescriptor.FromProperty(UIElement.OpacityProperty, typeof(UIElement));
			_opDpd.AddValueChanged(grid, delegate
			{
				UpdateVisible();
			});
		}
		catch (Exception ex)
		{
			Boot.Log("launch hook: " + ex);
		}
	}

	private static object GetProp(object obj, string name)
	{
		if (obj == null)
		{
			return null;
		}
		PropertyInfo property = obj.GetType().GetProperty(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
		if (!(property == null))
		{
			return property.GetValue(obj, null);
		}
		return null;
	}

	private static T GetProp<T>(object obj, string name) where T : class
	{
		return GetProp(obj, name) as T;
	}

	private static FontFamily Font()
	{
		return new FontFamily("Microsoft YaHei UI, Segoe UI, Arial");
	}

	private static TextBlock Text(string s, double size, Color color, FontWeight weight, bool center = true)
	{
		return new TextBlock
		{
			Text = s,
			FontSize = size,
			Foreground = new SolidColorBrush(color),
			FontFamily = Font(),
			FontWeight = weight,
			HorizontalAlignment = (center ? HorizontalAlignment.Center : HorizontalAlignment.Left),
			TextAlignment = (center ? TextAlignment.Center : TextAlignment.Left),
			TextTrimming = TextTrimming.CharacterEllipsis
		};
	}

	private static void BuildOverlay(FrameworkElement page, Grid pan)
	{
		_overlay = new Grid
		{
			Visibility = Visibility.Collapsed,
			Opacity = 0.0,
			Background = new SolidColorBrush(Color.FromArgb(102, 8, 11, 22)),
			IsHitTestVisible = true
		};
		Grid mainPanForm = Boot.MainPanForm;
		if (mainPanForm.RowDefinitions.Count > 1)
		{
			Grid.SetRowSpan(_overlay, mainPanForm.RowDefinitions.Count);
		}
		if (mainPanForm.ColumnDefinitions.Count > 1)
		{
			Grid.SetColumnSpan(_overlay, mainPanForm.ColumnDefinitions.Count);
		}
		Panel.SetZIndex(_overlay, 48);
		mainPanForm.Children.Add(_overlay);
		_cardShift = new TranslateTransform(0.0, 0.0);
		Border border = new Border
		{
			Width = 464.0,
			Height = 480.0,
			HorizontalAlignment = HorizontalAlignment.Center,
			VerticalAlignment = VerticalAlignment.Center,
			Background = Brushes.Transparent,
			CornerRadius = new CornerRadius(30.0),
			RenderTransform = _cardShift,
			Effect = new DropShadowEffect
			{
				BlurRadius = 48.0,
				ShadowDepth = 0.0,
				Opacity = 0.5,
				Color = Color.FromRgb(10, 20, 42),
				RenderingBias = RenderingBias.Performance
			}
		};
		Grid grid = new Grid();
		Rectangle rectangle = new Rectangle
		{
			Fill = Brushes.Transparent,
			IsHitTestVisible = false
		};
		grid.Children.Add(rectangle);
		Border element = new Border
		{
			CornerRadius = new CornerRadius(30.0),
			IsHitTestVisible = false,
			Background = new LinearGradientBrush
			{
				StartPoint = new Point(0.5, 0.0),
				EndPoint = new Point(0.5, 1.0),
				GradientStops = 
				{
					new GradientStop(Color.FromArgb(94, 8, 16, 34), 0.0),
					new GradientStop(Color.FromArgb(117, 8, 16, 34), 0.55),
					new GradientStop(Color.FromArgb(140, 8, 16, 34), 1.0)
				}
			}
		};
		grid.Children.Add(element);
		border.Child = grid;
		_overlay.Children.Add(border);
		Grid grid2 = new Grid
		{
			Margin = new Thickness(36.0, 32.0, 36.0, 28.0)
		};
		grid2.RowDefinitions.Add(new RowDefinition
		{
			Height = GridLength.Auto
		});
		grid2.RowDefinitions.Add(new RowDefinition
		{
			Height = GridLength.Auto
		});
		grid2.RowDefinitions.Add(new RowDefinition
		{
			Height = GridLength.Auto
		});
		grid2.RowDefinitions.Add(new RowDefinition
		{
			Height = GridLength.Auto
		});
		grid2.RowDefinitions.Add(new RowDefinition
		{
			Height = GridLength.Auto
		});
		grid2.RowDefinitions.Add(new RowDefinition
		{
			Height = GridLength.Auto
		});
		grid2.RowDefinitions.Add(new RowDefinition
		{
			Height = GridLength.Auto
		});
		grid2.RowDefinitions.Add(new RowDefinition
		{
			Height = new GridLength(1.0, GridUnitType.Star)
		});
		grid2.RowDefinitions.Add(new RowDefinition
		{
			Height = GridLength.Auto
		});
		grid.Children.Add(grid2);
		Grid grid3 = new Grid
		{
			Width = 84.0,
			Height = 84.0,
			HorizontalAlignment = HorizontalAlignment.Center
		};
		Ellipse ellipse = new Ellipse
		{
			Width = 58.0,
			Height = 58.0,
			HorizontalAlignment = HorizontalAlignment.Center,
			VerticalAlignment = VerticalAlignment.Center,
			Fill = new RadialGradientBrush(Color.FromArgb(136, byte.MaxValue, 232, 184), Color.FromArgb(0, byte.MaxValue, 232, 184)),
			RenderTransformOrigin = new Point(0.5, 0.5)
		};
		ScaleTransform scaleTransform = (ScaleTransform)(ellipse.RenderTransform = new ScaleTransform(1.0, 1.0));
		DoubleAnimation animation = new DoubleAnimation(0.88, 1.12, new Duration(TimeSpan.FromMilliseconds(1500.0)))
		{
			AutoReverse = true,
			RepeatBehavior = RepeatBehavior.Forever,
			EasingFunction = new SineEase
			{
				EasingMode = EasingMode.EaseInOut
			}
		};
		scaleTransform.BeginAnimation(ScaleTransform.ScaleXProperty, animation);
		scaleTransform.BeginAnimation(ScaleTransform.ScaleYProperty, animation);
		grid3.Children.Add(ellipse);
		Ellipse element2 = new Ellipse
		{
			Width = 78.0,
			Height = 78.0,
			Stroke = new SolidColorBrush(Color.FromArgb(51, byte.MaxValue, byte.MaxValue, byte.MaxValue)),
			StrokeThickness = 4.0
		};
		grid3.Children.Add(element2);
		Ellipse ellipse2 = new Ellipse
		{
			Width = 78.0,
			Height = 78.0,
			StrokeThickness = 4.0,
			StrokeStartLineCap = PenLineCap.Round,
			StrokeEndLineCap = PenLineCap.Round,
			Stroke = new LinearGradientBrush
			{
				StartPoint = new Point(0.5, 0.0),
				EndPoint = new Point(0.5, 1.0),
				GradientStops = 
				{
					new GradientStop(Color.FromArgb(0, byte.MaxValue, byte.MaxValue, byte.MaxValue), 0.0),
					new GradientStop(Color.FromArgb(170, byte.MaxValue, byte.MaxValue, byte.MaxValue), 0.55),
					new GradientStop(Color.FromArgb(byte.MaxValue, byte.MaxValue, 226, 168), 1.0)
				}
			},
			RenderTransformOrigin = new Point(0.5, 0.5)
		};
		RotateTransform rotateTransform = (RotateTransform)(ellipse2.RenderTransform = new RotateTransform(0.0));
		DoubleAnimation animation2 = new DoubleAnimation(0.0, 360.0, new Duration(TimeSpan.FromMilliseconds(1150.0)))
		{
			RepeatBehavior = RepeatBehavior.Forever
		};
		rotateTransform.BeginAnimation(RotateTransform.AngleProperty, animation2);
		grid3.Children.Add(ellipse2);
		Ellipse element3 = new Ellipse
		{
			Width = 10.0,
			Height = 10.0,
			HorizontalAlignment = HorizontalAlignment.Center,
			VerticalAlignment = VerticalAlignment.Center,
			Fill = new SolidColorBrush(Color.FromArgb(238, byte.MaxValue, 244, 222))
		};
		grid3.Children.Add(element3);
		Grid.SetRow(grid3, 0);
		grid2.Children.Add(grid3);
		StackPanel stackPanel = new StackPanel
		{
			Margin = new Thickness(0.0, 16.0, 0.0, 0.0)
		};
		_txtTitle = Text("正在启动游戏", 25.0, Color.FromArgb(byte.MaxValue, byte.MaxValue, byte.MaxValue, byte.MaxValue), FontWeights.SemiBold);
		stackPanel.Children.Add(_txtTitle);
		_txtName = Text("", 14.0, Color.FromArgb(204, byte.MaxValue, byte.MaxValue, byte.MaxValue), FontWeights.Normal);
		_txtName.Margin = new Thickness(0.0, 6.0, 0.0, 0.0);
		stackPanel.Children.Add(_txtName);
		Grid.SetRow(stackPanel, 1);
		grid2.Children.Add(stackPanel);
		Grid grid4 = new Grid
		{
			Margin = new Thickness(4.0, 20.0, 4.0, 0.0)
		};
		grid4.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = new GridLength(82.0)
		});
		grid4.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = new GridLength(1.0, GridUnitType.Star)
		});
		grid4.RowDefinitions.Add(new RowDefinition
		{
			Height = GridLength.Auto
		});
		grid4.RowDefinitions.Add(new RowDefinition
		{
			Height = GridLength.Auto
		});
		TextBlock element4 = Text("启动阶段", 13.0, Color.FromArgb(224, byte.MaxValue, byte.MaxValue, byte.MaxValue), FontWeights.Normal, center: false);
		_valStage = Text("初始化", 15.0, Color.FromArgb(byte.MaxValue, byte.MaxValue, byte.MaxValue, byte.MaxValue), FontWeights.SemiBold, center: false);
		_valStage.TextTrimming = TextTrimming.CharacterEllipsis;
		Grid.SetRow(element4, 0);
		Grid.SetColumn(element4, 0);
		grid4.Children.Add(element4);
		Grid.SetRow(_valStage, 0);
		Grid.SetColumn(_valStage, 1);
		grid4.Children.Add(_valStage);
		TextBlock textBlock = Text("登录方式", 13.0, Color.FromArgb(224, byte.MaxValue, byte.MaxValue, byte.MaxValue), FontWeights.Normal, center: false);
		textBlock.Margin = new Thickness(0.0, 9.0, 0.0, 0.0);
		_valMethod = Text("", 15.0, Color.FromArgb(byte.MaxValue, byte.MaxValue, byte.MaxValue, byte.MaxValue), FontWeights.SemiBold, center: false);
		_valMethod.Margin = new Thickness(0.0, 9.0, 0.0, 0.0);
		Grid.SetRow(textBlock, 1);
		Grid.SetColumn(textBlock, 0);
		grid4.Children.Add(textBlock);
		Grid.SetRow(_valMethod, 1);
		Grid.SetColumn(_valMethod, 1);
		grid4.Children.Add(_valMethod);
		Grid.SetRow(grid4, 2);
		grid2.Children.Add(grid4);
		StackPanel stackPanel2 = new StackPanel
		{
			Margin = new Thickness(4.0, 20.0, 4.0, 0.0)
		};
		_txtPct = Text("0.00 %", 13.0, Color.FromArgb(230, byte.MaxValue, byte.MaxValue, byte.MaxValue), FontWeights.SemiBold, center: false);
		_txtPct.HorizontalAlignment = HorizontalAlignment.Right;
		stackPanel2.Children.Add(_txtPct);
		Border border2 = new Border
		{
			Height = 8.0,
			Margin = new Thickness(0.0, 7.0, 0.0, 0.0),
			CornerRadius = new CornerRadius(4.0),
			Background = new SolidColorBrush(Color.FromArgb(48, byte.MaxValue, byte.MaxValue, byte.MaxValue)),
			ClipToBounds = true
		};
		Border border3 = new Border
		{
			Height = 8.0,
			CornerRadius = new CornerRadius(4.0),
			Background = new LinearGradientBrush(Color.FromArgb(byte.MaxValue, byte.MaxValue, byte.MaxValue, 242), Color.FromArgb(byte.MaxValue, byte.MaxValue, 210, 150), new Point(0.0, 0.5), new Point(1.0, 0.5)),
			RenderTransformOrigin = new Point(0.0, 0.5)
		};
		_progressScale = new ScaleTransform(0.0, 1.0);
		border3.RenderTransform = _progressScale;
		border2.Child = border3;
		stackPanel2.Children.Add(border2);
		Grid.SetRow(stackPanel2, 3);
		grid2.Children.Add(stackPanel2);
		_txtSpeed = Text("", 12.0, Color.FromArgb(237, byte.MaxValue, byte.MaxValue, byte.MaxValue), FontWeights.Normal);
		_txtSpeed.Margin = new Thickness(0.0, 8.0, 0.0, 0.0);
		Grid.SetRow(_txtSpeed, 4);
		grid2.Children.Add(_txtSpeed);
		_txtHint = Text("", 12.5, Color.FromArgb(230, byte.MaxValue, byte.MaxValue, byte.MaxValue), FontWeights.Normal);
		_txtHint.TextWrapping = TextWrapping.Wrap;
		_txtHint.TextTrimming = TextTrimming.None;
		_txtHint.Margin = new Thickness(6.0, 14.0, 6.0, 0.0);
		_txtHint.MaxHeight = 38.0;
		Grid.SetRow(_txtHint, 5);
		grid2.Children.Add(_txtHint);
		Border cancel = new Border
		{
			Width = 300.0,
			Height = 44.0,
			CornerRadius = new CornerRadius(22.0),
			Background = new SolidColorBrush(Color.FromArgb(42, byte.MaxValue, byte.MaxValue, byte.MaxValue)),
			BorderBrush = new SolidColorBrush(Color.FromArgb(92, byte.MaxValue, byte.MaxValue, byte.MaxValue)),
			BorderThickness = new Thickness(1.0),
			Cursor = Cursors.Hand,
			HorizontalAlignment = HorizontalAlignment.Center,
			Child = new TextBlock
			{
				Text = "取消启动",
				FontSize = 15.0,
				FontFamily = Font(),
				Foreground = new SolidColorBrush(Color.FromArgb(242, byte.MaxValue, byte.MaxValue, byte.MaxValue)),
				HorizontalAlignment = HorizontalAlignment.Center,
				VerticalAlignment = VerticalAlignment.Center
			}
		};
		cancel.MouseEnter += delegate
		{
			cancel.Background = new SolidColorBrush(Color.FromArgb(68, byte.MaxValue, byte.MaxValue, byte.MaxValue));
		};
		cancel.MouseLeave += delegate
		{
			cancel.Background = new SolidColorBrush(Color.FromArgb(42, byte.MaxValue, byte.MaxValue, byte.MaxValue));
		};
		cancel.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e)
		{
			e.Handled = true;
			InvokeCancel();
		};
		Grid.SetRow(cancel, 8);
		grid2.Children.Add(cancel);
		Boot.RegisterDialogGlass(rectangle, 30.0, 1.1, 0.1, 0.02, 0.45, 1.05, 0.34);
		_timer = new DispatcherTimer(DispatcherPriority.Render)
		{
			Interval = TimeSpan.FromMilliseconds(33.0)
		};
		_timer.Tick += delegate
		{
			Tick();
		};
	}

	private static void UpdateVisible()
	{
		try
		{
			if (_panLaunching == null || _overlay == null)
			{
				return;
			}
			if (_page != null && _page.IsVisible && _panLaunching.Visibility == Visibility.Visible && _panLaunching.Opacity > 0.03)
			{
				if (_overlay.Visibility != Visibility.Visible)
				{
					_hideToken++;
					_overlay.Visibility = Visibility.Visible;
					_overlay.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0.0, 1.0, new Duration(TimeSpan.FromMilliseconds(180.0)))
					{
						EasingFunction = new CubicEase
						{
							EasingMode = EasingMode.EaseOut
						}
					});
					_cardShift.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(16.0, 0.0, new Duration(TimeSpan.FromMilliseconds(320.0)))
					{
						EasingFunction = new CubicEase
						{
							EasingMode = EasingMode.EaseOut
						}
					});
					_shownProgress = 0.0;
					_progressScale.ScaleX = 0.0;
					Tick();
					_timer.Start();
					Boot.KickGlass(800);
					try
					{
						PlayStats.NotifyLaunchStarted();
					}
					catch
					{
					}
					try
					{
						SaveSnapshots.AutoBeforeLaunchAsync();
						return;
					}
					catch
					{
						return;
					}
				}
			}
			else
			{
				if (_overlay.Visibility != Visibility.Visible)
				{
					return;
				}
				_timer.Stop();
				int token = ++_hideToken;
				DoubleAnimation doubleAnimation = new DoubleAnimation(_overlay.Opacity, 0.0, new Duration(TimeSpan.FromMilliseconds(140.0)));
				doubleAnimation.Completed += delegate
				{
					if (token == _hideToken)
					{
						_overlay.Visibility = Visibility.Collapsed;
					}
				};
				_overlay.BeginAnimation(UIElement.OpacityProperty, doubleAnimation);
			}
		}
		catch (Exception ex)
		{
			Boot.Log("launch visible: " + ex.Message);
		}
	}

	private static void Tick()
	{
		try
		{
			if (_page == null || _overlay == null)
			{
				return;
			}
			if (!_page.IsVisible)
			{
				if (_overlay.Visibility == Visibility.Visible)
				{
					UpdateVisible();
				}
				return;
			}
			TextBlock prop = GetProp<TextBlock>(_page, "LabLaunchingTitle");
			TextBlock prop2 = GetProp<TextBlock>(_page, "LabLaunchingName");
			TextBlock prop3 = GetProp<TextBlock>(_page, "LabLaunchingStage");
			TextBlock prop4 = GetProp<TextBlock>(_page, "LabLaunchingMethod");
			TextBlock prop5 = GetProp<TextBlock>(_page, "LabLaunchingProgress");
			TextBlock prop6 = GetProp<TextBlock>(_page, "LabLaunchingDownload");
			TextBlock prop7 = GetProp<TextBlock>(_page, "LabLaunchingHint");
			if (prop != null)
			{
				_txtTitle.Text = prop.Text;
			}
			if (prop2 != null)
			{
				_txtName.Text = prop2.Text;
			}
			if (prop3 != null)
			{
				_valStage.Text = prop3.Text;
			}
			if (prop4 != null)
			{
				_valMethod.Text = prop4.Text;
			}
			double result = 0.0;
			if (prop5 != null)
			{
				_txtPct.Text = (string.IsNullOrEmpty(prop5.Text) ? "0.00 %" : prop5.Text);
				double.TryParse((prop5.Text ?? "").Replace("%", "").Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out result);
				if (result < 0.0)
				{
					result = 0.0;
				}
				if (result > 100.0)
				{
					result = 100.0;
				}
			}
			double num = result / 100.0;
			_shownProgress += (num - _shownProgress) * 0.2;
			if (Math.Abs(num - _shownProgress) < 0.0015)
			{
				_shownProgress = num;
			}
			_progressScale.ScaleX = Math.Max(0.0, Math.Min(1.0, _shownProgress));
			if (prop6 != null && prop6.Visibility == Visibility.Visible && !string.IsNullOrEmpty(prop6.Text))
			{
				_txtSpeed.Text = "下载速度 " + prop6.Text;
				_txtSpeed.Visibility = Visibility.Visible;
			}
			else
			{
				_txtSpeed.Text = "";
				_txtSpeed.Visibility = Visibility.Collapsed;
			}
			if (prop7 != null)
			{
				_txtHint.Text = prop7.Text;
			}
		}
		catch
		{
		}
	}

	private static void InvokeCancel()
	{
		try
		{
			if (_page != null)
			{
				MethodInfo method = _page.GetType().GetMethod("BtnCancel_Click", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
				if (method != null)
				{
					method.Invoke(_page, null);
				}
				else if (GetProp<FrameworkElement>(_page, "BtnCancel") is ButtonBase buttonBase)
				{
					buttonBase.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
				}
			}
		}
		catch (Exception ex)
		{
			Boot.Log("launch cancel: " + ex.Message);
		}
	}
}
