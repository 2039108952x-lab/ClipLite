using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Microsoft.Win32;

namespace ClipLite
{
    internal class ThemePalette
    {
        public Color Surface;
        public Color Canvas;
        public Color Card;
        public Color CardHover;
        public Color CardSelected;
        public Color ControlBg;
        public Color InputBg;
        public Color Border;
        public Color BorderSoft;
        public Color TextPrimary;
        public Color TextSecondary;
        public Color TextMuted;
        public Color Accent;
        public Color AccentHover;
        public Color AccentBar;
        public Color AccentSoft;
        public Color AccentText;
        public Color AccentButtonBg;
        public Color AccentButtonText;
        public Color BadgeBg;
        public Color BadgeText;
        public Color PinBg;
        public Color PinText;
        public Color Success;
        public Color SuccessBg;
        public Color Danger;
        public Color DangerBg;
        public Color DangerBorder;
        public Color HighlightBg;
        public Color HighlightText;
        public Color ScrollThumb;
        public Color ScrollHover;
        public Color SwitchOff;
        public Color SwitchKnob;
        public Color FooterBg;
    }

    internal enum FluentButtonVariant
    {
        Primary,
        Secondary,
        Danger,
        Ghost
    }

    internal enum FluentIconKind
    {
        Pause,
        Play,
        Settings,
        Close,
        Resize,
        Search,
        Preview,
        Pin,
        Copy,
        Delete
    }

    /// <summary>Win11 Fluent dual-theme engine, Per-Monitor DPI helpers, DWM frame integration and custom controls.</summary>
    internal static class UiTheme
    {
        private const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;
        private const int DWMWA_WINDOW_CORNER_PREFERENCE = 33;
        private const int DWMWCP_ROUND = 2;

        [DllImport("user32.dll")]
        private static extern bool SetProcessDPIAware();

        [DllImport("shcore.dll")]
        private static extern int SetProcessDpiAwareness(int awareness);

        [DllImport("user32.dll")]
        private static extern bool SetProcessDpiAwarenessContext(IntPtr dpiContext);

        [DllImport("user32.dll")]
        private static extern uint GetDpiForWindow(IntPtr hwnd);

        [DllImport("user32.dll")]
        private static extern IntPtr MonitorFromPoint(POINT pt, uint dwFlags);

        [DllImport("shcore.dll")]
        private static extern int GetDpiForMonitor(IntPtr hmonitor, int dpiType, out uint dpiX, out uint dpiY);

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

        [StructLayout(LayoutKind.Sequential)]
        private struct POINT
        {
            public int X;
            public int Y;
        }

        private static readonly ThemePalette LightPalette = new ThemePalette
        {
            Surface = Color.FromArgb(255, 255, 255),
            Canvas = Color.FromArgb(245, 247, 250),
            Card = Color.FromArgb(255, 255, 255),
            CardHover = Color.FromArgb(242, 245, 250),
            CardSelected = Color.FromArgb(235, 243, 254),
            ControlBg = Color.FromArgb(243, 245, 248),
            InputBg = Color.FromArgb(247, 248, 250),
            Border = Color.FromArgb(226, 230, 237),
            BorderSoft = Color.FromArgb(238, 241, 245),
            TextPrimary = Color.FromArgb(26, 32, 44),
            TextSecondary = Color.FromArgb(90, 101, 119),
            TextMuted = Color.FromArgb(138, 148, 166),
            Accent = Color.FromArgb(15, 108, 189),
            AccentHover = Color.FromArgb(17, 94, 163),
            AccentBar = Color.FromArgb(15, 108, 189),
            AccentSoft = Color.FromArgb(235, 243, 254),
            AccentText = Color.FromArgb(15, 84, 140),
            AccentButtonBg = Color.FromArgb(15, 108, 189),
            AccentButtonText = Color.White,
            BadgeBg = Color.FromArgb(241, 244, 248),
            BadgeText = Color.FromArgb(74, 85, 104),
            PinBg = Color.FromArgb(255, 244, 229),
            PinText = Color.FromArgb(180, 83, 9),
            Success = Color.FromArgb(16, 124, 16),
            SuccessBg = Color.FromArgb(230, 244, 234),
            Danger = Color.FromArgb(196, 43, 28),
            DangerBg = Color.FromArgb(253, 231, 233),
            DangerBorder = Color.FromArgb(245, 194, 199),
            HighlightBg = Color.FromArgb(255, 232, 153),
            HighlightText = Color.FromArgb(11, 74, 158),
            ScrollThumb = Color.FromArgb(48, 26, 32, 44),
            ScrollHover = Color.FromArgb(90, 26, 32, 44),
            SwitchOff = Color.FromArgb(138, 148, 166),
            SwitchKnob = Color.White,
            FooterBg = Color.FromArgb(250, 251, 253)
        };

