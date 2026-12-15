using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace Incogtino
{
    /// <summary>Small control panel (opened by running the exe again). Invisible to screen capture.</summary>
    internal sealed class PanelForm : Form
    {
        readonly AppMain app;

        public PanelForm(AppMain app)
        {
            this.app = app;
            float s = Native.UiScale;
            int maxW = (int)(440 * s);

            Text = "Incogtino Capture";
            Font = new Font("Segoe UI", 9f);
            FormBorderStyle = FormBorderStyle.FixedToolWindow;
            ShowInTaskbar = false;
            MaximizeBox = false;
            MinimizeBox = false;
            TopMost = true;
            StartPosition = FormStartPosition.CenterScreen;
            AutoSize = true;
            AutoSizeMode = AutoSizeMode.GrowAndShrink;
            Padding = new Padding((int)(12 * s));
            KeyPreview = true;
            KeyDown += delegate(object sender, KeyEventArgs e) { if (e.KeyCode == Keys.Escape) Close(); };

            var root = new FlowLayoutPanel
            {
                FlowDirection = FlowDirection.TopDown,
                WrapContents = false,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Dock = DockStyle.Fill
            };
            Controls.Add(root);

            root.Controls.Add(MakeLabel(
                "Semua jendela aplikasi ini (overlay capture, panel, notifikasi) tidak terlihat " +
                "di share screen dan rekaman layar. Tidak ada ikon di taskbar maupun tray.", maxW, false));

            root.Controls.Add(MakeLabel("Hotkey capture (overlay):", maxW, true));
            if (app.HotkeyStatus.Count == 0)
                root.Controls.Add(MakeLabel("    (nonaktif)", maxW, false));
            else
                foreach (var line in app.HotkeyStatus)
                    root.Controls.Add(MakeLabel("    " + line, maxW, false));

            root.Controls.Add(MakeLabel("Hotkey quick capture (tanpa overlay):", maxW, true));
            if (app.QuickHotkeyStatus.Count == 0)
                root.Controls.Add(MakeLabel("    (nonaktif)", maxW, false));
            else
                foreach (var line in app.QuickHotkeyStatus)
                    root.Controls.Add(MakeLabel("    " + line, maxW, false));

            if (app.UsesPrintScreen && Settings.PrintScreenOpensSnipping)
            {
                var warn = MakeLabel(
                    "PrintScreen masih dipakai Snipping Tool Windows (Settings > Accessibility > Keyboard).",
                    maxW, false);
                warn.ForeColor = Color.FromArgb(176, 0, 32);
                root.Controls.Add(warn);
                var fix = MakeButton("Matikan PrintScreen untuk Snipping Tool");
                fix.Click += delegate
                {
                    try
                    {
                        Settings.PrintScreenOpensSnipping = false;
                        app.RegisterHotkeys();
                        MessageBoxless("Sudah dimatikan. Kalau PrintScreen masih membuka Snipping Tool, sign out lalu login lagi.");
                    }
                    catch (Exception ex) { MessageBoxless("Gagal: " + ex.Message); }
                };
                root.Controls.Add(fix);
            }

            root.Controls.Add(MakeLabel("Folder simpan (Ctrl+S):  " + app.Settings.SaveFolder, maxW, false));

            var row1 = MakeRow();
            var capture = MakeButton("Capture sekarang");
            capture.Click += delegate { Close(); BeginInvoke(new Action(app.StartCapture)); };
            var openFolder = MakeButton("Buka folder");
            openFolder.Click += delegate
            {
                Directory.CreateDirectory(app.Settings.SaveFolder);
                Process.Start("explorer.exe", "\"" + app.Settings.SaveFolder + "\"");
            };
            var edit = MakeButton("Edit pengaturan");
            edit.Click += delegate
            {
                if (!File.Exists(Settings.FilePath)) app.Settings.Save();
                Process.Start("notepad.exe", "\"" + Settings.FilePath + "\"");
            };
            var reload = MakeButton("Muat ulang pengaturan");
            reload.Click += delegate
            {
                app.ReloadSettings();
                Close();
                app.ShowPanel();
            };
            row1.Controls.AddRange(new Control[] { capture, openFolder, edit, reload });
            root.Controls.Add(row1);

            var startup = new CheckBox
            {
                Text = "Jalankan otomatis saat Windows start",
                AutoSize = true,
                Checked = Settings.RunAtStartup,
                Margin = new Padding(0, (int)(8 * s), 0, (int)(4 * s))
            };
            startup.CheckedChanged += delegate
            {
                try { Settings.RunAtStartup = startup.Checked; }
                catch (Exception ex) { MessageBoxless("Gagal mengubah startup: " + ex.Message); }
            };
            root.Controls.Add(startup);

            root.Controls.Add(MakeLabel(
                "Catatan: Notepad (Edit pengaturan) dan Explorer adalah aplikasi biasa, jadi tetap terlihat di share screen.",
                maxW, false));

            var row2 = MakeRow();
            var hide = MakeButton("Tutup panel");
            hide.Click += delegate { Close(); };
            var exit = MakeButton("Keluar aplikasi");
            exit.Click += delegate { app.Exit(); };
            row2.Controls.AddRange(new Control[] { hide, exit });
            root.Controls.Add(row2);
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Native.HideFromCapture(Handle);
        }

        /// <summary>MessageBox windows cannot be hidden from capture, so feedback goes through a toast.</summary>
        static void MessageBoxless(string text)
        {
            Toast.ShowMessage(text, 5000);
        }

        static Label MakeLabel(string text, int maxWidth, bool bold)
        {
            var l = new Label
            {
                Text = text,
                AutoSize = true,
                MaximumSize = new Size(maxWidth, 0),
                Margin = new Padding(0, 4, 0, 4)
            };
            if (bold) l.Font = new Font("Segoe UI", 9f, FontStyle.Bold);
            return l;
        }

        static Button MakeButton(string text)
        {
            return new Button
            {
                Text = text,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Padding = new Padding(6, 2, 6, 2),
                UseVisualStyleBackColor = true
            };
        }

        static FlowLayoutPanel MakeRow()
        {
            return new FlowLayoutPanel
            {
                FlowDirection = FlowDirection.LeftToRight,
                WrapContents = false,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Margin = new Padding(0, 6, 0, 0)
            };
        }
    }
}
