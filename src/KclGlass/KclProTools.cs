using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using PCL;
using McInstance = PCL.ModMinecraft.McInstance;
using McInstanceState = PCL.ModMinecraft.McInstanceState;
using PreviewClickEventHandler = PCL.MyRadioButton.PreviewClickEventHandler;
using RouteEventArgs = PCL.ModBase.RouteEventArgs;
using HintType = PCL.ModMain.HintType;
using Application = System.Windows.Application;

namespace KclGlass;

internal static class KclProTools
{
	private const string ConfigRel = "PCL\\KCLPro.json";

	private static readonly string[] ThemeNames = new string[6] { "夕阳金", "海湾蓝", "樱雾粉", "极光青", "薄荷绿", "紫罗兰" };

	private static readonly Color[][] ThemePalettes = new Color[6][]
	{
		null,
		new Color[3]
		{
			Color.FromRgb(62, 119, 201),
			Color.FromRgb(75, 147, 216),
			Color.FromRgb(46, 94, 158)
		},
		new Color[3]
		{
			Color.FromRgb(214, 138, 167),
			Color.FromRgb(227, 166, 188),
			Color.FromRgb(176, 107, 140)
		},
		new Color[3]
		{
			Color.FromRgb(62, 156, 152),
			Color.FromRgb(79, 191, 174),
			Color.FromRgb(46, 124, 134)
		},
		new Color[3]
		{
			Color.FromRgb(59, 154, 114),
			Color.FromRgb(84, 190, 146),
			Color.FromRgb(46, 118, 98)
		},
		new Color[3]
		{
			Color.FromRgb(115, 88, 200),
			Color.FromRgb(146, 118, 224),
			Color.FromRgb(84, 63, 160)
		}
	};

	public static readonly string[] ThemePresetNames = ThemeNames;

	private static Dictionary<string, string> _cache;

	private static DateTime _cacheTime;

	private static string BaseDir => AppDomain.CurrentDomain.BaseDirectory;

	private static string ConfigPath => System.IO.Path.Combine(BaseDir, "PCL\\KCLPro.json");

	public static string CreatorName => Read("creatorName", "KAZE17");

	public static string CreatorInfo => Read("creatorInfo", "KCLPro二创者");

	public static string LauncherName => Read("launcherName", "KCLPro");

	public static string VersionText
	{
		get
		{
			string text = Read("version", "V1.3.5");
			if (string.IsNullOrWhiteSpace(text) || text == "V1.2.6" || text == "V1.2.7")
			{
				text = "V1.3.5";
			}
			return text;
		}
	}

	public static string Announcement => Read("announcement", "");

	public static int Theme
	{
		get
		{
			string text = Read("theme", "0");
			if (string.Equals(text, "custom", StringComparison.OrdinalIgnoreCase))
			{
				return -1;
			}
			int.TryParse(text, out var result);
			return Math.Max(0, Math.Min(ThemeNames.Length - 1, result));
		}
	}

	public static string CustomThemeHex => Read("customTheme", "#6CB8FF");

	public static bool IsCustomTheme => string.Equals(Read("theme", "0"), "custom", StringComparison.OrdinalIgnoreCase);

	private static Dictionary<string, string> LoadAll()
	{
		try
		{
			if (!File.Exists(ConfigPath))
			{
				return new Dictionary<string, string>();
			}
			DateTime lastWriteTimeUtc = File.GetLastWriteTimeUtc(ConfigPath);
			if (_cache != null && _cacheTime == lastWriteTimeUtc)
			{
				return _cache;
			}
			string text = File.ReadAllText(ConfigPath, Encoding.UTF8);
			Dictionary<string, string> dictionary = new Dictionary<string, string>();
			int num = 0;
			while (num < text.Length)
			{
				int num2 = text.IndexOf('"', num);
				if (num2 < 0)
				{
					break;
				}
				int num3 = text.IndexOf('"', num2 + 1);
				if (num3 < 0)
				{
					break;
				}
				string key = text.Substring(num2 + 1, num3 - num2 - 1);
				int num4 = text.IndexOf(':', num3);
				if (num4 < 0)
				{
					break;
				}
				int num5 = text.IndexOf('"', num4);
				if (num5 < 0)
				{
					break;
				}
				StringBuilder stringBuilder = new StringBuilder();
				int num6 = num5 + 1;
				while (num6 < text.Length)
				{
					char c = text[num6];
					if (c == '\\' && num6 + 1 < text.Length)
					{
						stringBuilder.Append(text[num6 + 1]);
						num6 += 2;
						continue;
					}
					if (c == '"')
					{
						break;
					}
					stringBuilder.Append(c);
					num6++;
				}
				dictionary[key] = stringBuilder.ToString();
				num = num6 + 1;
			}
			_cache = dictionary;
			_cacheTime = lastWriteTimeUtc;
			return dictionary;
		}
		catch
		{
			return new Dictionary<string, string>();
		}
	}