        private static readonly ThemePalette DarkPalette = new ThemePalette
        {
            Surface = Color.FromArgb(32, 33, 36),
            Canvas = Color.FromArgb(24, 25, 27),
            Card = Color.FromArgb(40, 41, 45),
            CardHover = Color.FromArgb(48, 50, 55),
            CardSelected = Color.FromArgb(30, 50, 74),
            ControlBg = Color.FromArgb(44, 46, 51),
            InputBg = Color.FromArgb(27, 28, 31),
            Border = Color.FromArgb(56, 59, 66),
            BorderSoft = Color.FromArgb(46, 48, 54),
            TextPrimary = Color.FromArgb(241, 243, 245),
            TextSecondary = Color.FromArgb(176, 183, 195),
            TextMuted = Color.FromArgb(126, 134, 148),
            Accent = Color.FromArgb(76, 194, 255),
            AccentHover = Color.FromArgb(103, 204, 255),
            AccentBar = Color.FromArgb(76, 194, 255),
            AccentSoft = Color.FromArgb(30, 50, 74),
            AccentText = Color.FromArgb(124, 212, 255),
            AccentButtonBg = Color.FromArgb(76, 194, 255),
            AccentButtonText = Color.FromArgb(16, 20, 26),
            BadgeBg = Color.FromArgb(50, 53, 59),
            BadgeText = Color.FromArgb(196, 203, 214),
            PinBg = Color.FromArgb(61, 43, 20),
            PinText = Color.FromArgb(251, 191, 36),
            Success = Color.FromArgb(108, 203, 95),
            SuccessBg = Color.FromArgb(27, 51, 32),
            Danger = Color.FromArgb(255, 138, 128),
            DangerBg = Color.FromArgb(60, 30, 33),
            DangerBorder = Color.FromArgb(110, 50, 54),
            HighlightBg = Color.FromArgb(102, 82, 16),
            HighlightText = Color.FromArgb(255, 229, 143),
            ScrollThumb = Color.FromArgb(56, 255, 255, 255),
            ScrollHover = Color.FromArgb(97, 255, 255, 255),
            SwitchOff = Color.FromArgb(104, 110, 122),
            SwitchKnob = Color.FromArgb(26, 27, 30),
            FooterBg = Color.FromArgb(27, 28, 31)
        };

        public static ThemePalette Current { get; private set; }
        public static bool IsDark { get; private set; }
        public static string CurrentThemeMode { get; private set; }
        public static event Action ThemeChanged;

        static UiTheme()
        {
            Current = LightPalette;
            IsDark = false;
            CurrentThemeMode = "system";
        }

        public static void EnableDpiAwareness()
        {
            try
            {
                // DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2 = (HANDLE)-4
                if (SetProcessDpiAwarenessContext(new IntPtr(-4)))
                    return;
            }
            catch { }

            try
            {
                // PROCESS_PER_MONITOR_DPI_AWARE = 2
                if (SetProcessDpiAwareness(2) == 0)
                    return;
            }
            catch { }

            try { SetProcessDPIAware(); }
            catch { }
        }

        public static float GetDpiScale(Control control)
        {
            if (control != null && control.IsHandleCreated)
            {
                try
                {
                    uint dpi = GetDpiForWindow(control.Handle);
                    if (dpi >= 96 && dpi <= 480)
                        return dpi / 96.0f;
                }
                catch { }
            }

            try
            {
                using (var g = Graphics.FromHwnd(IntPtr.Zero))
                {
                    if (g.DpiX >= 96)
                        return g.DpiX / 96.0f;
                }
            }
            catch { }

            return 1.0f;
        }

        public static float GetMonitorDpiScale(Point screenPoint)
        {
            try
            {
                var pt = new POINT { X = screenPoint.X, Y = screenPoint.Y };
                IntPtr hMon = MonitorFromPoint(pt, 2 /* MONITOR_DEFAULTTONEAREST */);
                if (hMon != IntPtr.Zero)
                {
                    uint dpiX, dpiY;
                    if (GetDpiForMonitor(hMon, 0 /* MDT_EFFECTIVE_DPI */, out dpiX, out dpiY) == 0 && dpiX >= 96 && dpiX <= 480)
                        return dpiX / 96.0f;
                }
            }
            catch { }
            return GetDpiScale(null);
        }

        public static int Scale(int px, float scale)
        {
            if (px == 0) return 0;
            int val = (int)Math.Round(px * scale);
            return px > 0 ? Math.Max(1, val) : Math.Min(-1, val);
        }

        public static float ScaleF(float px, float scale)
        {
            return px * scale;
        }

