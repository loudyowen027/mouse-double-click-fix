using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Microsoft.Win32;

namespace MouseDoubleClickFix
{
    // Greys that follow the Windows light or dark setting. Colours have one meaning each:
    // yellow = being tested, green = fixed, red = something is wrong.
    static class Look
    {
        public static bool Dark;
        public static Color Back, Panel, Line, Text, Muted, Control, Hover, Good, Bad;
        public static readonly Color Test = Color.FromArgb(245, 195, 44), Ink = Color.FromArgb(27, 30, 32);

        public static void Load(bool? dark)
        {
            if (dark == null)
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"))
                    dark = k != null && (k.GetValue("AppsUseLightTheme") as int?) == 0;
            Dark = dark.Value;
            Back = Rgb(Dark ? 0x1C1E20 : 0xF3F4F4); Panel = Rgb(Dark ? 0x26292C : 0xFFFFFF); Line = Rgb(Dark ? 0x43494D : 0xC6CBCE);
            Text = Rgb(Dark ? 0xEDEFF0 : 0x1B1E20); Muted = Rgb(Dark ? 0xA5ACB1 : 0x5A6267);
            Control = Rgb(Dark ? 0x34393C : 0xE4E7E8); Hover = Rgb(Dark ? 0x42484C : 0xD6DADC);
            Good = Rgb(Dark ? 0x62C584 : 0x1D7A3D); Bad = Rgb(Dark ? 0xF0817A : 0xB3261E);
        }
        static Color Rgb(int v) { return Color.FromArgb(255, (v >> 16) & 255, (v >> 8) & 255, v & 255); }
        public static Font Font(float px, bool strong) { return new Font(strong ? "Segoe UI Semibold" : "Segoe UI", px, GraphicsUnit.Pixel); }
        public static GraphicsPath Round(RectangleF r, float radius)
        {
            GraphicsPath p = new GraphicsPath(); float d = Math.Min(radius * 2, Math.Min(r.Width, r.Height));
            p.AddArc(r.X, r.Y, d, d, 180, 90); p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90); p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure(); return p;
        }
        public static void Fill(Graphics g, Color c, RectangleF r, float radius)
        {
            using (SolidBrush b = new SolidBrush(c)) using (GraphicsPath p = Round(r, radius)) g.FillPath(b, p);
        }
        public static void Check(Graphics g, Color c, float x, float y, float s)
        {
            using (Pen p = new Pen(c, s * .15f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
                g.DrawLines(p, new[] { new PointF(x + s * .2f, y + s * .53f), new PointF(x + s * .42f, y + s * .74f), new PointF(x + s * .8f, y + s * .29f) });
        }
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int attribute, ref int value, int size);
        public static void TitleBar(IntPtr h) { int on = Dark ? 1 : 0; DwmSetWindowAttribute(h, 20, ref on, 4); }
    }

    class FlatButton : Button
    {
        bool hot;
        public FlatButton() { SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true); }
        protected override void OnMouseEnter(EventArgs e) { hot = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hot = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics; g.Clear(Parent.BackColor); g.SmoothingMode = SmoothingMode.AntiAlias; float s = g.DpiX / 96;
            RectangleF r = new RectangleF(.5f, .5f, Width - 1, Height - 1);
            Look.Fill(g, hot ? Look.Hover : Look.Control, r, 4 * s);
            if (Focused && ShowFocusCues) using (Pen p = new Pen(Look.Text, 2 * s)) using (GraphicsPath q = Look.Round(new RectangleF(1, 1, Width - 3, Height - 3), 4 * s)) g.DrawPath(p, q);
            TextRenderer.DrawText(g, Text, Font, ClientRectangle, Look.Text, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }
    }

