using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using PCL;

namespace KclGlass
{
    internal sealed class AccountRecord
    {
        public string Id;
        public string Name;
        public string Type = "legacy"; // ms / legacy / nide
        public string Server;
        public string Email;
        public int Bg;
        public Dictionary<string, object> Cache = new Dictionary<string, object>();
    }

    /// <summary>账号中心（7）与皮肤/披风库（8/9）。</summary>
    internal static class AccountsPro
    {
        private static readonly string AccountsFile = Path.Combine(KclStore.DataDir, "accounts.json");
        private static readonly string SkinsFile = Path.Combine(KclStore.DataDir, "skins.json");
        private static readonly string SkinDir = Path.Combine(KclStore.DataDir, "skins");
        private static readonly string CapeDir = Path.Combine(KclStore.DataDir, "capes");
        private static readonly string[] BgPresets =
        {
            "0", "1", "2", "3", "4", "5"
        };
        private static readonly Color[][] BgColors =
        {
            new[] { Color.FromRgb(0x1F, 0x4E, 0x9A), Color.FromRgb(0x0D, 0x2A, 0x54) },
            new[] { Color.FromRgb(0x7A, 0x35, 0x9A), Color.FromRgb(0x2A, 0x16, 0x50) },
            new[] { Color.FromRgb(0x0E, 0x7A, 0x6A), Color.FromRgb(0x07, 0x33, 0x33) },
            new[] { Color.FromRgb(0x9A, 0x52, 0x20), Color.FromRgb(0x47, 0x21, 0x10) },
            new[] { Color.FromRgb(0xC0, 0x3A, 0x6A), Color.FromRgb(0x4A, 0x12, 0x30) },
            new[] { Color.FromRgb(0x4A, 0x55, 0x6A), Color.FromRgb(0x16, 0x1C, 0x28) }
        };

        // ------------------------------------------------------------------ 账号读写

        private static List<AccountRecord> LoadAccounts()
        {
            var list = KclStore.ReadJson<List<AccountRecord>>(AccountsFile, new List<AccountRecord>());
            return list ?? new List<AccountRecord>();
        }

        private static void SaveAccounts(List<AccountRecord> list)
        {
            KclStore.WriteJson(AccountsFile, list ?? new List<AccountRecord>());
        }

        private static Dictionary<string, object> SnapshotRegistry()
        {
            var d = new Dictionary<string, object>();
            try
            {
                using (var key = Registry.CurrentUser.OpenSubKey(@"Software\PCL"))
                {
                    if (key == null) return d;
                    foreach (var name in key.GetValueNames())
                    {
                        if (name == null) continue;
                        if (!(name.StartsWith("Cache", StringComparison.Ordinal) || name.Contains("Login"))) continue;
                        try
                        {
                            var v = key.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
                            if (v is int || v is string) d[name] = v;
                            else if (v != null) d[name] = v.ToString();
                        }
                        catch { }
                    }
                }
            }
            catch { }
            return d;
        }

        private static string RegString(Dictionary<string, object> d, string key)
        {
            object v;
            if (d != null && d.TryGetValue(key, out v) && v != null) return Convert.ToString(v);
            return "";
        }

        private static int RegInt(Dictionary<string, object> d, string key, int def = 0)
        {
            object v;
            if (d != null && d.TryGetValue(key, out v) && v != null)
            {
                try { return Convert.ToInt32(v); } catch { }
            }
            return def;
        }

        private static string CurrentPlayerName(int loginType, Dictionary<string, object> reg)
        {
            try
            {
                // 优先走 PCL 的 Settings.Get：它会用 DPAPI 解密 Registry(Encrypted) 缓存；
                // 直接读注册表拿到的是密文（如 XtMwgo...==），会显示成乱码。
                if (loginType == 5)
                {
                    string n = "";
                    try { n = Settings.Get<string>("CacheMsV2Name"); } catch { }
                    if (string.IsNullOrWhiteSpace(n)) n = RegString(reg, "CacheMsV2Name");
                    return n ?? "";
                }
                if (loginType == 2)
                {
                    string n = "";
                    try { n = Settings.Get<string>("CacheNideName"); } catch { }
                    if (string.IsNullOrWhiteSpace(n)) n = RegString(reg, "CacheNideName");
                    return n ?? "";
                }
                string legacy = "";
                try { legacy = Settings.Get<string>("LoginLegacyName"); } catch { }
                if (string.IsNullOrWhiteSpace(legacy)) legacy = RegString(reg, "LoginLegacyName");
                return legacy ?? "";
            }
            catch { return ""; }
        }

        private static string TypeLabel(string type)
        {
            if (type == "ms") return KclL.T("正版", "Microsoft");
            if (type == "nide") return KclL.T("外置 / Yggdrasil", "Yggdrasil");
            return KclL.T("离线", "Offline");
        }

        private static int TypeCode(string type) { return type == "ms" ? 5 : type == "nide" ? 2 : 0; }

        private static AccountRecord EnsureCurrentAccount(List<AccountRecord> accounts)
        {
            int lt = 0;
            try { lt = Settings.Get<int>("LoginType"); } catch { }
            var reg = SnapshotRegistry();
            if (reg.ContainsKey("LoginType")) lt = RegInt(reg, "LoginType", lt);
            string name = CurrentPlayerName(lt, reg);
            string type = lt == 5 ? "ms" : lt == 2 ? "nide" : "legacy";
            if (string.IsNullOrWhiteSpace(name))
            {
                // 可能未登录；不再凭空创建
                return null;
            }
            // 如果缓存里的微软账号已退出（无 CacheMsV2Access / 无 UUID），将当前视为未登录
            if (type == "ms" && string.IsNullOrEmpty(RegString(reg, "CacheMsV2Uuid"))) return null;
            var cur = accounts.FirstOrDefault(a => a.Type == type && string.Equals(a.Name, name, StringComparison.OrdinalIgnoreCase));
            if (cur == null)
            {
                cur = new AccountRecord { Id = Guid.NewGuid().ToString("N"), Name = name, Type = type, Bg = 0 };
                accounts.Add(cur);
            }
            // 把当前缓存同步进记录
            cur.Cache = reg;
            if (type == "nide")
            {
                cur.Server = RegString(reg, "CacheNideServer");
                cur.Email = RegString(reg, "CacheNideUsername");
            }
            return cur;
        }

        private static bool IsActive(AccountRecord a, int lt, string curName)
        {
            return a != null && TypeCode(a.Type) == lt && string.Equals(a.Name ?? "", curName ?? "", StringComparison.OrdinalIgnoreCase);
        }

        private static void SwitchTo(AccountRecord a, List<AccountRecord> accounts)
        {
            if (a == null) return;
            try
            {
                using (var key = Registry.CurrentUser.CreateSubKey(@"Software\PCL"))
                {
                    if (key != null)
                    {
                        if (a.Cache != null)
                        {
                            foreach (var kv in a.Cache)
                            {
                                try
                                {
                                    if (kv.Value is int) key.SetValue(kv.Key, kv.Value, RegistryValueKind.DWord);
                                    else key.SetValue(kv.Key, Convert.ToString(kv.Value), RegistryValueKind.String);
                                }
                                catch { }
                            }
                        }
                        key.SetValue("LoginType", TypeCode(a.Type), RegistryValueKind.DWord);
                        if (a.Type == "legacy") key.SetValue("LoginLegacyName", a.Name ?? "", RegistryValueKind.String);
                        if (a.Type == "ms") key.SetValue("LoginRemember", 1, RegistryValueKind.DWord);
                    }
                }
            }
            catch (Exception ex) { KclMotion.Toast(KclL.T("写入登录缓存失败：", "Failed to write login cache: ") + KclUtil.CleanError(ex), true); }
            try { Settings.Set("LoginType", TypeCode(a.Type)); } catch { }
            if (a.Type == "legacy") { try { Settings.Set("LoginLegacyName", a.Name ?? ""); } catch { } }
            if (a.Type == "ms") { try { Settings.Set("LoginRemember", true); } catch { } }
            if (a.Type == "nide" && !string.IsNullOrEmpty(a.Server))
            {
                try { Settings.Set("CacheNideServer", a.Server); } catch { }
            }
            RefreshPclLogin();
            SaveAccounts(accounts);
        }

