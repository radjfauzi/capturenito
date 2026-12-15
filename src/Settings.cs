using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Windows.Forms;
using Microsoft.Win32;

namespace Incogtino
{
    internal sealed class Settings
    {
        public static readonly string Dir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "IncogtinoCapture");
        public static readonly string FilePath = Path.Combine(Dir, "settings.ini");

        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        const string RunValue = "IncogtinoCapture";

        public List<string> Hotkeys = new List<string> { "PrintScreen", "Ctrl+Alt+X" };
        public List<string> QuickCopyHotkeys = new List<string> { "Ctrl+Alt+C" };
        public List<string> QuickSaveHotkeys = new List<string> { "Ctrl+Alt+S" };
        public string SaveFolder = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "Incogtino");
        public string ImageFormat = "png";

        public bool IsJpeg { get { return ImageFormat == "jpg" || ImageFormat == "jpeg"; } }

        static void ParseHotkeyList(string val, List<string> target)
        {
            target.Clear();
            foreach (var h in val.Split(','))
                if (h.Trim().Length > 0) target.Add(h.Trim());
        }

        public static Settings Load()
        {
            var s = new Settings();
            if (!File.Exists(FilePath))
            {
                try { s.Save(); } catch { }
                return s;
            }

            bool hasQuickCopy = false, hasQuickSave = false;
            foreach (var raw in File.ReadAllLines(FilePath))
            {
                var line = raw.Trim();
                if (line.Length == 0 || line.StartsWith(";") || line.StartsWith("#")) continue;
                int eq = line.IndexOf('=');
                if (eq <= 0) continue;
                var key = line.Substring(0, eq).Trim().ToLowerInvariant();
                var val = line.Substring(eq + 1).Trim();

                if (key == "hotkeys")
                {
                    ParseHotkeyList(val, s.Hotkeys);
                }
                else if (key == "quickcopyhotkeys")
                {
                    ParseHotkeyList(val, s.QuickCopyHotkeys);
                    hasQuickCopy = true;
                }
                else if (key == "quicksavehotkeys")
                {
                    ParseHotkeyList(val, s.QuickSaveHotkeys);
                    hasQuickSave = true;
                }
                else if (key == "savefolder" && val.Length > 0)
                {
                    s.SaveFolder = Environment.ExpandEnvironmentVariables(val);
                }
                else if (key == "imageformat" && val.Length > 0)
                {
                    s.ImageFormat = val.ToLowerInvariant().TrimStart('.');
                }
            }

            if (!hasQuickCopy || !hasQuickSave)
            {
                try
                {
                    string existing = File.ReadAllText(FilePath, Encoding.UTF8);
                    var sb = new StringBuilder();
                    if (existing.Length > 0 && !existing.EndsWith("\n")) sb.AppendLine();
                    if (!hasQuickCopy)
                    {
                        sb.AppendLine("; Quick capture (tanpa overlay): langsung salin layar aktif ke clipboard");
                        sb.AppendLine("QuickCopyHotkeys=" + string.Join(", ", s.QuickCopyHotkeys.ToArray()));
                    }
                    if (!hasQuickSave)
                    {
                        sb.AppendLine("; Quick capture (tanpa overlay): langsung simpan layar aktif ke folder");
                        sb.AppendLine("QuickSaveHotkeys=" + string.Join(", ", s.QuickSaveHotkeys.ToArray()));
                    }
                    File.AppendAllText(FilePath, sb.ToString(), Encoding.UTF8);
                }
                catch { }
            }

            return s;
        }

        public void Save()
        {
            Directory.CreateDirectory(Dir);
            var sb = new StringBuilder();
            sb.AppendLine("; Incogtino Capture settings");
            sb.AppendLine("; Setelah diubah, buka panel (jalankan IncogtinoCapture.exe lagi) lalu klik \"Muat ulang pengaturan\".");
            sb.AppendLine(";");
            sb.AppendLine("; Hotkeys: pisahkan dengan koma. Modifier: Ctrl, Alt, Shift, Win. Contoh: PrintScreen, Ctrl+Alt+X, Ctrl+Shift+F1");
            sb.AppendLine("Hotkeys=" + string.Join(", ", Hotkeys.ToArray()));
            sb.AppendLine("; Quick capture (tanpa overlay): langsung salin layar aktif ke clipboard (kosongkan untuk menonaktifkan)");
            sb.AppendLine("QuickCopyHotkeys=" + string.Join(", ", QuickCopyHotkeys.ToArray()));
            sb.AppendLine("; Quick capture (tanpa overlay): langsung simpan layar aktif ke folder (kosongkan untuk menonaktifkan)");
            sb.AppendLine("QuickSaveHotkeys=" + string.Join(", ", QuickSaveHotkeys.ToArray()));
            sb.AppendLine("; Folder tujuan Ctrl+S");
            sb.AppendLine("SaveFolder=" + SaveFolder);
            sb.AppendLine("; png atau jpg");
            sb.AppendLine("ImageFormat=" + ImageFormat);
            File.WriteAllText(FilePath, sb.ToString(), Encoding.UTF8);
        }

        public static bool TryParseHotkey(string text, out uint mods, out uint vk)
        {
            mods = 0;
            vk = 0;
            var parts = text.Split('+');
            for (int i = 0; i < parts.Length; i++)
            {
                var p = parts[i].Trim().ToLowerInvariant();
                if (p.Length == 0) return false;
                bool last = i == parts.Length - 1;
                if (!last)
                {
                    if (p == "ctrl" || p == "control") mods |= Native.MOD_CONTROL;
                    else if (p == "alt") mods |= Native.MOD_ALT;
                    else if (p == "shift") mods |= Native.MOD_SHIFT;
                    else if (p == "win" || p == "windows") mods |= Native.MOD_WIN;
                    else return false;
                    continue;
                }

                Keys key;
                if (p == "printscreen" || p == "prtscn" || p == "prtsc" || p == "print") key = Keys.PrintScreen;
                else if (p.Length == 1 && char.IsDigit(p[0])) key = Keys.D0 + (p[0] - '0');
                else if (!Enum.TryParse(p, true, out key)) return false;

                if (key == Keys.ControlKey || key == Keys.ShiftKey || key == Keys.Menu || key == Keys.LWin || key == Keys.RWin)
                    return false;
                vk = (uint)key;
            }
            return vk != 0;
        }

        public static bool RunAtStartup
        {
            get
            {
                using (var k = Registry.CurrentUser.OpenSubKey(RunKey))
                    return k != null && k.GetValue(RunValue) != null;
            }
            set
            {
                using (var k = Registry.CurrentUser.CreateSubKey(RunKey))
                {
                    if (value) k.SetValue(RunValue, "\"" + Application.ExecutablePath + "\"");
                    else k.DeleteValue(RunValue, false);
                }
            }
        }

        /// <summary>Windows 11 "Use the Print screen key to open screen capture" (Snipping Tool steals PrtScn).</summary>
        public static bool PrintScreenOpensSnipping
        {
            get
            {
                using (var k = Registry.CurrentUser.OpenSubKey(@"Control Panel\Keyboard"))
                {
                    object v = k == null ? null : k.GetValue("PrintScreenKeyForSnippingEnabled");
                    if (v == null) return Environment.OSVersion.Version.Build >= 22000; // default on in Windows 11
                    return Convert.ToInt32(v) != 0;
                }
            }
            set
            {
                using (var k = Registry.CurrentUser.CreateSubKey(@"Control Panel\Keyboard"))
                    k.SetValue("PrintScreenKeyForSnippingEnabled", value ? 1 : 0, RegistryValueKind.DWord);
            }
        }

        public static void Log(Exception ex)
        {
            try
            {
                Directory.CreateDirectory(Dir);
                File.AppendAllText(Path.Combine(Dir, "error.log"),
                    DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  " + ex + Environment.NewLine + Environment.NewLine);
            }
            catch { }
        }
    }
}