        public static bool SystemIsDark()
        {
            try
            {
                using (var key = Registry.CurrentUser.OpenSubKey(
                    @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", false))
                {
                    if (key != null)
                    {
                        object val = key.GetValue("AppsUseLightTheme");
                        if (val is int)
                            return ((int)val) == 0;
                    }
                }
            }
            catch { }
            return false;
        }

        public static void ApplyTheme(string themeMode)
        {
            string normalized = ClipLiteSettings.NormalizeThemeMode(themeMode);
            bool dark = normalized == "dark" || (normalized == "system" && SystemIsDark());

            bool changed = (dark != IsDark) || !string.Equals(CurrentThemeMode, normalized, StringComparison.Ordinal);
            CurrentThemeMode = normalized;
            IsDark = dark;
            Current = dark ? DarkPalette : LightPalette;

            if (changed && ThemeChanged != null)
                ThemeChanged();
        }

        /// <summary>
        /// Applies Win11 DWM native rounded corners and dark mode hint. Falls back to Region
        /// clipping only on older Windows builds where DWMWA_WINDOW_CORNER_PREFERENCE fails.
        /// </summary>
        public static void ApplyWindowFrame(Form form, int fallbackRadius)
        {
            if (form == null || !form.IsHandleCreated) return;

            bool dwmRounded = false;
            try
            {
                int darkMode = IsDark ? 1 : 0;
                DwmSetWindowAttribute(form.Handle, DWMWA_USE_IMMERSIVE_DARK_MODE, ref darkMode, sizeof(int));
            }
            catch { }

            try
            {
                int pref = DWMWCP_ROUND;
                int hr = DwmSetWindowAttribute(form.Handle, DWMWA_WINDOW_CORNER_PREFERENCE, ref pref, sizeof(int));
                if (hr == 0)
                    dwmRounded = true;
            }
            catch { }

            if (dwmRounded)
            {
                if (form.Region != null)
                {
                    var old = form.Region;
                    form.Region = null;
                    old.Dispose();
                }
            }
            else
            {
                float scale = GetDpiScale(form);
                RoundControl(form, Scale(fallbackRadius, scale));
            }
        }

        public static Font CreateFont(float sizePt, FontStyle style)
        {
            return new Font("Microsoft YaHei UI", sizePt, style, GraphicsUnit.Point);
        }

        public static Font CreateMonoFont(float sizePt, FontStyle style)
        {
            try
            {
                using (var family = new FontFamily("Cascadia Code"))
                    return new Font(family, sizePt, style, GraphicsUnit.Point);
            }
            catch
            {
                return new Font("Consolas", sizePt, style, GraphicsUnit.Point);
            }
        }

        public static GraphicsPath RoundedRect(Rectangle bounds, int radius)
        {
            return RoundedRectF(new RectangleF(bounds.X, bounds.Y, bounds.Width, bounds.Height), radius);
        }

        public static GraphicsPath RoundedRectF(RectangleF bounds, float radius)
        {
            var path = new GraphicsPath();
            if (bounds.Width <= 0.5f || bounds.Height <= 0.5f)
                return path;

            float maxR = Math.Min(bounds.Width, bounds.Height) / 2.0f;
            float r = Math.Max(0.5f, Math.Min(radius, maxR));
            float d = r * 2.0f;

            path.AddArc(bounds.X, bounds.Y, d, d, 180, 90);
            path.AddArc(bounds.Right - d, bounds.Y, d, d, 270, 90);
            path.AddArc(bounds.Right - d, bounds.Bottom - d, d, d, 0, 90);
            path.AddArc(bounds.X, bounds.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        public static void RoundControl(Control control, int radius)
        {
            if (control == null || control.Width <= 0 || control.Height <= 0) return;
            using (var path = RoundedRect(new Rectangle(0, 0, control.Width, control.Height), radius))
            {
                var old = control.Region;
                control.Region = new Region(path);
                if (old != null) old.Dispose();
            }
        }

        public static void DrawClipboardLogo(Graphics g, RectangleF box, Color bgColor, Color fgColor)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var path = RoundedRectF(box, box.Width * 0.24f))
            using (var brush = new SolidBrush(bgColor))
            {
                g.FillPath(brush, path);
            }

            float w = box.Width;
            float h = box.Height;
            float padX = w * 0.25f;
            float padY = h * 0.22f;
            var board = new RectangleF(box.X + padX, box.Y + padY + h * 0.05f, w - padX * 2, h - padY * 2 - h * 0.03f);

            using (var pen = new Pen(fgColor, Math.Max(1.3f, w * 0.075f)))
            using (var boardPath = RoundedRectF(board, w * 0.08f))
            {
                g.DrawPath(pen, boardPath);
                float lineY1 = board.Y + board.Height * 0.42f;
                float lineY2 = board.Y + board.Height * 0.68f;
                g.DrawLine(pen, board.X + board.Width * 0.22f, lineY1, board.Right - board.Width * 0.22f, lineY1);
                g.DrawLine(pen, board.X + board.Width * 0.22f, lineY2, board.Right - board.Width * 0.36f, lineY2);
            }

            float clipW = w * 0.28f;
            float clipH = h * 0.13f;
            var clipRect = new RectangleF(box.X + (w - clipW) / 2.0f, board.Y - clipH * 0.55f, clipW, clipH);
            using (var clipPath = RoundedRectF(clipRect, clipH * 0.4f))
            using (var brush = new SolidBrush(fgColor))
            {
                g.FillPath(brush, clipPath);
            }
        }

        public static void DrawVectorIcon(Graphics g, FluentIconKind kind, RectangleF rect, Color color, float strokeWidth, bool filled)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float cx = rect.X + rect.Width / 2.0f;
            float cy = rect.Y + rect.Height / 2.0f;
            float r = Math.Min(rect.Width, rect.Height) * 0.24f;

            using (var pen = new Pen(color, strokeWidth))
            using (var brush = new SolidBrush(color))
            {
                pen.StartCap = LineCap.Round;
                pen.EndCap = LineCap.Round;
                pen.LineJoin = LineJoin.Round;

                switch (kind)
                {
                    case FluentIconKind.Close:
                        float cr = r * 0.82f;
                        g.DrawLine(pen, cx - cr, cy - cr, cx + cr, cy + cr);
                        g.DrawLine(pen, cx + cr, cy - cr, cx - cr, cy + cr);
                        break;

                    case FluentIconKind.Resize:
                        float rr = r * 0.92f;
                        float tip = rr * 0.68f;
                        // Top-right arrow
                        g.DrawLine(pen, cx - rr, cy + rr, cx + rr, cy - rr);
                        g.DrawLine(pen, cx + rr - tip, cy - rr, cx + rr, cy - rr);
                        g.DrawLine(pen, cx + rr, cy - rr, cx + rr, cy - rr + tip);
                        // Bottom-left arrow
                        g.DrawLine(pen, cx - rr, cy + rr - tip, cx - rr, cy + rr);
                        g.DrawLine(pen, cx - rr, cy + rr, cx - rr + tip, cy + rr);
                        break;

                    case FluentIconKind.Pause:
                        float barW = Math.Max(2.2f, r * 0.62f);
                        float gap = r * 0.34f;
                        float barH = r * 1.95f;
                        float barRad = Math.Max(1.0f, barW * 0.35f);
                        var leftBar = new RectangleF(cx - gap - barW, cy - barH / 2.0f, barW, barH);
                        var rightBar = new RectangleF(cx + gap, cy - barH / 2.0f, barW, barH);
                        using (var lp = RoundedRectF(leftBar, barRad))
                        using (var rp = RoundedRectF(rightBar, barRad))
                        {
                            g.DrawPath(pen, lp);
                            g.DrawPath(pen, rp);
                        }
                        break;

                    case FluentIconKind.Play:
                        PointF[] tri = new PointF[]
                        {
                            new PointF(cx - r * 0.55f, cy - r * 0.85f),
                            new PointF(cx + r * 0.85f, cy),
                            new PointF(cx - r * 0.55f, cy + r * 0.85f)
                        };
                        g.FillPolygon(brush, tri);
                        break;

                    case FluentIconKind.Settings:
                        float rOut = r * 1.08f;
                        float rIn = r * 0.74f;
                        float rHole = r * 0.35f;
                        const int teeth = 8;
                        PointF[] gear = new PointF[teeth * 4];
                        double step = (Math.PI * 2.0) / teeth;
                        for (int i = 0; i < teeth; i++)
                        {
                            double baseAng = i * step;
                            double a0 = baseAng - step * 0.17;
                            double a1 = baseAng + step * 0.17;
                            double a2 = baseAng + step * 0.33;
                            double a3 = baseAng + step * 0.67;

                            gear[i * 4 + 0] = new PointF(cx + (float)Math.Cos(a0) * rOut, cy + (float)Math.Sin(a0) * rOut);
                            gear[i * 4 + 1] = new PointF(cx + (float)Math.Cos(a1) * rOut, cy + (float)Math.Sin(a1) * rOut);
                            gear[i * 4 + 2] = new PointF(cx + (float)Math.Cos(a2) * rIn, cy + (float)Math.Sin(a2) * rIn);
                            gear[i * 4 + 3] = new PointF(cx + (float)Math.Cos(a3) * rIn, cy + (float)Math.Sin(a3) * rIn);
                        }
                        g.DrawPolygon(pen, gear);
                        g.DrawEllipse(pen, cx - rHole, cy - rHole, rHole * 2.0f, rHole * 2.0f);
                        break;

                    case FluentIconKind.Search:
                        float sr = r * 1.25f;
                        float lensR = sr * 0.66f;
                        float lcx = cx - sr * 0.16f;
                        float lcy = cy - sr * 0.16f;
                        g.DrawEllipse(pen, lcx - lensR, lcy - lensR, lensR * 2, lensR * 2);
                        g.DrawLine(pen, lcx + lensR * 0.72f, lcy + lensR * 0.72f, cx + sr, cy + sr);
                        break;

                    case FluentIconKind.Preview:
                        float pr = r * 1.15f;
                        using (var eyePath = new GraphicsPath())
                        {
                            eyePath.AddBezier(
                                new PointF(cx - pr * 1.1f, cy),
                                new PointF(cx - pr * 0.5f, cy - pr * 0.85f),
                                new PointF(cx + pr * 0.5f, cy - pr * 0.85f),
                                new PointF(cx + pr * 1.1f, cy));
                            eyePath.AddBezier(
                                new PointF(cx + pr * 1.1f, cy),
                                new PointF(cx + pr * 0.5f, cy + pr * 0.85f),
                                new PointF(cx - pr * 0.5f, cy + pr * 0.85f),
                                new PointF(cx - pr * 1.1f, cy));
                            g.DrawPath(pen, eyePath);
                        }
                        float pupil = pr * 0.34f;
                        g.DrawEllipse(pen, cx - pupil, cy - pupil, pupil * 2, pupil * 2);
                        break;

                    case FluentIconKind.Pin:
                        float pinR = r * 1.15f;
                        PointF[] pinHead = new PointF[]
                        {
                            new PointF(cx - pinR * 0.55f, cy - pinR * 0.9f),
                            new PointF(cx + pinR * 0.55f, cy - pinR * 0.9f),
                            new PointF(cx + pinR * 0.38f, cy - pinR * 0.15f),
                            new PointF(cx + pinR * 0.72f, cy + pinR * 0.25f),
                            new PointF(cx - pinR * 0.72f, cy + pinR * 0.25f),
                            new PointF(cx - pinR * 0.38f, cy - pinR * 0.15f)
                        };
                        if (filled) g.FillPolygon(brush, pinHead);
                        g.DrawPolygon(pen, pinHead);
                        g.DrawLine(pen, cx, cy + pinR * 0.25f, cx, cy + pinR);
                        break;

                    case FluentIconKind.Copy:
                        float crBox = r * 1.15f;
                        float boxW = crBox * 1.05f;
                        float boxH = crBox * 1.2f;
                        g.DrawRectangle(pen, cx - crBox * 0.2f, cy - crBox * 0.7f, boxW, boxH);
                        g.DrawRectangle(pen, cx - crBox * 0.75f, cy - crBox * 0.2f, boxW, boxH);
                        break;

                    case FluentIconKind.Delete:
                        float dr = r * 0.95f;
                        g.DrawLine(pen, cx - dr, cy - dr, cx + dr, cy + dr);
                        g.DrawLine(pen, cx + dr, cy - dr, cx - dr, cy + dr);
                        break;
                }
            }
        }
    }