	private static string Read(string key, string def)
	{
		if (!LoadAll().TryGetValue(key, out var value) || value == null)
		{
			return def;
		}
		return value;
	}

	private static void EnsureConfig()
	{
		try
		{
			if (!File.Exists(ConfigPath))
			{
				WriteAll(new Dictionary<string, string>
				{
					{ "creatorName", "KAZE17" },
					{ "creatorInfo", "KCLPro二创者" },
					{ "launcherName", "KCLPro" },
					{ "version", "V1.3.5" },
					{ "announcement", "" },
					{ "theme", "0" }
				});
			}
		}
		catch
		{
		}
	}

	private static void WriteAll(Dictionary<string, string> d)
	{
		StringBuilder stringBuilder = new StringBuilder();
		stringBuilder.AppendLine("{");
		int num = 0;
		foreach (KeyValuePair<string, string> item in d)
		{
			stringBuilder.Append("  \"").Append(Esc(item.Key)).Append("\": \"")
				.Append(Esc(item.Value ?? ""))
				.Append("\"");
			stringBuilder.AppendLine((++num < d.Count) ? "," : "");
		}
		stringBuilder.AppendLine("}");
		Directory.CreateDirectory(System.IO.Path.GetDirectoryName(ConfigPath));
		File.WriteAllText(ConfigPath, stringBuilder.ToString(), Encoding.UTF8);
		_cache = null;
	}

	private static string Esc(string s)
	{
		return (s ?? "").Replace("\\", "\\\\").Replace("\"", "\\\"");
	}

	private static void Set(string key, string val)
	{
		EnsureConfig();
		Dictionary<string, string> dictionary = LoadAll();
		dictionary[key] = val;
		WriteAll(dictionary);
	}

	public static void ApplySavedTheme()
	{
		if (IsCustomTheme)
		{
			ApplyCustomHex(CustomThemeHex, save: false);
		}
		else
		{
			ApplyTheme((Theme >= 0) ? Theme : 0, save: false);
		}
	}

	public static void ApplyTheme(int idx, bool save = true)
	{
		try
		{
			idx = Math.Max(0, Math.Min(ThemeNames.Length - 1, idx));
			if (save)
			{
				Set("theme", idx.ToString());
			}
			if (idx == 0)
			{
				Boot.ResetPaletteFromWallpaper();
			}
			else
			{
				Color[] array = ThemePalettes[idx];
				GlassStyles.SetWallpaper(array[0], array[1], array[2], 0.45);
			}
			Boot.RefreshTheme();
		}
		catch (Exception ex)
		{
			ModMain.Hint("主题切换失败：" + ex.Message, (HintType)2, true);
		}
	}

	public static bool ApplyCustomHex(string hex, bool save = true)
	{
		try
		{
			if (!TryParseHex(hex, out var c))
			{
				return false;
			}
			Color top = Mix(c, Colors.White, 0.22);
			Color mid = Mix(c, Colors.White, 0.06);
			Color bottom = Mix(c, Colors.Black, 0.28);
			if (save)
			{
				Set("theme", "custom");
				Set("customTheme", "#" + c.R.ToString("X2") + c.G.ToString("X2") + c.B.ToString("X2"));
			}
			GlassStyles.SetWallpaper(top, mid, bottom, 0.45);
			Boot.RefreshTheme();
			return true;
		}
		catch
		{
			return false;
		}
	}

