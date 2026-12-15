using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace Capturenito
{
    internal static class Native
    {
        public const uint WDA_MONITOR = 0x01;
        public const uint WDA_EXCLUDEFROMCAPTURE = 0x11;

        public const int WS_EX_TOPMOST = 0x00000008;
        public const int WS_EX_TOOLWINDOW = 0x00000080;
        public const int WS_EX_NOACTIVATE = 0x08000000;

        public const int WM_HOTKEY = 0x0312;
        public const int WM_APP = 0x8000;

        public const uint MOD_ALT = 0x1;
        public const uint MOD_CONTROL = 0x2;
        public const uint MOD_SHIFT = 0x4;
        public const uint MOD_WIN = 0x8;
        public const uint MOD_NOREPEAT = 0x4000;

        public const int SRCCOPY = 0x00CC0020;
        public const int DWMWA_TRANSITIONS_FORCEDISABLED = 3;
        public const int DWMWA_CLOAK = 13;

        [StructLayout(LayoutKind.Sequential)]
        public struct BLENDFUNCTION
        {
            public byte BlendOp;
            public byte BlendFlags;
            public byte SourceConstantAlpha;
            public byte AlphaFormat;
        }

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool SetWindowDisplayAffinity(IntPtr hWnd, uint dwAffinity);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

        [DllImport("user32.dll")]
        public static extern bool UnregisterHotKey(IntPtr hWnd, int id);

        [DllImport("user32.dll")]
        public static extern bool SetForegroundWindow(IntPtr hWnd);

        [DllImport("user32.dll")]
        public static extern bool PostMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll")]
        public static extern bool SetProcessDpiAwarenessContext(IntPtr value);

        [DllImport("user32.dll")]
        public static extern IntPtr GetDC(IntPtr hWnd);

        [DllImport("user32.dll")]
        public static extern int ReleaseDC(IntPtr hWnd, IntPtr hDC);

        [DllImport("gdi32.dll")]
        public static extern IntPtr CreateCompatibleDC(IntPtr hdc);

        [DllImport("gdi32.dll")]
        public static extern IntPtr CreateCompatibleBitmap(IntPtr hdc, int nWidth, int nHeight);

        [DllImport("gdi32.dll")]
        public static extern IntPtr SelectObject(IntPtr hdc, IntPtr hgdiobj);

        [DllImport("gdi32.dll")]
        public static extern bool BitBlt(IntPtr hdcDest, int nXDest, int nYDest, int nWidth, int nHeight,
            IntPtr hdcSrc, int nXSrc, int nYSrc, int dwRop);

        [DllImport("gdi32.dll")]
        public static extern bool DeleteObject(IntPtr hObject);

        [DllImport("gdi32.dll")]
        public static extern bool DeleteDC(IntPtr hdc);

        [DllImport("gdi32.dll")]
        public static extern uint SetPixel(IntPtr hdc, int X, int Y, uint crColor);

        [DllImport("msimg32.dll")]
        public static extern bool AlphaBlend(IntPtr hdcDest, int xoriginDest, int yoriginDest, int wDest, int hDest,
            IntPtr hdcSrc, int xoriginSrc, int yoriginSrc, int wSrc, int hSrc, BLENDFUNCTION ftn);

        [DllImport("dwmapi.dll")]
        public static extern int DwmSetWindowAttribute(IntPtr hwnd, int dwAttribute, ref int pvAttribute, int cbAttribute);

        /// <summary>
        /// Removes the window from every screen capture (Teams, Zoom, Meet, OBS, Game Bar, Snipping Tool...).
        /// Must be called before the window becomes visible so it never shows up in a single captured frame.
        /// Falls back to WDA_MONITOR (window captured as a black box) on Windows builds older than 2004.
        /// </summary>
        public static bool HideFromCapture(IntPtr hwnd)
        {
#if VISIBLE_FOR_TESTING
            return true; // test builds only: lets automated screenshots see the UI
#endif
            if (SetWindowDisplayAffinity(hwnd, WDA_EXCLUDEFROMCAPTURE)) return true;
            SetWindowDisplayAffinity(hwnd, WDA_MONITOR);
            return false;
        }

        public static void DisableTransitions(IntPtr hwnd)
        {
            try
            {
                int v = 1;
                DwmSetWindowAttribute(hwnd, DWMWA_TRANSITIONS_FORCEDISABLED, ref v, sizeof(int));
            }
            catch { }
        }

        public static void SetCloaked(IntPtr hwnd, bool cloaked)
        {
            try
            {
                int v = cloaked ? 1 : 0;
                DwmSetWindowAttribute(hwnd, DWMWA_CLOAK, ref v, sizeof(int));
            }
            catch { }
        }

        public static float UiScale
        {
            get
            {
                using (var g = Graphics.FromHwnd(IntPtr.Zero)) return g.DpiX / 96f;
            }
        }
    }

    /// <summary>Native GDI device-dependent bitmap + memory DC for fast BitBlt capture and rendering.</summary>
    internal sealed class NativeSurface : IDisposable
    {
        public IntPtr DC { get; private set; }
        public int Width { get; private set; }
        public int Height { get; private set; }

        IntPtr bmp, oldBmp;

        NativeSurface(IntPtr dc, IntPtr bmp, IntPtr oldBmp, int width, int height)
        {
            DC = dc;
            this.bmp = bmp;
            this.oldBmp = oldBmp;
            Width = width;
            Height = height;
        }

        public static NativeSurface CreateCompatible(int width, int height)
        {
            IntPtr scrDC = Native.GetDC(IntPtr.Zero);
            try
            {
                IntPtr dc = Native.CreateCompatibleDC(scrDC);
                IntPtr bmp = Native.CreateCompatibleBitmap(scrDC, width, height);
                IntPtr old = Native.SelectObject(dc, bmp);
                return new NativeSurface(dc, bmp, old, width, height);
            }
            finally
            {
                Native.ReleaseDC(IntPtr.Zero, scrDC);
            }
        }

        public static NativeSurface CaptureScreen(Rectangle rect)
        {
            IntPtr scrDC = Native.GetDC(IntPtr.Zero);
            try
            {
                IntPtr dc = Native.CreateCompatibleDC(scrDC);
                IntPtr bmp = Native.CreateCompatibleBitmap(scrDC, rect.Width, rect.Height);
                IntPtr old = Native.SelectObject(dc, bmp);
                Native.BitBlt(dc, 0, 0, rect.Width, rect.Height, scrDC, rect.X, rect.Y, Native.SRCCOPY);
                return new NativeSurface(dc, bmp, old, rect.Width, rect.Height);
            }
            finally
            {
                Native.ReleaseDC(IntPtr.Zero, scrDC);
            }
        }

        public static NativeSurface CreateDimmedCopy(NativeSurface src, byte alpha)
        {
            var dst = CreateCompatible(src.Width, src.Height);
            Native.BitBlt(dst.DC, 0, 0, src.Width, src.Height, src.DC, 0, 0, Native.SRCCOPY);
            using (var px = CreateCompatible(1, 1))
            {
                Native.SetPixel(px.DC, 0, 0, 0);
                var bf = new Native.BLENDFUNCTION
                {
                    BlendOp = 0,
                    BlendFlags = 0,
                    SourceConstantAlpha = alpha,
                    AlphaFormat = 0
                };
                Native.AlphaBlend(dst.DC, 0, 0, src.Width, src.Height, px.DC, 0, 0, 1, 1, bf);
            }
            return dst;
        }

        public Bitmap ToBitmap(Rectangle srcRect, PixelFormat format)
        {
            var b = new Bitmap(srcRect.Width, srcRect.Height, format);
            using (var g = Graphics.FromImage(b))
            {
                IntPtr dstDC = g.GetHdc();
                try
                {
                    Native.BitBlt(dstDC, 0, 0, srcRect.Width, srcRect.Height,
                        DC, srcRect.X, srcRect.Y, Native.SRCCOPY);
                }
                finally
                {
                    g.ReleaseHdc(dstDC);
                }
            }
            return b;
        }

        public void Dispose()
        {
            if (DC == IntPtr.Zero) return;
            if (oldBmp != IntPtr.Zero) Native.SelectObject(DC, oldBmp);
            if (bmp != IntPtr.Zero) Native.DeleteObject(bmp);
            Native.DeleteDC(DC);
            DC = IntPtr.Zero;
            bmp = IntPtr.Zero;
            oldBmp = IntPtr.Zero;
        }
    }
}
