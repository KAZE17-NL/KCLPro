using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using PCL;

namespace KclGlass
{
    /// <summary>KCL PRO 联机大厅：内置陶瓦（Terracotta）组件管理 + 真实本机协议房间流程。</summary>
    internal static class TerracottaPro
    {
        private const string BundledVersion = "0.4.2";
        private const string ProjectUrl = "https://github.com/burningtnt/Terracotta";
        private const string ReleasePrefix = "https://github.com/burningtnt/Terracotta/releases/download/";
        private const string LicenseUrl = "https://github.com/burningtnt/Terracotta#许可";
        private const string HelpUrl = "https://docs.hmcl.net/multiplayer/help.html";
        private const long MaxArchiveSize = 67108864L;

        private sealed class Release
        {
            public string Version, Architecture, Source;
            public long Size;
            public string ArchiveHash;       // 大写十六进制
            public string ExecutableHash;    // 可空：上游新版下载后再计算
            public string RuntimeHash;
            public bool IsBundled { get { return Version == BundledVersion; } }
            public string ExecutableName { get { return "terracotta-" + Version + "-windows-" + Architecture + ".exe"; } }
            public string ArchiveName { get { return "terracotta-" + Version + "-windows-" + Architecture + "-pkg.tar.gz"; } }
        }

        private sealed class PlayerInfo
        {
            public string Name, Vendor, Kind;
        }

        private sealed class RoomInfo
        {
            public string State = "";
            public long Index;
            public string Code = "";
            public string Address = "";
            public int? ErrorType;
            public List<PlayerInfo> Players = new List<PlayerInfo>();
        }

        private sealed class Upstream
        {
            public string Version = "";
            public DateTime? Published;
            public string Notes = "";
            public string PageUrl = ProjectUrl;
            public Release Package;
            public string Unavailable = "";
        }

        private sealed class Conn : IDisposable
        {
            private HttpClient _http;
            private Process _proc;

            public static async Task<Conn> StartAsync(string executable, string expectedVersion)
            {
                string dir = Path.GetDirectoryName(executable);
                string dataDir = Path.Combine(ComponentRoot, "data");
                Directory.CreateDirectory(dataDir);
                string handshake = Path.Combine(dataDir, Guid.NewGuid().ToString("N") + ".json");
                try { if (File.Exists(handshake)) File.Delete(handshake); } catch { }

                var psi = new ProcessStartInfo
                {
                    FileName = executable,
                    Arguments = "--hmcl \"" + handshake + "\"",
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    WorkingDirectory = dir
                };
                try
                {
                    psi.EnvironmentVariables["TEMP"] = dataDir;
                    psi.EnvironmentVariables["TMP"] = dataDir;
                }
                catch { }

                Process proc = null;
                HttpClient http = null;
                try
                {
                    proc = Process.Start(psi);
                    if (proc == null) throw new IOException("无法启动陶瓦联机组件。");
                    var sw = Stopwatch.StartNew();
                    while (!File.Exists(handshake))
                    {
                        if (proc.HasExited && proc.ExitCode != 0)
                            throw new IOException("陶瓦联机组件启动失败（退出码 " + proc.ExitCode + "）。");
                        if (sw.Elapsed.TotalSeconds > 14) throw new TimeoutException("等待陶瓦联机启动超时，请重试。");
                        await Task.Delay(75);
                    }
                    await Task.Delay(40);
                    int port = 0;
                    try
                    {
                        string txt = File.ReadAllText(handshake, Encoding.UTF8);
                        var d = KclStore.Serializer.Deserialize<Dictionary<string, object>>(txt);
                        object pv; object portVal = d != null && d.TryGetValue("port", out pv) ? pv : null;
                        if (portVal != null) port = Convert.ToInt32(portVal);
                    }
                    catch (Exception ex) { throw new InvalidDataException("陶瓦联机没有报告有效的本机接口端口。", ex); }
                    if (port < 1 || port > 65535) throw new InvalidDataException("陶瓦联机没有报告有效的本机接口端口。");

                    var handler = new HttpClientHandler { UseProxy = false, AllowAutoRedirect = false };
                    http = new HttpClient(handler)
                    {
                        BaseAddress = new Uri("http://127.0.0.1:" + port + "/"),
                        Timeout = TimeSpan.FromSeconds(3),
                        MaxResponseContentBufferSize = 1048576L
                    };
                    var meta = await http.GetStringAsync("meta");
                    var md = KclStore.Serializer.Deserialize<Dictionary<string, object>>(meta);
                    string ver = md != null && md.ContainsKey("version") ? Convert.ToString(md["version"]) : "";
                    if (ver != null) ver = ver.TrimStart('v', 'V');
                    if (!string.Equals(ver, expectedVersion, StringComparison.Ordinal))
                        throw new InvalidDataException("本机陶瓦联机组件版本与接入接口不匹配（期望 " + expectedVersion + "，实际 " + ver + "）。");
                    return new Conn { _http = http, _proc = proc };
                }
                catch
                {
                    try { if (http != null) http.Dispose(); } catch { }
                    try { if (proc != null && !proc.HasExited) proc.Kill(); } catch { }
                    throw;
                }
                finally
                {
                    try { File.Delete(handshake); } catch { }
                }
            }

            private async Task<string> SendAsync(string route, int timeoutMs = 3000)
            {
                using (var cts = new CancellationTokenSource(timeoutMs))
                {
                    try
                    {
                        using (var req = new HttpRequestMessage(HttpMethod.Get, route))
                        using (var resp = await _http.SendAsync(req, HttpCompletionOption.ResponseContentRead, cts.Token))
                        {
                            if ((int)resp.StatusCode == 400)
                                throw new InvalidDataException("陶瓦无法接受该房间码，请核对邀请码和当前大厅状态。");
                            if (!resp.IsSuccessStatusCode)
                                throw new IOException("陶瓦联机操作失败（HTTP " + (int)resp.StatusCode + "）。");
                            return resp.Content != null ? await resp.Content.ReadAsStringAsync() : "";
                        }
                    }
                    catch (OperationCanceledException)
                    {
                        throw new TimeoutException("陶瓦联机暂时没有响应，请稍后重试。");
                    }
                }
            }

            public async Task<RoomInfo> ReadAsync()
            {
                string txt = await SendAsync("state");
                var d = KclStore.Serializer.Deserialize<Dictionary<string, object>>(txt);
                var r = new RoomInfo();
                if (d == null) return r;
                object v;
                if (d.TryGetValue("state", out v) && v != null) r.State = Convert.ToString(v) ?? "";
                if (d.TryGetValue("index", out v) && v != null) { try { r.Index = Convert.ToInt64(v); } catch { } }
                if (d.TryGetValue("room", out v) && v != null) r.Code = Convert.ToString(v) ?? "";
                if (d.TryGetValue("url", out v) && v != null) r.Address = Convert.ToString(v) ?? "";
                if (d.TryGetValue("type", out v) && v != null) { try { r.ErrorType = Convert.ToInt32(v); } catch { } }
                if (d.TryGetValue("profiles", out v) && v != null)
                {
                    var arr = v as System.Collections.IEnumerable;
                    if (arr != null && !(v is string))
                    {
                        foreach (var o in arr)
                        {
                            var pd = o as Dictionary<string, object>;
                            if (pd == null) continue;
                            var p = new PlayerInfo();
                            object pv;
                            if (pd.TryGetValue("name", out pv) && pv != null) p.Name = Convert.ToString(pv);
                            if (pd.TryGetValue("vendor", out pv) && pv != null) p.Vendor = Convert.ToString(pv);
                            if (pd.TryGetValue("kind", out pv) && pv != null) p.Kind = Convert.ToString(pv);
                            r.Players.Add(p);
                        }
                    }
                }
                return r;
            }

            public Task CreateAsync(string player)
            {
                return SendAsync("state/scanning" + (string.IsNullOrWhiteSpace(player) ? "" : "?player=" + Uri.EscapeDataString(player)));
            }

            public Task JoinAsync(string code, string player)
            {
                code = (code ?? "").Trim();
                if (code.Length == 0 || code.Length > 512) throw new ArgumentException("请输入有效的联机房间码。");
                string route = "state/guesting?room=" + Uri.EscapeDataString(code);
                if (!string.IsNullOrWhiteSpace(player)) route += "&player=" + Uri.EscapeDataString(player);
                return SendAsync(route);
            }

            public Task LeaveAsync() { return SendAsync("state/ide"); }

            public async Task StopAsync()
            {
                try
                {
                    using (var cts = new CancellationTokenSource(750))
                    using (var req = new HttpRequestMessage(HttpMethod.Get, "panic?peaceful=true"))
                    {
                        if (_http != null) await _http.SendAsync(req, cts.Token);
                    }
                }
                catch { }
                Dispose();
            }

            public void Dispose()
            {
                try { if (_http != null) _http.Dispose(); } catch { }
                _http = null;
                try { if (_proc != null && !_proc.HasExited) _proc.Kill(); } catch { }
                try { if (_proc != null) _proc.Dispose(); } catch { }
                _proc = null;
            }
        }

        private static string ComponentRoot { get { return Path.Combine(KclStore.DataDir, "terracotta"); } }

        private enum LobbyStage { Setup, Lobby, Connecting, Room, Failed }

