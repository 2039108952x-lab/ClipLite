using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Windows.Forms;

namespace ClipLite
{
    public class PreviewForm : Form
    {
        private const int LogicalWidth = 400;
        private const int LogicalHeight = 320;

        private ClipboardEntry _entry;
        private Image _previewImage;
        private string _imageBadgeText;
        private bool _dragging;
        private Point _dragOffset;

        private Font _titleFont;
        private Font _metaFont;
        private Font _badgeFont;
        private Font _bodyFont;
        private Font _btnFont;

        private Panel _header;
        private Label _lblTypeBadge;
        private Label _lblTitle;
        private Label _lblMeta;
        private FluentIconButton _btnClose;

        private Panel _bodyPanel;
        private FluentCard _textCard;
        private TextBox _textBox;
        private DoubleBufferedPanel _imagePanel;

        private Panel _footer;
        private FluentButton _btnSecondary;
        private FluentButton _btnCancel;
        private FluentButton _btnPrimary;

        public event Action<ClipboardEntry, string> TextSaved;
        public event Action<ClipboardEntry, bool> ReuseRequested;

        public PreviewForm()
        {
            InitializeComponent();
            ApplyTheme();
        }

        protected override CreateParams CreateParams
        {
            get
            {
                const int CS_DROPSHADOW = 0x00020000;
                var cp = base.CreateParams;
                cp.ClassStyle |= CS_DROPSHADOW;
                return cp;
            }
        }

        private void InitializeComponent()
        {
            this.Text = "ClipLite 预览";
            this.FormBorderStyle = FormBorderStyle.None;
            this.ShowInTaskbar = false;
            this.TopMost = true;
            this.AutoScaleMode = AutoScaleMode.None;
            this.StartPosition = FormStartPosition.Manual;
            this.DoubleBuffered = true;

            _titleFont = UiTheme.CreateFont(9.5F, FontStyle.Bold);
            _metaFont = UiTheme.CreateFont(8F, FontStyle.Regular);
            _badgeFont = UiTheme.CreateFont(7.5F, FontStyle.Bold);
            _bodyFont = UiTheme.CreateFont(9.5F, FontStyle.Regular);
            _btnFont = UiTheme.CreateFont(8.5F, FontStyle.Regular);

            _header = new Panel();
            _header.MouseDown += OnHeaderMouseDown;
            _header.MouseMove += OnHeaderMouseMove;
            _header.MouseUp += delegate { _dragging = false; };

            _lblTypeBadge = new Label
            {
                TextAlign = ContentAlignment.MiddleCenter,
                Font = _badgeFont
            };
            _lblTypeBadge.Paint += OnTypeBadgePaint;

            _lblTitle = new Label
            {
                Font = _titleFont,
                AutoEllipsis = true,
                TextAlign = ContentAlignment.MiddleLeft
            };
            _lblTitle.MouseDown += OnHeaderMouseDown;
            _lblTitle.MouseMove += OnHeaderMouseMove;
            _lblTitle.MouseUp += delegate { _dragging = false; };

            _lblMeta = new Label
            {
                Font = _metaFont,
                TextAlign = ContentAlignment.MiddleRight
            };

            _btnClose = new FluentIconButton
            {
                IconKind = FluentIconKind.Close,
                Radius = 6
            };
            _btnClose.Click += delegate { Hide(); };

            _header.Controls.Add(_lblTypeBadge);
            _header.Controls.Add(_lblTitle);
            _header.Controls.Add(_lblMeta);
            _header.Controls.Add(_btnClose);

            _bodyPanel = new Panel();
            _textCard = new FluentCard { Radius = 8 };
            _textBox = new TextBox
            {
                BorderStyle = BorderStyle.None,
                Multiline = true,
                WordWrap = true,
                ScrollBars = ScrollBars.Vertical,
                Font = _bodyFont,
                AcceptsReturn = true
            };
            _textCard.Controls.Add(_textBox);

            _imagePanel = new DoubleBufferedPanel();
            _imagePanel.Paint += OnImagePanelPaint;
            _imagePanel.Visible = false;

            _bodyPanel.Controls.Add(_textCard);
            _bodyPanel.Controls.Add(_imagePanel);

            _footer = new Panel();
            _btnSecondary = new FluentButton
            {
                Variant = FluentButtonVariant.Secondary,
                Font = _btnFont,
                Radius = 7
            };
            _btnSecondary.Click += OnSecondaryClick;

            _btnCancel = new FluentButton
            {
                Text = "关闭",
                Variant = FluentButtonVariant.Secondary,
                Font = _btnFont,
                Radius = 7
            };
            _btnCancel.Click += delegate { Hide(); };

            _btnPrimary = new FluentButton
            {
                Variant = FluentButtonVariant.Primary,
                Font = _btnFont,
                Radius = 7
            };
            _btnPrimary.Click += OnPrimaryClick;

            _footer.Controls.Add(_btnSecondary);
            _footer.Controls.Add(_btnCancel);
            _footer.Controls.Add(_btnPrimary);

            this.Controls.Add(_header);
            this.Controls.Add(_bodyPanel);
            this.Controls.Add(_footer);

            float scale = UiTheme.GetDpiScale(this);
            this.Size = new Size(UiTheme.Scale(LogicalWidth, scale), UiTheme.Scale(LogicalHeight, scale));
            LayoutChildren();
        }

