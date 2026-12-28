using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows;

namespace KclGlass;

internal enum AutoUpdatePhase
{
	Idle,
	Checking,
	Downloading,
	Ready
}

/// <summary>
/// GitHub release auto-updater for KCL PRO.
/// Checks the latest release manifest, asks the user before downloading, reports
/// percentage progress to the bottom-left update button, verifies SHA-256, then
/// starts KCLProUpdater.exe which waits for the launcher to exit and applies the
/// update over the install directory while preserving user settings.
/// </summary>
internal static class KclAutoUpdate
{
	private const string Owner = "KAZE17-NL";
	private const string Repo = "KCLPro";

	private const string BetaManifestUrl = "https://raw.githubusercontent.com/" + Owner + "/" + Repo + "/main/update/manifest-beta.json";

	private static string[] GetManifestUrls()
	{
		string stable = "https://github.com/" + Owner + "/" + Repo + "/releases/latest/download/manifest.json";
		string main = "https://raw.githubusercontent.com/" + Owner + "/" + Repo + "/main/update/manifest.json";
		bool beta = false;
		try { beta = KclStore.GetBool("UpdateBeta", false); } catch { }
		if (beta)
		{
			// 测试通道优先读取 beta 清单（可能指向预发布版本），没有时自动回落稳定清单
			return new string[] { BetaManifestUrl, stable, main };
		}
		return new string[] { stable, main };
	}

	public static bool IsBetaChannel
	{
		get { try { return KclStore.GetBool("UpdateBeta", false); } catch { return false; } }
	}

