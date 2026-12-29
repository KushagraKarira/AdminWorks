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
        public Control[] DragPassThroughControls { get; set; }
        public Control[] ClientHitControls { get; set; }
        public Color CloseHoverColor { get; set; } = Theme.Danger;
        public Color ButtonHoverColor { get; set; } = Theme.SidebarActive;
        public Color TextMutedColor { get; set; } = Theme.TextMuted;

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
            btn.BackColor = over ? hoverBg : Theme.Header;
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
            btn.BackColor = Theme.Header;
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

                if (ClientHitControls != null)
                {
                    foreach (var ctrl in ClientHitControls)
                        if (HitTestControl(ctrl, screenPt)) { m.Result = (IntPtr)1; return; }
                }

                if (HitTestControl(CloseButton, screenPt)) { m.Result = (IntPtr)20; return; }    // HTCLOSE
                if (HitTestControl(MaximizeButton, screenPt)) { m.Result = (IntPtr)9; return; }  // HTMAXBUTTON (Win11 Snap Layouts)
                if (HitTestControl(MinimizeButton, screenPt)) { m.Result = (IntPtr)8; return; }  // HTMINBUTTON

                Point clientPt = PointToClient(screenPt);
                if (WindowState == FormWindowState.Normal)
                {
                    const int b = 6;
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

                if (DragPassThroughControls != null)
                {
                    foreach (var ctrl in DragPassThroughControls)
                        if (HitTestControl(ctrl, screenPt)) { m.Result = (IntPtr)2; return; }
                }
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

    internal static class DrawHelpers
    {
        public static GraphicsPath CreateRoundedPath(RectangleF r, float radius)
        {
            var path = new GraphicsPath();
            float maxR = Math.Max(0f, Math.Min(r.Width, r.Height) / 2f);
            float effR = Math.Max(0f, Math.Min(radius, maxR));
            if (effR <= 0.1f)
            {
                path.AddRectangle(r);
                return path;
            }
            float d = effR * 2f;
            path.AddArc(r.X, r.Y, d, d, 180, 90);
            path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }
    }

    // Native WinUI 3 ToggleSwitch: 40x20 capsule, dark/outline when Off, Win11 Accent + dark knob when On, crisp ClearType label
    public class Win11ToggleSwitch : Control
    {
        private bool _checked;
        private bool _isHovered;
        private bool _isPressed;

        public string OnText { get; set; } = "On";
        public string OffText { get; set; } = "Off";
        public Color SurfaceBackColor { get; set; } = Theme.Card;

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
                ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Size = new Size(76, 24);
            Cursor = Cursors.Hand;
            BackColor = Theme.Card;
            Font = Theme.ToggleFont;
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
            g.Clear(SurfaceBackColor);
            g.SmoothingMode = SmoothingMode.AntiAlias;

            // WinUI 3 places label on the left of the switch inside Settings cards
            string label = _checked ? OnText : OffText;
            Color labelColor = !Enabled ? Theme.TextSubtle : Theme.TextMuted;
            const float pillW = 40f;
            const float pillH = 20f;
            float pillX = Width - pillW - 1f;
            float pillY = (Height - pillH) / 2f;

            var textRect = new Rectangle(0, 0, Math.Max(0, (int)pillX - 8), Height);
            TextRenderer.DrawText(g, label, Font, textRect, labelColor,
                TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);

            using (var path = DrawHelpers.CreateRoundedPath(new RectangleF(pillX, pillY, pillW, pillH), pillH / 2f))
            {
                if (_checked)
                {
                    Color fill = !Enabled ? Color.FromArgb(72, 72, 72) :
                                 _isPressed ? Theme.AccentPressed :
                                 _isHovered ? Theme.AccentHover : Theme.Accent;
                    using (var b = new SolidBrush(fill)) g.FillPath(b, path);

                    float knobW = _isPressed ? 16f : (_isHovered ? 14f : 12f);
                    float knobH = _isHovered || _isPressed ? 14f : 12f;
                    float knobX = pillX + pillW - knobW - 4f;
                    float knobY = pillY + (pillH - knobH) / 2f;
                    Color knobColor = !Enabled ? Color.FromArgb(160, 160, 160) : Theme.AccentText;
                    using (var kb = new SolidBrush(knobColor))
                        g.FillEllipse(kb, knobX, knobY, knobW, knobH);
                }
                else
                {
                    Color trackFill = _isPressed ? Color.FromArgb(52, 52, 52) :
                                      _isHovered ? Color.FromArgb(46, 46, 46) : Color.Transparent;
                    if (trackFill != Color.Transparent)
                    {
                        using (var b = new SolidBrush(trackFill)) g.FillPath(b, path);
                    }
                    Color border = !Enabled ? Color.FromArgb(88, 88, 88) : Theme.ToggleOffBorder;
                    using (var p = new Pen(border, 1f)) g.DrawPath(p, path);

                    float knobW = _isPressed ? 16f : (_isHovered ? 14f : 12f);
                    float knobH = _isHovered || _isPressed ? 14f : 12f;
                    float knobX = pillX + 4f;
                    float knobY = pillY + (pillH - knobH) / 2f;
                    Color knobColor = !Enabled ? Color.FromArgb(110, 110, 110) : Theme.ToggleOffKnob;
                    using (var kb = new SolidBrush(knobColor))
                        g.FillEllipse(kb, knobX, knobY, knobW, knobH);
                }
            }
        }
    }

    // Native WinUI 3 Settings Card: owner-paints background, hairline border, icon tile, title, category, description, and subtle footer rule
    // Cuts ~400 child WinForms HWNDs and completely eliminates mismatched label backgrounds on hover!
    public class Win11CardPanel : Panel
    {
        public int BorderRadius { get; set; } = 8;
        public string IconGlyph { get; set; }
        public string TitleText { get; set; }
        public string CategoryText { get; set; }
        public string DescriptionText { get; set; }
        public bool IsHovered { get; private set; }
        public Win11ToggleSwitch BoundToggle { get; set; }
        public Win11Button BoundButton { get; set; }

        public Win11CardPanel()
        {
            SetStyle(
                ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = Theme.Bg;
        }

        private void SetHovered(bool hovered)
        {
            if (IsHovered == hovered) return;
            IsHovered = hovered;
            Color bg = hovered ? Theme.CardHover : Theme.Card;
            if (BoundToggle != null && !BoundToggle.IsDisposed)
            {
                BoundToggle.SurfaceBackColor = bg;
                BoundToggle.BackColor = bg;
                BoundToggle.Invalidate();
            }
            if (BoundButton != null && !BoundButton.IsDisposed)
            {
                BoundButton.SurfaceBackColor = bg;
                BoundButton.Invalidate();
            }
            Invalidate();
        }

        protected override void OnControlAdded(ControlEventArgs e)
        {
            base.OnControlAdded(e);
            if (e.Control != null)
            {
                e.Control.MouseEnter += (_, __) => SetHovered(true);
                e.Control.MouseLeave += (_, __) =>
                {
                    if (!ClientRectangle.Contains(PointToClient(Cursor.Position)))
                        SetHovered(false);
                };
            }
        }

        protected override void OnMouseEnter(EventArgs e) { SetHovered(true); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e)
        {
            if (!ClientRectangle.Contains(PointToClient(Cursor.Position)))
                SetHovered(false);
            base.OnMouseLeave(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            if (Width < 4 || Height < 4) return;
            Graphics g = e.Graphics;
            g.Clear(Theme.Bg);
            g.SmoothingMode = SmoothingMode.AntiAlias;

            var cardRect = new RectangleF(0.5f, 0.5f, Width - 2f, Height - 2f);
            Color fill = IsHovered ? Theme.CardHover : Theme.Card;
            Color border = IsHovered ? Theme.CardBorderHover : Theme.CardBorder;

            using (var path = DrawHelpers.CreateRoundedPath(cardRect, BorderRadius))
            {
                using (var b = new SolidBrush(fill)) g.FillPath(b, path);
                using (var p = new Pen(border, 1f)) g.DrawPath(p, path);
            }

            if (string.IsNullOrEmpty(TitleText)) return;

            // Icon glyph (native Win11 Settings style — subtle rounded surface)
            const int pad = 16;
            const int iconBoxSize = 32;
            var iconRect = new RectangleF(pad, 14, iconBoxSize, iconBoxSize);
            using (var iconPath = DrawHelpers.CreateRoundedPath(iconRect, 6f))
            using (var ib = new SolidBrush(Theme.AccentSoft))
                g.FillPath(ib, iconPath);

            TextRenderer.DrawText(g, IconGlyph ?? string.Empty, Theme.IconCardFont,
                Rectangle.Round(iconRect), Theme.Accent,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);

            int textX = pad + iconBoxSize + 12;
            int textW = Math.Max(40, Width - textX - pad);

            var titleRect = new Rectangle(textX, 13, textW, 20);
            TextRenderer.DrawText(g, TitleText, Theme.CardTitleFont, titleRect, Theme.TextMain,
                TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);

            var catRect = new Rectangle(textX, 32, textW, 16);
            TextRenderer.DrawText(g, CategoryText ?? string.Empty, Theme.CardCategoryFont, catRect, Theme.TextSubtle,
                TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);

            var descRect = new Rectangle(pad, 58, Math.Max(40, Width - pad * 2), Math.Max(20, Height - 116));
            TextRenderer.DrawText(g, DescriptionText ?? string.Empty, Theme.CardDescFont, descRect, Theme.TextMuted,
                TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.WordBreak | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);

            // Subtle Win11 footer separator hairline
            int footerLineY = Height - 48;
            using (var dp = new Pen(Theme.Divider, 1f))
                g.DrawLine(dp, pad, footerLineY, Width - pad, footerLineY);
        }
    }

    // Native WinUI 3 Telemetry Stat Card
    public class Win11StatCard : Control
    {
        public string IconGlyph { get; set; }
        public string TitleText { get; set; }
        public string ValueText { get; set; } = "--";
        public int ProgressValue { get; set; }
        public Color ProgressColor { get; set; } = Theme.Accent;
        public bool ShowProgress { get; set; } = true;

        public Win11StatCard()
        {
            SetStyle(
                ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = Theme.Bg;
        }

        public void UpdateStat(string value, int progress = 0, Color? fillColor = null)
        {
            bool changed = ValueText != value || ProgressValue != progress || (fillColor.HasValue && ProgressColor != fillColor.Value);
            if (!changed) return;
            ValueText = value;
            ProgressValue = Math.Max(0, Math.Min(100, progress));
            if (fillColor.HasValue) ProgressColor = fillColor.Value;
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            if (Width < 4 || Height < 4) return;
            Graphics g = e.Graphics;
            g.Clear(Theme.Bg);
            g.SmoothingMode = SmoothingMode.AntiAlias;

            var cardRect = new RectangleF(0.5f, 0.5f, Width - 2f, Height - 2f);
            using (var path = DrawHelpers.CreateRoundedPath(cardRect, 8f))
            {
                using (var b = new SolidBrush(Theme.Card)) g.FillPath(b, path);
                using (var p = new Pen(Theme.CardBorder, 1f)) g.DrawPath(p, path);
            }

            const int pad = 14;
            TextRenderer.DrawText(g, IconGlyph ?? string.Empty, Theme.IconStatFont,
                new Rectangle(pad, 10, 20, 18), Theme.Accent,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);

            TextRenderer.DrawText(g, TitleText ?? string.Empty, Theme.StatTitleFont,
                new Rectangle(pad + 22, 10, Math.Max(20, Width - pad * 2 - 22), 18), Theme.TextSubtle,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);

            TextRenderer.DrawText(g, ValueText ?? "--", Theme.StatValueFont,
                new Rectangle(pad, 29, Math.Max(20, Width - pad * 2), 22), Theme.TextMain,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);

            if (ShowProgress)
            {
                float barY = Height - 11f;
                float barW = Math.Max(10f, Width - pad * 2f);
                var trackRect = new RectangleF(pad, barY, barW, 3f);
                using (var tp = DrawHelpers.CreateRoundedPath(trackRect, 1.5f))
                using (var tb = new SolidBrush(Theme.ProgressTrack))
                    g.FillPath(tb, tp);

                if (ProgressValue > 0)
                {
                    float fillW = Math.Max(3f, barW * (ProgressValue / 100f));
                    var fillRect = new RectangleF(pad, barY, Math.Min(barW, fillW), 3f);
                    using (var fp = DrawHelpers.CreateRoundedPath(fillRect, 1.5f))
                    using (var fb = new SolidBrush(ProgressColor))
                        g.FillPath(fb, fp);
                }
            }
        }
    }

    // Native WinUI 3 NavigationViewItem (owner-painted, zero flicker, rounded hover/active capsule + 3x16 Accent pill)
    public class Win11NavItem : Control
    {
        public string TabId { get; set; }
        public string IconGlyph { get; set; }
        public string LabelText { get; set; }
        public string BadgeText { get; set; } = string.Empty;
        public bool IsSelected { get; set; }
        public bool HighlightBadge { get; set; }
        public bool Dimmed { get; set; }

        private bool _isHovered;

        public Win11NavItem()
        {
            SetStyle(
                ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Size = new Size(224, 36);
            Cursor = Cursors.Hand;
            BackColor = Theme.Sidebar;
        }

        protected override void OnMouseEnter(EventArgs e) { _isHovered = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _isHovered = false; Invalidate(); base.OnMouseLeave(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            if (Width < 4 || Height < 4) return;
            Graphics g = e.Graphics;
            g.Clear(Theme.Sidebar);
            g.SmoothingMode = SmoothingMode.AntiAlias;

            var rect = new RectangleF(0, 0, Width - 1f, Height - 1f);
            if (IsSelected || _isHovered)
            {
                Color bg = IsSelected ? Theme.SidebarActive : Theme.SidebarHover;
                using (var path = DrawHelpers.CreateRoundedPath(rect, 4f))
                using (var b = new SolidBrush(bg))
                    g.FillPath(b, path);
            }

            if (IsSelected)
            {
                var pillRect = new RectangleF(1f, (Height - 16f) / 2f, 3f, 16f);
                using (var pillPath = DrawHelpers.CreateRoundedPath(pillRect, 1.5f))
                using (var pb = new SolidBrush(Theme.Accent))
                    g.FillPath(pb, pillPath);
            }

            Color iconColor = IsSelected ? Theme.Accent :
                              HighlightBadge ? Theme.Accent :
                              Dimmed ? Theme.TextSubtle : Theme.TextMuted;
            Color textColor = IsSelected ? Theme.TextMain :
                              Dimmed ? Theme.TextSubtle : Theme.TextMain;
            Color badgeColor = HighlightBadge ? Theme.Accent : Theme.TextSubtle;

            TextRenderer.DrawText(g, IconGlyph ?? string.Empty, Theme.IconNavFont,
                new Rectangle(12, 0, 22, Height), iconColor,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);

            TextRenderer.DrawText(g, LabelText ?? string.Empty, IsSelected ? Theme.NavFontActive : Theme.NavFont,
                new Rectangle(42, 0, Math.Max(20, Width - 82), Height), textColor,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);

            if (!string.IsNullOrEmpty(BadgeText))
            {
                TextRenderer.DrawText(g, BadgeText, Theme.BadgeFont,
                    new Rectangle(Width - 40, 0, 30, Height), badgeColor,
                    TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
            }
        }
    }

    // Native WinUI 3 Button: 4px corner radius, subtle top bevel highlight, crisp rest/hover/pressed tokens
    public class Win11Button : Button
    {
        public int CornerRadius { get; set; } = 4;
        public bool IsAccent { get; set; }
        public Color NormalBackColor { get; set; } = Color.Empty;
        public Color SurfaceBackColor { get; set; } = Color.Empty;
        public bool UseCustomForeColor { get; set; }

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
            Font = Theme.ButtonFont;
            ForeColor = Theme.TextMain;
        }

        public void ResetToTheme()
        {
            NormalBackColor = Color.Empty;
            UseCustomForeColor = false;
            ForeColor = Theme.TextMain;
            Invalidate();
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
            Color surf = SurfaceBackColor.IsEmpty ? Theme.Card : SurfaceBackColor;
            g.Clear(surf);
            g.SmoothingMode = SmoothingMode.AntiAlias;

            var rect = new RectangleF(0.5f, 0.5f, Width - 2f, Height - 2f);
            using (var path = DrawHelpers.CreateRoundedPath(rect, CornerRadius))
            {
                Color bg, border, fg = UseCustomForeColor ? ForeColor : Theme.TextMain;
                bool isCustomStatus = !NormalBackColor.IsEmpty;

                if (!Enabled)
                {
                    bg = Theme.IsDark ? Color.FromArgb(40, 40, 40) : Color.FromArgb(232, 232, 232);
                    border = Theme.IsDark ? Color.FromArgb(52, 52, 52) : Color.FromArgb(212, 212, 212);
                    fg = Theme.TextSubtle;
                }
                else if (IsAccent)
                {
                    bg = _isPressed ? Theme.AccentPressed :
                         _isHovered ? Theme.AccentHover : Theme.Accent;
                    border = bg;
                    fg = Theme.AccentText;
                }
                else if (isCustomStatus)
                {
                    bg = _isPressed ? NormalBackColor :
                         _isHovered ? ControlPaint.Light(NormalBackColor, 0.12f) : NormalBackColor;
                    border = bg;
                }
                else
                {
                    bg = _isPressed ? Theme.ControlPressed :
                         _isHovered ? Theme.ControlHover : Theme.ControlBg;
                    border = _isHovered ? Theme.CardBorderHover : Theme.ControlBorder;
                }

                using (var b = new SolidBrush(bg)) g.FillPath(b, path);
                using (var p = new Pen(border, 1f)) g.DrawPath(p, path);

                if (Enabled && !IsAccent && !_isPressed && !isCustomStatus)
                {
                    using (var hp = new Pen(Theme.ControlTopHighlight, 1f))
                        g.DrawLine(hp, rect.X + CornerRadius, rect.Y, rect.Right - CornerRadius, rect.Y);
                }

                TextRenderer.DrawText(g, Text, Font, Rectangle.Round(rect), fg,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
            }
        }
    }
}
