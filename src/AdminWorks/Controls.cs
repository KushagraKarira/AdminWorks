using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace AdminWorks
{
    public class AdminWorksForm : Form
    {
        public Control MaximizeButton { get; set; }
        public Control MinimizeButton { get; set; }
        public Control CloseButton { get; set; }
        public Control HeaderControl { get; set; }
        public Control SearchPill { get; set; }
        public Control TitleSub { get; set; }
        public Control UpdateBadge { get; set; }
        public Color CloseHoverColor { get; set; }
        public Color ButtonHoverColor { get; set; }
        public Color TextMutedColor { get; set; }

        private bool _trackingMouse;

        private void UpdateCaptionHover(Point screenPt)
        {
            UpdateBtnHover(CloseButton, screenPt, CloseHoverColor);
            UpdateBtnHover(MaximizeButton, screenPt, ButtonHoverColor);
            UpdateBtnHover(MinimizeButton, screenPt, ButtonHoverColor);
        }

        private void UpdateBtnHover(Control btn, Point screenPt, Color hoverBg)
        {
            if (btn == null || btn.IsDisposed || !btn.Visible) return;
            bool over = btn.ClientRectangle.Contains(btn.PointToClient(screenPt));
            btn.BackColor = over ? hoverBg : Color.Transparent;
            btn.ForeColor = over ? Color.White : TextMutedColor;
        }

        private void ResetCaptionHover()
        {
            ResetBtnHover(CloseButton);
            ResetBtnHover(MaximizeButton);
            ResetBtnHover(MinimizeButton);
        }

        private void ResetBtnHover(Control btn)
        {
            if (btn == null || btn.IsDisposed) return;
            btn.BackColor = Color.Transparent;
            btn.ForeColor = TextMutedColor;
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.Style |= 0x00040000; // WS_THICKFRAME
                cp.Style |= 0x00010000; // WS_MAXIMIZEBOX
                cp.Style |= 0x00020000; // WS_MINIMIZEBOX
                cp.Style |= 0x00080000; // WS_SYSMENU
                cp.Style |= 0x02000000; // WS_CLIPCHILDREN
                return cp;
            }
        }

        protected override void WndProc(ref Message m)
        {
            const int WM_NCCALCSIZE = 0x0083;
            const int WM_NCHITTEST = 0x0084;
            const int WM_NCLBUTTONDOWN = 0x00A1;
            const int WM_NCLBUTTONUP = 0x00A2;
            const int WM_NCMOUSEMOVE = 0x00A0;
            const int WM_NCMOUSELEAVE = 0x02A2;

            if (m.Msg == WM_NCMOUSEMOVE)
            {
                if (!_trackingMouse)
                {
                    var tme = new NativeMethods.TRACKMOUSEEVENT
                    {
                        cbSize = Marshal.SizeOf(typeof(NativeMethods.TRACKMOUSEEVENT)),
                        dwFlags = 0x00000010 | 0x00000002, // TME_NONCLIENT | TME_LEAVE
                        hwndTrack = Handle
                    };
                    NativeMethods.TrackMouseEvent(ref tme);
                    _trackingMouse = true;
                }
                int mx = unchecked((short)(long)m.LParam);
                int my = unchecked((short)((long)m.LParam >> 16));
                UpdateCaptionHover(new Point(mx, my));
            }
            else if (m.Msg == WM_NCMOUSELEAVE)
            {
                _trackingMouse = false;
                ResetCaptionHover();
            }

            if (m.Msg == WM_NCCALCSIZE && m.WParam != IntPtr.Zero)
            {
                if (WindowState == FormWindowState.Maximized)
                {
                    var nsp = (NativeMethods.NCCALCSIZE_PARAMS)Marshal.PtrToStructure(
                        m.LParam, typeof(NativeMethods.NCCALCSIZE_PARAMS));
                    Screen scr = Screen.FromHandle(m.HWnd);
                    nsp.rgrc0.Left = scr.WorkingArea.Left;
                    nsp.rgrc0.Top = scr.WorkingArea.Top;
                    nsp.rgrc0.Right = scr.WorkingArea.Right;
                    nsp.rgrc0.Bottom = scr.WorkingArea.Bottom;
                    Marshal.StructureToPtr(nsp, m.LParam, false);
                }
                m.Result = IntPtr.Zero;
                return;
            }

            if (m.Msg == WM_NCHITTEST)
            {
                int x = unchecked((short)(long)m.LParam);
                int y = unchecked((short)((long)m.LParam >> 16));
                Point screenPt = new Point(x, y);

                if (HitTestControl(TitleSub, screenPt)) { m.Result = (IntPtr)1; return; }
                if (HitTestControl(UpdateBadge, screenPt)) { m.Result = (IntPtr)1; return; }

                Point clientPt = PointToClient(screenPt);

                if (HitTestControl(CloseButton, screenPt)) { m.Result = (IntPtr)20; return; }    // HTCLOSE
                if (HitTestControl(MaximizeButton, screenPt)) { m.Result = (IntPtr)9; return; }  // HTMAXBUTTON (Win11 Snap Layouts)
                if (HitTestControl(MinimizeButton, screenPt)) { m.Result = (IntPtr)8; return; }  // HTMINBUTTON

                if (WindowState == FormWindowState.Normal)
                {
                    int b = 6;
                    bool left = clientPt.X <= b;
                    bool right = clientPt.X >= ClientSize.Width - b;
                    bool top = clientPt.Y <= b;
                    bool bottom = clientPt.Y >= ClientSize.Height - b;

                    if (top && left) { m.Result = (IntPtr)13; return; }
                    if (top && right) { m.Result = (IntPtr)14; return; }
                    if (bottom && left) { m.Result = (IntPtr)16; return; }
                    if (bottom && right) { m.Result = (IntPtr)17; return; }
                    if (left) { m.Result = (IntPtr)10; return; }
                    if (right) { m.Result = (IntPtr)11; return; }
                    if (top) { m.Result = (IntPtr)12; return; }
                    if (bottom) { m.Result = (IntPtr)15; return; }
                }

                if (HitTestControl(SearchPill, screenPt)) { m.Result = (IntPtr)1; return; }
                if (HitTestControl(HeaderControl, screenPt)) { m.Result = (IntPtr)2; return; }   // HTCAPTION
            }

            if (m.Msg == WM_NCLBUTTONDOWN)
            {
                int hit = m.WParam.ToInt32();
                if (hit == 9 || hit == 8 || hit == 20) return;
            }
            if (m.Msg == WM_NCLBUTTONUP)
            {
                int hit = m.WParam.ToInt32();
                if (hit == 9)
                {
                    WindowState = WindowState == FormWindowState.Maximized
                        ? FormWindowState.Normal
                        : FormWindowState.Maximized;
                    m.Result = IntPtr.Zero;
                    return;
                }
                if (hit == 8)
                {
                    WindowState = FormWindowState.Minimized;
                    m.Result = IntPtr.Zero;
                    return;
                }
                if (hit == 20)
                {
                    Close();
                    m.Result = IntPtr.Zero;
                    return;
                }
            }

            base.WndProc(ref m);
        }

        private static bool HitTestControl(Control ctrl, Point screenPt)
        {
            return ctrl != null && !ctrl.IsDisposed && ctrl.Visible &&
                   ctrl.ClientRectangle.Contains(ctrl.PointToClient(screenPt));
        }
    }

    public class Win11ToggleSwitch : Control
    {
        private bool _checked;
        private bool _isHovered;
        private bool _isPressed;

        public string OnText { get; set; } = "ENABLED";
        public string OffText { get; set; } = "DISABLED";
        public Color AccentColor { get; set; } = Theme.Accent;
        public Color OffFillColor { get; set; } = Theme.SidebarActive;
        public Color OffBorderColor { get; set; } = Theme.CardBorder;
        public Color KnobColor { get; set; } = Color.White;

        public event EventHandler CheckedChanged;

        public bool Checked
        {
            get => _checked;
            set
            {
                if (_checked != value)
                {
                    _checked = value;
                    Invalidate();
                    CheckedChanged?.Invoke(this, EventArgs.Empty);
                }
            }
        }

        public void SetCheckedSilently(bool val)
        {
            if (_checked != val)
            {
                _checked = val;
                Invalidate();
            }
        }

        public Win11ToggleSwitch()
        {
            SetStyle(
                ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                ControlStyles.OptimizedDoubleBuffer | ControlStyles.SupportsTransparentBackColor |
                ControlStyles.ResizeRedraw, true);
            Size = new Size(110, 26);
            Cursor = Cursors.Hand;
            BackColor = Color.Transparent;
            Font = new Font(Theme.GlobalFontText, 8f, FontStyle.Bold);
        }

        protected override void OnMouseEnter(EventArgs e) { _isHovered = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _isHovered = false; _isPressed = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left) { _isPressed = true; Invalidate(); }
            base.OnMouseDown(e);
        }
        protected override void OnMouseUp(MouseEventArgs e)
        {
            if (_isPressed && e.Button == MouseButtons.Left)
            {
                _isPressed = false;
                Checked = !Checked;
            }
            base.OnMouseUp(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            if (Width < 2 || Height < 2) return;
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;

            const int pillW = 40;
            const int pillH = 20;
            int pillY = (Height - pillH) / 2;
            const int pillX = 2;

            using (var path = new GraphicsPath())
            {
                path.AddArc(pillX, pillY, pillH, pillH, 90, 180);
                path.AddArc(pillX + pillW - pillH, pillY, pillH, pillH, 270, 180);
                path.CloseFigure();

                if (_checked)
                {
                    Color fill = _isPressed ? Color.FromArgb(0, 105, 190) :
                                 _isHovered ? Color.FromArgb(25, 135, 230) : AccentColor;
                    if (!Enabled) fill = Color.FromArgb(40, 75, 110);
                    using (var b = new SolidBrush(fill)) g.FillPath(b, path);
                    const int knobD = 14;
                    int knobX = _isPressed ? pillX + pillW - knobD - 2 : pillX + pillW - knobD - 3;
                    int knobY = pillY + (pillH - knobD) / 2;
                    using (var kb = new SolidBrush(KnobColor)) g.FillEllipse(kb, knobX, knobY, knobD, knobD);
                }
                else
                {
                    Color fill = _isHovered ? Color.FromArgb(40, 46, 58) : OffFillColor;
                    using (var b = new SolidBrush(fill)) g.FillPath(b, path);
                    Color border = _isHovered ? Color.FromArgb(120, 130, 155) : OffBorderColor;
                    using (var p = new Pen(border, 1.2f)) g.DrawPath(p, path);
                    const int knobD = 12;
                    int knobX = _isPressed ? pillX + 6 : pillX + 4;
                    int knobY = pillY + (pillH - knobD) / 2;
                    Color knobC = _isHovered ? Color.White : Color.FromArgb(180, 190, 205);
                    using (var kb = new SolidBrush(knobC)) g.FillEllipse(kb, knobX, knobY, knobD, knobD);
                }
            }

            string text = _checked ? OnText : OffText;
            Color textC = !Enabled ? Theme.TextSubtle :
                          _checked ? Color.FromArgb(240, 245, 255) : Theme.TextMuted;
            using (var tb = new SolidBrush(textC))
            using (var sf = new StringFormat { LineAlignment = StringAlignment.Center, Alignment = StringAlignment.Near })
            {
                var textRect = new Rectangle(pillX + pillW + 8, 0, Math.Max(0, Width - (pillX + pillW + 8)), Height);
                g.DrawString(text, Font, tb, textRect, sf);
            }
        }
    }

    public class Win11CardPanel : Panel
    {
        public int BorderRadius { get; set; } = 8;
        public Color NormalBackColor { get; set; } = Theme.Card;
        public Color HoverBackColor { get; set; } = Theme.CardHover;
        public Color BorderColor { get; set; } = Theme.CardBorder;
        public Color HoverBorderColor { get; set; } = Theme.AccentGlow;
        public bool IsHovered { get; set; }

        public Win11CardPanel()
        {
            SetStyle(
                ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = NormalBackColor;
        }

        protected override void OnControlAdded(ControlEventArgs e)
        {
            base.OnControlAdded(e);
            if (e.Control != null && !(e.Control is Button) && !(e.Control is Win11ToggleSwitch))
            {
                e.Control.MouseEnter += (_, __) => { if (!IsHovered) { IsHovered = true; Invalidate(); } };
                e.Control.MouseLeave += (_, __) =>
                {
                    Point p = PointToClient(Cursor.Position);
                    if (!ClientRectangle.Contains(p)) { IsHovered = false; Invalidate(); }
                };
            }
        }

        internal static GraphicsPath CreateRoundedPath(Rectangle r, int radius)
        {
            var path = new GraphicsPath();
            int maxR = Math.Max(0, Math.Min(r.Width, r.Height) / 2);
            int effR = Math.Max(0, Math.Min(radius, maxR));
            if (effR <= 0)
            {
                path.AddRectangle(r);
                return path;
            }
            int d = effR * 2;
            path.AddArc(r.X, r.Y, d, d, 180, 90);
            path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        protected override void OnMouseEnter(EventArgs e) { IsHovered = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { IsHovered = false; Invalidate(); base.OnMouseLeave(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            if (Width < 2 || Height < 2) return;
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;

            var rect = new Rectangle(0, 0, Width - 1, Height - 1);
            int effR = Math.Max(0, Math.Min(BorderRadius, Math.Min(rect.Width, rect.Height) / 2));
            using (var path = CreateRoundedPath(rect, effR))
            {
                using (var b = new SolidBrush(IsHovered ? HoverBackColor : NormalBackColor))
                    g.FillPath(b, path);

                if (effR > 0 && rect.Width > effR * 2)
                {
                    using (var topHighlight = new LinearGradientBrush(
                        new Point(0, 0), new Point(0, 4),
                        Color.FromArgb(25, 255, 255, 255), Color.Transparent))
                    using (var hp = new Pen(topHighlight, 1))
                    {
                        g.DrawArc(hp, rect.X, rect.Y, effR * 2, effR * 2, 180, 90);
                        g.DrawLine(hp, rect.X + effR, rect.Y, rect.Right - effR, rect.Y);
                        g.DrawArc(hp, rect.Right - effR * 2, rect.Y, effR * 2, effR * 2, 270, 90);
                    }
                }

                using (var p = new Pen(IsHovered ? HoverBorderColor : BorderColor, 1))
                    g.DrawPath(p, path);
            }
        }
    }

    public class Win11Button : Button
    {
        public int CornerRadius { get; set; } = 5;
        public bool IsAccent { get; set; }
        public Color AccentColor { get; set; } = Theme.Accent;
        public Color NormalBackColor { get; set; } = Color.FromArgb(34, 42, 58);
        public Color HoverBackColor { get; set; } = Color.FromArgb(45, 56, 78);
        public Color PressedBackColor { get; set; } = Color.FromArgb(26, 32, 44);
        public Color NormalBorderColor { get; set; } = Color.FromArgb(52, 64, 88);
        public Color HoverBorderColor { get; set; } = Color.FromArgb(85, 115, 160);

        private bool _isHovered;
        private bool _isPressed;

        public Win11Button()
        {
            SetStyle(
                ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            FlatStyle = FlatStyle.Flat;
            FlatAppearance.BorderSize = 0;
            Cursor = Cursors.Hand;
            Font = new Font(Theme.GlobalFont, 8f, FontStyle.Bold);
            ForeColor = Color.FromArgb(240, 245, 252);
        }

        protected override void OnMouseEnter(EventArgs e) { _isHovered = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _isHovered = false; _isPressed = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left) { _isPressed = true; Invalidate(); }
            base.OnMouseDown(e);
        }
        protected override void OnMouseUp(MouseEventArgs e) { _isPressed = false; Invalidate(); base.OnMouseUp(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            if (Width < 2 || Height < 2) return;
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;

            var rect = new Rectangle(0, 0, Width - 1, Height - 1);
            using (var path = Win11CardPanel.CreateRoundedPath(rect, CornerRadius))
            {
                Color bg, border, fg = ForeColor;
                if (!Enabled)
                {
                    bg = Color.FromArgb(24, 28, 36);
                    border = Color.FromArgb(42, 48, 62);
                    fg = Color.FromArgb(105, 115, 130);
                }
                else if (IsAccent)
                {
                    bg = _isPressed ? Color.FromArgb(0, 95, 175) :
                         _isHovered ? Color.FromArgb(25, 135, 235) : AccentColor;
                    border = Color.FromArgb(80, 165, 255);
                    fg = Color.White;
                }
                else
                {
                    bg = _isPressed ? PressedBackColor :
                         _isHovered ? HoverBackColor : NormalBackColor;
                    border = _isHovered ? HoverBorderColor : NormalBorderColor;
                }

                using (var b = new SolidBrush(bg)) g.FillPath(b, path);
                using (var p = new Pen(border, 1)) g.DrawPath(p, path);

                TextRenderer.DrawText(g, Text, Font, rect, fg,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
            }
        }
    }

    public class Win11ProgressBar : Control
    {
        private int _val;
        public Color TrackColor { get; set; } = Color.FromArgb(36, 44, 58);
        public Color FillColor { get; set; } = Theme.Accent;

        public int Value
        {
            get => _val;
            set
            {
                int clamped = Math.Max(0, Math.Min(100, value));
                if (_val != clamped) { _val = clamped; Invalidate(); }
            }
        }

        public Win11ProgressBar()
        {
            SetStyle(
                ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Height = 4;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            if (Width <= 0 || Height <= 0) return;
            using (var tb = new SolidBrush(TrackColor))
                e.Graphics.FillRectangle(tb, new Rectangle(0, 0, Width, Height));

            if (_val > 0)
            {
                int fillW = Math.Min(Width, Math.Max(Height, (int)(Width * (_val / 100.0f))));
                using (var fb = new SolidBrush(FillColor))
                    e.Graphics.FillRectangle(fb, new Rectangle(0, 0, fillW, Height));
            }
        }
    }
}