	public static string LatestBackupDir()
	{
		try
		{
			string root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "KCLPro", "backup");
			if (!Directory.Exists(root)) return "";
			string[] dirs = Directory.GetDirectories(root);
			Array.Sort(dirs, StringComparer.OrdinalIgnoreCase);
			for (int i = dirs.Length - 1; i >= 0; i--)
			{
				if (File.Exists(Path.Combine(dirs[i], "KclGlass.dll"))) return dirs[i];
			}
		}
		catch { }
		return "";
	}

	public static bool RequestRollback()
	{
		try
		{
			string backup = LatestBackupDir();
			if (string.IsNullOrEmpty(backup))
			{
				Toast("没有可用的更新备份，无法回滚", true);
				return false;
			}
			string dir = UpdateDir;
			string updater = EnsureUpdaterExe(dir);
			if (string.IsNullOrEmpty(updater))
			{
				Toast("无法启动回滚程序", true);
				return false;
			}
			string baseDir = AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\');
			string exe = Path.Combine(baseDir, "Klain Craft Launcher.exe");
			if (!File.Exists(exe)) exe = Process.GetCurrentProcess().MainModule.FileName;
			int pid = Process.GetCurrentProcess().Id;
			string args = "--pid " + pid
				+ " --rollback \"" + backup + "\""
				+ " --dir \"" + baseDir + "\""
				+ " --exe \"" + exe + "\""
				+ " --restart 1";
			ProcessStartInfo psi = new ProcessStartInfo(updater, args)
			{
				UseShellExecute = false,
				CreateNoWindow = true,
				WindowStyle = ProcessWindowStyle.Hidden,
				WorkingDirectory = dir
			};
			Process.Start(psi);
			Log("rollback updater started backup=" + backup);
			Toast("回滚已准备完成：关闭启动器后将恢复到备份版本并自动重启");
			return true;
		}
		catch (Exception ex)
		{
			Log("rollback start failed: " + ex.Message);
			Toast("回滚启动失败：" + ex.Message, true);
			return false;
		}
	}

	public static string NormalizeVersion(string s)
	{
		if (string.IsNullOrEmpty(s)) return "";
		string t = s.Trim().TrimStart('v', 'V');
		StringBuilder sb = new StringBuilder();
		foreach (char c in t)
		{
			if (char.IsDigit(c) || c == '.') sb.Append(c);
		}
		return sb.ToString().Trim('.');
	}

	private static readonly object Sync = new object();
	private static int _started;
	private static int _busy;
	private static AutoUpdatePhase _phase = AutoUpdatePhase.Idle;
	private static int _progress;
	private static string _offeredVersion = "";

	public static event Action Changed;

	public static AutoUpdatePhase Phase
	{
		get { lock (Sync) { return _phase; } }
	}

	public static int Progress
	{
		get { lock (Sync) { return _progress; } }
	}

	public static string UpdateDir
	{
		get
		{
			string root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "KCLPro", "updates");
			try { Directory.CreateDirectory(root); } catch { }
			return root;
		}
	}

	public static string GetButtonLabel()
	{
		AutoUpdatePhase phase;
		int progress;
		lock (Sync)
		{
			phase = _phase;
			progress = _progress;
		}
		switch (phase)
		{
			case AutoUpdatePhase.Checking:
				return KclL.T("检查更新中…", "Checking…");
			case AutoUpdatePhase.Downloading:
				return KclL.T("下载中 ", "Downloading ") + progress + "%";
			case AutoUpdatePhase.Ready:
				return KclL.T("下载完成 100%", "Downloaded 100%");
			default:
				return KclL.T("检查更新", "Check for Updates");
		}
	}

	public static void Start()
	{
		if (Interlocked.Exchange(ref _started, 1) != 0)
		{
			return;
		}
		Thread t = new Thread(delegate()
		{
			try
			{
				Thread.Sleep(3500);
				if (!TryEnterBusy())
				{
					return;
				}
				SetPhase(AutoUpdatePhase.Checking, 0);
				try
				{
					CheckInternal(false);
				}
				catch (Exception ex)
				{
					Log("auto check: " + ex.Message);
				}
				finally
				{
					AutoUpdatePhase phase = Phase;
					if (phase == AutoUpdatePhase.Checking || phase == AutoUpdatePhase.Downloading)
					{
						SetPhase(AutoUpdatePhase.Idle, 0);
					}
					ExitBusy();
				}
			}
			catch (Exception ex)
			{
				Log("auto check: " + ex.Message);
			}
		});
		t.IsBackground = true;
		t.Name = "KclAutoUpdate";
		t.Start();
	}

	public static void CheckNow()
	{
		AutoUpdatePhase phase = Phase;
		if (phase == AutoUpdatePhase.Checking)
		{
			Toast("正在检查更新，请稍候…");
			return;
		}
		if (phase == AutoUpdatePhase.Downloading)
		{
			Toast("正在下载新版本 " + Progress + "%…");
			return;
		}
		if (phase == AutoUpdatePhase.Ready)
		{
			Toast("新版本已下载完成，关闭启动器后会自动更新");
			return;
		}
		if (!TryEnterBusy())
		{
			Toast("正在检查更新，请稍候…");
			return;
		}
		SetPhase(AutoUpdatePhase.Checking, 0);
		Thread t = new Thread(delegate()
		{
			try
			{
				CheckInternal(true);
			}
			catch (Exception ex)
			{
				Log("manual check: " + ex.Message);
				SetPhase(AutoUpdatePhase.Idle, 0);
				Toast("检查更新失败：" + ex.Message, true);
			}
			finally
			{
				AutoUpdatePhase currentPhase = Phase;
				if (currentPhase == AutoUpdatePhase.Checking || currentPhase == AutoUpdatePhase.Downloading)
				{
					SetPhase(AutoUpdatePhase.Idle, 0);
				}
				ExitBusy();
			}
		});
		t.IsBackground = true;
		t.Name = "KclAutoUpdateManual";
		t.Start();
	}

	private static bool TryEnterBusy()
	{
		return Interlocked.Exchange(ref _busy, 1) == 0;
	}

	private static void ExitBusy()
	{
		Interlocked.Exchange(ref _busy, 0);
	}

	private static void SetPhase(AutoUpdatePhase phase, int progress)
	{
		lock (Sync)
		{
			_phase = phase;
			_progress = progress;
		}
		NotifyChanged();
	}

	private static void SetProgress(int percent)
	{
		if (percent < 0) percent = 0;
		if (percent > 99) percent = 99;
		lock (Sync)
		{
			if (_phase != AutoUpdatePhase.Downloading || percent <= _progress)
			{
				return;
			}
			_progress = percent;
		}
		NotifyChanged();
	}

	private static void NotifyChanged()
	{
		Action handler = Changed;
		if (handler == null) return;
		try
		{
			Application app = Application.Current;
			if (app != null && app.Dispatcher != null && !app.Dispatcher.CheckAccess())
			{
				app.Dispatcher.BeginInvoke(new Action(delegate()
				{
					try { handler(); }
					catch { }
				}));
				return;
			}
			handler();
		}
		catch
		{
		}
	}

	private static void CheckInternal(bool manual)
	{
		string remoteVer;
		string versionText;
		string payloadUrl;
		string sha;
		string notes;
		long totalSize;
		string current = KclProTools.VersionText;
		try
		{
			string json = null;
			string lastErr = null;
			string[] urls = GetManifestUrls();
			string testManifest = Environment.GetEnvironmentVariable("KCLPRO_UPDATE_MANIFEST");
			if (!string.IsNullOrWhiteSpace(testManifest))
			{
				urls = new string[1] { testManifest.Trim() };
			}
			for (int i = 0; i < urls.Length; i++)
			{
				try
				{
					string u = urls[i];
					u += (u.IndexOf('?') >= 0 ? "&" : "?") + "t=" + DateTime.UtcNow.Ticks;
					json = HttpGetString(u, 15000);
					if (!string.IsNullOrEmpty(json) && json.IndexOf("\"version\"", StringComparison.OrdinalIgnoreCase) >= 0)
					{
						lastErr = null;
						break;
					}
					lastErr = "manifest empty";
				}
				catch (Exception ex)
				{
					lastErr = ex.Message;
					Log("manifest source failed: " + ex.Message);
				}
			}
			if (string.IsNullOrEmpty(json))
			{
				throw new Exception(string.IsNullOrEmpty(lastErr) ? "无法连接 GitHub" : lastErr);
			}
			Dictionary<string, object> manifest = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(json);
			remoteVer = GetString(manifest, "version");
			versionText = GetString(manifest, "versionText");
			if (string.IsNullOrEmpty(versionText))
			{
				versionText = remoteVer.StartsWith("V", StringComparison.OrdinalIgnoreCase) ? remoteVer : ("V" + remoteVer);
			}
			if (string.IsNullOrEmpty(remoteVer))
			{
				throw new Exception("更新清单缺少 version");
			}
			if (!IsNewer(remoteVer, current))
			{
				Log("up to date current=" + current + " remote=" + remoteVer);
				SetPhase(AutoUpdatePhase.Idle, 0);
				if (manual)
				{
					Toast("当前已是最新版本 " + current + "（GitHub 已是最新）");
				}
				return;
			}
			// 自动检查时尊重「跳过此版本」；手动检查仍提示，用户可在弹窗再次跳过
			try
			{
				string skipped = KclStore.GetString("SkippedUpdateVersion", "");
				if (!manual && !string.IsNullOrEmpty(skipped) &&
					(NormalizeVersion(skipped) == NormalizeVersion(remoteVer) || NormalizeVersion(skipped) == NormalizeVersion(versionText)))
				{
					Log("update skipped by user: " + versionText);
					SetPhase(AutoUpdatePhase.Idle, 0);
					return;
				}
			}
			catch { }
			payloadUrl = GetString(manifest, "payloadUrl");
			sha = GetString(manifest, "payloadSha256");
			notes = GetString(manifest, "notes");
			totalSize = 0L;
			long.TryParse(GetString(manifest, "payloadSize"), NumberStyles.Integer, CultureInfo.InvariantCulture, out totalSize);
			if (payloadUrl.Length == 0)
			{
				throw new Exception("更新清单缺少 payloadUrl");
			}
		}
		catch (Exception ex)
		{
			Log("check failed: " + ex.Message);
			SetPhase(AutoUpdatePhase.Idle, 0);
			if (manual)
			{
				Toast("检查更新失败：" + ex.Message, true);
			}
			return;
		}

		// 发现新版本：先弹窗询问用户，绝不自动开始下载。
		lock (Sync) { _offeredVersion = versionText; }
		Log("update available current=" + current + " remote=" + remoteVer + " (" + versionText + ")");
		bool accepted = false;
		try
		{
			accepted = KclHub.PromptUpdateDownload(versionText, current, notes);
		}
		catch (Exception ex)
		{
			Log("update prompt failed: " + ex.Message);
			accepted = false;
		}
		if (!accepted)
		{
			Log("update declined " + versionText);
			SetPhase(AutoUpdatePhase.Idle, 0);
			return;
		}
		Log("update accepted " + versionText + ", starting download");

		try
		{
			string dir = UpdateDir;
			string versionSafe = Regex.Replace(remoteVer, "[^0-9A-Za-z._-]", "_");
			string zipPath = Path.Combine(dir, "KCLPro_payload_" + versionSafe + ".zip");
			string shaPath = zipPath + ".sha256";
			bool haveZip = false;
			if (File.Exists(zipPath))
			{
				try
				{
					string actual = Sha256File(zipPath);
					string saved = File.Exists(shaPath) ? File.ReadAllText(shaPath).Trim() : sha;
					if (actual.Equals(sha, StringComparison.OrdinalIgnoreCase) || (sha.Length == 0 && actual.Equals(saved, StringComparison.OrdinalIgnoreCase)))
					{
						haveZip = true;
						Log("reuse downloaded payload " + zipPath);
					}
					else
					{
						Log("cached payload hash mismatch, re-downloading");
						try { File.Delete(zipPath); } catch { }
					}
				}
				catch { }
			}
			if (!haveZip)
			{
				string part = zipPath + ".part";
				Log("downloading payload " + payloadUrl + " -> " + zipPath);
				SetPhase(AutoUpdatePhase.Downloading, 0);
				DownloadFile(payloadUrl, part, totalSize, delegate(long read, long total)
				{
					long size = total > 0 ? total : totalSize;
					if (size > 0)
					{
						int pct = (int)Math.Floor(read * 100.0 / size);
						SetProgress(pct);
					}
				});
				if (sha.Length > 0)
				{
					string actual = Sha256File(part);
					if (!actual.Equals(sha, StringComparison.OrdinalIgnoreCase))
					{
						try { File.Delete(part); } catch { }
						throw new Exception("下载文件校验失败（SHA-256 不匹配）");
					}
				}
				if (File.Exists(zipPath)) File.Delete(zipPath);
				File.Move(part, zipPath);
				try { File.WriteAllText(shaPath, sha ?? "", Encoding.UTF8); } catch { }
				Log("payload downloaded and verified: " + zipPath + " " + new FileInfo(zipPath).Length + " bytes");
			}

			string updater = EnsureUpdaterExe(dir);
			if (string.IsNullOrEmpty(updater))
			{
				throw new Exception("无法释放更新程序");
			}

			string baseDir = AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\');
			string exe = Path.Combine(baseDir, "Klain Craft Launcher.exe");
			if (!File.Exists(exe))
			{
				exe = Process.GetCurrentProcess().MainModule.FileName;
			}
			string marker = Path.Combine(dir, "pending.txt");
			try
			{
				File.WriteAllText(marker, remoteVer + "\r\n" + zipPath + "\r\n" + (sha ?? ""), Encoding.UTF8);
			}
			catch { }

			int pid = Process.GetCurrentProcess().Id;
			string args = "--pid " + pid
				+ " --payload \"" + zipPath + "\""
				+ " --sha256 " + QuoteArg(sha ?? "")
				+ " --dir \"" + baseDir + "\""
				+ " --exe \"" + exe + "\""
				+ " --marker \"" + marker + "\"";
			ProcessStartInfo psi = new ProcessStartInfo(updater, args)
			{
				UseShellExecute = false,
				CreateNoWindow = true,
				WindowStyle = ProcessWindowStyle.Hidden,
				WorkingDirectory = dir
			};
			Process.Start(psi);
			SetPhase(AutoUpdatePhase.Ready, 100);
			Log("updater started for " + versionText + " (waiting for pid " + pid + ")");
			Toast("新版本 " + versionText + " 已下载完成，关闭启动器后会自动更新");
		}
		catch (Exception ex)
		{
			Log("update download failed: " + ex.Message);
			SetPhase(AutoUpdatePhase.Idle, 0);
			Toast("更新下载失败：" + ex.Message, true);
		}
	}

	private static string EnsureUpdaterExe(string dir)
	{
		try
		{
			string path = Path.Combine(dir, "KCLProUpdater.exe");
			byte[] bytes = null;
			using (Stream s = typeof(KclAutoUpdate).Assembly.GetManifestResourceStream("KclGlass.updater.exe"))
			{
				if (s != null)
				{
					using (MemoryStream ms = new MemoryStream())
					{
						s.CopyTo(ms);
						bytes = ms.ToArray();
					}
				}
			}
			if (bytes != null && bytes.Length > 1024)
			{
				bool write = true;
				if (File.Exists(path))
				{
					try
					{
						FileInfo fi = new FileInfo(path);
						write = fi.Length != bytes.Length;
					}
					catch { }
				}
				if (write)
				{
					File.WriteAllBytes(path, bytes);
				}
				return path;
			}
			if (File.Exists(path)) return path;
			// Fallback: a copy shipped beside the launcher.
			string beside = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "KCLProUpdater.exe");
			if (File.Exists(beside)) return beside;
		}
		catch (Exception ex)
		{
			Log("ensure updater: " + ex.Message);
		}
		return null;
	}

	private static string QuoteArg(string s)
	{
		return "\"" + (s ?? "").Replace("\"", "\\\"") + "\"";
	}

	private static string GetString(Dictionary<string, object> d, string key)
	{
		if (d == null) return "";
		object v;
		if (!d.TryGetValue(key, out v) || v == null) return "";
		return Convert.ToString(v, CultureInfo.InvariantCulture) ?? "";
	}

	private static bool IsNewer(string remote, string current)
	{
		int[] a = ParseVersion(remote);
		int[] b = ParseVersion(current);
		int len = Math.Max(a.Length, b.Length);
		for (int i = 0; i < len; i++)
		{
			int x = i < a.Length ? a[i] : 0;
			int y = i < b.Length ? b[i] : 0;
			if (x > y) return true;
			if (x < y) return false;
		}
		return false;
	}

	private static int[] ParseVersion(string s)
	{
		List<int> parts = new List<int>();
		if (!string.IsNullOrEmpty(s))
		{
			MatchCollection mc = Regex.Matches(s, "\\d+");
			for (int i = 0; i < mc.Count && i < 4; i++)
			{
				int n;
				int.TryParse(mc[i].Value, out n);
				parts.Add(n);
			}
		}
		if (parts.Count == 0) parts.Add(0);
		return parts.ToArray();
	}

	private static string HttpGetString(string url, int timeoutMs)
	{
		// Prefer Windows built-in curl for the same redirect/proxy reliability as the payload download.
		try
		{
			string curl = Path.Combine(Environment.SystemDirectory, "curl.exe");
			if (!File.Exists(curl)) curl = "curl.exe";
			int maxSec = Math.Max(8, timeoutMs / 1000);
			string args = "--ssl-no-revoke -L --fail --silent --show-error --http1.1 --connect-timeout 8 --speed-limit 1024 --speed-time 8 --retry 3 --retry-delay 2 --retry-all-errors --max-time " + maxSec + " \"" + url.Replace("\"", "%22") + "\"";
			ProcessStartInfo psi = new ProcessStartInfo(curl, args)
			{
				UseShellExecute = false,
				CreateNoWindow = true,
				RedirectStandardOutput = true,
				RedirectStandardError = false,
				StandardOutputEncoding = Encoding.UTF8
			};
			using (Process p = Process.Start(psi))
			{
				string text = p.StandardOutput.ReadToEnd();
				p.WaitForExit();
				if (p.ExitCode == 0 && !string.IsNullOrEmpty(text))
				{
					return text;
				}
				Log("curl manifest fetch failed exit=" + p.ExitCode);
			}
		}
		catch (Exception ex)
		{
			Log("curl manifest fetch unavailable: " + ex.Message);
		}

		ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
		HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
		req.UserAgent = "KCLPro-AutoUpdate/" + KclProTools.VersionText + " (" + Owner + "/" + Repo + ")";
		req.Timeout = timeoutMs;
		req.ReadWriteTimeout = timeoutMs;
		req.AllowAutoRedirect = true;
		req.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
		using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
		using (Stream stream = resp.GetResponseStream())
		using (StreamReader sr = new StreamReader(stream, Encoding.UTF8))
		{
			return sr.ReadToEnd();
		}
	}

	private static void DownloadFile(string url, string dest, long expectedTotal, Action<long, long> progress)
	{
		string parent = Path.GetDirectoryName(dest);
		if (!string.IsNullOrEmpty(parent)) Directory.CreateDirectory(parent);

		bool pumpStop = false;
		Thread pump = null;
		if (progress != null)
		{
			try { progress(0, expectedTotal); } catch { }
			pump = new Thread(delegate()
			{
				while (!pumpStop)
				{
					try
					{
						long len = File.Exists(dest) ? new FileInfo(dest).Length : 0L;
						progress(len, expectedTotal > 0 ? expectedTotal : len);
					}
					catch { }
					Thread.Sleep(160);
				}
			});
			pump.IsBackground = true;
			pump.Name = "KclUpdateProgress";
			pump.Start();
		}

		try
		{
			// 1) Use Windows built-in curl with our own attempt loop. Each attempt has a
			// hard max-time so a stalled GitHub release-assets redirect is abandoned and
			// retried quickly; -C - resumes partial data if the CDN is slow.
			string curl = Path.Combine(Environment.SystemDirectory, "curl.exe");
			if (!File.Exists(curl)) curl = "curl.exe";
			int attempts = 12;
			string lastErr = "";
			bool curlAvailable = true;
			for (int i = 1; i <= attempts; i++)
			{
				try
				{
					bool resume = File.Exists(dest) && new FileInfo(dest).Length > 0;
					string args = "--ssl-no-revoke -L --fail --silent --show-error --http1.1 --connect-timeout 15 --speed-limit 10240 --speed-time 15 --max-time 35"
						+ (resume ? " -C -" : "")
						+ " -o \"" + dest + "\" \"" + url.Replace("\"", "%22") + "\"";
					ProcessStartInfo psi = new ProcessStartInfo(curl, args)
					{
						UseShellExecute = false,
						CreateNoWindow = true,
						RedirectStandardError = true,
						RedirectStandardOutput = true
					};
					using (Process p = Process.Start(psi))
					{
						string err = p.StandardError.ReadToEnd();
						p.WaitForExit();
						long len = File.Exists(dest) ? new FileInfo(dest).Length : 0;
						bool maybeComplete = p.ExitCode == 0 || p.ExitCode == 33 || (p.ExitCode == 22 && err != null && err.IndexOf("416", StringComparison.Ordinal) >= 0);
						if (maybeComplete && len > 0)
						{
							Log("curl download ok " + len + " bytes (attempt " + i + "/" + attempts + ")");
							return;
						}
						lastErr = "exit=" + p.ExitCode + " " + (err ?? "").Trim();
						Log("curl attempt " + i + "/" + attempts + " failed: " + lastErr);
					}
				}
				catch (Exception ex)
				{
					curlAvailable = false;
					lastErr = ex.Message;
					Log("curl download unavailable: " + ex.Message);
					break;
				}
				Thread.Sleep(2000);
			}
			if (curlAvailable)
			{
				throw new Exception("后台下载失败（已重试 " + attempts + " 次）: " + lastErr);
			}

			// 2) Fallback when curl.exe is unavailable: .NET Framework HttpWebRequest.
			ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
			HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
			req.UserAgent = "KCLPro-AutoUpdate/" + KclProTools.VersionText + " (" + Owner + "/" + Repo + ")";
			req.Timeout = 60000;
			req.ReadWriteTimeout = 120000;
			req.AllowAutoRedirect = true;
			req.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
			using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
			using (Stream input = resp.GetResponseStream())
			using (FileStream output = new FileStream(dest, FileMode.Create, FileAccess.Write, FileShare.None))
			{
				byte[] buffer = new byte[131072];
				long total = resp.ContentLength > 0 ? resp.ContentLength : expectedTotal;
				long read = 0;
				int n;
				while ((n = input.Read(buffer, 0, buffer.Length)) > 0)
				{
					output.Write(buffer, 0, n);
					read += n;
					if (progress != null) progress(read, total);
				}
			}
		}
		finally
		{
			pumpStop = true;
			if (pump != null)
			{
				try { pump.Join(500); } catch { }
			}
		}
	}

	private static string Sha256File(string path)
	{
		using (SHA256 sha = SHA256.Create())
		using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
		{
			byte[] hash = sha.ComputeHash(fs);
			StringBuilder sb = new StringBuilder(hash.Length * 2);
			for (int i = 0; i < hash.Length; i++)
			{
				sb.Append(hash[i].ToString("x2"));
			}
			return sb.ToString();
		}
	}

	private static void Toast(string message, bool error = false)
	{
		try
		{
			Application app = Application.Current;
			if (app == null) return;
			app.Dispatcher.BeginInvoke(new Action(delegate()
			{
				try
				{
					KclHub.ShowToast(message, error);
				}
				catch (Exception ex)
				{
					Log("toast: " + ex.Message);
				}
			}));
		}
		catch { }
	}

	internal static void Log(string message)
	{
		try
		{
			string dir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "PCL");
			Directory.CreateDirectory(dir);
			File.AppendAllText(Path.Combine(dir, "KclUpdate.log"), DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff") + "  " + message + "\r\n", Encoding.UTF8);
		}
		catch { }
	}
}