        /// <summary>关闭扩展层并回到 PCL 原生的启动页登录界面（必要时清除当前登录缓存，等同于 PCL 的退出登录）。</summary>
        private static void OpenPclLogin()
        {
            int lt = 0;
            try { lt = Settings.Get<int>("LoginType"); } catch { }
            try { KclHub.Close(); } catch { }
            try
            {
                if (lt == 5)
                {
                    try { ModLaunch.McLoginMsLoader.Cancel(); } catch { }
                    try { Settings.Set("CacheMsV2OAuthRefresh", ""); } catch { }
                    try { Settings.Set("CacheMsV2Access", ""); } catch { }
                    try { Settings.Set("CacheMsV2ProfileJson", ""); } catch { }
                    try { Settings.Set("CacheMsV2Uuid", ""); } catch { }
                    try { Settings.Set("CacheMsV2Name", ""); } catch { }
                    try { Settings.Set("CacheMsV2Expires", 0L); } catch { }
                }
                else if (lt == 2)
                {
                    try { Settings.Set("CacheNideAccess", ""); } catch { }
                    try { ModLaunch.McLoginNideLoader.Input = null; } catch { }
                }
                else if (lt == 3)
                {
                    try { Settings.Set("CacheAuthAccess", ""); } catch { }
                }
                else if (lt == 0)
                {
                    try { Settings.Set("LoginLegacyName", ""); } catch { }
                }
            }
            catch { }
            try { ModMain.FrmMain.PageChange(FormMain.PageType.Launch); } catch { }
            try
            {
                var left = ModMain.FrmLaunchLeft;
                if (left != null)
                {
                    var m = left.GetType().GetMethod("RefreshPage", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance);
                    if (m != null && m.GetParameters().Length == 2) m.Invoke(left, new object[] { false, true });
                }
            }
            catch { }
            RefreshPclLogin();
        }

        private static void RefreshPclLogin()
        {
            try
            {
                var left = ModMain.FrmLaunchLeft;
                if (left == null) return;
                var t = left.GetType();
                var m = t.GetMethod("RefreshPage", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance);
                if (m != null && m.GetParameters().Length == 2) m.Invoke(left, new object[] { false, false });
                var rb = t.GetMethod("RefreshButtonsUI", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance);
                if (rb != null) rb.Invoke(left, null);
                try
                {
                    var main = ModMain.FrmMain;
                    if (main != null)
                    {
                        var rm = main.GetType().GetMethod("Refresh", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance, null, Type.EmptyTypes, null);
                        if (rm != null) rm.Invoke(main, null);
                    }
                }
                catch { }
            }
            catch { }
            try
            {
                var sm = typeof(Skin3D).GetMethod("Sync", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static, null, Type.EmptyTypes, null);
                if (sm != null) sm.Invoke(null, null);
            }
            catch { }
        }

        // ------------------------------------------------------------------ 账号中心页（7）