    class Tick : CheckBox
    {
        public Tick() { SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true); }
        public override Size GetPreferredSize(Size proposed)
        {
            Size t = TextRenderer.MeasureText(Text, Font); return new Size(t.Width + t.Height + 12, t.Height + 6);
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics; g.Clear(Parent.BackColor); g.SmoothingMode = SmoothingMode.AntiAlias; float s = g.DpiX / 96, a = 17 * s, y = (Height - a) / 2;
            RectangleF r = new RectangleF(1, y, a, a);
            if (Checked) { Look.Fill(g, Look.Text, r, 3 * s); Look.Check(g, Parent.BackColor, 1, y, a); }
            else using (Pen p = new Pen(Look.Muted, 1.4f * s)) using (GraphicsPath q = Look.Round(r, 3 * s)) g.DrawPath(p, q);
            int x = (int)(a + 8 * s);
            TextRenderer.DrawText(g, Text, Font, new Rectangle(x, 0, Width - x, Height), Look.Text, TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            if (Focused && ShowFocusCues) ControlPaint.DrawFocusRectangle(g, ClientRectangle, Look.Text, Parent.BackColor);
        }
    }

    enum State { Untested, Testing, Fine, Unclear, Fixed }

    // One mouse button in the list: what it is, how it is doing, and a way to turn its fix off.
    class ButtonRow : Control
    {
        public readonly FlatButton Off = new FlatButton { Text = "Turn off", Visible = false };
        State state; float progress; string status = "";
        public string Status { get { return status; } }
        public ButtonRow(string name)
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.ContainerControl, true);
            Text = name; Off.AccessibleName = "Turn off the fix for the " + name; Controls.Add(Off);
        }
        public void Show(State s, string text, float part)
        {
            if (s == state && text == status && part == progress) return;
            state = s; status = text; progress = part; AccessibleName = Text + ": " + text; Off.Visible = s == State.Fixed; Invalidate();
        }
        protected override void OnLayout(LayoutEventArgs e)
        {
            float s = Font.Height / 15f; Off.SetBounds(Width - (int)(78 * s), (Height - (int)(30 * s)) / 2, (int)(78 * s), (int)(30 * s)); base.OnLayout(e);
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics; g.Clear(Parent.BackColor); g.SmoothingMode = SmoothingMode.AntiAlias; float s = g.DpiX / 96, d = 22 * s, y = (Height - d) / 2;
            RectangleF mark = new RectangleF(1, y, d, d);
            if (state == State.Fixed) { using (SolidBrush b = new SolidBrush(Look.Good)) g.FillEllipse(b, mark); Look.Check(g, Look.Back, mark.X + 2 * s, y + 2 * s, d - 4 * s); }
            else
            {
                using (Pen p = new Pen(Look.Line, 2 * s)) g.DrawEllipse(p, mark);
                if (state == State.Testing) using (Pen p = new Pen(Look.Test, 3.5f * s)) g.DrawArc(p, mark, -90, 360 * progress);
                if (state == State.Fine) Look.Check(g, Look.Muted, mark.X + 2 * s, y + 2 * s, d - 4 * s);
            }
            int x = (int)(36 * s), w = Width - x - (state == State.Fixed ? (int)(84 * s) : 0), h = (int)(20 * s), top = Height / 2 - h;
            using (Font f = Look.Font(14.5f * s, true)) TextRenderer.DrawText(g, Text, f, new Rectangle(x, top, w, h), Look.Text, TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);
            using (Font f = Look.Font(13 * s, false)) TextRenderer.DrawText(g, status, f, new Rectangle(x, top + h, w, h), state == State.Fixed ? Look.Good : state == State.Untested ? Look.Muted : Look.Text, TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);
            using (Pen p = new Pen(Look.Dark ? Look.Control : Look.Hover)) g.DrawLine(p, 0, Height - 1, Width, Height - 1);
        }
    }

    // The place to click: a mouse whose buttons light up, with the count on it and one instruction below.
    class MousePicture : Control
    {
        readonly State[] states = new State[Engine.Count]; int held = -1, active = -1; string count = "", big = "", small = "";
        public MousePicture() { SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true); }
        public string Message { get { return big; } }
        public void Hold(int b) { held = b; Invalidate(); }
        public void Show(State[] all, int current, string number, string first, string second)
        {
            bool same = current == active && number == count && first == big && second == small;
            for (int b = 0; b < all.Length; b++) { same &= all[b] == states[b]; states[b] = all[b]; }
            if (same) return;
            active = current; count = number; big = first; small = second; AccessibleName = first + " " + second; Invalidate();
        }
        Color ColorOf(int b) { return b == held || states[b] == State.Testing && b == active ? Look.Test : states[b] == State.Fixed ? Look.Good : Look.Control; }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics; float s = g.DpiX / 96; g.Clear(Parent.BackColor); g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
            RectangleF box = new RectangleF(1, 1, Width - 3, Height - 3);
            Look.Fill(g, Look.Panel, box, 8 * s);
            using (Pen p = new Pen(Look.Line, 1.5f * s) { DashPattern = new[] { 5f, 4f } }) using (GraphicsPath q = Look.Round(box, 8 * s)) g.DrawPath(p, q);

            // the mouse, in a 150 x 220 space
            float room = Height - 104 * s, k = Math.Min(room / 220, (Width - 40 * s) / 170); GraphicsState saved = g.Save();
            g.TranslateTransform(Width / 2f - 75 * k, 20 * s + (room - 220 * k) / 2); g.ScaleTransform(k, k);
            using (Pen line = new Pen(Look.Line, 2))
            using (GraphicsPath body = Look.Round(new RectangleF(0, 0, 150, 220), 72))
            {
                Side(g, line, 4, new RectangleF(-9, 78, 18, 32)); Side(g, line, 3, new RectangleF(-9, 114, 18, 32));
                using (SolidBrush b = new SolidBrush(Look.Panel)) g.FillPath(b, body);
                Region all = g.Clip; g.SetClip(body, CombineMode.Intersect);
                using (SolidBrush b = new SolidBrush(ColorOf(0))) g.FillRectangle(b, 0, 0, 75, 92);
                using (SolidBrush b = new SolidBrush(ColorOf(1))) g.FillRectangle(b, 75, 0, 75, 92);
                g.DrawLine(line, 75, 0, 75, 92); g.DrawLine(line, 0, 92, 150, 92); g.Clip = all;
                g.DrawPath(line, body);
            }
            Look.Fill(g, Look.Panel, new RectangleF(61, 24, 28, 50), 14); Look.Fill(g, ColorOf(2), new RectangleF(65, 28, 20, 42), 10);
            using (Pen line = new Pen(Look.Line, 2)) using (GraphicsPath q = Look.Round(new RectangleF(65, 28, 20, 42), 10)) g.DrawPath(line, q);
            using (StringFormat mid = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
            using (SolidBrush b = new SolidBrush(Look.Text)) using (Font f = Look.Font(count.Length > 2 ? 26 : 46, true))
                if (count == "ok") Look.Check(g, active >= 0 && states[active] == State.Fixed ? Look.Good : Look.Text, 47, 122, 56);
                else g.DrawString(count, f, b, new RectangleF(0, 100, 150, 100), mid);
            g.Restore(saved);

            Rectangle t = new Rectangle((int)(10 * s), Height - (int)(74 * s), Width - (int)(20 * s), (int)(28 * s));
            using (Font f = Look.Font(18 * s, true)) TextRenderer.DrawText(g, big, f, t, Look.Text, TextFormatFlags.HorizontalCenter | TextFormatFlags.EndEllipsis);
            t.Offset(0, (int)(29 * s));
            using (Font f = Look.Font(13.5f * s, false)) TextRenderer.DrawText(g, small, f, t, Look.Muted, TextFormatFlags.HorizontalCenter | TextFormatFlags.EndEllipsis);
        }
        void Side(Graphics g, Pen line, int b, RectangleF r)
        {
            Look.Fill(g, ColorOf(b), r, 6); using (GraphicsPath q = Look.Round(r, 6)) g.DrawPath(line, q);
        }
    }
}