        private void LayoutChildren()
        {
            float scale = UiTheme.GetDpiScale(this);
            int w = ClientSize.Width;
            int h = ClientSize.Height;

            int headerH = UiTheme.Scale(42, scale);
            int footerH = UiTheme.Scale(48, scale);
            int pad = UiTheme.Scale(14, scale);

            _header.SetBounds(0, 0, w, headerH);
            int closeSize = UiTheme.Scale(26, scale);
            _btnClose.SetBounds(w - pad - closeSize, (headerH - closeSize) / 2, closeSize, closeSize);

            int badgeW = UiTheme.Scale(46, scale);
            int badgeH = UiTheme.Scale(20, scale);
            _lblTypeBadge.SetBounds(pad, (headerH - badgeH) / 2, badgeW, badgeH);

            int metaW = UiTheme.Scale(138, scale);
            _lblMeta.SetBounds(_btnClose.Left - metaW - UiTheme.Scale(6, scale), 0, metaW, headerH);

            int titleX = _lblTypeBadge.Right + UiTheme.Scale(8, scale);
            _lblTitle.SetBounds(titleX, 0, Math.Max(40, _lblMeta.Left - titleX - UiTheme.Scale(6, scale)), headerH);

            _footer.SetBounds(0, h - footerH, w, footerH);
            int btnH = UiTheme.Scale(30, scale);
            int btnY = (footerH - btnH) / 2;

            _btnSecondary.SetBounds(pad, btnY, UiTheme.Scale(92, scale), btnH);
            int primaryW = UiTheme.Scale(106, scale);
            int cancelW = UiTheme.Scale(66, scale);
            int gap = UiTheme.Scale(8, scale);
            _btnPrimary.SetBounds(w - pad - primaryW, btnY, primaryW, btnH);
            _btnCancel.SetBounds(_btnPrimary.Left - gap - cancelW, btnY, cancelW, btnH);

            int bodyY = headerH;
            int bodyH = Math.Max(40, h - headerH - footerH);
            _bodyPanel.SetBounds(0, bodyY, w, bodyH);

            int innerPadY = UiTheme.Scale(10, scale);
            _textCard.SetBounds(pad, innerPadY, Math.Max(40, w - pad * 2), Math.Max(40, bodyH - innerPadY * 2));
            int tbPad = UiTheme.Scale(8, scale);
            _textBox.SetBounds(tbPad, tbPad, Math.Max(20, _textCard.Width - tbPad * 2), Math.Max(20, _textCard.Height - tbPad * 2));
            _imagePanel.Bounds = _textCard.Bounds;
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            UiTheme.ApplyWindowFrame(this, 12);
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            LayoutChildren();
            if (IsHandleCreated)
                UiTheme.ApplyWindowFrame(this, 12);
        }

