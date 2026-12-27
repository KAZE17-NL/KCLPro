using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;
using PCL;

namespace KclGlass
{
    /// <summary>Java 管理中心与多发行版下载（20）。</summary>
    internal static class JavaPro
    {
        public sealed class JavaInfo
        {
            public string Path { get; set; }
            public string VersionString { get; set; }
            public bool IsJre { get; set; }
            public bool Is64Bit { get; set; }
            public bool IsUserImport { get; set; }
        }

        private sealed class Vendor
        {
            public string Id, Name, Note, Home;
            public bool Jdk, Jre, X64, X86;
            public int MinMajor;
        }

        private static readonly Vendor[] Vendors =
        {
            new Vendor { Id = "temurin", Name = "Eclipse Temurin", Note = "Adoptium 社区主流构建，兼容性最好", Home = "https://adoptium.net/", Jdk = true, Jre = true, X64 = true, X86 = true, MinMajor = 8 },
            new Vendor { Id = "zulu", Name = "Azul Zulu", Note = "Azul 官方免费构建，支持 8/11/17/21", Home = "https://www.azul.com/downloads/", Jdk = true, Jre = true, X64 = true, X86 = true, MinMajor = 8 },
            new Vendor { Id = "corretto", Name = "Amazon Corretto", Note = "AWS 维护的免费 OpenJDK（仅 JDK）", Home = "https://aws.amazon.com/corretto/", Jdk = true, Jre = false, X64 = true, X86 = true, MinMajor = 8 },
            new Vendor { Id = "microsoft", Name = "Microsoft Build of OpenJDK", Note = "微软 OpenJDK（仅 64 位 JDK）", Home = "https://www.microsoft.com/openjdk", Jdk = true, Jre = false, X64 = true, X86 = false, MinMajor = 11 },
            new Vendor { Id = "liberica", Name = "BellSoft Liberica", Note = "完整 JRE/JDK 构建，官网下载", Home = "https://bell-sw.com/pages/downloads/", Jdk = true, Jre = true, X64 = true, X86 = true, MinMajor = 8 },
            new Vendor { Id = "dragonwell", Name = "Alibaba Dragonwell", Note = "阿里云长期支持构建，官网下载", Home = "https://dragonwell.oss-cn-shanghai.aliyuncs.com/", Jdk = true, Jre = false, X64 = true, X86 = false, MinMajor = 8 },
            new Vendor { Id = "kona", Name = "Tencent Kona", Note = "腾讯免费 OpenJDK，官网下载", Home = "https://cloud.tencent.com/product/tke", Jdk = true, Jre = true, X64 = true, X86 = true, MinMajor = 8 },
            new Vendor { Id = "jbr", Name = "JetBrains Runtime", Note = "IDEA 使用的 JBR，适合特定模组环境", Home = "https://github.com/JetBrains/JetBrainsRuntime/releases", Jdk = true, Jre = false, X64 = true, X86 = false, MinMajor = 17 },
            new Vendor { Id = "semeru", Name = "IBM Semeru / OpenJ9", Note = "OpenJ9 虚拟机，内存占用较低", Home = "https://developer.ibm.com/languages/java/semeru-runtimes/downloads/", Jdk = true, Jre = true, X64 = true, X86 = false, MinMajor = 8 },
            new Vendor { Id = "sapmachine", Name = "SAP SapMachine", Note = "SAP 维护的 OpenJDK", Home = "https://sap.github.io/SapMachine/", Jdk = true, Jre = true, X64 = true, X86 = false, MinMajor = 8 }
        };

        private static List<JavaInfo> LoadJavaAll()
        {
            var list = new List<JavaInfo>();
            string json = null;
            try { json = Settings.Get<string>("LaunchArgumentJavaAll"); } catch { }
            if (string.IsNullOrWhiteSpace(json))
            {
                try { using (var key = Registry.CurrentUser.OpenSubKey(@"Software\PCL")) { var v = key != null ? key.GetValue("LaunchArgumentJavaAll") : null; if (v != null) json = Convert.ToString(v); } } catch { }
            }
            if (!string.IsNullOrWhiteSpace(json))
            {
                try
                {
                    var tmp = KclStore.Serializer.Deserialize<object[]>(json);
                    if (tmp != null)
                    {
                        foreach (var o in tmp)
                        {
                            var d = o as Dictionary<string, object>;
                            if (d == null) continue;
                            var ji = new JavaInfo
                            {
                                Path = d.ContainsKey("Path") ? Convert.ToString(d["Path"]) : "",
                                VersionString = d.ContainsKey("VersionString") ? Convert.ToString(d["VersionString"]) : "",
                                IsJre = d.ContainsKey("IsJre") && Convert.ToBoolean(d["IsJre"]),
                                Is64Bit = !d.ContainsKey("Is64Bit") || Convert.ToBoolean(d["Is64Bit"]),
                                IsUserImport = d.ContainsKey("IsUserImport") && Convert.ToBoolean(d["IsUserImport"])
                            };
                            if (!string.IsNullOrEmpty(ji.Path)) list.Add(ji);
                        }
                    }
                }
                catch { }
            }
            return list;
        }

