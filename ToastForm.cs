using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace ClipLite
{
    /// <summary>
    /// Lightweight in-app copy/startup toast with Win11 Fluent theming.
    /// Does not steal focus and always appears regardless of Windows Focus Assist.
    /// </summary>
    public class ToastForm : Form
    {
        private const int LogicalWidth = 300;
        private const int LogicalHeight = 58;
        private const int LifeMs = 1800;
        private const int FadeOutMs = 260;

        private readonly Timer _timer;
        private readonly Font _titleFont;
        private readonly Font _detailFont;
        private DateTime _shownAt;
        private string _detail;
        private string _title;
        private bool _isStartup;
        private bool _closing;

        /// <summary>"cursor" (default) or "bottom".</summary>
        public string PositionMode { get; set; }

        public ToastForm()
        {
            PositionMode = "cursor";
            _title = "已复制到剪贴板";
            this.FormBorderStyle = FormBorderStyle.None;
            this.ShowInTaskbar = false;
            this.TopMost = true;
            this.AutoScaleMode = AutoScaleMode.None;
            this.StartPosition = FormStartPosition.Manual;
            this.AllowTransparency = true;
            this.Opacity = 0;
            this.SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
                | ControlStyles.ResizeRedraw, true);

            _titleFont = UiTheme.CreateFont(9.5F, FontStyle.Bold);
            _detailFont = UiTheme.CreateFont(8F, FontStyle.Regular);

            _timer = new Timer { Interval = 15 };
            _timer.Tick += OnTimerTick;

            float scale = UiTheme.GetDpiScale(this);
            this.Size = new Size(UiTheme.Scale(LogicalWidth, scale), UiTheme.Scale(LogicalHeight, scale));
            this.BackColor = UiTheme.Current.Surface;
        }

        protected override bool ShowWithoutActivation
        {
            get { return true; }
        }

        protected override CreateParams CreateParams
        {
            get
            {
                const int CS_DROPSHADOW = 0x00020000;
                const int WS_EX_NOACTIVATE = 0x08000000;
                const int WS_EX_TOOLWINDOW = 0x00000080;

                var cp = base.CreateParams;
                cp.ClassStyle |= CS_DROPSHADOW;
                cp.ExStyle |= WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW;
                return cp;
            }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            UiTheme.ApplyWindowFrame(this, 10);
        }

        public void ShowToast(string preview)
        {
            ShowToast(preview, "已复制到剪贴板", false);
        }

        public void ShowToast(string preview, string title)
        {
            ShowToast(preview, title, false);
        }

        public void ShowToast(string preview, string title, bool isStartup)
        {
            _isStartup = isStartup;
            _title = string.IsNullOrEmpty(title) ? "已复制到剪贴板" : title;
            _detail = preview ?? "";
            this.BackColor = UiTheme.Current.Surface;

            float scale = UiTheme.GetDpiScale(this);
            int targetH = _detail.Length > 0 ? UiTheme.Scale(LogicalHeight, scale) : UiTheme.Scale(50, scale);
            this.Size = new Size(UiTheme.Scale(LogicalWidth, scale), targetH);

            Rectangle area = Screen.FromPoint(Cursor.Position).WorkingArea;
            int margin = UiTheme.Scale(12, scale);
            if (string.Equals(PositionMode, "bottom", StringComparison.OrdinalIgnoreCase))
            {
                int bottomMargin = UiTheme.Scale(56, scale);
                int centeredX = area.Left + (area.Width - Width) / 2;
                int bottomY = area.Bottom - Height - bottomMargin;
                if (bottomY < area.Top + margin) bottomY = area.Top + margin;
                this.Location = new Point(centeredX, bottomY);
            }
            else
            {
                int offset = UiTheme.Scale(16, scale);
                int x = Cursor.Position.X + offset;
                int y = Cursor.Position.Y + offset;
                if (x + Width > area.Right - margin) x = Cursor.Position.X - Width - offset;
                if (y + Height > area.Bottom - margin) y = Cursor.Position.Y - Height - offset;
                if (x < area.Left + margin) x = area.Left + margin;
                if (y < area.Top + margin) y = area.Top + margin;
                this.Location = new Point(x, y);
            }

            _closing = false;
            _shownAt = DateTime.Now;
            this.Opacity = 0.96;
            if (!this.Visible)
                this.Show();
            if (IsHandleCreated)
                UiTheme.ApplyWindowFrame(this, 10);
            this.BringToFront();
            _timer.Stop();
            _timer.Start();
            this.Invalidate();
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            if (IsHandleCreated)
                UiTheme.ApplyWindowFrame(this, 10);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var p = UiTheme.Current;
            float scale = UiTheme.GetDpiScale(this);

            using (var fill = new SolidBrush(p.Surface))
                g.FillRectangle(fill, ClientRectangle);

            using (var pen = new Pen(p.Border))
                g.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);

            int iconSize = UiTheme.Scale(28, scale);
            int iconX = UiTheme.Scale(14, scale);
            int iconY = (Height - iconSize) / 2;

            if (_isStartup)
            {
                using (var fill = new SolidBrush(p.AccentSoft))
                    g.FillEllipse(fill, iconX, iconY, iconSize, iconSize);
                float pad = iconSize * 0.22f;
                UiTheme.DrawClipboardLogo(g,
                    new RectangleF(iconX + pad, iconY + pad, iconSize - pad * 2, iconSize - pad * 2),
                    Color.Transparent, p.Accent);
            }
            else
            {
                using (var fill = new SolidBrush(p.SuccessBg))
                    g.FillEllipse(fill, iconX, iconY, iconSize, iconSize);
                using (var pen = new Pen(p.Success, Math.Max(2.0f, 2.2f * scale)))
                {
                    pen.StartCap = LineCap.Round;
                    pen.EndCap = LineCap.Round;
                    pen.LineJoin = LineJoin.Round;
                    g.DrawLines(pen, new PointF[]
                    {
                        new PointF(iconX + iconSize * 0.26f, iconY + iconSize * 0.50f),
                        new PointF(iconX + iconSize * 0.44f, iconY + iconSize * 0.68f),
                        new PointF(iconX + iconSize * 0.75f, iconY + iconSize * 0.32f)
                    });
                }
            }

            int textX = iconX + iconSize + UiTheme.Scale(12, scale);
            int textWidth = Math.Max(20, Width - textX - UiTheme.Scale(12, scale));
            int titleH = UiTheme.Scale(18, scale);
            int detailH = UiTheme.Scale(17, scale);
            int titleY = _detail.Length > 0 ? UiTheme.Scale(10, scale) : (Height - titleH) / 2;

            TextRenderer.DrawText(g, _title, _titleFont,
                new Rectangle(textX, titleY, textWidth, titleH), p.TextPrimary,
                TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);

            if (_detail.Length > 0)
            {
                TextRenderer.DrawText(g, _detail, _detailFont,
                    new Rectangle(textX, titleY + titleH + UiTheme.Scale(2, scale), textWidth, detailH), p.TextSecondary,
                    TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine
                    | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
            }
        }

        private void OnTimerTick(object sender, EventArgs e)
        {
            int elapsed = (int)(DateTime.Now - _shownAt).TotalMilliseconds;
            if (elapsed >= LifeMs)
            {
                CloseToast();
                return;
            }

            if (elapsed > LifeMs - FadeOutMs)
                this.Opacity = 0.96 * (LifeMs - elapsed) / FadeOutMs;
            else
                this.Opacity = 0.96;
        }

        private void CloseToast()
        {
            if (_closing) return;
            _closing = true;
            _timer.Stop();
            this.Hide();
            this.Opacity = 0;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                if (_timer != null) _timer.Dispose();
                if (_titleFont != null) _titleFont.Dispose();
                if (_detailFont != null) _detailFont.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