        public void ApplyTheme()
        {
            var p = UiTheme.Current;
            this.BackColor = p.Surface;
            _header.BackColor = p.Surface;
            _lblTitle.ForeColor = p.TextPrimary;
            _lblMeta.ForeColor = p.TextMuted;
            _bodyPanel.BackColor = p.Surface;
            _textCard.BackColor = Color.Transparent;
            _textBox.BackColor = p.Card;
            _textBox.ForeColor = p.TextPrimary;
            _imagePanel.BackColor = p.Canvas;
            _footer.BackColor = p.FooterBg;

            _lblTypeBadge.Invalidate();
            _textCard.Invalidate();
            _imagePanel.Invalidate();
            _btnSecondary.Invalidate();
            _btnCancel.Invalidate();
            _btnPrimary.Invalidate();
            _btnClose.Invalidate();

            if (IsHandleCreated)
                UiTheme.ApplyWindowFrame(this, 12);
            Invalidate(true);
        }

        public void ShowForEntry(ClipboardEntry entry, Rectangle anchorBounds, SafeStorage storage)
        {
            if (entry == null) return;
            _entry = entry;

            DisposePreviewImage();

            Rectangle area = Screen.FromRectangle(anchorBounds).WorkingArea;
            float scale = UiTheme.GetMonitorDpiScale(anchorBounds.Location);
            int targetW = UiTheme.Scale(LogicalWidth, scale);
            int targetH = UiTheme.Scale(LogicalHeight, scale);
            int finalW = Math.Min(targetW, Math.Max(280, area.Width - 36));
            int finalH = Math.Min(targetH, Math.Max(240, area.Height - 36));
            this.Size = new Size(finalW, finalH);

            _lblTypeBadge.Text = entry.TypeDisplay;
            bool isImage = entry.Type == "image";
            bool isTextEditable = entry.Type == "text";

            if (isImage)
            {
                _lblTitle.Text = "图片预览";
                _lblMeta.Text = (entry.ImageWidth > 0 ? (entry.ImageWidth + "×" + entry.ImageHeight) : "图片")
                    + (entry.Size > 0 ? (" · " + ClipboardEntry.FormatBytes(entry.Size)) : "");
                _imageBadgeText = (entry.ImageWidth > 0 ? (entry.ImageWidth + " × " + entry.ImageHeight + " · ") : "")
                    + entry.MetaSubtitle;

                if (storage != null && !string.IsNullOrEmpty(entry.ImageFile))
                {
                    byte[] data = storage.LoadAsset(entry.ImageFile);
                    if (data != null)
                    {
                        try
                        {
                            using (var ms = new MemoryStream(data))
                            using (var loaded = Image.FromStream(ms))
                            {
                                _previewImage = new Bitmap(loaded);
                            }
                        }
                        catch { _previewImage = null; }
                    }
                }

                _textCard.Visible = false;
                _imagePanel.Visible = true;
                _imagePanel.Invalidate();

                _btnSecondary.Text = "另存图片";
                _btnSecondary.Enabled = (_previewImage != null);
                _btnPrimary.Text = "复制并粘贴";
            }
            else
            {
                _imagePanel.Visible = false;
                _textCard.Visible = true;
                _textBox.ReadOnly = !isTextEditable;

                string content = "";
                if (entry.Type == "filelist")
                {
                    string[] paths = entry.GetFilePaths();
                    content = paths.Length > 0 ? string.Join("\r\n", paths) : (entry.Text ?? "");
                    _lblTitle.Text = "文件列表预览";
                    _lblMeta.Text = paths.Length + " 个项目";
                }
                else if (entry.Type == "richtext")
                {
                    content = !string.IsNullOrEmpty(entry.Text) ? entry.Text : (entry.RtfPreview ?? "");
                    _lblTitle.Text = "富文本预览";
                    _lblMeta.Text = entry.TimeDisplay + " · " + content.Length + " 字";
                }
                else if (entry.Type == "html")
                {
                    content = entry.Text ?? "";
                    if (string.IsNullOrEmpty(content) && storage != null)
                        content = storage.LoadHtmlData(entry) ?? "";
                    _lblTitle.Text = "HTML 预览";
                    _lblMeta.Text = entry.TimeDisplay + " · " + content.Length + " 字";
                }
                else
                {
                    content = entry.Text ?? "";
                    _lblTitle.Text = "内容预览与编辑";
                    _lblMeta.Text = entry.TimeDisplay + " · " + content.Length + " 字";
                }

                _textBox.Text = content;
                _textBox.SelectionStart = 0;
                _textBox.SelectionLength = 0;

                _btnSecondary.Text = "纯文本粘贴";
                _btnSecondary.Enabled = true;
                _btnPrimary.Text = isTextEditable ? "保存修改" : "复制并粘贴";
            }

            PositionNearAnchor(anchorBounds);
            ApplyTheme();

            if (!this.Visible)
                this.Show();
            this.BringToFront();
            this.Activate();
            if (isTextEditable)
                _textBox.Focus();
        }