        private static Conn _conn;
        private static RoomInfo _room;
        private static Release _selectedOverride;
        private static int _health = -1; // -1 unknown, 0 missing, 1 intact, 2 damaged
        private static bool _busy;
        private static string _busyLabel = "";
        private static string _error = "";
        private static string _notice = "";
        private static string _updateError = "";
        private static DateTime? _checkedAt;
        private static DateTime _copiedAt = DateTime.MinValue;
        private static int _flow = 0; // 0 create, 1 join
        private static string _joinCode = "";
        private static Upstream _upstream;
        private static DispatcherTimer _pollTimer;
        private static bool _polling;
        private static int _pollFailures;
        private static StackPanel _lobbyHost;
        private static TextBlock _busyTb;
        private static TextBox _codeTb;

        // ------------------------------------------------------------------ 页面入口

        public static UIElement Build()
        {
            _lobbyHost = null; _busyTb = null; _codeTb = null;
            var sp = KclUi.PageStack();
            sp.Children.Add(KclUi.Header(
                KclL.T("联机大厅", "Multiplayer Lobby"),
                KclL.T("内置陶瓦（Terracotta）组网 · U/ 房间码 · 组件下载校验与上游更新", "Built-in Terracotta networking · U/ room codes · verified component and upstream updates")));
            _lobbyHost = new StackPanel();
            sp.Children.Add(_lobbyHost);

            RenderLobby();
            EnsureTimer();
            _ = RefreshHealthAsync(true);
            return KclUi.Scroll(sp);
        }

        private static void EnsureTimer()
        {
            if (_pollTimer != null) return;
            _pollTimer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(500) };
            _pollTimer.Tick += async (s, e) => { await PollAsync(); };
            _pollTimer.Start();
        }

        private static void SetBusy(string label)
        {
            _busy = label != null;
            _busyLabel = label ?? "";
            RenderLobby();
        }

        private static void UpdateBusyText(string text)
        {
            _busyLabel = text ?? "";
            try { if (_busyTb != null) _busyTb.Text = _busyLabel; } catch { }
        }

        private static LobbyStage Stage
        {
            get
            {
                if (_conn == null || _room == null) return LobbyStage.Setup;
                if (_room.State == "waiting") return LobbyStage.Lobby;
                if (_room.State == "host-ok" || _room.State == "guest-ok") return LobbyStage.Room;
                if (_room.State == "exception") return LobbyStage.Failed;
                return LobbyStage.Connecting;
            }
        }

        private static bool IsHost
        {
            get { return _room != null && (_room.State == "host-ok" || _room.State == "host-scanning" || _room.State == "host-starting"); }
        }

        private static string ShareValue
        {
            get
            {
                if (_room == null) return null;
                if (_room.State == "host-ok") return _room.Code;
                if (_room.State == "guest-ok") return _room.Address;
                return null;
            }
        }

        private static string PlayerName()
        {
            try
            {
                string n = Settings.Get<string>("LoginLegacyName");
                if (!string.IsNullOrWhiteSpace(n)) return n.Trim();
            }
            catch { }
            return "Player";
        }

        private static string ActivityText()
        {
            if (!string.IsNullOrEmpty(_busyLabel)) return _busyLabel;
            string st = _room != null ? _room.State : null;
            switch (st)
            {
                case "waiting": return KclL.T("陶瓦联机已就绪", "Terracotta is ready");
                case "host-scanning": return KclL.T("正在查找已对局域网开放的 Minecraft 存档…", "Searching for a LAN-opened Minecraft world…");
                case "host-starting": return KclL.T("已找到存档，正在创建房间…", "World found, creating room…");
                case "host-ok": return KclL.T("把房间码发给好友，对方在陶瓦、HMCL 或 PCL CE 中输入即可加入。", "Send the room code to friends; they can join in Terracotta, HMCL or PCL CE.");
                case "guest-connecting":
                case "guest-starting": return KclL.T("正在连接房主…", "Connecting to host…");
                case "guest-ok": return KclL.T("在 Minecraft 的多人游戏中添加下面的地址，或直接从列表进入。", "Add the address below in Minecraft Multiplayer, or join from the list.");
                case "exception": return DescribeRoomError(_room.ErrorType);
                case null: return HasCachedComponent()
                    ? KclL.T("组件已在本机，启用后即可创建或加入房间。", "Component is installed locally; enable it to create or join rooms.")
                    : KclL.T("陶瓦联机为可选组件，下载启用后即可创建或加入房间。", "Terracotta is an optional component; download and enable it first.");
                default: return KclL.T("正在等待陶瓦联机返回状态…", "Waiting for Terracotta state…");
            }
        }

        private static string DescribeRoomError(int? error)
        {
            switch (error ?? -1)
            {
                case 0: return KclL.T("无法连接房主，请确认房间还在开放。", "Cannot reach the host; make sure the room is still open.");
                case 1: return KclL.T("与房主的连接已中断。", "Connection to host was interrupted.");
                case 2:
                case 3: return KclL.T("联机组网进程已退出。", "Networking process exited.");
                case 4: return KclL.T("房主的 Minecraft 存档已关闭。", "The host's Minecraft world was closed.");
                case 5: return KclL.T("房间未能完成 Scaffolding 协议协商。", "Room failed Scaffolding negotiation.");
                default: return KclL.T("陶瓦联机会话遇到异常。", "Terracotta session error.");
            }
        }

        // ------------------------------------------------------------------ 界面渲染

