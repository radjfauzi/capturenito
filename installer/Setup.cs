using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

[assembly: AssemblyTitle("Capturenito Setup")]
[assembly: AssemblyProduct("Capturenito")]
[assembly: AssemblyVersion("1.0.0.0")]
[assembly: AssemblyFileVersion("1.0.0.0")]

namespace CapturenitoSetup
{
    internal static class SetupApp
    {
        const string AppName = "Capturenito";
        const string AppVersion = "1.0.0";
        const string Publisher = "radjfauzi";
        const string ExeName = "Capturenito.exe";
        const string UninstallExeName = "Uninstall.exe";
        const string ExitEventName = @"Local\Capturenito.Exit";
        const string UninstallKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\Capturenito";
        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        const string RepoUrl = "https://github.com/radjfauzi/capturenito";

        public static readonly string InstallDir = Path.Combine(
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
            foreach (var raw in args)
            {
                var a = raw.Trim().ToLowerInvariant();
                if (a == "--silent" || a == "/s" || a == "/silent") silent = true;
                else if (a == "--uninstall" || a == "/uninstall") uninstall = true;
                else if (a == "--startup" || a == "/startup") startup = true;
                else if (a == "--desktop" || a == "/desktop") desktop = true;
                else if (a == "--launch" || a == "/launch") launch = true;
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
                    bool selfDeletePending = PerformUninstall();
                    if (!silent)
                    {
                        MessageBox.Show(
                            "Capturenito berhasil dihapus.",
                            "Uninstall Capturenito",
                            MessageBoxButtons.OK,
                            MessageBoxIcon.Information);
                    }
                    if (selfDeletePending) ScheduleSelfDelete();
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
                    PerformInstall(startup, desktop, launch);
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

        public static void PerformInstall(bool runAtStartup, bool desktopShortcut, bool launchApp)
        {
            StopRunningInstance();

            Directory.CreateDirectory(InstallDir);
            string exePath = Path.Combine(InstallDir, ExeName);
            string uninstPath = Path.Combine(InstallDir, UninstallExeName);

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
            CreateShortcut(StartMenuLnk, exePath, InstallDir, desc);
            if (desktopShortcut) CreateShortcut(DesktopLnk, exePath, InstallDir, desc);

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
                uk.SetValue("InstallLocation", InstallDir);
                uk.SetValue("DisplayIcon", exePath + ",0");
                uk.SetValue("UninstallString", "\"" + uninstPath + "\" --uninstall");
                uk.SetValue("QuietUninstallString", "\"" + uninstPath + "\" --uninstall --silent");
                uk.SetValue("URLInfoAbout", RepoUrl);
                uk.SetValue("NoModify", 1, RegistryValueKind.DWord);
                uk.SetValue("NoRepair", 1, RegistryValueKind.DWord);
                uk.SetValue("EstimatedSize", kb, RegistryValueKind.DWord);
            }

            if (launchApp)
                Process.Start(new ProcessStartInfo(exePath) { WorkingDirectory = InstallDir });
        }

        static bool PerformUninstall()
        {
            StopRunningInstance();

            using (var rk = Registry.CurrentUser.OpenSubKey(RunKey, true))
            {
                if (rk != null) rk.DeleteValue(AppName, false);
            }
            Registry.CurrentUser.DeleteSubKeyTree(UninstallKey, false);

            if (File.Exists(StartMenuLnk)) File.Delete(StartMenuLnk);
            if (File.Exists(DesktopLnk)) File.Delete(DesktopLnk);

            string exePath = Path.Combine(InstallDir, ExeName);
            string uninstPath = Path.Combine(InstallDir, UninstallExeName);
            if (File.Exists(exePath)) File.Delete(exePath);

            string selfPath = Path.GetFullPath(Application.ExecutablePath);
            string fullUninst = Path.GetFullPath(uninstPath);
            if (string.Equals(selfPath, fullUninst, StringComparison.OrdinalIgnoreCase))
                return true;

            if (File.Exists(uninstPath)) File.Delete(uninstPath);
            if (Directory.Exists(InstallDir) && Directory.GetFileSystemEntries(InstallDir).Length == 0)
                Directory.Delete(InstallDir, false);
            return false;
        }

        static void ScheduleSelfDelete()
        {
            string uninstPath = Path.Combine(InstallDir, UninstallExeName);
            var psi = new ProcessStartInfo
            {
                FileName = "cmd.exe",
                Arguments = "/c ping 127.0.0.1 -n 2 >nul & del /f /q \"" + uninstPath + "\" & rmdir \"" + InstallDir + "\"",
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
        readonly CheckBox cbStartup, cbDesktop, cbLaunch;
        readonly Button btnInstall, btnCancel;

        public SetupForm()
        {
            float s;
            using (var g = Graphics.FromHwnd(IntPtr.Zero)) s = g.DpiX / 96f;
            int maxW = (int)(400 * s);

            Text = "Install Capturenito 1.0.0";
            Font = new Font("Segoe UI", 9.5f);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterScreen;
            MaximizeBox = false;
            MinimizeBox = false;
            AutoSize = true;
            AutoSizeMode = AutoSizeMode.GrowAndShrink;
            Padding = new Padding((int)(16 * s));

            var root = new FlowLayoutPanel
            {
                FlowDirection = FlowDirection.TopDown,
                WrapContents = false,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink
            };
            Controls.Add(root);

            var title = new Label
            {
                Text = "Capturenito 1.0.0",
                Font = new Font("Segoe UI", 13f, FontStyle.Bold),
                AutoSize = true,
                Margin = new Padding(0, 0, 0, (int)(4 * s))
            };
            root.Controls.Add(title);

            var desc = new Label
            {
                Text = "Pasang Capturenito — aplikasi screenshot ala Lightshot yang tidak terlihat saat share screen atau recording.",
                AutoSize = true,
                MaximumSize = new Size(maxW, 0),
                Margin = new Padding(0, 0, 0, (int)(10 * s))
            };
            root.Controls.Add(desc);

            var loc = new Label
            {
                Text = "Lokasi instalasi:  " + SetupApp.InstallDir,
                AutoSize = true,
                MaximumSize = new Size(maxW, 0),
                ForeColor = Color.FromArgb(80, 80, 80),
                Margin = new Padding(0, 0, 0, (int)(10 * s))
            };
            root.Controls.Add(loc);

            cbStartup = MakeCheck("Jalankan otomatis saat Windows start", true, s);
            cbDesktop = MakeCheck("Buat shortcut di Desktop", false, s);
            cbLaunch = MakeCheck("Jalankan Capturenito setelah instalasi selesai", true, s);
            root.Controls.Add(cbStartup);
            root.Controls.Add(cbDesktop);
            root.Controls.Add(cbLaunch);

            var row = new FlowLayoutPanel
            {
                FlowDirection = FlowDirection.RightToLeft,
                WrapContents = false,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Dock = DockStyle.Fill,
                Margin = new Padding(0, (int)(14 * s), 0, 0)
            };
            btnCancel = MakeButton("Batal", s);
            btnCancel.DialogResult = DialogResult.Cancel;
            btnInstall = MakeButton("Install", s);
            btnInstall.Click += OnInstallClick;
            row.Controls.Add(btnCancel);
            row.Controls.Add(btnInstall);
            root.Controls.Add(row);

            AcceptButton = btnInstall;
            CancelButton = btnCancel;
        }

        void OnInstallClick(object sender, EventArgs e)
        {
            btnInstall.Enabled = false;
            btnCancel.Enabled = false;
            Cursor = Cursors.WaitCursor;
            try
            {
                bool launch = cbLaunch.Checked;
                SetupApp.PerformInstall(cbStartup.Checked, cbDesktop.Checked, launch);
                if (!launch)
                {
                    MessageBox.Show(
                        "Capturenito berhasil dipasang di:\n" + SetupApp.InstallDir,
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
                Cursor = Cursors.Default;
                MessageBox.Show("Instalasi gagal: " + ex.Message, "Install Capturenito", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        static CheckBox MakeCheck(string text, bool checkedByDefault, float s)
        {
            return new CheckBox
            {
                Text = text,
                AutoSize = true,
                Checked = checkedByDefault,
                Margin = new Padding(0, (int)(3 * s), 0, (int)(3 * s))
            };
        }

        static Button MakeButton(string text, float s)
        {
            return new Button
            {
                Text = text,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Padding = new Padding((int)(10 * s), (int)(3 * s), (int)(10 * s), (int)(3 * s)),
                UseVisualStyleBackColor = true
            };
        }
    }
}