        private void PositionNearAnchor(Rectangle anchorBounds)
        {
            Rectangle area = Screen.FromRectangle(anchorBounds).WorkingArea;
            float scale = UiTheme.GetDpiScale(this);
            int gap = UiTheme.Scale(10, scale);

            int x = anchorBounds.Right + gap;
            if (x + Width > area.Right - 8)
                x = anchorBounds.Left - Width - gap;
            if (x < area.Left + 8)
                x = Math.Max(area.Left + 8, area.Right - Width - 8);

            int y = anchorBounds.Top;
            if (y + Height > area.Bottom - 8)
                y = area.Bottom - Height - 8;
            if (y < area.Top + 8)
                y = area.Top + 8;

            this.Location = new Point(x, y);
        }

        private void OnSecondaryClick(object sender, EventArgs e)
        {
            if (_entry == null) return;
            if (_entry.Type == "image")
            {
                SaveImageAs();
                return;
            }
            if (ReuseRequested != null)
                ReuseRequested(_entry, true);
        }

        private void OnPrimaryClick(object sender, EventArgs e)
        {
            if (_entry == null) return;
            if (_entry.Type == "text")
            {
                string updated = _textBox.Text ?? "";
                if (TextSaved != null)
                    TextSaved(_entry, updated);
                _lblMeta.Text = _entry.TimeDisplay + " · " + updated.Length + " 字";
            }
            else
            {
                if (ReuseRequested != null)
                    ReuseRequested(_entry, false);
            }
        }

        private void SaveImageAs()
        {
            if (_previewImage == null) return;
            using (var dlg = new SaveFileDialog())
            {
                dlg.Title = "保存剪贴板图片";
                dlg.Filter = "PNG 图片 (*.png)|*.png|JPEG 图片 (*.jpg)|*.jpg";
                dlg.FileName = "ClipLite_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".png";
                if (dlg.ShowDialog(this) == DialogResult.OK)
                {
                    try
                    {
                        var fmt = dlg.FileName.EndsWith(".jpg", StringComparison.OrdinalIgnoreCase)
                            ? ImageFormat.Jpeg : ImageFormat.Png;
                        _previewImage.Save(dlg.FileName, fmt);
                    }
                    catch { }
                }
            }
        }

