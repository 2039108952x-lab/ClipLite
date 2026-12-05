using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace ClipLite
{
    public class HistoryForm : Form
    {
        private const int LogicalWidth = 500;
        private const int LogicalHeight = 600;

        private Panel _titleBar;
        private PictureBox _logoBox;
        private Label _titleLabel;
        private Panel _statusPill;
        private FluentIconButton _pauseButton;
        private FluentIconButton _settingsButton;
        private FluentIconButton _closeButton;

        private FluentTextBox _searchBox;
        private Label _searchIcon;
        private Label _clearSearchBtn;
        private FilterCapsuleBar _filterBar;
        private HistoryCardList _cardList;
        private Label _emptyLabel;
        private Panel _footerBar;
        private Label _footerCountLabel;
        private Label _footerHintLabel;

        private ContextMenuStrip _itemMenu;
        private ToolStripMenuItem _miReuse;
        private ToolStripMenuItem _miReusePlain;
        private ToolStripMenuItem _miPreview;
        private ToolStripMenuItem _miExtra;
        private ToolStripSeparator _miSepExtra;
        private ToolStripMenuItem _miPin;
        private ToolStripMenuItem _miDelete;
        private ToolTip _toolTip;

        private List<ClipboardEntry> _allEntries = new List<ClipboardEntry>();
        private List<ClipboardEntry> _filteredEntries = new List<ClipboardEntry>();
        private ThumbnailCache _thumbCache;
        private SafeStorage _storage;
        private Dictionary<string, Image> _thumbnails = new Dictionary<string, Image>();
        private HashSet<string> _thumbRequests = new HashSet<string>();

        private string _typeFilter = "all";
        private string _clickBehavior = "paste";
        private string _windowSizeMode = "auto";
        private bool _paused;
        private ClipboardEntry _contextEntry;
        private bool _dragging;
        private Point _dragOffset;
        private bool _suppressDeactivateHide;
        private Timer _deactivateGuardTimer;
        private bool _applyingSize;

        private Font _titleFont;
        private Font _pillFont;
        private Font _cardTitleFont;
        private Font _metaFont;
        private Font _badgeFont;
        private Font _extFont;
        private Font _emptyFont;
        private Font _footerFont;

        public event Action<ClipboardEntry, bool> EntryReused;
        public event Action<ClipboardEntry> EntryPreviewRequested;
        public event Action<ClipboardEntry> EntryRemoved;
        public event Action<ClipboardEntry> EntryEvicted;
        public event Action HistoryChanged;
        public event Action SettingsRequested;
        public event Action PauseToggleRequested;
        public event Action<string, int, int> WindowSizeChanged;

        public Func<bool> IsChildWindowActive;

        public int MaxEntries { get; set; }
        public long MaxTotalSize { get; set; }
        public int CustomLogicalWidth { get; set; }
        public int CustomLogicalHeight { get; set; }

        public string WindowSizeMode
        {
            get { return _windowSizeMode; }
            set { _windowSizeMode = ClipLiteSettings.NormalizeWindowSizeMode(value); }
        }

        public string ClickBehavior
        {
            get { return _clickBehavior; }
            set
            {
                _clickBehavior = ClipLiteSettings.NormalizeClickBehavior(value);
                UpdateFooterText();
            }
        }

        public HistoryForm(SafeStorage storage, ThumbnailCache thumbCache)
        {
            _storage = storage;
            _thumbCache = thumbCache;
            MaxEntries = SafeStorage.MaxEntries;
            MaxTotalSize = SafeStorage.MaxTotalSize;
            InitializeComponent();
            ApplyTheme();
            UpdateFilter();
        }

        protected override bool ShowWithoutActivation
        {
            get { return false; }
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

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            UiTheme.ApplyWindowFrame(this, 12);
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            ApplyLayout();
            if (IsHandleCreated)
                UiTheme.ApplyWindowFrame(this, 12);
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            var p = UiTheme.Current;
            var g = e.Graphics;
            using (var pen = new Pen(p.Border))
            {
                g.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
            }
        }

        private void InitializeComponent()
        {
            this.Text = "ClipLite";
            this.FormBorderStyle = FormBorderStyle.None;
            this.ShowInTaskbar = false;
            this.TopMost = true;
            this.AutoScaleMode = AutoScaleMode.None;
            this.StartPosition = FormStartPosition.Manual;
            this.DoubleBuffered = true;

            _titleFont = UiTheme.CreateFont(10.5F, FontStyle.Bold);
            _pillFont = UiTheme.CreateFont(7.5F, FontStyle.Regular);
            _cardTitleFont = UiTheme.CreateFont(9.5F, FontStyle.Regular);
            _metaFont = UiTheme.CreateFont(8F, FontStyle.Regular);
            _badgeFont = UiTheme.CreateFont(7.5F, FontStyle.Regular);
            _extFont = UiTheme.CreateMonoFont(7.5F, FontStyle.Bold);
            _emptyFont = UiTheme.CreateFont(9F, FontStyle.Regular);
            _footerFont = UiTheme.CreateFont(8F, FontStyle.Regular);

            this.Font = _cardTitleFont;

            float scale = UiTheme.GetDpiScale(this);
            this.Size = new Size(UiTheme.Scale(LogicalWidth, scale), UiTheme.Scale(LogicalHeight, scale));

            BuildTitleBar();
            BuildSearchAndFilters();
            BuildCardList();
            BuildFooter();
            BuildMenus();

            _toolTip = new ToolTip { ShowAlways = true };
            _toolTip.SetToolTip(_pauseButton, "暂停 / 恢复监听");
            _toolTip.SetToolTip(_settingsButton, "设置");
            _toolTip.SetToolTip(_closeButton, "关闭 (Esc)");

            this.Controls.Add(_titleBar);
            this.Controls.Add(_searchBox);
            this.Controls.Add(_filterBar);
            this.Controls.Add(_cardList);
            this.Controls.Add(_emptyLabel);
            this.Controls.Add(_footerBar);

            ApplyLayout();
        }

        private void BuildTitleBar()
        {
            _titleBar = new Panel();
            _titleBar.MouseDown += OnTitleMouseDown;
            _titleBar.MouseMove += OnTitleMouseMove;
            _titleBar.MouseUp += OnTitleMouseUp;
            _titleBar.Paint += delegate(object s, PaintEventArgs e)
            {
                using (var pen = new Pen(UiTheme.Current.BorderSoft))
                    e.Graphics.DrawLine(pen, 0, _titleBar.Height - 1, _titleBar.Width, _titleBar.Height - 1);
            };

            _logoBox = new PictureBox { BackColor = Color.Transparent };
            _logoBox.Paint += delegate(object s, PaintEventArgs e)
            {
                var p = UiTheme.Current;
                UiTheme.DrawClipboardLogo(e.Graphics,
                    new RectangleF(0, 0, _logoBox.Width - 0.5f, _logoBox.Height - 0.5f),
                    p.AccentSoft, p.Accent);
            };
            _logoBox.MouseDown += OnTitleMouseDown;
            _logoBox.MouseMove += OnTitleMouseMove;
            _logoBox.MouseUp += OnTitleMouseUp;
            _titleBar.Controls.Add(_logoBox);

            _titleLabel = new Label
            {
                Text = "剪贴板历史",
                Font = _titleFont,
                AutoSize = true,
                BackColor = Color.Transparent
            };
            _titleLabel.MouseDown += OnTitleMouseDown;
            _titleLabel.MouseMove += OnTitleMouseMove;
            _titleLabel.MouseUp += OnTitleMouseUp;
            _titleBar.Controls.Add(_titleLabel);

            _statusPill = new Panel { BackColor = Color.Transparent };
            _statusPill.Paint += OnStatusPillPaint;
            _statusPill.MouseDown += OnTitleMouseDown;
            _statusPill.MouseMove += OnTitleMouseMove;
            _statusPill.MouseUp += OnTitleMouseUp;
            _titleBar.Controls.Add(_statusPill);

            _pauseButton = new FluentIconButton { IconKind = FluentIconKind.Pause, Radius = 6 };
            _pauseButton.Click += delegate
            {
                if (PauseToggleRequested != null) PauseToggleRequested();
            };
            _titleBar.Controls.Add(_pauseButton);

            _settingsButton = new FluentIconButton { IconKind = FluentIconKind.Settings, Radius = 6 };
            _settingsButton.Click += delegate
            {
                Hide();
                if (SettingsRequested != null) SettingsRequested();
            };
            _titleBar.Controls.Add(_settingsButton);

            _closeButton = new FluentIconButton { IconKind = FluentIconKind.Close, Radius = 6 };
            _closeButton.Click += delegate { Hide(); };
            _titleBar.Controls.Add(_closeButton);
        }

        private void OnStatusPillPaint(object sender, PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var p = UiTheme.Current;
            float scale = UiTheme.GetDpiScale(this);

            Color bg = _paused ? p.PinBg : p.SuccessBg;
            Color fg = _paused ? p.PinText : p.Success;
            string label = _paused ? "已暂停" : "监听中";

            var rect = new RectangleF(0.5f, 0.5f, _statusPill.Width - 1.5f, _statusPill.Height - 1.5f);
            using (var path = UiTheme.RoundedRectF(rect, rect.Height / 2.0f))
            using (var brush = new SolidBrush(bg))
            {
                g.FillPath(brush, path);
            }

            float dotSize = UiTheme.ScaleF(6, scale);
            float dotX = UiTheme.ScaleF(8, scale);
            float dotY = (_statusPill.Height - dotSize) / 2.0f;
            using (var dotBrush = new SolidBrush(fg))
                g.FillEllipse(dotBrush, dotX, dotY, dotSize, dotSize);

            int textX = (int)(dotX + dotSize + UiTheme.ScaleF(5, scale));
            TextRenderer.DrawText(g, label, _pillFont,
                new Rectangle(textX, 0, Math.Max(10, _statusPill.Width - textX), _statusPill.Height),
                fg, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
        }

        private void BuildSearchAndFilters()
        {
            _searchBox = new FluentTextBox
            {
                Radius = 9,
                Font = _cardTitleFont,
                CueText = "搜索文本、文件路径、格式…"
            };

            _searchIcon = new Label
            {
                BackColor = Color.Transparent,
                Cursor = Cursors.IBeam
            };
            _searchIcon.Paint += delegate(object s, PaintEventArgs e)
            {
                UiTheme.DrawVectorIcon(e.Graphics, FluentIconKind.Search,
                    new RectangleF(0, 0, _searchIcon.Width, _searchIcon.Height),
                    UiTheme.Current.TextMuted, 1.6f, false);
            };
            _searchIcon.Click += delegate { _searchBox.InnerTextBox.Focus(); };
            _searchBox.Controls.Add(_searchIcon);

            _clearSearchBtn = new Label
            {
                Text = "清空",
                Font = _pillFont,
                TextAlign = ContentAlignment.MiddleCenter,
                Cursor = Cursors.Hand,
                Visible = false
            };
            _clearSearchBtn.Paint += delegate(object s, PaintEventArgs e)
            {
                var g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                var p = UiTheme.Current;
                g.Clear(p.InputBg);
                float scale = UiTheme.GetDpiScale(this);
                var rect = new RectangleF(0.5f, 0.5f, _clearSearchBtn.Width - 1.5f, _clearSearchBtn.Height - 1.5f);
                using (var path = UiTheme.RoundedRectF(rect, UiTheme.ScaleF(4, scale)))
                using (var brush = new SolidBrush(p.ControlBg))
                {
                    g.FillPath(brush, path);
                }
                TextRenderer.DrawText(g, "清空", _pillFont,
                    new Rectangle(0, 0, _clearSearchBtn.Width, _clearSearchBtn.Height), p.TextMuted,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
            };
            _clearSearchBtn.Click += delegate
            {
                _searchBox.Text = "";
                _searchBox.InnerTextBox.Focus();
            };
            _searchBox.Controls.Add(_clearSearchBtn);

            _searchBox.InnerTextBox.TextChanged += delegate
            {
                _clearSearchBtn.Visible = !string.IsNullOrEmpty(_searchBox.Text);
                LayoutSearchInner();
                UpdateFilter();
            };
            _searchBox.InnerTextBox.KeyDown += OnSearchKeyDown;
            _searchBox.Resize += delegate { LayoutSearchInner(); };

            _filterBar = new FilterCapsuleBar(_metaFont);
            _filterBar.FilterChanged += delegate(string key)
            {
                _typeFilter = key;
                UpdateFilter();
            };
        }

        private void LayoutSearchInner()
        {
            if (_searchBox == null) return;
            float scale = UiTheme.GetDpiScale(this);
            int iconSize = UiTheme.Scale(18, scale);
            int padX = UiTheme.Scale(10, scale);
            _searchIcon.SetBounds(padX, (_searchBox.Height - iconSize) / 2, iconSize, iconSize);

            int clearW = _clearSearchBtn.Visible ? UiTheme.Scale(36, scale) : 0;
            int clearH = UiTheme.Scale(20, scale);
            if (_clearSearchBtn.Visible)
                _clearSearchBtn.SetBounds(_searchBox.Width - padX - clearW, (_searchBox.Height - clearH) / 2, clearW, clearH);

            int textLeft = _searchIcon.Right + UiTheme.Scale(8, scale);
            int rightReserve = _clearSearchBtn.Visible ? (clearW + UiTheme.Scale(16, scale)) : UiTheme.Scale(10, scale);
            int textH = Math.Max(18, _searchBox.InnerTextBox.PreferredHeight);
            _searchBox.InnerTextBox.SetBounds(
                textLeft,
                Math.Max(2, (_searchBox.Height - textH) / 2),
                Math.Max(40, _searchBox.Width - textLeft - rightReserve),
                textH);
        }

        private void BuildCardList()
        {
            _cardList = new HistoryCardList(this);
            _cardList.EntryClicked += delegate(ClipboardEntry entry, bool forcePlain)
            {
                if (EntryReused != null) EntryReused(entry, forcePlain);
            };
            _cardList.PreviewClicked += delegate(ClipboardEntry entry)
            {
                if (EntryPreviewRequested != null) EntryPreviewRequested(entry);
            };
            _cardList.PinClicked += delegate(ClipboardEntry entry)
            {
                TogglePin(entry.Id);
            };
            _cardList.DeleteClicked += delegate(ClipboardEntry entry)
            {
                RemoveEntry(entry.Id);
            };
            _cardList.RightClicked += OnCardRightClicked;
            _cardList.KeyDown += OnListKeyDown;

            _emptyLabel = new Label
            {
                TextAlign = ContentAlignment.MiddleCenter,
                Font = _emptyFont,
                Visible = false
            };
        }

        private void BuildFooter()
        {
            _footerBar = new Panel();
            _footerBar.Paint += delegate(object s, PaintEventArgs e)
            {
                var p = UiTheme.Current;
                using (var pen = new Pen(p.BorderSoft))
                    e.Graphics.DrawLine(pen, 0, 0, _footerBar.Width, 0);

                // Subtle bottom-right resize grip hint
                float scale = UiTheme.GetDpiScale(this);
                int r = _footerBar.Width - UiTheme.Scale(4, scale);
                int b = _footerBar.Height - UiTheme.Scale(4, scale);
                using (var gripPen = new Pen(p.TextMuted, Math.Max(1.0f, scale)))
                {
                    e.Graphics.DrawLine(gripPen, r - UiTheme.Scale(6, scale), b, r, b - UiTheme.Scale(6, scale));
                    e.Graphics.DrawLine(gripPen, r - UiTheme.Scale(2, scale), b, r, b - UiTheme.Scale(2, scale));
                }
            };

            _footerCountLabel = new Label
            {
                Font = _footerFont,
                AutoSize = false,
                TextAlign = ContentAlignment.MiddleLeft
            };
            _footerHintLabel = new Label
            {
                Font = _footerFont,
                AutoSize = false,
                TextAlign = ContentAlignment.MiddleRight,
                AutoEllipsis = true
            };

            _footerBar.Controls.Add(_footerCountLabel);
            _footerBar.Controls.Add(_footerHintLabel);
            UpdateFooterText();
        }

        private void BuildMenus()
        {
            _itemMenu = new ContextMenuStrip();
            _miReuse = new ToolStripMenuItem("复制并粘贴");
            _miReuse.Click += delegate { if (_contextEntry != null && EntryReused != null) EntryReused(_contextEntry, false); };

            _miReusePlain = new ToolStripMenuItem("纯文本复制 / 粘贴");
            _miReusePlain.Click += delegate { if (_contextEntry != null && EntryReused != null) EntryReused(_contextEntry, true); };

            _miPreview = new ToolStripMenuItem("预览 / 编辑 (Space)");
            _miPreview.Click += delegate { if (_contextEntry != null && EntryPreviewRequested != null) EntryPreviewRequested(_contextEntry); };

            _miExtra = new ToolStripMenuItem("打开");
            _miExtra.Click += OnExtraMenuClick;
            _miSepExtra = new ToolStripSeparator();

            _miPin = new ToolStripMenuItem("置顶 (Ctrl+P)");
            _miPin.Click += delegate { if (_contextEntry != null) TogglePin(_contextEntry.Id); };

            _miDelete = new ToolStripMenuItem("删除 (Delete)");
            _miDelete.Click += delegate { if (_contextEntry != null) RemoveEntry(_contextEntry.Id); };

            _itemMenu.Items.Add(_miReuse);
            _itemMenu.Items.Add(_miReusePlain);
            _itemMenu.Items.Add(_miPreview);
            _itemMenu.Items.Add(_miSepExtra);
            _itemMenu.Items.Add(_miExtra);
            _itemMenu.Items.Add(new ToolStripSeparator());
            _itemMenu.Items.Add(_miPin);
            _itemMenu.Items.Add(_miDelete);
        }

        private void OnCardRightClicked(ClipboardEntry entry, Point clientPoint)
        {
            if (entry == null) return;
            _contextEntry = entry;
            _miReuse.Text = _clickBehavior == "paste" ? "直接粘贴" : "复制到剪贴板";
            _miPin.Text = entry.IsPinned ? "取消置顶 (Ctrl+P)" : "置顶 (Ctrl+P)";
            _miReusePlain.Visible = (entry.Type != "image");

            bool showExtra = false;
            if (entry.Type == "filelist")
            {
                string[] paths = entry.GetFilePaths();
                if (paths.Length > 0)
                {
                    _miExtra.Text = "打开所在文件夹";
                    _miExtra.Tag = paths[0];
                    showExtra = true;
                }
            }
            else if (entry.Type == "text" && IsHttpUrl(entry.Text))
            {
                _miExtra.Text = "在浏览器中打开链接";
                _miExtra.Tag = entry.Text.Trim();
                showExtra = true;
            }
            _miSepExtra.Visible = showExtra;
            _miExtra.Visible = showExtra;

            SuppressDeactivateFor(300);
            _itemMenu.Show(_cardList, clientPoint);
        }

        private void OnExtraMenuClick(object sender, EventArgs e)
        {
            string target = _miExtra.Tag as string;
            if (string.IsNullOrEmpty(target)) return;
            try
            {
                if (_contextEntry != null && _contextEntry.Type == "filelist")
                {
                    if (File.Exists(target))
                        Process.Start("explorer.exe", "/select,\"" + target + "\"");
                    else
                    {
                        string dir = Directory.Exists(target) ? target : Path.GetDirectoryName(target);
                        if (!string.IsNullOrEmpty(dir) && Directory.Exists(dir))
                            Process.Start("explorer.exe", "\"" + dir + "\"");
                    }
                }
                else if (IsHttpUrl(target))
                {
                    Process.Start(new ProcessStartInfo(target) { UseShellExecute = true });
                }
            }
            catch { }
        }

        private static bool IsHttpUrl(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return false;
            string t = text.Trim();
            return (t.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
                || t.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
                && t.IndexOf(' ') < 0 && t.IndexOf('\n') < 0;
        }

        private void ApplyLayout()
        {
            if (_titleBar == null) return;
            float scale = UiTheme.GetDpiScale(this);
            int w = ClientSize.Width;
            int h = ClientSize.Height;

            int headerH = UiTheme.Scale(48, scale);
            int padX = UiTheme.Scale(14, scale);

            _titleBar.SetBounds(0, 0, w, headerH);
            int logoSize = UiTheme.Scale(24, scale);
            _logoBox.SetBounds(padX, (headerH - logoSize) / 2, logoSize, logoSize);
            _titleLabel.Location = new Point(_logoBox.Right + UiTheme.Scale(10, scale),
                (headerH - _titleLabel.Height) / 2);

            int pillW = UiTheme.Scale(62, scale);
            int pillH = UiTheme.Scale(20, scale);
            _statusPill.SetBounds(_titleLabel.Right + UiTheme.Scale(8, scale), (headerH - pillH) / 2, pillW, pillH);

            int iconBtn = UiTheme.Scale(28, scale);
            int btnY = (headerH - iconBtn) / 2;
            int btnGap = UiTheme.Scale(4, scale);
            _closeButton.SetBounds(w - padX - iconBtn, btnY, iconBtn, iconBtn);
            _settingsButton.SetBounds(_closeButton.Left - btnGap - iconBtn, btnY, iconBtn, iconBtn);
            _pauseButton.SetBounds(_settingsButton.Left - btnGap - iconBtn, btnY, iconBtn, iconBtn);

            int searchTop = headerH + UiTheme.Scale(10, scale);
            int searchH = UiTheme.Scale(38, scale);
            _searchBox.SetBounds(padX, searchTop, Math.Max(120, w - padX * 2), searchH);
            LayoutSearchInner();

            int filterTop = _searchBox.Bottom + UiTheme.Scale(8, scale);
            int filterH = UiTheme.Scale(28, scale);
            _filterBar.SetBounds(padX, filterTop, Math.Max(120, w - padX * 2), filterH);

            int footerH = UiTheme.Scale(32, scale);
            _footerBar.SetBounds(0, h - footerH, w, footerH);
            int countW = UiTheme.Scale(116, scale);
            _footerCountLabel.SetBounds(padX, 0, countW, footerH);
            int hintRightPad = padX + UiTheme.Scale(10, scale);
            _footerHintLabel.SetBounds(_footerCountLabel.Right + UiTheme.Scale(4, scale), 0,
                Math.Max(60, w - _footerCountLabel.Right - hintRightPad - UiTheme.Scale(4, scale)), footerH);

            int listTop = _filterBar.Bottom + UiTheme.Scale(6, scale);
            int listH = Math.Max(60, _footerBar.Top - listTop - UiTheme.Scale(4, scale));
            _cardList.SetBounds(UiTheme.Scale(6, scale), listTop, Math.Max(100, w - UiTheme.Scale(12, scale)), listH);
            _emptyLabel.SetBounds(padX, listTop, Math.Max(100, w - padX * 2), listH);
            _emptyLabel.BringToFront();
        }

        public void ApplyTheme()
        {
            var p = UiTheme.Current;
            this.BackColor = p.Surface;
            _titleBar.BackColor = p.Surface;
            _titleLabel.ForeColor = p.TextPrimary;
            _searchBox.ApplyTheme();
            _emptyLabel.BackColor = p.Surface;
            _emptyLabel.ForeColor = p.TextMuted;
            _footerBar.BackColor = p.FooterBg;
            _footerCountLabel.ForeColor = p.TextMuted;
            _footerHintLabel.ForeColor = p.TextMuted;
            _cardList.BackColor = p.Surface;

            _statusPill.Invalidate();
            _logoBox.Invalidate();
            _pauseButton.Invalidate();
            _settingsButton.Invalidate();
            _closeButton.Invalidate();
            _filterBar.Invalidate();
            _cardList.Invalidate();
            _clearSearchBtn.Invalidate();

            if (IsHandleCreated)
                UiTheme.ApplyWindowFrame(this, 12);
            Invalidate(true);
        }

        public void ApplySizeForScreen(Rectangle workingArea, float monitorScale)
        {
            if (monitorScale <= 0.1f) monitorScale = 1.0f;

            int logicalW = 420;
            int logicalH = 520;
            switch (_windowSizeMode)
            {
                case "compact":
                    logicalW = 360;
                    logicalH = 440;
                    break;
                case "normal":
                    logicalW = 440;
                    logicalH = 540;
                    break;
                case "large":
                    logicalW = 540;
                    logicalH = 660;
                    break;
                case "custom":
                    logicalW = CustomLogicalWidth > 0 ? CustomLogicalWidth : 420;
                    logicalH = CustomLogicalHeight > 0 ? CustomLogicalHeight : 520;
                    break;
                default:
                    logicalW = 420;
                    logicalH = 520;
                    break;
            }

            int targetW = UiTheme.Scale(logicalW, monitorScale);
            int targetH = UiTheme.Scale(logicalH, monitorScale);

            int minW = Math.Min(Math.Max(200, workingArea.Width - 20), UiTheme.Scale(340, monitorScale));
            int minH = Math.Min(Math.Max(220, workingArea.Height - 20), UiTheme.Scale(360, monitorScale));

            int maxW = _windowSizeMode == "auto"
                ? (int)(workingArea.Width * 0.28f)
                : (int)(workingArea.Width * 0.85f);
            int maxH = _windowSizeMode == "auto"
                ? (int)(workingArea.Height * 0.60f)
                : (int)(workingArea.Height * 0.86f);

            maxW = Math.Max(minW, maxW);
            maxH = Math.Max(minH, maxH);

            int finalW = Math.Max(minW, Math.Min(maxW, targetW));
            int finalH = Math.Max(minH, Math.Min(maxH, targetH));

            _applyingSize = true;
            try
            {
                this.MinimumSize = new Size(minW, minH);
                this.MaximumSize = new Size(
                    Math.Max(minW, (int)(workingArea.Width * 0.92f)),
                    Math.Max(minH, (int)(workingArea.Height * 0.92f)));
                if (this.Size.Width != finalW || this.Size.Height != finalH)
                    this.Size = new Size(finalW, finalH);
                ApplyLayout();
            }
            finally
            {
                _applyingSize = false;
            }
        }

        private void ClampLocationToScreen(Rectangle area)
        {
            int x = Left;
            int y = Top;
            if (x + Width > area.Right - 8) x = area.Right - Width - 8;
            if (x < area.Left + 8) x = area.Left + 8;
            if (y + Height > area.Bottom - 8) y = area.Bottom - Height - 8;
            if (y < area.Top + 8) y = area.Top + 8;
            this.Location = new Point(x, y);
        }

        protected override void WndProc(ref Message m)
        {
            const int WM_NCHITTEST = 0x0084;
            const int WM_DPICHANGED = 0x02E0;
            const int HTCLIENT = 1;
            const int HTLEFT = 10;
            const int HTRIGHT = 11;
            const int HTTOP = 12;
            const int HTTOPLEFT = 13;
            const int HTTOPRIGHT = 14;
            const int HTBOTTOM = 15;
            const int HTBOTTOMLEFT = 16;
            const int HTBOTTOMRIGHT = 17;

            base.WndProc(ref m);

            if (m.Msg == WM_NCHITTEST && (int)m.Result == HTCLIENT)
            {
                int lParam = m.LParam.ToInt32();
                int sx = (short)(lParam & 0xFFFF);
                int sy = (short)((lParam >> 16) & 0xFFFF);
                Point pt = PointToClient(new Point(sx, sy));
                int grip = UiTheme.Scale(6, UiTheme.GetDpiScale(this));

                bool left = pt.X <= grip;
                bool right = pt.X >= ClientSize.Width - grip;
                bool top = pt.Y <= grip;
                bool bottom = pt.Y >= ClientSize.Height - grip;

                if (top && left) m.Result = (IntPtr)HTTOPLEFT;
                else if (top && right) m.Result = (IntPtr)HTTOPRIGHT;
                else if (bottom && left) m.Result = (IntPtr)HTBOTTOMLEFT;
                else if (bottom && right) m.Result = (IntPtr)HTBOTTOMRIGHT;
                else if (left) m.Result = (IntPtr)HTLEFT;
                else if (right) m.Result = (IntPtr)HTRIGHT;
                else if (top) m.Result = (IntPtr)HTTOP;
                else if (bottom) m.Result = (IntPtr)HTBOTTOM;
            }
            else if (m.Msg == WM_DPICHANGED)
            {
                ApplyLayout();
                Invalidate(true);
            }
        }

        protected override void OnResizeEnd(EventArgs e)
        {
            base.OnResizeEnd(e);
            if (_applyingSize) return;
            float scale = UiTheme.GetDpiScale(this);
            if (scale <= 0.1f) scale = 1.0f;
            CustomLogicalWidth = Math.Max(340, (int)Math.Round(Width / scale));
            CustomLogicalHeight = Math.Max(360, (int)Math.Round(Height / scale));
            _windowSizeMode = "custom";
            if (WindowSizeChanged != null)
                WindowSizeChanged(_windowSizeMode, CustomLogicalWidth, CustomLogicalHeight);
        }

        public void SetPaused(bool paused)
        {
            _paused = paused;
            _pauseButton.IconKind = paused ? FluentIconKind.Play : FluentIconKind.Pause;
            _statusPill.Invalidate();
            _pauseButton.Invalidate();
        }

        public void SetEntries(List<ClipboardEntry> entries)
        {
            _allEntries = entries ?? new List<ClipboardEntry>();
            DisposeThumbnails();
            UpdateFilter();
        }

        public List<ClipboardEntry> GetAllEntries()
        {
            return _allEntries;
        }

        public void AddEntry(ClipboardEntry entry)
        {
            if (entry == null) return;
            _allEntries.Insert(0, entry);
            TrimEntries();
            UpdateFilter();
        }

        /// <summary>Enforces MaxEntries and MaxTotalSize by evicting oldest unpinned entries first.
        /// Pinned entries are never evicted automatically.</summary>
        public void TrimEntries()
        {
            int limitCount = Math.Max(1, MaxEntries);
            while (_allEntries.Count > limitCount)
            {
                int evictIdx = FindOldestUnpinnedIndex();
                if (evictIdx < 0) break;
                EvictAt(evictIdx);
            }

            if (MaxTotalSize > 0)
            {
                long totalSize = ComputeEntriesTotalSize();
                while (totalSize > MaxTotalSize)
                {
                    int evictIdx = FindOldestUnpinnedIndex();
                    if (evictIdx < 0) break;
                    long entrySize = Math.Max(0, _allEntries[evictIdx].Size);
                    EvictAt(evictIdx);
                    totalSize -= entrySize;
                }
            }
        }

        private int FindOldestUnpinnedIndex()
        {
            for (int i = _allEntries.Count - 1; i >= 0; i--)
            {
                if (!_allEntries[i].IsPinned)
                    return i;
            }
            return -1;
        }

        private long ComputeEntriesTotalSize()
        {
            long sum = 0;
            for (int i = 0; i < _allEntries.Count; i++)
            {
                if (_allEntries[i].Size > 0)
                    sum += _allEntries[i].Size;
            }
            return sum;
        }

        private void EvictAt(int index)
        {
            var dropped = _allEntries[index];
            _allEntries.RemoveAt(index);
            RemoveThumbnail(dropped);
            if (EntryEvicted != null)
                EntryEvicted(dropped);
        }

        public void MoveToTop(string entryId)
        {
            int idx = _allEntries.FindIndex(e => e.Id == entryId);
            if (idx >= 0)
            {
                var entry = _allEntries[idx];
                entry.Timestamp = DateTime.Now;
                _allEntries.RemoveAt(idx);
                _allEntries.Insert(0, entry);
                UpdateFilter();
            }
        }

        public void RefreshList()
        {
            UpdateFilter();
        }

        public void FocusSearch()
        {
            _searchBox.InnerTextBox.Focus();
            _searchBox.InnerTextBox.SelectAll();
        }

        public void ClearEntries()
        {
            _allEntries.Clear();
            DisposeThumbnails();
            UpdateFilter();
        }

        public void RemoveEntry(string entryId)
        {
            int idx = _allEntries.FindIndex(e => e.Id == entryId);
            if (idx < 0) return;

            var entry = _allEntries[idx];
            _allEntries.RemoveAt(idx);
            RemoveThumbnail(entry);
            UpdateFilter();

            if (EntryRemoved != null) EntryRemoved(entry);
        }

        public void TogglePin(string entryId)
        {
            var entry = _allEntries.FirstOrDefault(e => e.Id == entryId);
            if (entry == null) return;

            entry.IsPinned = !entry.IsPinned;
            UpdateFilter();
            if (HistoryChanged != null) HistoryChanged();
        }

        public void DeleteSelected()
        {
            var sel = _cardList.SelectedEntry;
            if (sel != null)
                RemoveEntry(sel.Id);
        }

        private void UpdateFilter()
        {
            string query = (_searchBox.Text ?? "").Trim();
            IEnumerable<ClipboardEntry> matches = _allEntries.Where(MatchesType);

            if (query.Length > 0)
                matches = matches.Where(e => BuildHaystack(e)
                    .IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0);

            ClipboardEntry prev = _cardList.SelectedEntry;
            string selectedId = prev != null ? prev.Id : null;

            _filteredEntries = matches
                .OrderByDescending(e => e.IsPinned)
                .ThenByDescending(e => e.Timestamp)
                .ToList();

            _cardList.SetItems(_filteredEntries, query, selectedId);
            UpdateEmptyState(query);
            UpdateFooterText();
        }

        private void UpdateFooterText()
        {
            if (_footerCountLabel == null) return;
            int total = _allEntries.Count;
            int shown = _filteredEntries.Count;
            _footerCountLabel.Text = (total == shown)
                ? ("共 " + total + " 条")
                : ("共 " + total + " 条 · 命中 " + shown + " 条");
            _footerHintLabel.Text = (_clickBehavior == "paste" ? "点击直接粘贴" : "点击仅复制")
                + " · Shift 纯文本 · Space 预览 · Ctrl+1~9";
        }

        private bool MatchesType(ClipboardEntry entry)
        {
            switch (_typeFilter)
            {
                case "text": return entry.Type == "text";
                case "image": return entry.Type == "image";
                case "filelist": return entry.Type == "filelist";
                case "richtext": return entry.Type == "richtext" || entry.Type == "html";
                case "pinned": return entry.IsPinned;
                default: return true;
            }
        }

        private static string BuildHaystack(ClipboardEntry entry)
        {
            string text = entry.Text ?? "";
            if (text.Length > 4096) text = text.Substring(0, 4096);
            string rtf = entry.RtfPreview ?? "";
            if (rtf.Length > 4096) rtf = rtf.Substring(0, 4096);
            string paths = (entry.FilePathsRaw ?? "").Replace('\0', ' ');
            if (paths.Length > 4096) paths = paths.Substring(0, 4096);
            return text + "\n"
                + rtf + "\n"
                + paths + "\n"
                + entry.TypeDisplay + "\n"
                + entry.CleanTitle + "\n"
                + entry.MetaSubtitle;
        }

        private void UpdateEmptyState(string query)
        {
            _emptyLabel.Visible = _filteredEntries.Count == 0;
            if (query.Length > 0)
                _emptyLabel.Text = "没有找到匹配的记录\r\n试试清空关键词或切换筛选标签";
            else if (_typeFilter == "pinned")
                _emptyLabel.Text = "还没有置顶记录\r\n在条目上按 Ctrl+P 或点击置顶按钮";
            else if (_typeFilter != "all")
                _emptyLabel.Text = "此类型暂时没有记录";
            else
                _emptyLabel.Text = "还没有剪贴板记录\r\n复制任意内容后会自动出现在这里";
        }

        private void OnSearchKeyDown(object sender, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Down)
            {
                if (_filteredEntries.Count > 0)
                {
                    _cardList.SelectedIndex = 0;
                    _cardList.Focus();
                }
                e.SuppressKeyPress = true;
            }
            else if (e.KeyCode == Keys.Enter)
            {
                if (_filteredEntries.Count > 0 && EntryReused != null)
                    EntryReused(_filteredEntries[0], e.Shift);
                e.SuppressKeyPress = true;
            }
            else if (e.KeyCode == Keys.Escape)
            {
                Hide();
                e.SuppressKeyPress = true;
            }
        }

        private void OnListKeyDown(object sender, KeyEventArgs e)
        {
            var entry = _cardList.SelectedEntry;
            if (e.KeyCode == Keys.Enter && entry != null)
            {
                if (EntryReused != null) EntryReused(entry, e.Shift);
                e.SuppressKeyPress = true;
            }
            else if (e.KeyCode == Keys.Space && entry != null)
            {
                if (EntryPreviewRequested != null) EntryPreviewRequested(entry);
                e.SuppressKeyPress = true;
            }
            else if (e.KeyCode == Keys.Up)
            {
                if (_cardList.SelectedIndex <= 0)
                    FocusSearch();
                else
                    _cardList.SelectedIndex = _cardList.SelectedIndex - 1;
                e.SuppressKeyPress = true;
            }
            else if (e.KeyCode == Keys.Down)
            {
                if (_cardList.SelectedIndex < _filteredEntries.Count - 1)
                    _cardList.SelectedIndex = _cardList.SelectedIndex + 1;
                e.SuppressKeyPress = true;
            }
            else if (e.KeyCode == Keys.Delete && entry != null)
            {
                RemoveEntry(entry.Id);
                e.SuppressKeyPress = true;
            }
            else if (e.Control && e.KeyCode == Keys.P && entry != null)
            {
                TogglePin(entry.Id);
                e.SuppressKeyPress = true;
            }
            else if (e.KeyCode == Keys.Escape)
            {
                Hide();
                e.SuppressKeyPress = true;
            }
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == Keys.Escape)
            {
                Hide();
                return true;
            }
            if ((keyData & Keys.Control) == Keys.Control && (keyData & Keys.KeyCode) == Keys.F)
            {
                FocusSearch();
                return true;
            }
            if ((keyData & Keys.Control) == Keys.Control)
            {
                Keys code = keyData & Keys.KeyCode;
                int slot = -1;
                if (code >= Keys.D1 && code <= Keys.D9) slot = code - Keys.D1;
                else if (code >= Keys.NumPad1 && code <= Keys.NumPad9) slot = code - Keys.NumPad1;

                if (slot >= 0 && slot < _filteredEntries.Count)
                {
                    _cardList.SelectedIndex = slot;
                    if (EntryReused != null)
                        EntryReused(_filteredEntries[slot], (keyData & Keys.Shift) == Keys.Shift);
                    return true;
                }
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        internal Image GetOrRequestThumbnail(ClipboardEntry entry)
        {
            if (entry == null || string.IsNullOrEmpty(entry.ImageFile)) return null;
            Image img;
            if (_thumbnails.TryGetValue(entry.ImageFile, out img) && img != null)
                return img;

            if (_thumbCache == null || _storage == null) return null;
            string key = entry.ImageFile;
            if (_thumbRequests.Contains(key)) return null;

            _thumbRequests.Add(key);
            _thumbCache.GetThumbnail(key, _storage, this, delegate(string k, Image loaded)
            {
                if (IsDisposed)
                {
                    if (loaded != null) loaded.Dispose();
                    return;
                }
                if (loaded == null) return;

                Image old;
                if (_thumbnails.TryGetValue(k, out old)) old.Dispose();
                _thumbnails[k] = loaded;
                if (_cardList != null && !_cardList.IsDisposed)
                    _cardList.Invalidate();
            });
            return null;
        }

        private void RemoveThumbnail(ClipboardEntry entry)
        {
            if (entry == null || string.IsNullOrEmpty(entry.ImageFile)) return;
            Image image;
            if (_thumbnails.TryGetValue(entry.ImageFile, out image))
            {
                try { image.Dispose(); } catch { }
                _thumbnails.Remove(entry.ImageFile);
            }
            _thumbRequests.Remove(entry.ImageFile);
        }

        private void DisposeThumbnails()
        {
            foreach (var image in _thumbnails.Values)
            {
                try { image.Dispose(); } catch { }
            }
            _thumbnails.Clear();
            _thumbRequests.Clear();
        }

        public void SuppressDeactivateFor(int milliseconds)
        {
            _suppressDeactivateHide = true;
            if (_deactivateGuardTimer == null)
            {
                _deactivateGuardTimer = new Timer { Interval = Math.Max(50, milliseconds) };
                _deactivateGuardTimer.Tick += delegate
                {
                    _deactivateGuardTimer.Stop();
                    _suppressDeactivateHide = false;
                };
            }
            else
            {
                _deactivateGuardTimer.Stop();
                _deactivateGuardTimer.Interval = Math.Max(50, milliseconds);
            }
            _deactivateGuardTimer.Start();
        }

        protected override void OnDeactivate(EventArgs e)
        {
            base.OnDeactivate(e);
            if (_suppressDeactivateHide) return;
            if (IsChildWindowActive != null && IsChildWindowActive()) return;
            Hide();
        }

        private void OnTitleMouseDown(object sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left) return;
            _dragging = true;
            Point screen = PointToScreen(e.Location);
            _dragOffset = new Point(screen.X - Left, screen.Y - Top);
        }

        private void OnTitleMouseMove(object sender, MouseEventArgs e)
        {
            if (!_dragging) return;
            Point screen = PointToScreen(e.Location);
            Location = new Point(screen.X - _dragOffset.X, screen.Y - _dragOffset.Y);
        }

        private void OnTitleMouseUp(object sender, MouseEventArgs e)
        {
            _dragging = false;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                DisposeThumbnails();
                if (_deactivateGuardTimer != null)
                {
                    _deactivateGuardTimer.Stop();
                    _deactivateGuardTimer.Dispose();
                    _deactivateGuardTimer = null;
                }
                if (_toolTip != null) _toolTip.Dispose();
                if (_itemMenu != null) _itemMenu.Dispose();
                if (_titleFont != null) _titleFont.Dispose();
                if (_pillFont != null) _pillFont.Dispose();
                if (_cardTitleFont != null) _cardTitleFont.Dispose();
                if (_metaFont != null) _metaFont.Dispose();
                if (_badgeFont != null) _badgeFont.Dispose();
                if (_extFont != null) _extFont.Dispose();
                if (_emptyFont != null) _emptyFont.Dispose();
                if (_footerFont != null) _footerFont.Dispose();
            }
            base.Dispose(disposing);
        }

        // ──────────────────────────────────────────────────────────
        //  FilterCapsuleBar — Horizontal pill filters
        // ──────────────────────────────────────────────────────────

        private class FilterCapsuleBar : Control
        {
            private readonly string[] _keys = new string[] { "all", "text", "image", "filelist", "richtext", "pinned" };
            private readonly string[] _labels = new string[] { "全部", "文本", "图片", "文件", "富文本", "置顶" };
            private readonly Font _font;
            private Rectangle[] _rects = new Rectangle[6];
            private int _selectedIndex = 0;
            private int _hoveredIndex = -1;

            public event Action<string> FilterChanged;

            public FilterCapsuleBar(Font font)
            {
                _font = font;
                Cursor = Cursors.Hand;
                SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
                    | ControlStyles.ResizeRedraw | ControlStyles.UserPaint | ControlStyles.SupportsTransparentBackColor, true);
                BackColor = Color.Transparent;
            }

            protected override void OnMouseMove(MouseEventArgs e)
            {
                base.OnMouseMove(e);
                int hit = HitTest(e.Location);
                if (hit != _hoveredIndex)
                {
                    _hoveredIndex = hit;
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
                if (e.Button != MouseButtons.Left) return;
                int hit = HitTest(e.Location);
                if (hit >= 0 && hit != _selectedIndex)
                {
                    _selectedIndex = hit;
                    Invalidate();
                    if (FilterChanged != null)
                        FilterChanged(_keys[hit]);
                }
            }

            private int HitTest(Point pt)
            {
                for (int i = 0; i < _rects.Length; i++)
                {
                    if (_rects[i].Contains(pt)) return i;
                }
                return -1;
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                var g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                var p = UiTheme.Current;
                float scale = UiTheme.GetDpiScale(this);
                int padX = UiTheme.Scale(11, scale);
                int gap = UiTheme.Scale(6, scale);
                int h = Math.Max(18, Height - UiTheme.Scale(4, scale));
                int y = (Height - h) / 2;
                int x = 0;

                for (int i = 0; i < _labels.Length; i++)
                {
                    Size sz = TextRenderer.MeasureText(g, _labels[i], _font,
                        new Size(int.MaxValue, int.MaxValue), TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
                    int w = sz.Width + padX * 2;
                    _rects[i] = new Rectangle(x, y, w, h);

                    bool active = (i == _selectedIndex);
                    bool hover = (i == _hoveredIndex);
                    Color bg = active ? p.AccentButtonBg : (hover ? p.CardHover : p.ControlBg);
                    Color fg = active ? p.AccentButtonText : (hover ? p.TextPrimary : p.TextSecondary);

                    using (var path = UiTheme.RoundedRectF(new RectangleF(x + 0.5f, y + 0.5f, w - 1f, h - 1f), h / 2.0f))
                    using (var brush = new SolidBrush(bg))
                    {
                        g.FillPath(brush, path);
                    }

                    TextRenderer.DrawText(g, _labels[i], _font, _rects[i], fg,
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter
                        | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);

                    x += w + gap;
                }
            }
        }

        // ──────────────────────────────────────────────────────────
        //  HistoryCardList — Virtual double-line cards + 5px scrollbar
        // ──────────────────────────────────────────────────────────

        private class HistoryCardList : Control
        {
            private readonly HistoryForm _owner;
            private List<ClipboardEntry> _items = new List<ClipboardEntry>();
            private string _query = "";
            private int _selectedIndex = -1;
            private int _hoveredIndex = -1;
            private int _hoveredAction = -1; // 0=preview, 1=pin, 2=plain, 3=delete
            private int _scrollOffset = 0;
            private bool _scrollHovered;
            private bool _scrollDragging;
            private int _scrollDragStartY;
            private int _scrollDragStartOffset;
            private int _lastToolTipIdx = -1;
            private int _lastToolTipAction = -1;
            private ToolTip _cardTip;

            public event Action<ClipboardEntry, bool> EntryClicked;
            public event Action<ClipboardEntry> PreviewClicked;
            public event Action<ClipboardEntry> PinClicked;
            public event Action<ClipboardEntry> DeleteClicked;
            public event Action<ClipboardEntry, Point> RightClicked;

            public HistoryCardList(HistoryForm owner)
            {
                _owner = owner;
                _cardTip = new ToolTip { ShowAlways = true };
                SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
                    | ControlStyles.ResizeRedraw | ControlStyles.UserPaint | ControlStyles.Selectable, true);
            }

            public ClipboardEntry SelectedEntry
            {
                get
                {
                    if (_selectedIndex >= 0 && _selectedIndex < _items.Count)
                        return _items[_selectedIndex];
                    return null;
                }
            }

            public int SelectedIndex
            {
                get { return _selectedIndex; }
                set
                {
                    if (_items.Count == 0)
                    {
                        _selectedIndex = -1;
                        return;
                    }
                    int clamped = Math.Max(0, Math.Min(_items.Count - 1, value));
                    if (_selectedIndex != clamped)
                    {
                        _selectedIndex = clamped;
                        EnsureVisible(_selectedIndex);
                        Invalidate();
                    }
                }
            }

            public void SetItems(List<ClipboardEntry> items, string query, string preserveId)
            {
                _items = items ?? new List<ClipboardEntry>();
                _query = query ?? "";
                _hoveredIndex = -1;
                _hoveredAction = -1;

                _selectedIndex = -1;
                if (!string.IsNullOrEmpty(preserveId))
                {
                    for (int i = 0; i < _items.Count; i++)
                    {
                        if (_items[i].Id == preserveId)
                        {
                            _selectedIndex = i;
                            break;
                        }
                    }
                }
                if (_selectedIndex < 0 && _items.Count > 0)
                    _selectedIndex = 0;

                ClampScroll();
                Invalidate();
            }

            private int GetCardHeight(ClipboardEntry entry, float scale)
            {
                bool isImage = entry != null && entry.Type == "image" && !string.IsNullOrEmpty(entry.ImageFile);
                return UiTheme.Scale(isImage ? 90 : 88, scale);
            }

            private int GetTotalContentHeight(float scale)
            {
                if (_items.Count == 0) return 0;
                int gap = UiTheme.Scale(8, scale);
                int padTop = UiTheme.Scale(4, scale);
                int total = padTop * 2;
                for (int i = 0; i < _items.Count; i++)
                {
                    total += GetCardHeight(_items[i], scale);
                    if (i < _items.Count - 1) total += gap;
                }
                return total;
            }

            private Rectangle GetCardRect(int index, float scale)
            {
                int padX = UiTheme.Scale(8, scale);
                int rightReserve = NeedsScrollbar(scale) ? UiTheme.Scale(14, scale) : UiTheme.Scale(8, scale);
                int gap = UiTheme.Scale(8, scale);
                int y = UiTheme.Scale(4, scale) - _scrollOffset;
                for (int i = 0; i < index; i++)
                    y += GetCardHeight(_items[i], scale) + gap;
                int h = GetCardHeight(_items[index], scale);
                return new Rectangle(padX, y, Math.Max(40, Width - padX - rightReserve), h);
            }

            private bool NeedsScrollbar(float scale)
            {
                return GetTotalContentHeight(scale) > Height;
            }

            private void ClampScroll()
            {
                float scale = UiTheme.GetDpiScale(this);
                int maxScroll = Math.Max(0, GetTotalContentHeight(scale) - Height);
                if (_scrollOffset < 0) _scrollOffset = 0;
                if (_scrollOffset > maxScroll) _scrollOffset = maxScroll;
            }

            private void EnsureVisible(int index)
            {
                if (index < 0 || index >= _items.Count) return;
                float scale = UiTheme.GetDpiScale(this);
                int pad = UiTheme.Scale(4, scale);
                Rectangle rect = GetCardRect(index, scale);
                if (rect.Top < pad)
                    _scrollOffset -= (pad - rect.Top);
                else if (rect.Bottom > Height - pad)
                    _scrollOffset += (rect.Bottom - (Height - pad));
                ClampScroll();
            }

            private Rectangle GetScrollbarTrackRect(float scale)
            {
                int w = _scrollHovered || _scrollDragging ? UiTheme.Scale(7, scale) : UiTheme.Scale(5, scale);
                int marginRight = UiTheme.Scale(3, scale);
                int padY = UiTheme.Scale(4, scale);
                return new Rectangle(Width - w - marginRight, padY, w, Math.Max(20, Height - padY * 2));
            }

            private Rectangle GetScrollbarThumbRect(float scale)
            {
                int total = GetTotalContentHeight(scale);
                if (total <= Height) return Rectangle.Empty;
                Rectangle track = GetScrollbarTrackRect(scale);
                int thumbH = Math.Max(UiTheme.Scale(28, scale), (int)((Height / (float)total) * track.Height));
                int maxScroll = Math.Max(1, total - Height);
                int maxThumbY = Math.Max(0, track.Height - thumbH);
                int thumbY = track.Top + (int)((_scrollOffset / (float)maxScroll) * maxThumbY);
                return new Rectangle(track.Left, thumbY, track.Width, thumbH);
            }

            private Rectangle GetActionRect(Rectangle cardRect, int actionIdx, float scale)
            {
                int btnSize = UiTheme.Scale(24, scale);
                int gap = UiTheme.Scale(4, scale);
                int rightMargin = UiTheme.Scale(10, scale);
                int topMargin = UiTheme.Scale(8, scale);
                int totalSlots = 4;
                int x = cardRect.Right - rightMargin - (totalSlots - actionIdx) * btnSize - (totalSlots - 1 - actionIdx) * gap;
                return new Rectangle(x, cardRect.Top + topMargin, btnSize, btnSize);
            }

            private int HitTestCard(Point pt, float scale)
            {
                for (int i = 0; i < _items.Count; i++)
                {
                    Rectangle r = GetCardRect(i, scale);
                    if (r.Bottom < 0) continue;
                    if (r.Top > Height) break;
                    if (r.Contains(pt)) return i;
                }
                return -1;
            }

            protected override void OnMouseWheel(MouseEventArgs e)
            {
                base.OnMouseWheel(e);
                float scale = UiTheme.GetDpiScale(this);
                int step = UiTheme.Scale(72, scale);
                int deltaSteps = e.Delta / 120;
                _scrollOffset -= deltaSteps * step;
                ClampScroll();
                _hoveredIndex = HitTestCard(e.Location, scale);
                Invalidate();
            }

            protected override void OnMouseMove(MouseEventArgs e)
            {
                base.OnMouseMove(e);
                float scale = UiTheme.GetDpiScale(this);

                if (_scrollDragging)
                {
                    int total = GetTotalContentHeight(scale);
                    Rectangle track = GetScrollbarTrackRect(scale);
                    Rectangle thumb = GetScrollbarThumbRect(scale);
                    int travel = Math.Max(1, track.Height - thumb.Height);
                    int dy = e.Y - _scrollDragStartY;
                    int maxScroll = Math.Max(1, total - Height);
                    _scrollOffset = _scrollDragStartOffset + (int)((dy / (float)travel) * maxScroll);
                    ClampScroll();
                    Invalidate();
                    return;
                }

                bool scrollHit = NeedsScrollbar(scale)
                    && e.X >= Width - UiTheme.Scale(16, scale);
                if (scrollHit != _scrollHovered)
                {
                    _scrollHovered = scrollHit;
                    Invalidate();
                }

                int hit = scrollHit ? -1 : HitTestCard(e.Location, scale);
                int actHit = -1;
                if (hit >= 0)
                {
                    Rectangle cardRect = GetCardRect(hit, scale);
                    for (int a = 0; a < 4; a++)
                    {
                        if (GetActionRect(cardRect, a, scale).Contains(e.Location))
                        {
                            actHit = a;
                            break;
                        }
                    }
                }

                if (hit != _hoveredIndex || actHit != _hoveredAction)
                {
                    _hoveredIndex = hit;
                    _hoveredAction = actHit;
                    Invalidate();
                }

                if (actHit != _lastToolTipAction || hit != _lastToolTipIdx)
                {
                    _lastToolTipIdx = hit;
                    _lastToolTipAction = actHit;
                    if (hit >= 0 && actHit >= 0)
                    {
                        string tip = actHit == 0 ? "预览 / 编辑 (Space)"
                            : actHit == 1 ? (_items[hit].IsPinned ? "取消置顶" : "置顶")
                            : actHit == 2 ? "纯文本复制"
                            : "删除";
                        _cardTip.SetToolTip(this, tip);
                    }
                    else
                    {
                        _cardTip.SetToolTip(this, null);
                    }
                }

                Cursor = (hit >= 0 || scrollHit) ? Cursors.Hand : Cursors.Default;
            }

            protected override void OnMouseLeave(EventArgs e)
            {
                base.OnMouseLeave(e);
                _hoveredIndex = -1;
                _hoveredAction = -1;
                _scrollHovered = false;
                _cardTip.SetToolTip(this, null);
                Invalidate();
            }

            protected override void OnMouseDown(MouseEventArgs e)
            {
                base.OnMouseDown(e);
                Focus();
                float scale = UiTheme.GetDpiScale(this);

                if (e.Button == MouseButtons.Left && NeedsScrollbar(scale))
                {
                    Rectangle track = GetScrollbarTrackRect(scale);
                    Rectangle hitZone = new Rectangle(track.Left - UiTheme.Scale(6, scale), track.Top,
                        track.Width + UiTheme.Scale(9, scale), track.Height);
                    if (hitZone.Contains(e.Location))
                    {
                        Rectangle thumb = GetScrollbarThumbRect(scale);
                        if (!thumb.Contains(e.Location))
                        {
                            int total = GetTotalContentHeight(scale);
                            int maxScroll = Math.Max(1, total - Height);
                            float ratio = Math.Max(0, Math.Min(1, (e.Y - track.Top - thumb.Height / 2.0f) / Math.Max(1, track.Height - thumb.Height)));
                            _scrollOffset = (int)(ratio * maxScroll);
                            ClampScroll();
                            thumb = GetScrollbarThumbRect(scale);
                        }
                        _scrollDragging = true;
                        _scrollDragStartY = e.Y;
                        _scrollDragStartOffset = _scrollOffset;
                        Invalidate();
                        return;
                    }
                }

                int idx = HitTestCard(e.Location, scale);
                if (idx < 0) return;

                _selectedIndex = idx;
                Invalidate();

                if (e.Button == MouseButtons.Right)
                {
                    if (RightClicked != null)
                        RightClicked(_items[idx], e.Location);
                    return;
                }

                if (e.Button == MouseButtons.Left)
                {
                    Rectangle cardRect = GetCardRect(idx, scale);
                    for (int a = 0; a < 4; a++)
                    {
                        if (GetActionRect(cardRect, a, scale).Contains(e.Location))
                        {
                            var target = _items[idx];
                            if (a == 0 && PreviewClicked != null) PreviewClicked(target);
                            else if (a == 1 && PinClicked != null) PinClicked(target);
                            else if (a == 2 && EntryClicked != null) EntryClicked(target, true);
                            else if (a == 3 && DeleteClicked != null) DeleteClicked(target);
                            return;
                        }
                    }

                    bool shiftHeld = (ModifierKeys & Keys.Shift) == Keys.Shift;
                    if (EntryClicked != null)
                        EntryClicked(_items[idx], shiftHeld);
                }
            }

            protected override void OnMouseUp(MouseEventArgs e)
            {
                base.OnMouseUp(e);
                if (_scrollDragging)
                {
                    _scrollDragging = false;
                    Invalidate();
                }
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                var g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                var p = UiTheme.Current;
                g.Clear(p.Surface);

                if (_items.Count == 0) return;

                float scale = UiTheme.GetDpiScale(this);
                for (int i = 0; i < _items.Count; i++)
                {
                    Rectangle cardRect = GetCardRect(i, scale);
                    if (cardRect.Bottom < 0) continue;
                    if (cardRect.Top > Height) break;

                    DrawCard(g, _items[i], i, cardRect, scale);
                }

                if (NeedsScrollbar(scale))
                {
                    Rectangle thumb = GetScrollbarThumbRect(scale);
                    if (!thumb.IsEmpty)
                    {
                        Color thumbColor = (_scrollHovered || _scrollDragging) ? p.ScrollHover : p.ScrollThumb;
                        using (var path = UiTheme.RoundedRectF(new RectangleF(thumb.X, thumb.Y, thumb.Width, thumb.Height), thumb.Width / 2.0f))
                        using (var brush = new SolidBrush(thumbColor))
                        {
                            g.FillPath(brush, path);
                        }
                    }
                }
            }

            private void DrawCard(Graphics g, ClipboardEntry entry, int index, Rectangle card, float scale)
            {
                var p = UiTheme.Current;
                bool selected = (index == _selectedIndex);
                bool hovered = (index == _hoveredIndex);

                Color fill = selected ? p.CardSelected : (hovered ? p.CardHover : p.Card);
                Color border = selected ? p.Accent : p.BorderSoft;
                float radius = UiTheme.ScaleF(10, scale);

                var cardBounds = new RectangleF(card.X + 0.5f, card.Y + 0.5f, card.Width - 1.5f, card.Height - 1.5f);
                using (var path = UiTheme.RoundedRectF(cardBounds, radius))
                using (var fillBrush = new SolidBrush(fill))
                using (var borderPen = new Pen(border, selected ? 1.2f : 1.0f))
                {
                    g.FillPath(fillBrush, path);
                    g.DrawPath(borderPen, path);
                }

                if (selected)
                {
                    int barW = UiTheme.Scale(3, scale);
                    int barPadY = UiTheme.Scale(10, scale);
                    var barRect = new RectangleF(card.X + 1, card.Y + barPadY, barW, Math.Max(8, card.Height - barPadY * 2));
                    using (var barPath = UiTheme.RoundedRectF(barRect, barW / 2.0f))
                    using (var barBrush = new SolidBrush(p.AccentBar))
                    {
                        g.FillPath(barBrush, barPath);
                    }
                }

                int padX = UiTheme.Scale(12, scale);
                int padY = UiTheme.Scale(8, scale);
                int contentX = card.X + padX;

                if (entry.Type == "image" && !string.IsNullOrEmpty(entry.ImageFile))
                {
                    int thumbSize = UiTheme.Scale(56, scale);
                    var thumbRect = new Rectangle(contentX, card.Y + (card.Height - thumbSize) / 2, thumbSize, thumbSize);
                    DrawImageThumb(g, entry, thumbRect, scale);
                    contentX = thumbRect.Right + UiTheme.Scale(12, scale);
                }
                else if (entry.Type == "filelist")
                {
                    int boxW = UiTheme.Scale(42, scale);
                    int boxH = UiTheme.Scale(50, scale);
                    var extRect = new Rectangle(contentX, card.Y + (card.Height - boxH) / 2, boxW, boxH);
                    DrawFileBadge(g, entry, extRect, scale);
                    contentX = extRect.Right + UiTheme.Scale(12, scale);
                }

                int rightPad = UiTheme.Scale(10, scale);
                int rightReserve = hovered ? UiTheme.Scale(116, scale) : UiTheme.Scale(64, scale);
                int titleW = Math.Max(40, card.Right - contentX - rightReserve - rightPad);
                int lineH = UiTheme.Scale(17, scale);
                int titleAreaH = lineH * 2;

                int usedLines = DrawTwoLineTitle(g, entry.CleanTitle, new Rectangle(contentX, card.Y + padY, titleW, titleAreaH), lineH);

                if (hovered)
                {
                    DrawHoverButtons(g, entry, card, scale);
                }
                else
                {
                    TextRenderer.DrawText(g, entry.TimeDisplay, _owner._metaFont,
                        new Rectangle(card.Right - rightPad - UiTheme.Scale(68, scale), card.Y + padY,
                            UiTheme.Scale(68, scale), lineH),
                        p.TextMuted, TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
                }

                // Meta subtitle follows the actual title line count cleanly without overlapping badges
                int metaY = card.Y + padY + usedLines * lineH + UiTheme.Scale(usedLines == 1 ? 4 : 2, scale);
                int metaW = Math.Max(40, card.Right - contentX - rightPad);
                TextRenderer.DrawText(g, entry.MetaSubtitle, _owner._metaFont,
                    new Rectangle(contentX, metaY, metaW, UiTheme.Scale(15, scale)),
                    p.TextSecondary, TextFormatFlags.Left | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);

                // Badges row
                int badgeH = UiTheme.Scale(18, scale);
                int badgeY = card.Bottom - padY - badgeH;
                int bx = contentX;
                bx += DrawBadge(g, _owner._badgeFont, entry.TypeDisplay, bx, badgeY, badgeH, p.BadgeBg, p.BadgeText, scale);

                if (entry.IsPinned)
                {
                    bx += UiTheme.Scale(6, scale);
                    bx += DrawBadge(g, _owner._badgeFont, "置顶", bx, badgeY, badgeH, p.PinBg, p.PinText, scale);
                }
                if (entry.Type == "richtext" || entry.Type == "html")
                {
                    bx += UiTheme.Scale(6, scale);
                    DrawBadge(g, _owner._badgeFont, "保留原格式", bx, badgeY, badgeH, p.AccentSoft, p.AccentText, scale);
                }

                if (index < 9)
                {
                    string numText = (index + 1).ToString();
                    int nw = UiTheme.Scale(18, scale);
                    DrawBadge(g, _owner._badgeFont, numText, card.Right - rightPad - nw, badgeY, badgeH,
                        p.BadgeBg, p.TextMuted, scale, nw);
                }
            }

            private void DrawHoverButtons(Graphics g, ClipboardEntry entry, Rectangle card, float scale)
            {
                var p = UiTheme.Current;
                FluentIconKind[] icons = new FluentIconKind[]
                {
                    FluentIconKind.Preview,
                    FluentIconKind.Pin,
                    FluentIconKind.Copy,
                    FluentIconKind.Delete
                };
                Color[] colors = new Color[]
                {
                    p.TextSecondary,
                    entry.IsPinned ? p.PinText : p.TextSecondary,
                    p.Accent,
                    p.Danger
                };

                for (int a = 0; a < 4; a++)
                {
                    Rectangle r = GetActionRect(card, a, scale);
                    bool actHover = (a == _hoveredAction);
                    Color bg = actHover ? p.ControlBg : p.Surface;
                    Color stroke = actHover ? p.Accent : p.Border;

                    using (var path = UiTheme.RoundedRectF(new RectangleF(r.X + 0.5f, r.Y + 0.5f, r.Width - 1f, r.Height - 1f), UiTheme.ScaleF(6, scale)))
                    using (var fill = new SolidBrush(bg))
                    using (var pen = new Pen(stroke))
                    {
                        g.FillPath(fill, path);
                        g.DrawPath(pen, path);
                    }
                    UiTheme.DrawVectorIcon(g, icons[a], r, colors[a], Math.Max(1.3f, 1.4f * scale), a == 1 && entry.IsPinned);
                }
            }

            private void DrawImageThumb(Graphics g, ClipboardEntry entry, Rectangle target, float scale)
            {
                var p = UiTheme.Current;
                Image img = _owner.GetOrRequestThumbnail(entry);
                float rad = UiTheme.ScaleF(8, scale);
                var bounds = new RectangleF(target.X + 0.5f, target.Y + 0.5f, target.Width - 1f, target.Height - 1f);

                using (var path = UiTheme.RoundedRectF(bounds, rad))
                {
                    if (img != null && img.Width > 0 && img.Height > 0)
                    {
                        float ratio = Math.Min((float)(target.Width - 2) / img.Width, (float)(target.Height - 2) / img.Height);
                        int w = Math.Max(1, (int)(img.Width * ratio));
                        int h = Math.Max(1, (int)(img.Height * ratio));
                        var dest = new Rectangle(target.X + (target.Width - w) / 2, target.Y + (target.Height - h) / 2, w, h);

                        GraphicsState st = g.Save();
                        try
                        {
                            g.SetClip(path);
                            using (var bg = new SolidBrush(p.Canvas))
                                g.FillRectangle(bg, target);
                            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                            g.DrawImage(img, dest);
                        }
                        finally
                        {
                            g.Restore(st);
                        }
                    }
                    else
                    {
                        using (var fill = new SolidBrush(p.ControlBg))
                            g.FillPath(fill, path);
                        TextRenderer.DrawText(g, "图", _owner._metaFont, target, p.TextMuted,
                            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
                    }

                    using (var pen = new Pen(p.Border))
                        g.DrawPath(pen, path);
                }
            }

            private void DrawFileBadge(Graphics g, ClipboardEntry entry, Rectangle target, float scale)
            {
                var p = UiTheme.Current;
                float rad = UiTheme.ScaleF(8, scale);
                var bounds = new RectangleF(target.X + 0.5f, target.Y + 0.5f, target.Width - 1f, target.Height - 1f);

                using (var path = UiTheme.RoundedRectF(bounds, rad))
                using (var fill = new SolidBrush(p.ControlBg))
                using (var pen = new Pen(p.Border))
                {
                    g.FillPath(fill, path);
                    g.DrawPath(pen, path);
                }

                string ext = entry.FileExtBadge;
                Color pillColor = GetExtColor(ext, p.Accent);
                int pw = target.Width - UiTheme.Scale(8, scale);
                int ph = UiTheme.Scale(20, scale);
                var pillRect = new RectangleF(target.X + (target.Width - pw) / 2.0f,
                    target.Y + (target.Height - ph) / 2.0f, pw, ph);
                using (var pPath = UiTheme.RoundedRectF(pillRect, UiTheme.ScaleF(4, scale)))
                using (var pBrush = new SolidBrush(pillColor))
                {
                    g.FillPath(pBrush, pPath);
                }

                TextRenderer.DrawText(g, ext, _owner._extFont, Rectangle.Round(pillRect), Color.White,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
            }

            private static Color GetExtColor(string ext, Color fallback)
            {
                if (ext == "MP4" || ext == "MKV" || ext == "MOV" || ext == "AVI")
                    return Color.FromArgb(109, 40, 217);
                if (ext == "PDF")
                    return Color.FromArgb(196, 43, 28);
                if (ext == "ZIP" || ext == "RAR" || ext == "7Z")
                    return Color.FromArgb(180, 83, 9);
                if (ext == "DIR")
                    return Color.FromArgb(13, 148, 136);
                if (ext == "CS" || ext == "PY" || ext == "JS" || ext == "TS" || ext == "JSON")
                    return Color.FromArgb(37, 99, 235);
                if (ext == "EXE" || ext == "MSI")
                    return Color.FromArgb(71, 85, 105);
                return fallback;
            }

            private int DrawTwoLineTitle(Graphics g, string text, Rectangle area, int lineH)
            {
                string safe = text ?? "";
                if (safe.Length == 0) safe = "（空）";

                TextFormatFlags flags = TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding;
                Font font = _owner._cardTitleFont;

                int split1 = FindFitLength(g, safe, font, area.Width, flags);
                string line1 = safe.Substring(0, split1);
                string rest = safe.Substring(split1).TrimStart();

                string line2 = "";
                if (rest.Length > 0)
                {
                    int fullRestW = TextRenderer.MeasureText(g, rest, font, new Size(int.MaxValue, int.MaxValue), flags).Width;
                    if (fullRestW <= area.Width)
                    {
                        line2 = rest;
                    }
                    else
                    {
                        int fit2 = FindFitLength(g, rest, font, area.Width, flags, "…");
                        line2 = rest.Substring(0, fit2) + "…";
                    }
                }

                DrawHighlightedLine(g, line1, new Rectangle(area.X, area.Y, area.Width, lineH), font, flags);
                if (line2.Length > 0)
                {
                    DrawHighlightedLine(g, line2, new Rectangle(area.X, area.Y + lineH, area.Width, lineH), font, flags);
                    return 2;
                }
                return 1;
            }

            private static int FindFitLength(Graphics g, string text, Font font, int maxWidth, TextFormatFlags flags, string suffix = "")
            {
                int totalW = TextRenderer.MeasureText(g, text + suffix, font, new Size(int.MaxValue, int.MaxValue), flags).Width;
                if (totalW <= maxWidth) return text.Length;

                int low = 0;
                int high = text.Length;
                while (low < high)
                {
                    int mid = (low + high + 1) / 2;
                    string cand = text.Substring(0, mid) + suffix;
                    int w = TextRenderer.MeasureText(g, cand, font, new Size(int.MaxValue, int.MaxValue), flags).Width;
                    if (w <= maxWidth) low = mid;
                    else high = mid - 1;
                }
                return Math.Max(1, low);
            }

            private void DrawHighlightedLine(Graphics g, string line, Rectangle rect, Font font, TextFormatFlags flags)
            {
                var p = UiTheme.Current;
                if (string.IsNullOrEmpty(line)) return;
                if (string.IsNullOrEmpty(_query))
                {
                    TextRenderer.DrawText(g, line, font, rect.Location, p.TextPrimary, flags);
                    return;
                }

                int match = line.IndexOf(_query, StringComparison.OrdinalIgnoreCase);
                if (match < 0)
                {
                    TextRenderer.DrawText(g, line, font, rect.Location, p.TextPrimary, flags);
                    return;
                }

                GraphicsState st = g.Save();
                try
                {
                    g.SetClip(rect);
                    int x = rect.X;
                    int pos = 0;
                    while (pos < line.Length)
                    {
                        int hit = line.IndexOf(_query, pos, StringComparison.OrdinalIgnoreCase);
                        if (hit < 0)
                        {
                            string tail = line.Substring(pos);
                            TextRenderer.DrawText(g, tail, font, new Point(x, rect.Y), p.TextPrimary, flags);
                            break;
                        }
                        if (hit > pos)
                        {
                            string pre = line.Substring(pos, hit - pos);
                            TextRenderer.DrawText(g, pre, font, new Point(x, rect.Y), p.TextPrimary, flags);
                            x += TextRenderer.MeasureText(g, pre, font, new Size(int.MaxValue, int.MaxValue), flags).Width;
                        }
                        string hitText = line.Substring(hit, _query.Length);
                        int hw = TextRenderer.MeasureText(g, hitText, font, new Size(int.MaxValue, int.MaxValue), flags).Width;
                        using (var brush = new SolidBrush(p.HighlightBg))
                            g.FillRectangle(brush, x - 1, rect.Y, hw + 2, rect.Height);
                        TextRenderer.DrawText(g, hitText, font, new Point(x, rect.Y), p.HighlightText, flags);
                        x += hw;
                        pos = hit + _query.Length;
                    }
                }
                finally
                {
                    g.Restore(st);
                }
            }

            private static int DrawBadge(Graphics g, Font font, string text, int x, int y, int height,
                Color fill, Color textColor, float scale, int fixedWidth = 0)
            {
                int width = fixedWidth > 0 ? fixedWidth
                    : TextRenderer.MeasureText(g, text, font, new Size(int.MaxValue, int.MaxValue),
                        TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix).Width + UiTheme.Scale(12, scale);
                var rect = new RectangleF(x, y, width, height);
                using (var path = UiTheme.RoundedRectF(rect, UiTheme.ScaleF(5, scale)))
                using (var brush = new SolidBrush(fill))
                {
                    g.FillPath(brush, path);
                }
                TextRenderer.DrawText(g, text, font, Rectangle.Round(rect), textColor,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter
                    | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
                return width;
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing && _cardTip != null)
                {
                    _cardTip.Dispose();
                    _cardTip = null;
                }
                base.Dispose(disposing);
            }
        }
    }
}
