using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace Companian
{
    /// <summary>Executive dark/light color palette with cached GDI brushes and pens for low-end PC speed.</summary>
    internal sealed class Theme : IDisposable
    {
        public bool Dark;
        public Color Back, Surface, CardHeader, Nav, NavHover, NavActive;
        public Color Text, Muted, Accent, AccentHover, AccentSoft;
        public Color Success, SuccessSoft, Warning, WarningSoft;
        public Color Danger, DangerHover, DangerSoft;
        public Color Input, Border, BorderStrong, ButtonBack;

        // Cached GDI resources to avoid per-frame allocations during painting
        public Pen BorderPen, BorderStrongPen, CheckTickPen;
        public SolidBrush SurfaceBrush, CardHeaderBrush, NavBrush, NavHoverBrush, NavActiveBrush;
        public SolidBrush AccentBrush, AccentSoftBrush, SuccessBrush, SuccessSoftBrush;
        public SolidBrush WarningBrush, WarningSoftBrush, DangerBrush, DangerSoftBrush;
        public SolidBrush InputBrush, ButtonBackBrush;

        private bool disposed;

        public static Theme Get(bool dark)
        {
            Theme t = new Theme();
            t.Dark = dark;
            if (dark)
            {
                t.Back = Color.FromArgb(15, 19, 28);
                t.Surface = Color.FromArgb(23, 29, 43);
                t.CardHeader = Color.FromArgb(27, 34, 51);
                t.Nav = Color.FromArgb(11, 15, 23);
                t.NavHover = Color.FromArgb(24, 31, 47);
                t.NavActive = Color.FromArgb(34, 42, 66);
                t.Text = Color.FromArgb(241, 245, 249);
                t.Muted = Color.FromArgb(156, 169, 193);
                t.Accent = Color.FromArgb(99, 102, 241);
                t.AccentHover = Color.FromArgb(119, 122, 248);
                t.AccentSoft = Color.FromArgb(38, 42, 74);
                t.Success = Color.FromArgb(16, 185, 129);
                t.SuccessSoft = Color.FromArgb(17, 45, 41);
                t.Warning = Color.FromArgb(245, 158, 11);
                t.WarningSoft = Color.FromArgb(52, 41, 22);
                t.Danger = Color.FromArgb(225, 29, 72);
                t.DangerHover = Color.FromArgb(244, 63, 94);
                t.DangerSoft = Color.FromArgb(58, 25, 38);
                t.Input = Color.FromArgb(15, 21, 35);
                t.Border = Color.FromArgb(39, 49, 71);
                t.BorderStrong = Color.FromArgb(58, 71, 102);
                t.ButtonBack = Color.FromArgb(34, 43, 62);
            }
            else
            {
                t.Back = Color.FromArgb(244, 246, 250);
                t.Surface = Color.White;
                t.CardHeader = Color.FromArgb(248, 250, 253);
                t.Nav = Color.FromArgb(236, 239, 246);
                t.NavHover = Color.FromArgb(224, 229, 242);
                t.NavActive = Color.FromArgb(219, 225, 252);
                t.Text = Color.FromArgb(15, 23, 42);
                t.Muted = Color.FromArgb(100, 116, 139);
                t.Accent = Color.FromArgb(79, 70, 229);
                t.AccentHover = Color.FromArgb(67, 56, 202);
                t.AccentSoft = Color.FromArgb(238, 242, 255);
                t.Success = Color.FromArgb(5, 150, 105);
                t.SuccessSoft = Color.FromArgb(236, 253, 245);
                t.Warning = Color.FromArgb(217, 119, 6);
                t.WarningSoft = Color.FromArgb(255, 251, 235);
                t.Danger = Color.FromArgb(220, 38, 38);
                t.DangerHover = Color.FromArgb(185, 28, 28);
                t.DangerSoft = Color.FromArgb(254, 242, 242);
                t.Input = Color.FromArgb(248, 250, 252);
                t.Border = Color.FromArgb(226, 232, 240);
                t.BorderStrong = Color.FromArgb(203, 213, 225);
                t.ButtonBack = Color.FromArgb(241, 245, 249);
            }

            t.BorderPen = new Pen(t.Border, 1f);
            t.BorderStrongPen = new Pen(t.BorderStrong, 1f);
            t.CheckTickPen = new Pen(Color.White, 2f);
            t.SurfaceBrush = new SolidBrush(t.Surface);
            t.CardHeaderBrush = new SolidBrush(t.CardHeader);
            t.NavBrush = new SolidBrush(t.Nav);
            t.NavHoverBrush = new SolidBrush(t.NavHover);
            t.NavActiveBrush = new SolidBrush(t.NavActive);
            t.AccentBrush = new SolidBrush(t.Accent);
            t.AccentSoftBrush = new SolidBrush(t.AccentSoft);
            t.SuccessBrush = new SolidBrush(t.Success);
            t.SuccessSoftBrush = new SolidBrush(t.SuccessSoft);
            t.WarningBrush = new SolidBrush(t.Warning);
            t.WarningSoftBrush = new SolidBrush(t.WarningSoft);
            t.DangerBrush = new SolidBrush(t.Danger);
            t.DangerSoftBrush = new SolidBrush(t.DangerSoft);
            t.InputBrush = new SolidBrush(t.Input);
            t.ButtonBackBrush = new SolidBrush(t.ButtonBack);
            return t;
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            BorderPen.Dispose();
            BorderStrongPen.Dispose();
            CheckTickPen.Dispose();
            SurfaceBrush.Dispose();
            CardHeaderBrush.Dispose();
            NavBrush.Dispose();
            NavHoverBrush.Dispose();
            NavActiveBrush.Dispose();
            AccentBrush.Dispose();
            AccentSoftBrush.Dispose();
            SuccessBrush.Dispose();
            SuccessSoftBrush.Dispose();
            WarningBrush.Dispose();
            WarningSoftBrush.Dispose();
            DangerBrush.Dispose();
            DangerSoftBrush.Dispose();
            InputBrush.Dispose();
            ButtonBackBrush.Dispose();
        }

        public static GraphicsPath RoundedRect(RectangleF r, float radius)
        {
            float d = radius * 2f;
            GraphicsPath p = new GraphicsPath();
            if (d > r.Width) d = r.Width;
            if (d > r.Height) d = r.Height;
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        public void Apply(Control c)
        {
            if (c == null || disposed) return;
            string role = c.Tag as string;

            if (c is Form)
            {
                c.BackColor = Back;
                c.ForeColor = Text;
            }
            else if (c is NavItem)
            {
                ((NavItem)c).Theme = this;
                c.Invalidate();
            }
            else if (c is CardPanel)
            {
                CardPanel cp = (CardPanel)c;
                cp.Theme = this;
                cp.BackColor = Surface;
                cp.ForeColor = Text;
                cp.Invalidate();
            }
            else if (c is StatusBadge)
            {
                ((StatusBadge)c).Theme = this;
                c.Invalidate();
            }
            else if (role == "nav")
            {
                c.BackColor = Nav;
            }
            else if (role == "card" || role == "surface")
            {
                c.BackColor = Surface;
                c.ForeColor = Text;
            }
            else if (c is Button)
            {
                Button b = (Button)c;
                b.FlatStyle = FlatStyle.Flat;
                b.UseVisualStyleBackColor = false;
                b.Cursor = Cursors.Hand;
                if (role == "accent" || role == "danger" || role == "success")
                {
                    Color bg = role == "accent" ? Accent : role == "success" ? Success : Danger;
                    Color hov = role == "accent" ? AccentHover : role == "success" ? ControlPaint.Light(Success, 0.1f) : DangerHover;
                    b.BackColor = bg;
                    b.ForeColor = Color.White;
                    b.FlatAppearance.BorderSize = 0;
                    b.FlatAppearance.MouseOverBackColor = hov;
                    b.FlatAppearance.MouseDownBackColor = ControlPaint.Dark(bg, 0.1f);
                }
                else
                {
                    b.BackColor = ButtonBack;
                    b.ForeColor = Text;
                    b.FlatAppearance.BorderSize = 1;
                    b.FlatAppearance.BorderColor = BorderStrong;
                    b.FlatAppearance.MouseOverBackColor = NavHover;
                    b.FlatAppearance.MouseDownBackColor = NavActive;
                }
            }
            else if (c is ComboBox)
            {
                ComboBox cb = (ComboBox)c;
                cb.FlatStyle = FlatStyle.Flat;
                cb.BackColor = Input;
                cb.ForeColor = Text;
            }
            else if (c is TextBox || c is NumericUpDown || c is ListView)
            {
                c.BackColor = Input;
                c.ForeColor = Text;
                ListView list = c as ListView;
                if (list != null) list.GridLines = false;
            }
            else if (c is LinkLabel)
            {
                LinkLabel l = (LinkLabel)c;
                l.LinkColor = Accent;
                l.ActiveLinkColor = AccentHover;
                l.VisitedLinkColor = Accent;
                l.BackColor = Color.Transparent;
            }
            else if (c is Label)
            {
                c.ForeColor = role == "muted" ? Muted :
                              role == "accenttext" ? Accent :
                              role == "successtext" ? Success :
                              role == "warningtext" ? Warning :
                              role == "dangertext" ? Danger : Text;
                c.BackColor = Color.Transparent;
            }
            else if (c is CheckBox || c is RadioButton)
            {
                ButtonBase b = (ButtonBase)c;
                b.FlatStyle = FlatStyle.Flat;
                b.FlatAppearance.BorderColor = BorderStrong;
                b.FlatAppearance.CheckedBackColor = AccentSoft;
                c.ForeColor = Text;
                c.BackColor = Color.Transparent;
            }
            else if (c is PictureBox)
            {
                c.BackColor = role == "qr" ? Color.White : Color.Transparent;
            }
            else
            {
                if (c.Parent is CardPanel) c.BackColor = Surface;
                else c.ResetBackColor();
                c.ForeColor = Text;
            }

            foreach (Control child in c.Controls)
                Apply(child);
        }
    }

    internal sealed class SmoothPanel : Panel
    {
        public SmoothPanel()
        {
            DoubleBuffered = true;
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint, true);
        }
    }

    internal sealed class SmoothFlowPanel : FlowLayoutPanel
    {
        public SmoothFlowPanel()
        {
            DoubleBuffered = true;
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint, true);
        }
    }

    internal sealed class SmoothListView : ListView
    {
        public SmoothListView()
        {
            DoubleBuffered = true;
        }
    }

    /// <summary>Rounded, double-buffered corporate card container using cached GDI resources.</summary>
    internal sealed class CardPanel : FlowLayoutPanel
    {
        public Theme Theme;
        public readonly List<Control> FillControls = new List<Control>();
        public readonly List<Label> WrapLabels = new List<Label>();
        public bool AccentTop;

        public CardPanel()
        {
            DoubleBuffered = true;
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.ResizeRedraw, true);
            AutoSize = true;
            AutoSizeMode = AutoSizeMode.GrowAndShrink;
            WrapContents = false;
            FlowDirection = FlowDirection.TopDown;
            Padding = new Padding(22, 16, 22, 18);
            Margin = new Padding(0, 0, 0, 14);
            Tag = "card";
        }

        public void SetCardWidth(int cardWidth)
        {
            int inner = Math.Max(300, cardWidth - Padding.Horizontal);
            MinimumSize = new Size(cardWidth, 0);
            MaximumSize = new Size(cardWidth, 0);
            foreach (Control c in FillControls)
                c.Width = inner;
            foreach (Label lbl in WrapLabels)
                lbl.MaximumSize = new Size(inner, 0);
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            if (Theme == null || Width < 4 || Height < 4)
            {
                base.OnPaintBackground(e);
                return;
            }
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Theme.Back);

            RectangleF rect = new RectangleF(0.5f, 0.5f, Width - 2f, Height - 2f);
            using (GraphicsPath path = Theme.RoundedRect(rect, 10f))
            {
                g.FillPath(Theme.SurfaceBrush, path);
                if (AccentTop)
                {
                    Region prev = g.Clip;
                    g.SetClip(path);
                    g.FillRectangle(Theme.AccentBrush, 0, 0, Width, 3);
                    g.Clip = prev;
                }
                g.DrawPath(Theme.BorderPen, path);
            }
        }
    }

    internal enum BadgeTone { Neutral, Accent, Success, Warning, Danger }

    /// <summary>Compact rounded pill badge with a colored status dot using cached GDI brushes.</summary>
    internal sealed class StatusBadge : Control
    {
        public Theme Theme;
        private BadgeTone tone = BadgeTone.Neutral;

        public StatusBadge()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Height = 26;
            Font = Fonts.SmallBold;
            Margin = new Padding(0, 4, 10, 4);
            Padding = new Padding(10, 0, 10, 0);
        }

        public BadgeTone Tone
        {
            get { return tone; }
            set { if (tone != value) { tone = value; Invalidate(); } }
        }

        public override string Text
        {
            get { return base.Text; }
            set
            {
                if (base.Text == value) return;
                base.Text = value;
                ResizeToFit();
                Invalidate();
            }
        }

        private void ResizeToFit()
        {
            Size sz = TextRenderer.MeasureText(Text ?? "", Font);
            Width = Math.Max(68, sz.Width + 32);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            if (Theme == null) return;
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Parent != null ? Parent.BackColor : Theme.Surface);

            Brush bg, dot;
            Color fg;
            switch (tone)
            {
                case BadgeTone.Accent: bg = Theme.AccentSoftBrush; fg = Theme.Accent; dot = Theme.AccentBrush; break;
                case BadgeTone.Success: bg = Theme.SuccessSoftBrush; fg = Theme.Success; dot = Theme.SuccessBrush; break;
                case BadgeTone.Warning: bg = Theme.WarningSoftBrush; fg = Theme.Warning; dot = Theme.WarningBrush; break;
                case BadgeTone.Danger: bg = Theme.DangerSoftBrush; fg = Theme.Danger; dot = Theme.DangerBrush; break;
                default: bg = Theme.ButtonBackBrush; fg = Theme.Muted; dot = Theme.ButtonBackBrush; break;
            }

            RectangleF rect = new RectangleF(0.5f, 0.5f, Width - 2f, Height - 2f);
            using (GraphicsPath path = Theme.RoundedRect(rect, (Height - 2f) / 2f))
                g.FillPath(bg, path);

            if (tone == BadgeTone.Neutral)
            {
                using (SolidBrush neutralDot = new SolidBrush(Theme.Muted))
                    g.FillEllipse(neutralDot, 10, (Height - 7) / 2, 7, 7);
            }
            else
            {
                g.FillEllipse(dot, 10, (Height - 7) / 2, 7, 7);
            }
            TextRenderer.DrawText(g, Text ?? "", Font,
                new Rectangle(21, 0, Width - 26, Height), fg,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine);
        }
    }

    internal sealed class ThemeColorTable : ProfessionalColorTable
    {
        private readonly Theme theme;
        public ThemeColorTable(Theme theme) { this.theme = theme; UseSystemColors = false; }
        public override Color ToolStripDropDownBackground { get { return theme.Surface; } }
        public override Color MenuBorder { get { return theme.Border; } }
        public override Color MenuItemBorder { get { return theme.Accent; } }
        public override Color MenuItemSelected { get { return theme.NavHover; } }
        public override Color MenuItemSelectedGradientBegin { get { return theme.NavHover; } }
        public override Color MenuItemSelectedGradientEnd { get { return theme.NavActive; } }
        public override Color MenuItemPressedGradientBegin { get { return theme.NavActive; } }
        public override Color MenuItemPressedGradientEnd { get { return theme.NavActive; } }
        public override Color ImageMarginGradientBegin { get { return theme.Surface; } }
        public override Color ImageMarginGradientMiddle { get { return theme.Surface; } }
        public override Color ImageMarginGradientEnd { get { return theme.Surface; } }
        public override Color SeparatorDark { get { return theme.Border; } }
    }

    internal static class Fonts
    {
        public static readonly Font Body = new Font("Segoe UI", 9.75f);
        public static readonly Font Bold = new Font("Segoe UI Semibold", 10f);
        public static readonly Font Section = new Font("Segoe UI Semibold", 10.75f);
        public static readonly Font Header = new Font("Segoe UI Semibold", 18.5f);
        public static readonly Font Big = new Font("Segoe UI Light", 28f);
        public static readonly Font Brand = new Font("Segoe UI Semibold", 15.5f);
        public static readonly Font Small = new Font("Segoe UI", 8.5f);
        public static readonly Font SmallBold = new Font("Segoe UI Semibold", 8.25f);
        public static readonly Font Mono = new Font("Consolas", 8.75f);
        public static readonly Font Icons = PickIconFont();

        private static Font PickIconFont()
        {
            foreach (string name in new[] { "Segoe Fluent Icons", "Segoe MDL2 Assets" })
            {
                Font f = new Font(name, 12.5f);
                if (f.Name == name) return f;
                f.Dispose();
            }
            return null;
        }
    }

    /// <summary>Sidebar navigation item with cached GDI brushes, rounded pill highlight and ActiveDot.</summary>
    internal sealed class NavItem : Control
    {
        private bool hover;
        private bool selected;
        private bool focused;
        private bool activeDot;
        public string Glyph;
        public Theme Theme;

        public NavItem()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Cursor = Cursors.Hand;
            TabStop = true;
            AccessibleRole = AccessibleRole.PushButton;
            Height = 46;
            Margin = new Padding(0, 1, 0, 1);
        }

        public bool Selected { get { return selected; } set { if (selected != value) { selected = value; Invalidate(); } } }
        public bool ActiveDot { get { return activeDot; } set { if (activeDot != value) { activeDot = value; Invalidate(); } } }

        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnTextChanged(EventArgs e) { AccessibleName = Text; Invalidate(); base.OnTextChanged(e); }
        protected override void OnGotFocus(EventArgs e) { focused = true; Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { focused = false; Invalidate(); base.OnLostFocus(e); }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space)
            {
                OnClick(EventArgs.Empty);
                e.Handled = true;
                e.SuppressKeyPress = true;
            }
            base.OnKeyDown(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            if (Theme == null) return;
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Theme.Nav);

            if (selected || hover)
            {
                RectangleF pill = new RectangleF(10, 3, Width - 20, Height - 6);
                using (GraphicsPath path = Theme.RoundedRect(pill, 8f))
                    g.FillPath(selected ? Theme.NavActiveBrush : Theme.NavHoverBrush, path);
            }
            if (selected)
            {
                using (GraphicsPath bar = Theme.RoundedRect(new RectangleF(10, 12, 3.5f, Height - 24), 2f))
                    g.FillPath(Theme.AccentBrush, bar);
            }

            Color fg = selected ? Theme.Text : Theme.Muted;
            if (Fonts.Icons != null && !string.IsNullOrEmpty(Glyph))
            {
                TextRenderer.DrawText(g, Glyph, Fonts.Icons, new Rectangle(20, 0, 26, Height),
                    selected ? Theme.Accent : fg,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            }
            int rightReserve = activeDot ? 28 : 16;
            TextRenderer.DrawText(g, Text, selected ? Fonts.Bold : Fonts.Body,
                new Rectangle(52, 0, Width - 52 - rightReserve, Height), fg,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine);

            if (activeDot)
                g.FillEllipse(Theme.SuccessBrush, Width - 24, (Height - 8) / 2, 8, 8);

            if (focused)
                ControlPaint.DrawFocusRectangle(g, Rectangle.Inflate(ClientRectangle, -12, -5), Theme.Text,
                    selected ? Theme.NavActive : Theme.Nav);
        }
    }

    internal sealed class WarningForm : Form
    {
        private readonly Label message;
        private readonly Label countdown;
        private readonly Button cancel;
        private readonly Button now;

        public event EventHandler CancelClicked;
        public event EventHandler NowClicked;

        public WarningForm(Theme theme, Icon icon)
        {
            SuspendLayout();
            Text = AppInfo.Name;
            Icon = icon;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            TopMost = true;
            ShowInTaskbar = true;
            StartPosition = FormStartPosition.CenterScreen;
            AutoScaleMode = AutoScaleMode.Dpi;
            AutoScaleDimensions = new SizeF(96f, 96f);
            ClientSize = new Size(440, 196);
            Font = Fonts.Body;

            message = new Label { AutoSize = false, Location = new Point(22, 18), Size = new Size(396, 44), Font = Fonts.Bold };
            countdown = new Label { AutoSize = false, Location = new Point(22, 58), Size = new Size(396, 58), Font = Fonts.Big, Tag = "accenttext" };
            cancel = new Button { Location = new Point(22, 134), Size = new Size(192, 40), Tag = "accent", Font = Fonts.Bold };
            now = new Button { Location = new Point(226, 134), Size = new Size(192, 40) };
            cancel.Click += delegate { if (CancelClicked != null) CancelClicked(this, EventArgs.Empty); };
            now.Click += delegate { if (NowClicked != null) NowClicked(this, EventArgs.Empty); };
            Controls.AddRange(new Control[] { message, countdown, cancel, now });
            AcceptButton = cancel;
            theme.Apply(this);
            ResumeLayout(false);
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Native.SetDarkTitleBar(Handle, BackColor.GetBrightness() < 0.5f);
        }

        public void ShowState(string actionName, int secondsLeft)
        {
            message.Text = Lang.F("sd_warn_msg", actionName);
            countdown.Text = TimeSpan.FromSeconds(Math.Max(0, secondsLeft)).ToString(@"m\:ss");
            cancel.Text = Lang.T("sd_cancel");
            now.Text = Lang.T("sd_now");
        }

        public void ApplyTheme(Theme theme)
        {
            if (theme == null) return;
            theme.Apply(this);
            if (IsHandleCreated) Native.SetDarkTitleBar(Handle, theme.Dark);
        }
    }

    internal sealed class ToastForm : Form
    {
        private static int openCount;
        private readonly Panel bar;

        public ToastForm(Theme theme, string title, string text)
        {
            SuspendLayout();
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            AutoScaleMode = AutoScaleMode.Dpi;
            AutoScaleDimensions = new SizeF(96f, 96f);
            Size = new Size(368, 128);
            Font = Fonts.Body;
            Padding = new Padding(1);

            Panel inner = new Panel { Dock = DockStyle.Fill, Tag = "card" };
            bar = new Panel { Dock = DockStyle.Left, Width = 4, BackColor = theme.Accent };
            Label t = new Label { Text = title, Font = Fonts.Bold, Tag = "accenttext", AutoSize = false, Location = new Point(18, 12), Size = new Size(330, 22) };
            Label m = new Label { Text = text, AutoSize = false, Location = new Point(18, 36), Size = new Size(332, 46) };
            Button ok = new Button { Text = Lang.T("rm_close"), Tag = "accent", Size = new Size(88, 30), Location = new Point(262, 86) };
            ok.Click += delegate { Close(); };
            inner.Controls.AddRange(new Control[] { bar, t, m, ok });
            Controls.Add(inner);
            ApplyTheme(theme);
            ResumeLayout(false);

            Rectangle wa = Screen.PrimaryScreen.WorkingArea;
            int offset = (openCount % 4) * (Height + 10);
            Location = new Point(wa.Right - Width - 16, wa.Bottom - Height - 16 - offset);
            openCount++;
        }

        public void ApplyTheme(Theme theme)
        {
            if (theme == null) return;
            theme.Apply(this);
            bar.BackColor = theme.Accent;
            BackColor = theme.BorderStrong;
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            openCount = Math.Max(0, openCount - 1);
            base.OnFormClosed(e);
        }
    }

    internal sealed class IncomingTransferDialog : Form
    {
        public IncomingDecision Decision = IncomingDecision.Decline;
        private readonly System.Windows.Forms.Timer countdownTimer;
        private readonly Button btnDecline;
        private int secondsLeft = 45;

        public IncomingTransferDialog(Theme theme, Icon icon, IncomingTransferRequest req)
        {
            SuspendLayout();
            Text = Lang.T("dr_incoming_title");
            Icon = icon;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            TopMost = true;
            ShowInTaskbar = true;
            StartPosition = FormStartPosition.CenterScreen;
            AutoScaleMode = AutoScaleMode.Dpi;
            AutoScaleDimensions = new SizeF(96f, 96f);
            ClientSize = new Size(490, 290);
            Font = Fonts.Body;

            StatusBadge trustBadge = new StatusBadge
            {
                Location = new Point(20, 16),
                Text = Lang.T(req.IsTrusted ? "dr_trusted" : "dr_unknown"),
                Tone = req.IsTrusted ? BadgeTone.Success : BadgeTone.Warning
            };
            Label lblMsg = new Label
            {
                AutoSize = false, Location = new Point(20, 48), Size = new Size(450, 40), Font = Fonts.Bold,
                Text = Lang.F("dr_incoming_msg", req.SenderName,
                    string.IsNullOrEmpty(req.SenderDevice) ? req.SenderIp : req.SenderDevice + " · " + req.SenderIp)
            };
            Label lblSummary = new Label
            {
                AutoSize = true, Location = new Point(20, 90), Tag = "accenttext", Font = Fonts.SmallBold,
                Text = Lang.F("dr_incoming_files", req.FileNames.Count, DropUtil.FormatBytes(req.TotalBytes))
            };
            TextBox txtFiles = new TextBox
            {
                Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical,
                Location = new Point(20, 114), Size = new Size(450, 102), BorderStyle = BorderStyle.FixedSingle,
                Text = !string.IsNullOrEmpty(req.TextPreview) ? req.TextPreview : string.Join("\r\n", req.FileNames.ToArray())
            };

            Button btnAccept = new Button { Text = Lang.T("dr_accept"), Tag = "accent", Font = Fonts.Bold, Location = new Point(20, 232), Size = new Size(124, 38) };
            Button btnTrust = new Button
            {
                Text = Lang.T("dr_accept_trust"), Tag = "success", Font = Fonts.SmallBold,
                Location = new Point(152, 232), Size = new Size(184, 38),
                Visible = !req.IsTrusted && !string.IsNullOrEmpty(req.Fingerprint)
            };
            btnDecline = new Button { Text = Lang.T("dr_decline") + " (45)", Location = new Point(344, 232), Size = new Size(126, 38) };

            btnAccept.Click += delegate { Decision = IncomingDecision.Accept; Close(); };
            btnTrust.Click += delegate { Decision = IncomingDecision.AcceptAndTrust; Close(); };
            btnDecline.Click += delegate { Decision = IncomingDecision.Decline; Close(); };

            Controls.AddRange(new Control[] { trustBadge, lblMsg, lblSummary, txtFiles, btnAccept, btnTrust, btnDecline });
            AcceptButton = btnAccept;
            CancelButton = btnDecline;
            theme.Apply(this);

            countdownTimer = new System.Windows.Forms.Timer { Interval = 1000 };
            countdownTimer.Tick += delegate
            {
                secondsLeft--;
                if (secondsLeft <= 0) { countdownTimer.Stop(); Decision = IncomingDecision.Decline; Close(); }
                else btnDecline.Text = Lang.T("dr_decline") + " (" + secondsLeft + ")";
            };
            countdownTimer.Start();
            ResumeLayout(false);
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Native.SetDarkTitleBar(Handle, BackColor.GetBrightness() < 0.5f);
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            countdownTimer.Stop();
            countdownTimer.Dispose();
            base.OnFormClosed(e);
        }
    }
}