        private static void RenderLobby()
        {
            if (_lobbyHost == null) return;
            _lobbyHost.Children.Clear();
            _busyTb = null; _codeTb = null;
            var stage = Stage;

            // 1) 状态总览卡
            var top = new StackPanel();
            var titleRow = new Grid();
            titleRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            titleRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            string stageName = stage == LobbyStage.Setup ? KclL.T("未启用", "Not enabled")
                : stage == LobbyStage.Lobby ? KclL.T("大厅", "Lobby")
                : stage == LobbyStage.Connecting ? KclL.T("连接中", "Connecting")
                : stage == LobbyStage.Room ? (IsHost ? KclL.T("房间 · 房主", "Room · Host") : KclL.T("房间 · 成员", "Room · Guest"))
                : KclL.T("会话异常", "Failed");
            var leftTitle = new StackPanel();
            leftTitle.Children.Add(KclUi.Pill(stageName, stage == LobbyStage.Failed ? KclUi.Bad : stage == LobbyStage.Room ? KclUi.Good : KclUi.Accent2));
            var bigTitle = KclUi.Label("Terracotta", 21, true);
            bigTitle.Margin = new Thickness(0, 7, 0, 0);
            leftTitle.Children.Add(bigTitle);
            titleRow.Children.Add(leftTitle);
            if (stage == LobbyStage.Room && _room != null)
            {
                int count = _room.Players != null ? _room.Players.Count : 0;
                var online = KclUi.Pill(count > 0 ? KclL.T("在线 · " + count + " 人", "Online · " + count) : KclL.T("在线", "Online"), KclUi.Good, 11.5);
                online.VerticalAlignment = VerticalAlignment.Top;
                Grid.SetColumn(online, 1);
                titleRow.Children.Add(online);
            }
            top.Children.Add(titleRow);
            KclUi.AddGap(top, 7);
            top.Children.Add(KclUi.Label(ActivityText(), 13.2, true));
            KclUi.AddGap(top, 4);
            if (_busy)
            {
                _busyTb = KclUi.Label(_busyLabel, 11.4, false, true);
                _busyTb.Foreground = new SolidColorBrush(Color.FromArgb(0xFF, 0xCF, 0xEA, 0xFF));
                top.Children.Add(_busyTb);
            }
            if (!string.IsNullOrEmpty(_error))
            {
                var err = KclUi.Label("✗ " + _error, 11.8, true);
                err.Foreground = new SolidColorBrush(KclUi.Bad);
                err.Margin = new Thickness(0, 3, 0, 0);
                top.Children.Add(err);
            }
            if (!string.IsNullOrEmpty(_notice))
            {
                var nt = KclUi.Label(_notice, 11.2, false, true);
                nt.Foreground = new SolidColorBrush(KclUi.Good);
                nt.Margin = new Thickness(0, 3, 0, 0);
                top.Children.Add(nt);
            }
            KclUi.AddGap(top, 10);

            var acts = new WrapPanel();
            if (stage == LobbyStage.Setup)
            {
                AddAct(acts, KclL.T("启用陶瓦联机", "Enable Terracotta"), () => { _ = EnableAsync(); }, true, 12.5);
            }
            else if (stage == LobbyStage.Connecting)
            {
                AddAct(acts, KclL.T("取消连接", "Cancel"), () => { _ = LeaveAsync(); }, false, 12.5);
            }
            else if (stage == LobbyStage.Room)
            {
                AddAct(acts, KclL.T("启动游戏", "Launch game"), LaunchGame, true, 12.5);
                AddAct(acts, KclL.T("退出房间", "Leave room"), () => { _ = LeaveAsync(); }, false, 12.5);
            }
            else if (stage == LobbyStage.Failed)
            {
                AddAct(acts, KclL.T("返回大厅", "Back to lobby"), () => { _ = LeaveAsync(); }, true, 12.5);
                AddAct(acts, KclL.T("重新启用", "Restart session"), () => { _ = RestartSessionAsync(); }, false, 12.5);
            }
            else if (stage == LobbyStage.Lobby)
            {
                AddAct(acts, KclL.T("启动游戏", "Launch game"), LaunchGame, false, 12.5);
            }
            if (acts.Children.Count > 0) top.Children.Add(acts);
            _lobbyHost.Children.Add(KclUi.GlassCard(top, 20, new Thickness(18, 16, 18, 15)));
            KclUi.AddGap(_lobbyHost, 11);

            // 2) 阶段内容卡
            var stageCard = new StackPanel();
            if (stage == LobbyStage.Setup)
            {
                stageCard.Children.Add(KclUi.Label(KclL.T("它是怎么工作的？", "How it works"), 15, true));
                stageCard.Children.Add(KclUi.Label(KclL.T("陶瓦联机是开源的局域网联机组件，支持标准 U/ 房间码，可与陶瓦独立客户端、HMCL、PCL CE 互通。点击「启用陶瓦联机」时会自动下载约 8MB 组件并校验 SHA-256，然后在本机启动接口。", "Terracotta is an open-source LAN networking component using standard U/ room codes. Enabling downloads about 8MB, verifies SHA-256 and starts the local helper."), 11.5, false, true));
                KclUi.AddGap(stageCard, 8);
                stageCard.Children.Add(StepRow("1", KclL.T("准备组件", "Prepare component"), KclL.T("首次启用自动下载并校验 0.4.2（GitHub 失败自动回退 Gitee 镜像）", "First enable downloads and verifies 0.4.2 (falls back to Gitee mirror)"), null));
                stageCard.Children.Add(StepRow("2", KclL.T("启用联机大厅", "Enable lobby"), KclL.T("组件就绪后点击左侧「启用陶瓦联机」", "Click Enable Terracotta once the component is ready"), null));
                stageCard.Children.Add(StepRow("3", KclL.T("创建或加入房间", "Create or join"), KclL.T("开房前先在存档中「对局域网开放」；加入方只需房间码", "Open your world to LAN before hosting; guests only need the room code"), null));
            }
            else if (stage == LobbyStage.Lobby)
            {
                stageCard.Children.Add(KclUi.Label(KclL.T("选择方式", "Choose action"), 15, true));
                KclUi.AddGap(stageCard, 8);
                var flowRow = new WrapPanel();
                var bCreate = KclUi.Button(KclL.T("创建房间", "Create room"), () => { _flow = 0; RenderLobby(); }, _flow == 0, 12);
                bCreate.Margin = new Thickness(0, 0, 8, 0);
                var bJoin = KclUi.Button(KclL.T("加入房间", "Join room"), () => { _flow = 1; RenderLobby(); }, _flow == 1, 12);
                flowRow.Children.Add(bCreate); flowRow.Children.Add(bJoin);
                stageCard.Children.Add(flowRow);
                KclUi.AddGap(stageCard, 8);
                if (_flow == 0)
                {
                    stageCard.Children.Add(KclUi.Label(KclL.T("开房准备", "Host checklist"), 13, true));
                    stageCard.Children.Add(StepRow("1", KclL.T("启动 Minecraft", "Launch Minecraft"), KclL.T("进入要联机的存档", "Open the world you want to share"), SmallAct(KclL.T("启动游戏", "Launch"), LaunchGame)));
                    stageCard.Children.Add(StepRow("2", KclL.T("对局域网开放", "Open to LAN"), KclL.T("在游戏内按 Esc →「对局域网开放」，保持游戏运行", "Press Esc in game → Open to LAN; keep the game running"), null));
                    stageCard.Children.Add(StepRow("3", KclL.T("创建房间并分享", "Create and share"), KclL.T("点击下方按钮，把生成的在房间码发给好友", "Click below and send the generated room code to friends"), null));
                    KclUi.AddGap(stageCard, 8);
                    stageCard.Children.Add(ActButton(KclL.T("创建房间", "Create room"), () => { _ = CreateAsync(); }, true, 12.5));
                }
                else
                {
                    stageCard.Children.Add(KclUi.Label(KclL.T("输入房主分享的房间码", "Enter host's room code"), 13, true));
                    var codeBox = KclUi.InputBox(_joinCode, KclL.T("粘贴房主分享的 U/ 开头房间码", "Paste the U/ room code from the host"), false, double.NaN, 36);
                    _codeTb = FindText(codeBox);
                    if (_codeTb != null)
                    {
                        _codeTb.FontSize = 14;
                        _codeTb.FontWeight = FontWeights.SemiBold;
                        _codeTb.TextChanged += (s, e) => { _joinCode = _codeTb.Text ?? ""; };
                    }
                    stageCard.Children.Add(codeBox);
                    KclUi.AddGap(stageCard, 7);
                    var codeActs = new WrapPanel();
                    AddAct(codeActs, KclL.T("粘贴", "Paste"), PasteCode, false, 11.5, true);
                    AddAct(codeActs, KclL.T("加入房间", "Join room"), () => { _ = JoinAsync(); }, true, 12);
                    stageCard.Children.Add(codeActs);
                    KclUi.AddGap(stageCard, 9);
                    stageCard.Children.Add(StepRow("1", KclL.T("获取房间码", "Get code"), KclL.T("向房主索要以 U/ 开头的房间码", "Ask the host for the U/ room code"), null));
                    stageCard.Children.Add(StepRow("2", KclL.T("粘贴并加入", "Paste & join"), KclL.T("粘贴到上方输入框，点击「加入房间」", "Paste above and click Join room"), null));
                    stageCard.Children.Add(StepRow("3", KclL.T("启动并进入多人游戏", "Launch & join"), KclL.T("加入后启动游戏，在多人游戏列表或直连地址中进入", "Launch Minecraft and join from the multiplayer list or direct address"), SmallAct(KclL.T("启动游戏", "Launch"), LaunchGame)));
                }
            }
            else if (stage == LobbyStage.Connecting)
            {
                var bars = new StackPanel { Height = 4, ClipToBounds = true, Margin = new Thickness(0, 2, 0, 4) };
                // 静态玻璃进度提示（不阻塞动画）
                var bar = new Border { Height = 4, CornerRadius = new CornerRadius(2), Background = new SolidColorBrush(Color.FromArgb(0xCC, 0x5A, 0xA8, 0xFF)), Width = 120, HorizontalAlignment = HorizontalAlignment.Left };
                bars.Children.Add(bar);
                stageCard.Children.Add(bars);
                KclUi.AddGap(stageCard, 8);
                stageCard.Children.Add(KclUi.Label(_room != null && _room.State == "host-scanning"
                    ? KclL.T("保持 Minecraft 存档处于「对局域网开放」状态，陶瓦会自动发现端口并创建房间。", "Keep the world opened to LAN; Terracotta will discover the port automatically.")
                    : KclL.T("正在和房主建立连接并协商 Scaffolding 协议，通常只需数秒。", "Negotiating a connection with the host; usually takes a few seconds."), 11.8, false, true));
                KclUi.AddGap(stageCard, 8);
                stageCard.Children.Add(ActButton(KclL.T("取消连接", "Cancel"), () => { _ = LeaveAsync(); }, false, 12));
            }
            else if (stage == LobbyStage.Room)
            {
                string share = ShareValue ?? "";
                stageCard.Children.Add(KclUi.Label(IsHost ? KclL.T("房间码", "Room code") : KclL.T("直连地址", "Direct address"), 12, false, true));
                KclUi.AddGap(stageCard, 5);
                var shareGrid = new Grid();
                shareGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                shareGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                var shareTb = new TextBox
                {
                    Text = string.IsNullOrEmpty(share) ? "…" : share,
                    IsReadOnly = true,
                    FontFamily = KclUi.Font,
                    FontSize = 17,
                    FontWeight = FontWeights.Bold,
                    Foreground = Brushes.White,
                    Background = Brushes.Transparent,
                    BorderThickness = new Thickness(0),
                    CaretBrush = Brushes.White,
                    VerticalContentAlignment = VerticalAlignment.Center,
                    Padding = new Thickness(10, 8, 8, 8),
                    TextWrapping = TextWrapping.Wrap
                };
                var shareOuter = new Border
                {
                    CornerRadius = new CornerRadius(12),
                    Background = new SolidColorBrush(Color.FromArgb(0x30, 0x06, 0x10, 0x22)),
                    BorderBrush = KclUi.BC(0x88, KclUi.Accent2),
                    BorderThickness = new Thickness(1),
                    Child = shareTb
                };
                shareGrid.Children.Add(shareOuter);
                var copyWrap = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0) };
                bool copied = (DateTime.UtcNow - _copiedAt).TotalSeconds < 1.6;
                var copyBtn = KclUi.Button(copied ? KclL.T("已复制", "Copied") : KclL.T("复制", "Copy"), () => CopyShare(), copied, 11.5, true);
                if (string.IsNullOrEmpty(share)) { copyBtn.IsEnabled = false; copyBtn.Opacity = 0.45; }
                copyWrap.Children.Add(copyBtn);
                Grid.SetColumn(copyWrap, 1);
                shareGrid.Children.Add(copyWrap);
                stageCard.Children.Add(shareGrid);
                KclUi.AddGap(stageCard, 5);
                stageCard.Children.Add(KclUi.Label(IsHost
                    ? KclL.T("好友在陶瓦 / HMCL / PCL CE 粘贴此房间码即可加入；保持游戏与存档开放。", "Friends can paste this code in Terracotta / HMCL / PCL CE; keep the world open.")
                    : KclL.T("也可在「多人游戏 → 直接连接」中填入此地址。", "You can also use this address in Multiplayer → Direct Connection."), 10.8, false, true));
                KclUi.AddGap(stageCard, 11);
                stageCard.Children.Add(KclUi.Divider());
                KclUi.AddGap(stageCard, 9);

