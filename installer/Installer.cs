using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;

namespace KclProSetup
{
    internal static class Program
    {
        [STAThread]
        private static int Main(string[] args)
        {
            bool silent = false, noShortcut = false, launch = false, shortcuts = false;
            string dirArg = null;
            foreach (string a in args)
            {
                string t = a.Trim();
                if (t.Equals("/S", StringComparison.OrdinalIgnoreCase)) silent = true;
                else if (t.Equals("/NODESKTOP", StringComparison.OrdinalIgnoreCase)) noShortcut = true;
                else if (t.Equals("/SHORTCUTS", StringComparison.OrdinalIgnoreCase)) shortcuts = true;
                else if (t.Equals("/LAUNCH", StringComparison.OrdinalIgnoreCase)) launch = true;
                else if (t.StartsWith("/D=", StringComparison.OrdinalIgnoreCase)) dirArg = t.Substring(3).Trim('"');
            }
            string defaultDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "KCLPro");
            if (silent)
            {
                string target = NormalizeTarget(string.IsNullOrWhiteSpace(dirArg) ? defaultDir : dirArg);
                try
                {
                    InstallerCore.ExtractAll(target, null);
                    InstallerCore.CreateShortcuts(target, false);
                    if (shortcuts) InstallerCore.CreateShortcuts(target, true);
                    if (launch) InstallerCore.Launch(target);
                    return 0;
                }
                catch (Exception ex)
                {
                    try { File.WriteAllText(Path.Combine(Path.GetTempPath(), "KCLPro_Setup_error.txt"), ex.ToString()); } catch { }
                    return 1;
                }
            }
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new SetupForm(string.IsNullOrWhiteSpace(dirArg) ? defaultDir : dirArg, noShortcut));
            return 0;
        }

        // 保证末级文件夹固定叫 KCLPro
        internal static string NormalizeTarget(string path)
        {
            path = (path ?? "").Trim().Trim('"');
            if (path.Length == 0) path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "KCLPro");
            path = Path.GetFullPath(path);
            string leaf = Path.GetFileName(path.TrimEnd('\\', '/'));
            if (!leaf.Equals("KCLPro", StringComparison.OrdinalIgnoreCase))
                path = Path.Combine(path, "KCLPro");
            return path;
        }
    }

    internal static class InstallerCore
    {
        public const string LauncherExe = "Klain Craft Launcher.exe";

        public static void ExtractAll(string target, Action<int, string> report)
        {
            target = Path.GetFullPath(target);
            Directory.CreateDirectory(target);
            string targetPrefix = target.TrimEnd('\\') + "\\";
            Assembly asm = Assembly.GetExecutingAssembly();
            using (Stream rs = asm.GetManifestResourceStream("payload.zip"))
            {
                if (rs == null) throw new Exception("安装包数据损坏：缺少 payload.zip");
                using (var zip = new ZipArchive(rs, ZipArchiveMode.Read))
                {
                    var files = new List<ZipArchiveEntry>();
                    foreach (ZipArchiveEntry e in zip.Entries)
                        if (!string.IsNullOrEmpty(e.Name)) files.Add(e);
                    int done = 0;
                    foreach (ZipArchiveEntry e in files)
                    {
                        string rel = e.FullName.Replace('/', '\\').TrimStart('\\');
                        string full = Path.GetFullPath(Path.Combine(target, rel));
                        if (!full.StartsWith(targetPrefix, StringComparison.OrdinalIgnoreCase))
                            continue; // 防止越界路径
                        string parent = Path.GetDirectoryName(full);
                        if (!string.IsNullOrEmpty(parent)) Directory.CreateDirectory(parent);
                        if (report != null) report((int)(done * 100L / Math.Max(1, files.Count)), "正在安装：" + rel);
                        // 覆盖安装时保留已有配置，仅把版本号同步为新版本
                        if (rel.Equals("PCL\\KCLPro.json", StringComparison.OrdinalIgnoreCase) && File.Exists(full))
                        {
                            try
                            {
                                string incoming;
                                using (Stream es0 = e.Open())
                                using (StreamReader sr = new StreamReader(es0, Encoding.UTF8))
                                    incoming = sr.ReadToEnd();
                                Match m = Regex.Match(incoming, "\"version\"\\s*:\\s*\"([^\"]*)\"");
                                string oldText = File.ReadAllText(full, Encoding.UTF8);
                                if (m.Success && Regex.IsMatch(oldText, "\"version\"\\s*:\\s*\"[^\"]*\""))
                                {
                                    string patched = Regex.Replace(oldText, "(\"version\"\\s*:\\s*)\"[^\"]*\"", "${1}\"" + m.Groups[1].Value + "\"");
                                    File.WriteAllText(full, patched, new UTF8Encoding(false));
                                    done++;
                                    continue;
                                }
                            }
                            catch { }
                        }
                        using (Stream es = e.Open())
                        using (FileStream fs = new FileStream(full, FileMode.Create, FileAccess.Write, FileShare.None))
                            es.CopyTo(fs);
                        done++;
                    }
                    if (report != null) report(100, "正在完成安装...");
                }
            }
            // 确保 PCL 目录结构存在
            Directory.CreateDirectory(Path.Combine(target, "PCL", "Pictures"));
            VerifyInstall(target);
            RegisterUninstall(target);
        }

        /// <summary>安装后校验关键文件，缺失则报错。</summary>
        public static void VerifyInstall(string target)
        {
            string[] must = new[]
            {
                LauncherExe,
                "KclGlass.dll",
                "PCL\\Pictures\\KCL_sunset_wallpaper.png"
            };
            foreach (string rel in must)
            {
                string p = Path.Combine(target, rel);
                if (!File.Exists(p) || new FileInfo(p).Length == 0)
                    throw new Exception("安装校验失败：缺少或损坏文件 " + rel);
            }
        }

        /// <summary>写入 Windows“应用和功能”卸载项，并附带 Uninstall.exe。</summary>
        public static void RegisterUninstall(string target)
        {
            try
            {
                using (var key = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Uninstall\KCLPro"))
                {
                    if (key == null) return;
                    string exe = Path.Combine(target, LauncherExe);
                    string un = Path.Combine(target, "Uninstall.exe");
                    key.SetValue("DisplayName", "KCL PRO");
                    key.SetValue("DisplayVersion", "1.3.6");
                    key.SetValue("Publisher", "KAZE17 · KCL PRO 二创");
                    key.SetValue("DisplayIcon", exe + ",0");
                    key.SetValue("InstallLocation", target);
                    key.SetValue("UninstallString", File.Exists(un) ? ("\"" + un + "\" /S") : ("\"" + target + "\""));
                    key.SetValue("NoModify", 1, Microsoft.Win32.RegistryValueKind.DWord);
                    key.SetValue("NoRepair", 1, Microsoft.Win32.RegistryValueKind.DWord);
                }
            }
            catch { }
        }

        public static void CreateShortcuts(string target, bool desktop)
        {
            string exe = Path.Combine(target, LauncherExe);
            // 开始菜单快捷方式始终创建
            string sm = Environment.GetFolderPath(Environment.SpecialFolder.Programs);
            CreateShortcut(Path.Combine(sm, "KCL PRO.lnk"), exe, target);
            if (desktop)
            {
                string dt = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
                CreateShortcut(Path.Combine(dt, "KCL PRO.lnk"), exe, target);
            }
        }

        public static void CreateShortcut(string lnkPath, string exePath, string workDir)
        {
            try
            {
                string dir = Path.GetDirectoryName(lnkPath);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                Type shellType = Type.GetTypeFromProgID("WScript.Shell");
                object shell = Activator.CreateInstance(shellType);
                object lnk = shellType.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, new object[] { lnkPath });
                Type lt = lnk.GetType();
                lt.InvokeMember("TargetPath", BindingFlags.SetProperty, null, lnk, new object[] { exePath });
                lt.InvokeMember("WorkingDirectory", BindingFlags.SetProperty, null, lnk, new object[] { workDir });
                lt.InvokeMember("IconLocation", BindingFlags.SetProperty, null, lnk, new object[] { exePath + ",0" });
                lt.InvokeMember("Description", BindingFlags.SetProperty, null, lnk, new object[] { "KCL PRO - 实时液态玻璃启动器" });
                lt.InvokeMember("Save", BindingFlags.InvokeMethod, null, lnk, null);
            }
            catch { }
        }

        public static void Launch(string target)
        {
            string exe = Path.Combine(target, LauncherExe);
            if (!File.Exists(exe)) throw new Exception("未找到启动器：" + exe);
            var psi = new ProcessStartInfo(exe) { WorkingDirectory = target, UseShellExecute = true };
            System.Diagnostics.Process.Start(psi);
        }
    }

    internal sealed class SetupForm : Form
    {
        private readonly TextBox _pathBox;
        private readonly CheckBox _chkDesktop;
        private readonly CheckBox _chkLaunch;
        private readonly Button _btnInstall;
        private readonly Button _btnCancel;
        private readonly Button _btnBrowse;
        private readonly Label _status;
        private Panel _bar;
        private int _progress;
        private bool _busy;
        private bool _done;
        private string _installedTo;

        private static readonly Color Bg = Color.FromArgb(18, 22, 31);
        private static readonly Color PanelBg = Color.FromArgb(28, 34, 47);
        private static readonly Color Accent = Color.FromArgb(91, 157, 255);
        private static readonly Color TextMain = Color.FromArgb(235, 240, 248);
        private static readonly Color TextSub = Color.FromArgb(150, 162, 182);
        private static readonly Color BorderCol = Color.FromArgb(52, 62, 82);

        public SetupForm(string initialDir, bool noShortcutDefault)
        {
            Text = "KCL PRO 安装程序";
            ClientSize = new Size(600, 430);
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = Bg;
            ForeColor = TextMain;
            Font = new Font("Microsoft YaHei UI", 9F);
            DoubleBuffered = true;
            try { Icon = System.Drawing.Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }

            Panel header = new Panel { Dock = DockStyle.Top, Height = 104 };
            header.Paint += delegate(object s, PaintEventArgs e)
            {
                using (var br = new LinearGradientBrush(header.ClientRectangle, Color.FromArgb(26, 33, 49), Color.FromArgb(56, 41, 38), 35f))
                    e.Graphics.FillRectangle(br, header.ClientRectangle);
                using (var pen = new Pen(Color.FromArgb(70, 255, 255, 255))) e.Graphics.DrawLine(pen, 0, header.Height - 1, header.Width, header.Height - 1);
            };
            Controls.Add(header);

            PictureBox pic = new PictureBox { Location = new Point(32, 24), Size = new Size(56, 56), BackColor = Color.Transparent, SizeMode = PictureBoxSizeMode.StretchImage };
            try
            {
                using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream("kclicon.png"))
                    if (s != null) { using (var tmp = new Bitmap(s)) pic.Image = new Bitmap(tmp); }
                if (pic.Image == null && Icon != null) pic.Image = Icon.ToBitmap();
            }
            catch { }
            header.Controls.Add(pic);

            Label title = new Label { Text = "KCL PRO", Font = new Font("Microsoft YaHei UI", 20F, FontStyle.Bold), ForeColor = Color.White, AutoSize = true, BackColor = Color.Transparent, Location = new Point(104, 22) };
            Label sub = new Label { Text = "安装向导 · 实时 GPU 液态玻璃启动器", Font = new Font("Microsoft YaHei UI", 9.5F), ForeColor = Color.FromArgb(198, 208, 224), AutoSize = true, BackColor = Color.Transparent, Location = new Point(107, 62) };
            header.Controls.Add(title); header.Controls.Add(sub);

            Label lblDir = new Label { Text = "安装位置（自动创建 KCLPro 文件夹）", ForeColor = TextSub, AutoSize = true, Location = new Point(34, 122) };
            Controls.Add(lblDir);

            _pathBox = new TextBox { Location = new Point(34, 146), Width = 444, Height = 30, Font = new Font("Microsoft YaHei UI", 10F), BackColor = PanelBg, ForeColor = TextMain, BorderStyle = BorderStyle.FixedSingle, Text = initialDir };
            Controls.Add(_pathBox);

            _btnBrowse = MakeFlatButton("浏览...", 28, PanelBg, TextMain, BorderCol);
            _btnBrowse.Location = new Point(488, 145); _btnBrowse.Size = new Size(78, 30);
            _btnBrowse.Click += delegate
            {
                using (var dlg = new FolderBrowserDialog())
                {
                    dlg.Description = "选择安装位置（将在此创建 KCLPro 文件夹）";
                    try
                    {
                        string cur = Program.NormalizeTarget(_pathBox.Text);
                        string parent = Path.GetDirectoryName(cur);
                        if (Directory.Exists(parent)) dlg.SelectedPath = parent;
                    }
                    catch { }
                    if (dlg.ShowDialog(this) == DialogResult.OK)
                    {
                        string leaf = Path.GetFileName(dlg.SelectedPath.TrimEnd('\\', '/'));
                        _pathBox.Text = leaf.Equals("KCLPro", StringComparison.OrdinalIgnoreCase) ? dlg.SelectedPath : Path.Combine(dlg.SelectedPath, "KCLPro");
                    }
                }
            };
            Controls.Add(_btnBrowse);

            _chkDesktop = new CheckBox { Text = "创建桌面快捷方式", ForeColor = TextMain, AutoSize = true, Location = new Point(34, 194), Checked = !noShortcutDefault, BackColor = Color.Transparent };
            _chkLaunch = new CheckBox { Text = "安装完成后立即启动 KCL PRO", ForeColor = TextMain, AutoSize = true, Location = new Point(34, 222), Checked = true, BackColor = Color.Transparent };
            Controls.Add(_chkDesktop); Controls.Add(_chkLaunch);

            Label info = new Label
            {
                Text = "包含：KCL PRO 启动器、实时液态玻璃组件、默认背景、默认标题、KCLPro 图标、陶瓦联机大厅。\r\n安装后可直接把整个 KCLPro 文件夹发给别人使用。",
                ForeColor = TextSub, AutoSize = true, Location = new Point(34, 262)
            };
            Controls.Add(info);

            _status = new Label { Text = "准备就绪", ForeColor = Color.FromArgb(170, 184, 206), AutoSize = true, Location = new Point(34, 322) };
            Controls.Add(_status);

            _bar = new Panel { Location = new Point(34, 348), Size = new Size(532, 7), BackColor = Color.FromArgb(38, 46, 61) };
            _bar.Paint += delegate(object s, PaintEventArgs e)
            {
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                int w = _bar.Width, h = _bar.Height;
                int fill = (int)(w * _progress / 100.0);
                if (fill > 0)
                {
                    using (var br = new LinearGradientBrush(new Rectangle(0, 0, Math.Max(1, w), h), Color.FromArgb(91, 157, 255), Color.FromArgb(126, 191, 255), 0f))
                        e.Graphics.FillRectangle(br, 0, 0, fill, h);
                }
            };
            Controls.Add(_bar);

            _btnCancel = MakeFlatButton("取消", 32, PanelBg, TextMain, BorderCol);
            _btnCancel.Location = new Point(432, 376); _btnCancel.Size = new Size(60, 34);
            _btnCancel.Click += delegate { if (!_busy) Close(); };
            Controls.Add(_btnCancel);

            _btnInstall = MakeFlatButton("安装", 30, Accent, Color.Black, Accent);
            _btnInstall.Font = new Font("Microsoft YaHei UI", 10F, FontStyle.Bold);
            _btnInstall.Location = new Point(502, 376); _btnInstall.Size = new Size(64, 34);
            _btnInstall.Click += delegate { StartInstall(); };
            Controls.Add(_btnInstall);
            AcceptButton = _btnInstall;
        }

        private static Button MakeFlatButton(string text, int radius, Color back, Color fore, Color border)
        {
            var b = new Button
            {
                Text = text, FlatStyle = FlatStyle.Flat, BackColor = back, ForeColor = fore,
                TabStop = true, Cursor = Cursors.Hand
            };
            b.FlatAppearance.BorderColor = border;
            b.FlatAppearance.BorderSize = 1;
            b.FlatAppearance.MouseOverBackColor = Color.FromArgb(Math.Min(255, back.R + 14), Math.Min(255, back.G + 14), Math.Min(255, back.B + 14));
            b.FlatAppearance.MouseDownBackColor = Color.FromArgb(Math.Max(0, back.R - 10), Math.Max(0, back.G - 10), Math.Max(0, back.B - 10));
            return b;
        }

        private void StartInstall()
        {
            string raw;
            try { raw = Program.NormalizeTarget(_pathBox.Text); }
            catch (Exception ex) { MessageBox.Show(this, "安装路径无效：" + ex.Message, "KCL PRO 安装程序", MessageBoxButtons.OK, MessageBoxIcon.Warning); return; }
            _pathBox.Text = raw;
            if (Directory.Exists(raw) && Directory.GetFileSystemEntries(raw).Length > 0)
            {
                if (MessageBox.Show(this, "目标文件夹已存在：\r\n" + raw + "\r\n\r\n是否覆盖其中的 KCL PRO 文件继续安装？", "KCL PRO 安装程序", MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK)
                    return;
            }
            _busy = true;
            _btnInstall.Enabled = _btnBrowse.Enabled = _pathBox.Enabled = _chkDesktop.Enabled = _chkLaunch.Enabled = false;
            _btnCancel.Enabled = false;
            _status.Text = "准备安装...";
            _progress = 0; _bar.Invalidate();

            var th = new Thread(delegate()
            {
                try
                {
                    InstallerCore.ExtractAll(raw, delegate(int pct, string msg)
                    {
                        try
                        {
                            BeginInvoke((Action)delegate
                            {
                                _progress = pct;
                                _status.Text = msg;
                                _bar.Invalidate();
                            });
                        }
                        catch { }
                    });
                    InstallerCore.CreateShortcuts(raw, false);
                    if (_chkDesktop.Checked) InstallerCore.CreateShortcuts(raw, true);
                    BeginInvoke((Action)delegate { FinishSuccess(raw); });
                }
                catch (Exception ex)
                {
                    try { BeginInvoke((Action)delegate { FinishError(ex); }); } catch { }
                }
            });
            th.IsBackground = true;
            th.Start();
        }

        private void FinishSuccess(string target)
        {
            _busy = false;
            _done = true;
            _installedTo = target;
            _progress = 100; _bar.Invalidate();
            _status.Text = "安装完成！已安装到 " + target;
            _btnCancel.Text = "关闭";
            _btnCancel.Enabled = true;
            bool launch = _chkLaunch.Checked;
            if (launch)
            {
                try
                {
                    InstallerCore.Launch(target);
                    Close();
                    return;
                }
                catch (Exception ex)
                {
                    MessageBox.Show(this, "已安装完成，但启动 KCL PRO 失败：\r\n" + ex.Message + "\r\n\r\n请手动运行文件夹中的 " + InstallerCore.LauncherExe, "KCL PRO 安装程序", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
            }
            else
            {
                MessageBox.Show(this, "KCL PRO 已成功安装到：\r\n" + target + "\r\n\r\n桌面快捷方式已创建（如勾选）。", "KCL PRO 安装程序", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            _btnInstall.Text = "完成";
            _btnInstall.Enabled = true;
        }

        private void FinishError(Exception ex)
        {
            _busy = false;
            _status.Text = "安装失败";
            _btnBrowse.Enabled = true;
            _pathBox.Enabled = true;
            _chkDesktop.Enabled = true;
            _chkLaunch.Enabled = true;
            _btnInstall.Enabled = true;
            _btnCancel.Enabled = true;
            string extra = "";
            if (ex is IOException) extra = "\r\n\r\n提示：如果 KCL PRO 正在运行，请先关闭再重试安装。";
            MessageBox.Show(this, "安装失败：\r\n" + ex.Message + extra, "KCL PRO 安装程序", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }
}