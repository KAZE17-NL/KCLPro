using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;
using PCL;
using Path = System.IO.Path;
using WinComboBox = System.Windows.Controls.ComboBox;

namespace KclGlass
{
    /// <summary>KCL PRO 新页面：收藏服务器 / 资源包·光影·整合包。</summary>
    internal static class FeaturePages
    {
        private static Grid Card(UIElement content) { return KclUi.GlassCard(content, 20, new Thickness(18, 14, 18, 14)); }

        private static TextBox FindBox(DependencyObject root)
        {
            if (root == null) return null;
            var tb = root as TextBox;
            if (tb != null) return tb;
            int n = 0; try { n = VisualTreeHelper.GetChildrenCount(root); } catch { }
            for (int i = 0; i < n; i++)
            {
                var r = FindBox(VisualTreeHelper.GetChild(root, i));
                if (r != null) return r;
            }
            return null;
        }

        private static Border HintBox(string hint, out TextBox tb)
        {
            Border host = KclUi.InputBox("", hint, false, double.NaN, 34);
            tb = FindBox(host);
            host.Margin = new Thickness(0, 0, 8, 0);
            return host;
        }

        private static void Ui(Action a)
        {
            try
            {
                var app = System.Windows.Application.Current;
                if (app != null) app.Dispatcher.BeginInvoke(a);
                else a();
            }
            catch { }
        }

        private static ModMinecraft.McInstance CurrentInstance()
        {
            try
            {
                var insts = KclUtil.Instances();
                if (insts == null || insts.Count == 0) return null;
                var sel = KclUtil.Selected ?? insts[0];
                return sel;
            }
            catch { return null; }
        }

        // ================================================================== 收藏服务器