        public static UIElement BuildAccounts()
        {
            var sp = KclUi.PageStack();
            sp.Children.Add(KclUi.Header(
                KclL.T("账号中心", "Account Center"),
                KclL.T("正版 / 离线 / 外置 Yggdrasil · 多账号切换 · 卡片背景与资料修改", "Microsoft / offline / Yggdrasil · switch, card backgrounds & profile edits")));

            var accounts = LoadAccounts();
            int lt = 0; try { lt = Settings.Get<int>("LoginType"); } catch { }
            var regNow = SnapshotRegistry();
            if (regNow.ContainsKey("LoginType")) lt = RegInt(regNow, "LoginType", lt);
            string curName = CurrentPlayerName(lt, regNow);
            if (lt == 5 && string.IsNullOrEmpty(RegString(regNow, "CacheMsV2Uuid"))) curName = ""; // 已退出
            var current = EnsureCurrentAccount(accounts);
            SaveAccounts(accounts);

            // 当前账号卡片
            var top = new StackPanel();
            if (string.IsNullOrEmpty(curName) || current == null)
            {
                top.Children.Add(KclUi.Label(KclL.T("当前尚未登录", "Not signed in"), 19, true));
                top.Children.Add(KclUi.Label(KclL.T("先在 PCL 左侧完成 Microsoft 正版或离线登录，再回到这里点击「保存当前账号」。", "Sign in with PCL first, then click Save current account."), 11.5, false, true));
                KclUi.AddGap(top, 10);
                var r0 = new WrapPanel();
                r0.Children.Add(KclUi.Button(KclL.T("保存当前账号", "Save current account"), () => SaveCurrent(accounts), true, 12));
                r0.Children.Add(Margin(KclUi.Button(KclL.T("打开 PCL 账号登录", "Open PCL account page"), () =>
                {
                    KclHub.Close();
                    try { OpenPclLogin(); } catch { }
                }, false, 12), 8));
                top.Children.Add(r0);
            }
            else
            {
                var row = new Grid();
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                var left = new StackPanel();
                left.Children.Add(KclUi.Pill(TypeLabel(current.Type), current.Type == "ms" ? KclUi.Good : current.Type == "nide" ? KclUi.Accent2 : KclUi.Accent));
                var nameLbl = KclUi.Label(current.Name ?? "?", 24, true);
                nameLbl.Margin = new Thickness(0, 6, 0, 0);
                left.Children.Add(nameLbl);
                left.Children.Add(KclUi.Label(KclL.T("当前登录账号 · 已记住本次登录缓存", "Active account · cached locally"), 10.8, false, true));
                row.Children.Add(left);
                var acts = new WrapPanel { VerticalAlignment = VerticalAlignment.Center, MaxWidth = 360 };
                acts.Children.Add(KclUi.Button(KclL.T("改名 / 修改玩家名", "Rename / Player name"), () => RenameCurrent(accounts, current), false, 11.5, true));
                acts.Children.Add(Margin(KclUi.Button(KclL.T("修改密码", "Change password"), () => ChangePassword(current), false, 11.5, true), 6));
                acts.Children.Add(Margin(KclUi.Button(KclL.T("切换账号", "Switch account"), () =>
                {
                    KclHub.Close();
                    try { OpenPclLogin(); } catch { }
                }, false, 11.5, true), 6));
                Grid.SetColumn(acts, 1);
                row.Children.Add(acts);
                top.Children.Add(row);
                KclUi.AddGap(top, 10);
                var r1 = new WrapPanel();
                r1.Children.Add(KclUi.Button(KclL.T("保存当前账号到列表", "Save current to list"), () => SaveCurrent(accounts), true, 12));
                r1.Children.Add(Margin(KclUi.Button(KclL.T("打开 PCL 登录页", "Open PCL login"), () =>
                {
                    KclHub.Close();
                    try { OpenPclLogin(); } catch { }
                }, false, 12), 8));
                top.Children.Add(r1);
            }
            sp.Children.Add(KclUi.GlassCard(top, 22, new Thickness(20, 16, 20, 16)));
            KclUi.AddGap(sp, 12);

            // 账号卡片轮播
            var carousel = new StackPanel();
            var ch = new Grid();
            ch.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            ch.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            ch.Children.Add(KclUi.Label(KclL.T("我的账号", "My accounts") + "  (" + accounts.Count + ")", 15, true));
            var scroller = new ScrollViewer
            {
                HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden,
                VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
                CanContentScroll = false
            };
            var cardPanel = new StackPanel { Orientation = Orientation.Horizontal };
            if (accounts.Count == 0)
            {
                cardPanel.Children.Add(KclUi.Label(KclL.T("还没有保存的账号。完成 PCL 登录后点击上方「保存当前账号」。", "No saved accounts yet."), 11.8, false, true));
            }
            foreach (var a in accounts)
            {
                cardPanel.Children.Add(BuildAccountCard(a, accounts, lt, curName));
            }
            scroller.Content = cardPanel;
            ch.Children.Add(KclUi.Label(KclL.T("← 左右滑动卡片 →", "← scroll →"), 10.2, false, true));
            Grid.SetColumn((UIElement)ch.Children[ch.Children.Count - 1], 1);
            var navRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            // 把右侧提示替换为左右按钮
            ch.Children.RemoveAt(1);
            navRow.Children.Add(KclUi.Button("‹", () => scroller.ScrollToHorizontalOffset(Math.Max(0, scroller.HorizontalOffset - 250)), false, 14, true));
            var rightBtn = KclUi.Button("›", () => scroller.ScrollToHorizontalOffset(Math.Min(scroller.ScrollableWidth, scroller.HorizontalOffset + 250)), false, 14, true);
            rightBtn.Margin = new Thickness(6, 0, 0, 0);
            navRow.Children.Add(rightBtn);
            Grid.SetColumn(navRow, 1);
            ch.Children.Add(navRow);
            carousel.Children.Add(ch);
            KclUi.AddGap(carousel, 8);
            carousel.Children.Add(scroller);
            sp.Children.Add(KclUi.GlassCard(carousel, 20, new Thickness(18, 14, 18, 14)));
            KclUi.AddGap(sp, 12);

            // 外置 Yggdrasil 登录
            var yg = new StackPanel();
            yg.Children.Add(KclUi.Label(KclL.T("添加 / 登录外置账号（Yggdrasil）", "Add external account (Yggdrasil)"), 15, true));
            yg.Children.Add(KclUi.Label(KclL.T("适用于 LittleSkin 等皮肤站：验证成功后会写入 PCL 外置登录缓存并保存到账号列表。", "For LittleSkin etc.: authenticates and stores the session in PCL's auth cache."), 10.9, false, true));
            KclUi.AddGap(yg, 8);
            var serverBox = KclUi.InputBox(KclStore.GetString("YggServer", "https://littleskin.cn/api/yggdrasil"), "https://example.com/api/yggdrasil", false, 420);
            var emailBox = KclUi.InputBox("", KclL.T("邮箱 / 用户名", "Email / username"), false, 250);
            var passBox = KclUi.InputBox("", KclL.T("密码", "Password"), true, 250);
            var fields = new StackPanel();
            fields.Children.Add(KclUi.Label(KclL.T("认证服务器地址", "Auth server"), 11, false, true));
            fields.Children.Add(serverBox);
            KclUi.AddGap(fields, 6);
            var er = new StackPanel { Orientation = Orientation.Horizontal };
            er.Children.Add(emailBox);
            er.Children.Add(new Border { Width = 8 });
            er.Children.Add(passBox);
            fields.Children.Add(er);
            yg.Children.Add(fields);
            KclUi.AddGap(yg, 8);
            var ybtn = KclUi.Button(KclL.T("验证并保存外置账号", "Authenticate & save"), () =>
            {
                var sTb = FindTb(serverBox); var eTb = FindTb(emailBox); var pTb = FindTb(passBox);
                string server = (sTb != null ? sTb.Text : "").Trim().TrimEnd('/');
                string email = (eTb != null ? eTb.Text : "").Trim();
                string pass = pTb != null ? pTb.Text : "";
                if (server.Length == 0 || email.Length == 0 || pass.Length == 0) { KclMotion.Toast(KclL.T("请填写服务器、邮箱和密码", "Fill server, email and password"), true); return; }
                Mouse.OverrideCursor = Cursors.Wait;
                string err = YamlLogin(server, email, pass, accounts);
                Mouse.OverrideCursor = null;
                if (err != null) { KclMotion.Toast(err, true); return; }
                KclStore.Set("YggServer", server);
                KclMotion.Toast(KclL.T("外置账号已登录并保存", "External account signed in and saved"));
                RefreshPclLogin();
                KclHub.Open("accounts", false, true);
            }, true, 12);
            yg.Children.Add(ybtn);
            sp.Children.Add(KclUi.GlassCard(yg, 20, new Thickness(18, 14, 18, 14)));
            KclUi.AddGap(sp, 10);

            var skinShortcut = new WrapPanel();
            skinShortcut.Children.Add(KclUi.Button(KclL.T("打开皮肤库", "Open Skin Library"), () => KclHub.Open("skins"), false, 12));
            skinShortcut.Children.Add(Margin(KclUi.Button(KclL.T("打开披风管理", "Open Capes"), () => KclHub.Open("skins"), false, 12), 8));
            sp.Children.Add(skinShortcut);

            return KclUi.Scroll(sp, 10);
        }

        private static Border Margin(Border b, double left) { b.Margin = new Thickness(left, 0, 0, 0); return b; }

        private static TextBox FindTb(DependencyObject root)
        {
            if (root == null) return null;
            var t = root as TextBox;
            if (t != null) return t;
            int n = 0; try { n = VisualTreeHelper.GetChildrenCount(root); } catch { }
            for (int i = 0; i < n; i++) { var r = FindTb(VisualTreeHelper.GetChild(root, i)); if (r != null) return r; }
            return null;
        }