        private static void SaveJavaAll(List<JavaInfo> list)
        {
            try
            {
                var arr = new object[list.Count];
                for (int i = 0; i < list.Count; i++)
                {
                    var j = list[i];
                    arr[i] = new Dictionary<string, object>
                    {
                        ["Path"] = j.Path ?? "",
                        ["VersionString"] = j.VersionString ?? "",
                        ["IsJre"] = j.IsJre,
                        ["Is64Bit"] = j.Is64Bit,
                        ["IsUserImport"] = j.IsUserImport
                    };
                }
                var json = KclStore.Serializer.Serialize(arr);
                try { Settings.Set("LaunchArgumentJavaAll", json); } catch { }
                try
                {
                    using (var key = Registry.CurrentUser.CreateSubKey(@"Software\PCL"))
                    {
                        if (key != null) key.SetValue("LaunchArgumentJavaAll", json, RegistryValueKind.String);
                    }
                }
                catch { }
            }
            catch (Exception ex) { KclMotion.Toast(KclL.T("保存 Java 列表失败：", "Failed to save Java list: ") + KclUtil.CleanError(ex), true); }
        }

        private static string RepairBinPath(string p)
        {
            if (string.IsNullOrEmpty(p)) return p;
            p = p.Trim();
            try
            {
                if (p.EndsWith("java.exe", StringComparison.OrdinalIgnoreCase)) p = System.IO.Path.GetDirectoryName(p);
                if (!p.EndsWith("\\")) p += "\\";
            }
            catch { }
            return p;
        }

        private static string JavaVersionLabel(JavaInfo j, int index)
        {
            string v = j.VersionString ?? "";
            if (string.IsNullOrWhiteSpace(v)) v = "?";
            string arch = j.Is64Bit ? "64 位" : "32 位";
            string kind = j.IsJre ? "JRE" : "JDK";
            return (index == 0 ? "★ " : "") + v + "  ·  " + kind + " · " + arch + (j.IsUserImport ? KclL.T(" · 用户导入", " · imported") : "");
        }

        private static int RecommendJava(string versionInfo)
        {
            try
            {
                var s = (versionInfo ?? "").Trim();
                // 提取形如 1.20.5 / 1.21 / 1.16.5 的版本
                System.Text.RegularExpressions.Match m = System.Text.RegularExpressions.Regex.Match(s, @"(\d+)\.(\d+)(?:\.(\d+))?");
                if (!m.Success) return 17;
                int major = int.Parse(m.Groups[1].Value);
                int minor = int.Parse(m.Groups[2].Value);
                int patch = m.Groups[3].Success ? int.Parse(m.Groups[3].Value) : 0;
                if (major == 1)
                {
                    if (minor >= 20 && patch >= 5) return 21;
                    if (minor >= 18) return 17;
                    if (minor >= 17) return 17;
                    return 8;
                }
                if (major >= 21) return 21;
                if (major >= 18) return 17;
                return 8;
            }
            catch { return 17; }
        }