	private static bool TryParseHex(string hex, out Color c)
	{
		c = Colors.Transparent;
		if (string.IsNullOrWhiteSpace(hex))
		{
			return false;
		}
		string text = hex.Trim().TrimStart('#');
		if (text.Length == 3)
		{
			text = new string(new char[6]
			{
				text[0],
				text[0],
				text[1],
				text[1],
				text[2],
				text[2]
			});
		}
		if (text.Length != 6)
		{
			return false;
		}
		if (!int.TryParse(text, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var result))
		{
			return false;
		}
		c = Color.FromRgb((byte)((result >> 16) & 0xFF), (byte)((result >> 8) & 0xFF), (byte)(result & 0xFF));
		return true;
	}

	private static Color Mix(Color a, Color b, double t)
	{
		t = Math.Max(0.0, Math.Min(1.0, t));
		return Color.FromRgb((byte)Math.Round((double)(int)a.R + (double)(b.R - a.R) * t), (byte)Math.Round((double)(int)a.G + (double)(b.G - a.G) * t), (byte)Math.Round((double)(int)a.B + (double)(b.B - a.B) * t));
	}

	public static void AttachToAboutPage(FrameworkElement page)
	{
		try
		{
			if (page == null || page.Tag as string == "KCL_TOOLS")
			{
				return;
			}
			ScrollViewer scrollViewer = FindDescendant<ScrollViewer>(page);
			if (scrollViewer == null || !(scrollViewer.Content is Panel panel))
			{
				return;
			}
			foreach (object child in panel.Children)
			{
				if (child is FrameworkElement frameworkElement && frameworkElement.Tag as string == "KCL_TOOLS_CARD")
				{
					return;
				}
			}
			page.Tag = "KCL_TOOLS";
			Border border = BuildToolsCard();
			panel.Children.Add(border);
			Boot.DeferRefreshCard(border);
		}
		catch (Exception ex)
		{
			Boot.Log("tools attach: " + ex.Message);
		}
	}

	private static T FindDescendant<T>(DependencyObject root) where T : DependencyObject
	{
		if (root == null)
		{
			return null;
		}
		int childrenCount = VisualTreeHelper.GetChildrenCount(root);
		for (int i = 0; i < childrenCount; i++)
		{
			DependencyObject child = VisualTreeHelper.GetChild(root, i);
			if (child is T result)
			{
				return result;
			}
			T val = FindDescendant<T>(child);
			if (val != null)
			{
				return val;
			}
		}
		return null;
	}

