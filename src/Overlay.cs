using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Windows.Forms;

namespace Incogtino
{
    internal enum Tool { None, Pen, Line, Arrow, Rect, Marker, Text }

    internal sealed class Shape
    {
        public static readonly StringFormat TextFormat = CreateTextFormat();

        public Tool Kind;
        public Color Color;
        public float Width;
        public readonly List<Point> Points = new List<Point>();
        public Point A, B;
        public string Text = "";
        public Font Font;

        static StringFormat CreateTextFormat()
        {
            var f = (StringFormat)StringFormat.GenericTypographic.Clone();
            f.FormatFlags |= StringFormatFlags.MeasureTrailingSpaces;
            return f;
        }

        public bool IsMeaningful
        {
            get
            {
                switch (Kind)
                {
                    case Tool.Pen:
                    case Tool.Marker: return Points.Count > 0;
                    case Tool.Text: return Text.Trim().Length > 0;
                    default: return Math.Abs(A.X - B.X) + Math.Abs(A.Y - B.Y) >= 3;
                }
            }
        }

        public void Draw(Graphics g)
        {
            switch (Kind)
            {
                case Tool.Pen:
                case Tool.Marker:
                    {
                        var c = Kind == Tool.Marker ? Color.FromArgb(110, Color) : Color;
                        if (Points.Count == 1)
                        {
                            using (var b = new SolidBrush(c))
                                g.FillEllipse(b, Points[0].X - Width / 2f, Points[0].Y - Width / 2f, Width, Width);
                        }
                        else if (Points.Count > 1)
                        {
                            using (var p = new Pen(c, Width))
                            {
                                p.StartCap = LineCap.Round;
                                p.EndCap = LineCap.Round;
                                p.LineJoin = LineJoin.Round;
                                g.DrawLines(p, Points.ToArray());
                            }
                        }
                        break;
                    }
                case Tool.Line:
                    using (var p = new Pen(Color, Width))
                    {
                        p.StartCap = LineCap.Round;
                        p.EndCap = LineCap.Round;
                        g.DrawLine(p, A, B);
                    }
                    break;
                case Tool.Arrow:
                    if (A == B) break;
                    using (var cap = new AdjustableArrowCap(4f, 4f, true))
                    using (var p = new Pen(Color, Width))
                    {
                        p.StartCap = LineCap.Round;
                        p.CustomEndCap = cap;
                        g.DrawLine(p, A, B);
                    }
                    break;
                case Tool.Rect:
                    using (var p = new Pen(Color, Width))
                    {
                        p.LineJoin = LineJoin.Miter;
                        g.DrawRectangle(p, Geo.FromPoints(A, B));
                    }
                    break;
                case Tool.Text:
                    if (Text.Length == 0) break;
                    using (var b = new SolidBrush(Color))
                        g.DrawString(Text, Font, b, A, TextFormat);
                    break;
            }
        }

        /// <summary>Text box bounds and caret position, used while the text is being typed.</summary>
        public Rectangle TextBox(Graphics g, out Point caretTop, out int lineHeight)
        {
            var lines = Text.Split('\n');
            lineHeight = (int)Math.Ceiling(Font.GetHeight(g));
            float maxW = 0, lastW = 0;
            for (int i = 0; i < lines.Length; i++)
            {
                float w = lines[i].Length == 0 ? 0 : g.MeasureString(lines[i], Font, PointF.Empty, TextFormat).Width;
                if (w > maxW) maxW = w;
                if (i == lines.Length - 1) lastW = w;
            }
            caretTop = new Point(A.X + (int)Math.Ceiling(lastW) + 1, A.Y + (lines.Length - 1) * lineHeight);
            return new Rectangle(A.X, A.Y, (int)Math.Ceiling(maxW) + 3, lines.Length * lineHeight);
        }
    }

    internal static class Geo
    {
        public static Rectangle FromPoints(Point a, Point b)
        {
            return Rectangle.FromLTRB(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y), Math.Max(a.X, b.X), Math.Max(a.Y, b.Y));
        }

        public static GraphicsPath RoundRect(Rectangle r, int radius)
        {
            var path = new GraphicsPath();
            int d = radius * 2;
            path.AddArc(r.Left, r.Top, d, d, 180, 90);
            path.AddArc(r.Right - d, r.Top, d, d, 270, 90);
            path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            path.AddArc(r.Left, r.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }
    }

    internal sealed class ToolbarButton
    {
        public string Id;
        public int Group;          // 0 = tools (vertical), 1 = actions (horizontal), 2 = color palette
        public Tool Tool;
        public Color Swatch;
        public string Glyph;       // Segoe MDL2 Assets glyph, null = drawn by hand
        public string Tip;
        public Rectangle Bounds;

        public string Key { get { return Id + "/" + Tool + "/" + Swatch.ToArgb(); } }
    }

    /// <summary>
    /// Full-screen frozen screenshot where the user selects an area and annotates it (Lightshot style).
    /// The whole window is excluded from screen capture, so meeting participants never see it.
    /// </summary>
    internal sealed class OverlayForm : Form
    {
        enum DragMode { None, Creating, Moving, Resizing, Drawing }

        static readonly Color[] Palette =
        {
            Color.FromArgb(255, 59, 48), Color.FromArgb(255, 149, 0), Color.FromArgb(255, 214, 10),
            Color.FromArgb(52, 199, 89), Color.FromArgb(0, 122, 255), Color.FromArgb(175, 82, 222),
            Color.Black, Color.White
        };

        const string HintText = "Drag untuk memilih area   •   Ctrl+A: layar penuh   •   Esc: batal";

