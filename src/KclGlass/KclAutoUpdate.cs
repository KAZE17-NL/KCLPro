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

/// <summary>
/// GitHub release auto-updater for KCL PRO.
/// Checks https://github.com/KAZE17-NL/KCLPro latest release manifest in the
/// background on launch, downloads the new payload zip if needed, verifies its
/// SHA-256, then starts KCLProUpdater.exe which waits for the launcher to exit
/// and applies the update over the install directory.
/// </summary>
internal static class KclAutoUpdate
{
	private const string Owner = "KAZE17-NL";
	private const string Repo = "KCLPro";

	private static readonly string[] ManifestUrls = new string[2]
	{
		"https://github.com/" + Owner + "/" + Repo + "/releases/latest/download/manifest.json",
		"https://raw.githubusercontent.com/" + Owner + "/" + Repo + "/main/update/manifest.json"
	};

	private static int _started;
	private static int _busy;
	private static int _lastCheckTick;

	public static string UpdateDir
	{
		get
		{
			string root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "KCLPro", "updates");
			try { Directory.CreateDirectory(root); } catch { }
			return root;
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
				CheckInternal(false, false);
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
		if (Interlocked.Exchange(ref _busy, 1) != 0)
		{
			Toast("正在检查更新，请稍候…");
			return;
		}
		Thread t = new Thread(delegate()
		{
			try
			{
				_locked = true;
				CheckInternal(true, true);
			}
			catch (Exception ex)
			{
				Log("manual check: " + ex.Message);
				Toast("检查更新失败：" + ex.Message, true);
			}
			finally
			{
				_locked = false;
				Interlocked.Exchange(ref _busy, 0);
			}
		});
		t.IsBackground = true;
		t.Name = "KclAutoUpdateManual";
		t.Start();
	}

	private static bool _locked;

	private static bool TryEnterBusy()
	{
		if (Interlocked.Exchange(ref _busy, 1) != 0)
		{
			return false;
		}
		_locked = true;
		return true;
	}

	private static void ExitBusy()
	{
		_locked = false;
		Interlocked.Exchange(ref _busy, 0);
	}

	private static void CheckInternal(bool manual, bool force)
	{
		// Manual path already owns _busy; auto path acquires it here.
		bool own = false;
		if (!_locked)
		{
			if (!TryEnterBusy())
			{
				return;
			}
			own = true;
		}
		try
		{
			if (manual)
			{
				Toast("正在从 GitHub 检查更新…");
			}
			string json = null;
			string lastErr = null;
			string[] urls = ManifestUrls;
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
			string remoteVer = GetString(manifest, "version");
			string versionText = GetString(manifest, "versionText");
			if (string.IsNullOrEmpty(versionText))
			{
				versionText = remoteVer.StartsWith("V", StringComparison.OrdinalIgnoreCase) ? remoteVer : ("V" + remoteVer);
			}
			string current = KclProTools.VersionText;
			if (string.IsNullOrEmpty(remoteVer))
			{
				throw new Exception("更新清单缺少 version");
			}
			if (!IsNewer(remoteVer, current))
			{
				Log("up to date current=" + current + " remote=" + remoteVer);
				if (manual)
				{
					Toast("当前已是最新版本 " + current + "（GitHub 已是最新）");
				}
				return;
			}

			string payloadUrl = GetString(manifest, "payloadUrl");
			string sha = GetString(manifest, "payloadSha256");
			string notes = GetString(manifest, "notes");
			if (payloadUrl.Length == 0)
			{
				throw new Exception("更新清单缺少 payloadUrl");
			}
			if (manual)
			{
				Toast("发现新版本 " + versionText + "，正在后台下载…");
			}
			else
			{
				Toast("发现新版本 " + versionText + "，正在后台自动更新…");
			}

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
				try { if (File.Exists(part)) File.Delete(part); } catch { }
				Log("downloading payload " + payloadUrl + " -> " + zipPath);
				DownloadFile(payloadUrl, part, null);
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
			Log("updater started for " + versionText + " (waiting for pid " + pid + ")");
			Toast("新版本 " + versionText + " 已下载完成，关闭启动器后会自动更新");
		}
		catch (Exception ex)
		{
			Log("check failed: " + ex.Message);
			if (manual)
			{
				Toast("检查更新失败：" + ex.Message, true);
			}
		}
		finally
		{
			if (own) ExitBusy();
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

	private static void DownloadFile(string url, string dest, Action<long, long> progress)
	{
		string parent = Path.GetDirectoryName(dest);
		if (!string.IsNullOrEmpty(parent)) Directory.CreateDirectory(parent);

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
			long total = resp.ContentLength;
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