        private static UIElement BuildAccountCard(AccountRecord a, List<AccountRecord> accounts, int lt, string curName)
        {
            bool active = IsActive(a, lt, curName);
            int bg = Math.Max(0, Math.Min(BgColors.Length - 1, a.Bg));
            var root = new Border
            {
                Width = 242, Height = 146, CornerRadius = new CornerRadius(16), Margin = new Thickness(0, 0, 10, 4),
                Background = new LinearGradientBrush(BgColors[bg][0], BgColors[bg][1], 35),
                BorderBrush = new SolidColorBrush(active ? Color.FromArgb(0xEE, 0x9A, 0xE4, 0xFF) : Color.FromArgb(0x66, 0xFF, 0xFF, 0xFF)),
                BorderThickness = new Thickness(active ? 2 : 1),
                Padding = new Thickness(12, 9, 12, 8)
            };
            var g = new Grid();
            g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            g.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var top = new StackPanel { Orientation = Orientation.Horizontal };
            top.Children.Add(KclUi.Pill(TypeLabel(a.Type), a.Type == "ms" ? KclUi.Good : KclUi.Accent2, 9.2));
            if (active) { var ap = KclUi.Pill(KclL.T("使用中", "Active"), KclUi.Good, 9.2); ap.Margin = new Thickness(6, 0, 0, 0); top.Children.Add(ap); }
            g.Children.Add(top);
            var nm = KclUi.Label(a.Name ?? "?", 18, true);
            nm.Margin = new Thickness(0, 8, 0, 0);
            Grid.SetRow(nm, 1);
            nm.VerticalAlignment = VerticalAlignment.Center;
            g.Children.Add(nm);
            var acts = new WrapPanel();
            if (!active)
                acts.Children.Add(KclUi.Button(KclL.T("切换", "Switch"), () =>
                {
                    SwitchTo(a, accounts);
                    KclMotion.Toast(KclL.T("已切换账号：", "Switched to ") + a.Name);
                    KclHub.Open("accounts", false, true);
                }, true, 10.5, true));
            var rename = KclUi.Button(KclL.T("改名", "Rename"), () =>
            {
                string nn = KclUi.Prompt(KclL.T("修改账号显示名 / 玩家名", "Rename account / player"), KclL.T("仅离线账号会同步修改启动玩家名", "Offline also updates launch player name"), a.Name ?? "");
                if (string.IsNullOrWhiteSpace(nn)) return;
                nn = nn.Trim();
                if (a.Type == "legacy")
                {
                    a.Name = nn;
                    if (active) { try { Settings.Set("LoginLegacyName", nn); } catch { } try { using (var key = Registry.CurrentUser.CreateSubKey(@"Software\PCL")) { if (key != null) key.SetValue("LoginLegacyName", nn, RegistryValueKind.String); } } catch { } RefreshPclLogin(); }
                }
                else a.Name = nn; // 正版/外置仅改本地备注名
                SaveAccounts(accounts);
                KclHub.Open("accounts", false, true);
            }, false, 10.5, true);
            rename.Margin = new Thickness(5, 0, 0, 0);
            acts.Children.Add(rename);
            var bgBtn = KclUi.Button(KclL.T("背景", "BG"), () =>
            {
                a.Bg = (a.Bg + 1) % BgColors.Length;
                SaveAccounts(accounts);
                KclHub.Open("accounts", false, true);
            }, false, 10.5, true);
            bgBtn.Margin = new Thickness(5, 0, 0, 0);
            acts.Children.Add(bgBtn);
            var del = KclUi.Button(KclL.T("删除", "Del"), () =>
            {
                if (active) { KclMotion.Toast(KclL.T("当前正在使用的账号不能删除", "Cannot delete the active account"), true); return; }
                accounts.Remove(a); SaveAccounts(accounts); KclHub.Open("accounts", false, true);
            }, false, 10.5, true);
            del.Margin = new Thickness(5, 0, 0, 0);
            acts.Children.Add(del);
            Grid.SetRow(acts, 2);
            g.Children.Add(acts);
            root.Child = g;
            return root;
        }

        private static void SaveCurrent(List<AccountRecord> accounts)
        {
            try
            {
                int lt = Settings.Get<int>("LoginType");
                var reg = SnapshotRegistry();
                if (reg.ContainsKey("LoginType")) lt = RegInt(reg, "LoginType", lt);
                string name = CurrentPlayerName(lt, reg);
                string type = lt == 5 ? "ms" : lt == 2 ? "nide" : "legacy";
                if (string.IsNullOrWhiteSpace(name)) { KclMotion.Toast(KclL.T("没有检测到已登录账号，请先在 PCL 登录", "No signed-in account detected; sign in via PCL first"), true); return; }
                if (type == "ms" && string.IsNullOrEmpty(RegString(reg, "CacheMsV2Uuid"))) { KclMotion.Toast(KclL.T("微软登录缓存为空，请重新登录正版账号", "Microsoft cache empty; sign in again"), true); return; }
                var cur = accounts.FirstOrDefault(a => a.Type == type && string.Equals(a.Name, name, StringComparison.OrdinalIgnoreCase));
                if (cur == null)
                {
                    cur = new AccountRecord { Id = Guid.NewGuid().ToString("N"), Name = name, Type = type };
                    accounts.Add(cur);
                }
                cur.Cache = reg;
                if (type == "nide") { cur.Server = RegString(reg, "CacheNideServer"); cur.Email = RegString(reg, "CacheNideUsername"); }
                SaveAccounts(accounts);
                KclMotion.Toast(KclL.T("账号已保存：", "Account saved: ") + name + " (" + TypeLabel(type) + ")");
                KclHub.Open("accounts", false, true);
            }
            catch (Exception ex) { KclMotion.Toast(KclUtil.CleanError(ex), true); }
        }

        private static void RenameCurrent(List<AccountRecord> accounts, AccountRecord current)
        {
            string nn = KclUi.Prompt(KclL.T("修改玩家名", "Change player name"), current.Type == "legacy" ? KclL.T("离线玩家名（同时保存到账号记录）", "Offline player name") : KclL.T("正版玩家名由 Microsoft 账号决定，这里只改本地备注", "Only local label for Microsoft accounts"), current.Name ?? "");
            if (string.IsNullOrWhiteSpace(nn)) return;
            nn = nn.Trim();
            if (current.Type == "legacy")
            {
                current.Name = nn;
                try { Settings.Set("LoginLegacyName", nn); } catch { }
                try { using (var key = Registry.CurrentUser.CreateSubKey(@"Software\PCL")) { if (key != null) key.SetValue("LoginLegacyName", nn, RegistryValueKind.String); } } catch { }
                RefreshPclLogin();
            }
            else current.Name = nn;
            SaveAccounts(accounts);
            KclMotion.Toast(KclL.T("已保存", "Saved"));
            KclHub.Open("accounts", false, true);
        }

        private static void ChangePassword(AccountRecord current)
        {
            if (current == null) return;
            if (current.Type == "legacy")
            {
                KclMotion.Toast(KclL.T("离线账号没有密码；如需外置账号请使用 Yggdrasil 登录", "Offline accounts have no password"), false);
                return;
            }
            string np = KclUi.Prompt(KclL.T("修改密码 / 更新凭证", "Change password"), current.Type == "ms" ? KclL.T("正版密码请到 Microsoft 账户页面修改；此处可更新本地缓存", "Change Microsoft password on Microsoft's site") : KclL.T("输入新的外置登录密码（将重新验证）", "Enter new Yggdrasil password"), "");
            if (string.IsNullOrEmpty(np)) return;
            if (current.Type == "nide" && !string.IsNullOrEmpty(current.Server) && !string.IsNullOrEmpty(current.Email))
            {
                string err = YamlLogin(current.Server, current.Email, np, LoadAccounts());
                if (err != null) KclMotion.Toast(err, true);
                else { KclMotion.Toast(KclL.T("外置账号凭证已更新", "External credentials updated")); RefreshPclLogin(); }
            }
            else KclMotion.Toast(KclL.T("请前往账户官网修改密码", "Please change it on the provider's website"));
        }