        public static UIElement Build()
        {
            var sp = KclUi.PageStack();
            sp.Children.Add(KclUi.Header(
                KclL.T("Java 管理中心", "Java Manager"),
                KclL.T("本机 Java 列表、优先级排序、导入/卸载，以及按 MC 版本推荐的多发行版下载安装", "Installed runtimes, priority ordering, import/remove and multi-vendor downloads")));

            var javas = LoadJavaAll();
            var inst = KclUtil.Selected;
            string instVer = inst != null ? ((inst.Info ?? "") + " " + (inst.Name ?? "")) : "";
            int rec = RecommendJava(instVer);
            string jreDir = Path.Combine(KclStore.DataDir, "java");

            // 推荐提示
            var recBody = new StackPanel();
            var rh = new Grid();
            rh.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            rh.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var rl = new StackPanel();
            rl.Children.Add(KclUi.Label(KclL.T("当前版本推荐 Java", "Recommended for current instance"), 11, false, true));
            rl.Children.Add(KclUi.Label(inst != null ? inst.Name + "  →  Java " + rec : KclL.T("未选中版本，默认推荐 Java 17", "No instance selected; default Java 17"), 17, true));
            rl.Children.Add(KclUi.Label(inst != null ? KclL.T("提示：1.16.5 及更早常用 Java 8；1.17–1.20.4 常用 Java 17；1.20.5+ 需要 Java 21。", "Tip: ≤1.16.5 usually Java 8; 1.17–1.20.4 Java 17; 1.20.5+ requires Java 21.") : "", 10.6, false, true));
            rh.Children.Add(rl);
            var scanBtn = KclUi.Button(KclL.T("扫描本机 Java", "Scan local Java"), () =>
            {
                int added = ScanLocalJava(javas);
                SaveJavaAll(javas);
                KclMotion.Toast(added > 0 ? KclL.T("已发现并添加 ", "Found and added ") + added + KclL.T(" 个 Java", " Java runtime(s)") : KclL.T("没有发现新的 Java", "No new Java found"));
                KclHub.Open("java", false, true);
            }, true, 12);
            scanBtn.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(scanBtn, 1);
            rh.Children.Add(scanBtn);
            recBody.Children.Add(rh);
            sp.Children.Add(KclUi.GlassCard(recBody, 20, new Thickness(18, 14, 18, 14)));
            KclUi.AddGap(sp, 12);

            // 本机 Java 列表
            var listBody = new StackPanel();
            var lh = new Grid();
            lh.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            lh.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            lh.Children.Add(KclUi.Label(KclL.T("本机 Java", "Installed Java") + "  (" + javas.Count + ")", 15, true));
            var impWrap = new StackPanel { Orientation = Orientation.Horizontal };
            var imp = KclUi.Button(KclL.T("导入 Java", "Import Java"), () =>
            {
                var dlg = new Microsoft.Win32.OpenFileDialog { Filter = "java.exe|java.exe|所有文件|*.*", Title = KclL.T("选择 java.exe", "Select java.exe") };
                if (dlg.ShowDialog() != true) return;
                var ji = InspectJavaFile(dlg.FileName);
                if (ji == null) { KclMotion.Toast(KclL.T("不是有效的 Java 可执行文件", "Not a valid Java executable"), true); return; }
                ji.IsUserImport = true;
                if (javas.Any(x => string.Equals(x.Path, ji.Path, StringComparison.OrdinalIgnoreCase))) { KclMotion.Toast(KclL.T("列表中已存在该 Java", "Already in list"), true); return; }
                javas.Add(ji); SaveJavaAll(javas);
                KclMotion.Toast(KclL.T("已导入 Java ", "Imported Java ") + ji.VersionString);
                KclHub.Open("java", false, true);
            }, false, 11.5, true);
            impWrap.Children.Add(imp);
            var openDir = KclUi.Button(KclL.T("打开 KCL Java 目录", "Open KCL Java folder"), () =>
            {
                try { Directory.CreateDirectory(jreDir); KclUtil.OpenPath(jreDir); } catch { }
            }, false, 11.5, true);
            openDir.Margin = new Thickness(6, 0, 0, 0);
            impWrap.Children.Add(openDir);
            Grid.SetColumn(impWrap, 1);
            lh.Children.Add(impWrap);
            listBody.Children.Add(lh);
            KclUi.AddGap(listBody, 6);

            if (javas.Count == 0)
                listBody.Children.Add(KclUi.Label(KclL.T("没有检测到 Java。点击右上角「扫描本机 Java」或在下方下载安装。", "No Java detected. Scan local Java or download one below."), 11.8, false, true));
            for (int i = 0; i < javas.Count; i++)
            {
                int idx = i;
                var j = javas[i];
                var row = new Grid { Margin = new Thickness(0, 4, 0, 4) };
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                var ls = new StackPanel();
                var tr = new StackPanel { Orientation = Orientation.Horizontal };
                tr.Children.Add(KclUi.Label(JavaVersionLabel(j, idx), 13.2, true));
                if (i == 0) { var p = KclUi.Pill(KclL.T("优先", "Preferred"), KclUi.Good, 9.3); p.Margin = new Thickness(7, 0, 0, 0); tr.Children.Add(p); }
                if (!Directory.Exists(j.Path ?? "")) { var p = KclUi.Pill(KclL.T("路径缺失", "Missing"), KclUi.Bad, 9.3); p.Margin = new Thickness(7, 0, 0, 0); tr.Children.Add(p); }
                ls.Children.Add(tr);
                ls.Children.Add(KclUi.Label(j.Path ?? "", 10.2, false, true, false));
                row.Children.Add(ls);
                var acts = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                if (i > 0)
                    acts.Children.Add(KclUi.Button(KclL.T("置顶", "Top"), () =>
                    {
                        var item = javas[idx]; javas.RemoveAt(idx); javas.Insert(0, item); SaveJavaAll(javas);
                        KclMotion.Toast(KclL.T("已设为优先 Java：", "Preferred Java: ") + item.VersionString);
                        KclHub.Open("java", false, true);
                    }, true, 10.8, true));
                var test = KclUi.Button(KclL.T("测试", "Test"), () => TestJava(j), false, 10.8, true);
                test.Margin = new Thickness(5, 0, 0, 0);
                acts.Children.Add(test);
                var dir = KclUi.Button(KclL.T("目录", "Folder"), () => KclUtil.OpenPath(j.Path), false, 10.8, true);
                dir.Margin = new Thickness(5, 0, 0, 0);
                acts.Children.Add(dir);
                var rm = KclUi.Button(KclL.T("移除", "Remove"), () =>
                {
                    javas.RemoveAt(idx); SaveJavaAll(javas);
                    KclMotion.Toast(KclL.T("已从列表移除（不会删除磁盘文件）", "Removed from list (files kept)"));
                    KclHub.Open("java", false, true);
                }, false, 10.8, true);
                rm.Margin = new Thickness(5, 0, 0, 0);
                acts.Children.Add(rm);
                Grid.SetColumn(acts, 1);
                row.Children.Add(acts);
                listBody.Children.Add(row);
                if (i < javas.Count - 1) listBody.Children.Add(KclUi.Divider());
            }
            sp.Children.Add(KclUi.GlassCard(listBody, 20, new Thickness(18, 14, 18, 14)));
            KclUi.AddGap(sp, 12);

            // 下载与安装
            var dl = new StackPanel();
            dl.Children.Add(KclUi.Label(KclL.T("下载并安装 Java", "Download & install Java"), 15, true));
            dl.Children.Add(KclUi.Label(KclL.T("选择发行版、主版本、架构与类型后下载到 KCL 配置目录并自动加入列表。", "Pick vendor, major version, architecture and package type; downloads into KCL data and registers automatically."), 10.8, false, true));
            KclUi.AddGap(dl, 8);

            string selVendor = KclStore.GetString("JavaVendor", "temurin"); if (Vendors.All(v => v.Id != selVendor)) selVendor = "temurin";
            int selMajor = KclStore.GetInt("JavaMajor", rec); if (selMajor != 8 && selMajor != 11 && selMajor != 17 && selMajor != 21) selMajor = rec;
            bool selX64 = KclStore.GetBool("JavaX64", true);
            bool selJre = KclStore.GetBool("JavaJre", true);

            var vRow = new WrapPanel();
            foreach (var v in Vendors)
            {
                string vid = v.Id;
                var vb = KclUi.Button(v.Name, () =>
                {
                    KclStore.Set("JavaVendor", vid);
                    var vv = Vendors.First(x => x.Id == vid);
                    if (!vv.X64 && selX64) KclStore.Set("JavaX64", false);
                    if (!vv.Jre && selJre) KclStore.Set("JavaJre", false);
                    KclHub.Open("java", false, true);
                }, false, 10.8, true);
                if (vid == selVendor) vb.Background = new SolidColorBrush(Color.FromArgb(0xCC, 0x2D, 0x7A, 0xEE));
                vb.Margin = new Thickness(0, 0, 6, 6);
                vRow.Children.Add(vb);
            }
            dl.Children.Add(vRow);
            var selVendorObj = Vendors.First(x => x.Id == selVendor);
            var note = KclUi.Label(selVendorObj.Name + " · " + selVendorObj.Note, 10.8, false, true);
            note.Margin = new Thickness(0, 0, 0, 6);
            dl.Children.Add(note);

            var optRow = new WrapPanel();
            foreach (int mj in new[] { 8, 11, 17, 21 })
            {
                int m = mj;
                var mb = KclUi.Button("Java " + m, () =>
                {
                    KclStore.Set("JavaMajor", m);
                    KclHub.Open("java", false, true);
                }, false, 11, true);
                if (m == selMajor) mb.Background = new SolidColorBrush(Color.FromArgb(0xCC, 0x2D, 0x7A, 0xEE));
                mb.Margin = new Thickness(0, 0, 6, 6);
                optRow.Children.Add(mb);
            }
            var sep1 = new Border { Width = 12 };
            optRow.Children.Add(sep1);
            var b64 = KclUi.Button("64 位", () => { KclStore.Set("JavaX64", true); KclHub.Open("java", false, true); }, false, 11, true);
            if (selX64) b64.Background = new SolidColorBrush(Color.FromArgb(0xCC, 0x2D, 0x7A, 0xEE));
            b64.IsEnabled = selVendorObj.X64; b64.Opacity = selVendorObj.X64 ? 1 : 0.35;
            b64.Margin = new Thickness(0, 0, 6, 6);
            optRow.Children.Add(b64);
            var b32 = KclUi.Button("32 位", () => { KclStore.Set("JavaX64", false); KclHub.Open("java", false, true); }, false, 11, true);
            if (!selX64) b32.Background = new SolidColorBrush(Color.FromArgb(0xCC, 0x2D, 0x7A, 0xEE));
            b32.IsEnabled = selVendorObj.X86; b32.Opacity = selVendorObj.X86 ? 1 : 0.35;
            b32.ToolTip = KclL.T("32 位 Java 最大堆内存通常约 1–1.5 GB", "32-bit Java heap limit is typically 1–1.5 GB");
            b32.Margin = new Thickness(0, 0, 6, 6);
            optRow.Children.Add(b32);
            optRow.Children.Add(new Border { Width = 12 });
            var bJre = KclUi.Button("JRE", () => { KclStore.Set("JavaJre", true); KclHub.Open("java", false, true); }, false, 11, true);
            if (selJre) bJre.Background = new SolidColorBrush(Color.FromArgb(0xCC, 0x2D, 0x7A, 0xEE));
            bJre.IsEnabled = selVendorObj.Jre; bJre.Opacity = selVendorObj.Jre ? 1 : 0.35;
            bJre.Margin = new Thickness(0, 0, 6, 6);
            optRow.Children.Add(bJre);
            var bJdk = KclUi.Button("JDK", () => { KclStore.Set("JavaJre", false); KclHub.Open("java", false, true); }, false, 11, true);
            if (!selJre) bJdk.Background = new SolidColorBrush(Color.FromArgb(0xCC, 0x2D, 0x7A, 0xEE));
            bJdk.IsEnabled = selVendorObj.Jdk; bJdk.Opacity = selVendorObj.Jdk ? 1 : 0.35;
            bJdk.Margin = new Thickness(0, 0, 6, 6);
            optRow.Children.Add(bJdk);
            dl.Children.Add(optRow);

            if (!selX64)
                dl.Children.Add(KclUi.Label(KclL.T("提示：32 位 Java 最大堆内存通常只有 1–1.5 GB，只建议用于很老的 32 位环境。", "Note: 32-bit Java heap is limited to about 1–1.5 GB; only for old 32-bit setups."), 10.6, false, true));
            var statusLbl = KclUi.Label("", 11, false, true);
            statusLbl.Margin = new Thickness(0, 4, 0, 0);
            var progress = new ProgressBar { Height = 6, Maximum = 100, Value = 0, Margin = new Thickness(0, 6, 0, 0), Visibility = Visibility.Collapsed };
            var dlRow = new WrapPanel { Margin = new Thickness(0, 6, 0, 0) };
            Border dlBtn = null;
            dlBtn = KclUi.Button(KclL.T("下载并安装", "Download & Install"), () =>
            {
                StartDownload(selVendorObj, selMajor, selX64, selJre, dlBtn, statusLbl, progress, javas);
            }, true, 12.5);
            dlRow.Children.Add(dlBtn);
            var homeBtn = KclUi.Button(KclL.T("打开发行版官网", "Vendor website"), () => KclUtil.OpenUrl(selVendorObj.Home), false, 12);
            homeBtn.Margin = new Thickness(8, 0, 0, 0);
            dlRow.Children.Add(homeBtn);
            dl.Children.Add(dlRow);
            dl.Children.Add(statusLbl);
            dl.Children.Add(progress);
            sp.Children.Add(KclUi.GlassCard(dl, 20, new Thickness(18, 14, 18, 14)));

            var root = KclUi.Scroll(sp, 10);
            dlBtn.Tag = "KCL_NO_PRESS";
            return root;
        }

