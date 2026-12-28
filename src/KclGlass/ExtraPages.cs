using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using PCL;
using Path = System.IO.Path;
using WinComboBox = System.Windows.Controls.ComboBox;

namespace KclGlass
{
    /// <summary>KCL PRO 1.3.0 新增页面：启动诊断 / 时长与相册 / 迁移与隔离。</summary>
    internal static class ExtraPages
    {
        // ------------------------------------------------------------------ 通用

        private static Grid Card(UIElement content) { return KclUi.GlassCard(content, 20, new Thickness(18, 14, 18, 14)); }

        private static Border SectionTitle(string title, string sub = null)
        {
            var sp = new StackPanel();
            sp.Children.Add(KclUi.Label(title, 15, true));
            if (!string.IsNullOrEmpty(sub)) sp.Children.Add(KclUi.Label(sub, 10.8, false, true));
            return new Border { Child = sp, Margin = new Thickness(0, 0, 0, 8) };
        }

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

        private static ModMinecraft.McInstance InstanceSelector(StackPanel sp, string pageKey)
        {
            var insts = KclUtil.Instances();
            if (insts.Count == 0)
            {
                sp.Children.Add(Card(new StackPanel
                {
                    Children = { KclUi.Label(KclL.T("还没有可用版本，请先在「版本管理」添加游戏版本。", "No instances yet. Add one in Instances first."), 12.5, false, true) }
                }));
                KclUi.AddGap(sp, 12);
                return null;
            }
            var sel = KclUtil.Selected ?? insts[0];
            var body = new StackPanel();
            body.Children.Add(KclUi.Label(KclL.T("目标版本（体检 / 崩溃分析 / 实例配置都作用于这里）", "Target instance (health / crash / instance config)"), 10.8, false, true));
            var combo = new WinComboBox { Width = 300, HorizontalAlignment = HorizontalAlignment.Left, FontSize = 12, Margin = new Thickness(0, 5, 0, 0) };
            foreach (var i in insts) combo.Items.Add(i.Name ?? "?");
            int idx = insts.IndexOf(sel);
            bool guard = true;
            combo.SelectedIndex = idx >= 0 ? idx : 0;
            guard = false;
            combo.SelectionChanged += (s, e) =>
            {
                if (guard || combo.SelectedIndex < 0 || combo.SelectedIndex >= insts.Count) return;
                KclUtil.SelectInstance(insts[combo.SelectedIndex]);
                KclHub.Open(pageKey, false, true);
            };
            body.Children.Add(combo);
            sp.Children.Add(Card(body));
            KclUi.AddGap(sp, 12);
            return sel;
        }

        private static string PillColorHex(string level)
        {
            return level == "bad" ? "#FF9DA8" : level == "warn" ? "#FFD08A" : level == "good" ? "#8FF0CF" : "#9AE4FF";
        }

        private static Color LevelColor(string level)
        {
            if (level == "bad") return KclUi.Bad;
            if (level == "warn") return KclUi.Warn;
            if (level == "good") return KclUi.Good;
            return KclUi.Accent2;
        }

        // ================================================================== 启动诊断

        public static UIElement BuildDiagnostics()
        {
            DownloadQueueService.Init();
            var sp = KclUi.PageStack();
            sp.Children.Add(KclUi.Header(
                KclL.T("启动诊断", "Diagnostics"),
                KclL.T("Mod 体检与联网更新 · 存档/实例自动备份 · 崩溃诊断 · 下载队列与镜像测速", "Mod health & updates · save/instance backups · crash analysis · download queue & mirror speed test")));
            var inst = InstanceSelector(sp, "diagnostics");

            // ---------- Mod 一键体检
            var mod = new StackPanel();
            var modTop = new StackPanel();
            var modTitles = new StackPanel();
            modTitles.Children.Add(KclUi.Label(KclL.T("Mod 一键体检", "Mod health check"), 15, true));
            modTitles.Children.Add(KclUi.Label(KclL.T("检查重复 Mod、缺失前置与已知冲突；重复项可一键禁用旧版本；支持 Modrinth 联网检查更新。", "Duplicate mods, missing dependencies and known conflicts; old duplicates can be disabled; Modrinth update check."), 10.8, false, true));
            modTop.Children.Add(modTitles);
            var modBtns = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 8, 0, 0) };
            var modHost = new StackPanel { Margin = new Thickness(0, 10, 0, 0) };
            ModHealth.Report lastReport = null;
            var modUpdates = new List<ModUpdateInfo>();
            bool modChecked = false;
            string modCheckMsg = "";
            Action checkUpdates = null;
            Action refreshMod = null;
            refreshMod = () =>
            {
                modHost.Children.Clear();
                lastReport = ModHealth.Scan(inst);
                var sumRow = new StackPanel { Orientation = Orientation.Horizontal };
                sumRow.Children.Add(KclUi.Pill(lastReport.HasBad ? KclL.T("需要处理", "Needs fix") : (lastReport.Issues.Any(i => i.Level == "warn") ? KclL.T("需确认", "Check") : KclL.T("状态良好", "Healthy")), LevelColor(lastReport.HasBad ? "bad" : (lastReport.Issues.Any(i => i.Level == "warn") ? "warn" : "good")), 10));
                var cnt = KclUi.Label(KclL.T("启用 ", "Enabled ") + lastReport.Enabled + KclL.T(" · 禁用 ", " · Disabled ") + lastReport.Disabled, 11, false, true);
                cnt.Margin = new Thickness(9, 0, 0, 0); cnt.VerticalAlignment = VerticalAlignment.Center;
                sumRow.Children.Add(cnt);
                modHost.Children.Add(sumRow);
                var sumTb = KclUi.Label(lastReport.Summary, 12, true);
                sumTb.Margin = new Thickness(0, 7, 0, 4);
                modHost.Children.Add(sumTb);
                int shown = 0;
                foreach (var issue in lastReport.Issues)
                {
                    if (shown++ >= 12) break;
                    var ib = new Border
                    {
                        CornerRadius = new CornerRadius(12),
                        Padding = new Thickness(12, 8, 12, 9),
                        Margin = new Thickness(0, 4, 0, 0),
                        Background = KclUi.BC(0x26, LevelColor(issue.Level)),
                        BorderBrush = KclUi.BC(0x66, LevelColor(issue.Level)),
                        BorderThickness = new Thickness(1)
                    };
                    var isp = new StackPanel();
                    isp.Children.Add(KclUi.Label(issue.Title, 12, true));
                    if (!string.IsNullOrEmpty(issue.Detail))
                    {
                        var dl = KclUi.Label(issue.Detail, 10.7, false, true);
                        dl.Margin = new Thickness(0, 2, 0, 0);
                        isp.Children.Add(dl);
                    }
                    ib.Child = isp;
                    modHost.Children.Add(ib);
                }
                if (lastReport.Issues.Count > 12)
                    modHost.Children.Add(KclUi.Label(KclL.T("还有 ", "And ") + (lastReport.Issues.Count - 12) + KclL.T(" 条，可复制完整报告查看。", " more; copy the full report to see all."), 10.5, false, true));
                if (modChecked)
                {
                    var upHead = KclUi.Label(modUpdates.Count > 0 ? KclL.T("Modrinth 发现 " + modUpdates.Count + " 个可更新 Mod", modUpdates.Count + " updates found on Modrinth") : (string.IsNullOrEmpty(modCheckMsg) ? KclL.T("联网检查：所有 Mod 已是最新（或未被 Modrinth 收录）", "All mods are up to date (or not on Modrinth)") : modCheckMsg), 12.2, true);
                    upHead.Margin = new Thickness(0, 12, 0, 4);
                    if (modUpdates.Count > 0)
                    {
                        var upRow = new Grid { Margin = new Thickness(0, 12, 0, 4) };
                        upRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                        upRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                        upHead.Margin = new Thickness(0);
                        upHead.VerticalAlignment = VerticalAlignment.Center;
                        upRow.Children.Add(upHead);
                        var allBtn = KclUi.Button(KclL.T("全部更新（" + modUpdates.Count + "）", "Update all (" + modUpdates.Count + ")"), () =>
                        {
                            var items = modUpdates.ToList();
                            if (items.Count == 0) return;
                            KclHub.ShowToast(KclL.T("正在批量更新 " + items.Count + " 个 Mod…", "Updating " + items.Count + " mods…"));
                            Task.Run(() =>
                            {
                                int ok = 0, fail = 0;
                                foreach (var upd0 in items)
                                {
                                    try
                                    {
                                        string err0;
                                        if (ModUpdater.DownloadAndInstall(upd0, out err0)) ok++; else fail++;
                                    }
                                    catch { fail++; }
                                }
                                RunOnUi(() =>
                                {
                                    KclHub.ShowToast(fail == 0
                                        ? KclL.T("已全部更新 " + ok + " 个 Mod（重启游戏生效）", "Updated " + ok + " mods (restart game)")
                                        : KclL.T("批量更新完成：成功 " + ok + " 个，失败 " + fail + " 个", "Batch update: " + ok + " ok, " + fail + " failed"), fail > 0);
                                    if (checkUpdates != null) checkUpdates();
                                });
                            });
                        }, true, 11.2, true);
                        Grid.SetColumn(allBtn, 1);
                        upRow.Children.Add(allBtn);
                        modHost.Children.Add(upRow);
                    }
                    else
                    {
                        modHost.Children.Add(upHead);
                    }
                    foreach (var u in modUpdates.ToList())
                    {
                        var upd = u;
                        var ub = new Border
                        {
                            CornerRadius = new CornerRadius(12), Padding = new Thickness(12, 7, 10, 8), Margin = new Thickness(0, 4, 0, 0),
                            Background = KclUi.BC(0x22, KclUi.Accent2), BorderBrush = KclUi.BC(0x55, KclUi.Accent2), BorderThickness = new Thickness(1)
                        };
                        var ug = new Grid();
                        ug.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                        ug.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                        var ul = new StackPanel();
                        ul.Children.Add(KclUi.Label(upd.ModName, 12.2, true));
                        ul.Children.Add(KclUi.Label(upd.CurrentVersion + "  →  " + upd.LatestVersion + "  ·  " + upd.NewFileName, 10.5, false, true));
                        ug.Children.Add(ul);
                        var dlBtn = KclUi.Button(KclL.T("下载更新", "Update"), () =>
                        {
                            var cur = upd;
                            KclHub.ShowToast(KclL.T("正在下载更新：" + cur.ModName, "Downloading " + cur.ModName));
                            Task.Run(() =>
                            {
                                string err;
                                bool ok = ModUpdater.DownloadAndInstall(cur, out err);
                                RunOnUi(() =>
                                {
                                    KclHub.ShowToast(ok ? KclL.T("已更新：" + cur.ModName + " → " + cur.LatestVersion + "（重启生效）", "Updated " + cur.ModName) : KclL.T("更新失败：" + err, "Update failed: " + err), !ok);
                                    if (ok && checkUpdates != null) checkUpdates();
                                });
                            });
                        }, true, 11.4, true);
                        dlBtn.VerticalAlignment = VerticalAlignment.Center;
                        Grid.SetColumn(dlBtn, 1);
                        ug.Children.Add(dlBtn);
                        ub.Child = ug;
                        modHost.Children.Add(ub);
                    }
                }
            };
            modBtns.Children.Add(KclUi.Button(KclL.T("一键体检", "Run check"), () => { refreshMod(); KclHub.ShowToast(KclL.T("Mod 体检完成", "Mod health check finished")); }, true, 11.6, true));
            checkUpdates = () =>
            {
                if (inst == null) return;
                KclHub.ShowToast(KclL.T("正在联网检查 Mod 更新（Modrinth）…", "Checking Modrinth for updates…"));
                Task.Run(() =>
                {
                    string err;
                    var found = ModUpdater.Check(inst, out err);
                    RunOnUi(() =>
                    {
                        modChecked = true; modUpdates = found ?? new List<ModUpdateInfo>();
                        modCheckMsg = string.IsNullOrEmpty(err) ? "" : KclL.T("联网检查失败：" + err, "Update check failed: " + err);
                        refreshMod();
                        KclHub.ShowToast(modUpdates.Count > 0 ? KclL.T("发现 " + modUpdates.Count + " 个 Mod 可更新", modUpdates.Count + " updates available") : (string.IsNullOrEmpty(modCheckMsg) ? KclL.T("Mod 已是最新（或未收录到 Modrinth）", "Mods are up to date") : modCheckMsg), !string.IsNullOrEmpty(modCheckMsg));
                    });
                });
            };
            modBtns.Children.Add(Margin(KclUi.Button(KclL.T("检查 Mod 更新", "Check updates"), () => { if (checkUpdates != null) checkUpdates(); }, false, 11.6, true), 6));
            modBtns.Children.Add(Margin(KclUi.Button(KclL.T("修复重复 Mod", "Fix duplicates"), () =>
            {
                int moved = ModHealth.FixDuplicates(inst);
                refreshMod();
                KclHub.ShowToast(moved > 0 ? KclL.T("已禁用 ", "Disabled ") + moved + KclL.T(" 个重复旧版本", " duplicate old files") : KclL.T("没有需要修复的重复 Mod", "No duplicate mods to fix"));
            }, false, 11.6, true), 6));
            modBtns.Children.Add(Margin(KclUi.Button(KclL.T("打开 mods 目录", "Open mods"), () => { try { KclUtil.OpenPath(ModHealth.ModsDir(inst)); } catch { } }, false, 11.6, true), 6));
            modBtns.Children.Add(Margin(KclUi.Button(KclL.T("复制报告", "Copy report"), () =>
            {
                try { Clipboard.SetText(ModHealth.BuildTextReport(lastReport ?? ModHealth.Scan(inst))); KclHub.ShowToast(KclL.T("体检报告已复制到剪贴板", "Report copied")); }
                catch { KclHub.ShowToast(KclL.T("复制失败", "Copy failed"), true); }
            }, false, 11.6, true), 6));
            modTop.Children.Add(modBtns);
            mod.Children.Add(modTop);
            mod.Children.Add(modHost);
            refreshMod();
            sp.Children.Add(Card(mod));
            KclUi.AddGap(sp, 12);

