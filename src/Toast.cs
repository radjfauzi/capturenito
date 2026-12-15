using System;
using System.Drawing;
using System.Windows.Forms;

namespace Capturenito
{
    /// <summary>Small notification in the bottom-right corner. Invisible to screen capture.</summary>
    internal sealed class Toast : Form
    {
        static Toast current;

        readonly string message;
        readonly Font font;
        readonly Timer timer;
        readonly int pad;

        public static void ShowMessage(string message, int milliseconds = 2500)
        {
            if (current != null && !current.IsDisposed) current.Close();
            current = new Toast(message, milliseconds);
            current.Show();
        }

        Toast(string message, int milliseconds)
        {
            this.message = message;
            float s = Native.UiScale;
            pad = (int)(14 * s);
            font = new Font("Segoe UI", 10f);

            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            BackColor = Color.FromArgb(32, 32, 32);
            ForeColor = Color.White;
            Opacity = 0.96;
            DoubleBuffered = true;
            Cursor = Cursors.Default;

            var text = TextRenderer.MeasureText(message, font, new Size((int)(360 * s), 0),
                TextFormatFlags.WordBreak);
            ClientSize = new Size(text.Width + pad * 2, text.Height + pad * 2);

            var area = Screen.FromPoint(Cursor.Position).WorkingArea;
            int margin = (int)(16 * s);
            Location = new Point(area.Right - Width - margin, area.Bottom - Height - margin);

            timer = new Timer { Interval = milliseconds };
            timer.Tick += delegate { Close(); };
            timer.Start();
            Click += delegate { Close(); };
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.ExStyle |= Native.WS_EX_TOOLWINDOW | Native.WS_EX_NOACTIVATE | Native.WS_EX_TOPMOST;
                return cp;
            }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Native.HideFromCapture(Handle);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var r = new Rectangle(pad, pad, ClientSize.Width - pad * 2, ClientSize.Height - pad * 2);
            TextRenderer.DrawText(e.Graphics, message, font, r, ForeColor, TextFormatFlags.WordBreak);
            using (var p = new Pen(Color.FromArgb(70, 70, 70)))
                e.Graphics.DrawRectangle(p, 0, 0, ClientSize.Width - 1, ClientSize.Height - 1);
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            timer.Dispose();
            font.Dispose();
            if (current == this) current = null;
            base.OnFormClosed(e);
        }
    }
}