        // ------------------------------------------------------------------ 扫描与检测

        private static JavaInfo InspectJavaFile(string exePath)
        {
            try
            {
                if (string.IsNullOrEmpty(exePath)) return null;
                string p = exePath.Trim().Trim('"');
                if (Directory.Exists(p))
                {
                    p = Path.Combine(p, "bin", "java.exe");
                    if (!File.Exists(p)) p = Path.Combine(p, "java.exe");
                }
                if (!File.Exists(p) || !Path.GetFileName(p).Equals("java.exe", StringComparison.OrdinalIgnoreCase)) return null;
                string binDir = Path.GetDirectoryName(p);
                string home = Path.GetDirectoryName(binDir);
                string version = "";
                string release = Path.Combine(home ?? "", "release");
                if (File.Exists(release))
                {
                    try
                    {
                        foreach (var line in File.ReadAllLines(release))
                        {
                            if (line.StartsWith("JAVA_VERSION=", StringComparison.OrdinalIgnoreCase))
                            {
                                version = line.Substring("JAVA_VERSION=".Length).Trim().Trim('"');
                                break;
                            }
                        }
                    }
                    catch { }
                }
                if (string.IsNullOrEmpty(version))
                {
                    try
                    {
                        var psi = new ProcessStartInfo(p, "-version") { UseShellExecute = false, RedirectStandardError = true, CreateNoWindow = true };
                        using (var pr = Process.Start(psi))
                        {
                            var err = pr.StandardError.ReadToEnd();
                            pr.WaitForExit(2500);
                            var m = System.Text.RegularExpressions.Regex.Match(err ?? "", "\"([^\"]+)\"");
                            if (m.Success) version = m.Groups[1].Value;
                        }
                    }
                    catch { }
                }
                if (string.IsNullOrEmpty(version)) return null;
                bool is64 = true;
                try
                {
                    // 通过 PE 头判断 64 位
                    using (var fs = File.OpenRead(p))
                    using (var br = new BinaryReader(fs))
                    {
                        fs.Seek(0x3C, SeekOrigin.Begin);
                        int pe = br.ReadInt32();
                        fs.Seek(pe + 4, SeekOrigin.Begin);
                        ushort machine = br.ReadUInt16();
                        is64 = machine == 0x8664 || machine == 0xAA64;
                    }
                }
                catch { }
                bool isJre = !File.Exists(Path.Combine(home ?? "", "bin", "javac.exe")) && !Directory.Exists(Path.Combine(home ?? "", "jmods"));
                return new JavaInfo
                {
                    Path = binDir.EndsWith("\\") ? binDir : binDir + "\\",
                    VersionString = version,
                    IsJre = isJre,
                    Is64Bit = is64,
                    IsUserImport = false
                };
            }
            catch { return null; }
        }