        readonly NativeSurface shot, dim, back;
        readonly Rectangle virtualScreen;   // screen coordinates of the whole desktop
        readonly Rectangle full;            // same area in client coordinates
        readonly Settings settings;
        readonly float s;
        readonly Font iconFont, labelFont, textFont;
        readonly StringFormat sfCenter;
        readonly SolidBrush brWhite, brDarkText, brDarkBg, brTipBg, brToolbarBg, brBtnHover, brBtnActive, brHandleActive, brCueDark;
        readonly Pen penBlack, penWhiteDash, penHandleBorder, penActiveHandleBorder, penToolbarBorder, penIcon, penSwatchOutline;
        readonly Rectangle hintMonitor, hintRect;

        Rectangle sel, prevSel;
        bool hasSel, prevHasSel;
        DragMode drag = DragMode.None;
        int dragHandle = -1;
        Point dragStart;
        Rectangle selStart;

        Tool tool = Tool.None;
        Color color = Palette[0];
        readonly List<Shape> shapes = new List<Shape>();
        Shape current, editing;
        bool paletteOpen;
        readonly List<ToolbarButton> buttons = new List<ToolbarButton>();
        ToolbarButton hoverButton;
        string hoverKey;
        int hoverHandle = -1;
        Point mousePos;
        bool hasMouse;
        string sizeLabelText;
        Rectangle sizeLabelRect;
        Rectangle toolbarBounds;
        Rectangle hoverTipRect;
        bool cloaked;

        /// <summary>Message to show after the overlay closes (null = nothing to report).</summary>
        public string ResultMessage { get; private set; }