        private static string YamlLogin(string server, string email, string password, List<AccountRecord> accounts)
        {
            try
            {
                var body = new Dictionary<string, object>
                {
                    ["agent"] = new Dictionary<string, object> { ["name"] = "Minecraft", ["version"] = 1 },
                    ["username"] = email,
                    ["password"] = password,
                    ["requestUser"] = true
                };
                var json = KclStore.Serializer.Serialize(body);
                var req = (HttpWebRequest)WebRequest.Create(server + "/authserver/authenticate");
                req.Method = "POST";
                req.ContentType = "application/json";
                req.Timeout = 9000;
                req.ReadWriteTimeout = 9000;
                var bytes = Encoding.UTF8.GetBytes(json);
                using (var s = req.GetRequestStream()) s.Write(bytes, 0, bytes.Length);
                string resp;
                using (var r = (HttpWebResponse)req.GetResponse())
                using (var sr = new StreamReader(r.GetResponseStream(), Encoding.UTF8))
                    resp = sr.ReadToEnd();
                var d = KclStore.Serializer.Deserialize<Dictionary<string, object>>(resp);
                if (d == null) return KclL.T("认证服务器返回为空", "Empty auth response");
                string accessToken = d.ContainsKey("accessToken") ? Convert.ToString(d["accessToken"]) : "";
                string clientToken = d.ContainsKey("clientToken") ? Convert.ToString(d["clientToken"]) : "";
                string uuid = "", name = email;
                object spObj;
                if (d.TryGetValue("selectedProfile", out spObj))
                {
                    var sp = spObj as Dictionary<string, object>;
                    if (sp != null)
                    {
                        if (sp.ContainsKey("id")) uuid = Convert.ToString(sp["id"]);
                        if (sp.ContainsKey("name")) name = Convert.ToString(sp["name"]);
                    }
                }
                if (string.IsNullOrEmpty(accessToken) || string.IsNullOrEmpty(uuid)) return KclL.T("认证失败：未返回玩家角色", "Authentication failed: no profile returned");
                var cache = new Dictionary<string, object>
                {
                    ["CacheNideAccess"] = accessToken,
                    ["CacheNideClient"] = clientToken,
                    ["CacheNideUuid"] = uuid,
                    ["CacheNideName"] = name,
                    ["CacheNideUsername"] = email,
                    ["CacheNidePass"] = password,
                    ["CacheNideServer"] = server,
                    ["LoginType"] = 2
                };
                try
                {
                    using (var key = Registry.CurrentUser.CreateSubKey(@"Software\PCL"))
                    {
                        if (key != null)
                            foreach (var kv in cache)
                            {
                                if (kv.Value is int) key.SetValue(kv.Key, kv.Value, RegistryValueKind.DWord);
                                else key.SetValue(kv.Key, Convert.ToString(kv.Value), RegistryValueKind.String);
                            }
                    }
                }
                catch { }
                try
                {
                    Settings.Set("LoginType", 2);
                    Settings.Set("CacheNideAccess", accessToken);
                    Settings.Set("CacheNideClient", clientToken);
                    Settings.Set("CacheNideUuid", uuid);
                    Settings.Set("CacheNideName", name);
                    Settings.Set("CacheNideUsername", email);
                    Settings.Set("CacheNidePass", password);
                    Settings.Set("CacheNideServer", server);
                    Settings.Set("LoginNideEmail", email);
                    Settings.Set("LoginNidePass", password);
                }
                catch { }
                var rec = accounts.FirstOrDefault(a => a.Type == "nide" && string.Equals(a.Name, name, StringComparison.OrdinalIgnoreCase));
                if (rec == null) { rec = new AccountRecord { Id = Guid.NewGuid().ToString("N"), Type = "nide", Name = name }; accounts.Add(rec); }
                rec.Server = server; rec.Email = email; rec.Cache = cache;
                SaveAccounts(accounts);
                return null;
            }
            catch (WebException wex)
            {
                try
                {
                    using (var r = wex.Response as HttpWebResponse)
                    using (var sr = r != null ? new StreamReader(r.GetResponseStream(), Encoding.UTF8) : null)
                    {
                        var txt = sr != null ? sr.ReadToEnd() : "";
                        if (!string.IsNullOrEmpty(txt) && txt.Length > 120) txt = txt.Substring(0, 120) + "…";
                        return KclL.T("认证失败：", "Auth failed: ") + (string.IsNullOrEmpty(txt) ? wex.Message : txt);
                    }
                }
                catch { return KclL.T("认证失败：", "Auth failed: ") + wex.Message; }
            }
            catch (Exception ex) { return KclL.T("认证失败：", "Auth failed: ") + KclUtil.CleanError(ex); }
        }

        // ------------------------------------------------------------------ 皮肤库 + 披风管理（8/9）

        private sealed class SkinMeta
        {
            public string Name;
            public string File;
            public bool Slim;
            public string Added;
        }

        private sealed class CapeMeta
        {
            public string Name;
            public string File;
            public string Added;
        }

        private static List<SkinMeta> LoadSkins()
        {
            var list = KclStore.ReadJson<List<SkinMeta>>(SkinsFile, new List<SkinMeta>());
            return list ?? new List<SkinMeta>();
        }

        private static void SaveSkins(List<SkinMeta> list) { KclStore.WriteJson(SkinsFile, list ?? new List<SkinMeta>()); }

        private static List<CapeMeta> LoadCapes()
        {
            var list = KclStore.ReadJson<List<CapeMeta>>(Path.Combine(KclStore.DataDir, "capes.json"), new List<CapeMeta>());
            return list ?? new List<CapeMeta>();
        }

        private static void SaveCapes(List<CapeMeta> list) { KclStore.WriteJson(Path.Combine(KclStore.DataDir, "capes.json"), list ?? new List<CapeMeta>()); }

        private static bool TryReadPng(string path, out int w, out int h, out bool slim, out byte[] bytes)
        {
            w = h = 0; slim = false; bytes = null;
            try
            {
                bytes = File.ReadAllBytes(path);
                using (var ms = new MemoryStream(bytes))
                {
                    var dec = BitmapDecoder.Create(ms, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
                    if (dec.Frames == null || dec.Frames.Count == 0) return false;
                    var f = dec.Frames[0];
                    w = f.PixelWidth; h = f.PixelHeight;
                    if (!(w == 64 && (h == 64 || h == 32))) return false;
                    if (h == 64)
                    {
                        var conv = new FormatConvertedBitmap(f, PixelFormats.Bgra32, null, 0);
                        try
                        {
                            byte[] px = new byte[4];
                            conv.CopyPixels(new Int32Rect(Math.Min(51, w - 1), Math.Min(17, h - 1), 1, 1), px, 4, 0);
                            slim = px[3] == 0; // 经典手臂底边覆盖该点；纤细皮肤此处透明
                        }
                        catch { slim = false; }
                    }
                }
                return true;
            }
            catch { return false; }
        }

        private static void ImportSkinFiles(IEnumerable<string> paths)
        {
            var list = LoadSkins();
            KclStore.EnsureDir();
            Directory.CreateDirectory(SkinDir);
            int added = 0;
            foreach (var p in paths)
            {
                if (string.IsNullOrEmpty(p) || !File.Exists(p)) continue;
                int w, h; bool slim; byte[] bytes;
                if (!TryReadPng(p, out w, out h, out slim, out bytes))
                {
                    KclMotion.Toast(KclL.T("已跳过无效皮肤（仅支持 64×64 或 64×32 PNG）：", "Skipped invalid skin (64x64 or 64x32 PNG): ") + Path.GetFileName(p), true);
                    continue;
                }
                string id = Guid.NewGuid().ToString("N");
                string fn = id + ".png";
                File.WriteAllBytes(Path.Combine(SkinDir, fn), bytes);
                list.Add(new SkinMeta { Name = Path.GetFileNameWithoutExtension(p), File = fn, Slim = slim, Added = DateTime.Now.ToString("yyyy-MM-dd") });
                added++;
            }
            SaveSkins(list);
            if (added > 0) KclMotion.Toast(KclL.T("已导入 ", "Imported ") + added + KclL.T(" 张皮肤", " skin(s)"));
        }

        public static void ImportSkinsDialog()
        {
            var dlg = new Microsoft.Win32.OpenFileDialog
            {
                Filter = "Minecraft Skin PNG (*.png)|*.png", Multiselect = true, Title = "选择 64×64 / 64×32 皮肤"
            };
            if (dlg.ShowDialog() == true) ImportSkinFiles(dlg.FileNames);
        }

        private static BitmapSource LoadBmp(string path)
        {
            try
            {
                if (!File.Exists(path)) return null;
                var bi = new BitmapImage();
                bi.BeginInit(); bi.CacheOption = BitmapCacheOption.OnLoad; bi.UriSource = new Uri(path, UriKind.Absolute); bi.EndInit(); bi.Freeze();
                return bi;
            }
            catch { return null; }
        }

        public static BitmapSource RenderSkinPreview(BitmapSource src, bool slim, int scale = 4)
        {
            if (src == null) return null;
            try
            {
                int sw = src.PixelWidth, sh = src.PixelHeight;
                if (sw != 64 || (sh != 64 && sh != 32)) return src;
                var dv = new DrawingVisual();
                using (var dc = dv.RenderOpen())
                {
                    int outW = 16 * scale, outH = 32 * scale;
                    dc.DrawRectangle(new SolidColorBrush(Color.FromArgb(0x20, 0xFF, 0xFF, 0xFF)), null, new Rect(0, 0, outW, outH));
                    int armW = slim && sh == 64 ? 3 : 4;
                    Action<int, int, int, int, int, int, bool> part = (sx, sy, w, h, dx, dy, flip) =>
                    {
                        if (sx + w > sw || sy + h > sh) return;
                        var crop = new CroppedBitmap(src, new Int32Rect(sx, sy, w, h));
                        dc.DrawImage(crop, new Rect(dx * scale, dy * scale, w * scale, h * scale));
                    };
                    // 头
                    part(8, 8, 8, 8, 4, 0, false);
                    // 身体
                    part(20, 20, 8, 12, 4, 8, false);
                    // 右臂
                    part(44, 20, armW, 12, 4 - armW, 8, false);
                    // 腿
                    part(4, 20, 4, 12, 4, 20, false);
                    if (sh == 64)
                    {
                        part(36, 52, armW, 12, 12, 8, false);
                        part(20, 52, 4, 12, 8, 20, false);
                    }
                    else
                    {
                        // 64×32 旧皮肤：镜像绘制左侧肢体
                        part(44, 20, armW, 12, 4 - armW, 8, false);
                        var crop = new CroppedBitmap(src, new Int32Rect(44, 20, armW, 12));
                        dc.PushTransform(new ScaleTransform(-1, 1));
                        dc.DrawImage(crop, new Rect(-((12 + armW) * scale), 8 * scale, armW * scale, 12 * scale));
                        dc.Pop();
                        var leg = new CroppedBitmap(src, new Int32Rect(4, 20, 4, 12));
                        dc.PushTransform(new ScaleTransform(-1, 1));
                        dc.DrawImage(leg, new Rect(-(12 * scale), 20 * scale, 4 * scale, 12 * scale));
                        dc.Pop();
                    }
                }
                var rtb = new RenderTargetBitmap(16 * scale, 32 * scale, 96, 96, PixelFormats.Pbgra32);
                rtb.Render(dv);
                rtb.Freeze();
                return rtb;
            }
            catch { return src; }
        }

        private static Image SkinImage(BitmapSource bmp, double height)
        {
            var img = new Image { Source = bmp, Height = height, Stretch = Stretch.Uniform, HorizontalAlignment = HorizontalAlignment.Center };
            RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.NearestNeighbor);
            return img;
        }

