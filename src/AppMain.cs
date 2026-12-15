using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace Incogtino
{
    /// <summary>Shared clipboard copy and file saving for both overlay and quick capture.</summary>
    internal static class CaptureOutput
    {
        public static string CopyToClipboard(Bitmap bmp)
        {
            bool ok = false;
            for (int i = 0; i < 10 && !ok; i++)
            {
                try
                {
                    Clipboard.SetImage(bmp);
                    ok = true;
                }
                catch (ExternalException)
                {
                    Thread.Sleep(60);
                }
            }
            return ok
                ? string.Format("Disalin ke clipboard ({0} × {1})", bmp.Width, bmp.Height)
                : "Gagal menyalin: clipboard sedang dipakai aplikasi lain.";
        }

        public static string SaveToFolder(Bitmap bmp, Settings settings)
        {
            try
            {
                Directory.CreateDirectory(settings.SaveFolder);
                string ext = settings.IsJpeg ? ".jpg" : ".png";
                string baseName = "Capture_" + DateTime.Now.ToString("yyyy-MM-dd_HH-mm-ss");
                string path = Path.Combine(settings.SaveFolder, baseName + ext);
                for (int i = 2; File.Exists(path); i++)
                    path = Path.Combine(settings.SaveFolder, baseName + "_" + i + ext);

                if (settings.IsJpeg) SaveJpeg(bmp, path, 92);
                else bmp.Save(path, ImageFormat.Png);
                return "Disimpan: " + path;
            }
            catch (Exception ex)
            {
                Settings.Log(ex);
                return "Gagal menyimpan: " + ex.Message;
            }
        }

        static void SaveJpeg(Bitmap bmp, string path, long quality)
        {
            foreach (var codec in ImageCodecInfo.GetImageEncoders())
            {
                if (codec.FormatID != ImageFormat.Jpeg.Guid) continue;
                using (var ps = new EncoderParameters(1))
                {
                    ps.Param[0] = new EncoderParameter(Encoder.Quality, quality);
                    bmp.Save(path, codec, ps);
                    return;
                }
            }
            bmp.Save(path, ImageFormat.Jpeg);
        }
    }

    /// <summary>Hidden message-only window: receives global hotkeys and messages from a second app instance.</summary>
    internal sealed class MessageSink : NativeWindow
    {
        public const int WM_APP_SHOW_PANEL = Native.WM_APP + 1;
        public const int WM_APP_EXIT = Native.WM_APP + 2;

        public event Action<int> Hotkey;
        public event Action<int> AppMessage;

        public MessageSink()
        {
            var cp = new CreateParams { Parent = new IntPtr(-3) }; // HWND_MESSAGE
            CreateHandle(cp);
        }

        public void Post(int msg)
        {
            Native.PostMessage(Handle, msg, IntPtr.Zero, IntPtr.Zero);
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == Native.WM_HOTKEY)
            {
                if (Hotkey != null) Hotkey(m.WParam.ToInt32());
                return;
            }
            if (m.Msg == WM_APP_SHOW_PANEL || m.Msg == WM_APP_EXIT)
            {
                if (AppMessage != null) AppMessage(m.Msg);
                return;
            }
            base.WndProc(ref m);
        }
    }

    internal sealed class AppMain : ApplicationContext
    {
        enum HotkeyAction { Overlay, QuickCopy, QuickSave }

        public Settings Settings { get; private set; }
        public readonly List<string> HotkeyStatus = new List<string>();
        public readonly List<string> QuickHotkeyStatus = new List<string>();
        public bool AnyHotkeyRegistered { get; private set; }

        readonly MessageSink sink;
        readonly Dictionary<int, HotkeyAction> hotkeyActions = new Dictionary<int, HotkeyAction>();
        readonly EventWaitHandle showEvent, exitEvent;
        readonly ManualResetEvent stopEvent = new ManualResetEvent(false);
        OverlayForm overlay;
        PanelForm panel;

        public AppMain()
        {
            Settings = Settings.Load();

            sink = new MessageSink();
            sink.Hotkey += OnHotkey;
            sink.AppMessage += OnAppMessage;
            RegisterHotkeys();

            showEvent = new EventWaitHandle(false, EventResetMode.AutoReset, Program.ShowEventName);
            exitEvent = new EventWaitHandle(false, EventResetMode.AutoReset, Program.ExitEventName);
            new Thread(WaitForOtherInstances) { IsBackground = true }.Start();

            if (AnyHotkeyRegistered)
            {
                var lines = new List<string>();
                lines.Add("Incogtino Capture aktif (tidak terlihat saat share screen).");
                if (Settings.Hotkeys.Count > 0)
                    lines.Add("Tekan " + string.Join(" / ", Settings.Hotkeys.ToArray()) + " untuk capture.");
                var quickParts = new List<string>();
                if (Settings.QuickCopyHotkeys.Count > 0)
                    quickParts.Add("Copy: " + string.Join(" / ", Settings.QuickCopyHotkeys.ToArray()));
                if (Settings.QuickSaveHotkeys.Count > 0)
                    quickParts.Add("Simpan: " + string.Join(" / ", Settings.QuickSaveHotkeys.ToArray()));
                if (quickParts.Count > 0)
                    lines.Add("Quick capture (tanpa overlay): " + string.Join("  |  ", quickParts.ToArray()) + ".");
                lines.Add("Jalankan IncogtinoCapture.exe lagi untuk membuka panel.");

                string msg = string.Join("\n", lines.ToArray());
                if (UsesPrintScreen && Settings.PrintScreenOpensSnipping)
                    msg += "\n\nPerhatian: PrintScreen masih dipakai Snipping Tool. Matikan lewat panel.";
                Toast.ShowMessage(msg, 6000);
            }
            else
            {
                ShowPanel();
            }
        }

        public bool UsesPrintScreen
        {
            get
            {
                var groups = new[] { Settings.Hotkeys, Settings.QuickCopyHotkeys, Settings.QuickSaveHotkeys };
                foreach (var list in groups)
                {
                    foreach (var h in list)
                    {
                        uint mods, vk;
                        if (Settings.TryParseHotkey(h, out mods, out vk) && vk == (uint)Keys.PrintScreen) return true;
                    }
                }
                return false;
            }
        }

        void OnHotkey(int id)
        {
            HotkeyAction action;
            if (!hotkeyActions.TryGetValue(id, out action)) return;
            switch (action)
            {
                case HotkeyAction.Overlay: StartCapture(); break;
                case HotkeyAction.QuickCopy: QuickCapture(false); break;
                case HotkeyAction.QuickSave: QuickCapture(true); break;
            }
        }

        void WaitForOtherInstances()
        {
            var handles = new WaitHandle[] { showEvent, exitEvent, stopEvent };
            while (true)
            {
                int i = WaitHandle.WaitAny(handles);
                if (i == 0) sink.Post(MessageSink.WM_APP_SHOW_PANEL);
                else if (i == 1) sink.Post(MessageSink.WM_APP_EXIT);
                else return;
            }
        }

        void OnAppMessage(int msg)
        {
            if (msg == MessageSink.WM_APP_SHOW_PANEL) ShowPanel();
            else if (msg == MessageSink.WM_APP_EXIT) Exit();
        }

        public void RegisterHotkeys()
        {
            foreach (var id in hotkeyActions.Keys) Native.UnregisterHotKey(sink.Handle, id);
            hotkeyActions.Clear();
            HotkeyStatus.Clear();
            QuickHotkeyStatus.Clear();
            AnyHotkeyRegistered = false;

            int nextId = 1;
            RegisterGroup(Settings.Hotkeys, HotkeyAction.Overlay, HotkeyStatus, null, ref nextId);
            RegisterGroup(Settings.QuickCopyHotkeys, HotkeyAction.QuickCopy, QuickHotkeyStatus, "Quick Copy", ref nextId);
            RegisterGroup(Settings.QuickSaveHotkeys, HotkeyAction.QuickSave, QuickHotkeyStatus, "Quick Save", ref nextId);
        }

        void RegisterGroup(List<string> list, HotkeyAction action, List<string> statusOut, string label, ref int nextId)
        {
            string suffix = label == null ? "" : "  (" + label + ")";
            foreach (var text in list)
            {
                uint mods, vk;
                if (!Settings.TryParseHotkey(text, out mods, out vk))
                {
                    statusOut.Add("✗ " + text + suffix + "  (format tidak dikenali)");
                    continue;
                }
                int id = nextId++;
                if (Native.RegisterHotKey(sink.Handle, id, mods | Native.MOD_NOREPEAT, vk))
                {
                    hotkeyActions[id] = action;
                    statusOut.Add("✓ " + text + suffix);
                    AnyHotkeyRegistered = true;
                }
                else
                {
                    statusOut.Add("✗ " + text + suffix + "  (sudah dipakai aplikasi lain)");
                }
            }
        }

        public void ReloadSettings()
        {
            Settings = Settings.Load();
            RegisterHotkeys();
        }

        public void QuickCapture(bool save)
        {
            if (overlay != null) return;
            try
            {
                var bounds = Screen.FromPoint(Cursor.Position).Bounds;
                using (var surf = NativeSurface.CaptureScreen(bounds))
                using (var bmp = surf.ToBitmap(new Rectangle(0, 0, bounds.Width, bounds.Height), PixelFormat.Format32bppRgb))
                {
                    string msg = save ? CaptureOutput.SaveToFolder(bmp, Settings) : CaptureOutput.CopyToClipboard(bmp);
                    Toast.ShowMessage(msg);
                }
            }
            catch (Exception ex)
            {
                Settings.Log(ex);
                Toast.ShowMessage("Capture gagal: " + ex.Message, 5000);
            }
        }

        public void StartCapture()
        {
            if (overlay != null)
            {
                overlay.Activate();
                return;
            }
            if (panel != null) panel.Close();

            NativeSurface shot = null;
            try
            {
                var vs = SystemInformation.VirtualScreen;
                shot = NativeSurface.CaptureScreen(vs);

                overlay = new OverlayForm(shot, vs, Settings);
                shot = null;
                overlay.FormClosed += delegate
                {
                    string msg = overlay.ResultMessage;
                    overlay = null;
                    if (msg != null) Toast.ShowMessage(msg);
                };
                overlay.Show();
            }
            catch (Exception ex)
            {
                if (shot != null) shot.Dispose();
                if (overlay != null)
                {
                    try { overlay.Dispose(); } catch { }
                    overlay = null;
                }
                Settings.Log(ex);
                Toast.ShowMessage("Capture gagal: " + ex.Message, 5000);
            }
        }

        public void ShowPanel()
        {
            if (overlay != null) return;
            if (panel == null || panel.IsDisposed)
            {
                panel = new PanelForm(this);
                panel.FormClosed += delegate { panel = null; };
            }
            panel.Show();
            panel.Activate();
            Native.SetForegroundWindow(panel.Handle);
        }

        public void Exit()
        {
            if (overlay != null) overlay.Close();
            if (panel != null) panel.Close();
            foreach (var id in hotkeyActions.Keys) Native.UnregisterHotKey(sink.Handle, id);
            stopEvent.Set();
            ExitThread();
        }
    }
}