            // ---------- 存档自动快照
            var snap = new StackPanel();
            var snapTop = new StackPanel();
            var snapTitles = new StackPanel();
            snapTitles.Children.Add(KclUi.Label(KclL.T("存档自动快照", "Automatic save snapshots"), 15, true));
            snapTitles.Children.Add(KclUi.Label(KclL.T("启动前自动给最近存档拍快照；恢复时生成新副本，不覆盖原存档。", "Snapshots latest world before launch; restore creates a copy and never overwrites."), 10.8, false, true));
            snapTop.Children.Add(snapTitles);
            var snapBtns = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 8, 0, 0) };
            var snapHost = new StackPanel { Margin = new Thickness(0, 10, 0, 0) };
            Action refreshSnap = null;
            refreshSnap = () =>
            {
                snapHost.Children.Clear();
                var list = SaveSnapshots.List();
                if (list.Count == 0)
                {
                    snapHost.Children.Add(KclUi.Label(KclL.T("还没有快照。开启下方自动快照后，每次启动前会自动保存最近存档（默认最多保留 5 份）。", "No snapshots yet. Enable auto snapshot below and the latest world is backed up before every launch."), 11.5, false, true));
                    return;
                }
                foreach (var s in list.Take(6))
                {
                    var row = new Grid { Margin = new Thickness(0, 5, 0, 5) };
                    row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                    row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                    var ls = new StackPanel();
                    ls.Children.Add(KclUi.Label(s.WorldName ?? "存档快照", 12.5, true));
                    ls.Children.Add(KclUi.Label(s.CreatedUtc.ToLocalTime().ToString("MM-dd HH:mm") + "  ·  " + KclUtil.FmtBytes(s.Size) + (string.IsNullOrEmpty(s.InstanceName) ? "" : "  ·  " + s.InstanceName), 10.3, false, true));
                    row.Children.Add(ls);
                    var br = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                    br.Children.Add(KclUi.Button(KclL.T("恢复副本", "Restore copy"), () =>
                    {
                        var cur = s;
                        var dst = SaveSnapshots.RestoreCopy(cur);
                        if (dst != null) { KclHub.ShowToast(KclL.T("已恢复为新存档副本：", "Restored as new world: ") + Path.GetFileName(dst)); try { KclUtil.OpenPath(Path.GetDirectoryName(dst)); } catch { } }
                        else KclHub.ShowToast(KclL.T("恢复失败", "Restore failed"), true);
                    }, false, 10.8, true));
                    var loc = KclUi.Button(KclL.T("定位", "Locate"), () => { try { KclUtil.OpenPath(s.ZipPath); } catch { } }, false, 10.8, true);
                    loc.Margin = new Thickness(5, 0, 0, 0); br.Children.Add(loc);
                    var del = KclUi.Button(KclL.T("删除", "Delete"), () => { SaveSnapshots.Delete(s); refreshSnap(); KclHub.ShowToast(KclL.T("快照已删除", "Snapshot deleted")); }, false, 10.8, true);
                    del.Margin = new Thickness(5, 0, 0, 0); br.Children.Add(del);
                    Grid.SetColumn(br, 1);
                    row.Children.Add(br);
                    snapHost.Children.Add(row);
                }
            };
            snapBtns.Children.Add(KclUi.Button(KclL.T("立即快照", "Snapshot now"), () =>
            {
                try
                {
                    var worlds = WorldData.RecentWorlds(1);
                    if (worlds == null || worlds.Count == 0) { KclHub.ShowToast(KclL.T("没有找到存档", "No worlds found"), true); return; }
                    var w = worlds[0];
                    var info = SaveSnapshots.CreateSnapshot(w.Path, w.Instance != null ? w.Instance.Name : "", w.Name);
                    refreshSnap();
                    KclHub.ShowToast(info != null ? KclL.T("已创建快照：", "Snapshot created: ") + (info.WorldName ?? "") : KclL.T("快照失败", "Snapshot failed"), info == null);
                }
                catch (Exception ex) { KclHub.ShowToast(ex.Message, true); }
            }, true, 11.6, true));
            snapBtns.Children.Add(Margin(KclUi.Button(KclL.T("刷新", "Refresh"), refreshSnap, false, 11.6, true), 6));
            snapBtns.Children.Add(Margin(KclUi.Button(KclL.T("打开快照目录", "Open folder"), () => { try { Directory.CreateDirectory(SaveSnapshots.SnapDir); KclUtil.OpenPath(SaveSnapshots.SnapDir); } catch { } }, false, 11.6, true), 6));
            snapTop.Children.Add(snapBtns);
            snap.Children.Add(snapTop);
            snap.Children.Add(snapHost);
            KclUi.AddGap(snap, 6);
            snap.Children.Add(KclUi.Divider());
            snap.Children.Add(KclUi.SettingRow(
                KclL.T("启动前自动快照", "Auto snapshot before launch"),
                KclL.T("每次启动前异步备份最近存档（不阻塞启动），自动清理超出保留数量的旧快照。", "Back up the latest world before launch asynchronously; old ones are pruned automatically."),
                KclUi.Toggle(KclStore.GetBool("AutoSnapshot", true), v => { KclStore.Set("AutoSnapshot", v); KclMotion.Toast(v ? KclL.T("已开启启动前自动快照", "Auto snapshot on") : KclL.T("已关闭启动前自动快照", "Auto snapshot off")); })));
            refreshSnap();
            sp.Children.Add(Card(snap));
            KclUi.AddGap(sp, 12);

            // ---------- 实例整包备份 / 定时自动备份
            var bk = new StackPanel();
            var bkTop = new StackPanel();
            var bkTitles = new StackPanel();
            bkTitles.Children.Add(KclUi.Label(KclL.T("实例配置备份", "Instance config backups"), 15, true));
            bkTitles.Children.Add(KclUi.Label(KclL.T("整包备份当前实例的 mods / config / options / 资源包与光影；启动前自动备份配置，故障可一键回滚。", "Back up mods, config, options, packs; auto-backup config before launch and roll back in one click."), 10.8, false, true));
            bkTop.Children.Add(bkTitles);
            var bkHost = new StackPanel { Margin = new Thickness(0, 10, 0, 0) };
            Action refreshBk = null;
            refreshBk = () =>
            {
                bkHost.Children.Clear();
                var list = BackupCenter.List();
                if (list.Count == 0)
                {
                    bkHost.Children.Add(KclUi.Label(KclL.T("还没有实例备份。点击「立即备份实例」创建一个完整备份。", "No backups yet. Click Backup now to create a full backup."), 11.5, false, true));
                    return;
                }
                foreach (var b in list.Take(6))
                {
                    var bkItem = b;
                    var row = new Grid { Margin = new Thickness(0, 5, 0, 5) };
                    row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                    row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                    var ls = new StackPanel();
                    ls.Children.Add(KclUi.Label((string.IsNullOrEmpty(bkItem.InstanceName) ? "实例备份" : bkItem.InstanceName) + (string.IsNullOrEmpty(bkItem.Note) ? "" : "  ·  " + bkItem.Note), 12.5, true));
                    ls.Children.Add(KclUi.Label(bkItem.CreatedUtc.ToLocalTime().ToString("MM-dd HH:mm") + "  ·  " + KclUtil.FmtBytes(bkItem.Size) + (bkItem.IncludeMods ? "  ·  含 Mods" : "  ·  仅配置"), 10.3, false, true));
                    row.Children.Add(ls);
                    var br = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                    br.Children.Add(KclUi.Button(KclL.T("回滚恢复", "Restore"), () =>
                    {
                        var cur = bkItem;
                        KclHub.ShowToast(KclL.T("正在恢复备份（会先自动备份当前配置）…", "Restoring backup…"));
                        Task.Run(() =>
                        {
                            string msg;
                            bool ok = BackupCenter.Restore(cur, inst, out msg);
                            RunOnUi(() => { KclHub.ShowToast(msg, !ok); if (ok) refreshBk(); });
                        });
                    }, false, 10.8, true));
                    var loc = KclUi.Button(KclL.T("定位", "Locate"), () => { try { KclUtil.OpenPath(bkItem.ZipPath); } catch { } }, false, 10.8, true);
                    loc.Margin = new Thickness(5, 0, 0, 0); br.Children.Add(loc);
                    var del = KclUi.Button(KclL.T("删除", "Delete"), () => { BackupCenter.Delete(bkItem); refreshBk(); KclHub.ShowToast(KclL.T("备份已删除", "Backup deleted")); }, false, 10.8, true);
                    del.Margin = new Thickness(5, 0, 0, 0); br.Children.Add(del);
                    Grid.SetColumn(br, 1);
                    row.Children.Add(br);
                    bkHost.Children.Add(row);
                }
            };
            var bkBtns = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 8, 0, 0) };
            bkBtns.Children.Add(KclUi.Button(KclL.T("立即备份实例", "Backup now"), () =>
            {
                if (inst == null) { KclHub.ShowToast(KclL.T("请先选择实例", "Select an instance first"), true); return; }
                KclHub.ShowToast(KclL.T("正在打包实例备份，请稍候…", "Creating instance backup…"));
                var target = inst;
                Task.Run(() =>
                {
                    string zip = BackupCenter.Create(target, true, false, "手动整包备份");
                    RunOnUi(() =>
                    {
                        refreshBk();
                        KclHub.ShowToast(zip != null ? KclL.T("实例备份完成：" + Path.GetFileName(zip), "Backup created") : KclL.T("备份失败，请检查实例目录", "Backup failed"), zip == null);
                    });
                });
            }, true, 11.6, true));
            bkBtns.Children.Add(Margin(KclUi.Button(KclL.T("刷新", "Refresh"), refreshBk, false, 11.6, true), 6));
            bkBtns.Children.Add(Margin(KclUi.Button(KclL.T("打开备份目录", "Open folder"), () => { try { Directory.CreateDirectory(BackupCenter.Dir); KclUtil.OpenPath(BackupCenter.Dir); } catch { } }, false, 11.6, true), 6));
            bkTop.Children.Add(bkBtns);
            bk.Children.Add(bkTop);
            bk.Children.Add(bkHost);
            KclUi.AddGap(bk, 6);
            bk.Children.Add(KclUi.Divider());
            bk.Children.Add(KclUi.SettingRow(
                KclL.T("启动前自动备份实例配置", "Auto-backup instance config before launch"),
                KclL.T("每次启动前异步备份 options / config / 资源包列表等轻量配置（保留最近 3 份），不阻塞启动。", "Back up options/config/packs before launch asynchronously (keep latest 3)."),
                KclUi.Toggle(KclStore.GetBool("AutoInstanceBackup", true), v => { KclStore.Set("AutoInstanceBackup", v); KclMotion.Toast(v ? KclL.T("已开启实例自动备份", "Instance auto-backup on") : KclL.T("已关闭实例自动备份", "Instance auto-backup off")); })));
            refreshBk();
            sp.Children.Add(Card(bk));
            KclUi.AddGap(sp, 12);

            // ---------- 崩溃日志分析
            var crash = new StackPanel();
            var crashTop = new StackPanel();
            var crashTitles = new StackPanel();
            crashTitles.Children.Add(KclUi.Label(KclL.T("崩溃日志分析", "Crash log analysis"), 15, true));
            crashTitles.Children.Add(KclUi.Label(KclL.T("自动找到最新崩溃报告 / latest.log，识别内存不足、Java 版本、Mod 冲突、Mixin、OpenGL 等问题。", "Finds the newest crash report / latest.log and diagnoses OOM, Java, mod conflicts, Mixin and OpenGL issues."), 10.8, false, true));
            crashTop.Children.Add(crashTitles);
            var crashHost = new StackPanel { Margin = new Thickness(0, 10, 0, 0) };
            string latestCrashFile = "";
            CrashAnalyzer.Result lastCrashRes = null;
            var crashSuspects = new List<ModHealth.ModFileInfo>();
            Action refreshCrash = null;
            refreshCrash = () =>
            {
                crashHost.Children.Clear();
                CrashAnalyzer.Result res = CrashAnalyzer.Analyze(inst);
                lastCrashRes = res;
                crashSuspects = ModUpdater.FindCrashSuspects(inst, res);
                latestCrashFile = res.FilePath ?? "";
                Color c = LevelColor(res.Level);
                var head = new Border
                {
                    CornerRadius = new CornerRadius(14), Padding = new Thickness(13, 10, 13, 11),
                    Background = KclUi.BC(0x24, c), BorderBrush = KclUi.BC(0x66, c), BorderThickness = new Thickness(1)
                };
                var hs = new StackPanel();
                var hr = new StackPanel { Orientation = Orientation.Horizontal };
                hr.Children.Add(KclUi.Pill(res.Level == "bad" ? KclL.T("严重", "Error") : res.Level == "warn" ? KclL.T("警告", "Warning") : KclL.T("正常", "OK"), c, 9.6));
                var tt = KclUi.Label(res.Title ?? "", 13.5, true);
                tt.Margin = new Thickness(9, 0, 0, 0); tt.VerticalAlignment = VerticalAlignment.Center;
                hr.Children.Add(tt);
                hs.Children.Add(hr);
                var sm = KclUi.Label(res.Summary ?? "", 11.5, false, true);
                sm.Margin = new Thickness(0, 7, 0, 0);
                hs.Children.Add(sm);
                if (!string.IsNullOrEmpty(res.FilePath))
                {
                    var fp = KclUi.Label(res.Time.ToString("yyyy-MM-dd HH:mm") + "  ·  " + res.FilePath, 9.9, false, true);
                    fp.Margin = new Thickness(0, 6, 0, 0);
                    fp.TextTrimming = TextTrimming.CharacterEllipsis;
                    fp.TextWrapping = TextWrapping.NoWrap;
                    fp.ToolTip = res.FilePath;
                    hs.Children.Add(fp);
                }
                head.Child = hs;
                crashHost.Children.Add(head);
                if (res.Advices != null && res.Advices.Count > 0)
                {
                    var asPanel = new StackPanel { Margin = new Thickness(2, 9, 0, 0) };
                    foreach (string a in res.Advices)
                    {
                        var al = KclUi.Label("· " + a, 11.2, false, true);
                        al.Margin = new Thickness(0, 2, 0, 2);
                        asPanel.Children.Add(al);
                    }
                    crashHost.Children.Add(asPanel);
                }
                if (res.Clues != null && res.Clues.Count > 0)
                {
                    var clueBox = new Border { CornerRadius = new CornerRadius(12), Background = KclUi.B(0x3C, 0x06, 0x10, 0x20), BorderBrush = KclUi.B(0x30, 0xFF, 0xFF, 0xFF), BorderThickness = new Thickness(1), Margin = new Thickness(0, 8, 0, 0), Padding = new Thickness(11, 8, 11, 8) };
                    var clueTb = new TextBlock
                    {
                        FontFamily = new FontFamily("Consolas, Microsoft YaHei UI"), FontSize = 10.3,
                        Foreground = KclUi.B(0xE8, 0xFF, 0xFF, 0xFF), TextWrapping = TextWrapping.Wrap,
                        Text = string.Join("\n", res.Clues.Take(8).ToArray())
                    };
                    clueBox.Child = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, MaxHeight = 150, Content = clueTb };
                    crashHost.Children.Add(clueBox);
                }
                if (crashSuspects != null && crashSuspects.Count > 0)
                {
                    var sus = KclUi.Label(KclL.T("疑似报错 Mod：" + string.Join("、", crashSuspects.Select(x => string.IsNullOrEmpty(x.Name) ? x.FileName : x.Name).ToArray()), "Suspect mods: " + string.Join(", ", crashSuspects.Select(x => x.FileName).ToArray())), 11.2, true);
                    sus.Margin = new Thickness(2, 9, 0, 0);
                    sus.Foreground = new SolidColorBrush(KclUi.Warn);
                    crashHost.Children.Add(sus);
                }
            };
            var crashBtns = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 8, 0, 0) };
            crashBtns.Children.Add(KclUi.Button(KclL.T("重新分析", "Analyze again"), () => { refreshCrash(); KclHub.ShowToast(KclL.T("已重新分析最新日志", "Latest log analyzed")); }, true, 11.6, true));
            crashBtns.Children.Add(Margin(KclUi.Button(KclL.T("禁用疑似报错 Mod", "Disable suspect mods"), () =>
            {
                if (crashSuspects == null || crashSuspects.Count == 0) { KclHub.ShowToast(KclL.T("日志中没有匹配到已安装的 Mod", "No installed mods matched in the log"), true); return; }
                int n = ModUpdater.DisableMods(crashSuspects);
                refreshCrash(); refreshMod();
                KclHub.ShowToast(n > 0 ? KclL.T("已禁用 " + n + " 个疑似报错 Mod（重启游戏验证；可在 mods 目录改回 .jar）", "Disabled " + n + " suspect mods") : KclL.T("禁用失败，请检查文件占用", "Failed to disable mods"), n == 0);
            }, false, 11.6, true), 6));
            crashBtns.Children.Add(Margin(KclUi.Button(KclL.T("AI 排障", "AI diagnose"), () =>
            {
                var r = lastCrashRes;
                string prompt = "请帮我分析这次 Minecraft 启动问题并给出详细修复步骤。\n"
                    + "问题类型：" + (r != null ? r.Title : "未知") + "\n"
                    + "日志摘要：" + (r != null ? r.Summary : "") + "\n"
                    + "日志文件：" + (r != null ? r.FilePath : "") + "\n"
                    + "关键线索：\n" + (r != null && r.Clues != null ? string.Join("\n", r.Clues.Take(8).ToArray()) : "");
                AiWorkspace.Prompt(prompt);
            }, false, 11.6, true), 6));
            crashBtns.Children.Add(Margin(KclUi.Button(KclL.T("打开日志位置", "Open log"), () =>
            {
                try { if (!string.IsNullOrEmpty(latestCrashFile)) KclUtil.OpenPath(latestCrashFile); else KclHub.ShowToast(KclL.T("尚未找到日志文件", "No log found"), true); } catch { }
            }, false, 11.6, true), 6));
            crashBtns.Children.Add(Margin(KclUi.Button(KclL.T("Java 管理", "Java"), () => KclHub.Open("java"), false, 11.6, true), 6));
            crashBtns.Children.Add(Margin(KclUi.Button(KclL.T("启动与内存", "Launch & RAM"), () => KclHub.Open("launch"), false, 11.6, true), 6));
            crashTop.Children.Add(crashBtns);
            crash.Children.Add(crashTop);
            crash.Children.Add(crashHost);
            refreshCrash();
            sp.Children.Add(Card(crash));
            KclUi.AddGap(sp, 12);

            // ---------- 下载队列中心
            var dl = new StackPanel();
            dl.Children.Add(KclUi.Label(KclL.T("下载队列中心", "Download queue"), 15, true));
            dl.Children.Add(KclUi.Label(KclL.T("支持多个 HTTP/HTTPS 直链并行下载、.part 断点续传、失败自动重试 2 次；文件保存到 PCL\\KCLPro\\downloads。", "Parallel HTTP/HTTPS downloads with .part resume and automatic retry; saved to PCL\\KCLPro\\downloads."), 10.8, false, true));
            KclUi.AddGap(dl, 9);
            var inputRow = new Grid { Margin = new Thickness(0, 0, 0, 4) };
            inputRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            inputRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var urlBox = KclUi.InputBox("", KclL.T("粘贴下载直链，如 https://…/mod.jar", "Paste a direct URL, e.g. https://…/mod.jar"), false, double.NaN, 34);
            var urlTb = FindBox(urlBox);
            inputRow.Children.Add(urlBox);
            var addBtn = KclUi.Button(KclL.T("加入队列", "Add to queue"), () =>
            {
                string u = urlTb != null ? (urlTb.Text ?? "").Trim() : "";
                if (string.IsNullOrEmpty(u)) { KclHub.ShowToast(KclL.T("请先输入下载链接", "Enter a URL first"), true); return; }
                DownloadQueueService.Enqueue(u, null);
                if (urlTb != null) urlTb.Text = "";
                KclHub.ShowToast(KclL.T("已加入下载队列", "Added to download queue"));
            }, true, 11.8, true);
            addBtn.VerticalAlignment = VerticalAlignment.Center; addBtn.Margin = new Thickness(8, 0, 0, 0);
            Grid.SetColumn(addBtn, 1);
            inputRow.Children.Add(addBtn);
            dl.Children.Add(inputRow);
            KclUi.AddGap(dl, 6);
            var dlTools = new WrapPanel();
            dlTools.Children.Add(KclUi.Button(KclL.T("重试失败 / 已取消", "Retry failed"), () => { DownloadQueueService.RetryFailed(); KclHub.ShowToast(KclL.T("已重新排队", "Re-queued")); }, false, 11, true));
            dlTools.Children.Add(Margin(KclUi.Button(KclL.T("清除已完成", "Clear finished"), () => { DownloadQueueService.ClearFinished(); KclHub.ShowToast(KclL.T("已清理完成项", "Finished items cleared")); }, false, 11, true), 6));
            dlTools.Children.Add(Margin(KclUi.Button(KclL.T("打开下载目录", "Open folder"), () => { try { Directory.CreateDirectory(DownloadQueueService.DownDir); KclUtil.OpenPath(DownloadQueueService.DownDir); } catch { } }, false, 11, true), 6));
            dlTools.Children.Add(Margin(KclUi.Button(KclL.T("并行 1", "Parallel 1"), () => { KclStore.Set("DownloadQueueParallel", 1); KclMotion.Toast(KclL.T("下载并行数已设为 1（新任务生效）", "Parallel downloads set to 1")); }, false, 11, true), 6));
            dlTools.Children.Add(Margin(KclUi.Button(KclL.T("并行 2", "Parallel 2"), () => { KclStore.Set("DownloadQueueParallel", 2); KclMotion.Toast(KclL.T("下载并行数已设为 2", "Parallel downloads set to 2")); }, false, 11, true), 6));
            dlTools.Children.Add(Margin(KclUi.Button(KclL.T("并行 3", "Parallel 3"), () => { KclStore.Set("DownloadQueueParallel", 3); KclMotion.Toast(KclL.T("下载并行数已设为 3", "Parallel downloads set to 3")); }, false, 11, true), 6));
            var mirrorHost = new StackPanel { Margin = new Thickness(0, 6, 0, 2) };
            dlTools.Children.Add(Margin(KclUi.Button(KclL.T("镜像测速并切换", "Speed-test mirrors"), () =>
            {
                mirrorHost.Children.Clear();
                mirrorHost.Children.Add(KclUi.Label(KclL.T("正在测试 BMCLAPI / Mojang / MCIM / Modrinth 延迟…", "Testing mirror latency…"), 11, false, true));
                Task.Run(() =>
                {
                    var results = MirrorTuner.TestAll();
                    RunOnUi(() =>
                    {
                        mirrorHost.Children.Clear();
                        string pref = MirrorTuner.Preferred;
                        foreach (var m in results)
                        {
                            var mi = m;
                            var line = new Grid { Margin = new Thickness(0, 4, 0, 4) };
                            line.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                            line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                            line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                            var l = new StackPanel();
                            l.Children.Add(KclUi.Label(mi.Name + (string.Equals(pref, mi.Id, StringComparison.OrdinalIgnoreCase) ? KclL.T("  · 当前优先", " · preferred") : ""), 12, true));
                            l.Children.Add(KclUi.Label(mi.Desc, 10.3, false, true));
                            line.Children.Add(l);
                            string msText = mi.Ok ? mi.Ms + " ms" : KclL.T("不可用", "Unavailable");
                            var msLbl = KclUi.Label(msText, 11.5, true);
                            msLbl.Foreground = new SolidColorBrush(mi.Ok ? (mi.Ms <= 250 ? KclUi.Good : KclUi.Warn) : KclUi.Bad);
                            msLbl.VerticalAlignment = VerticalAlignment.Center;
                            msLbl.Margin = new Thickness(0, 0, 10, 0);
                            Grid.SetColumn(msLbl, 1);
                            line.Children.Add(msLbl);
                            if (mi.ApplySource >= 0)
                            {
                                var use = KclUi.Button(KclL.T("设为优先源", "Use this"), () =>
                                {
                                    string msg;
                                    MirrorTuner.Apply(mi, out msg);
                                    KclHub.ShowToast(msg, msg.StartsWith("应用失败"));
                                    KclHub.Open("diagnostics", false, true);
                                }, false, 10.8, true);
                                Grid.SetColumn(use, 2);
                                line.Children.Add(use);
                            }
                            mirrorHost.Children.Add(line);
                        }
                        mirrorHost.Children.Add(KclUi.Label(KclL.T("应用优先源会同步修改 PCL 原生「下载源 / 版本列表源 / 社区资源来源」。", "Applying a mirror also updates PCL native download source settings."), 10.2, false, true));
                    });
                });
            }, false, 11, true), 6));
            dl.Children.Add(dlTools);
            dl.Children.Add(mirrorHost);
            var dlSummary = KclUi.Label("", 10.8, false, true);
            dlSummary.Margin = new Thickness(0, 6, 0, 2);
            dl.Children.Add(dlSummary);
            var dlHost = new StackPanel();
            dl.Children.Add(dlHost);

            DispatcherTimer dlTimer = null;
            Action refreshDl = () =>
            {
                try
                {
                    var snapshot = DownloadQueueService.Snapshot();
                    int active = snapshot.Count(i => i.Status == "Downloading");
                    int queued = snapshot.Count(i => i.Status == "Queued");
                    long speed = snapshot.Sum(i => i.SpeedBps);
                    dlSummary.Text = KclL.T("并行上限 ", "Parallel limit ") + DownloadQueueService.MaxParallel + KclL.T("  ·  下载中 ", " · downloading ") + active + KclL.T("  ·  排队 ", " · queued ") + queued + (speed > 0 ? "  ·  " + KclUtil.FmtBytes(speed) + "/s" : "");
                    dlHost.Children.Clear();
                    if (snapshot.Count == 0)
                    {
                        dlHost.Children.Add(KclUi.Label(KclL.T("队列为空。粘贴一个直链加入队列即可开始下载。", "Queue is empty. Paste a direct URL to start."), 11.2, false, true));
                        return;
                    }
                    foreach (var it in snapshot.ToList())
                    {
                        var item = it;
                        var row = new StackPanel { Margin = new Thickness(0, 5, 0, 5) };
                        var top = new Grid();
                        top.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                        top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                        var name = KclUi.Label(it.FileName ?? "", 12, true, false, false);
                        name.TextTrimming = TextTrimming.CharacterEllipsis;
                        top.Children.Add(name);
                        string st = it.Status == "Downloading" ? KclL.T("下载中", "Downloading") : it.Status == "Queued" ? KclL.T("排队中", "Queued") : it.Status == "Done" ? KclL.T("已完成", "Done") : it.Status == "Failed" ? KclL.T("失败", "Failed") : KclL.T("已取消", "Canceled");
                        Color sc = it.Status == "Done" ? KclUi.Good : it.Status == "Failed" ? KclUi.Bad : it.Status == "Canceled" ? KclUi.Warn : KclUi.Accent2;
                        var stl = KclUi.Label(st, 10.5, true); stl.Foreground = new SolidColorBrush(sc);
                        Grid.SetColumn(stl, 1); top.Children.Add(stl);
                        row.Children.Add(top);
                        double pct = it.Total > 0 ? Math.Min(100, it.Done * 100.0 / it.Total) : (it.Status == "Done" ? 100 : 0);
                        row.Children.Add(new ProgressBar { Height = 5, Minimum = 0, Maximum = 100, Value = pct, Margin = new Thickness(0, 4, 0, 4), Foreground = new SolidColorBrush(sc), Background = KclUi.B(0x30, 0xFF, 0xFF, 0xFF), BorderThickness = new Thickness(0) });
                        var bottom = new Grid();
                        bottom.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                        bottom.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                        string detail = KclUtil.FmtBytes(it.Done) + (it.Total > 0 ? " / " + KclUtil.FmtBytes(it.Total) : "") + "  ·  " + pct.ToString("0") + "%";
                        if (it.Status == "Downloading" && it.SpeedBps > 0) detail += "  ·  " + KclUtil.FmtBytes(it.SpeedBps) + "/s";
                        if (!string.IsNullOrEmpty(it.Error)) detail += "  ·  " + it.Error;
                        bottom.Children.Add(KclUi.Label(detail, 10.2, false, true, false));
                        var acts = new StackPanel { Orientation = Orientation.Horizontal };
                        if (it.Status == "Downloading" || it.Status == "Queued")
                            acts.Children.Add(KclUi.LinkButton(KclL.T("取消", "Cancel"), () => DownloadQueueService.Cancel(item), 10.4));
                        if (it.Status == "Failed" || it.Status == "Canceled")
                            acts.Children.Add(KclUi.LinkButton(KclL.T("重试", "Retry"), () => DownloadQueueService.Retry(item), 10.4));
                        if (it.Status == "Done")
                            acts.Children.Add(KclUi.LinkButton(KclL.T("打开", "Open"), () => { try { KclUtil.OpenPath(item.FilePath); } catch { } }, 10.4));
                        acts.Children.Add(KclUi.LinkButton(KclL.T("移除", "Remove"), () => DownloadQueueService.Remove(item), 10.4));
                        foreach (UIElement ch in acts.Children) if (ch is FrameworkElement fe) fe.Margin = new Thickness(8, 0, 0, 0);
                        Grid.SetColumn(acts, 1);
                        bottom.Children.Add(acts);
                        row.Children.Add(bottom);
                        dlHost.Children.Add(row);
                        dlHost.Children.Add(KclUi.Divider(3));
                    }
                }
                catch { }
            };
            dlTimer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(500) };
            dlTimer.Tick += (s, e) => refreshDl();
            dlHost.Loaded += (s, e) => { dlTimer.Start(); refreshDl(); };
            dlHost.Unloaded += (s, e) => { try { dlTimer.Stop(); } catch { } };
            refreshDl();
            sp.Children.Add(Card(dl));

            return KclUi.Scroll(sp, 10);
        }

        private static Border Margin(Border b, double left) { b.Margin = new Thickness(left, 0, 0, 0); return b; }

        private static void RunOnUi(Action a)
        {
            try
            {
                var app = System.Windows.Application.Current;
                if (app != null) app.Dispatcher.BeginInvoke(a);
                else a();
            }
            catch { }
        }

        // ================================================================== 时长与相册

        private static Grid StatCard(string title, string value, string sub, Color c)
        {
            var sp = new StackPanel();
            sp.Children.Add(KclUi.Label(title, 10.8, false, true));
            var v = KclUi.Label(value, 21, true);
            v.Margin = new Thickness(0, 3, 0, 2);
            v.Foreground = new SolidColorBrush(c);
            sp.Children.Add(v);
            sp.Children.Add(KclUi.Label(sub, 10.3, false, true));
            var card = KclUi.GlassCard(sp, 16, new Thickness(15, 11, 15, 12), 0x22, 0x10);
            card.Margin = new Thickness(0, 0, 9, 0);
            return card;
        }

        public static UIElement BuildStats()
        {
            var sp = KclUi.PageStack();
            sp.Children.Add(KclUi.Header(
                KclL.T("时长与相册", "Playtime & Gallery"),
                KclL.T("游戏时长统计、启动次数、7 日趋势与截图相册", "Playtime, launch count, 7-day trend and screenshot gallery")));

            int launches = PlayStats.TotalLaunches;
            double total = PlayStats.TotalSeconds;
            double avg = launches > 0 ? total / launches : 0;
            var tiles = new UniformGrid { Columns = 3, Margin = new Thickness(0, 0, -9, 0) };
            tiles.Children.Add(StatCard(KclL.T("累计游玩时长", "Total playtime"), PlayStats.FormatDuration(total), PlayStats.IsGameRunning ? KclL.T("游戏运行中 +", "Game running +") + PlayStats.FormatDuration(PlayStats.ActiveSeconds) : KclL.T("自动统计游戏窗口时长", "Tracked from game window"), KclUi.Accent2));
            tiles.Children.Add(StatCard(KclL.T("启动次数", "Launch count"), launches.ToString(), KclL.T("从 1.3.0 起自动记录", "Tracked since 1.3.0"), KclUi.Good));
            tiles.Children.Add(StatCard(KclL.T("平均每次", "Average session"), PlayStats.FormatDuration(avg), KclL.T("累计时长 ÷ 启动次数", "Total ÷ launches"), KclUi.Warn));
            sp.Children.Add(tiles);
            KclUi.AddGap(sp, 12);

            if (PlayStats.IsGameRunning)
            {
                var live = new Border { CornerRadius = new CornerRadius(14), Padding = new Thickness(13, 8, 13, 9), Background = KclUi.BC(0x24, KclUi.Good), BorderBrush = KclUi.BC(0x66, KclUi.Good), BorderThickness = new Thickness(1), Margin = new Thickness(0, 0, 0, 12) };
                live.Child = KclUi.Label(KclL.T("● 游戏运行中：", "● Game running: ") + (string.IsNullOrEmpty(PlayStats.ActiveInstance) ? "Minecraft" : PlayStats.ActiveInstance) + "  ·  " + KclL.T("已运行 ", "elapsed ") + PlayStats.FormatDuration(PlayStats.ActiveSeconds), 12, true);
                sp.Children.Add(live);
            }

            // 7 日趋势
            var trend = new StackPanel();
            trend.Children.Add(KclUi.Label(KclL.T("最近 7 天游玩时长", "Last 7 days"), 15, true));
            KclUi.AddGap(trend, 8);
            var days = PlayStats.Last7Days();
            double max = 60; foreach (var d in days) if (d.Value > max) max = d.Value;
            var chart = new UniformGrid { Columns = 7, Height = 150 };
            foreach (var d in days)
            {
                double sec = d.Value;
                double h = sec <= 0 ? 4 : 8 + 92 * (sec / max);
                var col = new StackPanel { VerticalAlignment = VerticalAlignment.Bottom, HorizontalAlignment = HorizontalAlignment.Center, ToolTip = d.Key.ToString("yyyy-MM-dd") + "  ·  " + PlayStats.FormatDuration(sec) };
                var val = KclUi.Label(sec <= 0 ? "—" : (sec < 3600 ? ((int)(sec / 60) + "分") : ((sec / 3600.0).ToString("0.0") + "h")), 9.6, false, true);
                val.HorizontalAlignment = HorizontalAlignment.Center;
                col.Children.Add(val);
                var bar = new Border
                {
                    Width = 28, Height = h, CornerRadius = new CornerRadius(7, 7, 3, 3),
                    Background = new LinearGradientBrush(Color.FromArgb(0xEA, 0x6C, 0xB8, 0xFF), Color.FromArgb(0xCC, 0x6A, 0xD8, 0xC0), new Point(0, 0), new Point(0, 1)),
                    Margin = new Thickness(0, 4, 0, 5), HorizontalAlignment = HorizontalAlignment.Center
                };
                if (sec <= 0) bar.Opacity = 0.35;
                col.Children.Add(bar);
                var dl = KclUi.Label(d.Key.ToString("MM/dd"), 9.6, false, true);
                dl.HorizontalAlignment = HorizontalAlignment.Center;
                col.Children.Add(dl);
                chart.Children.Add(col);
            }
            trend.Children.Add(chart);
            sp.Children.Add(Card(trend));
            KclUi.AddGap(sp, 12);

            // 每实例排行
            var rank = new StackPanel();
            rank.Children.Add(KclUi.Label(KclL.T("实例游玩排行", "Playtime by instance"), 15, true));
            KclUi.AddGap(rank, 6);
            var ranking = PlayStats.InstanceRanking();
            if (ranking.Count == 0)
                rank.Children.Add(KclUi.Label(KclL.T("还没有记录。启动一次游戏并运行一会儿后，这里会自动出现数据。", "No data yet. Launch a game and play for a while."), 11.5, false, true));
            else
            {
                foreach (var kv in ranking)
                {
                    var row = new Grid { Margin = new Thickness(0, 4, 0, 4) };
                    row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                    row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                    row.Children.Add(KclUi.Label(kv.Key, 12.2, true));
                    var right = KclUi.Label(PlayStats.FormatDuration(kv.Value) + "  ·  " + ((int)PlayStats.GetInstanceLaunches(kv.Key)) + KclL.T(" 次", " launches"), 11, false, true);
                    Grid.SetColumn(right, 1); row.Children.Add(right);
                    rank.Children.Add(row);
                }
            }
            sp.Children.Add(Card(rank));
            KclUi.AddGap(sp, 12);

            // 启动耗时统计
            var timing = new StackPanel();
            var timingHead = new Grid();
            timingHead.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            timingHead.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var timingTitles = new StackPanel();
            timingTitles.Children.Add(KclUi.Label(KclL.T("启动耗时统计", "Launch timing"), 15, true));
            timingTitles.Children.Add(KclUi.Label(KclL.T("记录从点击启动到 Java 游戏进程创建的时间，方便对比不同实例 / JVM 参数的启动速度。", "Measures time from clicking launch until the Java game process appears."), 10.8, false, true));
            timingHead.Children.Add(timingTitles);
            var timingRefresh = KclUi.Button(KclL.T("刷新", "Refresh"), () => KclHub.Open("stats", false, true), false, 11.3, true);
            Grid.SetColumn(timingRefresh, 1);
            timingHead.Children.Add(timingRefresh);
            timing.Children.Add(timingHead);
            KclUi.AddGap(timing, 6);
            var records = LaunchTimeline.List();
            if (records.Count == 0)
                timing.Children.Add(KclUi.Label(KclL.T("还没有启动记录。通过 KCL PRO 的快捷入口或工作台启动一次游戏后，这里会出现耗时。", "No launch records yet. Launch once via KCL PRO to see timings."), 11.5, false, true));
            else
            {
                foreach (var rec in records.Take(8))
                {
                    var row = new Grid { Margin = new Thickness(0, 4, 0, 4) };
                    row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                    row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                    var left = new StackPanel();
                    left.Children.Add(KclUi.Label((string.IsNullOrEmpty(rec.InstanceName) ? "Minecraft" : rec.InstanceName) + (string.IsNullOrEmpty(rec.Note) ? "" : "  ·  " + rec.Note), 12.2, true));
                    left.Children.Add(KclUi.Label(rec.Time ?? "", 10.3, false, true));
                    row.Children.Add(left);
                    var val = KclUi.Label(rec.Ok ? (rec.StartToJavaMs / 1000.0).ToString("0.0") + " 秒" : KclL.T("超时未检测到", "Timed out"), 12, true);
                    val.Foreground = new SolidColorBrush(rec.Ok ? (rec.StartToJavaMs <= 5000 ? KclUi.Good : KclUi.Warn) : KclUi.Bad);
                    Grid.SetColumn(val, 1);
                    row.Children.Add(val);
                    timing.Children.Add(row);
                }
            }
            sp.Children.Add(Card(timing));
            KclUi.AddGap(sp, 12);

            // 卡顿原因定位
            var perf = new StackPanel();
            var perfHead = new Grid();
            perfHead.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            perfHead.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var perfTitles = new StackPanel();
            perfTitles.Children.Add(KclUi.Label(KclL.T("卡顿原因定位", "Lag diagnosis"), 15, true));
            perfTitles.Children.Add(KclUi.Label(KclL.T("分析 logs/latest.log 中的 Tick 掉帧、内存不足、OpenGL 警告，给出对应优化建议。", "Scans latest.log for tick lag, OOM and OpenGL warnings with tailored advice."), 10.8, false, true));
            perfHead.Children.Add(perfTitles);
            var perfBtn = KclUi.Button(KclL.T("开始诊断", "Diagnose"), () => { }, true, 11.3, true);
            Grid.SetColumn(perfBtn, 1);
            perfHead.Children.Add(perfBtn);
            perf.Children.Add(perfHead);
            var perfHost = new StackPanel { Margin = new Thickness(0, 8, 0, 0) };
            perf.Children.Add(perfHost);
            Action<PerfReport> showPerf = (pr) =>
            {
                perfHost.Children.Clear();
                if (pr == null) return;
                Color pc = LevelColor(pr.Level == "bad" ? "bad" : pr.Level == "warn" ? "warn" : pr.Level == "good" ? "good" : "info");
                var box = new Border { CornerRadius = new CornerRadius(14), Padding = new Thickness(13, 10, 13, 11), Background = KclUi.BC(0x24, pc), BorderBrush = KclUi.BC(0x66, pc), BorderThickness = new Thickness(1) };
                var bs = new StackPanel();
                var hr = new StackPanel { Orientation = Orientation.Horizontal };
                hr.Children.Add(KclUi.Pill(pr.Level == "bad" ? KclL.T("严重", "Error") : pr.Level == "warn" ? KclL.T("警告", "Warning") : pr.Level == "good" ? KclL.T("良好", "OK") : KclL.T("提示", "Info"), pc, 9.6));
                var tt = KclUi.Label(pr.Title ?? "", 13.2, true);
                tt.Margin = new Thickness(9, 0, 0, 0); tt.VerticalAlignment = VerticalAlignment.Center;
                hr.Children.Add(tt);
                bs.Children.Add(hr);
                var sm = KclUi.Label(pr.Summary ?? "", 11.4, false, true);
                sm.Margin = new Thickness(0, 6, 0, 0);
                bs.Children.Add(sm);
                if (pr.Advices != null && pr.Advices.Count > 0)
                {
                    foreach (string a in pr.Advices)
                    {
                        var al = KclUi.Label("· " + a, 11, false, true);
                        al.Margin = new Thickness(0, 3, 0, 0);
                        bs.Children.Add(al);
                    }
                }
                box.Child = bs;
                perfHost.Children.Add(box);
            };
            // 点击后异步分析最新日志（KclUi.Button 已绑定空回调，这里追加实际行为）
            perfBtn.Cursor = System.Windows.Input.Cursors.Hand;
            perfBtn.MouseLeftButtonUp += (s, e) =>
            {
                e.Handled = true;
                perfHost.Children.Clear();
                perfHost.Children.Add(KclUi.Label(KclL.T("正在分析最新日志…", "Analyzing latest log…"), 11.3, false, true));
                var sel = KclUtil.Selected;
                Task.Run(() =>
                {
                    var rep = PerfDoctor.Diagnose(sel);
                    RunOnUi(() => showPerf(rep));
                });
            };
            var initRep = PerfDoctor.Diagnose(KclUtil.Selected);
            showPerf(initRep);
            sp.Children.Add(Card(perf));
            KclUi.AddGap(sp, 12);

            // 截图相册
            bool onlyCurrent = KclStore.GetBool("ShotOnlyCurrent", false);
            var gal = new StackPanel();
            var gh = new Grid();
            gh.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            gh.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var gTitles = new StackPanel();
            gTitles.Children.Add(KclUi.Label(KclL.T("截图相册", "Screenshot gallery"), 15, true));
            gTitles.Children.Add(KclUi.Label(KclL.T("自动扫描 .minecraft 与所有实例的 screenshots 目录，按月份分组浏览；点击图片直接用系统查看器打开。", "Scans screenshots across .minecraft and all instances, grouped by month; click to open."), 10.8, false, true));
            gh.Children.Add(gTitles);
            var gBtns = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
            gBtns.Children.Add(KclUi.Button(onlyCurrent ? KclL.T("查看全部版本", "All instances") : KclL.T("仅当前版本", "Current only"), () =>
            {
                KclStore.Set("ShotOnlyCurrent", !onlyCurrent);
                KclHub.Open("stats", false, true);
            }, false, 11.3, true));
            gBtns.Children.Add(Margin(KclUi.Button(KclL.T("刷新", "Refresh"), () => KclHub.Open("stats", false, true), false, 11.3, true), 6));
            Grid.SetColumn(gBtns, 1);
            gh.Children.Add(gBtns);
            gal.Children.Add(gh);
            KclUi.AddGap(gal, 8);

            var shots = ScreenshotGallery.Scan(onlyCurrent);
            var gTools = new WrapPanel();
            gTools.Children.Add(KclUi.Button(KclL.T("归档副本到 KCLPro", "Archive copies"), () =>
            {
                int n = ScreenshotGallery.ArchiveCopies(shots);
                KclHub.ShowToast(n > 0 ? KclL.T("已归档 ", "Archived ") + n + KclL.T(" 张截图副本到 PCL\\KCLPro\\screenshots_archive（按月份分文件夹）", " screenshots by month") : KclL.T("没有新的截图需要归档", "Nothing new to archive"));
            }, true, 11.3, true));
            gTools.Children.Add(Margin(KclUi.Button(KclL.T("打开截图目录", "Open folder"), () =>
            {
                try
                {
                    var dirs = ScreenshotGallery.AllDirs();
                    if (dirs.Count > 0) KclUtil.OpenPath(dirs[0]);
                    else KclHub.ShowToast(KclL.T("还没有 screenshots 目录", "No screenshots folder yet"), true);
                }
                catch { }
            }, false, 11.3, true), 6));
            var cnt = KclUi.Label(onlyCurrent ? KclL.T("当前版本：", "Current instance: ") + shots.Count + KclL.T(" 张", " shots") : KclL.T("共找到 ", "Found ") + shots.Count + KclL.T(" 张截图", " screenshots"), 11, false, true);
            cnt.VerticalAlignment = VerticalAlignment.Center; cnt.Margin = new Thickness(8, 0, 0, 0);
            gTools.Children.Add(cnt);
            gal.Children.Add(gTools);
            KclUi.AddGap(gal, 6);

            if (shots.Count == 0)
            {
                gal.Children.Add(KclUi.Label(KclL.T("还没有截图。在游戏里按 F2 截图后，这里就会自动出现。", "No screenshots yet. Press F2 in-game and they will show up here."), 11.5, false, true));
            }
            else
            {
                string lastGroup = "";
                WrapPanel wrap = null;
                foreach (var shot in shots.Take(48))
                {
                    string group = shot.Time.ToString("yyyy 年 MM 月");
                    if (group != lastGroup)
                    {
                        lastGroup = group;
                        var gl = KclUi.Label(group + "  ·  " + shots.Count(s => s.Time.ToString("yyyy 年 MM 月") == group) + KclL.T(" 张", " shots"), 11.6, true, true);
                        gl.Margin = new Thickness(0, 8, 0, 6);
                        gal.Children.Add(gl);
                        wrap = new WrapPanel();
                        gal.Children.Add(wrap);
                    }
                    BitmapImage bmp = null;
                    try
                    {
                        bmp = new BitmapImage();
                        bmp.BeginInit();
                        bmp.CacheOption = BitmapCacheOption.OnLoad;
                        bmp.DecodePixelWidth = 330;
                        bmp.UriSource = new Uri(shot.Path);
                        bmp.EndInit();
                        bmp.Freeze();
                    }
                    catch { }
                    var item = new StackPanel { Width = 166, Margin = new Thickness(0, 0, 10, 10) };
                    var img = new Border
                    {
                        Height = 94, CornerRadius = new CornerRadius(11), Cursor = Cursors.Hand,
                        Background = bmp != null
                            ? (Brush)new ImageBrush(bmp) { Stretch = Stretch.UniformToFill }
                            : KclUi.B(0x40, 0x05, 0x0E, 0x1E),
                        BorderBrush = KclUi.B(0x50, 0xFF, 0xFF, 0xFF), BorderThickness = new Thickness(1),
                        ToolTip = shot.Path + "\n点击用系统查看器打开"
                    };
                    img.MouseLeftButtonUp += (s, e) => { e.Handled = true; try { Process.Start(new ProcessStartInfo(shot.Path) { UseShellExecute = true }); } catch { } };
                    item.Children.Add(img);
                    var nm = KclUi.Label(shot.Name, 10.2, true, false, false);
                    nm.Margin = new Thickness(1, 5, 0, 0); nm.TextTrimming = TextTrimming.CharacterEllipsis;
                    item.Children.Add(nm);
                    var meta = KclUi.Label(shot.Time.ToString("MM-dd HH:mm") + (string.IsNullOrEmpty(shot.Instance) ? "" : " · " + shot.Instance), 9.4, false, true, false);
                    meta.Margin = new Thickness(1, 1, 0, 0); meta.TextTrimming = TextTrimming.CharacterEllipsis;
                    item.Children.Add(meta);
                    var loc = KclUi.LinkButton(KclL.T("定位文件", "Locate"), () => { try { KclUtil.OpenPath(shot.Path); } catch { } }, 9.8);
                    loc.Margin = new Thickness(1, 3, 0, 0); loc.HorizontalAlignment = HorizontalAlignment.Left;
                    item.Children.Add(loc);
                    wrap.Children.Add(item);
                }
                if (shots.Count > 48)
                    gal.Children.Add(KclUi.Label(KclL.T("仅显示最近 48 张；完整截图可在「打开截图目录」中查看。", "Showing latest 48; open the folder to see all."), 10.4, false, true));
            }
            sp.Children.Add(Card(gal));
            return KclUi.Scroll(sp, 10);
        }

        // ================================================================== 迁移与隔离

        public static UIElement BuildMigration()
        {
            var sp = KclUi.PageStack();
            sp.Children.Add(KclUi.Header(
                KclL.T("迁移与隔离", "Migration & Isolation"),
                KclL.T("一键迁移包 · 每实例独立 Java / 内存 / JVM 参数 · 版本隔离", "One-click migration · per-instance Java / RAM / JVM args · isolation")));

            // 一键迁移包
            var pack = new StackPanel();
            pack.Children.Add(KclUi.Label(KclL.T("一键迁移到另一台电脑", "Migrate to another PC"), 15, true));
            var pd = KclUi.Label(KclL.T("迁移包默认包含：KCL 扩展配置、主题与关于资料、PCL\\Pictures 壁纸、每个实例的独立启动参数（Java 模式/版本范围、内存档位、JVM 参数、版本隔离、自动进服与窗口标题）。可按需勾选一并打包存档与 Mod，游戏本体不包含。", "Includes KCL config, theme/about data, wallpapers and per-instance launch settings. Optionally include worlds and mods; game files are never included."), 11, false, true);
            pd.Margin = new Thickness(0, 4, 0, 7); pack.Children.Add(pd);
            pack.Children.Add(KclUi.SettingRow(KclL.T("包含存档文件", "Include worlds"), KclL.T("把各实例 saves 下的世界一并压缩进迁移包（体积较大，会上传全部世界文件）。", "Zip worlds from every instance saves folder (can be large)."), KclUi.Toggle(KclStore.GetBool("MigrateIncludeSaves", false), v => KclStore.Set("MigrateIncludeSaves", v))));
            pack.Children.Add(KclUi.SettingRow(KclL.T("包含 Mod 文件", "Include mods"), KclL.T("把各实例 mods 下的 .jar 一并打包（单个超过 120MB 的跳过）。", "Zip .jar files from every instance mods folder (files >120MB skipped)."), KclUi.Toggle(KclStore.GetBool("MigrateIncludeMods", false), v => KclStore.Set("MigrateIncludeMods", v))));
            KclUi.AddGap(pack, 4);
            var prow = new WrapPanel();
            prow.Children.Add(KclUi.Button(KclL.T("导出迁移包", "Export migration pack"), () => { try { MigrationPack.ExportInteractive(); } catch (Exception ex) { KclHub.ShowToast(ex.Message, true); } }, true, 12));
            prow.Children.Add(Margin(KclUi.Button(KclL.T("导入迁移包", "Import migration pack"), () => { try { MigrationPack.ImportInteractive(); } catch (Exception ex) { KclHub.ShowToast(ex.Message, true); } }, false, 12), 8));
            prow.Children.Add(Margin(KclUi.Button(KclL.T("打开配置目录", "Open config folder"), () => { try { KclUtil.OpenPath(KclStore.DataDir); } catch { } }, false, 12), 8));
            pack.Children.Add(prow);
            var note = KclUi.Label(KclL.T("导入前会自动把现有 config.json 与 KCLPro.json 备份到 PCL\\KCLPro\\backup_before_import_时间\\，可随时恢复。", "Before importing, current config.json and KCLPro.json are backed up to PCL\\KCLPro\\backup_before_import_<time>\\. "), 10.3, false, true);
            note.Margin = new Thickness(0, 8, 0, 0); pack.Children.Add(note);
            sp.Children.Add(Card(pack));
            KclUi.AddGap(sp, 12);

            var inst = InstanceSelector(sp, "migration");
            if (inst == null) return KclUi.Scroll(sp, 10);

            bool indie = false; int ramType = 2, ramCustom = 15, ramOpt = 0, javaMode = 0; string javaRange = "", jvmArgs = "";
            try
            {
                indie = Settings.Get<bool>("VersionArgumentIndieV2", inst);
                ramType = Settings.Get<int>("VersionRamType", inst);
                ramCustom = Settings.Get<int>("VersionRamCustom", inst);
                ramOpt = Settings.Get<int>("VersionRamOptimize", inst);
                javaMode = Settings.Get<int>("VersionArgumentJavaV2", inst);
                javaRange = Settings.Get<string>("VersionArgumentJavaRange", inst) ?? "";
                jvmArgs = Settings.Get<string>("VersionAdvanceJvm", inst) ?? "";
            }
            catch { }

            // 实例独立配置
            var inf = new StackPanel();
            inf.Children.Add(KclUi.Label(KclL.T("当前实例独立配置：", "Per-instance config: ") + (inst.Name ?? "?"), 15, true));
            inf.Children.Add(KclUi.Label(KclL.T("这里的设置只影响当前选中的实例，不改全局默认值。", "These settings only affect the selected instance, not global defaults."), 10.8, false, true));
            KclUi.AddGap(inf, 8);

            // 内存 & 隔离摘要
            double gb = 0; try { gb = KclUtil.GetRamGB(inst); } catch { }
            string ramLabel = ramType == 1 ? KclL.T("跟随全局", "Follow global") : ramType == 2 ? KclL.T("自动分配", "Auto") : KclL.T("自定义", "Custom");
            var sumRow = new Grid();
            sumRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            sumRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var sl = new StackPanel();
            sl.Children.Add(KclUi.Label(KclL.T("内存分配：", "Memory: ") + ramLabel + "  ·  " + KclL.T("预计 ", "about ") + gb.ToString("0.0") + " GB" + (ramOpt != 0 ? "  ·  " + KclL.T("启动前内存优化已开", "pre-launch optimization on") : ""), 12.2, true));
            sl.Children.Add(KclUi.Label(KclL.T("可逐实例设置 跟随全局 / 自动 / 自定义档位；详细内存条与步进器在「启动与内存」页。", "Choose follow global / auto / custom per instance; detailed controls live in Launch & RAM."), 10.4, false, true));
            sumRow.Children.Add(sl);
            var goRam = KclUi.Button(KclL.T("打开内存设置", "Open RAM settings"), () => KclHub.Open("launch"), false, 11.2, true);
            goRam.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(goRam, 1); sumRow.Children.Add(goRam);
            inf.Children.Add(sumRow);
            inf.Children.Add(KclUi.Divider(4));

            inf.Children.Add(KclUi.SettingRow(KclL.T("版本隔离", "Version isolation"), KclL.T("开启后该实例使用独立的 mods、存档与配置目录（下次启动生效）。", "Use separate mods, saves and config folders for this instance."),
                KclUi.Toggle(indie, v => { try { Settings.Set("VersionArgumentIndieV2", v, inst); indie = v; KclMotion.Toast(v ? KclL.T("已开启版本隔离（下次启动生效）", "Isolation on (next launch)") : KclL.T("已关闭版本隔离（下次启动生效）", "Isolation off (next launch)")); } catch { } })));
            inf.Children.Add(KclUi.Divider());

            // Java 模式
            var javaBlock = new StackPanel();
            javaBlock.Children.Add(KclUi.Label(KclL.T("独立 Java 选择", "Independent Java"), 12.8, true));
            javaBlock.Children.Add(KclUi.Label(KclL.T("0 跟随全局  ·  1 按版本范围自动匹配（如 [17,) 或 [21,21]）  ·  2 仅使用实例目录内附带的 Java  ·  3 自定义（由 PCL 原页面管理）", "0 follow global · 1 match version range (e.g. [17,) or [21,21]) · 2 instance-folder Java only · 3 custom (managed in PCL)"), 10.4, false, true));
            KclUi.AddGap(javaBlock, 6);
            var jRow = new WrapPanel();
            string[] jn = { KclL.T("0 跟随全局", "0 Follow global"), KclL.T("1 自动范围", "1 Auto range"), KclL.T("2 仅实例目录", "2 Instance folder") };
            for (int i = 0; i < 3; i++)
            {
                int mode = i;
                var b = KclUi.Button(jn[i], () =>
                {
                    try { Settings.Set("VersionArgumentJavaV2", mode, inst); } catch { }
                    KclMotion.Toast(KclL.T("Java 模式已设为 ", "Java mode: ") + mode + KclL.T("（下次启动生效）", " (applies next launch)"));
                    KclHub.Open("migration", false, true);
                }, false, 11.4, true);
                if (javaMode == mode) b.Background = new SolidColorBrush(Color.FromArgb(0xCC, 0x2D, 0x7A, 0xEE));
                b.Margin = new Thickness(0, 0, 7, 6);
                jRow.Children.Add(b);
            }
            if (javaMode == 3)
            {
                var m3 = KclUi.Label(KclL.T("当前为 PCL 自定义指定 Java（模式 3）；如需在此切换，点上面任一模式即可覆盖。", "Currently PCL custom Java (mode 3); click a mode above to override."), 10.6, true);
                m3.Margin = new Thickness(0, 0, 0, 6);
                jRow.Children.Add(m3);
            }
            javaBlock.Children.Add(jRow);
            var rangeBox = KclUi.InputBox(javaRange, "[17,) 或 [21,21]", false, 260);
            var rangeTb = FindBox(rangeBox);
            if (rangeTb != null)
            {
                rangeTb.LostKeyboardFocus += (s, e) => { try { Settings.Set("VersionArgumentJavaRange", (rangeTb.Text ?? "").Trim(), inst); } catch { } };
                rangeTb.KeyDown += (s, e) => { if (e.Key == Key.Enter) { try { Settings.Set("VersionArgumentJavaRange", (rangeTb.Text ?? "").Trim(), inst); KclMotion.Toast(KclL.T("Java 版本范围已保存", "Java range saved")); } catch { } } };
            }
            var rangeRow = KclUi.SettingRow(KclL.T("Java 版本范围（模式 1 使用）", "Java version range (mode 1)"), KclL.T("语法示例：[17,) 表示 17 及以上；[21,21] 表示仅 21；留空会报错，请填写有效范围。", "Examples: [17,) for 17+, [21,21] for 21 only."), rangeBox);
            rangeRow.Opacity = javaMode == 1 ? 1.0 : 0.55;
            rangeRow.IsHitTestVisible = javaMode == 1;
            javaBlock.Children.Add(rangeRow);
            inf.Children.Add(javaBlock);
            inf.Children.Add(KclUi.Divider());

            // JVM 参数
            var jvmBox = KclUi.InputBox(jvmArgs, "-XX:+UseG1GC -XX:MaxGCPauseMillis=50", false, double.NaN, 34);
            var jvmTb = FindBox(jvmBox);
            if (jvmTb != null)
            {
                jvmTb.LostKeyboardFocus += (s, e) => { try { Settings.Set("VersionAdvanceJvm", (jvmTb.Text ?? "").Trim(), inst); } catch { } };
                jvmTb.KeyDown += (s, e) => { if (e.Key == Key.Enter) { try { Settings.Set("VersionAdvanceJvm", (jvmTb.Text ?? "").Trim(), inst); KclMotion.Toast(KclL.T("JVM 参数已保存", "JVM args saved")); } catch { } } };
            }
            inf.Children.Add(KclUi.SettingRow(KclL.T("独立 JVM 参数", "Per-instance JVM args"), KclL.T("覆盖 PCL 的版本级高级 JVM 参数，留空表示使用 PCL 默认；写错参数可能导致无法启动。", "Overrides per-instance advanced JVM args; empty uses PCL defaults."), jvmBox));
            if (jvmTb != null)
            {
                var presetRow = new WrapPanel { Margin = new Thickness(0, 6, 0, 0) };
                var presetTitle = KclUi.Label(KclL.T("JVM 预设：", "Presets: "), 10.8, false, true);
                presetTitle.VerticalAlignment = VerticalAlignment.Center;
                presetTitle.Margin = new Thickness(0, 0, 4, 4);
                presetRow.Children.Add(presetTitle);
                string[][] presets = new string[][]
                {
                    new string[] { KclL.T("G1 均衡（推荐）", "G1 balanced (recommended)"), "-XX:+UseG1GC -XX:MaxGCPauseMillis=50" },
                    new string[] { KclL.T("G1 低延迟", "G1 low pause"), "-XX:+UseG1GC -XX:MaxGCPauseMillis=30 -XX:G1HeapRegionSize=8M -XX:G1NewSizePercent=30 -XX:G1MaxNewSizePercent=40 -XX:G1ReservePercent=20 -XX:G1HeapWastePercent=5" },
                    new string[] { KclL.T("ZGC（Java 21+）", "ZGC (Java 21+)"), "-XX:+UseZGC -XX:+ZGenerational" },
                    new string[] { KclL.T("清空（默认）", "Clear (default)"), "" }
                };
                foreach (var pr in presets)
                {
                    string pName = pr[0], pArgs = pr[1];
                    var pb = KclUi.Button(pName, () =>
                    {
                        try
                        {
                            jvmTb.Text = pArgs;
                            Settings.Set("VersionAdvanceJvm", pArgs, inst);
                            KclMotion.Toast(KclL.T("已应用 JVM 预设：", "JVM preset applied: ") + pName);
                        }
                        catch { }
                    }, false, 10.6, true);
                    pb.Margin = new Thickness(0, 0, 6, 4);
                    pb.ToolTip = string.IsNullOrEmpty(pArgs) ? KclL.T("清空该实例的独立 JVM 参数", "Clear per-instance JVM args") : pArgs;
                    presetRow.Children.Add(pb);
                }
                inf.Children.Add(presetRow);
            }

            var saveRow = new WrapPanel { Margin = new Thickness(0, 6, 0, 0) };
            saveRow.Children.Add(KclUi.Button(KclL.T("保存实例配置", "Save instance config"), () =>
            {
                try
                {
                    if (rangeTb != null) Settings.Set("VersionArgumentJavaRange", (rangeTb.Text ?? "").Trim(), inst);
                    if (jvmTb != null) Settings.Set("VersionAdvanceJvm", (jvmTb.Text ?? "").Trim(), inst);
                    Settings.Set("VersionArgumentIndieV2", indie, inst);
                    KclMotion.Toast(KclL.T("已保存「", "Saved for ") + (inst.Name ?? "?") + KclL.T("」的独立配置（下次启动生效）", " (applies next launch)"));
                }
                catch (Exception ex) { KclMotion.Toast(KclL.T("保存失败：", "Save failed: ") + KclUtil.CleanError(ex), true); }
            }, true, 12));
            saveRow.Children.Add(Margin(KclUi.Button(KclL.T("打开版本目录", "Open instance folder"), () => { try { KclUtil.OpenPath(inst.PathVersion); } catch { } }, false, 11.5, true), 8));
            saveRow.Children.Add(Margin(KclUi.Button(KclL.T("导出当前实例配置", "Export instance JSON"), () =>
            {
                try
                {
                    string dir = Path.Combine(KclStore.DataDir, "instance_profiles");
                    Directory.CreateDirectory(dir);
                    var d = new Dictionary<string, object>
                    {
                        { "name", inst.Name ?? "" },
                        { "VersionRamType", ramType }, { "VersionRamCustom", ramCustom }, { "VersionRamOptimize", ramOpt },
                        { "VersionArgumentIndieV2", indie }, { "VersionArgumentJavaV2", javaMode },
                        { "VersionArgumentJavaRange", rangeTb != null ? rangeTb.Text : javaRange },
                        { "VersionAdvanceJvm", jvmTb != null ? jvmTb.Text : jvmArgs }
                    };
                    string p = Path.Combine(dir, "profile_" + (inst.Name ?? "instance") + "_" + DateTime.Now.ToString("yyyyMMdd_HHmm") + ".json");
                    KclStore.WriteJson(p, d);
                    KclUtil.OpenPath(p);
                    KclMotion.Toast(KclL.T("已导出实例配置文件", "Instance profile exported"));
                }
                catch (Exception ex) { KclMotion.Toast(ex.Message, true); }
            }, false, 11.5, true), 8));
            inf.Children.Add(saveRow);
            sp.Children.Add(Card(inf));
            return KclUi.Scroll(sp, 10);
        }
    }
}