using System;
using System.Collections.Generic;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Win32;

namespace KclGlass;

internal static class WallpaperPro
{
	private const string KeyMode = "WallpaperMode";

	private const string KeyPath = "WallpaperPath";

	private static DispatcherTimer _timer;

	private static MediaPlayer _player;

	private static MfVideoSession _mfVideo;

	private static bool _videoAttached;

	private static bool _perfPaused;

	private static string _videoPath;

	private static int _slowStreak;

	private static int _lastWidth = 480;

	private static int _lastHeight = 270;

	private static DateTime _lastTickAt;

	private static double _intervalMs = 90.0;

	private static string _liveKey;

	private static double _liveElapsed;

	private static DateTime _liveLastAt;

	private static List<BitmapSource> _gifFrames;

	private static List<int> _gifDelays;

	private static int _gifIndex;

	private static DateTime _gifLastAdvance;

	private const double LiveW = 560.0;

	private const double LiveH = 315.0;

	private static readonly double[] StarX = new double[140];

	private static readonly double[] StarY = new double[140];

	private static readonly double[] StarR = new double[140];

	private static readonly double[] StarPh = new double[140];

	private static readonly double[] StarSp = new double[140];

	private static readonly double[] RainX = new double[90];

	private static readonly double[] RainPh = new double[90];

	private static readonly double[] RainSp = new double[90];

	private static readonly double[] RainLen = new double[90];

	private static readonly double[] PetalX = new double[58];

	private static readonly double[] PetalY = new double[58];

	private static readonly double[] PetalSize = new double[58];

	private static readonly double[] PetalPh = new double[58];

	private static readonly double[] PetalSp = new double[58];

	private static readonly double[] PetalRot = new double[58];

	private static readonly double[] BokehX = new double[10];

	private static readonly double[] BokehY = new double[10];

	private static readonly double[] BokehR = new double[10];

	private static readonly Color[] BokehC = new Color[10];

	static WallpaperPro()
	{
		Random random = new Random(20261227);
		for (int i = 0; i < StarX.Length; i++)
		{
			StarX[i] = random.NextDouble() * LiveW;
			StarY[i] = random.NextDouble() * LiveH * 0.78;
			StarR[i] = 0.6 + random.NextDouble() * 1.7;
			StarPh[i] = random.NextDouble() * 6.283185307179586;
			StarSp[i] = 0.5 + random.NextDouble() * 1.8;
		}
		for (int j = 0; j < RainX.Length; j++)
		{
			RainX[j] = random.NextDouble() * (LiveW + 80.0);
			RainPh[j] = random.NextDouble() * LiveH;
			RainSp[j] = 260.0 + random.NextDouble() * 240.0;
			RainLen[j] = 12.0 + random.NextDouble() * 22.0;
		}
		for (int k = 0; k < PetalX.Length; k++)
		{
			PetalX[k] = random.NextDouble() * LiveW;
			PetalY[k] = random.NextDouble() * LiveH;
			PetalSize[k] = 2.5 + random.NextDouble() * 4.5;
			PetalPh[k] = random.NextDouble() * 6.283185307179586;
			PetalSp[k] = 0.35 + random.NextDouble() * 0.85;
			PetalRot[k] = random.NextDouble() * 360.0;
		}
		Color[] array = new Color[5]
		{
			Color.FromRgb(79, 209, 255),
			Color.FromRgb(255, 92, 170),
			Color.FromRgb(255, 170, 74),
			Color.FromRgb(130, 112, 255),
			Color.FromRgb(70, 230, 190)
		};
		for (int l = 0; l < BokehX.Length; l++)
		{
			BokehX[l] = random.NextDouble() * LiveW;
			BokehY[l] = LiveH * (0.45 + random.NextDouble() * 0.48);
			BokehR[l] = 18.0 + random.NextDouble() * 42.0;
			BokehC[l] = array[l % array.Length];
		}
	}

	// 千咲工具箱同款动态壁纸（3 款内置无缝循环 WebM）+ 3 款内置 MP4 动态壁纸）。
	// 默认使用「星瞳」（xingtong）作为所有新老用户的默认动态壁纸。
	public const string DefaultLiveKey = "xingtong";

	public static readonly string[] LiveKeys = new string[6] { "xingsilanue", "jishi", "muou", "yizhi", "xingtong", "suxian" };

	public static bool IsBuiltInLiveKey(string key)
	{
		return key == "xingsilanue" || key == "jishi" || key == "muou" || key == "yizhi" || key == "xingtong" || key == "suxian";
	}

	/// <summary>New video presets ship as MP4; the 千咲 presets stay WebM.</summary>
	public static string LiveExtension(string key)
	{
		return (key == "yizhi" || key == "xingtong" || key == "suxian") ? "mp4" : "webm";
	}

	public static string LiveName(string key)
	{
		switch (key)
		{
		case "jishi":
			return KclL.T("基石 · timeless-nascence", "Timeless nascence");
		case "muou":
			return KclL.T("木偶 · 桑多涅", "Marionette · Sandrone");
		case "yizhi":
			return KclL.T("伊织", "Iori");
		case "xingtong":
			return KclL.T("星瞳", "Star Eyes");
		case "suxian":
			return KclL.T("手绘线稿", "Sketch girl");
		default:
			return KclL.T("星丝揽月", "Starlight threads");
		}
	}

	public static string LiveSubtitle(string key)
	{
		switch (key)
		{
		case "jishi":
			return KclL.T("千咲同款 · 亮色循环壁纸", "Looping light artwork");
		case "muou":
			return KclL.T("千咲同款 · 齿轮与星海", "Gears and stars");
		case "yizhi":
			return KclL.T("暖光回眸 · 1080P 循环视频", "Warm light · 1080p loop");
		case "xingtong":
			return KclL.T("青绿电波 · 默认动态壁纸", "Teal pop · default wallpaper");
		case "suxian":
			return KclL.T("铅笔素描 · 1080P 循环视频", "Pencil sketch · 1080p loop");
		default:
			return KclL.T("千咲同款 · 循环壁纸", "Looping default artwork");
		}
	}