        public OverlayForm(NativeSurface shot, Rectangle virtualScreen, Settings settings)
        {
            this.shot = shot;
            this.virtualScreen = virtualScreen;
            this.settings = settings;
            full = new Rectangle(0, 0, virtualScreen.Width, virtualScreen.Height);
            s = Native.UiScale;

            iconFont = new Font("Segoe MDL2 Assets", 16 * s, GraphicsUnit.Pixel);
            labelFont = new Font("Segoe UI", 12 * s, GraphicsUnit.Pixel);
            textFont = new Font("Segoe UI", 20 * s, FontStyle.Bold, GraphicsUnit.Pixel);
            sfCenter = new StringFormat
            {
                Alignment = StringAlignment.Center,
                LineAlignment = StringAlignment.Center,
                FormatFlags = StringFormatFlags.NoWrap
            };

            brWhite = new SolidBrush(Color.White);
            brDarkText = new SolidBrush(Color.FromArgb(40, 40, 40));
            brDarkBg = new SolidBrush(Color.FromArgb(200, 20, 20, 20));
            brTipBg = new SolidBrush(Color.FromArgb(230, 20, 20, 20));
            brToolbarBg = new SolidBrush(Color.FromArgb(246, 246, 246));
            brBtnHover = new SolidBrush(Color.FromArgb(226, 226, 226));
            brBtnActive = new SolidBrush(Color.FromArgb(200, 222, 255));
            brHandleActive = new SolidBrush(Color.FromArgb(0, 122, 255));
            brCueDark = new SolidBrush(Color.FromArgb(180, 0, 0, 0));

            penBlack = new Pen(Color.Black);
            penWhiteDash = new Pen(Color.White) { DashStyle = DashStyle.Dash };
            penHandleBorder = new Pen(Color.FromArgb(60, 60, 60));
            penActiveHandleBorder = new Pen(Color.White);
            penToolbarBorder = new Pen(Color.FromArgb(170, 170, 170));
            penIcon = new Pen(Color.FromArgb(40, 40, 40), Math.Max(1.5f, 2f * s));
            penSwatchOutline = new Pen(Color.FromArgb(120, 120, 120));

            dim = NativeSurface.CreateDimmedCopy(shot, 140);
            back = NativeSurface.CreateCompatible(shot.Width, shot.Height);

            hintMonitor = MonitorOf(new Rectangle(ToClient(Cursor.Position), new Size(1, 1)));
            var hintSize = MeasureTextGdi(HintText, labelFont);
            int hintPad = (int)(12 * s);
            hintRect = new Rectangle(
                hintMonitor.Left + (hintMonitor.Width - hintSize.Width) / 2 - hintPad,
                hintMonitor.Top + (hintMonitor.Height - hintSize.Height) / 2 - hintPad,
                hintSize.Width + hintPad * 2, hintSize.Height + hintPad * 2);

            AutoScaleMode = AutoScaleMode.None;
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            ShowInTaskbar = false;
            TopMost = true;
            KeyPreview = true;
            Cursor = Cursors.Default;
            BackColor = Color.Black;
            Text = "Incogtino Capture";
            DoubleBuffered = false;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.Opaque, true);
            Bounds = virtualScreen;
            mousePos = ToClient(Cursor.Position);
            hasMouse = full.Contains(mousePos);
        }

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.X = virtualScreen.X;
                cp.Y = virtualScreen.Y;
                cp.Width = virtualScreen.Width;
                cp.Height = virtualScreen.Height;
                cp.ExStyle |= Native.WS_EX_TOOLWINDOW;
                return cp;
            }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Native.HideFromCapture(Handle);
            Native.DisableTransitions(Handle);
            Native.SetCloaked(Handle, true);
            cloaked = true;
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            try
            {
                if (Bounds != virtualScreen) Bounds = virtualScreen;
                mousePos = ToClient(Cursor.Position);
                hasMouse = full.Contains(mousePos);
                Invalidate();
                Update();
            }
            finally
            {
                if (cloaked)
                {
                    Native.SetCloaked(Handle, false);
                    cloaked = false;
                }
            }
            Activate();
            Native.SetForegroundWindow(Handle);
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            if (cloaked && IsHandleCreated)
            {
                Native.SetCloaked(Handle, false);
                cloaked = false;
            }
            base.OnFormClosed(e);
            shot.Dispose();
            dim.Dispose();
            back.Dispose();
            iconFont.Dispose();
            labelFont.Dispose();
            textFont.Dispose();
            sfCenter.Dispose();
            brWhite.Dispose();
            brDarkText.Dispose();
            brDarkBg.Dispose();
            brTipBg.Dispose();
            brToolbarBg.Dispose();
            brBtnHover.Dispose();
            brBtnActive.Dispose();
            brHandleActive.Dispose();
            brCueDark.Dispose();
            penBlack.Dispose();
            penWhiteDash.Dispose();
            penHandleBorder.Dispose();
            penActiveHandleBorder.Dispose();
            penToolbarBorder.Dispose();
            penIcon.Dispose();
            penSwatchOutline.Dispose();
        }

        Point ToClient(Point screen)
        {
            return new Point(screen.X - virtualScreen.X, screen.Y - virtualScreen.Y);
        }

        Rectangle MonitorOf(Rectangle clientRect)
        {
            var r = clientRect;
            r.Offset(virtualScreen.Location);
            var m = Screen.FromRectangle(r).Bounds;
            m.Offset(-virtualScreen.X, -virtualScreen.Y);
            return m;
        }

        Size MeasureTextGdi(string text, Font font)
        {
            using (var g = Graphics.FromHdc(back.DC))
            {
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                var sz = g.MeasureString(text, font);
                return new Size((int)Math.Ceiling(sz.Width) + 4, (int)Math.Ceiling(sz.Height));
            }
        }

        int HandlePad()
        {
            return Math.Max(5, (int)(7 * s)) + 4;
        }

        Rectangle CursorDirtyRect(Point p)
        {
            int pad = (int)Math.Ceiling(26 * s);
            return new Rectangle(p.X - pad, p.Y - pad, pad * 2, pad * 2);
        }

        Rectangle SelectionVisualBounds(Point cursorPt)
        {
            Rectangle r = CursorDirtyRect(cursorPt);
            if (hasSel)
            {
                r = Rectangle.Union(r, Rectangle.Inflate(sel, HandlePad(), HandlePad()));
                if (!sizeLabelRect.IsEmpty) r = Rectangle.Union(r, sizeLabelRect);
            }
            return r;
        }

        Rectangle HandleRectForIndex(int idx)
        {
            if (idx < 0 || !hasSel) return Rectangle.Empty;
            var pts = HandlePoints();
            if (idx >= pts.Length) return Rectangle.Empty;
            int pad = HandlePad();
            return new Rectangle(pts[idx].X - pad, pts[idx].Y - pad, pad * 2, pad * 2);
        }

        void UpdateSelectionMetrics()
        {
            if (!hasSel)
            {
                sizeLabelText = null;
                sizeLabelRect = Rectangle.Empty;
                return;
            }
            sizeLabelText = string.Format("{0} × {1}", sel.Width, sel.Height);
            var size = MeasureTextGdi(sizeLabelText, labelFont);
            int pad = (int)(5 * s);
            var mon = MonitorOf(sel);
            var r = new Rectangle(sel.Left, sel.Top - size.Height - pad * 2 - (int)(4 * s),
                size.Width + pad * 2, size.Height + pad);
            if (r.Top < mon.Top) r.Y = sel.Top + (int)(4 * s);
            if (r.Left < mon.Left) r.X = mon.Left;
            sizeLabelRect = r;
        }

        void UpdateHoverTip()
        {
            if (hoverButton == null || hoverButton.Tip == null)
            {
                hoverTipRect = Rectangle.Empty;
                return;
            }
            var size = MeasureTextGdi(hoverButton.Tip, labelFont);
            int pad = (int)(5 * s), gap = (int)(6 * s);
            var mon = MonitorOf(hoverButton.Bounds);
            var r = new Rectangle(0, 0, size.Width + pad * 2, size.Height + pad);
            if (hoverButton.Group == 0)
            {
                r.X = hoverButton.Bounds.Right + gap;
                if (r.Right > mon.Right) r.X = hoverButton.Bounds.Left - gap - r.Width;
                r.Y = hoverButton.Bounds.Top + (hoverButton.Bounds.Height - r.Height) / 2;
            }
            else
            {
                r.X = Math.Max(mon.Left, Math.Min(hoverButton.Bounds.Left, mon.Right - r.Width));
                r.Y = hoverButton.Bounds.Bottom + gap;
                if (r.Bottom > mon.Bottom) r.Y = hoverButton.Bounds.Top - gap - r.Height;
            }
            hoverTipRect = r;
        }

        void RefreshHoverState()
        {
            if (hasSel)
            {
                hoverButton = HitButton(mousePos);
                hoverKey = hoverButton == null ? null : hoverButton.Key;
                hoverHandle = hoverKey == null ? HitHandle(mousePos) : -1;
            }
            else
            {
                hoverButton = null;
                hoverKey = null;
                hoverHandle = -1;
            }
            UpdateHoverTip();
        }

        // ------------------------------------------------------------------ painting

        protected override void OnPaintBackground(PaintEventArgs e) { }

        protected override void OnPaint(PaintEventArgs e)
        {
            var clip = Rectangle.Intersect(e.ClipRectangle, full);
            if (clip.IsEmpty) return;

            Native.BitBlt(back.DC, clip.X, clip.Y, clip.Width, clip.Height,
                dim.DC, clip.X, clip.Y, Native.SRCCOPY);

            if (hasSel)
            {
                var shotClip = Rectangle.Intersect(sel, clip);
                if (!shotClip.IsEmpty)
                    Native.BitBlt(back.DC, shotClip.X, shotClip.Y, shotClip.Width, shotClip.Height,
                        shot.DC, shotClip.X, shotClip.Y, Native.SRCCOPY);
            }

            using (var g = Graphics.FromHdc(back.DC))
            {
                g.SetClip(clip);
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;

                if (!hasSel)
                {
                    if (drag == DragMode.None && clip.IntersectsWith(hintRect)) DrawHint(g);
                    DrawCursorCue(g);
                }
                else
                {
                    if (shapes.Count > 0 || current != null || editing != null)
                    {
                        var selClip = Rectangle.Intersect(sel, clip);
                        if (!selClip.IsEmpty)
                        {
                            var state = g.Save();
                            g.SetClip(selClip);
                            g.SmoothingMode = SmoothingMode.AntiAlias;
                            foreach (var sh in shapes) sh.Draw(g);
                            if (current != null) current.Draw(g);
                            if (editing != null) DrawEditingText(g);
                            g.Restore(state);
                        }
                    }

                    g.SmoothingMode = SmoothingMode.None;
                    if (clip.IntersectsWith(Rectangle.Inflate(sel, HandlePad(), HandlePad()))) DrawFrame(g);
                    if (!sizeLabelRect.IsEmpty && clip.IntersectsWith(sizeLabelRect)) DrawSizeLabel(g);
                    if (drag == DragMode.None)
                    {
                        if (!toolbarBounds.IsEmpty && clip.IntersectsWith(toolbarBounds)) DrawToolbars(g);
                        if (hoverButton != null && hoverButton.Tip != null &&
                            !hoverTipRect.IsEmpty && clip.IntersectsWith(hoverTipRect)) DrawTip(g);
                    }
                    DrawCursorCue(g);
                }
            }

            IntPtr winDC = e.Graphics.GetHdc();
            try
            {
                Native.BitBlt(winDC, clip.X, clip.Y, clip.Width, clip.Height,
                    back.DC, clip.X, clip.Y, Native.SRCCOPY);
            }
            finally
            {
                e.Graphics.ReleaseHdc(winDC);
            }
        }

        void DrawCursorCue(Graphics g)
        {
            if (!hasMouse) return;
            if (drag == DragMode.None && hasSel && hoverKey != null) return;
            if (drag == DragMode.Resizing || (drag == DragMode.None && hasSel && hoverHandle >= 0)) return;
            if (drag == DragMode.Moving || (drag == DragMode.None && hasSel && sel.Contains(mousePos) && tool == Tool.None)) return;

            g.SmoothingMode = SmoothingMode.None;
            if (drag == DragMode.None && hasSel && sel.Contains(mousePos) && tool == Tool.Text)
            {
                int h = Math.Max(14, (int)Math.Round(18 * s));
                int t = Math.Max(1, (int)Math.Round(s));
                int w = Math.Max(6, (int)Math.Round(7 * s));
                int top = mousePos.Y - h / 2;
                int left = mousePos.X - w / 2;
                int stemX = mousePos.X - t / 2;

                g.FillRectangle(brCueDark, stemX - 1, top - 1, t + 2, h + 2);
                g.FillRectangle(brCueDark, left - 1, top - 1, w + 2, t + 2);
                g.FillRectangle(brCueDark, left - 1, top + h - t - 1, w + 2, t + 2);

                g.FillRectangle(brWhite, stemX, top, t, h);
                g.FillRectangle(brWhite, left, top, w, t);
                g.FillRectangle(brWhite, left, top + h - t, w, t);
                return;
            }

            int ct = Math.Max(1, (int)Math.Round(s));
            int gap = Math.Max(3, (int)Math.Round(4 * s));
            int len = Math.Max(10, (int)Math.Round(12 * s));
            int armLen = Math.Max(6, len - gap);
            int cx = mousePos.X - ct / 2;
            int cy = mousePos.Y - ct / 2;

            var arms = new Rectangle[]
            {
                new Rectangle(cx, cy - gap - armLen, ct, armLen),
                new Rectangle(cx, cy + ct + gap, ct, armLen),
                new Rectangle(cx - gap - armLen, cy, armLen, ct),
                new Rectangle(cx + ct + gap, cy, armLen, ct)
            };
            for (int i = 0; i < arms.Length; i++)
                g.FillRectangle(brCueDark, arms[i].X - 1, arms[i].Y - 1, arms[i].Width + 2, arms[i].Height + 2);
            for (int i = 0; i < arms.Length; i++)
                g.FillRectangle(brWhite, arms[i]);

            if (tool != Tool.None && tool != Tool.Text &&
                (drag == DragMode.Drawing || (hasSel && sel.Contains(mousePos))))
            {
                int sw = Math.Max(5, (int)Math.Round(6 * s));
                int sx = mousePos.X - gap - sw - 2;
                int sy = mousePos.Y - gap - sw - 2;
                g.FillRectangle(brCueDark, sx - 1, sy - 1, sw + 2, sw + 2);
                using (var swBrush = new SolidBrush(color))
                    g.FillRectangle(swBrush, sx, sy, sw, sw);
            }
        }

        void DrawHint(Graphics g)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var path = Geo.RoundRect(hintRect, (int)(8 * s)))
                g.FillPath(brDarkBg, path);
            g.SmoothingMode = SmoothingMode.None;
            g.DrawString(HintText, labelFont, brWhite, hintRect, sfCenter);
        }

        void DrawEditingText(Graphics g)
        {
            Point caret;
            int lineH;
            var box = editing.TextBox(g, out caret, out lineH);
            box.Width = Math.Max(box.Width, (int)(40 * s));
            box.Inflate((int)(4 * s), (int)(2 * s));
            editing.Draw(g);
            g.DrawRectangle(penWhiteDash, box);
            using (var p = new Pen(editing.Color, Math.Max(1.5f, 2 * s)))
                g.DrawLine(p, caret.X, caret.Y + 2, caret.X, caret.Y + lineH - 2);
        }

        void DrawFrame(Graphics g)
        {
            var r = new Rectangle(sel.X, sel.Y, sel.Width - 1, sel.Height - 1);
            g.DrawRectangle(penBlack, r);
            g.DrawRectangle(penWhiteDash, r);
            if (drag == DragMode.Drawing) return;

            int hs = Math.Max(5, (int)(7 * s));
            int activeHandle = drag == DragMode.Resizing ? dragHandle : (drag == DragMode.None ? hoverHandle : -1);
            var pts = HandlePoints();
            for (int i = 0; i < pts.Length; i++)
            {
                var pt = pts[i];
                bool act = i == activeHandle;
                int sz = act ? hs + 2 : hs;
                var hr = new Rectangle(pt.X - sz / 2, pt.Y - sz / 2, sz, sz);
                g.FillRectangle(act ? brHandleActive : brWhite, hr);
                g.DrawRectangle(act ? penActiveHandleBorder : penHandleBorder, hr);
            }
        }

        void DrawSizeLabel(Graphics g)
        {
            g.FillRectangle(brDarkBg, sizeLabelRect);
            g.DrawString(sizeLabelText, labelFont, brWhite, sizeLabelRect, sfCenter);
        }

        void DrawToolbars(Graphics g)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            for (int group = 0; group <= 2; group++)
            {
                Rectangle area = Rectangle.Empty;
                foreach (var b in buttons)
                    if (b.Group == group) area = area.IsEmpty ? b.Bounds : Rectangle.Union(area, b.Bounds);
                if (area.IsEmpty) continue;
                area.Inflate(1, 1);
                using (var path = Geo.RoundRect(area, (int)(4 * s)))
                {
                    g.FillPath(brToolbarBg, path);
                    g.DrawPath(penToolbarBorder, path);
                }
            }

            foreach (var b in buttons)
            {
                var r = b.Bounds;
                bool active = (b.Id == "tool" && b.Tool == tool) || (b.Id == "color" && paletteOpen);
                if (active || b.Key == hoverKey)
                {
                    var hr = Rectangle.Inflate(r, -(int)(2 * s), -(int)(2 * s));
                    using (var path = Geo.RoundRect(hr, (int)(3 * s)))
                        g.FillPath(active ? brBtnActive : brBtnHover, path);
                }

                int inset = (int)(r.Width * 0.3);
                var inner = Rectangle.Inflate(r, -inset, -inset);
                if (b.Glyph != null)
                {
                    g.DrawString(b.Glyph, iconFont, brDarkText, r, sfCenter);
                }
                else if (b.Id == "tool" && b.Tool == Tool.Line)
                {
                    g.DrawLine(penIcon, inner.Left, inner.Bottom, inner.Right, inner.Top);
                }
                else if (b.Id == "tool" && b.Tool == Tool.Arrow)
                {
                    using (var cap = new AdjustableArrowCap(3f, 3f, true))
                    using (var ap = new Pen(brDarkText.Color, Math.Max(1.5f, 2f * s)))
                    {
                        ap.CustomEndCap = cap;
                        g.DrawLine(ap, inner.Left, inner.Bottom, inner.Right, inner.Top);
                    }
                }
                else if (b.Id == "tool" && b.Tool == Tool.Rect)
                {
                    g.DrawRectangle(penIcon, inner);
                }
                else if (b.Id == "color" || b.Id == "swatch")
                {
                    var c = b.Id == "color" ? color : b.Swatch;
                    var sw = Rectangle.Inflate(r, -(int)(r.Width * 0.25), -(int)(r.Width * 0.25));
                    using (var br = new SolidBrush(c))
                        g.FillRectangle(br, sw);
                    g.DrawRectangle(penSwatchOutline, sw);
                }
            }
            g.SmoothingMode = SmoothingMode.None;
        }

        void DrawTip(Graphics g)
        {
            g.FillRectangle(brTipBg, hoverTipRect);
            g.DrawString(hoverButton.Tip, labelFont, brWhite, hoverTipRect, sfCenter);
        }

        // ------------------------------------------------------------------ toolbar layout

        static ToolbarButton ToolBtn(Tool t, string glyph, string tip)
        {
            return new ToolbarButton { Id = "tool", Group = 0, Tool = t, Glyph = glyph, Tip = tip };
        }

        static ToolbarButton ActionBtn(string id, int group, string glyph, string tip)
        {
            return new ToolbarButton { Id = id, Group = group, Glyph = glyph, Tip = tip };
        }

        void LayoutButtons()
        {
            buttons.Clear();
            toolbarBounds = Rectangle.Empty;
            if (!hasSel) return;

            int b = (int)(34 * s), gap = (int)(6 * s);
            var mon = MonitorOf(sel);

            var tools = new List<ToolbarButton>
            {
                ToolBtn(Tool.Pen, "", "Pena"),
                ToolBtn(Tool.Line, null, "Garis"),
                ToolBtn(Tool.Arrow, null, "Panah"),
                ToolBtn(Tool.Rect, null, "Kotak"),
                ToolBtn(Tool.Marker, "", "Marker"),
                ToolBtn(Tool.Text, "", "Teks"),
                ActionBtn("color", 0, null, "Warna"),
                ActionBtn("undo", 0, "", "Undo (Ctrl+Z)")
            };
            int vh = tools.Count * b;
            int x = sel.Right + gap;
            if (x + b > mon.Right)
            {
                x = sel.Left - gap - b;
                if (x < mon.Left) x = sel.Right - gap - b;
            }
            int y = Math.Max(mon.Top, Math.Min(sel.Bottom - vh, mon.Bottom - vh));
            for (int i = 0; i < tools.Count; i++)
            {
                tools[i].Bounds = new Rectangle(x, y + i * b, b, b);
                buttons.Add(tools[i]);
            }

            var actions = new List<ToolbarButton>
            {
                ActionBtn("copy", 1, "", "Copy ke clipboard (Ctrl+C / Enter)"),
                ActionBtn("save", 1, "", "Simpan ke folder (Ctrl+S)"),
                ActionBtn("close", 1, "", "Tutup (Esc)")
            };
            int hw = actions.Count * b;
            int hx = Math.Max(mon.Left, Math.Min(sel.Right - hw, mon.Right - hw));
            int hy = sel.Bottom + gap;
            if (hy + b > mon.Bottom)
            {
                hy = sel.Top - gap - b;
                if (hy < mon.Top) hy = sel.Bottom - gap - b;
            }
            for (int i = 0; i < actions.Count; i++)
            {
                actions[i].Bounds = new Rectangle(hx + i * b, hy, b, b);
                buttons.Add(actions[i]);
            }

            if (paletteOpen)
            {
                var colorBtn = tools[6];
                int pw = Palette.Length * b;
                int px = colorBtn.Bounds.Left - gap - pw;
                if (px < mon.Left) px = colorBtn.Bounds.Right + gap;
                for (int i = 0; i < Palette.Length; i++)
                {
                    buttons.Add(new ToolbarButton
                    {
                        Id = "swatch", Group = 2, Swatch = Palette[i],
                        Bounds = new Rectangle(px + i * b, colorBtn.Bounds.Top, b, b)
                    });
                }
            }

            Rectangle u = Rectangle.Empty;
            for (int i = 0; i < buttons.Count; i++)
                u = u.IsEmpty ? buttons[i].Bounds : Rectangle.Union(u, buttons[i].Bounds);
            if (!u.IsEmpty) u.Inflate(2, 2);
            toolbarBounds = u;
        }

        ToolbarButton HitButton(Point p)
        {
            for (int i = buttons.Count - 1; i >= 0; i--)
                if (buttons[i].Bounds.Contains(p)) return buttons[i];
            return null;
        }

        void OnButton(ToolbarButton b)
        {
            switch (b.Id)
            {
                case "tool":
                    CommitText();
                    tool = tool == b.Tool ? Tool.None : b.Tool;
                    paletteOpen = false;
                    break;
                case "color":
                    paletteOpen = !paletteOpen;
                    break;
                case "swatch":
                    color = b.Swatch;
                    if (editing != null) editing.Color = color;
                    paletteOpen = false;
                    break;
                case "undo":
                    Undo();
                    return;
                case "copy":
                    DoCopy();
                    return;
                case "save":
                    DoSave();
                    return;
                case "close":
                    Close();
                    return;
            }
            LayoutButtons();
            RefreshHoverState();
            Invalidate();
        }

        // ------------------------------------------------------------------ selection handles

        Point[] HandlePoints()
        {
            int mx = sel.Left + sel.Width / 2, my = sel.Top + sel.Height / 2;
            int r = sel.Right - 1, b = sel.Bottom - 1;
            return new[]
            {
                new Point(sel.Left, sel.Top), new Point(mx, sel.Top), new Point(r, sel.Top), new Point(r, my),
                new Point(r, b), new Point(mx, b), new Point(sel.Left, b), new Point(sel.Left, my)
            };
        }

        int HitHandle(Point p)
        {
            var pts = HandlePoints();
            int tol = (int)(7 * s);
            for (int i = 0; i < pts.Length; i++)
                if (Math.Abs(p.X - pts[i].X) <= tol && Math.Abs(p.Y - pts[i].Y) <= tol) return i;

            int e = (int)(4 * s);
            bool inX = p.X >= sel.Left && p.X <= sel.Right;
            bool inY = p.Y >= sel.Top && p.Y <= sel.Bottom;
            if (inX && Math.Abs(p.Y - sel.Top) <= e) return 1;
            if (inY && Math.Abs(p.X - sel.Right) <= e) return 3;
            if (inX && Math.Abs(p.Y - sel.Bottom) <= e) return 5;
            if (inY && Math.Abs(p.X - sel.Left) <= e) return 7;
            return -1;
        }

        static Rectangle ResizeRect(Rectangle r, int handle, int dx, int dy)
        {
            int l = r.Left, t = r.Top, rr = r.Right, b = r.Bottom;
            if (handle == 0 || handle == 6 || handle == 7) l += dx;
            if (handle == 0 || handle == 1 || handle == 2) t += dy;
            if (handle == 2 || handle == 3 || handle == 4) rr += dx;
            if (handle == 4 || handle == 5 || handle == 6) b += dy;
            return Geo.FromPoints(new Point(l, t), new Point(rr, b));
        }

        Rectangle ClampMove(Rectangle r)
        {
            r.X = Math.Max(full.Left, Math.Min(r.X, full.Right - r.Width));
            r.Y = Math.Max(full.Top, Math.Min(r.Y, full.Bottom - r.Height));
            return r;
        }

        // ------------------------------------------------------------------ mouse

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (hasMouse)
            {
                hasMouse = false;
                Invalidate(CursorDirtyRect(mousePos));
            }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            var p = e.Location;
            mousePos = p;
            hasMouse = true;

            if (e.Button == MouseButtons.Right)
            {
                if (editing != null) { CommitText(); Invalidate(); return; }
                Close();
                return;
            }
            if (e.Button != MouseButtons.Left || drag != DragMode.None) return;

            if (hasSel)
            {
                var btn = HitButton(p);
                if (btn != null) { OnButton(btn); return; }
                if (paletteOpen)
                {
                    paletteOpen = false;
                    LayoutButtons();
                    RefreshHoverState();
                    Invalidate();
                }

                int h = HitHandle(p);
                if (h >= 0)
                {
                    CommitText();
                    drag = DragMode.Resizing;
                    dragHandle = h;
                    dragStart = p;
                    selStart = sel;
                    Invalidate();
                    return;
                }

                if (sel.Contains(p) && tool == Tool.Text)
                {
                    CommitText();
                    editing = new Shape { Kind = Tool.Text, Color = color, A = p, Font = textFont };
                    Invalidate();
                    return;
                }

                if (sel.Contains(p) && tool != Tool.None)
                {
                    CommitText();
                    current = new Shape
                    {
                        Kind = tool, Color = color, A = p, B = p,
                        Width = tool == Tool.Marker ? 18 * s : 3 * s
                    };
                    current.Points.Add(p);
                    drag = DragMode.Drawing;
                    Invalidate();
                    return;
                }

                if (sel.Contains(p))
                {
                    CommitText();
                    drag = DragMode.Moving;
                    dragStart = p;
                    selStart = sel;
                    Invalidate();
                    return;
                }
            }

            CommitText();
            prevSel = sel;
            prevHasSel = hasSel;
            drag = DragMode.Creating;
            dragStart = p;
            sel = new Rectangle(p, Size.Empty);
            hasSel = false;
            hoverButton = null;
            hoverKey = null;
            hoverHandle = -1;
            hoverTipRect = Rectangle.Empty;
            paletteOpen = false;
            UpdateSelectionMetrics();
            LayoutButtons();
            Invalidate();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            var p = e.Location;
            Point oldPos = mousePos;
            bool hadMouse = hasMouse;
            mousePos = p;
            hasMouse = true;

            switch (drag)
            {
                case DragMode.Creating:
                    {
                        Rectangle oldDirty = SelectionVisualBounds(oldPos);
                        sel = Rectangle.Intersect(Geo.FromPoints(dragStart, p), full);
                        hasSel = sel.Width > 0 && sel.Height > 0;
                        UpdateSelectionMetrics();
                        Rectangle newDirty = SelectionVisualBounds(mousePos);
                        Invalidate(Rectangle.Union(oldDirty, newDirty));
                        break;
                    }
                case DragMode.Moving:
                    {
                        Rectangle oldDirty = SelectionVisualBounds(oldPos);
                        var r = selStart;
                        r.Offset(p.X - dragStart.X, p.Y - dragStart.Y);
                        sel = ClampMove(r);
                        UpdateSelectionMetrics();
                        Rectangle newDirty = SelectionVisualBounds(mousePos);
                        Invalidate(Rectangle.Union(oldDirty, newDirty));
                        break;
                    }
                case DragMode.Resizing:
                    {
                        Rectangle oldDirty = SelectionVisualBounds(oldPos);
                        var r = Rectangle.Intersect(ResizeRect(selStart, dragHandle, p.X - dragStart.X, p.Y - dragStart.Y), full);
                        if (r.Width > 0 && r.Height > 0) sel = r;
                        UpdateSelectionMetrics();
                        Rectangle newDirty = SelectionVisualBounds(mousePos);
                        Invalidate(Rectangle.Union(oldDirty, newDirty));
                        break;
                    }
                case DragMode.Drawing:
                    {
                        if (current.Kind == Tool.Pen || current.Kind == Tool.Marker)
                        {
                            if (current.Points[current.Points.Count - 1] != p) current.Points.Add(p);
                        }
                        else
                        {
                            current.B = p;
                        }
                        Rectangle cursorDirty = hadMouse
                            ? Rectangle.Union(CursorDirtyRect(oldPos), CursorDirtyRect(mousePos))
                            : CursorDirtyRect(mousePos);
                        Invalidate(Rectangle.Union(Rectangle.Inflate(sel, 2, 2), cursorDirty));
                        break;
                    }
                default:
                    {
                        ToolbarButton newHoverBtn = hasSel ? HitButton(p) : null;
                        string newHoverKey = newHoverBtn == null ? null : newHoverBtn.Key;
                        int newHandle = (hasSel && newHoverKey == null) ? HitHandle(p) : -1;
                        if (newHoverKey != hoverKey || newHandle != hoverHandle)
                        {
                            Rectangle dirty = hadMouse
                                ? Rectangle.Union(CursorDirtyRect(oldPos), CursorDirtyRect(mousePos))
                                : CursorDirtyRect(mousePos);
                            if (newHoverKey != hoverKey)
                            {
                                if (!toolbarBounds.IsEmpty) dirty = Rectangle.Union(dirty, toolbarBounds);
                                if (!hoverTipRect.IsEmpty) dirty = Rectangle.Union(dirty, hoverTipRect);
                            }
                            if (newHandle != hoverHandle)
                            {
                                var hr = HandleRectForIndex(hoverHandle);
                                if (!hr.IsEmpty) dirty = Rectangle.Union(dirty, hr);
                                hr = HandleRectForIndex(newHandle);
                                if (!hr.IsEmpty) dirty = Rectangle.Union(dirty, hr);
                            }
                            hoverButton = newHoverBtn;
                            hoverKey = newHoverKey;
                            hoverHandle = newHandle;
                            UpdateHoverTip();
                            if (!hoverTipRect.IsEmpty) dirty = Rectangle.Union(dirty, hoverTipRect);
                            Invalidate(dirty);
                        }
                        else
                        {
                            if (hadMouse) Invalidate(CursorDirtyRect(oldPos));
                            Invalidate(CursorDirtyRect(mousePos));
                        }
                        break;
                    }
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button != MouseButtons.Left) return;

            if (drag == DragMode.Creating)
            {
                if (sel.Width < 3 || sel.Height < 3)
                {
                    sel = prevSel;
                    hasSel = prevHasSel;
                }
                else hasSel = true;
            }
            else if (drag == DragMode.Drawing)
            {
                if (current != null && current.IsMeaningful) shapes.Add(current);
                current = null;
            }

            drag = DragMode.None;
            dragHandle = -1;
            mousePos = e.Location;
            hasMouse = true;
            UpdateSelectionMetrics();
            LayoutButtons();
            RefreshHoverState();
            Invalidate();
        }

        // ------------------------------------------------------------------ keyboard

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            var key = keyData & Keys.KeyCode;
            var mods = keyData & Keys.Modifiers;

            if (key == Keys.Escape)
            {
                if (editing != null) CommitText();
                else if (paletteOpen)
                {
                    paletteOpen = false;
                    LayoutButtons();
                    RefreshHoverState();
                }
                else if (drag == DragMode.None) { Close(); return true; }
                Invalidate();
                return true;
            }

            if (mods == Keys.Control)
            {
                switch (key)
                {
                    case Keys.C: DoCopy(); return true;
                    case Keys.S: DoSave(); return true;
                    case Keys.Z: Undo(); return true;
                    case Keys.A: SelectMonitor(); return true;
                    case Keys.V:
                        if (editing != null && Clipboard.ContainsText())
                        {
                            editing.Text += Clipboard.GetText().Replace("\r\n", "\n").Replace('\r', '\n');
                            Invalidate();
                        }
                        return true;
                }
            }

            if (editing != null) return base.ProcessCmdKey(ref msg, keyData);

            if (key == Keys.Enter && mods == Keys.None && hasSel)
            {
                DoCopy();
                return true;
            }

            if (hasSel && drag == DragMode.None &&
                (key == Keys.Left || key == Keys.Right || key == Keys.Up || key == Keys.Down))
            {
                int dx = key == Keys.Left ? -1 : key == Keys.Right ? 1 : 0;
                int dy = key == Keys.Up ? -1 : key == Keys.Down ? 1 : 0;
                if ((mods & Keys.Control) != 0) { dx *= 10; dy *= 10; }
                if ((mods & Keys.Shift) != 0)
                {
                    var r = new Rectangle(sel.X, sel.Y, Math.Max(1, sel.Width + dx), Math.Max(1, sel.Height + dy));
                    sel = Rectangle.Intersect(r, full);
                }
                else
                {
                    var r = sel;
                    r.Offset(dx, dy);
                    sel = ClampMove(r);
                }
                UpdateSelectionMetrics();
                LayoutButtons();
                RefreshHoverState();
                Invalidate();
                return true;
            }

            return base.ProcessCmdKey(ref msg, keyData);
        }

        protected override void OnKeyPress(KeyPressEventArgs e)
        {
            base.OnKeyPress(e);
            if (editing == null) return;
            char c = e.KeyChar;
            if (c == '\b')
            {
                if (editing.Text.Length > 0) editing.Text = editing.Text.Substring(0, editing.Text.Length - 1);
            }
            else if (c == '\r')
            {
                if ((ModifierKeys & Keys.Shift) != 0) editing.Text += "\n";
                else CommitText();
            }
            else if (!char.IsControl(c))
            {
                editing.Text += c;
            }
            e.Handled = true;
            Invalidate();
        }

        // ------------------------------------------------------------------ actions

        void CommitText()
        {
            if (editing == null) return;
            if (editing.IsMeaningful) shapes.Add(editing);
            editing = null;
            Invalidate();
        }

        void Undo()
        {
            if (editing != null) editing = null;
            else if (shapes.Count > 0) shapes.RemoveAt(shapes.Count - 1);
            Invalidate();
        }

        void SelectMonitor()
        {
            CommitText();
            sel = Rectangle.Intersect(MonitorOf(new Rectangle(ToClient(Cursor.Position), new Size(1, 1))), full);
            hasSel = true;
            UpdateSelectionMetrics();
            LayoutButtons();
            RefreshHoverState();
            Invalidate();
        }

        Bitmap RenderSelection()
        {
            CommitText();
            var bmp = shot.ToBitmap(sel, PixelFormat.Format24bppRgb);
            if (shapes.Count > 0)
            {
                using (var g = Graphics.FromImage(bmp))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                    g.TranslateTransform(-sel.X, -sel.Y);
                    foreach (var sh in shapes) sh.Draw(g);
                }
            }
            return bmp;
        }

        void DoCopy()
        {
            if (!hasSel || drag != DragMode.None) return;
            using (var bmp = RenderSelection())
                ResultMessage = CaptureOutput.CopyToClipboard(bmp);
            Close();
        }

        void DoSave()
        {
            if (!hasSel || drag != DragMode.None) return;
            try
            {
                using (var bmp = RenderSelection())
                    ResultMessage = CaptureOutput.SaveToFolder(bmp, settings);
            }
            catch (Exception ex)
            {
                Settings.Log(ex);
                ResultMessage = "Gagal menyimpan: " + ex.Message;
            }
            Close();
        }
    }
}