        private void OnTypeBadgePaint(object sender, PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var p = UiTheme.Current;
            g.Clear(p.Surface);

            float scale = UiTheme.GetDpiScale(this);
            var rect = new RectangleF(0.5f, 0.5f, _lblTypeBadge.Width - 1.5f, _lblTypeBadge.Height - 1.5f);
            using (var path = UiTheme.RoundedRectF(rect, UiTheme.ScaleF(5, scale)))
            using (var brush = new SolidBrush(p.BadgeBg))
            {
                g.FillPath(brush, path);
            }

            TextRenderer.DrawText(g, _lblTypeBadge.Text ?? "", _lblTypeBadge.Font,
                new Rectangle(0, 0, _lblTypeBadge.Width, _lblTypeBadge.Height), p.BadgeText,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
        }

        private void OnImagePanelPaint(object sender, PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var p = UiTheme.Current;
            float scale = UiTheme.GetDpiScale(this);

            var outer = new RectangleF(0.5f, 0.5f, _imagePanel.Width - 1.5f, _imagePanel.Height - 1.5f);
            using (var path = UiTheme.RoundedRectF(outer, UiTheme.ScaleF(8, scale)))
            using (var fill = new SolidBrush(p.Canvas))
            {
                g.FillPath(fill, path);

                if (_previewImage != null && _previewImage.Width > 0 && _previewImage.Height > 0)
                {
                    int pad = UiTheme.Scale(8, scale);
                    int maxW = Math.Max(10, _imagePanel.Width - pad * 2);
                    int maxH = Math.Max(10, _imagePanel.Height - pad * 2);
                    float ratio = Math.Min((float)maxW / _previewImage.Width, (float)maxH / _previewImage.Height);
                    int drawW = Math.Max(1, (int)(_previewImage.Width * ratio));
                    int drawH = Math.Max(1, (int)(_previewImage.Height * ratio));
                    var dest = new Rectangle(
                        (_imagePanel.Width - drawW) / 2,
                        (_imagePanel.Height - drawH) / 2,
                        drawW, drawH);

                    var state = g.Save();
                    try
                    {
                        g.SetClip(path);
                        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                        g.DrawImage(_previewImage, dest);
                    }
                    finally
                    {
                        g.Restore(state);
                    }
                }
                else
                {
                    TextRenderer.DrawText(g, "图片文件不可用", _metaFont,
                        new Rectangle(0, 0, _imagePanel.Width, _imagePanel.Height), p.TextMuted,
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                }

                if (!string.IsNullOrEmpty(_imageBadgeText))
                {
                    var textSize = TextRenderer.MeasureText(g, _imageBadgeText, _metaFont,
                        new Size(int.MaxValue, int.MaxValue), TextFormatFlags.NoPadding);
                    int bw = textSize.Width + UiTheme.Scale(14, scale);
                    int bh = UiTheme.Scale(20, scale);
                    var badgeRect = new RectangleF(
                        _imagePanel.Width - bw - UiTheme.Scale(8, scale),
                        _imagePanel.Height - bh - UiTheme.Scale(8, scale),
                        bw, bh);
                    using (var bp = UiTheme.RoundedRectF(badgeRect, UiTheme.ScaleF(5, scale)))
                    using (var bBrush = new SolidBrush(Color.FromArgb(165, 0, 0, 0)))
                    {
                        g.FillPath(bBrush, bp);
                    }
                    TextRenderer.DrawText(g, _imageBadgeText, _metaFont,
                        Rectangle.Round(badgeRect), Color.White,
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
                }

                using (var pen = new Pen(p.Border))
                    g.DrawPath(pen, path);
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            var p = UiTheme.Current;
            var g = e.Graphics;
            int headerBottom = _header.Bottom;
            using (var pen = new Pen(p.BorderSoft))
            {
                g.DrawLine(pen, 0, headerBottom, Width, headerBottom);
                g.DrawLine(pen, 0, _footer.Top, Width, _footer.Top);
            }
            using (var borderPen = new Pen(p.Border))
            {
                g.DrawRectangle(borderPen, 0, 0, Width - 1, Height - 1);
            }
        }

        private void OnHeaderMouseDown(object sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left) return;
            _dragging = true;
            Point screen = PointToScreen(e.Location);
            _dragOffset = new Point(screen.X - Left, screen.Y - Top);
        }

        private void OnHeaderMouseMove(object sender, MouseEventArgs e)
        {
            if (!_dragging) return;
            Point screen = PointToScreen(e.Location);
            Location = new Point(screen.X - _dragOffset.X, screen.Y - _dragOffset.Y);
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == Keys.Escape)
            {
                Hide();
                return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        private void DisposePreviewImage()
        {
            if (_previewImage != null)
            {
                try { _previewImage.Dispose(); } catch { }
                _previewImage = null;
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                DisposePreviewImage();
                if (_titleFont != null) _titleFont.Dispose();
                if (_metaFont != null) _metaFont.Dispose();
                if (_badgeFont != null) _badgeFont.Dispose();
                if (_bodyFont != null) _bodyFont.Dispose();
                if (_btnFont != null) _btnFont.Dispose();
            }
            base.Dispose(disposing);
        }

        private class DoubleBufferedPanel : Panel
        {
            public DoubleBufferedPanel()
            {
                DoubleBuffered = true;
            }
        }
    }
}