	/// <summary>Extract an embedded reference wallpaper asset (webm/jpg) to PCL\KCLPro\wallpapers.</summary>
	public static string EnsureLiveFile(string key, string ext)
	{
		if (!IsBuiltInLiveKey(key))
		{
			key = DefaultLiveKey;
		}
		string dir = Path.Combine(KclStore.DataDir, "wallpapers");
		string path = Path.Combine(dir, key + "." + ext);
		try
		{
			Directory.CreateDirectory(dir);
			using Stream res = typeof(WallpaperPro).Assembly.GetManifestResourceStream("KclGlass.bg." + key + "." + ext);
			if (res == null)
			{
				return File.Exists(path) ? path : null;
			}
			FileInfo fi = new FileInfo(path);
			if (fi.Exists && fi.Length == res.Length)
			{
				return path;
			}
			string tmp = path + ".tmp";
			using (FileStream fs = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None))
			{
				res.CopyTo(fs);
			}
			if (File.Exists(path))
			{
				File.Delete(path);
			}
			File.Move(tmp, path);
			Boot.Log("live asset extracted: " + path + " (" + new FileInfo(path).Length + ")");
			return path;
		}
		catch (Exception ex)
		{
			Boot.Log("EnsureLiveFile " + key + "." + ext + ": " + ex.Message);
			return File.Exists(path) ? path : null;
		}
	}

	public static BitmapSource LivePosterSource(string key)
	{
		try
		{
			string path = EnsureLiveFile(key, "jpg");
			if (path == null)
			{
				return null;
			}
			using FileStream streamSource = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
			BitmapImage bmp = new BitmapImage();
			bmp.BeginInit();
			bmp.CacheOption = BitmapCacheOption.OnLoad;
			bmp.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
			bmp.DecodePixelWidth = 480;
			bmp.StreamSource = streamSource;
			bmp.EndInit();
			bmp.Freeze();
			return bmp;
		}
		catch (Exception ex)
		{
			Boot.Log("LivePosterSource " + key + ": " + ex.Message);
			return null;
		}
	}

	public static string CurrentLabel => KclStore.GetString("WallpaperMode", "default") switch
	{
		"image" => KclL.T("自定义图片", "Custom image"), 
		"video" => KclL.T("动态视频", "Live video"), 
		"gif" => KclL.T("GIF 动态壁纸", "Animated GIF"), 
		"live" => KclL.T("动态壁纸 · ", "Live · ") + LiveName(KclStore.GetString("WallpaperPath")), 
		"system" => KclL.T("Windows 系统壁纸", "Windows wallpaper"), 
		_ => KclL.T("默认夕阳壁纸", "Default sunset"), 
	};

	public static bool IsDynamicMode => KclStore.GetString("WallpaperMode", "default") == "video" || KclStore.GetString("WallpaperMode", "default") == "gif" || KclStore.GetString("WallpaperMode", "default") == "live";

	public static bool IsDynamicEnabled => IsDynamicMode && !KclStore.GetBool("DynamicPaused", false);

	public static string CurrentPath => KclStore.GetString("WallpaperPath");

	public static bool IsVideoActive
	{
		get
		{
			if (_player != null || _mfVideo != null)
			{
				string wpMode = KclStore.GetString("WallpaperMode", "default");
				return wpMode == "video" || wpMode == "live";
			}
			return false;
		}
	}

	public static void RestoreOnStartup()
	{
		try
		{
			// One-time migration: every install that never picked a custom wallpaper
			// (fresh config, old "default" sunset, or one of the old built-in live
			// presets) now starts on the new default "星瞳" live wallpaper.
			if (!KclStore.GetBool("DefaultLiveV2Applied", false))
			{
				string oldMode = KclStore.GetString("WallpaperMode", "default");
				string oldPath = KclStore.GetString("WallpaperPath");
				bool oldBuiltIn = string.IsNullOrEmpty(oldMode) || oldMode == "default" ||
					(oldMode == "live" && (oldPath == "xingsilanue" || oldPath == "jishi" || oldPath == "muou" || string.IsNullOrEmpty(oldPath) || !IsBuiltInLiveKey(oldPath)));
				if (oldBuiltIn)
				{
					KclStore.Set("WallpaperMode", "live");
					KclStore.Set("WallpaperPath", DefaultLiveKey);
					KclStore.Set("LastLivePreset", DefaultLiveKey);
					KclStore.Set("DynamicPaused", false);
				}
				KclStore.Set("DefaultLiveV2Applied", true);
			}
			string text = KclStore.GetString("WallpaperMode", "default");
			string path = KclStore.GetString("WallpaperPath");
			if (text == "image" && File.Exists(path))
			{
				LoadAndApplyImage(path);
			}
			else if (text == "video" && File.Exists(path))
			{
				StartVideo(path, KclStore.GetBool("PerformanceMode"));
			}
			else if (text == "gif" && File.Exists(path))
			{
				StartGif(path);
			}
			else if (text == "live")
			{
				StartLive(IsBuiltInLiveKey(path) ? path : DefaultLiveKey, KclStore.GetBool("PerformanceMode"));
			}
			else if (text == "system")
			{
				string text2 = ReadSystemWallpaperPath();
				if (text2 != null)
				{
					LoadAndApplyImage(text2);
				}
				else
				{
					Boot.ResetCustomWallpaper();
				}
			}
			else
			{
				// The product default is now the bundled 星瞳 live wallpaper.
				StartLive(DefaultLiveKey, KclStore.GetBool("PerformanceMode"));
			}
		}
		catch (Exception ex)
		{
			Boot.Log("WallpaperPro.RestoreOnStartup: " + ex.Message);
			try
			{
				Boot.ResetCustomWallpaper();
			}
			catch
			{
			}
		}
	}

	public static void PickImage()
	{
		OpenFileDialog openFileDialog = new OpenFileDialog
		{
			Title = KclL.T("选择图片壁纸", "Choose image wallpaper"),
			Filter = "图片|*.png;*.jpg;*.jpeg;*.bmp;*.webp;*.gif;*.tif;*.tiff|所有文件|*.*"
		};
		if (openFileDialog.ShowDialog() == true)
		{
			SetImagePath(openFileDialog.FileName);
		}
	}

	public static void SetImagePath(string path)
	{
		if (string.IsNullOrEmpty(path) || !File.Exists(path))
		{
			KclHub.ShowToast(KclL.T("找不到图片文件", "Image not found"), error: true);
			return;
		}
		try
		{
			StopVideo();
			KclStore.Set("WallpaperMode", "image");
			KclStore.Set("WallpaperPath", path);
			LoadAndApplyImage(path);
			KclHub.ShowToast(KclL.T("已切换图片壁纸", "Image wallpaper applied"));
			TryRefreshHub();
		}
		catch (Exception ex)
		{
			Boot.Log("SetImagePath: " + ex.Message);
			KclHub.ShowToast(KclL.T("图片加载失败：", "Failed to load image: ") + ex.Message, error: true);
		}
	}

	public static void PickVideo()
	{
		OpenFileDialog openFileDialog = new OpenFileDialog
		{
			Title = KclL.T("选择视频壁纸", "Choose video wallpaper"),
			Filter = "视频|*.mp4;*.webm;*.wmv;*.mov;*.m4v;*.avi;*.mkv|所有文件|*.*"
		};
		if (openFileDialog.ShowDialog() == true)
		{
			SetVideoPath(openFileDialog.FileName);
		}
	}

	public static void SetVideoPath(string path)
	{
		if (string.IsNullOrEmpty(path) || !File.Exists(path))
		{
			KclHub.ShowToast(KclL.T("找不到视频文件", "Video not found"), error: true);
			return;
		}
		KclStore.Set("WallpaperMode", "video");
		KclStore.Set("WallpaperPath", path);
		KclStore.Set("DynamicPaused", false);
		StartVideo(path, KclStore.GetBool("PerformanceMode"));
		TryRefreshHub();
	}

	public static void PickGif()
	{
		OpenFileDialog openFileDialog = new OpenFileDialog
		{
			Title = KclL.T("选择 GIF 动态壁纸", "Choose animated GIF"),
			Filter = "GIF 动图|*.gif|所有文件|*.*"
		};
		if (openFileDialog.ShowDialog() == true)
		{
			SetGifPath(openFileDialog.FileName);
		}
	}

	public static void SetGifPath(string path)
	{
		if (string.IsNullOrEmpty(path) || !File.Exists(path))
		{
			KclHub.ShowToast(KclL.T("找不到 GIF 文件", "GIF not found"), error: true);
			return;
		}
		try
		{
			var decoder = new GifBitmapDecoder(new Uri(path, UriKind.Absolute), BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.OnLoad);
			var frames = new List<BitmapSource>();
			var delays = new List<int>();
			foreach (BitmapFrame frame in decoder.Frames)
			{
				BitmapSource src = frame;
				if (src.CanFreeze) src.Freeze();
				frames.Add(src);
				int delay = 80;
				try
				{
					if (frame.Metadata is BitmapMetadata meta && meta.ContainsQuery("/grctlext/Delay"))
					{
						object q = meta.GetQuery("/grctlext/Delay");
						if (q != null) delay = Convert.ToInt32(q) * 10;
					}
				}
				catch { }
				delays.Add(Math.Max(40, Math.Min(500, delay)));
			}
			if (frames.Count == 0)
			{
				KclHub.ShowToast(KclL.T("GIF 没有可读取的帧", "GIF has no frames"), error: true);
				return;
			}
			KclStore.Set("WallpaperMode", "gif");
			KclStore.Set("WallpaperPath", path);
			KclStore.Set("DynamicPaused", false);
			StartGifFrames(frames, delays);
			KclHub.ShowToast(KclL.T("已切换 GIF 动态壁纸（", "GIF wallpaper applied (") + frames.Count + KclL.T(" 帧）", " frames)"));
			TryRefreshHub();
		}
		catch (Exception ex)
		{
			Boot.Log("SetGifPath: " + ex.Message);
			KclHub.ShowToast(KclL.T("GIF 加载失败：", "GIF failed: ") + ex.Message, error: true);
		}
	}

	public static void SetLivePreset(string key)
	{
		SetLivePreset(key, notify: true);
	}

	private static void SetLivePreset(string key, bool notify)
	{
		if (!IsBuiltInLiveKey(key)) key = DefaultLiveKey;
		KclStore.Set("WallpaperMode", "live");
		KclStore.Set("WallpaperPath", key);
		KclStore.Set("LastLivePreset", key);
		KclStore.Set("DynamicPaused", false);
		StartLive(key, KclStore.GetBool("PerformanceMode"));
		if (notify) KclHub.ShowToast(KclL.T("已切换动态壁纸：", "Live wallpaper: ") + LiveName(key));
		TryRefreshHub();
	}

	public static bool ToggleDynamicFromTray()
	{
		try
		{
			if (IsDynamicMode)
			{
				bool paused = KclStore.GetBool("DynamicPaused", false);
				KclStore.Set("DynamicPaused", !paused);
				ApplyPerformanceMode();
				TryRefreshHub();
				return !paused;
			}
			KclStore.Set("DynamicPaused", false);
			string last = KclStore.GetString("LastLivePreset", DefaultLiveKey);
			if (!IsBuiltInLiveKey(last)) last = DefaultLiveKey;
			SetLivePreset(last, notify: false);
			return true;
		}
		catch (Exception ex)
		{
			Boot.Log("ToggleDynamicFromTray: " + ex.Message);
			return false;
		}
	}

	public static void UseSystemWallpaper()
	{
		try
		{
			string text = ReadSystemWallpaperPath();
			if (text == null || !File.Exists(text))
			{
				KclHub.ShowToast(KclL.T("未检测到 Windows 壁纸文件", "No Windows wallpaper detected"), error: true);
				return;
			}
			StopVideo();
			KclStore.Set("WallpaperMode", "system");
			KclStore.Set("WallpaperPath", "");
			LoadAndApplyImage(text);
			KclHub.ShowToast(KclL.T("已跟随 Windows 壁纸", "Following Windows wallpaper"));
			TryRefreshHub();
		}
		catch (Exception ex)
		{
			Boot.Log("UseSystemWallpaper: " + ex.Message);
			KclHub.ShowToast(KclL.T("切换失败：", "Failed: ") + ex.Message, error: true);
		}
	}

	public static void ResetDefault()
	{
		try
		{
			SetLivePreset(DefaultLiveKey, notify: false);
			KclHub.ShowToast(KclL.T("已恢复默认动态壁纸：星瞳", "Default live wallpaper restored: Star Eyes"));
			TryRefreshHub();
		}
		catch (Exception ex)
		{
			Boot.Log("ResetDefault: " + ex.Message);
		}
	}

	public static void UseBuiltInBridge()
	{
		try
		{
			string text = Path.Combine(KclStore.BaseDir, "PCL", "Pictures");
			Directory.CreateDirectory(text);
			string text2 = Path.Combine(text, "KCL_bridge_wallpaper.png");
			using (Stream stream = typeof(WallpaperPro).Assembly.GetManifestResourceStream("KclGlass.bridgewall.png"))
			{
				if (stream == null)
				{
					KclHub.ShowToast(KclL.T("内置壁纸资源缺失", "Built-in wallpaper missing"), error: true);
					return;
				}
				using FileStream destination = new FileStream(text2, FileMode.Create, FileAccess.Write, FileShare.Read);
				stream.CopyTo(destination);
			}
			StopVideo();
			KclStore.Set("WallpaperMode", "image");
			KclStore.Set("WallpaperPath", text2);
			LoadAndApplyImage(text2);
			KclHub.ShowToast(KclL.T("已切换内置壁纸：林间栈桥", "Built-in wallpaper applied: Bridge"));
			TryRefreshHub();
		}
		catch (Exception ex)
		{
			Boot.Log("UseBuiltInBridge: " + ex.Message);
			KclHub.ShowToast(KclL.T("内置壁纸应用失败：", "Failed: ") + ex.Message, error: true);
		}
	}

	private static void TryRefreshHub()
	{
		try
		{
			if (KclHub.IsOpen)
			{
				KclHub.Open(KclHub.ActiveKey, withAnim: false, rebuild: true);
			}
		}
		catch
		{
		}
	}

	public static void ApplyFitFromSettings()
	{
		try
		{
			Boot.ApplyCustomWallpaperAppearance();
		}
		catch (Exception ex)
		{
			Boot.Log("ApplyFitFromSettings: " + ex.Message);
		}
	}

	public static void ApplyPerformanceMode()
	{
		try
		{
			if (!IsDynamicMode) return;
			bool paused = KclStore.GetBool("PerformanceMode") || KclStore.GetBool("DynamicPaused", false);
			if (paused)
			{
				if (_timer != null) _timer.Stop();
				try { if (_player != null) _player.Pause(); } catch { }
				try { if (_mfVideo != null) _mfVideo.SetPaused(true); } catch { }
				_perfPaused = true;
			}
			else if (_perfPaused)
			{
				_perfPaused = false;
				if (_mfVideo != null)
				{
					try { _mfVideo.SetPaused(false); } catch { }
					return;
				}
				_slowStreak = 0;
				_intervalMs = (_liveKey != null || _gifFrames != null) ? 50.0 : 90.0;
				try { if (_player != null) _player.Play(); } catch { }
				_liveLastAt = DateTime.UtcNow;
				EnsureTimer();
				if (_timer != null)
				{
					_timer.Interval = TimeSpan.FromMilliseconds(_intervalMs);
					_timer.Start();
				}
			}
		}
		catch (Exception ex)
		{
			Boot.Log("ApplyPerformanceMode: " + ex.Message);
		}
	}

	private static void LoadAndApplyImage(string path)
	{
		BitmapSource bmp = null;
		try
		{
			using FileStream streamSource = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
			BitmapImage bitmapImage = new BitmapImage();
			bitmapImage.BeginInit();
			bitmapImage.CacheOption = BitmapCacheOption.OnLoad;
			bitmapImage.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
			bitmapImage.DecodePixelWidth = 2560;
			bitmapImage.StreamSource = streamSource;
			bitmapImage.EndInit();
			bitmapImage.Freeze();
			bmp = bitmapImage;
		}
		catch (Exception ex)
		{
			Boot.Log("LoadAndApplyImage: " + ex.Message);
			throw;
		}
		Boot.ApplyCustomWallpaperImage(bmp, reuseBrush: false);
	}

	private static void StartVideo(string path, bool performanceMode)
	{
		StopVideo();
		try
		{
			Boot.Log("video wallpaper: " + path);
			_videoPath = path;
			_perfPaused = false;
			_slowStreak = 0;
			_intervalMs = 90.0;
			_videoAttached = false;
			if (MfVideoSession.IsSupported)
			{
				bool pausedNow = KclStore.GetBool("PerformanceMode") || performanceMode || KclStore.GetBool("DynamicPaused", false);
				MfVideoSession session = new MfVideoSession(path, pausedNow);
				_mfVideo = session;
				Dispatcher dispatcher = Dispatcher.CurrentDispatcher;
				session.Start(delegate(BitmapSource frame)
				{
					try
					{
						dispatcher.BeginInvoke(DispatcherPriority.Render, new Action(delegate
						{
							if (_mfVideo == session && frame != null)
							{
								Boot.UpdateCustomWallpaperFrame(frame);
							}
						}));
					}
					catch
					{
					}
				}, delegate(string message)
				{
					Boot.Log("MF video failed: " + message);
					dispatcher.BeginInvoke(new Action(delegate
					{
						if (_mfVideo == session)
						{
							KclHub.ShowToast(KclL.T("视频壁纸无法播放，已保留静态首帧", "Video wallpaper failed; using still frame"), error: true);
						}
					}));
				}, delegate
				{
					Boot.Log("MF video: playback loop ended");
				});
				if (pausedNow)
				{
					_perfPaused = true;
					Boot.Log("video wallpaper: MF paused by performance mode");
				}
				else
				{
					Boot.Log("video wallpaper: MF playing");
				}
				return;
			}
			MediaPlayer mp = new MediaPlayer
			{
				IsMuted = true,
				Volume = 0.0,
				ScrubbingEnabled = false
			};
			mp.MediaOpened += delegate
			{
				try
				{
					_videoAttached = true;
					if (mp.NaturalVideoWidth > 0 && mp.NaturalVideoHeight > 0)
					{
						double num = (double)mp.NaturalVideoHeight / (double)mp.NaturalVideoWidth;
						_lastWidth = 480;
						_lastHeight = Math.Max(180, Math.Min(480, (int)Math.Round(480.0 * num)));
					}
					if (RenderFrame(mp))
					{
						if (KclStore.GetBool("PerformanceMode") || performanceMode || KclStore.GetBool("DynamicPaused", false))
						{
							_perfPaused = true;
							mp.Play();
							mp.Pause();
							Boot.Log("video wallpaper: paused by performance mode");
						}
						else
						{
							mp.Play();
							EnsureTimer();
							_timer.Start();
							_lastTickAt = DateTime.UtcNow;
							Boot.Log("video wallpaper: playing " + _lastWidth + "x" + _lastHeight);
						}
					}
				}
				catch (Exception ex2)
				{
					Boot.Log("MediaOpened: " + ex2.Message);
				}
			};
			mp.MediaFailed += delegate(object s, ExceptionEventArgs e)
			{
				Boot.Log("MediaFailed: " + ((e.ErrorException != null) ? e.ErrorException.Message : "unknown"));
				KclHub.ShowToast(KclL.T("视频壁纸无法播放，已保留静态首帧", "Video wallpaper failed; using still frame"), error: true);
				try
				{
					mp.Close();
				}
				catch
				{
				}
			};
			mp.MediaEnded += delegate
			{
				try
				{
					mp.Position = TimeSpan.Zero;
					mp.Play();
				}
				catch
				{
				}
			};
			_player = mp;
			mp.Open(new Uri(path, UriKind.Absolute));
		}
		catch (Exception ex)
		{
			Boot.Log("StartVideo: " + ex.Message);
			KclHub.ShowToast(KclL.T("视频壁纸启动失败：", "Video wallpaper failed: ") + ex.Message, error: true);
		}
	}

	private static void EnsureTimer()
	{
		if (_timer == null)
		{
			_timer = new DispatcherTimer(DispatcherPriority.Render)
			{
				Interval = TimeSpan.FromMilliseconds(_intervalMs)
			};
			_timer.Tick += OnTick;
		}
	}

	private static void OnTick(object sender, EventArgs e)
	{
		try
		{
			if (_perfPaused)
			{
				return;
			}
			DateTime utcNow = DateTime.UtcNow;
			if (_player != null && _videoAttached)
			{
				RenderFrame(_player);
			}
			else if (!string.IsNullOrEmpty(_liveKey))
			{
				_liveElapsed += Math.Max(0.0, Math.Min(0.25, (utcNow - _liveLastAt).TotalSeconds));
				_liveLastAt = utcNow;
				if (!RenderLiveFrame(_liveElapsed)) return;
			}
			else if (_gifFrames != null && _gifFrames.Count > 0)
			{
				RenderGifFrame();
			}
			else
			{
				return;
			}
			double totalMilliseconds = (DateTime.UtcNow - utcNow).TotalMilliseconds;
			if (totalMilliseconds > 170.0)
			{
				_slowStreak++;
				if (_intervalMs < 150.0)
				{
					_intervalMs = Math.Min(150.0, _intervalMs + 15.0);
					if (_timer != null)
					{
						_timer.Interval = TimeSpan.FromMilliseconds(_intervalMs);
					}
				}
				if (_slowStreak >= 5)
				{
					_perfPaused = true;
					if (_timer != null)
					{
						_timer.Stop();
					}
					try
					{
						if (_player != null) _player.Pause();
					}
					catch
					{
					}
					KclHub.ShowToast(KclL.T("动态壁纸性能不足，已暂停为静态帧；可在“性能模式”或托盘开关中恢复", "Dynamic wallpaper paused for performance; resume from Performance mode or tray"));
					Boot.Log("dynamic wallpaper: degraded to still frame (elapsed " + totalMilliseconds.ToString("0") + "ms)");
				}
			}
			else if (totalMilliseconds < 90.0)
			{
				_slowStreak = Math.Max(0, _slowStreak - 1);
			}
		}
		catch (Exception ex)
		{
			Boot.Log("dynamic tick: " + ex.Message);
			_slowStreak++;
		}
	}

	private static bool RenderFrame(MediaPlayer mp)
	{
		try
		{
			int num = Math.Max(160, _lastWidth);
			int num2 = Math.Max(90, _lastHeight);
			DrawingVisual drawingVisual = new DrawingVisual();
			using (DrawingContext drawingContext = drawingVisual.RenderOpen())
			{
				drawingContext.DrawVideo(mp, new Rect(0.0, 0.0, num, num2));
			}
			RenderTargetBitmap renderTargetBitmap = new RenderTargetBitmap(num, num2, 96.0, 96.0, PixelFormats.Pbgra32);
			renderTargetBitmap.Render(drawingVisual);
			renderTargetBitmap.Freeze();
			Boot.UpdateCustomWallpaperFrame(renderTargetBitmap);
			return true;
		}
		catch (Exception ex)
		{
			Boot.Log("RenderFrame: " + ex.Message);
			return false;
		}
	}

	private static void StopVideo()
	{
		try
		{
			if (_timer != null)
			{
				_timer.Stop();
			}
		}
		catch
		{
		}
		try
		{
			if (_mfVideo != null)
			{
				_mfVideo.Stop();
			}
		}
		catch
		{
		}
		_mfVideo = null;
		try
		{
			if (_player != null)
			{
				_player.Stop();
				_player.Close();
			}
		}
		catch
		{
		}
		_player = null;
		_videoAttached = false;
		_perfPaused = false;
		_slowStreak = 0;
		_videoPath = null;
		_liveKey = null;
		_gifFrames = null;
		_gifDelays = null;
		_gifIndex = 0;
	}

	private static void StartGif(string path)
	{
		try
		{
			var decoder = new GifBitmapDecoder(new Uri(path, UriKind.Absolute), BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.OnLoad);
			var frames = new List<BitmapSource>();
			var delays = new List<int>();
			foreach (BitmapFrame frame in decoder.Frames)
			{
				BitmapSource src = frame;
				if (src.CanFreeze) src.Freeze();
				frames.Add(src);
				int delay = 80;
				try
				{
					if (frame.Metadata is BitmapMetadata meta && meta.ContainsQuery("/grctlext/Delay"))
					{
						object q = meta.GetQuery("/grctlext/Delay");
						if (q != null) delay = Convert.ToInt32(q) * 10;
					}
				}
				catch { }
				delays.Add(Math.Max(40, Math.Min(500, delay)));
			}
			if (frames.Count == 0)
			{
				Boot.ResetCustomWallpaper();
				return;
			}
			StartGifFrames(frames, delays);
		}
		catch (Exception ex)
		{
			Boot.Log("StartGif: " + ex.Message);
			try { Boot.ResetCustomWallpaper(); } catch { }
		}
	}

	private static void StartGifFrames(List<BitmapSource> frames, List<int> delays)
	{
		StopVideo();
		try
		{
			Boot.Log("video wallpaper: gif frames=" + frames.Count);
			_gifFrames = frames;
			_gifDelays = delays;
			_gifIndex = 0;
			_gifLastAdvance = DateTime.UtcNow;
			_intervalMs = 45.0;
			RenderGifFrame();
			if (KclStore.GetBool("PerformanceMode") || KclStore.GetBool("DynamicPaused", false))
			{
				_perfPaused = true;
				Boot.Log("video wallpaper: gif paused");
			}
			else
			{
				EnsureTimer();
				if (_timer != null)
				{
					_timer.Interval = TimeSpan.FromMilliseconds(_intervalMs);
					_timer.Start();
				}
				_lastTickAt = DateTime.UtcNow;
			}
		}
		catch (Exception ex)
		{
			Boot.Log("StartGifFrames: " + ex.Message);
		}
	}

	private static void RenderGifFrame()
	{
		if (_gifFrames == null || _gifFrames.Count == 0) return;
		try
		{
			double elapsed = (DateTime.UtcNow - _gifLastAdvance).TotalMilliseconds;
			int delay = (_gifDelays != null && _gifIndex < _gifDelays.Count) ? _gifDelays[_gifIndex] : 80;
			if (elapsed >= delay)
			{
				_gifIndex = (_gifIndex + 1) % _gifFrames.Count;
				_gifLastAdvance = DateTime.UtcNow;
			}
			Boot.UpdateCustomWallpaperFrame(_gifFrames[_gifIndex]);
		}
		catch (Exception ex)
		{
			Boot.Log("RenderGifFrame: " + ex.Message);
		}
	}

	private static void StartLive(string key, bool performanceMode)
	{
		try
		{
			if (!IsBuiltInLiveKey(key)) key = DefaultLiveKey;
			KclStore.Set("LastLivePreset", key);
			string webm = EnsureLiveFile(key, LiveExtension(key));
			if (webm == null)
			{
				Boot.Log("StartLive: missing built-in wallpaper " + key);
				KclHub.ShowToast(KclL.T("动态壁纸资源缺失，请重新安装 KCL PRO", "Built-in wallpaper asset missing"), error: true);
				return;
			}
			// Reference behaviour: loop the bundled WebM with the hardware decoder
			// (Media Foundation VP9 on Windows 10/11), no timeline/JS overhead.
			_liveKey = null;
			Boot.Log("live wallpaper: " + key + " -> " + webm);
			StartVideo(webm, performanceMode);
		}
		catch (Exception ex)
		{
			Boot.Log("StartLive: " + ex.Message);
			KclHub.ShowToast(KclL.T("动态壁纸启动失败：", "Live wallpaper failed: ") + ex.Message, error: true);
		}
	}

	private static bool RenderLiveFrame(double t)
	{
		try
		{
			int w = (int)LiveW;
			int h = (int)LiveH;
			var dv = new DrawingVisual();
			using (DrawingContext dc = dv.RenderOpen())
			{
				switch (_liveKey)
				{
				case "starfield":
					DrawStarfield(dc, w, h, t);
					break;
				case "rain":
					DrawRain(dc, w, h, t);
					break;
				case "sakura":
					DrawSakura(dc, w, h, t);
					break;
				default:
					DrawAurora(dc, w, h, t);
					break;
				}
			}
			var rtb = new RenderTargetBitmap(w, h, 96.0, 96.0, PixelFormats.Pbgra32);
			rtb.Render(dv);
			rtb.Freeze();
			Boot.UpdateCustomWallpaperFrame(rtb);
			return true;
		}
		catch (Exception ex)
		{
			Boot.Log("RenderLiveFrame: " + ex.Message);
			return false;
		}
	}

	private static Color C(byte r, byte g, byte b, byte a = 255)
	{
		return Color.FromArgb(a, r, g, b);
	}

	private static LinearGradientBrush Grad(double angle, params (double pos, Color col)[] stops)
	{
		var b = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) };
		if (Math.Abs(angle - 90.0) > 0.1)
		{
			double rad = angle * Math.PI / 180.0;
			b.StartPoint = new Point(0, 0);
			b.EndPoint = new Point(Math.Cos(rad), Math.Sin(rad));
		}
		foreach (var s in stops) b.GradientStops.Add(new GradientStop(s.col, s.pos));
		b.Freeze();
		return b;
	}

	private static void DrawStars(DrawingContext dc, int w, int h, double t, int count, double drift = 0.0)
	{
		for (int i = 0; i < Math.Min(count, StarX.Length); i++)
		{
			double x = StarX[i] + drift * t * StarSp[i] * 2.0;
			x = ((x % w) + w) % w;
			double a = 0.35 + 0.65 * (0.5 + 0.5 * Math.Sin(t * StarSp[i] * 1.4 + StarPh[i]));
			var br = new SolidColorBrush(Color.FromArgb((byte)(a * 235.0), 255, 246, 220));
			dc.DrawEllipse(br, null, new Point(x, StarY[i]), StarR[i], StarR[i]);
		}
	}

	private static void DrawAurora(DrawingContext dc, int w, int h, double t)
	{
		dc.DrawRectangle(Grad(90, (0.0, C(5, 13, 28)), (0.55, C(15, 47, 66)), (1.0, C(24, 72, 82))), null, new Rect(0, 0, w, h));
		DrawStars(dc, w, h, t, 110);
		Color[] ribbonColors = new Color[4]
		{
			C(76, 255, 178),
			C(90, 210, 255),
			C(168, 139, 255),
			C(255, 145, 214)
		};
		for (int band = 0; band < 4; band++)
		{
			double baseY = h * 0.25 + band * h * 0.055;
			var geo = new StreamGeometry();
			using (StreamGeometryContext gc = geo.Open())
			{
				int seg = 28;
				for (int i = 0; i <= seg; i++)
				{
					double x = i * w / (double)seg;
					double y = baseY + Math.Sin(i * 0.42 + t * (0.65 + band * 0.12) + band * 1.7) * 24.0 + Math.Sin(i * 0.16 - t * 0.42) * 13.0;
					if (i == 0) gc.BeginFigure(new Point(x, y), isFilled: true, isClosed: true);
					else gc.LineTo(new Point(x, y), isStroked: true, isSmoothJoin: true);
				}
				for (int j = seg; j >= 0; j--)
				{
					double x = j * w / (double)seg;
					double y = baseY + 62.0 + Math.Sin(j * 0.31 + t * (0.5 + band * 0.1) + band) * 18.0 + Math.Sin(j * 0.13 + t * 0.68) * 10.0;
					gc.LineTo(new Point(x, y), isStroked: true, isSmoothJoin: true);
				}
			}
			geo.Freeze();
			Color c = ribbonColors[band];
			var gb = Grad(90, (0.0, Color.FromArgb(105, c.R, c.G, c.B)), (0.6, Color.FromArgb(36, c.R, c.G, c.B)), (1.0, Color.FromArgb(0, c.R, c.G, c.B)));
			dc.DrawGeometry(gb, null, geo);
		}
		var ridge = new StreamGeometry();
		using (StreamGeometryContext rc = ridge.Open())
		{
			rc.BeginFigure(new Point(0, h * 0.82), true, true);
			double[] peaks = new double[13]
			{
				0.82, 0.72, 0.78, 0.66, 0.77, 0.60, 0.71, 0.55, 0.70, 0.62, 0.75, 0.68, 0.80
			};
			for (int k = 0; k < peaks.Length; k++) rc.LineTo(new Point(k * w / (double)(peaks.Length - 1), h * peaks[k]), true, false);
			rc.LineTo(new Point(w, h), true, false);
			rc.LineTo(new Point(0, h), true, false);
		}
		ridge.Freeze();
		dc.DrawGeometry(new SolidColorBrush(C(6, 17, 26)), null, ridge);
		var front = new StreamGeometry();
		using (StreamGeometryContext fc = front.Open())
		{
			fc.BeginFigure(new Point(0, h * 0.90), true, true);
			double[] peaks2 = new double[10]
			{
				0.90, 0.84, 0.88, 0.80, 0.87, 0.82, 0.89, 0.86, 0.92, 0.89
			};
			for (int k = 0; k < peaks2.Length; k++) fc.LineTo(new Point(k * w / (double)(peaks2.Length - 1), h * peaks2[k]), true, false);
			fc.LineTo(new Point(w, h), true, false);
			fc.LineTo(new Point(0, h), true, false);
		}
		front.Freeze();
		dc.DrawGeometry(new SolidColorBrush(C(3, 9, 15)), null, front);
	}

	private static void DrawStarfield(DrawingContext dc, int w, int h, double t)
	{
		dc.DrawRectangle(Grad(55, (0.0, C(5, 8, 24)), (0.55, C(22, 20, 58)), (1.0, C(52, 32, 86))), null, new Rect(0, 0, w, h));
		var neb = new RadialGradientBrush(C(86, 74, 200, 95), C(0, 0, 0, 0));
		dc.DrawEllipse(neb, null, new Point(w * 0.66, h * 0.36), w * 0.36, h * 0.30);
		var neb2 = new RadialGradientBrush(C(70, 40, 172, 150), C(0, 0, 0, 0));
		dc.DrawEllipse(neb2, null, new Point(w * 0.22, h * 0.64), w * 0.28, h * 0.22);
		DrawStars(dc, w, h, t, 140, drift: 4.5);
		double cycle = t % 4.8;
		if (cycle < 0.9)
		{
			double p = cycle / 0.9;
			double sx = w * (0.80 - p * 0.35);
			double sy = h * (0.12 + p * 0.30);
			var pen = new Pen(new SolidColorBrush(Color.FromArgb((byte)(180.0 * Math.Sin(Math.PI * p)), 255, 248, 220)), 1.8);
			dc.DrawLine(pen, new Point(sx, sy), new Point(sx - 34.0, sy + 16.0));
		}
	}

	private static void DrawRain(DrawingContext dc, int w, int h, double t)
	{
		dc.DrawRectangle(Grad(90, (0.0, C(7, 11, 22)), (0.55, C(14, 24, 46)), (1.0, C(23, 31, 56))), null, new Rect(0, 0, w, h));
		for (int i = 0; i < BokehX.Length; i++)
		{
			double pulse = 0.72 + 0.28 * Math.Sin(t * (0.5 + i * 0.09) + i * 1.7);
			Color c = BokehC[i];
			var rb = new RadialGradientBrush(Color.FromArgb((byte)(72.0 * pulse), c.R, c.G, c.B), Color.FromArgb(0, c.R, c.G, c.B));
			dc.DrawEllipse(rb, null, new Point(BokehX[i], BokehY[i]), BokehR[i], BokehR[i]);
		}
		dc.DrawRectangle(new LinearGradientBrush(Color.FromArgb(0, 80, 140, 220), Color.FromArgb(55, 80, 140, 220), 90), null, new Rect(0, h * 0.72, w, h * 0.28));
		var pen = new Pen(new SolidColorBrush(C(150, 190, 235, 88)), 1.2);
		for (int j = 0; j < RainX.Length; j++)
		{
			double y = (RainPh[j] + t * RainSp[j]) % (h + 50.0) - 25.0;
			double x = RainX[j] - y * 0.18;
			dc.DrawLine(pen, new Point(x, y), new Point(x - RainLen[j] * 0.18, y + RainLen[j]));
		}
	}

	private static void DrawSakura(DrawingContext dc, int w, int h, double t)
	{
		dc.DrawRectangle(Grad(90, (0.0, C(46, 26, 66)), (0.5, C(126, 66, 104)), (0.82, C(232, 145, 134)), (1.0, C(249, 189, 150))), null, new Rect(0, 0, w, h));
		var sun = new RadialGradientBrush(C(255, 244, 206, 235), C(255, 198, 132, 0));
		dc.DrawEllipse(sun, null, new Point(w * 0.72, h * 0.55), 110.0, 110.0);
		var sunCore = new SolidColorBrush(C(255, 247, 224, 240));
		dc.DrawEllipse(sunCore, null, new Point(w * 0.72, h * 0.55), 31.0, 31.0);
		var hill = new StreamGeometry();
		using (StreamGeometryContext hc = hill.Open())
		{
			hc.BeginFigure(new Point(0, h * 0.82), true, true);
			for (int i = 0; i <= 10; i++)
			{
				double x = i * w / 10.0;
				double y = h * 0.80 + Math.Sin(i * 0.9) * 16.0 + i * 1.6;
				hc.LineTo(new Point(x, y), true, true);
			}
			hc.LineTo(new Point(w, h), true, false);
			hc.LineTo(new Point(0, h), true, false);
		}
		hill.Freeze();
		dc.DrawGeometry(new SolidColorBrush(C(60, 32, 72)), null, hill);
		for (int k = 0; k < PetalX.Length; k++)
		{
			double x = (PetalX[k] + t * PetalSp[k] * 26.0 + Math.Sin(t * 1.1 + PetalPh[k]) * 26.0) % (w + 30.0) - 15.0;
			double y = (PetalY[k] + t * PetalSp[k] * 17.0) % (h + 30.0) - 15.0;
			double ang = PetalRot[k] + t * 80.0 * PetalSp[k];
			double s = PetalSize[k];
			var br = new SolidColorBrush(Color.FromArgb((byte)(180 + 50 * Math.Sin(t * PetalSp[k] + PetalPh[k])), 255, 196, 218));
			dc.PushTransform(new RotateTransform(ang, x, y));
			dc.DrawEllipse(br, null, new Point(x, y), s, s * 0.52);
			dc.Pop();
		}
	}

	private static string ReadSystemWallpaperPath()
	{
		try
		{
			using RegistryKey registryKey = Registry.CurrentUser.OpenSubKey("Control Panel\\Desktop");
			string text = ((registryKey != null) ? (registryKey.GetValue("WallPaper") as string) : null);
			if (!string.IsNullOrEmpty(text) && File.Exists(text))
			{
				return text;
			}
		}
		catch
		{
		}
		try
		{
			string path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Microsoft\\Windows\\Themes");
			string[] array = new string[2] { "TranscodedWallpaper", "TranscodedWallpaper.jpg" };
			foreach (string path2 in array)
			{
				string text2 = Path.Combine(path, path2);
				if (File.Exists(text2))
				{
					return text2;
				}
			}
		}
		catch
		{
		}
		return null;
	}
}