        public static UIElement BuildSkins()
        {
            var sp = KclUi.PageStack();
            sp.Children.Add(KclUi.Header(
                KclL.T("皮肤与披风", "Skins & Capes"),
                KclL.T("本地皮肤库 · 拖入 PNG 导入 · 离线实装 · 披风管理", "Local skin library · drop PNG to import · offline apply · capes")));

            var skinList = LoadSkins();
            int currentSkinType = 0; bool currentSlim = false;
            try { currentSkinType = Settings.Get<int>("LaunchSkinType"); currentSlim = Settings.Get<bool>("LaunchSkinSlim"); } catch { }

            // 当前应用状态
            var st = new StackPanel();
            st.Children.Add(KclUi.Label(KclL.T("当前启动皮肤", "Active launch skin"), 15, true));
            string stateText = currentSkinType == 0 ? KclL.T("默认（跟随正版或离线默认 Steve/Alex）", "Default (follow account)")
                : currentSkinType == 1 ? "Steve" : currentSkinType == 2 ? "Alex" : currentSkinType == 3 ? KclL.T("正版账号皮肤", "Official account skin")
                : currentSkinType == 4 ? KclL.T("本地自定义皮肤", "Local custom skin") + (currentSlim ? " · 纤细" : " · 经典") : currentSkinType.ToString();
            st.Children.Add(KclUi.Label(stateText, 12.5, true));
            KclUi.AddGap(st, 8);
            var stRow = new WrapPanel();
            stRow.Children.Add(KclUi.Button(KclL.T("导入皮肤 PNG", "Import skin PNG"), ImportSkinsDialog, true, 12));
            stRow.Children.Add(Margin(KclUi.Button(KclL.T("恢复默认皮肤", "Reset default skin"), () =>
            {
                try { Settings.Set("LaunchSkinType", 0); Settings.Set("LaunchSkinSlim", false); } catch { }
                KclMotion.Toast(KclL.T("已恢复默认皮肤", "Default skin restored"));
                KclHub.Open("skins", false, true);
            }, false, 12), 8));
            stRow.Children.Add(Margin(KclUi.Button(KclL.T("打开 LittleSkin 衣柜", "Open LittleSkin closet"), () => KclUtil.OpenUrl("https://littleskin.cn/user/closet"), false, 12), 8));
            stRow.Children.Add(Margin(KclUi.Button(KclL.T("上传正版皮肤", "Upload official skin"), () => KclUtil.OpenUrl("https://www.minecraft.net/en-us/msa/minecraft/profile"), false, 12), 8));
            st.Children.Add(stRow);
            var dropHint = KclUi.Label(KclL.T("提示：也可以把 64×64 或 64×32 的 PNG 皮肤文件直接拖进本页面导入。", "Tip: drag & drop 64x64 or 64x32 PNG skin files anywhere on this page."), 10.7, false, true);
            dropHint.Margin = new Thickness(0, 8, 0, 0);
            st.Children.Add(dropHint);
            sp.Children.Add(KclUi.GlassCard(st, 20, new Thickness(18, 14, 18, 14)));
            KclUi.AddGap(sp, 12);

            // 皮肤列表
            var listBody = new StackPanel();
            listBody.Children.Add(KclUi.Label(KclL.T("皮肤库", "Skin library") + " (" + skinList.Count + ")", 15, true));
            KclUi.AddGap(listBody, 8);
            if (skinList.Count == 0)
                listBody.Children.Add(KclUi.Label(KclL.T("皮肤库是空的，点击「导入皮肤 PNG」添加。", "Skin library is empty. Import a PNG to start."), 11.8, false, true));
            var wrap = new WrapPanel();
            foreach (var s in skinList.ToList())
            {
                string path = Path.Combine(SkinDir, s.File ?? "");
                var bmp = LoadBmp(path);
                var cardBody = new StackPanel { Width = 148 };
                var prev = RenderSkinPreview(bmp, s.Slim, 4);
                cardBody.Children.Add(SkinImage(prev, 108));
                var nm = KclUi.Label(s.Name ?? "Skin", 12.5, true, false, false);
                nm.Margin = new Thickness(0, 6, 0, 0);
                nm.TextAlignment = TextAlignment.Center;
                cardBody.Children.Add(nm);
                var meta = KclUi.Label((s.Slim ? KclL.T("纤细 3px", "Slim") : KclL.T("经典 4px", "Classic")) + " · " + (s.Added ?? ""), 9.6, false, true);
                meta.TextAlignment = TextAlignment.Center;
                cardBody.Children.Add(meta);
                var btnRow = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 5, 0, 0) };
                btnRow.Children.Add(KclUi.Button(KclL.T("应用", "Apply"), () =>
                {
                    try
                    {
                        if (!File.Exists(path)) { KclMotion.Toast(KclL.T("皮肤文件不存在", "Skin file missing"), true); return; }
                        var dest = Path.Combine(KclStore.PclDir, "CustomSkin.png");
                        Directory.CreateDirectory(KclStore.PclDir);
                        File.Copy(path, dest, true);
                        Settings.Set("LaunchSkinType", 4);
                        Settings.Set("LaunchSkinSlim", s.Slim);
                        KclUtil.ApplyAutoChineseLanguage(KclUtil.Selected);
                        KclMotion.Toast(KclL.T("已应用到离线启动皮肤：", "Applied to offline launch skin: ") + s.Name);
                        RefreshPclLogin();
                        KclHub.Open("skins", false, true);
                    }
                    catch (Exception ex) { KclMotion.Toast(KclL.T("应用失败：", "Apply failed: ") + KclUtil.CleanError(ex), true); }
                }, true, 10.5, true));
                var slimBtn = KclUi.Button(s.Slim ? KclL.T("改经典", "To 4px") : KclL.T("改纤细", "To 3px"), () =>
                {
                    s.Slim = !s.Slim; SaveSkins(skinList); KclHub.Open("skins", false, true);
                }, false, 10.5, true);
                slimBtn.Margin = new Thickness(4, 0, 0, 0);
                btnRow.Children.Add(slimBtn);
                var renameSkin = KclUi.Button(KclL.T("改名", "Rename"), () =>
                {
                    string nn = KclUi.Prompt(KclL.T("重命名皮肤", "Rename skin"), "", s.Name ?? "");
                    if (!string.IsNullOrWhiteSpace(nn)) { s.Name = nn.Trim(); SaveSkins(skinList); KclHub.Open("skins", false, true); }
                }, false, 10.5, true);
                renameSkin.Margin = new Thickness(0, 4, 0, 0);
                btnRow.Children.Add(renameSkin);
                var delSkin = KclUi.Button(KclL.T("删除", "Delete"), () =>
                {
                    try { if (File.Exists(path)) File.Delete(path); } catch { }
                    skinList.Remove(s); SaveSkins(skinList); KclHub.Open("skins", false, true);
                }, false, 10.5, true);
                delSkin.Margin = new Thickness(4, 4, 0, 0);
                btnRow.Children.Add(delSkin);
                var shareSkin = KclUi.Button(KclL.T("分享卡片", "Share card"), () =>
                {
                    string sn = s.Name ?? "Skin"; bool sl = s.Slim; string sp = path;
                    KclMotion.Toast(KclL.T("正在生成皮肤分享卡片…", "Generating share card…"));
                    Task.Run(() =>
                    {
                        string png = SkinShareCard.Export(sn, sp, sl);
                        try
                        {
                            var app = System.Windows.Application.Current;
                            Action act = () =>
                            {
                                if (png != null) { KclMotion.Toast(KclL.T("分享卡片已导出：", "Share card exported: ") + Path.GetFileName(png)); try { KclUtil.OpenPath(png); } catch { } }
                                else KclMotion.Toast(KclL.T("生成分享卡片失败", "Share card failed"), true);
                            };
                            if (app != null) app.Dispatcher.BeginInvoke(act); else act();
                        }
                        catch { }
                    });
                }, false, 10.5, true);
                shareSkin.Margin = new Thickness(0, 4, 0, 0);
                btnRow.Children.Add(shareSkin);
                cardBody.Children.Add(btnRow);
                var card = KclUi.GlassCard(cardBody, 16, new Thickness(10, 10, 10, 10), 0x24, 0x12);
                card.Margin = new Thickness(0, 0, 10, 10);
                wrap.Children.Add(card);
            }
            listBody.Children.Add(wrap);
            sp.Children.Add(KclUi.GlassCard(listBody, 20, new Thickness(18, 14, 18, 14)));
            KclUi.AddGap(sp, 12);