    internal class FluentButton : Control
    {
        private bool _hovered;
        private bool _pressed;

        public FluentButtonVariant Variant { get; set; }
        public int Radius { get; set; }

        public FluentButton()
        {
            Variant = FluentButtonVariant.Secondary;
            Radius = 7;
            Cursor = Cursors.Hand;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
                | ControlStyles.ResizeRedraw | ControlStyles.UserPaint | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            base.OnMouseEnter(e);
            _hovered = true;
            Invalidate();
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            _hovered = false;
            _pressed = false;
            Invalidate();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Left && Enabled)
            {
                _pressed = true;
                Invalidate();
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (_pressed)
            {
                _pressed = false;
                Invalidate();
            }
        }

        protected override void OnGotFocus(EventArgs e)
        {
            base.OnGotFocus(e);
            Invalidate();
        }

        protected override void OnLostFocus(EventArgs e)
        {
            base.OnLostFocus(e);
            Invalidate();
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if ((e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space) && Enabled)
            {
                OnClick(EventArgs.Empty);
                e.Handled = true;
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var p = UiTheme.Current;
            float scale = UiTheme.GetDpiScale(this);
            float rad = UiTheme.ScaleF(Radius, scale);

            Color fill = p.Surface;
            Color border = p.Border;
            Color text = p.TextPrimary;
            bool drawBorder = true;

            switch (Variant)
            {
                case FluentButtonVariant.Primary:
                    fill = _pressed ? p.AccentHover : (_hovered ? p.AccentHover : p.AccentButtonBg);
                    border = fill;
                    text = p.AccentButtonText;
                    drawBorder = false;
                    break;
                case FluentButtonVariant.Danger:
                    fill = _hovered || _pressed ? p.DangerBg : p.DangerBg;
                    border = _hovered ? p.Danger : p.DangerBorder;
                    text = p.Danger;
                    break;
                case FluentButtonVariant.Ghost:
                    fill = _pressed ? p.ControlBg : (_hovered ? p.CardHover : Color.Transparent);
                    border = Color.Transparent;
                    text = p.TextSecondary;
                    drawBorder = false;
                    break;
                default:
                    fill = _pressed ? p.ControlBg : (_hovered ? p.CardHover : p.Surface);
                    border = _hovered ? p.Accent : p.Border;
                    text = p.TextPrimary;
                    break;
            }

            if (!Enabled)
            {
                fill = p.ControlBg;
                border = p.BorderSoft;
                text = p.TextMuted;
            }

            var bounds = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            using (var path = UiTheme.RoundedRectF(bounds, rad))
            {
                if (fill != Color.Transparent)
                {
                    using (var brush = new SolidBrush(fill))
                        g.FillPath(brush, path);
                }

                if (drawBorder || Focused)
                {
                    Color stroke = Focused ? p.Accent : border;
                    if (stroke != Color.Transparent)
                    {
                        using (var pen = new Pen(stroke, Focused ? 1.5f : 1.0f))
                            g.DrawPath(pen, path);
                    }
                }
            }

            TextRenderer.DrawText(g, Text ?? "", Font, new Rectangle(0, 0, Width, Height), text,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter
                | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
        }
    }

    internal class FluentIconButton : Control
    {
        private bool _hovered;
        private bool _pressed;

        public FluentIconKind IconKind { get; set; }
        public Color? CustomColor { get; set; }
        public bool IconFilled { get; set; }
        public int Radius { get; set; }

        public FluentIconButton()
        {
            Radius = 6;
            Cursor = Cursors.Hand;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
                | ControlStyles.ResizeRedraw | ControlStyles.UserPaint | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;
        }

        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); _hovered = true; Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); _hovered = false; _pressed = false; Invalidate(); }
        protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); if (e.Button == MouseButtons.Left) { _pressed = true; Invalidate(); } }
        protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); _pressed = false; Invalidate(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var p = UiTheme.Current;
            float scale = UiTheme.GetDpiScale(this);

            if (_hovered || _pressed)
            {
                var bgRect = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
                using (var path = UiTheme.RoundedRectF(bgRect, UiTheme.ScaleF(Radius, scale)))
                using (var brush = new SolidBrush(_pressed ? p.ControlBg : p.CardHover))
                {
                    g.FillPath(brush, path);
                }
            }

            Color fg = CustomColor.HasValue ? CustomColor.Value : (_hovered ? p.TextPrimary : p.TextSecondary);
            var iconRect = new RectangleF(0, 0, Width, Height);
            UiTheme.DrawVectorIcon(g, IconKind, iconRect, fg, Math.Max(1.4f, 1.5f * scale), IconFilled);
        }
    }

    internal class FluentToggleSwitch : Control
    {
        private bool _checked;
        private bool _hovered;

        public event EventHandler CheckedChanged;

        public bool Checked
        {
            get { return _checked; }
            set
            {
                if (_checked != value)
                {
                    _checked = value;
                    Invalidate();
                    if (CheckedChanged != null)
                        CheckedChanged(this, EventArgs.Empty);
                }
            }
        }

        public FluentToggleSwitch()
        {
            Cursor = Cursors.Hand;
            Size = new Size(40, 22);
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
                | ControlStyles.ResizeRedraw | ControlStyles.UserPaint | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;
        }

        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); _hovered = true; Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); _hovered = false; Invalidate(); }

        protected override void OnClick(EventArgs e)
        {
            if (Enabled)
                Checked = !Checked;
            base.OnClick(e);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if ((e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter) && Enabled)
            {
                Checked = !Checked;
                e.Handled = true;
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var p = UiTheme.Current;

            float pad = 1.0f;
            var trackRect = new RectangleF(pad, pad, Width - pad * 2.0f - 0.5f, Height - pad * 2.0f - 0.5f);
            float trackRadius = trackRect.Height / 2.0f;

            Color trackColor = _checked
                ? (_hovered ? p.AccentHover : p.Accent)
                : p.SwitchOff;
            if (!Enabled)
                trackColor = p.Border;

            using (var trackPath = UiTheme.RoundedRectF(trackRect, trackRadius))
            using (var trackBrush = new SolidBrush(trackColor))
            {
                g.FillPath(trackBrush, trackPath);
            }

            float knobMargin = Math.Max(2.5f, trackRect.Height * 0.14f);
            float knobSize = trackRect.Height - knobMargin * 2.0f;
            float knobX = _checked
                ? trackRect.Right - knobMargin - knobSize
                : trackRect.Left + knobMargin;
            float knobY = trackRect.Top + knobMargin;

            using (var knobBrush = new SolidBrush(p.SwitchKnob))
            {
                g.FillEllipse(knobBrush, knobX, knobY, knobSize, knobSize);
            }
        }
    }

    internal class FluentSegmentedControl : Control
    {
        private string[] _items = new string[0];
        private int _selectedIndex;
        private int _hoveredIndex = -1;

        public event EventHandler SelectedIndexChanged;

        public string[] Items
        {
            get { return _items; }
            set
            {
                _items = value ?? new string[0];
                if (_selectedIndex >= _items.Length) _selectedIndex = Math.Max(0, _items.Length - 1);
                Invalidate();
            }
        }

        public int SelectedIndex
        {
            get { return _selectedIndex; }
            set
            {
                if (_items.Length == 0) return;
                int clamped = value < 0 ? -1 : Math.Min(_items.Length - 1, value);
                if (_selectedIndex != clamped)
                {
                    _selectedIndex = clamped;
                    Invalidate();
                    if (SelectedIndexChanged != null)
                        SelectedIndexChanged(this, EventArgs.Empty);
                }
            }
        }

        public int Radius { get; set; }

        public FluentSegmentedControl()
        {
            Radius = 8;
            Cursor = Cursors.Hand;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
                | ControlStyles.ResizeRedraw | ControlStyles.UserPaint | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int idx = HitTest(e.Location);
            if (idx != _hoveredIndex)
            {
                _hoveredIndex = idx;
                Invalidate();
            }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            _hoveredIndex = -1;
            Invalidate();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left || !Enabled) return;
            int idx = HitTest(e.Location);
            if (idx >= 0)
                SelectedIndex = idx;
        }

        private int HitTest(Point pt)
        {
            if (_items == null || _items.Length == 0 || Width <= 0) return -1;
            int idx = (int)((pt.X / (float)Width) * _items.Length);
            if (idx < 0 || idx >= _items.Length) return -1;
            return idx;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var p = UiTheme.Current;
            float scale = UiTheme.GetDpiScale(this);
            float outerRad = UiTheme.ScaleF(Radius, scale);

            var outer = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            using (var outerPath = UiTheme.RoundedRectF(outer, outerRad))
            using (var brush = new SolidBrush(p.ControlBg))
            {
                g.FillPath(brush, outerPath);
            }

            if (_items == null || _items.Length == 0) return;

            float pad = UiTheme.ScaleF(3, scale);
            float segW = (Width - pad * 2.0f) / _items.Length;
            float segH = Height - pad * 2.0f;
            float innerRad = Math.Max(4.0f, outerRad - 2.0f);

            for (int i = 0; i < _items.Length; i++)
            {
                var segRect = new RectangleF(pad + i * segW, pad, segW - 0.5f, segH - 0.5f);
                bool active = (i == _selectedIndex);
                if (active)
                {
                    using (var segPath = UiTheme.RoundedRectF(segRect, innerRad))
                    using (var fill = new SolidBrush(p.Surface))
                    using (var pen = new Pen(p.BorderSoft, 1.0f))
                    {
                        g.FillPath(fill, segPath);
                        g.DrawPath(pen, segPath);
                    }
                }
                else if (i == _hoveredIndex)
                {
                    using (var segPath = UiTheme.RoundedRectF(segRect, innerRad))
                    using (var fill = new SolidBrush(Color.FromArgb(20, p.TextPrimary)))
                    {
                        g.FillPath(fill, segPath);
                    }
                }

                Color textColor = active ? p.Accent : p.TextSecondary;
                if (!Enabled) textColor = p.TextMuted;

                TextRenderer.DrawText(g, _items[i] ?? "", Font,
                    Rectangle.Round(segRect), textColor,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter
                    | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);
            }
        }
    }

    internal class FluentCard : Panel
    {
        public int Radius { get; set; }
        public bool UseCanvasFill { get; set; }
        public Color? CustomBorderColor { get; set; }

        public FluentCard()
        {
            Radius = 10;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
                | ControlStyles.ResizeRedraw | ControlStyles.UserPaint | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var p = UiTheme.Current;
            float scale = UiTheme.GetDpiScale(this);
            float rad = UiTheme.ScaleF(Radius, scale);

            var bounds = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            using (var path = UiTheme.RoundedRectF(bounds, rad))
            using (var fill = new SolidBrush(UseCanvasFill ? p.Canvas : p.Card))
            using (var pen = new Pen(CustomBorderColor.HasValue ? CustomBorderColor.Value : p.Border, 1.0f))
            {
                g.FillPath(fill, path);
                g.DrawPath(pen, path);
            }
        }
    }

    internal class FluentTextBox : Panel
    {
        private readonly CueTextBox _inner;
        private bool _focused;

        public int Radius { get; set; }
        public bool AccentWhenFocused { get; set; }

        public CueTextBox InnerTextBox
        {
            get { return _inner; }
        }

        public string CueText
        {
            get { return _inner.CueText; }
            set { _inner.CueText = value; }
        }

        public override string Text
        {
            get { return _inner.Text; }
            set { _inner.Text = value; }
        }

        public FluentTextBox()
        {
            Radius = 8;
            AccentWhenFocused = true;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
                | ControlStyles.ResizeRedraw | ControlStyles.UserPaint | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;

            _inner = new CueTextBox
            {
                BorderStyle = BorderStyle.None,
                ShortcutsEnabled = true
            };
            _inner.GotFocus += delegate { _focused = true; Invalidate(); };
            _inner.LostFocus += delegate { _focused = false; Invalidate(); };
            Controls.Add(_inner);
            ApplyTheme();
        }

        public void ApplyTheme()
        {
            var p = UiTheme.Current;
            _inner.ApplyThemeColors(p.InputBg, p.TextPrimary);
            Invalidate();
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            LayoutInner();
        }

        protected override void OnFontChanged(EventArgs e)
        {
            base.OnFontChanged(e);
            if (_inner != null)
            {
                _inner.Font = Font;
                LayoutInner();
            }
        }

        private void LayoutInner()
        {
            if (_inner == null) return;
            float scale = UiTheme.GetDpiScale(this);
            int padX = UiTheme.Scale(10, scale);
            int textH = Math.Max(16, _inner.PreferredHeight);
            int top = Math.Max(2, (Height - textH) / 2);
            _inner.SetBounds(padX, top, Math.Max(20, Width - padX * 2), textH);
        }

        protected override void OnClick(EventArgs e)
        {
            base.OnClick(e);
            _inner.Focus();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var p = UiTheme.Current;
            float scale = UiTheme.GetDpiScale(this);

            var bounds = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            Color border = (_focused && AccentWhenFocused) ? p.Accent : p.Border;

            using (var path = UiTheme.RoundedRectF(bounds, UiTheme.ScaleF(Radius, scale)))
            using (var brush = new SolidBrush(p.InputBg))
            using (var pen = new Pen(border, _focused ? 1.4f : 1.0f))
            {
                g.FillPath(brush, path);
                g.DrawPath(pen, path);
            }
        }
    }

    /// <summary>Panel with a rounded fill and border without Region clipping.</summary>
    internal class RoundedPanel : Panel
    {
        public int Radius { get; set; }
        public Color BorderColor { get; set; }
        public bool DrawBorder { get; set; }

        public RoundedPanel()
        {
            Radius = 10;
            BorderColor = UiTheme.Current.Border;
            DrawBorder = true;
            BackColor = Color.Transparent;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
                | ControlStyles.ResizeRedraw | ControlStyles.UserPaint | ControlStyles.SupportsTransparentBackColor, true);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float scale = UiTheme.GetDpiScale(this);
            var bounds = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);

            using (var path = UiTheme.RoundedRectF(bounds, UiTheme.ScaleF(Radius, scale)))
            using (var brush = new SolidBrush(UiTheme.Current.Surface))
            {
                g.FillPath(brush, path);
                if (DrawBorder)
                {
                    using (var pen = new Pen(BorderColor))
                        g.DrawPath(pen, path);
                }
            }
        }
    }

    /// <summary>Single-line text box with a native cue banner placeholder.</summary>
    internal class CueTextBox : TextBox
    {
        private const int EM_SETCUEBANNER = 0x1501;

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, string lParam);

        private string _cueText;
        public string CueText
        {
            get { return _cueText; }
            set
            {
                _cueText = value;
                if (IsHandleCreated && !string.IsNullOrEmpty(_cueText))
                    SendMessage(Handle, EM_SETCUEBANNER, (IntPtr)1, _cueText);
            }
        }

        public void ApplyThemeColors(Color bg, Color fg)
        {
            BackColor = bg;
            ForeColor = fg;
            Invalidate();
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            if (!string.IsNullOrEmpty(_cueText))
                SendMessage(Handle, EM_SETCUEBANNER, (IntPtr)1, _cueText);
        }
    }
}