        public static UIElement BuildServers()
        {
            var sp = KclUi.PageStack();
            var list = ServerFavorites.List();
            sp.Children.Add(KclUi.Header(
                KclL.T("收藏服务器", "Favorite Servers"),
                KclL.T("收藏常玩的服务器 · 一键测延迟与在线人数 · 选中版本后直接进服（需要 PCL 支持快速进服）", "Favorites · ping & players · one-click quick join"),
                KclUi.Pill(KclL.T(list.Count + " 个收藏", list.Count + " saved"), KclUi.Accent2)));
            sp.Children.Add(new Border { Height = 2 });

            // 添加收藏
            var add = new StackPanel();
            add.Children.Add(KclUi.Label(KclL.T("添加服务器", "Add server"), 14, true));
            add.Children.Add(KclUi.Label(KclL.T("地址支持 域名:端口 或 IP:端口，默认端口 25565。", "Address supports host:port, default port 25565."), 10.8, false, true));
            var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 8, 0, 0) };
            TextBox tbName, tbAddr, tbNote;
            var bName = HintBox("名称（例如 朋友生存服）", out tbName); bName.Width = 150;
            var bAddr = HintBox("服务器地址 host:port", out tbAddr); bAddr.Width = 200;
            row.Children.Add(bName); row.Children.Add(bAddr);
            add.Children.Add(row);
            var row2 = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 6, 0, 0) };
            var bNote = HintBox("备注（可选）", out tbNote); bNote.Width = 200;
            row2.Children.Add(bNote);
            row2.Children.Add(KclUi.Button(KclL.T("添加到收藏", "Add"), () =>
            {
                string addr = (tbAddr.Text ?? "").Trim();
                if (string.IsNullOrWhiteSpace(addr)) { KclHub.ShowToast(KclL.T("请先填写服务器地址", "Enter server address first"), true); return; }
                ServerFavorites.Add(tbName.Text, addr, tbNote.Text);
                KclHub.ShowToast(KclL.T("已加入收藏：" + addr, "Added: " + addr));
                KclHub.Open("servers", false, true);
            }, true, 12));
            add.Children.Add(row2);
            sp.Children.Add(Card(add));
            KclUi.AddGap(sp, 12);

            if (list.Count == 0)
            {
                var empty = new StackPanel();
                empty.Children.Add(KclUi.Label(KclL.T("还没有收藏服务器。添加一个后就能在这里测延迟、查看在线人数，并一键快速进服。", "No favorite servers yet. Add one above to ping and quick-join."), 12.4, false, true));
                sp.Children.Add(Card(empty));
                return KclUi.Scroll(sp, 10);
            }

            var cachedInst = CurrentInstance();
            var actions = new List<Action>();
            foreach (var srv in list.ToList())
            {
                var item = srv;
                var body = new StackPanel();
                var top = new Grid();
                top.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                var left = new StackPanel();
                left.Children.Add(KclUi.Label(item.Name ?? item.Address, 14.5, true));
                left.Children.Add(KclUi.Label(item.Address + (string.IsNullOrWhiteSpace(item.Note) ? "" : "   ·   " + item.Note), 11, false, true));
                top.Children.Add(left);
                var status = KclUi.Label(FormatPing(item), 11.5, true);
                status.VerticalAlignment = VerticalAlignment.Center;
                Grid.SetColumn(status, 1);
                top.Children.Add(status);
                body.Children.Add(top);

                var btnRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 10, 0, 0) };
                Action test = null;
                test = () =>
                {
                    status.Text = KclL.T("测速中…", "Pinging…");
                    status.Foreground = KclUi.BC(0xDD, KclUi.Accent2);
                    Task.Run(() =>
                    {
                        var ping = ServerFavorites.Ping(item.Address);
                        Ui(() =>
                        {
                            item.LastPingMs = ping.Ok ? ping.Ms : -1;
                            item.LastOnline = ping.Ok ? ping.Online : -1;
                            item.LastMax = ping.Ok ? ping.Max : -1;
                            item.LastVersion = ping.Ok ? ping.Version : "";
                            item.LastChecked = DateTime.Now.ToString("HH:mm:ss");
                            if (!ping.Ok) item.Note = (item.Note ?? "");
                            try
                            {
                                var all = ServerFavorites.List();
                                var cur = all.FirstOrDefault(x => string.Equals(x.Address, item.Address, StringComparison.OrdinalIgnoreCase));
                                if (cur != null)
                                {
                                    cur.LastPingMs = item.LastPingMs; cur.LastOnline = item.LastOnline; cur.LastMax = item.LastMax;
                                    cur.LastVersion = item.LastVersion; cur.LastChecked = item.LastChecked;
                                    ServerFavorites.Save(all);
                                }
                            }
                            catch { }
                            status.Text = FormatPing(item);
                            if (!ping.Ok && !string.IsNullOrEmpty(ping.Error)) status.Text += " · " + ping.Error;
                            status.Foreground = ping.Ok ? KclUi.BC(0xDD, KclUi.Good) : KclUi.BC(0xDD, KclUi.Bad);
                        });
                    });
                };
                actions.Add(test);
                btnRow.Children.Add(KclUi.Button(KclL.T("测速 / 在线人数", "Ping"), test, false, 11.8, true));
                btnRow.Children.Add(new Border { Width = 6 });
                btnRow.Children.Add(KclUi.Button(KclL.T("一键进服", "Quick Join"), () =>
                {
                    var inst = CurrentInstance();
                    if (inst == null) { KclHub.ShowToast(KclL.T("请先添加一个游戏版本", "No instance available"), true); return; }
                    KclHub.Close();
                    KclUtil.QuickPlayServer(inst, item.Address);
                }, true, 11.8, true));
                btnRow.Children.Add(new Border { Width = 6 });
                btnRow.Children.Add(KclUi.Button(KclL.T("删除", "Delete"), () =>
                {
                    ServerFavorites.Remove(item.Address);
                    KclHub.ShowToast(KclL.T("已删除收藏", "Removed"));
                    KclHub.Open("servers", false, true);
                }, false, 11.8, true));
                body.Children.Add(btnRow);
                sp.Children.Add(Card(body));
                KclUi.AddGap(sp, 10);
            }

            var foot = new StackPanel { Orientation = Orientation.Horizontal };
            foot.Children.Add(KclUi.Button(KclL.T("全部测速", "Ping All"), () => { foreach (var a in actions) a(); }, false, 12, true));
            foot.Children.Add(new Border { Width = 8 });
            var target = cachedInst != null ? cachedInst.Name : KclL.T("未选择版本", "No instance");
            foot.Children.Add(KclUi.Label(KclL.T("一键进服目标版本：" + target, "Quick join target: " + target), 11, false, true));
            sp.Children.Add(foot);
            return KclUi.Scroll(sp, 10);
        }

        private static string FormatPing(FavoriteServer s)
        {
            if (s == null) return "";
            if (s.LastPingMs < 0 || string.IsNullOrEmpty(s.LastChecked)) return KclL.T("未测速", "Not tested");
            string p = s.LastPingMs + " ms";
            string pl = s.LastOnline >= 0 ? (s.LastOnline + "/" + s.LastMax + " 人") : "";
            string ver = string.IsNullOrEmpty(s.LastVersion) ? "" : " · " + s.LastVersion;
            return p + (pl.Length > 0 ? " · " + pl : "") + ver + (string.IsNullOrEmpty(s.LastChecked) ? "" : " · " + s.LastChecked);
        }

        // ================================================================== 资源包 / 光影 / 整合包

        public static UIElement BuildPacks()
        {
            var sp = KclUi.PageStack();
            sp.Children.Add(KclUi.Header(
                KclL.T("资源包 · 光影 · 整合包", "Packs · Shaders · Modpacks"),
                KclL.T("按实例管理资源包与光影开关 · 导入 zip · 导出 / 导入整合包", "Per-instance resource & shader switching · import/export modpacks"),
                KclUi.Pill("NEW", KclUi.Accent2)));
            sp.Children.Add(new Border { Height = 2 });

            var insts = KclUtil.Instances();
            if (insts == null || insts.Count == 0)
            {
                var empty = new StackPanel();
                empty.Children.Add(KclUi.Label(KclL.T("还没有可用版本，请先在「版本管理」添加游戏版本。", "No instances yet. Add one in Instances first."), 12.5, false, true));
                sp.Children.Add(Card(empty));
                return KclUi.Scroll(sp, 10);
            }
            var sel = KclUtil.Selected ?? insts[0];
            var selCard = new StackPanel();
            selCard.Children.Add(KclUi.Label(KclL.T("目标实例", "Target instance"), 10.8, false, true));
            var combo = new WinComboBox { Width = 320, HorizontalAlignment = HorizontalAlignment.Left, FontSize = 12, Margin = new Thickness(0, 5, 0, 0) };
            foreach (var i in insts) combo.Items.Add(i.Name ?? "?");
            int idx = insts.IndexOf(sel);
            combo.SelectedIndex = idx >= 0 ? idx : 0;
            bool guard = true;
            combo.SelectionChanged += (s, e) =>
            {
                if (guard || combo.SelectedIndex < 0 || combo.SelectedIndex >= insts.Count) return;
                KclUtil.SelectInstance(insts[combo.SelectedIndex]);
                KclHub.Open("packs", false, true);
            };
            guard = false;
            selCard.Children.Add(combo);
            sp.Children.Add(Card(selCard));
            KclUi.AddGap(sp, 12);

            var indie = PackManager.IndieDir(sel);
            var actions = new StackPanel();
            actions.Children.Add(KclUi.Label(KclL.T("快捷操作", "Quick actions"), 14, true));
            var row = new WrapPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 8, 0, 0) };
            row.Children.Add(ActionBtn(KclL.T("导入资源包 zip", "Import resource pack"), () =>
            {
                var dlg = new OpenFileDialog { Filter = "资源包 (*.zip)|*.zip|所有文件|*.*", Title = "选择资源包 zip" };
                if (dlg.ShowDialog() != true) return;
                string dst = PackManager.ImportPackFile(sel, false, dlg.FileName);
                KclHub.ShowToast(dst != null ? KclL.T("已导入资源包：" + Path.GetFileName(dst), "Imported " + Path.GetFileName(dst)) : KclL.T("导入失败（仅支持 zip）", "Import failed"), dst == null);
                KclHub.Open("packs", false, true);
            }));
            row.Children.Add(ActionBtn(KclL.T("导入光影 zip", "Import shader"), () =>
            {
                var dlg = new OpenFileDialog { Filter = "光影包 (*.zip)|*.zip|所有文件|*.*", Title = "选择光影包 zip" };
                if (dlg.ShowDialog() != true) return;
                string dst = PackManager.ImportPackFile(sel, true, dlg.FileName);
                KclHub.ShowToast(dst != null ? KclL.T("已导入光影：" + Path.GetFileName(dst), "Imported " + Path.GetFileName(dst)) : KclL.T("导入失败（仅支持 zip）", "Import failed"), dst == null);
                KclHub.Open("packs", false, true);
            }));
            row.Children.Add(ActionBtn(KclL.T("导出当前实例整合包", "Export modpack"), () =>
            {
                KclHub.ShowToast(KclL.T("正在打包整合包，请稍候…", "Exporting modpack…"));
                Task.Run(() =>
                {
                    string zip = PackManager.ExportInstance(sel);
                    Ui(() =>
                    {
                        if (zip != null)
                        {
                            KclHub.ShowToast(KclL.T("已导出整合包：" + Path.GetFileName(zip), "Exported " + Path.GetFileName(zip)));
                            try { KclUtil.OpenPath(zip); } catch { }
                        }
                        else KclHub.ShowToast(KclL.T("导出失败，请检查实例目录", "Export failed"), true);
                    });
                });
            }));
            row.Children.Add(ActionBtn(KclL.T("导入整合包 zip / mrpack", "Import modpack"), () =>
            {
                var dlg = new OpenFileDialog { Filter = "整合包 (*.zip;*.mrpack)|*.zip;*.mrpack|所有文件|*.*", Title = "选择整合包" };
                if (dlg.ShowDialog() != true) return;
                string path = dlg.FileName;
                KclHub.ShowToast(KclL.T("正在导入整合包（mrpack 需要联网下载 Mod）…", "Importing modpack…"));
                Task.Run(() =>
                {
                    string msg;
                    BackupCenter.Create(sel, false, false, "导入整合包前自动备份");
                    bool ok = PackManager.ImportModpack(sel, path, out msg);
                    Ui(() =>
                    {
                        KclHub.ShowToast(msg, !ok);
                        if (ok) KclHub.Open("packs", false, true);
                    });
                });
            }));
            row.Children.Add(ActionBtn(KclL.T("打开实例目录", "Open instance"), () => { if (!string.IsNullOrEmpty(indie)) KclUtil.OpenPath(indie); }));
            actions.Children.Add(row);
            actions.Children.Add(KclUi.Label(KclL.T("提示：开关资源包/光影后需要重启游戏生效；修改 options.txt 前会自动保留一份 .kclbak 备份。", "Restart the game after toggling packs. options.txt gets a .kclbak backup."), 10.6, false, true));
            sp.Children.Add(Card(actions));
            KclUi.AddGap(sp, 12);

            // 资源包
            var rps = PackManager.ListResourcePacks(sel);
            var rpCard = new StackPanel();
            var rpHead = new Grid();
            rpHead.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            rpHead.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var rpLeft = new StackPanel();
            rpLeft.Children.Add(KclUi.Label(KclL.T("资源包", "Resource Packs"), 14.5, true));
            rpLeft.Children.Add(KclUi.Label(KclL.T((indie ?? "") + "\\resourcepacks", "resourcepacks folder"), 10.5, false, true));
            rpHead.Children.Add(rpLeft);
            var rpOpen = KclUi.Button(KclL.T("打开文件夹", "Open folder"), () => { try { Directory.CreateDirectory(PackManager.ResourceDir(sel)); KclUtil.OpenPath(PackManager.ResourceDir(sel)); } catch { } }, false, 11.5, true);
            Grid.SetColumn(rpOpen, 1);
            rpHead.Children.Add(rpOpen);
            rpCard.Children.Add(rpHead);
            KclUi.AddGap(rpCard, 8);
            if (rps.Count == 0)
            {
                rpCard.Children.Add(KclUi.Label(KclL.T("还没有资源包。点击上方「导入资源包 zip」或把 zip 放进 resourcepacks 文件夹后回来刷新。", "No resource packs yet."), 12, false, true));
            }
            foreach (var p in rps)
            {
                var item = p;
                var line = new Grid { Margin = new Thickness(0, 3, 0, 3) };
                line.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                var l = new StackPanel();
                l.Children.Add(KclUi.Label(item.Name, 12.8, true));
                l.Children.Add(KclUi.Label((item.IsDir ? "文件夹" : "zip") + "  ·  " + KclUtil.FmtBytes(item.Size), 10.4, false, true));
                line.Children.Add(l);
                var badge = KclUi.Pill(item.Enabled ? KclL.T("已启用", "On") : KclL.T("未启用", "Off"), item.Enabled ? KclUi.Good : KclUi.Accent2, 10);
                badge.VerticalAlignment = VerticalAlignment.Center;
                badge.Margin = new Thickness(0, 0, 8, 0);
                Grid.SetColumn(badge, 1);
                line.Children.Add(badge);
                var btn = KclUi.Button(item.Enabled ? KclL.T("禁用", "Disable") : KclL.T("启用", "Enable"), () =>
                {
                    PackManager.ToggleResourcePack(sel, item.Name);
                    KclHub.ShowToast(KclL.T("已切换资源包：" + item.Name + "（重启游戏生效）", "Toggled " + item.Name));
                    KclHub.Open("packs", false, true);
                }, !item.Enabled, 11.5, true);
                Grid.SetColumn(btn, 2);
                line.Children.Add(btn);
                rpCard.Children.Add(line);
                rpCard.Children.Add(KclUi.Divider(2));
            }
            sp.Children.Add(Card(rpCard));
            KclUi.AddGap(sp, 12);

            // 光影
            var sps = PackManager.ListShaderPacks(sel);
            string curShader = PackManager.CurrentShaderPack(sel);
            var shCard = new StackPanel();
            var shHead = new Grid();
            shHead.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            shHead.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var shLeft = new StackPanel();
            shLeft.Children.Add(KclUi.Label(KclL.T("光影包", "Shader Packs"), 14.5, true));
            shLeft.Children.Add(KclUi.Label(KclL.T("当前启用：" + (string.IsNullOrEmpty(curShader) ? "无（原版渲染）" : curShader), "Current: " + (string.IsNullOrEmpty(curShader) ? "None" : curShader)), 10.5, false, true));
            shHead.Children.Add(shLeft);
            var shOpen = KclUi.Button(KclL.T("打开文件夹", "Open folder"), () => { try { Directory.CreateDirectory(PackManager.ShaderDir(sel)); KclUtil.OpenPath(PackManager.ShaderDir(sel)); } catch { } }, false, 11.5, true);
            Grid.SetColumn(shOpen, 1);
            shHead.Children.Add(shOpen);
            shCard.Children.Add(shHead);
            KclUi.AddGap(shCard, 8);
            if (sps.Count == 0)
            {
                shCard.Children.Add(KclUi.Label(KclL.T("还没有光影包。点击上方「导入光影 zip」或把 zip 放进 shaderpacks 文件夹。", "No shader packs yet."), 12, false, true));
            }
            if (!string.IsNullOrEmpty(curShader))
            {
                var off = KclUi.Button(KclL.T("关闭光影（切回原版）", "Disable shader"), () =>
                {
                    PackManager.SetShaderPack(sel, "");
                    KclHub.ShowToast(KclL.T("已关闭光影（重启游戏生效）", "Shader disabled"));
                    KclHub.Open("packs", false, true);
                }, false, 11.5, true);
                off.HorizontalAlignment = HorizontalAlignment.Left;
                shCard.Children.Add(off);
                KclUi.AddGap(shCard, 6);
            }
            foreach (var p in sps)
            {
                var item = p;
                var line = new Grid { Margin = new Thickness(0, 3, 0, 3) };
                line.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                var l = new StackPanel();
                l.Children.Add(KclUi.Label(item.Name, 12.8, true));
                l.Children.Add(KclUi.Label((item.IsDir ? "文件夹" : "zip") + "  ·  " + KclUtil.FmtBytes(item.Size), 10.4, false, true));
                line.Children.Add(l);
                var badge = KclUi.Pill(item.Enabled ? KclL.T("当前使用", "Active") : KclL.T("未启用", "Off"), item.Enabled ? KclUi.Good : KclUi.Accent2, 10);
                badge.VerticalAlignment = VerticalAlignment.Center;
                badge.Margin = new Thickness(0, 0, 8, 0);
                Grid.SetColumn(badge, 1);
                line.Children.Add(badge);
                var btn = KclUi.Button(item.Enabled ? KclL.T("关闭", "Off") : KclL.T("一键启用", "Use"), () =>
                {
                    PackManager.ToggleShaderPack(sel, item.Name);
                    KclHub.ShowToast(KclL.T("已切换光影：" + item.Name + "（重启游戏生效）", "Shader: " + item.Name));
                    KclHub.Open("packs", false, true);
                }, !item.Enabled, 11.5, true);
                Grid.SetColumn(btn, 2);
                line.Children.Add(btn);
                shCard.Children.Add(line);
                shCard.Children.Add(KclUi.Divider(2));
            }
            sp.Children.Add(Card(shCard));
            return KclUi.Scroll(sp, 10);
        }

        private static Border ActionBtn(string text, Action click)
        {
            var b = KclUi.Button(text, click, false, 11.8, true);
            b.Margin = new Thickness(0, 0, 8, 8);
            return b;
        }
    }
}