	private static Border Pill(string text, Action click, bool primary = false)
	{
		TextBlock child = new TextBlock
		{
			Text = text,
			FontSize = 13.0,
			FontFamily = new FontFamily("Microsoft YaHei UI, Segoe UI"),
			Foreground = Brushes.White,
			HorizontalAlignment = HorizontalAlignment.Center,
			VerticalAlignment = VerticalAlignment.Center
		};
		Border b = new Border
		{
			Height = 32.0,
			MinWidth = 78.0,
			Padding = new Thickness(14.0, 0.0, 14.0, 0.0),
			Margin = new Thickness(0.0, 0.0, 8.0, 8.0),
			CornerRadius = new CornerRadius(16.0),
			Background = new SolidColorBrush(Color.FromArgb((byte)(primary ? 115 : 56), 24, 34, 56)),
			BorderBrush = new SolidColorBrush(Color.FromArgb((byte)(primary ? 230 : 140), byte.MaxValue, byte.MaxValue, byte.MaxValue)),
			BorderThickness = new Thickness(1.0),
			Cursor = Cursors.Hand,
			Child = child
		};
		b.MouseEnter += delegate
		{
			b.Opacity = 0.86;
		};
		b.MouseLeave += delegate
		{
			b.Opacity = 1.0;
		};
		b.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e)
		{
			e.Handled = true;
			try
			{
				click();
			}
			catch (Exception ex)
			{
				Boot.Log("tool click: " + ex.Message);
			}
		};
		return b;
	}

	private static TextBlock Label(string text, double size, Color color)
	{
		return new TextBlock
		{
			Text = text,
			FontSize = size,
			FontFamily = new FontFamily("Microsoft YaHei UI, Segoe UI"),
			Foreground = new SolidColorBrush(color),
			TextWrapping = TextWrapping.Wrap
		};
	}

	private static Border BuildToolsCard()
	{
		Grid grid = new Grid
		{
			MinHeight = 220.0,
			Margin = new Thickness(0.0, 12.0, 0.0, 22.0),
			Tag = "KCL_TOOLS_CARD"
		};
		Rectangle rectangle = new Rectangle
		{
			Fill = new SolidColorBrush(Color.FromArgb(42, 12, 18, 34)),
			RadiusX = 18.0,
			RadiusY = 18.0,
			IsHitTestVisible = false,
			Tag = "KCL_GLASS_BG"
		};
		grid.Children.Add(rectangle);
		StackPanel stackPanel = new StackPanel
		{
			Margin = new Thickness(22.0, 18.0, 22.0, 16.0)
		};
		StackPanel stackPanel2 = new StackPanel
		{
			Orientation = Orientation.Horizontal
		};
		stackPanel2.Children.Add(Label("KCL PRO 控制中心", 18.0, Color.FromArgb(byte.MaxValue, byte.MaxValue, byte.MaxValue, byte.MaxValue)));
		TextBlock textBlock = Label("  ·  主题 / 关于资料 / 皮肤导出 / 快捷工具", 12.0, Color.FromArgb(208, byte.MaxValue, byte.MaxValue, byte.MaxValue));
		textBlock.VerticalAlignment = VerticalAlignment.Bottom;
		textBlock.Margin = new Thickness(0.0, 0.0, 0.0, 3.0);
		stackPanel2.Children.Add(textBlock);
		stackPanel.Children.Add(stackPanel2);
		stackPanel.Children.Add(new Border
		{
			Height = 10.0
		});
		stackPanel.Children.Add(Label("玻璃主题（改变实时液态玻璃的染色与高光，不影响壁纸）", 12.5, Color.FromArgb(216, byte.MaxValue, byte.MaxValue, byte.MaxValue)));
		WrapPanel wrapPanel = new WrapPanel
		{
			Margin = new Thickness(0.0, 8.0, 0.0, 0.0)
		};
		for (int i = 0; i < ThemeNames.Length; i++)
		{
			int idx = i;
			wrapPanel.Children.Add(Pill(ThemeNames[i], delegate
			{
				ApplyTheme(idx);
				ModMain.Hint("已切换玻璃主题：" + ThemeNames[idx], (HintType)1, true);
			}, idx == Theme));
		}
		stackPanel.Children.Add(wrapPanel);
		stackPanel.Children.Add(new Border
		{
			Height = 6.0
		});
		stackPanel.Children.Add(Label("关于 / 鸣谢资料（二创作者名称、身份、启动器名、版本号、公告链接）保存在 PCL\\KCLPro.json，编辑后重启生效；未配置更新源时检查更新会提示已是最新。", 12.5, Color.FromArgb(216, byte.MaxValue, byte.MaxValue, byte.MaxValue)));
		WrapPanel wrapPanel2 = new WrapPanel
		{
			Margin = new Thickness(0.0, 8.0, 0.0, 0.0)
		};
		wrapPanel2.Children.Add(Pill("编辑关于资料", delegate
		{
			EnsureConfig();
			try
			{
				Process.Start(new ProcessStartInfo("notepad.exe", "\"" + ConfigPath + "\"")
				{
					UseShellExecute = true
				});
			}
			catch
			{
			}
			ModMain.Hint("已打开 KCLPro.json，保存后重启启动器生效", (HintType)0, true);
		}, primary: true));
		wrapPanel2.Children.Add(Pill("导出便携皮肤包", ExportSkinPack, primary: true));
		stackPanel.Children.Add(wrapPanel2);
		WrapPanel wrapPanel3 = new WrapPanel
		{
			Margin = new Thickness(0.0, 2.0, 0.0, 0.0)
		};
		wrapPanel3.Children.Add(Pill("清理缓存", CleanCache));
		wrapPanel3.Children.Add(Pill("检查更新", CheckUpdate));
		wrapPanel3.Children.Add(Pill("陶瓦联机设置", delegate
		{
			Boot.OpenTerraPage();
		}));
		stackPanel.Children.Add(wrapPanel3);
		TextBlock textBlock2 = Label("版本 " + VersionText + "  ·  KCL PRO · 实时 GPU 液态玻璃 + 动态壁纸", 11.5, Color.FromArgb(184, byte.MaxValue, byte.MaxValue, byte.MaxValue));
		textBlock2.Margin = new Thickness(0.0, 6.0, 0.0, 0.0);
		stackPanel.Children.Add(textBlock2);
		grid.Children.Add(stackPanel);
		Boot.RegisterCustomCardGlass(rectangle);
		return new Border
		{
			Child = grid,
			Background = Brushes.Transparent,
			BorderThickness = new Thickness(0.0)
		};
	}

	private static void ExportSkinPack()
	{
		try
		{
			string text = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "KCLPro皮肤包");
			Directory.CreateDirectory(text);
			Directory.CreateDirectory(System.IO.Path.Combine(text, "PCL", "Pictures"));
			string text2 = System.IO.Path.Combine(BaseDir, "KclGlass.dll");
			if (File.Exists(text2))
			{
				File.Copy(text2, System.IO.Path.Combine(text, "KclGlass.dll"), overwrite: true);
			}
			EnsureConfig();
			if (File.Exists(ConfigPath))
			{
				File.Copy(ConfigPath, System.IO.Path.Combine(text, "PCL\\KCLPro.json"), overwrite: true);
			}
			string text3 = System.IO.Path.Combine(BaseDir, "PCL", "Pictures", "KCL_sunset_wallpaper.png");
			if (File.Exists(text3))
			{
				File.Copy(text3, System.IO.Path.Combine(text, "PCL", "Pictures", "KCL_sunset_wallpaper.png"), overwrite: true);
			}
			File.WriteAllText(System.IO.Path.Combine(text, "使用说明.txt"), "KCL PRO 便携皮肤包\r\n\r\n包含：\r\n  KclGlass.dll（实时 GPU 液态玻璃 + 动态壁纸 + 自动前置 Mod + 窗口式启动）\r\n  PCL\\KCLPro.json（主题 / 关于鸣谢资料 / 公告链接）\r\n  PCL\\Pictures\\KCL_sunset_wallpaper.png（默认夕阳壁纸）\r\n\r\n使用方法：把以上文件按相同目录结构复制到 KCL PRO 所在目录（和 Klain Craft Launcher.exe 同级）即可；\r\n也可以直接把 KclGlass.dll 发给使用同版本 PCL 2.13.0.1 的朋友。\r\n", Encoding.UTF8);
			try
			{
				Process.Start(new ProcessStartInfo("explorer.exe", "\"" + text + "\"")
				{
					UseShellExecute = true
				});
			}
			catch
			{
			}
			ModMain.Hint("皮肤包已导出到桌面：KCLPro皮肤包", (HintType)1, true);
		}
		catch (Exception ex)
		{
			ModMain.Hint("导出失败：" + ex.Message, (HintType)2, true);
		}
	}

	private static void CleanCache()
	{
		try
		{
			long num = 0L;
			string path = System.IO.Path.Combine(BaseDir, "PCL", "Cache");
			if (Directory.Exists(path))
			{
				string[] files = Directory.GetFiles(path, "*", SearchOption.AllDirectories);
				foreach (string text in files)
				{
					try
					{
						num += new FileInfo(text).Length;
						File.Delete(text);
					}
					catch
					{
					}
				}
			}
			string path2 = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "KCLPro");
			if (Directory.Exists(path2))
			{
				string[] files = Directory.GetFiles(path2, "*", SearchOption.AllDirectories);
				foreach (string text2 in files)
				{
					try
					{
						num += new FileInfo(text2).Length;
						File.Delete(text2);
					}
					catch
					{
					}
				}
			}
			ModMain.Hint("缓存已清理，释放 " + ((double)num / 1024.0 / 1024.0).ToString("0.00") + " MB", (HintType)1, true);
		}
		catch (Exception ex)
		{
			ModMain.Hint("清理缓存失败：" + ex.Message, (HintType)2, true);
		}
	}

	private static void CheckUpdate()
	{
		KclAutoUpdate.CheckNow();
	}
}