        private static int ScanLocalJava(List<JavaInfo> list)
        {
            var found = new List<string>();
            try
            {
                var roots = new List<string>
                {
                    Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Java"),
                    Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Eclipse Adoptium"),
                    Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Eclipse Foundation"),
                    Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Microsoft"),
                    Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Zulu"),
                    Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Amazon Corretto"),
                    Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "BellSoft"),
                    Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "JetBrains"),
                    Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Java"),
                    Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".jdks"),
                    Path.Combine(KclStore.BaseDir, "runtime"),
                    Path.Combine(KclStore.DataDir, "java"),
                    Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".minecraft", "runtime")
                };
                foreach (var r in roots)
                {
                    try
                    {
                        if (!Directory.Exists(r)) continue;
                        foreach (var exe in Directory.EnumerateFiles(r, "java.exe", SearchOption.AllDirectories))
                        {
                            if (exe.Length > 260) continue;
                            if (found.Count > 80) break;
                            found.Add(exe);
                        }
                    }
                    catch { }
                }
            }
            catch { }
            int added = 0;
            foreach (var exe in found.Distinct(StringComparer.OrdinalIgnoreCase))
            {
                var ji = InspectJavaFile(exe);
                if (ji == null) continue;
                if (list.Any(x => string.Equals(RepairBinPath(x.Path), RepairBinPath(ji.Path), StringComparison.OrdinalIgnoreCase))) continue;
                list.Add(ji);
                added++;
            }
            // 让已有路径的标准格式统一
            foreach (var j in list) j.Path = RepairBinPath(j.Path);
            return added;
        }

        private static void TestJava(JavaInfo j)
        {
            try
            {
                var exe = Path.Combine(j.Path ?? "", "java.exe");
                if (!File.Exists(exe)) { KclMotion.Toast(KclL.T("找不到 java.exe：", "java.exe not found: ") + exe, true); return; }
                var psi = new ProcessStartInfo(exe, "-version") { UseShellExecute = false, RedirectStandardError = true, CreateNoWindow = true };
                string err = "";
                using (var p = Process.Start(psi))
                {
                    err = p.StandardError.ReadToEnd();
                    p.WaitForExit(3000);
                }
                var lines = (err ?? "").Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
                string first = lines.Length > 0 ? lines[0] : (j.VersionString ?? "OK");
                KclMotion.Toast(KclL.T("Java 可运行：", "Java works: ") + first);
            }
            catch (Exception ex) { KclMotion.Toast(KclL.T("测试失败：", "Test failed: ") + KclUtil.CleanError(ex), true); }
        }

        // ------------------------------------------------------------------ 下载安装

        private static string ResolveDownloadUrl(Vendor v, int major, bool x64, bool jre, out string error)
        {
            error = null;
            string arch = x64 ? "x64" : "x86";
            try
            {
                if (v.Id == "temurin")
                {
                    string pkg = jre ? "jre" : "jdk";
                    return "https://api.adoptium.net/v3/binary/latest/" + major + "/" + pkg + "/windows/" + arch + "/hotspot/normal/eclipse";
                }
                if (v.Id == "zulu")
                {
                    string zarch = x64 ? "amd64" : "x86";
                    string zpkg = jre ? "jre" : "jdk";
                    string api = "https://api.azul.com/metadata/v1/zulu/packages/?java_version=" + major + "&os=windows&arch=" + zarch + "&archive_type=zip&java_package_type=" + zpkg + "&latest=true&release_status=ga";
                    using (var wc = new WebClient())
                    {
                        wc.Headers.Add("User-Agent", "KCLPro");
                        wc.Encoding = Encoding.UTF8;
                        var json = wc.DownloadString(api);
                        var arr = KclStore.Serializer.Deserialize<object[]>(json);
                        if (arr != null && arr.Length > 0)
                        {
                            var d = arr[0] as Dictionary<string, object>;
                            if (d != null && d.ContainsKey("download_url")) return Convert.ToString(d["download_url"]);
                        }
                    }
                    error = KclL.T("Azul API 未返回可用下载链接", "Azul API returned no download URL");
                    return null;
                }
                if (v.Id == "corretto")
                {
                    if (jre) { error = KclL.T("Corretto 不提供独立 JRE，请选择 JDK", "Corretto ships JDK only; choose JDK"); return null; }
                    return "https://corretto.aws/downloads/latest/amazon-corretto-" + major + "-" + arch + "-windows-jdk.zip";
                }
                if (v.Id == "microsoft")
                {
                    if (!x64) { error = KclL.T("Microsoft OpenJDK 仅提供 64 位", "Microsoft OpenJDK is 64-bit only"); return null; }
                    if (jre) { error = KclL.T("Microsoft OpenJDK 仅提供 JDK", "Microsoft OpenJDK ships JDK only"); return null; }
                    return "https://aka.ms/download-jdk/microsoft-jdk-" + major + "-windows-x64.zip";
                }
            }
            catch (Exception ex)
            {
                error = KclL.T("获取下载地址失败：", "Failed to resolve URL: ") + KclUtil.CleanError(ex);
                return null;
            }
            error = KclL.T("该发行版需要前往官网手动下载（已选发行版：", "This vendor requires manual download from its website: ") + v.Name + "）";
            return null;
        }

        private static void StartDownload(Vendor v, int major, bool x64, bool jre, Border dlBtn, TextBlock status, ProgressBar progress, List<JavaInfo> javas)
        {
            if (dlBtn != null) { dlBtn.IsEnabled = false; dlBtn.Opacity = 0.5; }
            if (progress != null) { progress.Visibility = Visibility.Visible; progress.Value = 0; }
            status.Text = KclL.T("正在解析下载地址…", "Resolving download URL…");
            var ui = status.Dispatcher;
            var javaDir = Path.Combine(KclStore.DataDir, "java");
            Task.Run(() =>
            {
                try
                {
                    Directory.CreateDirectory(javaDir);
                    string error;
                    string url = ResolveDownloadUrl(v, major, x64, jre, out error);
                    if (string.IsNullOrEmpty(url))
                    {
                        ui.BeginInvoke(new Action(() =>
                        {
                            status.Text = error ?? KclL.T("无法获取下载地址", "No download URL");
                            if (!string.IsNullOrEmpty(v.Home) && error != null && error.Contains(v.Name)) KclUtil.OpenUrl(v.Home);
                            if (dlBtn != null) { dlBtn.IsEnabled = true; dlBtn.Opacity = 1; }
                            if (progress != null) progress.Visibility = Visibility.Collapsed;
                        }));
                        return;
                    }
                    string id = v.Id + "-" + major + "-" + (jre ? "jre" : "jdk") + "-" + (x64 ? "x64" : "x86");
                    string zipPath = Path.Combine(javaDir, id + ".zip");
                    string extractDir = Path.Combine(javaDir, id);
                    ui.BeginInvoke(new Action(() => { status.Text = KclL.T("开始下载：", "Downloading: ") + url; }));
                    using (var wc = new WebClient())
                    {
                        wc.Headers.Add("User-Agent", "KCLPro/1.3");
                        wc.DownloadProgressChanged += (s, e) =>
                        {
                            ui.BeginInvoke(new Action(() =>
                            {
                                progress.Value = e.ProgressPercentage;
                                status.Text = KclL.T("下载中 ", "Downloading ") + e.ProgressPercentage + "%  ·  " + KclUtil.FmtBytes(e.BytesReceived) + " / " + (e.TotalBytesToReceive > 0 ? KclUtil.FmtBytes(e.TotalBytesToReceive) : "?");
                            }));
                        };
                        var done = new System.Threading.ManualResetEvent(false);
                        Exception err = null;
                        wc.DownloadFileCompleted += (s, e) => { err = e.Error; done.Set(); };
                        wc.DownloadFileAsync(new Uri(url), zipPath);
                        while (!done.WaitOne(150)) { }
                        if (err != null) throw err;
                    }
                    ui.BeginInvoke(new Action(() => status.Text = KclL.T("下载完成，正在解压…", "Download complete, extracting…")));
                    if (Directory.Exists(extractDir)) Directory.Delete(extractDir, true);
                    ZipFile.ExtractToDirectory(zipPath, extractDir);
                    try { File.Delete(zipPath); } catch { }
                    string exe = Directory.EnumerateFiles(extractDir, "java.exe", SearchOption.AllDirectories).FirstOrDefault();
                    if (exe == null) throw new Exception(KclL.T("压缩包内没有 java.exe", "No java.exe in archive"));
                    var ji = InspectJavaFile(exe);
                    if (ji == null) throw new Exception(KclL.T("解压后的 Java 无法识别", "Extracted Java could not be inspected"));
                    ji.IsUserImport = true;
                    lock (javas)
                    {
                        javas.RemoveAll(x => string.Equals(RepairBinPath(x.Path), RepairBinPath(ji.Path), StringComparison.OrdinalIgnoreCase));
                        javas.Insert(0, ji);
                    }
                    SaveJavaAll(javas);
                    ui.BeginInvoke(new Action(() =>
                    {
                        status.Text = KclL.T("安装完成：", "Installed: ") + ji.VersionString + "  (" + ji.Path + ")";
                        progress.Value = 100;
                        if (dlBtn != null) { dlBtn.IsEnabled = true; dlBtn.Opacity = 1; }
                        KclMotion.Toast(KclL.T("Java 已安装并置顶：", "Java installed and preferred: ") + ji.VersionString);
                        KclHub.Open("java", false, true);
                    }));
                }
                catch (Exception ex)
                {
                    ui.BeginInvoke(new Action(() =>
                    {
                        status.Text = KclL.T("下载/安装失败：", "Download/install failed: ") + KclUtil.CleanError(ex);
                        if (dlBtn != null) { dlBtn.IsEnabled = true; dlBtn.Opacity = 1; }
                        if (progress != null) progress.Visibility = Visibility.Collapsed;
                        KclMotion.Toast(KclL.T("Java 下载失败：", "Java download failed: ") + KclUtil.CleanError(ex), true);
                    }));
                }
            });
        }
    }
}