            // 披风管理（9）
            var capes = LoadCapes();
            var capeBody = new StackPanel();
            capeBody.Children.Add(KclUi.Label(KclL.T("披风管理", "Cape management") + " (" + capes.Count + ")", 15, true));
            capeBody.Children.Add(KclUi.Label(KclL.T("导入本地披风（建议 64×32 或 22×17 PNG），读取正版披风，或在皮肤站衣柜中更换/上传。", "Import local capes (64x32 or 22x17 PNG), read official capes, or manage on the skin site."), 10.9, false, true));
            KclUi.AddGap(capeBody, 8);
            bool capeVisible = KclStore.GetBool("CapeVisible", true);
            string activeCape = KclStore.GetString("ActiveCape", "");
            var cRow = new WrapPanel();
            cRow.Children.Add(KclUi.Button(KclL.T("导入披风 PNG", "Import cape PNG"), () => ImportCapeDialog(), true, 12));
            cRow.Children.Add(Margin(KclUi.Button(KclL.T("读取正版披风", "Fetch official capes"), () => FetchOfficialCapes(), false, 12), 8));
            cRow.Children.Add(Margin(KclUi.Button(KclL.T("打开正版皮肤设置", "Open official profile"), () => KclUtil.OpenUrl("https://www.minecraft.net/en-us/msa/minecraft/profile"), false, 12), 8));
            cRow.Children.Add(Margin(KclUi.Button(KclL.T("打开 LittleSkin 衣柜", "Open LittleSkin closet"), () => KclUtil.OpenUrl("https://littleskin.cn/user/closet"), false, 12), 8));
            capeBody.Children.Add(cRow);
            KclUi.AddGap(capeBody, 6);
            capeBody.Children.Add(KclUi.SettingRow(KclL.T("显示披风", "Show cape"), KclL.T("关闭后本机启动时隐藏披风（若当前皮肤服务支持）。", "Hide cape on local launch when supported."),
                KclUi.Toggle(capeVisible, v => { KclStore.Set("CapeVisible", v); KclMotion.Toast(v ? KclL.T("已显示披风", "Cape visible") : KclL.T("已隐藏披风", "Cape hidden")); })));
            KclUi.AddGap(capeBody, 8);
            if (capes.Count == 0)
                capeBody.Children.Add(KclUi.Label(KclL.T("本地披风库为空。", "Local cape library is empty."), 11.5, false, true));
            var cwrap = new WrapPanel();
            foreach (var c in capes.ToList())
            {
                string path = Path.Combine(CapeDir, c.File ?? "");
                var bmp = LoadBmp(path);
                var cb = new StackPanel { Width = 110 };
                var preview = RenderCapePreview(bmp, 4);
                var img = new Image { Source = preview, Height = 80, Stretch = Stretch.Uniform, HorizontalAlignment = HorizontalAlignment.Center };
                RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.NearestNeighbor);
                cb.Children.Add(img);
                var nm = KclUi.Label(c.Name ?? "Cape", 11.5, true, false, false);
                nm.TextAlignment = TextAlignment.Center;
                nm.Margin = new Thickness(0, 4, 0, 0);
                cb.Children.Add(nm);
                var isOn = string.Equals(activeCape, c.File, StringComparison.OrdinalIgnoreCase);
                if (isOn) { var pill = KclUi.Pill(KclL.T("使用中", "Active"), KclUi.Good, 9); pill.HorizontalAlignment = HorizontalAlignment.Center; pill.Margin = new Thickness(0, 4, 0, 0); cb.Children.Add(pill); }
                var brow = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 4, 0, 0) };
                brow.Children.Add(KclUi.Button(KclL.T("使用", "Use"), () =>
                {
                    KclStore.Set("ActiveCape", c.File ?? "");
                    try { if (File.Exists(path)) File.Copy(path, Path.Combine(KclStore.PclDir, "CustomCape.png"), true); } catch { }
                    KclMotion.Toast(KclL.T("已更换披风：", "Cape changed: ") + c.Name);
                    KclHub.Open("skins", false, true);
                }, true, 10, true));
                var cdel = KclUi.Button(KclL.T("删除", "Del"), () =>
                {
                    try { if (File.Exists(path)) File.Delete(path); } catch { }
                    capes.Remove(c); SaveCapes(capes);
                    if (string.Equals(activeCape, c.File, StringComparison.OrdinalIgnoreCase)) KclStore.Set("ActiveCape", "");
                    KclHub.Open("skins", false, true);
                }, false, 10, true);
                cdel.Margin = new Thickness(4, 0, 0, 0);
                brow.Children.Add(cdel);
                cb.Children.Add(brow);
                var ccard = KclUi.GlassCard(cb, 15, new Thickness(8, 8, 8, 8), 0x22, 0x10);
                ccard.Margin = new Thickness(0, 0, 8, 8);
                cwrap.Children.Add(ccard);
            }
            capeBody.Children.Add(cwrap);
            sp.Children.Add(KclUi.GlassCard(capeBody, 20, new Thickness(18, 14, 18, 14)));

            var root = KclUi.Scroll(sp, 10);
            root.AllowDrop = true;
            root.DragEnter += (s, e) =>
            {
                if (e.Data.GetDataPresent(DataFormats.FileDrop)) { e.Effects = DragDropEffects.Copy; e.Handled = true; }
            };
            root.Drop += (s, e) =>
            {
                try
                {
                    var files = e.Data.GetData(DataFormats.FileDrop) as string[];
                    if (files != null && files.Length > 0)
                    {
                        ImportSkinFiles(files);
                        KclHub.Open("skins", false, true);
                    }
                }
                catch (Exception ex) { KclMotion.Toast(KclUtil.CleanError(ex), true); }
            };
            return root;
        }

        private static BitmapSource RenderCapePreview(BitmapSource src, int scale = 4)
        {
            if (src == null) return null;
            try
            {
                int sw = src.PixelWidth, sh = src.PixelHeight;
                int x = 0, y = 0, w = sw, h = sh;
                if (sw >= 64 && sh >= 32) { x = 1; y = 1; w = 10; h = 16; }
                else if (sw >= 22 && sh >= 17) { x = 0; y = 0; w = 10; h = 16; }
                else if (sw > 10 && sh > 16) { w = 10; h = 16; }
                else return src;
                w = Math.Min(w, sw - x); h = Math.Min(h, sh - y);
                if (w <= 0 || h <= 0) return src;
                var crop = new CroppedBitmap(src, new Int32Rect(x, y, w, h));
                var dv = new DrawingVisual();
                using (var dc = dv.RenderOpen()) dc.DrawImage(crop, new Rect(0, 0, w * scale, h * scale));
                var rtb = new RenderTargetBitmap(w * scale, h * scale, 96, 96, PixelFormats.Pbgra32);
                rtb.Render(dv); rtb.Freeze();
                return rtb;
            }
            catch { return src; }
        }

        private static void ImportCapeDialog()
        {
            var dlg = new Microsoft.Win32.OpenFileDialog { Filter = "Minecraft Cape PNG (*.png)|*.png", Multiselect = true, Title = "选择披风 PNG" };
            if (dlg.ShowDialog() != true) return;
            var list = LoadCapes();
            Directory.CreateDirectory(CapeDir);
            int added = 0;
            foreach (var p in dlg.FileNames)
            {
                try
                {
                    using (var fs = File.OpenRead(p))
                    {
                        var dec = BitmapDecoder.Create(fs, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
                        if (dec.Frames.Count == 0) continue;
                        var f = dec.Frames[0];
                        if (f.PixelWidth < 10 || f.PixelHeight < 16) { KclMotion.Toast(KclL.T("披风图片过小：", "Cape image too small: ") + Path.GetFileName(p), true); continue; }
                        string fn = Guid.NewGuid().ToString("N") + ".png";
                        File.Copy(p, Path.Combine(CapeDir, fn), true);
                        list.Add(new CapeMeta { Name = Path.GetFileNameWithoutExtension(p), File = fn, Added = DateTime.Now.ToString("yyyy-MM-dd") });
                        added++;
                    }
                }
                catch { }
            }
            SaveCapes(list);
            if (added > 0) KclMotion.Toast(KclL.T("已导入 ", "Imported ") + added + KclL.T(" 个披风", " cape(s)"));
            KclHub.Open("skins", false, true);
        }

        private static void FetchOfficialCapes()
        {
            try
            {
                string token = "";
                try { token = Settings.Get<string>("CacheMsV2Access") ?? ""; } catch { }
                if (string.IsNullOrEmpty(token))
                {
                    try { using (var key = Registry.CurrentUser.OpenSubKey(@"Software\PCL")) { var v = key != null ? key.GetValue("CacheMsV2Access") : null; if (v != null) token = Convert.ToString(v); } } catch { }
                }
                if (string.IsNullOrEmpty(token))
                {
                    KclMotion.Toast(KclL.T("没有可用的正版登录令牌，请先在 PCL 登录正版账号", "No Microsoft token; sign in with PCL first"), true);
                    return;
                }
                try
                {
                    var req = (HttpWebRequest)WebRequest.Create("https://api.minecraftservices.com/minecraft/profile");
                    req.Headers["Authorization"] = "Bearer " + token;
                    req.Timeout = 8000;
                    string resp;
                    using (var r = (HttpWebResponse)req.GetResponse())
                    using (var sr = new StreamReader(r.GetResponseStream(), Encoding.UTF8))
                        resp = sr.ReadToEnd();
                    var d = KclStore.Serializer.Deserialize<Dictionary<string, object>>(resp);
                    object capesObj;
                    var list = LoadCapes();
                    int added = 0;
                    Directory.CreateDirectory(CapeDir);
                    if (d != null && d.TryGetValue("capes", out capesObj))
                    {
                        var arr = capesObj as object[];
                        if (arr != null)
                        {
                            foreach (var o in arr)
                            {
                                var cm = o as Dictionary<string, object>;
                                if (cm == null) continue;
                                string alias = cm.ContainsKey("alias") ? Convert.ToString(cm["alias"]) : "official";
                                string url = cm.ContainsKey("url") ? Convert.ToString(cm["url"]) : "";
                                if (string.IsNullOrEmpty(url)) continue;
                                using (var wc = new WebClient())
                                {
                                    wc.Headers.Add("User-Agent", "KCLPro");
                                    var data = wc.DownloadData(url);
                                    string fn = "ms_" + alias + ".png";
                                    File.WriteAllBytes(Path.Combine(CapeDir, fn), data);
                                    if (!list.Any(x => x.File == fn))
                                    {
                                        list.Add(new CapeMeta { Name = KclL.T("正版披风 · ", "Official cape · ") + alias, File = fn, Added = DateTime.Now.ToString("yyyy-MM-dd") });
                                        added++;
                                    }
                                }
                            }
                        }
                    }
                    SaveCapes(list);
                    KclMotion.Toast(added > 0 ? KclL.T("已读取正版披风：", "Fetched official capes: ") + added : KclL.T("已刷新正版披风信息", "Official cape info refreshed"));
                    KclHub.Open("skins", false, true);
                }
                catch (Exception ex) { KclMotion.Toast(KclL.T("读取正版披风失败：", "Fetch failed: ") + KclUtil.CleanError(ex), true); }
            }
            catch (Exception ex) { KclMotion.Toast(KclUtil.CleanError(ex), true); }
        }
    }
}