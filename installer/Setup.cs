using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

[assembly: AssemblyTitle("Capturenito Setup")]
[assembly: AssemblyProduct("Capturenito")]
[assembly: AssemblyVersion("1.0.1.0")]
[assembly: AssemblyFileVersion("1.0.1.0")]

namespace CapturenitoSetup
{
    internal static class SetupApp
    {
        public const string AppName = "Capturenito";
        public const string AppVersion = "1.0.1";
        const string Publisher = "radjfauzi";
        const string ExeName = "Capturenito.exe";
        const string UninstallExeName = "Uninstall.exe";
        const string ExitEventName = @"Local\Capturenito.Exit";
        const string UninstallKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\Capturenito";
        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        const string RepoUrl = "https://github.com/radjfauzi/capturenito";

        public static readonly string DefaultInstallDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), AppName);
        static readonly string StartMenuLnk = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.Programs), AppName + ".lnk");
        static readonly string DesktopLnk = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), AppName + ".lnk");

        [DllImport("user32.dll")]
        static extern bool SetProcessDpiAwarenessContext(IntPtr value);

        [STAThread]
        static int Main(string[] args)
        {
            bool silent = false, uninstall = false, startup = false, desktop = false, launch = false;
            string customDir = null;
            for (int i = 0; i < args.Length; i++)
            {
                var raw = args[i].Trim();
                var a = raw.ToLowerInvariant();
                if (a == "--silent" || a == "/s" || a == "/silent") silent = true;
                else if (a == "--uninstall" || a == "/uninstall") uninstall = true;
                else if (a == "--startup" || a == "/startup") startup = true;
                else if (a == "--desktop" || a == "/desktop") desktop = true;
                else if (a == "--launch" || a == "/launch") launch = true;
                else if ((a == "--dir" || a == "/dir") && i + 1 < args.Length) customDir = args[++i].Trim();
                else if (a.StartsWith("--dir=")) customDir = raw.Substring(6).Trim();
                else if (a.StartsWith("/dir=")) customDir = raw.Substring(5).Trim();
            }

            try { SetProcessDpiAwarenessContext(new IntPtr(-4)); } catch { }
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            if (uninstall)
            {
                if (!silent)
                {
                    var ans = MessageBox.Show(
                        "Hapus instalasi Capturenito dari komputer ini?",
                        "Uninstall Capturenito",
                        MessageBoxButtons.YesNo,
                        MessageBoxIcon.Question);
                    if (ans != DialogResult.Yes) return 0;
                }
                try
                {
                    string selfDeleteDir = PerformUninstall();
                    if (!silent)
                    {
                        MessageBox.Show(
                            "Capturenito berhasil dihapus.",
                            "Uninstall Capturenito",
                            MessageBoxButtons.OK,
                            MessageBoxIcon.Information);
                    }
                    if (selfDeleteDir != null) ScheduleSelfDelete(selfDeleteDir);
                    return 0;
                }
                catch (Exception ex)
                {
                    if (!silent)
                        MessageBox.Show("Uninstall gagal: " + ex.Message, "Uninstall Capturenito", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    return 1;
                }
            }

            if (silent)
            {
                try
                {
                    PerformInstall(customDir, startup, desktop, launch);
                    return 0;
                }
                catch
                {
                    return 1;
                }
            }

            Application.Run(new SetupForm());
            return 0;
        }

        public static void PerformInstall(string installDir, bool runAtStartup, bool desktopShortcut, bool launchApp)
        {
            string dir = string.IsNullOrEmpty(installDir) ? DefaultInstallDir : installDir.Trim();
            StopRunningInstance();

            Directory.CreateDirectory(dir);
            string exePath = Path.Combine(dir, ExeName);
            string uninstPath = Path.Combine(dir, UninstallExeName);

            using (var src = Assembly.GetExecutingAssembly().GetManifestResourceStream(ExeName))
            {
                if (src == null) throw new InvalidOperationException("Resource " + ExeName + " tidak ditemukan.");
                using (var dst = new FileStream(exePath, FileMode.Create, FileAccess.Write, FileShare.None))
                    src.CopyTo(dst);
            }

            string selfPath = Path.GetFullPath(Application.ExecutablePath);
            string fullUninst = Path.GetFullPath(uninstPath);
            if (!string.Equals(selfPath, fullUninst, StringComparison.OrdinalIgnoreCase))
                File.Copy(selfPath, uninstPath, true);

            const string desc = "Screenshot ala Lightshot yang tidak terlihat saat share screen";
            CreateShortcut(StartMenuLnk, exePath, dir, desc);
            if (desktopShortcut) CreateShortcut(DesktopLnk, exePath, dir, desc);

            if (runAtStartup)
            {
                using (var rk = Registry.CurrentUser.CreateSubKey(RunKey))
                    rk.SetValue(AppName, "\"" + exePath + "\"");
            }

            long bytes = new FileInfo(exePath).Length + new FileInfo(uninstPath).Length;
            int kb = (int)Math.Max(1, (bytes + 1023) / 1024);
            using (var uk = Registry.CurrentUser.CreateSubKey(UninstallKey))
            {
                uk.SetValue("DisplayName", AppName);
                uk.SetValue("DisplayVersion", AppVersion);
                uk.SetValue("Publisher", Publisher);
                uk.SetValue("InstallLocation", dir);
                uk.SetValue("DisplayIcon", exePath + ",0");
                uk.SetValue("UninstallString", "\"" + uninstPath + "\" --uninstall");
                uk.SetValue("QuietUninstallString", "\"" + uninstPath + "\" --uninstall --silent");
                uk.SetValue("URLInfoAbout", RepoUrl);
                uk.SetValue("NoModify", 1, RegistryValueKind.DWord);
                uk.SetValue("NoRepair", 1, RegistryValueKind.DWord);
                uk.SetValue("EstimatedSize", kb, RegistryValueKind.DWord);
            }

            if (launchApp)
                Process.Start(new ProcessStartInfo(exePath) { WorkingDirectory = dir });
        }

        static string ResolveUninstallDir()
        {
            try
            {
                using (var uk = Registry.CurrentUser.OpenSubKey(UninstallKey))
                {
                    if (uk != null)
                    {
                        var v = uk.GetValue("InstallLocation") as string;
                        if (!string.IsNullOrEmpty(v)) return v;
                    }
                }
            }
            catch { }

            string selfName = Path.GetFileName(Application.ExecutablePath);
            if (string.Equals(selfName, UninstallExeName, StringComparison.OrdinalIgnoreCase))
            {
                string selfDir = Path.GetDirectoryName(Application.ExecutablePath);
                if (!string.IsNullOrEmpty(selfDir)) return selfDir;
            }
            return DefaultInstallDir;
        }

        static string PerformUninstall()
        {
            string dir = ResolveUninstallDir();
            StopRunningInstance();

            using (var rk = Registry.CurrentUser.OpenSubKey(RunKey, true))
            {
                if (rk != null) rk.DeleteValue(AppName, false);
            }
            Registry.CurrentUser.DeleteSubKeyTree(UninstallKey, false);

            if (File.Exists(StartMenuLnk)) File.Delete(StartMenuLnk);
            if (File.Exists(DesktopLnk)) File.Delete(DesktopLnk);

            string exePath = Path.Combine(dir, ExeName);
            string uninstPath = Path.Combine(dir, UninstallExeName);
            if (File.Exists(exePath)) File.Delete(exePath);

            string selfPath = Path.GetFullPath(Application.ExecutablePath);
            string fullUninst = Path.GetFullPath(uninstPath);
            if (string.Equals(selfPath, fullUninst, StringComparison.OrdinalIgnoreCase))
                return dir;

            if (File.Exists(uninstPath)) File.Delete(uninstPath);
            if (Directory.Exists(dir) && Directory.GetFileSystemEntries(dir).Length == 0)
                Directory.Delete(dir, false);
            return null;
        }

        static void ScheduleSelfDelete(string dir)
        {
            string uninstPath = Path.Combine(dir, UninstallExeName);
            var psi = new ProcessStartInfo
            {
                FileName = "cmd.exe",
                Arguments = "/c ping 127.0.0.1 -n 2 >nul & del /f /q \"" + uninstPath + "\" & rmdir \"" + dir + "\"",
                UseShellExecute = false,
                CreateNoWindow = true,
                WindowStyle = ProcessWindowStyle.Hidden
            };
            Process.Start(psi);
        }

        static void StopRunningInstance()
        {
            try
            {
                using (var ev = EventWaitHandle.OpenExisting(ExitEventName))
                    ev.Set();
            }
            catch { return; }

            var sw = Stopwatch.StartNew();
            while (sw.ElapsedMilliseconds < 2500)
            {
                var procs = Process.GetProcessesByName(AppName);
                bool any = procs.Length > 0;
                foreach (var p in procs) p.Dispose();
                if (!any) break;
                Thread.Sleep(100);
            }
        }

        static void CreateShortcut(string lnkPath, string targetPath, string workingDir, string description)
        {
            string dir = Path.GetDirectoryName(lnkPath);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            Type shellType = Type.GetTypeFromProgID("WScript.Shell");
            if (shellType == null) return;
            object shell = Activator.CreateInstance(shellType);
            object shortcut = null;
            try
            {
                shortcut = shellType.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, new object[] { lnkPath });
                Type scType = shortcut.GetType();
                scType.InvokeMember("TargetPath", BindingFlags.SetProperty, null, shortcut, new object[] { targetPath });
                scType.InvokeMember("WorkingDirectory", BindingFlags.SetProperty, null, shortcut, new object[] { workingDir });
                scType.InvokeMember("Description", BindingFlags.SetProperty, null, shortcut, new object[] { description });
                scType.InvokeMember("IconLocation", BindingFlags.SetProperty, null, shortcut, new object[] { targetPath + ",0" });
                scType.InvokeMember("Save", BindingFlags.InvokeMethod, null, shortcut, null);
            }
            finally
            {
                if (shortcut != null && Marshal.IsComObject(shortcut)) Marshal.FinalReleaseComObject(shortcut);
                if (shell != null && Marshal.IsComObject(shell)) Marshal.FinalReleaseComObject(shell);
            }
        }
    }

    internal sealed class SetupForm : Form
    {
        readonly float s;
        readonly List<Font> ownedFonts = new List<Font>();
        readonly TextBox tbDir;
        readonly Button btnBrowse, btnInstall, btnCancel;
        readonly CheckBox cbStartup, cbDesktop, cbLaunch;

        public SetupForm()
        {
            using (var g = Graphics.FromHwnd(IntPtr.Zero)) s = g.DpiX / 96f;

            var accent = Color.FromArgb(0, 103, 192);
            var accentHover = Color.FromArgb(0, 90, 158);
            var accentDown = Color.FromArgb(0, 76, 135);
            var divider = Color.FromArgb(229, 229, 229);
            var bodyBg = Color.FromArgb(247, 247, 247);
            var btnBorder = Color.FromArgb(204, 204, 204);

            AutoScaleMode = AutoScaleMode.None;
            Text = "Install Capturenito " + SetupApp.AppVersion;
            Font = OwnFont("Segoe UI", 9f, FontStyle.Regular);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterScreen;
            MaximizeBox = false;
            MinimizeBox = false;
            BackColor = bodyBg;
            ClientSize = new Size(S(468), S(350));

            // Header
            var header = new Panel
            {
                Bounds = new Rectangle(0, 0, S(468), S(76)),
                BackColor = Color.White
            };
            header.Paint += delegate(object sender, PaintEventArgs e)
            {
                DrawBadge(e.Graphics, new Rectangle(S(24), S(20), S(36), S(36)), accent);
                using (var pen = new Pen(divider))
                    e.Graphics.DrawLine(pen, 0, header.Height - 1, header.Width, header.Height - 1);
            };
            Controls.Add(header);

            var lblTitle = new Label
            {
                Text = SetupApp.AppName,
                Font = OwnFont("Segoe UI", 14f, FontStyle.Bold),
                ForeColor = Color.FromArgb(26, 26, 26),
                AutoSize = true,
                Location = new Point(S(74), S(16))
            };
            header.Controls.Add(lblTitle);

            var lblVer = new Label
            {
                Text = "v" + SetupApp.AppVersion,
                Font = OwnFont("Segoe UI", 9f, FontStyle.Regular),
                ForeColor = Color.FromArgb(110, 110, 110),
                AutoSize = true,
                Location = new Point(lblTitle.Left + lblTitle.PreferredWidth + S(6), S(22))
            };
            header.Controls.Add(lblVer);

            var lblSub = new Label
            {
                Text = "Screenshot ringan ala Lightshot — tidak terlihat saat share screen",
                Font = OwnFont("Segoe UI", 8.75f, FontStyle.Regular),
                ForeColor = Color.FromArgb(90, 90, 90),
                AutoSize = false,
                Bounds = new Rectangle(S(74), S(45), S(370), S(20))
            };
            header.Controls.Add(lblSub);

            // Body
            var body = new Panel
            {
                Bounds = new Rectangle(0, S(76), S(468), S(214)),
                BackColor = bodyBg
            };
            Controls.Add(body);

            body.Controls.Add(new Label
            {
                Text = "Lokasi instalasi",
                Font = OwnFont("Segoe UI", 9f, FontStyle.Bold),
                ForeColor = Color.FromArgb(34, 34, 34),
                AutoSize = true,
                Location = new Point(S(24), S(16))
            });

            tbDir = new TextBox
            {
                Text = SetupApp.DefaultInstallDir,
                ReadOnly = true,
                TabStop = false,
                BackColor = Color.White,
                ForeColor = Color.FromArgb(34, 34, 34),
                BorderStyle = BorderStyle.FixedSingle,
                Bounds = new Rectangle(S(24), S(40), S(332), S(25))
            };
            body.Controls.Add(tbDir);

            int browseH = Math.Max(S(27), tbDir.Height + S(4));
            btnBrowse = new Button
            {
                Text = "Ubah...",
                Bounds = new Rectangle(S(364), tbDir.Top - (browseH - tbDir.Height) / 2, S(80), browseH),
                FlatStyle = FlatStyle.Flat,
                BackColor = Color.White,
                ForeColor = Color.FromArgb(26, 26, 26),
                Cursor = Cursors.Hand
            };
            btnBrowse.FlatAppearance.BorderSize = 1;
            btnBrowse.FlatAppearance.BorderColor = btnBorder;
            btnBrowse.FlatAppearance.MouseOverBackColor = Color.FromArgb(239, 239, 239);
            btnBrowse.Click += OnBrowseClick;
            body.Controls.Add(btnBrowse);

            body.Controls.Add(new Label
            {
                Text = "Opsi",
                Font = OwnFont("Segoe UI", 9f, FontStyle.Bold),
                ForeColor = Color.FromArgb(34, 34, 34),
                AutoSize = true,
                Location = new Point(S(24), S(78))
            });

            cbStartup = MakeCheck("Jalankan otomatis saat Windows start", true, S(24), S(102));
            cbDesktop = MakeCheck("Buat shortcut di Desktop", false, S(24), S(128));
            cbLaunch = MakeCheck("Jalankan Capturenito setelah instalasi selesai", true, S(24), S(154));
            body.Controls.Add(cbStartup);
            body.Controls.Add(cbDesktop);
            body.Controls.Add(cbLaunch);

            body.Controls.Add(new Label
            {
                Text = "Shortcut Start Menu & Uninstall otomatis didaftarkan (tanpa hak Admin).",
                UseMnemonic = false,
                Font = OwnFont("Segoe UI", 8.25f, FontStyle.Regular),
                ForeColor = Color.FromArgb(105, 105, 105),
                AutoSize = false,
                Bounds = new Rectangle(S(24), S(184), S(420), S(20))
            });

            // Footer
            var footer = new Panel
            {
                Bounds = new Rectangle(0, S(290), S(468), S(60)),
                BackColor = Color.White
            };
            footer.Paint += delegate(object sender, PaintEventArgs e)
            {
                using (var pen = new Pen(divider))
                    e.Graphics.DrawLine(pen, 0, 0, footer.Width, 0);
            };
            Controls.Add(footer);

            btnInstall = new Button
            {
                Text = "Install",
                Font = OwnFont("Segoe UI", 9.25f, FontStyle.Bold),
                Bounds = new Rectangle(S(246), S(14), S(96), S(32)),
                FlatStyle = FlatStyle.Flat,
                BackColor = accent,
                ForeColor = Color.White,
                Cursor = Cursors.Hand
            };
            btnInstall.FlatAppearance.BorderSize = 0;
            btnInstall.FlatAppearance.MouseOverBackColor = accentHover;
            btnInstall.FlatAppearance.MouseDownBackColor = accentDown;
            btnInstall.Click += OnInstallClick;
            footer.Controls.Add(btnInstall);

            btnCancel = new Button
            {
                Text = "Batal",
                Bounds = new Rectangle(S(350), S(14), S(94), S(32)),
                FlatStyle = FlatStyle.Flat,
                BackColor = Color.White,
                ForeColor = Color.FromArgb(26, 26, 26),
                DialogResult = DialogResult.Cancel,
                Cursor = Cursors.Hand
            };
            btnCancel.FlatAppearance.BorderSize = 1;
            btnCancel.FlatAppearance.BorderColor = btnBorder;
            btnCancel.FlatAppearance.MouseOverBackColor = Color.FromArgb(243, 243, 243);
            footer.Controls.Add(btnCancel);

            AcceptButton = btnInstall;
            CancelButton = btnCancel;
        }

        int S(float v)
        {
            return (int)Math.Round(v * s);
        }

        Font OwnFont(string family, float size, FontStyle style)
        {
            var f = new Font(family, size, style);
            ownedFonts.Add(f);
            return f;
        }

        CheckBox MakeCheck(string text, bool checkedByDefault, int x, int y)
        {
            return new CheckBox
            {
                Text = text,
                Checked = checkedByDefault,
                AutoSize = false,
                Bounds = new Rectangle(x, y, S(420), S(22)),
                ForeColor = Color.FromArgb(34, 34, 34)
            };
        }

        void DrawBadge(Graphics g, Rectangle r, Color bg)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            int radius = S(8);
            int d = radius * 2;
            using (var path = new GraphicsPath())
            {
                path.AddArc(r.Left, r.Top, d, d, 180, 90);
                path.AddArc(r.Right - d, r.Top, d, d, 270, 90);
                path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
                path.AddArc(r.Left, r.Bottom - d, d, d, 90, 90);
                path.CloseFigure();
                using (var br = new SolidBrush(bg))
                    g.FillPath(br, path);
            }

            var inner = Rectangle.Inflate(r, -S(9), -S(9));
            int arm = S(5);
            using (var pen = new Pen(Color.White, Math.Max(1.8f, 2f * s)))
            {
                pen.StartCap = LineCap.Round;
                pen.EndCap = LineCap.Round;
                g.DrawLines(pen, new Point[] { new Point(inner.Left, inner.Top + arm), new Point(inner.Left, inner.Top), new Point(inner.Left + arm, inner.Top) });
                g.DrawLines(pen, new Point[] { new Point(inner.Right - arm, inner.Top), new Point(inner.Right, inner.Top), new Point(inner.Right, inner.Top + arm) });
                g.DrawLines(pen, new Point[] { new Point(inner.Left, inner.Bottom - arm), new Point(inner.Left, inner.Bottom), new Point(inner.Left + arm, inner.Bottom) });
                g.DrawLines(pen, new Point[] { new Point(inner.Right - arm, inner.Bottom), new Point(inner.Right, inner.Bottom), new Point(inner.Right, inner.Bottom - arm) });
            }

            int dot = Math.Max(4, S(4));
            using (var dotBr = new SolidBrush(Color.White))
                g.FillEllipse(dotBr, r.Left + (r.Width - dot) / 2f, r.Top + (r.Height - dot) / 2f, dot, dot);
        }

        void OnBrowseClick(object sender, EventArgs e)
        {
            using (var dlg = new FolderBrowserDialog())
            {
                dlg.Description = "Pilih folder instalasi Capturenito";
                dlg.SelectedPath = tbDir.Text;
                if (dlg.ShowDialog(this) != DialogResult.OK || string.IsNullOrEmpty(dlg.SelectedPath)) return;
                string sel = dlg.SelectedPath.TrimEnd('\\', '/');
                string leaf = Path.GetFileName(sel);
                if (!string.Equals(leaf, SetupApp.AppName, StringComparison.OrdinalIgnoreCase))
                    sel = Path.Combine(sel, SetupApp.AppName);
                tbDir.Text = sel;
            }
        }

        void OnInstallClick(object sender, EventArgs e)
        {
            btnInstall.Enabled = false;
            btnCancel.Enabled = false;
            btnBrowse.Enabled = false;
            Cursor = Cursors.WaitCursor;
            try
            {
                bool launch = cbLaunch.Checked;
                string dir = tbDir.Text;
                SetupApp.PerformInstall(dir, cbStartup.Checked, cbDesktop.Checked, launch);
                if (!launch)
                {
                    MessageBox.Show(
                        "Capturenito berhasil dipasang di:\n" + dir,
                        "Install Capturenito",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Information);
                }
                Close();
            }
            catch (Exception ex)
            {
                btnInstall.Enabled = true;
                btnCancel.Enabled = true;
                btnBrowse.Enabled = true;
                Cursor = Cursors.Default;
                MessageBox.Show("Instalasi gagal: " + ex.Message, "Install Capturenito", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            base.OnFormClosed(e);
            foreach (var f in ownedFonts) f.Dispose();
            ownedFonts.Clear();
        }
    }
}