                int count = _room != null && _room.Players != null ? _room.Players.Count : 0;
                stageCard.Children.Add(KclUi.Label(KclL.T("房间成员", "Members") + (count > 0 ? "  ·  " + KclL.T("在线 ", "Online ") + count + KclL.T(" 人", "") : ""), 13.5, true));
                KclUi.AddGap(stageCard, 4);
                if (count == 0)
                {
                    stageCard.Children.Add(KclUi.Label(KclL.T("等待成员信息同步…", "Waiting for member profiles…"), 11.2, false, true));
                }
                else
                {
                    foreach (var p in _room.Players)
                    {
                        string pn = string.IsNullOrWhiteSpace(p.Name) ? KclL.T("玩家", "Player") : p.Name.Trim();
                        string kindLabel = p.Kind == "HOST" ? KclL.T("房主", "Host") : p.Kind == "LOCAL" ? KclL.T("本机", "Local") : KclL.T("成员", "Member");
                        Color kc = p.Kind == "HOST" ? KclUi.Warn : p.Kind == "LOCAL" ? KclUi.Good : KclUi.Accent2;
                        var pr = new Grid { Margin = new Thickness(0, 4, 0, 4) };
                        pr.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                        pr.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                        pr.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                        string initial = pn.Length > 0 ? pn.Substring(0, 1).ToUpperInvariant() : "?";
                        var avatar = new Border
                        {
                            Width = 34, Height = 34, CornerRadius = new CornerRadius(17),
                            Background = new SolidColorBrush(Color.FromArgb(0x2E, kc.R, kc.G, kc.B)),
                            BorderBrush = new SolidColorBrush(Color.FromArgb(0x88, kc.R, kc.G, kc.B)),
                            BorderThickness = new Thickness(1),
                            Margin = new Thickness(0, 0, 11, 0),
                            VerticalAlignment = VerticalAlignment.Center,
                            Child = new TextBlock { Text = initial, FontFamily = KclUi.Font, FontSize = 13.5, FontWeight = FontWeights.Bold, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }
                        };
                        pr.Children.Add(avatar);
                        var pstack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                        pstack.Children.Add(KclUi.Label(pn, 13, true));
                        if (!string.IsNullOrWhiteSpace(p.Vendor)) pstack.Children.Add(KclUi.Label(p.Vendor, 10.4, false, true));
                        Grid.SetColumn(pstack, 1);
                        pr.Children.Add(pstack);
                        var kp = KclUi.Pill(kindLabel, kc, 10.5);
                        Grid.SetColumn(kp, 2);
                        pr.Children.Add(kp);
                        stageCard.Children.Add(pr);
                    }
                }
                KclUi.AddGap(stageCard, 10);
                var roomActs = new WrapPanel();
                AddAct(roomActs, KclL.T("启动游戏", "Launch game"), LaunchGame, true, 12);
                AddAct(roomActs, KclL.T("退出房间", "Leave room"), () => { _ = LeaveAsync(); }, false, 12);
                stageCard.Children.Add(roomActs);
            }
            else if (stage == LobbyStage.Failed)
            {
                var warn = KclUi.Label(KclL.T("会话遇到异常", "Session error"), 15, true);
                warn.Foreground = new SolidColorBrush(KclUi.Bad);
                stageCard.Children.Add(warn);
                KclUi.AddGap(stageCard, 6);
                stageCard.Children.Add(KclUi.Label(DescribeRoomError(_room != null ? _room.ErrorType : null), 12.2, true));
                KclUi.AddGap(stageCard, 6);
                stageCard.Children.Add(KclUi.Label(KclL.T("可以点「返回大厅」重新选择创建或加入房间；若持续失败，点「重新启用」重启本机陶瓦组件。", "Click Back to lobby to try again, or Restart session to relaunch the local helper."), 11, false, true));
                KclUi.AddGap(stageCard, 9);
                var failActs = new WrapPanel();
                AddAct(failActs, KclL.T("返回大厅", "Back to lobby"), () => { _ = LeaveAsync(); }, true, 12);
                AddAct(failActs, KclL.T("重新启用", "Restart session"), () => { _ = RestartSessionAsync(); }, false, 12);
                stageCard.Children.Add(failActs);
            }
            if (stageCard.Children.Count > 0)
            {
                _lobbyHost.Children.Add(KclUi.GlassCard(stageCard, 20, new Thickness(18, 15, 18, 15)));
                KclUi.AddGap(_lobbyHost, 11);
            }

            // 3) 组件管理卡
            var comp = new StackPanel();
            var rel = SelectedRelease();
            comp.Children.Add(KclUi.Label(KclL.T("组件管理（更新与修复）", "Component (updates & repair)"), 15, true));
            string healthText = _health == 1 ? KclL.T("文件完好", "Intact") : _health == 2 ? KclL.T("文件损坏", "Damaged") : _health == 0 ? KclL.T("未安装", "Not installed") : KclL.T("尚未校验", "Not verified");
            string cur = string.Format(KclL.T("当前组件：{0} · {1}   |   状态：{2}", "Current: {0} · {1}   |   Health: {2}"), rel.Version + (rel.IsBundled ? KclL.T("（适配版）", " (bundled)") : KclL.T("（上游版）", " (upstream)")), CurrentArch(), healthText);
            comp.Children.Add(KclUi.Label(cur, 11.4, false, true));
            comp.Children.Add(KclUi.Label(KclL.T("安装包按 SHA-256 校验；新版本若无法启动会自动改回 0.4.2。", "Archive is SHA-256 verified; an incompatible new version automatically rolls back to 0.4.2."), 10.6, false, true));
            KclUi.AddGap(comp, 8);
            var compActs = new WrapPanel();
            AddAct(compActs, KclL.T("校验文件", "Verify files"), () => { _ = VerifyHealthClickAsync(); }, false, 11.8);
            AddAct(compActs, KclL.T("下载 / 修复组件", "Download / repair"), () => { _ = DownloadComponentOnlyAsync(); }, false, 11.8);
            AddAct(compActs, KclL.T("检查上游更新", "Check upstream"), () => { _ = CheckUpdatesAsync(); }, false, 11.8);
            if (_health == 0 || _health == 2 || rel.IsBundled)
            {
                // 只在 Setup 阶段允许直接卸载，避免误删正在使用的旧版本
            }
            AddAct(compActs, KclL.T("卸载组件", "Uninstall"), () => { _ = UninstallComponentAsync(); }, false, 11.8);
            if (!rel.IsBundled)
            {
                AddAct(compActs, KclL.T("改回 0.4.2", "Use 0.4.2"), () => { _ = UseBundledAsync(); }, true, 11.8);
            }
            comp.Children.Add(compActs);

            if (!string.IsNullOrEmpty(_updateError))
            {
                var ue = KclUi.Label("✗ " + _updateError, 11, true);
                ue.Foreground = new SolidColorBrush(KclUi.Bad);
                ue.Margin = new Thickness(0, 6, 0, 0);
                comp.Children.Add(ue);
            }
            if (_upstream != null)
            {
                KclUi.AddGap(comp, 8);
                var up = new StackPanel();
                var upTitle = KclUi.Label(KclL.T("上游最新版：v", "Upstream latest: v") + _upstream.Version + (_checkedAt.HasValue ? "  ·  " + KclL.T("检查于 ", "checked ") + _checkedAt.Value.ToString("HH:mm:ss") : ""), 12.2, true);
                up.Children.Add(upTitle);
                if (!string.IsNullOrWhiteSpace(_upstream.Notes))
                {
                    string notes = _upstream.Notes.Replace("\r", "").Trim();
                    if (notes.Length > 260) notes = notes.Substring(0, 260) + "…";
                    var nl = KclUi.Label(notes, 10.7, false, true);
                    nl.Margin = new Thickness(0, 3, 0, 0);
                    up.Children.Add(nl);
                }
                if (!string.IsNullOrEmpty(_upstream.Unavailable))
                {
                    var ul = KclUi.Label(KclL.T("无法自动安装：", "Cannot auto-install: ") + _upstream.Unavailable, 10.8, true);
                    ul.Foreground = new SolidColorBrush(KclUi.Warn);
                    ul.Margin = new Thickness(0, 4, 0, 0);
                    up.Children.Add(ul);
                }
                else if (_upstream.Package != null && CompareVersions(_upstream.Version, rel.Version) > 0)
                {
                    KclUi.AddGap(up, 6);
                    var upBtn = ActButton(KclL.T("安装上游新版 " + _upstream.Version, "Install upstream " + _upstream.Version), () => { _ = InstallUpstreamAsync(_upstream.Package); }, false, 11.8);
                    up.Children.Add(upBtn);
                }
                else
                {
                    var latest = KclUi.Label(KclL.T("当前使用的已是上游最新版或适配版 0.4.2。", "You are already on the latest upstream or bundled 0.4.2."), 10.8, false, true);
                    latest.Margin = new Thickness(0, 4, 0, 0);
                    up.Children.Add(latest);
                }
                var row = new StackPanel { Orientation = Orientation.Horizontal };
                row.Children.Add(KclUi.LinkButton(KclL.T("打开发布页", "Open release page"), () => KclUtil.OpenUrl(_upstream.PageUrl), 10.8));
                up.Children.Add(row);
                comp.Children.Add(up);
            }

            KclUi.AddGap(comp, 8);
            comp.Children.Add(KclUi.Divider());
            KclUi.AddGap(comp, 7);
            var links = new WrapPanel();
            var l1 = KclUi.LinkButton(KclL.T("项目主页", "Project"), () => KclUtil.OpenUrl(ProjectUrl), 10.8); l1.Margin = new Thickness(0, 0, 12, 0);
            var l2 = KclUi.LinkButton(KclL.T("许可协议", "License"), () => KclUtil.OpenUrl(LicenseUrl), 10.8); l2.Margin = new Thickness(0, 0, 12, 0);
            var l3 = KclUi.LinkButton(KclL.T("陶瓦帮助文档", "Help docs"), () => KclUtil.OpenUrl(HelpUrl), 10.8);
            links.Children.Add(l1); links.Children.Add(l2); links.Children.Add(l3);
            comp.Children.Add(links);
            var attr = KclUi.Label("Terracotta | 陶瓦联机 © Burning_TNT 与贡献者", 10, false, true);
            attr.Margin = new Thickness(0, 5, 0, 0);
            comp.Children.Add(attr);

            _lobbyHost.Children.Add(KclUi.GlassCard(comp, 20, new Thickness(18, 15, 18, 15)));
        }

        private static Border ActButton(string text, Action act, bool primary, double size, bool small = false)
        {
            var b = KclUi.Button(text, act, primary, size, small);
            if (_busy) { b.IsEnabled = false; b.Opacity = 0.5; }
            return b;
        }

        private static void AddAct(WrapPanel p, string text, Action act, bool primary, double size, bool small = false)
        {
            var b = ActButton(text, act, primary, size, small);
            b.Margin = new Thickness(0, 0, 8, 6);
            p.Children.Add(b);
        }

        private static Border SmallAct(string text, Action act)
        {
            var b = ActButton(text, act, false, 11, true);
            b.Margin = new Thickness(0, 3, 0, 0);
            b.HorizontalAlignment = HorizontalAlignment.Left;
            return b;
        }

        private static UIElement StepRow(string num, string title, string desc, UIElement action)
        {
            var g = new Grid { Margin = new Thickness(0, 5, 0, 5) };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var badge = new Border
            {
                Width = 24, Height = 24, CornerRadius = new CornerRadius(12),
                Background = new SolidColorBrush(Color.FromArgb(0x30, 0xFF, 0xFF, 0xFF)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(0x66, 0xFF, 0xFF, 0xFF)),
                BorderThickness = new Thickness(1),
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(0, 1, 11, 0),
                Child = new TextBlock { Text = num, FontFamily = KclUi.Font, FontSize = 11.5, FontWeight = FontWeights.Bold, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }
            };
            g.Children.Add(badge);
            var st = new StackPanel();
            st.Children.Add(KclUi.Label(title, 12.6, true));
            var d = KclUi.Label(desc, 10.9, false, true);
            d.Margin = new Thickness(0, 1, 0, 0);
            st.Children.Add(d);
            if (action != null) st.Children.Add(action);
            Grid.SetColumn(st, 1);
            g.Children.Add(st);
            return g;
        }

        private static TextBox FindText(DependencyObject root)
        {
            if (root == null) return null;
            var tb = root as TextBox;
            if (tb != null) return tb;
            int n = 0; try { n = VisualTreeHelper.GetChildrenCount(root); } catch { }
            for (int i = 0; i < n; i++)
            {
                var r = FindText(VisualTreeHelper.GetChild(root, i));
                if (r != null) return r;
            }
            return null;
        }

        // ------------------------------------------------------------------ 用户动作

        private static void LaunchGame()
        {
            try
            {
                var inst = KclUtil.Selected;
                if (inst == null) { KclHub.ShowToast(KclL.T("请先在版本管理或主页选择要启动的实例", "Select an instance first"), true); return; }
                try { KclHub.Close(); } catch { }
                KclUtil.LaunchInstance(inst, false);
            }
            catch (Exception ex) { _error = "启动游戏失败：" + KclUtil.CleanError(ex); RenderLobby(); }
        }

        private static void PasteCode()
        {
            try
            {
                if (Clipboard.ContainsText())
                {
                    _joinCode = (Clipboard.GetText() ?? "").Trim();
                    if (_codeTb != null) _codeTb.Text = _joinCode;
                }
            }
            catch (Exception ex) { KclHub.ShowToast(KclL.T("读取剪贴板失败：", "Clipboard read failed: ") + ex.Message, true); }
        }

        private static void CopyShare()
        {
            string share = ShareValue;
            if (string.IsNullOrEmpty(share)) return;
            try
            {
                Clipboard.SetText(share);
                _copiedAt = DateTime.UtcNow;
                KclHub.ShowToast(KclL.T("已复制", "Copied"));
                RenderLobby();
                var t = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(1650) };
                t.Tick += (s, e) => { t.Stop(); try { if (Stage == LobbyStage.Room) RenderLobby(); } catch { } };
                t.Start();
            }
            catch (Exception ex) { KclHub.ShowToast(KclL.T("复制失败：", "Copy failed: ") + ex.Message, true); }
        }

        private static async Task EnableAsync()
        {
            if (_busy) return;
            _error = ""; _notice = "";
            SetBusy(KclL.T("正在准备陶瓦联机组件…", "Preparing Terracotta component…"));
            try
            {
                var rel = SelectedRelease();
                string exe = await EnsureComponentAsync();
                UpdateBusyText(KclL.T("正在启动陶瓦联机组件…", "Starting Terracotta component…"));
                Conn c = null;
                try
                {
                    c = await Conn.StartAsync(exe, rel.Version);
                }
                catch (Exception ex)
                {
                    if (!rel.IsBundled)
                    {
                        // 上游新版无法启动：自动改回 0.4.2 适配版
                        try { File.Delete(Path.Combine(ComponentRoot, "selected.json")); } catch { }
                        _selectedOverride = null;
                        _health = -1;
                        _conn = null; _room = null;
                        _error = KclL.T("陶瓦联机 " + rel.Version + " 未能正常启动，已改回启动器适配的 0.4.2，请重新启用。", "Terracotta " + rel.Version + " failed to start; rolled back to bundled 0.4.2. Please enable again.");
                        try { await RefreshHealthInternalAsync(); } catch { }
                        return;
                    }
                    throw;
                }
                _conn = c;
                _room = await c.ReadAsync();
                _pollFailures = 0;
                _health = 1;
                _notice = "";
                _error = "";
            }
            catch (Exception ex)
            {
                _error = DescribeError(ex);
                if (_conn == null) { }
            }
            finally
            {
                _busy = false; _busyLabel = "";
                RenderLobby();
            }
        }

        private static async Task RestartSessionAsync()
        {
            if (_busy) return;
            await StopConnectionAsync();
            _room = null; _error = ""; _notice = "";
            await EnableAsync();
        }

        private static async Task CreateAsync()
        {
            if (_busy || _conn == null) return;
            _error = "";
            SetBusy(KclL.T("正在发起建房…", "Creating room…"));
            try
            {
                await _conn.CreateAsync(PlayerName());
                await RefreshRoomAsync();
            }
            catch (Exception ex) { _error = DescribeError(ex); }
            finally { _busy = false; _busyLabel = ""; RenderLobby(); }
        }

        private static async Task JoinAsync()
        {
            if (_busy || _conn == null) return;
            string code = (_joinCode ?? "").Trim();
            if (code.Length == 0) { KclHub.ShowToast(KclL.T("请先粘贴或输入房间码", "Enter or paste a room code first"), true); return; }
            _error = "";
            SetBusy(KclL.T("正在加入房间…", "Joining room…"));
            try
            {
                await _conn.JoinAsync(code, PlayerName());
                await RefreshRoomAsync();
            }
            catch (Exception ex) { _error = DescribeError(ex); }
            finally { _busy = false; _busyLabel = ""; RenderLobby(); }
        }

        private static async Task LeaveAsync()
        {
            if (_busy || _conn == null) return;
            _error = "";
            SetBusy(Stage == LobbyStage.Room ? KclL.T("正在退出房间…", "Leaving room…") : KclL.T("正在返回大厅…", "Back to lobby…"));
            try
            {
                await _conn.LeaveAsync();
                await RefreshRoomAsync();
            }
            catch (Exception ex) { _error = DescribeError(ex); }
            finally { _busy = false; _busyLabel = ""; RenderLobby(); }
        }

        private static async Task RefreshRoomAsync()
        {
            if (_conn == null) { _room = null; return; }
            try { _room = await _conn.ReadAsync(); _pollFailures = 0; } catch { }
        }

        private static async Task PollAsync()
        {
            if (_polling || _busy || _conn == null) return;
            _polling = true;
            try
            {
                var conn = _conn;
                var room = await conn.ReadAsync();
                if (!ReferenceEquals(conn, _conn)) return;
                _pollFailures = 0;
                bool changed = _room == null || room.Index != _room.Index || room.State != _room.State || room.ErrorType != _room.ErrorType
                    || room.Code != _room.Code || room.Address != _room.Address || (room.Players != null ? room.Players.Count : 0) != (_room.Players != null ? _room.Players.Count : 0);
                if (changed) { _room = room; RenderLobby(); }
            }
            catch (Exception ex)
            {
                _pollFailures++;
                if (_pollFailures >= 5 && _conn != null)
                {
                    await StopConnectionAsync();
                    _error = KclL.T("与陶瓦联机组件的连接已中断，请重新启用。", "Lost connection to the Terracotta helper; please enable again.");
                    RenderLobby();
                }
            }
            finally { _polling = false; }
        }

        private static async Task StopConnectionAsync()
        {
            var c = _conn;
            _conn = null; _room = null; _pollFailures = 0;
            if (c != null)
            {
                try { await c.StopAsync(); } catch { }
            }
        }

        private static async Task VerifyHealthClickAsync()
        {
            if (_busy) return;
            bool ok = await RefreshHealthAsync(true);
            KclHub.ShowToast(ok ? KclL.T("组件文件完好", "Component files intact") : (_health == 0 ? KclL.T("组件尚未安装", "Component not installed") : KclL.T("组件文件损坏，请点「下载 / 修复组件」", "Component damaged; use Download / repair")), !ok);
        }

        private static async Task<bool> RefreshHealthAsync(bool render)
        {
            try
            {
                bool ok = await RefreshHealthInternalAsync();
                if (render) RenderLobby();
                return ok;
            }
            catch { return false; }
        }

        private static async Task<bool> RefreshHealthInternalAsync()
        {
            var rel = SelectedRelease();
            int h = await Task.Run(() => ComputeHealth(rel));
            _health = h;
            return h == 1;
        }

        private static int ComputeHealth(Release rel)
        {
            try
            {
                string dir = InstallDir(rel);
                string exe = Path.Combine(dir, rel.ExecutableName);
                string dll = Path.Combine(dir, "VCRUNTIME140.DLL");
                bool hasExe = File.Exists(exe), hasDll = File.Exists(dll);
                if (!hasExe && !hasDll) return 0;
                if (!hasExe || !hasDll) return 2;
                if (!string.IsNullOrEmpty(rel.ExecutableHash) && !string.Equals(Sha256File(exe), rel.ExecutableHash, StringComparison.OrdinalIgnoreCase)) return 2;
                if (!string.IsNullOrEmpty(rel.RuntimeHash) && !string.Equals(Sha256File(dll), rel.RuntimeHash, StringComparison.OrdinalIgnoreCase)) return 2;
                return 1;
            }
            catch { return 2; }
        }

        private static async Task DownloadComponentOnlyAsync()
        {
            if (_busy) return;
            _error = ""; _notice = "";
            SetBusy(KclL.T("正在下载并校验陶瓦联机组件…", "Downloading and verifying component…"));
            try
            {
                await EnsureComponentAsync();
                await RefreshHealthInternalAsync();
                _notice = KclL.T("组件已就绪，可点击「启用陶瓦联机」。", "Component is ready; click Enable Terracotta.");
            }
            catch (Exception ex) { _error = DescribeError(ex); }
            finally { _busy = false; _busyLabel = ""; RenderLobby(); }
        }

        private static async Task UninstallComponentAsync()
        {
            if (_busy) return;
            if (Stage == LobbyStage.Room || Stage == LobbyStage.Connecting)
            {
                KclHub.ShowToast(KclL.T("请先退出房间再卸载组件", "Leave the room before uninstalling"), true);
                return;
            }
            _error = ""; _notice = "";
            SetBusy(KclL.T("正在卸载陶瓦联机组件…", "Uninstalling component…"));
            try
            {
                await StopConnectionAsync();
                var rel = SelectedRelease();
                string dir = InstallDir(rel);
                try { File.Delete(Path.Combine(dir, rel.ExecutableName)); } catch { }
                try { File.Delete(Path.Combine(dir, "VCRUNTIME140.DLL")); } catch { }
                try { File.Delete(Path.Combine(ComponentRoot, "selected.json")); } catch { }
                _selectedOverride = null;
                _health = -1;
                await RefreshHealthInternalAsync();
                _notice = KclL.T("已卸载当前组件文件。", "Component files removed.");
            }
            catch (Exception ex) { _error = DescribeError(ex); }
            finally { _busy = false; _busyLabel = ""; RenderLobby(); }
        }

        private static async Task UseBundledAsync()
        {
            if (_busy) return;
            _error = ""; _notice = "";
            SetBusy(KclL.T("正在改回陶瓦联机 0.4.2…", "Switching back to 0.4.2…"));
            try
            {
                await StopConnectionAsync();
                try { File.Delete(Path.Combine(ComponentRoot, "selected.json")); } catch { }
                _selectedOverride = null;
                await RefreshHealthInternalAsync();
                _notice = KclL.T("已改回启动器适配的 0.4.2。", "Switched back to bundled 0.4.2.");
                _checkedAt = null;
            }
            catch (Exception ex) { _error = DescribeError(ex); }
            finally { _busy = false; _busyLabel = ""; RenderLobby(); }
        }

        private static async Task CheckUpdatesAsync()
        {
            if (_busy) return;
            _error = ""; _updateError = ""; _notice = "";
            SetBusy(KclL.T("正在检查陶瓦联机更新…", "Checking for Terracotta updates…"));
            try
            {
                using (var client = new HttpClient { Timeout = TimeSpan.FromSeconds(15) })
                {
                    client.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", "KCL-PRO/1.3");
                    client.DefaultRequestHeaders.TryAddWithoutValidation("Accept", "application/vnd.github+json");
                    HttpResponseMessage resp;
                    try { resp = await client.GetAsync("https://api.github.com/repos/burningtnt/Terracotta/releases/latest"); }
                    catch { throw new IOException(KclL.T("无法连接 GitHub，请检查网络后重试。", "Cannot reach GitHub; check your network and retry.")); }
                    using (resp)
                    {
                        int code = (int)resp.StatusCode;
                        if (code == 403 || code == 429) throw new IOException(KclL.T("GitHub 暂时限制了查询次数，请稍后再试。", "GitHub rate limit reached; try again later."));
                        if (!resp.IsSuccessStatusCode) throw new IOException(KclL.T("检查更新失败（HTTP ", "Update check failed (HTTP ") + code + "）。");
                        string txt = await resp.Content.ReadAsStringAsync();
                        if (txt.Length > 1048576) throw new InvalidDataException("发布信息过大。");
                        _upstream = ParseUpstream(txt, CurrentArch());
                        _checkedAt = DateTime.Now;
                    }
                }
            }
            catch (Exception ex) { _updateError = DescribeError(ex); }
            finally { _busy = false; _busyLabel = ""; RenderLobby(); }
        }

        private static Upstream ParseUpstream(string json, string arch)
        {
            var u = new Upstream();
            Dictionary<string, object> root;
            try { root = KclStore.Serializer.Deserialize<Dictionary<string, object>>(json); }
            catch { throw new InvalidDataException("无法解析 GitHub 发布信息。"); }
            if (root == null) throw new InvalidDataException("无法解析 GitHub 发布信息。");
            string tag = GetStr(root, "tag_name");
            string ver = tag.StartsWith("v", StringComparison.OrdinalIgnoreCase) ? tag.Substring(1) : tag;
            if (!IsValidVersion(ver)) throw new InvalidDataException(KclL.T("上游最新发布的版本号无法识别。", "Unrecognized upstream version."));
            u.Version = ver;
            DateTime dt;
            if (DateTime.TryParse(GetStr(root, "published_at"), out dt)) u.Published = dt;
            string html = GetStr(root, "html_url");
            if (html.StartsWith("https://github.com/burningtnt/Terracotta/releases/", StringComparison.Ordinal)) u.PageUrl = html;
            u.Notes = GetStr(root, "body");

            string expected = "terracotta-" + ver + "-windows-" + arch + "-pkg.tar.gz";
            object assetsObj;
            var assets = root.TryGetValue("assets", out assetsObj) ? assetsObj as System.Collections.IEnumerable : null;
            Dictionary<string, object> asset = null;
            if (assets != null)
            {
                foreach (var a in assets)
                {
                    var ad = a as Dictionary<string, object>;
                    if (ad != null && GetStr(ad, "name") == expected) { asset = ad; break; }
                }
            }
            if (asset == null) { u.Unavailable = KclL.T("这个版本没有提供适用于本机的 Windows 安装包。", "No Windows package for this machine in this release."); return u; }
            string expectedUrl = ReleasePrefix + "v" + ver + "/" + expected;
            if (GetStr(asset, "browser_download_url") != expectedUrl) { u.Unavailable = KclL.T("安装包不在陶瓦联机项目的发布地址下，已拒绝。", "Package URL is not under the official Terracotta release path."); return u; }
            long size = 0;
            object sz;
            if (asset.TryGetValue("size", out sz) && sz != null) { try { size = Convert.ToInt64(sz); } catch { } }
            if (size <= 0 || size > MaxArchiveSize) { u.Unavailable = KclL.T("安装包大小异常，已拒绝。", "Invalid package size."); return u; }
            string digest = GetStr(asset, "digest");
            if (!(digest != null && digest.Length == 71 && digest.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase)))
            { u.Unavailable = KclL.T("上游没有为安装包提供 SHA-256 校验值，无法安全安装。", "Upstream did not provide a SHA-256 digest."); return u; }
            string hash = digest.Substring(7).ToUpperInvariant();
            if (!IsSha256(hash)) { u.Unavailable = KclL.T("上游 SHA-256 校验值格式无效。", "Invalid upstream SHA-256 digest."); return u; }
            u.Package = new Release
            {
                Version = ver,
                Architecture = arch,
                Size = size,
                ArchiveHash = hash,
                Source = expectedUrl,
                ExecutableHash = null,
                RuntimeHash = null
            };
            return u;
        }

        private static async Task InstallUpstreamAsync(Release package)
        {
            if (_busy || package == null || package.IsBundled) return;
            if (!IsValidVersion(package.Version) || package.Architecture != CurrentArch() || !IsSha256(package.ArchiveHash) || package.Size <= 0 || package.Size > MaxArchiveSize
                || package.Source != ReleasePrefix + "v" + package.Version + "/" + package.ArchiveName)
            {
                _updateError = KclL.T("陶瓦联机更新的安装包信息无效。", "Invalid update package metadata.");
                RenderLobby();
                return;
            }
            _error = ""; _updateError = ""; _notice = "";
            SetBusy(KclL.T("正在下载陶瓦联机 ", "Downloading Terracotta ") + package.Version + "…");
            try
            {
                await StopConnectionAsync();
                byte[] data = await DownloadVerifiedAsync(package, null);
                string arch = package.Architecture;
                string installDir = InstallDir(package);
                Directory.CreateDirectory(installDir);
                string stage = Path.Combine(installDir, "stage-" + Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(stage);
                string exeTmp = Path.Combine(stage, package.ExecutableName);
                string dllTmp = Path.Combine(stage, "VCRUNTIME140.DLL");
                UpdateBusyText(KclL.T("正在校验并解压组件…", "Verifying and extracting component…"));
                await Task.Run(() => ExtractTarGz(data, package.ExecutableName, exeTmp, dllTmp));
                string exeHash = Sha256File(exeTmp);
                string dllHash = Sha256File(dllTmp);
                string exeFinal = Path.Combine(installDir, package.ExecutableName);
                string dllFinal = Path.Combine(installDir, "VCRUNTIME140.DLL");
                try { if (File.Exists(exeFinal)) File.Delete(exeFinal); } catch { }
                try { if (File.Exists(dllFinal)) File.Delete(dllFinal); } catch { }
                File.Move(exeTmp, exeFinal);
                File.Move(dllTmp, dllFinal);
                try { Directory.Delete(stage, true); } catch { }
                var installed = new Release
                {
                    Version = package.Version,
                    Architecture = arch,
                    Size = package.Size,
                    ArchiveHash = package.ArchiveHash,
                    Source = package.Source,
                    ExecutableHash = exeHash,
                    RuntimeHash = dllHash
                };
                WriteSelected(installed);
                _selectedOverride = installed;
                _health = 1;
                _notice = KclL.T("已安装陶瓦联机 " + installed.Version + "，回到联机大厅启用即可使用。", "Installed Terracotta " + installed.Version + "; enable it from the lobby.");
            }
            catch (Exception ex) { _updateError = DescribeError(ex); }
            finally { _busy = false; _busyLabel = ""; RenderLobby(); }
        }

        private static string DescribeError(Exception ex)
        {
            if (ex == null) return "未知错误";
            if (ex is TimeoutException || ex is IOException || ex is InvalidDataException || ex is ArgumentException) return ex.Message;
            if (ex is HttpRequestException) return KclL.T("无法连接下载服务器，请检查网络后重试。", "Cannot reach the download server; check network and retry.");
            return KclUtil.CleanError(ex);
        }

        // ------------------------------------------------------------------ 组件发行版与安装

        private static string CurrentArch()
        {
            string arch = "";
            try { arch = Environment.GetEnvironmentVariable("PROCESSOR_ARCHITECTURE") ?? ""; } catch { }
            if (arch.IndexOf("ARM64", StringComparison.OrdinalIgnoreCase) >= 0) return "arm64";
            return "x86_64";
        }

        private static Release Bundled()
        {
            string arch = CurrentArch();
            string fn = "v0.4.2/terracotta-0.4.2-windows-" + arch + "-pkg.tar.gz";
            var r = new Release
            {
                Version = BundledVersion,
                Architecture = arch,
                Source = ReleasePrefix + fn,
                Size = arch == "x86_64" ? 8135914L : 7211225L,
                ArchiveHash = arch == "x86_64" ? "07EBE139E3CA5F74576E58B1A96EFE59ABDFBE148D3F1A49BFDCA8B6F70745F0" : "ACFAB0A87A02DEDC6DAB7C05303186C8907F56F815548B693FB3324358DA7D14",
                ExecutableHash = arch == "x86_64" ? "74C10568A7FEA9C1D38CF8D2D4CA90BAF1517F8E5A26C63D3349DB70BC449796" : "782C2FA911488D487447694ACCA6B17FA68304C87023FB6814B83A167FC2845F",
                RuntimeHash = arch == "x86_64" ? "475AB98B7722E965BD38C8FA6ED23502309582CCF294FF1061CB290C7988F0D1" : "606CE12F558832EBFD9389DC48C57964AC90EAFAB72721A083E062AFD3688626"
            };
            return r;
        }

        private static bool IsValidVersion(string v)
        {
            return !string.IsNullOrEmpty(v) && Regex.IsMatch(v, "\\A[0-9]{1,4}\\.[0-9]{1,4}\\.[0-9]{1,6}\\z");
        }

        private static bool IsSha256(string s)
        {
            return !string.IsNullOrEmpty(s) && s.Length == 64 && Regex.IsMatch(s, "\\A[0-9A-F]{64}\\z", RegexOptions.IgnoreCase);
        }

        private static Release SelectedRelease()
        {
            if (_selectedOverride != null) return _selectedOverride;
            var bundled = Bundled();
            try
            {
                string receipt = Path.Combine(ComponentRoot, "selected.json");
                if (!File.Exists(receipt) || new FileInfo(receipt).Length > 8192) return bundled;
                var d = KclStore.Serializer.Deserialize<Dictionary<string, object>>(File.ReadAllText(receipt, Encoding.UTF8));
                if (d == null) return bundled;
                string ver = GetStr(d, "version");
                string arch = GetStr(d, "architecture");
                string source = GetStr(d, "source");
                string ah = GetStr(d, "archiveHash").ToUpperInvariant();
                string eh = GetStr(d, "executableHash").ToUpperInvariant();
                string rh = GetStr(d, "runtimeHash").ToUpperInvariant();
                long size = 0;
                object sz;
                if (d.TryGetValue("size", out sz) && sz != null) { try { size = Convert.ToInt64(sz); } catch { } }
                if (!IsValidVersion(ver) || ver == BundledVersion || arch != bundled.Architecture || size <= 0 || size > MaxArchiveSize) return bundled;
                if (!IsSha256(ah) || !IsSha256(eh) || !IsSha256(rh)) return bundled;
                if (source != ReleasePrefix + "v" + ver + "/terracotta-" + ver + "-windows-" + arch + "-pkg.tar.gz") return bundled;
                return new Release { Version = ver, Architecture = arch, Size = size, ArchiveHash = ah, ExecutableHash = eh, RuntimeHash = rh, Source = source };
            }
            catch { return bundled; }
        }

        private static string InstallDir(Release rel)
        {
            return Path.Combine(ComponentRoot, rel.Version + "-" + rel.Architecture);
        }

        private static bool HasCachedComponent()
        {
            var rel = SelectedRelease();
            string dir = InstallDir(rel);
            return File.Exists(Path.Combine(dir, rel.ExecutableName)) && File.Exists(Path.Combine(dir, "VCRUNTIME140.DLL"));
        }

        private static async Task<string> EnsureComponentAsync()
        {
            var rel = SelectedRelease();
            string dir = InstallDir(rel);
            string exe = Path.Combine(dir, rel.ExecutableName);
            string dll = Path.Combine(dir, "VCRUNTIME140.DLL");
            if (ComputeHealth(rel) == 1) return exe;

            Directory.CreateDirectory(dir);
            string stage = Path.Combine(dir, "stage-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(stage);
            try
            {
                byte[] data = await DownloadVerifiedAsync(rel, pct => UpdateBusyText(KclL.T("正在下载陶瓦联机 ", "Downloading Terracotta ") + rel.Version + "… " + (int)Math.Round(pct * 100) + "%"));
                UpdateBusyText(KclL.T("正在校验并解压陶瓦联机组件…", "Verifying and extracting Terracotta…"));
                string exeTmp = Path.Combine(stage, rel.ExecutableName);
                string dllTmp = Path.Combine(stage, "VCRUNTIME140.DLL");
                await Task.Run(() => ExtractTarGz(data, rel.ExecutableName, exeTmp, dllTmp));
                string exeHash = Sha256File(exeTmp);
                string dllHash = Sha256File(dllTmp);
                if (!string.IsNullOrEmpty(rel.ExecutableHash) && !string.Equals(exeHash, rel.ExecutableHash, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("陶瓦联机组件的可执行文件 SHA-256 校验失败。");
                if (!string.IsNullOrEmpty(rel.RuntimeHash) && !string.Equals(dllHash, rel.RuntimeHash, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("陶瓦联机运行库 VCRUNTIME140.DLL 的 SHA-256 校验失败。");
                if (File.Exists(exe)) { try { File.Delete(exe); } catch { } }
                if (File.Exists(dll)) { try { File.Delete(dll); } catch { } }
                File.Move(exeTmp, exe);
                File.Move(dllTmp, dll);
                return exe;
            }
            finally
            {
                try { Directory.Delete(stage, true); } catch { }
            }
        }

        private static async Task<byte[]> DownloadVerifiedAsync(Release rel, Action<double> progress)
        {
            var sources = new List<string>();
            if (rel.IsBundled)
            {
                sources.Add(ReleasePrefix + "v0.4.2/terracotta-0.4.2-windows-" + rel.Architecture + "-pkg.tar.gz");
                sources.Add("https://gitee.com/burningtnt/Terracotta/releases/download/v0.4.2/terracotta-0.4.2-windows-" + rel.Architecture + "-pkg.tar.gz");
            }
            else sources.Add(rel.Source);

            Exception last = null;
            foreach (var url in sources.Distinct())
            {
                try
                {
                    using (var client = new HttpClient { Timeout = TimeSpan.FromMinutes(3) })
                    {
                        client.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", "KCL-PRO/1.3");
                        using (var resp = await client.GetAsync(url, HttpCompletionOption.ResponseHeadersRead))
                        {
                            if (!resp.IsSuccessStatusCode) throw new IOException("下载失败（HTTP " + (int)resp.StatusCode + "）");
                            long total = rel.Size;
                            object cl = resp.Content.Headers.ContentLength;
                            using (var stream = await resp.Content.ReadAsStreamAsync())
                            using (var ms = new MemoryStream())
                            {
                                byte[] buf = new byte[65536];
                                int n;
                                var lastReport = Stopwatch.StartNew();
                                while ((n = await stream.ReadAsync(buf, 0, buf.Length)) > 0)
                                {
                                    ms.Write(buf, 0, n);
                                    if (ms.Length > MaxArchiveSize) throw new InvalidDataException("陶瓦联机安装包超过大小上限。");
                                    if (progress != null && lastReport.ElapsedMilliseconds > 110)
                                    {
                                        lastReport.Restart();
                                        try { progress(Math.Min(0.99, (double)ms.Length / Math.Max(1, rel.Size))); } catch { }
                                    }
                                }
                                byte[] data = ms.ToArray();
                                if (data.Length != rel.Size) throw new InvalidDataException(KclL.T("陶瓦联机安装包大小不符。", "Archive size mismatch."));
                                string hash = Sha256Bytes(data);
                                if (!string.Equals(hash, rel.ArchiveHash, StringComparison.OrdinalIgnoreCase))
                                    throw new InvalidDataException(KclL.T("陶瓦联机安装包的 SHA-256 校验失败。", "Archive SHA-256 verification failed."));
                                if (progress != null) { try { progress(1.0); } catch { } }
                                return data;
                            }
                        }
                    }
                }
                catch (Exception ex)
                {
                    last = ex;
                    Boot.Log("terracotta download failed (" + url + "): " + ex.Message);
                }
            }
            throw last ?? new IOException("陶瓦联机组件下载失败。");
        }

        private static void WriteSelected(Release rel)
        {
            Directory.CreateDirectory(ComponentRoot);
            var d = new Dictionary<string, object>
            {
                { "version", rel.Version }, { "architecture", rel.Architecture }, { "size", rel.Size },
                { "source", rel.Source }, { "archiveHash", rel.ArchiveHash },
                { "executableHash", rel.ExecutableHash }, { "runtimeHash", rel.RuntimeHash }
            };
            string receipt = Path.Combine(ComponentRoot, "selected.json");
            string tmp = receipt + ".tmp";
            File.WriteAllText(tmp, KclStore.Serializer.Serialize(d), new UTF8Encoding(false));
            if (File.Exists(receipt)) File.Delete(receipt);
            File.Move(tmp, receipt);
        }

        private static string GetStr(Dictionary<string, object> d, string key)
        {
            object v;
            if (d == null || !d.TryGetValue(key, out v) || v == null) return "";
            return Convert.ToString(v) ?? "";
        }

        private static int CompareVersions(string a, string b)
        {
            Version va, vb;
            if (Version.TryParse(a, out va) && Version.TryParse(b, out vb)) return va.CompareTo(vb);
            return string.CompareOrdinal(a, b);
        }

        // ------------------------------------------------------------------ 校验 / 解压

        private static string Sha256Bytes(byte[] data)
        {
            using (var sha = SHA256.Create())
            {
                return BitConverter.ToString(sha.ComputeHash(data)).Replace("-", "").ToUpperInvariant();
            }
        }

        private static string Sha256File(string path)
        {
            using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            using (var sha = SHA256.Create())
            {
                return BitConverter.ToString(sha.ComputeHash(fs)).Replace("-", "").ToUpperInvariant();
            }
        }

        /// <summary>解压 .tar.gz 中的可执行文件与 VCRUNTIME140.DLL（.NET Framework 4.8 无 System.Formats.Tar，手工解析）。</summary>
        private static void ExtractTarGz(byte[] archive, string exeName, string exeOut, string dllOut)
        {
            byte[] tar;
            using (var gz = new GZipStream(new MemoryStream(archive, false), CompressionMode.Decompress))
            using (var outMs = new MemoryStream())
            {
                gz.CopyTo(outMs, 65536);
                tar = outMs.ToArray();
            }
            bool gotExe = false, gotDll = false;
            long offset = 0;
            string longName = null;
            while (offset + 512 <= tar.Length)
            {
                int o = (int)offset;
                // 全零块表示归档结束
                bool allZero = true;
                for (int i = 0; i < 512; i++) { if (tar[o + i] != 0) { allZero = false; break; } }
                if (allZero) break;

                string name = ReadCString(tar, o, 100);
                string sizeText = ReadCString(tar, o + 124, 12).Trim();
                long size = 0;
                try { size = Convert.ToInt64(sizeText.Length == 0 ? "0" : sizeText, 8); } catch { try { size = Convert.ToInt64(sizeText); } catch { size = 0; } }
                if (size < 0) throw new InvalidDataException("陶瓦联机安装包格式无效。");
                char type = (char)tar[o + 156];
                long dataStart = offset + 512;
                if (dataStart + size > tar.Length) throw new InvalidDataException("陶瓦联机安装包被截断。");

                if (type == 'L') // GNU longname
                {
                    longName = Encoding.UTF8.GetString(tar, (int)dataStart, (int)size).TrimEnd('\0');
                }
                else if (type == 'x' || type == 'g' || type == 'K')
                {
                    // PAX 扩展头：尝试解析 path=
                    if (type == 'x')
                    {
                        string pax = Encoding.UTF8.GetString(tar, (int)dataStart, (int)size);
                        foreach (var line in pax.Split('\n'))
                        {
                            int sp = line.IndexOf(' ');
                            if (sp > 0 && line.Substring(sp + 1).StartsWith("path=", StringComparison.Ordinal))
                                longName = line.Substring(sp + 1).Substring(5).TrimEnd('\0');
                        }
                    }
                }
                else
                {
                    string effective = !string.IsNullOrEmpty(longName) ? longName : name;
                    longName = null;
                    effective = effective.Replace('\\', '/');
                    while (effective.StartsWith("./", StringComparison.Ordinal)) effective = effective.Substring(2);
                    effective = effective.TrimStart('/');
                    bool isFile = type == '0' || type == '\0' || type == '7';
                    if (isFile && (effective == exeName || effective.EndsWith("/" + exeName, StringComparison.Ordinal)))
                    {
                        using (var fs = new FileStream(exeOut, FileMode.Create, FileAccess.Write, FileShare.None))
                            fs.Write(tar, (int)dataStart, (int)size);
                        gotExe = true;
                    }
                    else if (isFile && (effective == "VCRUNTIME140.DLL" || effective.EndsWith("/VCRUNTIME140.DLL", StringComparison.OrdinalIgnoreCase)))
                    {
                        using (var fs = new FileStream(dllOut, FileMode.Create, FileAccess.Write, FileShare.None))
                            fs.Write(tar, (int)dataStart, (int)size);
                        gotDll = true;
                    }
                }
                offset = dataStart + ((size + 511) / 512) * 512;
            }
            if (!gotExe || !gotDll || !File.Exists(exeOut) || !File.Exists(dllOut))
                throw new InvalidDataException("陶瓦联机安装包缺少组件文件或格式无效。");
        }

        private static string ReadCString(byte[] buf, int offset, int count)
        {
            int len = 0;
            while (len < count && buf[offset + len] != 0) len++;
            return Encoding.UTF8.GetString(buf, offset, len);
        }
    }
}