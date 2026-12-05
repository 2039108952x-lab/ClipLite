using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Windows.Forms;

namespace ClipLite
{
    public class SettingsForm : Form, IMessageFilter
    {
        private const int LogicalWidth = 480;
        private const int LogicalHeight = 520;

        private ClipLiteSettings _settings;
        private Action<ClipLiteSettings> _onSave;
        private SafeStorage _storage;
        private int _entryCount;
        private string _originalThemeMode;
        private bool _savedOk;

        private Font _titleFont;
        private Font _sectionFont;
        private Font _bodyFont;
        private Font _metaFont;
        private Font _monoFont;
        private Font _btnFont;

        private Panel _titleBar;
        private Label _lblTitle;
        private FluentIconButton _btnClose;
        private FluentSegmentedControl _tabControl;
        private Panel _contentHost;

        private FluentScrollPanel _tabGeneral;
        private FluentScrollPanel _tabAppearance;
        private FluentScrollPanel _tabPrivacy;

        // Tab 1 controls
        private FluentCard _cardClick;
        private Label _lblClickTitle, _lblClickHint, _lblClickNote;
        private FluentSegmentedControl _segClickBehavior;

        private FluentCard _cardCapture;
        private Label _lblCaptureTitle, _lblShowFileTitle, _lblShowFileSub, _lblAutoStartTitle, _lblAutoStartSub;
        private Panel _divCapture1;
        private FluentSegmentedControl _segCaptureMode;
        private FluentToggleSwitch _swShowFileDetails;
        private FluentToggleSwitch _swAutoStart;

        private FluentCard _cardHotkey;
        private Label _lblHotkeyTitle, _lblHotkeySub;
        private FluentTextBox _hotkeyBox;
        private int _hotkeyModifiers;
        private int _hotkeyKey;
        private bool _hotkeyCapturing;

        // Tab 2 controls
        private FluentCard _cardTheme;
        private Label _lblThemeTitle;
        private ThemeOptionCard _optSystem, _optLight, _optDark;

        private FluentCard _cardToast;
        private Label _lblToastTitle, _lblToastSub, _lblToastPos, _lblToastTestHint;
        private Panel _divToast;
        private FluentToggleSwitch _swCopyToast;
        private FluentSegmentedControl _segToastPosition;
        private FluentButton _btnTestToast;

        private FluentCard _cardWindowSize;
        private Label _lblWindowSizeTitle, _lblWindowSizeStatus, _lblWindowSizeNote;
        private FluentSegmentedControl _segWindowSize;

        // Tab 3 controls
        private FluentCard _cardExcluded;
        private Label _lblExcludedTitle, _lblExcludedSub;
        private FluentTextBox _txtNewApp;
        private FluentButton _btnAddApp;
        private FlowLayoutPanel _chipsPanel;
        private List<string> _excludedApps = new List<string>();

        private FluentCard _cardStorage;
        private Label _lblEncTitle, _lblEncSub;
        private FluentToggleSwitch _swEncryption;
        private Label _lblStorageText, _lblEntryText;
        private ProgressBarPanel _storageBar;
        private Label _lblMaxEntries, _lblMaxSize;
        private FluentTextBox _txtMaxEntries, _txtMaxSizeMb;
        private FluentButton _btnOpenDir, _btnClearAll;

        private Panel _footer;
        private FluentButton _btnCancel, _btnSave;

        private bool _loading;
        private bool _dragging;
        private Point _dragOffset;
        private bool _messageFilterAdded;

        public event Action<string> ToastPositionChanged;
        public event Action<string> ThemePreviewChanged;
        public event Action<string> TestToastRequested;

        public SettingsForm(ClipLiteSettings settings, Action<ClipLiteSettings> onSave,
            SafeStorage storage, int entryCount)
        {
            _settings = settings ?? new ClipLiteSettings();
            _onSave = onSave;
            _storage = storage;
            _entryCount = entryCount;
            _originalThemeMode = ClipLiteSettings.NormalizeThemeMode(_settings.ThemeMode);

            InitializeComponent();
            LoadSettings();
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

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            UiTheme.ApplyWindowFrame(this, 12);
        }

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            if (!_messageFilterAdded)
            {
                Application.AddMessageFilter(this);
                _messageFilterAdded = true;
            }
            Point cursor = Cursor.Position;
            Rectangle area = Screen.FromPoint(cursor).WorkingArea;
            float scale = UiTheme.GetMonitorDpiScale(cursor);
            int targetW = UiTheme.Scale(LogicalWidth, scale);
            int targetH = UiTheme.Scale(LogicalHeight, scale);
            int finalW = Math.Min(targetW, Math.Max(320, area.Width - 36));
            int finalH = Math.Min(targetH, Math.Max(360, area.Height - 36));
            if (this.Width != finalW || this.Height != finalH)
                this.Size = new Size(finalW, finalH);
            this.Location = new Point(
                area.Left + (area.Width - this.Width) / 2,
                area.Top + (area.Height - this.Height) / 2);
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            if (_messageFilterAdded)
            {
                Application.RemoveMessageFilter(this);
                _messageFilterAdded = false;
            }
            base.OnFormClosed(e);
        }

        public bool PreFilterMessage(ref Message m)
        {
            const int WM_MOUSEWHEEL = 0x020A;
            if (m.Msg != WM_MOUSEWHEEL || IsDisposed || !Visible) return false;
            if (Form.ActiveForm != this) return false;

            FluentScrollPanel active = GetActiveScrollPanel();
            if (active == null || !active.NeedsScrollbar) return false;

            Point pt = Cursor.Position;
            if (!active.ClientRectangle.Contains(active.PointToClient(pt))) return false;

            if (active == _tabPrivacy && _chipsPanel != null && _chipsPanel.VerticalScroll.Visible)
            {
                if (_chipsPanel.ClientRectangle.Contains(_chipsPanel.PointToClient(pt)))
                    return false;
            }

            int delta = (short)((m.WParam.ToInt64() >> 16) & 0xFFFF);
            if (delta == 0) return false;

            float scale = UiTheme.GetDpiScale(this);
            int step = (int)Math.Round(-(delta / 120.0) * UiTheme.Scale(48, scale));
            if (step == 0) step = delta > 0 ? -16 : 16;
            active.ScrollBy(step);
            return true;
        }

        private FluentScrollPanel GetActiveScrollPanel()
        {
            if (_tabControl == null) return null;
            if (_tabControl.SelectedIndex == 0) return _tabGeneral;
            if (_tabControl.SelectedIndex == 1) return _tabAppearance;
            if (_tabControl.SelectedIndex == 2) return _tabPrivacy;
            return null;
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            LayoutAll();
            if (IsHandleCreated)
                UiTheme.ApplyWindowFrame(this, 12);
            Invalidate();
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (!_savedOk && ThemePreviewChanged != null)
                ThemePreviewChanged(_originalThemeMode);
            base.OnFormClosing(e);
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == Keys.Escape)
            {
                if (_hotkeyBox != null && _hotkeyBox.InnerTextBox.Focused)
                {
                    UpdateHotkeyText();
                    _tabControl.Focus();
                    return true;
                }
                this.DialogResult = DialogResult.Cancel;
                this.Close();
                return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            using (var pen = new Pen(UiTheme.Current.Border))
                e.Graphics.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
        }

        private void InitializeComponent()
        {
            this.Text = "ClipLite 设置";
            this.FormBorderStyle = FormBorderStyle.None;
            this.StartPosition = FormStartPosition.Manual;
            this.ShowInTaskbar = false;
            this.AutoScaleMode = AutoScaleMode.None;
            this.DoubleBuffered = true;

            _titleFont = UiTheme.CreateFont(10.5F, FontStyle.Bold);
            _sectionFont = UiTheme.CreateFont(9F, FontStyle.Bold);
            _bodyFont = UiTheme.CreateFont(9F, FontStyle.Regular);
            _metaFont = UiTheme.CreateFont(8F, FontStyle.Regular);
            _monoFont = UiTheme.CreateMonoFont(8.5F, FontStyle.Bold);
            _btnFont = UiTheme.CreateFont(8.5F, FontStyle.Regular);

            this.Font = _bodyFont;
            float scale = UiTheme.GetDpiScale(this);
            this.Size = new Size(UiTheme.Scale(LogicalWidth, scale), UiTheme.Scale(LogicalHeight, scale));

            BuildHeader();
            BuildTabs();
            BuildGeneralTab();
            BuildAppearanceTab();
            BuildPrivacyTab();
            BuildFooter();

            LayoutAll();
            ShowTab(0);
        }

        private void BuildHeader()
        {
            _titleBar = new Panel();
            _titleBar.MouseDown += OnTitleMouseDown;
            _titleBar.MouseMove += OnTitleMouseMove;
            _titleBar.MouseUp += delegate { _dragging = false; };
            _titleBar.Paint += delegate(object s, PaintEventArgs e)
            {
                using (var pen = new Pen(UiTheme.Current.BorderSoft))
                    e.Graphics.DrawLine(pen, 0, _titleBar.Height - 1, _titleBar.Width, _titleBar.Height - 1);
            };

            _lblTitle = new Label
            {
                Text = "ClipLite 设置",
                Font = _titleFont,
                AutoSize = true,
                BackColor = Color.Transparent
            };
            _lblTitle.MouseDown += OnTitleMouseDown;
            _lblTitle.MouseMove += OnTitleMouseMove;
            _lblTitle.MouseUp += delegate { _dragging = false; };

            _btnClose = new FluentIconButton { IconKind = FluentIconKind.Close, Radius = 6 };
            _btnClose.Click += delegate
            {
                this.DialogResult = DialogResult.Cancel;
                this.Close();
            };

            _titleBar.Controls.Add(_lblTitle);
            _titleBar.Controls.Add(_btnClose);
            this.Controls.Add(_titleBar);
        }

        private void BuildTabs()
        {
            _tabControl = new FluentSegmentedControl
            {
                Items = new string[] { "常规与行为", "外观与提示", "隐私与存储" },
                Font = _sectionFont,
                Radius = 9
            };
            _tabControl.SelectedIndexChanged += delegate { ShowTab(_tabControl.SelectedIndex); };
            this.Controls.Add(_tabControl);

            _contentHost = new Panel();
            this.Controls.Add(_contentHost);
        }

        private void BuildGeneralTab()
        {
            _tabGeneral = new FluentScrollPanel();
            _contentHost.Controls.Add(_tabGeneral);

            // Card 1: Click Behavior
            _cardClick = new FluentCard { Radius = 10 };
            _lblClickTitle = new Label { Text = "点击条目后的动作", Font = _sectionFont, AutoSize = true };
            _lblClickHint = new Label { Text = "支持 Shift 纯文本粘贴", Font = _metaFont, AutoSize = true };
            _segClickBehavior = new FluentSegmentedControl
            {
                Items = new string[] { "直接粘贴并关闭（推荐）", "仅复制并保持打开" },
                Font = _btnFont,
                Radius = 8
            };
            _lblClickNote = new Label
            {
                Text = "按住 Shift 点击或回车，始终以纯文本格式粘贴到原窗口。",
                Font = _metaFont,
                AutoSize = false
            };
            _cardClick.Controls.Add(_lblClickTitle);
            _cardClick.Controls.Add(_lblClickHint);
            _cardClick.Controls.Add(_segClickBehavior);
            _cardClick.Controls.Add(_lblClickNote);
            _tabGeneral.ContentPanel.Controls.Add(_cardClick);

            // Card 2: Capture & Startup
            _cardCapture = new FluentCard { Radius = 10 };
            _lblCaptureTitle = new Label { Text = "采集模式", Font = _sectionFont, AutoSize = true };
            _segCaptureMode = new FluentSegmentedControl
            {
                Items = new string[] { "全功能模式", "纯文本模式" },
                Font = _metaFont,
                Radius = 7
            };
            _divCapture1 = new Panel();

            _lblShowFileTitle = new Label { Text = "复制文件时显示格式与详情", Font = _bodyFont, AutoSize = true };
            _lblShowFileSub = new Label { Text = "展示扩展名标签、文件大小与目录路径", Font = _metaFont, AutoSize = true };
            _swShowFileDetails = new FluentToggleSwitch();

            _lblAutoStartTitle = new Label { Text = "开机自启动", Font = _bodyFont, AutoSize = true };
            _lblAutoStartSub = new Label { Text = "自动清理任务管理器 StartupApproved 禁用标记", Font = _metaFont, AutoSize = true };
            _swAutoStart = new FluentToggleSwitch();

            _cardCapture.Controls.Add(_lblCaptureTitle);
            _cardCapture.Controls.Add(_segCaptureMode);
            _cardCapture.Controls.Add(_divCapture1);
            _cardCapture.Controls.Add(_lblShowFileTitle);
            _cardCapture.Controls.Add(_lblShowFileSub);
            _cardCapture.Controls.Add(_swShowFileDetails);
            _cardCapture.Controls.Add(_lblAutoStartTitle);
            _cardCapture.Controls.Add(_lblAutoStartSub);
            _cardCapture.Controls.Add(_swAutoStart);
            _tabGeneral.ContentPanel.Controls.Add(_cardCapture);

            // Card 3: Global Hotkey
            _cardHotkey = new FluentCard { Radius = 10 };
            _lblHotkeyTitle = new Label { Text = "全局快捷键", Font = _sectionFont, AutoSize = true };
            _lblHotkeySub = new Label { Text = "点击右侧框按下组合键 · Backspace 禁用", Font = _metaFont, AutoSize = true };
            _hotkeyBox = new FluentTextBox { Radius = 7, Font = _monoFont };
            _hotkeyBox.InnerTextBox.ReadOnly = true;
            _hotkeyBox.InnerTextBox.ShortcutsEnabled = false;
            _hotkeyBox.InnerTextBox.TextAlign = HorizontalAlignment.Center;
            _hotkeyBox.InnerTextBox.Enter += OnHotkeyEnter;
            _hotkeyBox.InnerTextBox.Leave += OnHotkeyLeave;
            _hotkeyBox.InnerTextBox.KeyDown += OnHotkeyKeyDown;

            _cardHotkey.Controls.Add(_lblHotkeyTitle);
            _cardHotkey.Controls.Add(_lblHotkeySub);
            _cardHotkey.Controls.Add(_hotkeyBox);
            _tabGeneral.ContentPanel.Controls.Add(_cardHotkey);
        }

        private void BuildAppearanceTab()
        {
            _tabAppearance = new FluentScrollPanel();
            _contentHost.Controls.Add(_tabAppearance);

            // Card 1: Theme
            _cardTheme = new FluentCard { Radius = 10 };
            _lblThemeTitle = new Label { Text = "主题外观", Font = _sectionFont, AutoSize = true };
            _optSystem = new ThemeOptionCard("system", "跟随系统", "自动适配 Win11", _sectionFont, _metaFont);
            _optLight = new ThemeOptionCard("light", "浅色", "清爽高亮卡片", _sectionFont, _metaFont);
            _optDark = new ThemeOptionCard("dark", "深色", "护眼沉稳炭灰", _sectionFont, _metaFont);

            _optSystem.Click += delegate { SelectThemeOption("system"); };
            _optLight.Click += delegate { SelectThemeOption("light"); };
            _optDark.Click += delegate { SelectThemeOption("dark"); };

            _cardTheme.Controls.Add(_lblThemeTitle);
            _cardTheme.Controls.Add(_optSystem);
            _cardTheme.Controls.Add(_optLight);
            _cardTheme.Controls.Add(_optDark);
            _tabAppearance.ContentPanel.Controls.Add(_cardTheme);

            // Card 2: Toast
            _cardToast = new FluentCard { Radius = 10 };
            _lblToastTitle = new Label { Text = "复制 / 粘贴成功时显示轻量浮层", Font = _sectionFont, AutoSize = true };
            _lblToastSub = new Label { Text = "应用内自绘 Toast，不被系统勿扰模式拦截", Font = _metaFont, AutoSize = true };
            _swCopyToast = new FluentToggleSwitch();
            _swCopyToast.CheckedChanged += delegate
            {
                _segToastPosition.Enabled = _swCopyToast.Checked;
                _btnTestToast.Enabled = _swCopyToast.Checked;
            };

            _divToast = new Panel();
            _lblToastPos = new Label { Text = "提示位置", Font = _bodyFont, AutoSize = true };
            _segToastPosition = new FluentSegmentedControl
            {
                Items = new string[] { "跟随光标", "屏幕底部居中" },
                Font = _metaFont,
                Radius = 7
            };
            _segToastPosition.SelectedIndexChanged += OnToastPositionChanged;

            _lblToastTestHint = new Label { Text = "支持即时预览当前位置与主题效果", Font = _metaFont, AutoSize = true };
            _btnTestToast = new FluentButton
            {
                Text = "试看提示",
                Variant = FluentButtonVariant.Secondary,
                Font = _btnFont,
                Radius = 7
            };
            _btnTestToast.Click += delegate
            {
                string pos = _segToastPosition.SelectedIndex == 1 ? "bottom" : "cursor";
                if (TestToastRequested != null) TestToastRequested(pos);
            };

            _cardToast.Controls.Add(_lblToastTitle);
            _cardToast.Controls.Add(_lblToastSub);
            _cardToast.Controls.Add(_swCopyToast);
            _cardToast.Controls.Add(_divToast);
            _cardToast.Controls.Add(_lblToastPos);
            _cardToast.Controls.Add(_segToastPosition);
            _cardToast.Controls.Add(_lblToastTestHint);
            _cardToast.Controls.Add(_btnTestToast);
            _tabAppearance.ContentPanel.Controls.Add(_cardToast);

            // Card 3: History window size
            _cardWindowSize = new FluentCard { Radius = 10 };
            _lblWindowSizeTitle = new Label { Text = "历史面板尺寸", Font = _sectionFont, AutoSize = true };
            _lblWindowSizeStatus = new Label { Text = "支持拖拽边框自由缩放", Font = _metaFont, AutoSize = true };
            _segWindowSize = new FluentSegmentedControl
            {
                Items = new string[] { "自适应（推荐）", "紧凑", "标准", "宽大" },
                Font = _metaFont,
                Radius = 8
            };
            _segWindowSize.SelectedIndexChanged += delegate
            {
                if (!_loading && _segWindowSize.SelectedIndex >= 0)
                {
                    _lblWindowSizeStatus.Text = "支持拖拽边框自由缩放";
                    LayoutWindowSizeStatus();
                }
            };
            _lblWindowSizeNote = new Label
            {
                Text = "自适应模式按当前屏幕分辨率与缩放比动态计算（1K / 4K 多屏自动适配）。",
                Font = _metaFont,
                AutoSize = false
            };

            _cardWindowSize.Controls.Add(_lblWindowSizeTitle);
            _cardWindowSize.Controls.Add(_lblWindowSizeStatus);
            _cardWindowSize.Controls.Add(_segWindowSize);
            _cardWindowSize.Controls.Add(_lblWindowSizeNote);
            _tabAppearance.ContentPanel.Controls.Add(_cardWindowSize);
        }

        private void BuildPrivacyTab()
        {
            _tabPrivacy = new FluentScrollPanel();
            _contentHost.Controls.Add(_tabPrivacy);

            // Card 1: Excluded Apps
            _cardExcluded = new FluentCard { Radius = 10 };
            _lblExcludedTitle = new Label { Text = "排除程序", Font = _sectionFont, AutoSize = true };
            _lblExcludedSub = new Label { Text = "前台为以下进程时不抓取", Font = _metaFont, AutoSize = true };

            _txtNewApp = new FluentTextBox
            {
                Radius = 7,
                Font = _bodyFont,
                CueText = "输入进程名，如 KeePassXC.exe"
            };
            _txtNewApp.InnerTextBox.KeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Enter)
                {
                    AddExcludedApp();
                    e.SuppressKeyPress = true;
                }
            };

            _btnAddApp = new FluentButton
            {
                Text = "添加",
                Variant = FluentButtonVariant.Secondary,
                Font = _btnFont,
                Radius = 7
            };
            _btnAddApp.Click += delegate { AddExcludedApp(); };

            _chipsPanel = new FlowLayoutPanel
            {
                AutoScroll = true,
                WrapContents = true,
                FlowDirection = FlowDirection.LeftToRight
            };

            _cardExcluded.Controls.Add(_lblExcludedTitle);
            _cardExcluded.Controls.Add(_lblExcludedSub);
            _cardExcluded.Controls.Add(_txtNewApp);
            _cardExcluded.Controls.Add(_btnAddApp);
            _cardExcluded.Controls.Add(_chipsPanel);
            _tabPrivacy.ContentPanel.Controls.Add(_cardExcluded);

            // Card 2: Security & Capacity
            _cardStorage = new FluentCard { Radius = 10 };
            _lblEncTitle = new Label { Text = "AES-256 加密历史索引", Font = _sectionFont, AutoSize = true };
            _lblEncSub = new Label { Text = "自动生成密钥，索引文件采用 ENCR 头加密", Font = _metaFont, AutoSize = true };
            _swEncryption = new FluentToggleSwitch();

            _lblStorageText = new Label { Font = _metaFont, AutoSize = false, TextAlign = ContentAlignment.MiddleLeft };
            _lblEntryText = new Label { Font = _metaFont, AutoSize = false, TextAlign = ContentAlignment.MiddleRight };
            _storageBar = new ProgressBarPanel();

            _lblMaxEntries = new Label { Text = "最大历史条数 (50~5000)", Font = _metaFont, AutoSize = true };
            _lblMaxSize = new Label { Text = "最大容量上限 (MB, 10~500)", Font = _metaFont, AutoSize = true };
            _txtMaxEntries = new FluentTextBox { Radius = 7, Font = _monoFont };
            _txtMaxSizeMb = new FluentTextBox { Radius = 7, Font = _monoFont };

            _btnOpenDir = new FluentButton
            {
                Text = "打开数据目录",
                Variant = FluentButtonVariant.Secondary,
                Font = _btnFont,
                Radius = 7
            };
            _btnOpenDir.Click += delegate { OpenDataDir(); };

            _btnClearAll = new FluentButton
            {
                Text = "清空全部历史",
                Variant = FluentButtonVariant.Danger,
                Font = _btnFont,
                Radius = 7
            };
            _btnClearAll.Click += delegate { OnClearHistory(); };

            _cardStorage.Controls.Add(_lblEncTitle);
            _cardStorage.Controls.Add(_lblEncSub);
            _cardStorage.Controls.Add(_swEncryption);
            _cardStorage.Controls.Add(_lblStorageText);
            _cardStorage.Controls.Add(_lblEntryText);
            _cardStorage.Controls.Add(_storageBar);
            _cardStorage.Controls.Add(_lblMaxEntries);
            _cardStorage.Controls.Add(_lblMaxSize);
            _cardStorage.Controls.Add(_txtMaxEntries);
            _cardStorage.Controls.Add(_txtMaxSizeMb);
            _cardStorage.Controls.Add(_btnOpenDir);
            _cardStorage.Controls.Add(_btnClearAll);
            _tabPrivacy.ContentPanel.Controls.Add(_cardStorage);
        }

        private void BuildFooter()
        {
            _footer = new Panel();
            _footer.Paint += delegate(object s, PaintEventArgs e)
            {
                using (var pen = new Pen(UiTheme.Current.BorderSoft))
                    e.Graphics.DrawLine(pen, 0, 0, _footer.Width, 0);
            };

            _btnCancel = new FluentButton
            {
                Text = "取消",
                Variant = FluentButtonVariant.Secondary,
                Font = _btnFont,
                Radius = 7
            };
            _btnCancel.Click += delegate
            {
                this.DialogResult = DialogResult.Cancel;
                this.Close();
            };

            _btnSave = new FluentButton
            {
                Text = "保存",
                Variant = FluentButtonVariant.Primary,
                Font = _btnFont,
                Radius = 7
            };
            _btnSave.Click += delegate { SaveAndClose(); };

            _footer.Controls.Add(_btnCancel);
            _footer.Controls.Add(_btnSave);
            this.Controls.Add(_footer);
        }

        private void ShowTab(int index)
        {
            if (_tabGeneral == null) return;
            _tabGeneral.Visible = (index == 0);
            _tabAppearance.Visible = (index == 1);
            _tabPrivacy.Visible = (index == 2);
            if (index == 0) _tabGeneral.ResetScroll();
            else if (index == 1) _tabAppearance.ResetScroll();
            else if (index == 2) _tabPrivacy.ResetScroll();
        }

        private void LayoutAll()
        {
            if (_titleBar == null) return;
            float scale = UiTheme.GetDpiScale(this);
            int w = ClientSize.Width;
            int h = ClientSize.Height;
            int padX = UiTheme.Scale(16, scale);

            int headerH = UiTheme.Scale(44, scale);
            _titleBar.SetBounds(0, 0, w, headerH);
            _lblTitle.Location = new Point(padX, (headerH - _lblTitle.Height) / 2);
            int closeSize = UiTheme.Scale(28, scale);
            _btnClose.SetBounds(w - padX - closeSize, (headerH - closeSize) / 2, closeSize, closeSize);

            int tabTop = headerH + UiTheme.Scale(10, scale);
            int tabH = UiTheme.Scale(34, scale);
            _tabControl.SetBounds(padX, tabTop, w - padX * 2, tabH);

            int footerH = UiTheme.Scale(54, scale);
            _footer.SetBounds(0, h - footerH, w, footerH);
            int btnH = UiTheme.Scale(32, scale);
            int btnY = (footerH - btnH) / 2;
            int saveW = UiTheme.Scale(78, scale);
            int cancelW = UiTheme.Scale(68, scale);
            _btnSave.SetBounds(w - padX - saveW, btnY, saveW, btnH);
            _btnCancel.SetBounds(_btnSave.Left - UiTheme.Scale(8, scale) - cancelW, btnY, cancelW, btnH);

            int hostTop = _tabControl.Bottom + UiTheme.Scale(10, scale);
            int hostH = Math.Max(80, _footer.Top - hostTop - UiTheme.Scale(8, scale));
            _contentHost.SetBounds(padX, hostTop, w - padX * 2, hostH);

            _tabGeneral.Bounds = new Rectangle(0, 0, _contentHost.Width, _contentHost.Height);
            _tabAppearance.Bounds = _tabGeneral.Bounds;
            _tabPrivacy.Bounds = _tabGeneral.Bounds;

            LayoutGeneralTab(scale);
            LayoutAppearanceTab(scale);
            LayoutPrivacyTab(scale);
        }

        private void LayoutGeneralTab(float scale)
        {
            int cardPad = UiTheme.Scale(14, scale);
            int gap = UiTheme.Scale(10, scale);
            int c1H = UiTheme.Scale(116, scale);
            int c2H = UiTheme.Scale(164, scale);
            int c3H = UiTheme.Scale(66, scale);
            int totalH = c1H + gap + c2H + gap + c3H + UiTheme.Scale(14, scale);

            _tabGeneral.PrepareContentHeight(totalH);
            int cw = _tabGeneral.ContentWidth;

            // Card 1: Click Behavior
            _cardClick.SetBounds(0, 0, cw, c1H);
            _lblClickTitle.Location = new Point(cardPad, UiTheme.Scale(12, scale));
            _lblClickHint.Location = new Point(cw - cardPad - _lblClickHint.Width, UiTheme.Scale(14, scale));
            _segClickBehavior.SetBounds(cardPad, UiTheme.Scale(42, scale), cw - cardPad * 2, UiTheme.Scale(34, scale));
            _lblClickNote.SetBounds(cardPad, UiTheme.Scale(84, scale), cw - cardPad * 2, UiTheme.Scale(20, scale));

            // Card 2: Capture & Startup
            _cardCapture.SetBounds(0, _cardClick.Bottom + gap, cw, c2H);
            _lblCaptureTitle.Location = new Point(cardPad, UiTheme.Scale(16, scale));
            int capW = UiTheme.Scale(184, scale);
            int capH = UiTheme.Scale(28, scale);
            _segCaptureMode.SetBounds(cw - cardPad - capW, UiTheme.Scale(11, scale), capW, capH);
            _divCapture1.SetBounds(cardPad, UiTheme.Scale(48, scale), cw - cardPad * 2, 1);

            int swW = UiTheme.Scale(40, scale);
            int swH = UiTheme.Scale(22, scale);
            _lblShowFileTitle.Location = new Point(cardPad, UiTheme.Scale(58, scale));
            _lblShowFileSub.Location = new Point(cardPad, UiTheme.Scale(78, scale));
            _swShowFileDetails.SetBounds(cw - cardPad - swW, UiTheme.Scale(66, scale), swW, swH);

            _lblAutoStartTitle.Location = new Point(cardPad, UiTheme.Scale(110, scale));
            _lblAutoStartSub.Location = new Point(cardPad, UiTheme.Scale(130, scale));
            _swAutoStart.SetBounds(cw - cardPad - swW, UiTheme.Scale(118, scale), swW, swH);

            // Card 3: Hotkey
            _cardHotkey.SetBounds(0, _cardCapture.Bottom + gap, cw, c3H);
            _lblHotkeyTitle.Location = new Point(cardPad, UiTheme.Scale(12, scale));
            _lblHotkeySub.Location = new Point(cardPad, UiTheme.Scale(34, scale));
            int hkW = UiTheme.Scale(146, scale);
            int hkH = UiTheme.Scale(32, scale);
            _hotkeyBox.SetBounds(cw - cardPad - hkW, (c3H - hkH) / 2, hkW, hkH);

            _tabGeneral.SetContentHeight(_cardHotkey.Bottom + UiTheme.Scale(14, scale));
        }

        private void LayoutAppearanceTab(float scale)
        {
            int cardPad = UiTheme.Scale(14, scale);
            int gap = UiTheme.Scale(10, scale);
            int c1H = UiTheme.Scale(148, scale);
            int c2H = UiTheme.Scale(164, scale);
            int c3H = UiTheme.Scale(118, scale);
            int totalH = c1H + gap + c2H + gap + c3H + UiTheme.Scale(14, scale);

            _tabAppearance.PrepareContentHeight(totalH);
            int cw = _tabAppearance.ContentWidth;

            // Card 1: Theme
            _cardTheme.SetBounds(0, 0, cw, c1H);
            _lblThemeTitle.Location = new Point(cardPad, UiTheme.Scale(12, scale));

            int optGap = UiTheme.Scale(10, scale);
            int optW = (cw - cardPad * 2 - optGap * 2) / 3;
            int optH = UiTheme.Scale(92, scale);
            int optY = UiTheme.Scale(40, scale);
            _optSystem.SetBounds(cardPad, optY, optW, optH);
            _optLight.SetBounds(cardPad + optW + optGap, optY, optW, optH);
            _optDark.SetBounds(cardPad + (optW + optGap) * 2, optY, optW, optH);

            // Card 2: Toast
            _cardToast.SetBounds(0, _cardTheme.Bottom + gap, cw, c2H);
            int swW = UiTheme.Scale(40, scale);
            int swH = UiTheme.Scale(22, scale);
            _lblToastTitle.Location = new Point(cardPad, UiTheme.Scale(14, scale));
            _lblToastSub.Location = new Point(cardPad, UiTheme.Scale(35, scale));
            _swCopyToast.SetBounds(cw - cardPad - swW, UiTheme.Scale(22, scale), swW, swH);

            _divToast.SetBounds(cardPad, UiTheme.Scale(64, scale), cw - cardPad * 2, 1);
            _lblToastPos.Location = new Point(cardPad, UiTheme.Scale(80, scale));
            int posW = UiTheme.Scale(198, scale);
            int posH = UiTheme.Scale(28, scale);
            _segToastPosition.SetBounds(cw - cardPad - posW, UiTheme.Scale(74, scale), posW, posH);

            _lblToastTestHint.Location = new Point(cardPad, UiTheme.Scale(122, scale));
            int testW = UiTheme.Scale(86, scale);
            int testH = UiTheme.Scale(28, scale);
            _btnTestToast.SetBounds(cw - cardPad - testW, UiTheme.Scale(116, scale), testW, testH);

            // Card 3: History window size
            _cardWindowSize.SetBounds(0, _cardToast.Bottom + gap, cw, c3H);
            _lblWindowSizeTitle.Location = new Point(cardPad, UiTheme.Scale(12, scale));
            LayoutWindowSizeStatus();
            _segWindowSize.SetBounds(cardPad, UiTheme.Scale(40, scale), cw - cardPad * 2, UiTheme.Scale(32, scale));
            _lblWindowSizeNote.SetBounds(cardPad, UiTheme.Scale(80, scale), cw - cardPad * 2, UiTheme.Scale(30, scale));

            _tabAppearance.SetContentHeight(_cardWindowSize.Bottom + UiTheme.Scale(14, scale));
        }

        private void LayoutWindowSizeStatus()
        {
            if (_cardWindowSize == null || _lblWindowSizeStatus == null) return;
            float scale = UiTheme.GetDpiScale(this);
            int cardPad = UiTheme.Scale(14, scale);
            _lblWindowSizeStatus.Location = new Point(
                Math.Max(cardPad, _cardWindowSize.Width - cardPad - _lblWindowSizeStatus.Width),
                UiTheme.Scale(14, scale));
        }

        private void LayoutPrivacyTab(float scale)
        {
            int cardPad = UiTheme.Scale(14, scale);
            int gap = UiTheme.Scale(10, scale);
            int c1H = UiTheme.Scale(136, scale);
            int c2H = UiTheme.Scale(210, scale);
            int totalH = c1H + gap + c2H + UiTheme.Scale(14, scale);

            _tabPrivacy.PrepareContentHeight(totalH);
            int cw = _tabPrivacy.ContentWidth;

            // Card 1: Excluded Apps
            _cardExcluded.SetBounds(0, 0, cw, c1H);
            _lblExcludedTitle.Location = new Point(cardPad, UiTheme.Scale(12, scale));
            _lblExcludedSub.Location = new Point(cw - cardPad - _lblExcludedSub.Width, UiTheme.Scale(14, scale));

            int addW = UiTheme.Scale(62, scale);
            int inputH = UiTheme.Scale(30, scale);
            int inputY = UiTheme.Scale(38, scale);
            _txtNewApp.SetBounds(cardPad, inputY, cw - cardPad * 2 - addW - UiTheme.Scale(8, scale), inputH);
            _btnAddApp.SetBounds(_txtNewApp.Right + UiTheme.Scale(8, scale), inputY, addW, inputH);

            int chipsTop = _txtNewApp.Bottom + UiTheme.Scale(8, scale);
            _chipsPanel.SetBounds(cardPad, chipsTop, cw - cardPad * 2, Math.Max(26, c1H - chipsTop - UiTheme.Scale(8, scale)));

            // Card 2: Security & Storage
            _cardStorage.SetBounds(0, _cardExcluded.Bottom + gap, cw, c2H);
            int swW = UiTheme.Scale(40, scale);
            int swH = UiTheme.Scale(22, scale);
            _lblEncTitle.Location = new Point(cardPad, UiTheme.Scale(12, scale));
            _lblEncSub.Location = new Point(cardPad, UiTheme.Scale(32, scale));
            _swEncryption.SetBounds(cw - cardPad - swW, UiTheme.Scale(18, scale), swW, swH);

            int barLabelY = UiTheme.Scale(58, scale);
            int halfW = (cw - cardPad * 2) / 2;
            _lblStorageText.SetBounds(cardPad, barLabelY, halfW + UiTheme.Scale(20, scale), UiTheme.Scale(18, scale));
            _lblEntryText.SetBounds(cardPad + halfW, barLabelY, halfW, UiTheme.Scale(18, scale));
            _storageBar.SetBounds(cardPad, barLabelY + UiTheme.Scale(20, scale), cw - cardPad * 2, UiTheme.Scale(8, scale));

            int numLabelY = _storageBar.Bottom + UiTheme.Scale(10, scale);
            int colGap = UiTheme.Scale(12, scale);
            int colW = (cw - cardPad * 2 - colGap) / 2;
            _lblMaxEntries.Location = new Point(cardPad, numLabelY);
            _lblMaxSize.Location = new Point(cardPad + colW + colGap, numLabelY);

            int numBoxY = numLabelY + UiTheme.Scale(18, scale);
            int numBoxH = UiTheme.Scale(28, scale);
            _txtMaxEntries.SetBounds(cardPad, numBoxY, colW, numBoxH);
            _txtMaxSizeMb.SetBounds(cardPad + colW + colGap, numBoxY, colW, numBoxH);

            int btnY = c2H - UiTheme.Scale(38, scale);
            int btnH = UiTheme.Scale(28, scale);
            _btnOpenDir.SetBounds(cardPad, btnY, UiTheme.Scale(106, scale), btnH);
            _btnClearAll.SetBounds(cw - cardPad - UiTheme.Scale(106, scale), btnY, UiTheme.Scale(106, scale), btnH);

            _tabPrivacy.SetContentHeight(_cardStorage.Bottom + UiTheme.Scale(14, scale));
        }

        public void ApplyTheme()
        {
            var p = UiTheme.Current;
            this.BackColor = p.Surface;
            _titleBar.BackColor = p.Surface;
            _lblTitle.ForeColor = p.TextPrimary;
            _contentHost.BackColor = p.Surface;
            _tabGeneral.ApplyTheme(p.Surface);
            _tabAppearance.ApplyTheme(p.Surface);
            _tabPrivacy.ApplyTheme(p.Surface);
            _footer.BackColor = p.FooterBg;

            _lblClickTitle.ForeColor = p.TextPrimary;
            _lblClickHint.ForeColor = p.AccentText;
            _lblClickNote.ForeColor = p.TextMuted;

            _lblCaptureTitle.ForeColor = p.TextPrimary;
            _divCapture1.BackColor = p.BorderSoft;
            _lblShowFileTitle.ForeColor = p.TextPrimary;
            _lblShowFileSub.ForeColor = p.TextMuted;
            _lblAutoStartTitle.ForeColor = p.TextPrimary;
            _lblAutoStartSub.ForeColor = p.TextMuted;

            _lblHotkeyTitle.ForeColor = p.TextPrimary;
            _lblHotkeySub.ForeColor = p.TextMuted;
            _hotkeyBox.ApplyTheme();

            _lblThemeTitle.ForeColor = p.TextPrimary;
            _lblToastTitle.ForeColor = p.TextPrimary;
            _lblToastSub.ForeColor = p.TextMuted;
            _divToast.BackColor = p.BorderSoft;
            _lblToastPos.ForeColor = p.TextSecondary;
            _lblToastTestHint.ForeColor = p.TextMuted;

            _lblWindowSizeTitle.ForeColor = p.TextPrimary;
            _lblWindowSizeStatus.ForeColor = p.AccentText;
            _lblWindowSizeNote.ForeColor = p.TextMuted;

            _lblExcludedTitle.ForeColor = p.TextPrimary;
            _lblExcludedSub.ForeColor = p.TextMuted;
            _txtNewApp.ApplyTheme();
            _chipsPanel.BackColor = p.Card;

            _lblEncTitle.ForeColor = p.TextPrimary;
            _lblEncSub.ForeColor = p.TextMuted;
            _lblStorageText.ForeColor = p.TextSecondary;
            _lblEntryText.ForeColor = p.TextMuted;
            _lblMaxEntries.ForeColor = p.TextSecondary;
            _lblMaxSize.ForeColor = p.TextSecondary;
            _txtMaxEntries.ApplyTheme();
            _txtMaxSizeMb.ApplyTheme();

            if (IsHandleCreated)
                UiTheme.ApplyWindowFrame(this, 12);

            Invalidate(true);
        }

        private void LoadSettings()
        {
            _loading = true;
            try
            {
                _segClickBehavior.SelectedIndex = ClipLiteSettings.NormalizeClickBehavior(_settings.ClickBehavior) == "copy" ? 1 : 0;
                _segCaptureMode.SelectedIndex = _settings.CaptureMode == "text_only" ? 1 : 0;
                _swShowFileDetails.Checked = _settings.ShowFileDetails;
                _swAutoStart.Checked = _settings.AutoStart;

                _hotkeyModifiers = _settings.HotkeyModifiers;
                _hotkeyKey = _settings.HotkeyKey;
                UpdateHotkeyText();

                SelectThemeOption(_settings.ThemeMode, false);

                _swCopyToast.Checked = _settings.ShowCopyToast;
                _segToastPosition.SelectedIndex = _settings.ToastPosition == "bottom" ? 1 : 0;
                _segToastPosition.Enabled = _swCopyToast.Checked;
                _btnTestToast.Enabled = _swCopyToast.Checked;

                string sizeMode = ClipLiteSettings.NormalizeWindowSizeMode(_settings.WindowSizeMode);
                if (sizeMode == "compact") _segWindowSize.SelectedIndex = 1;
                else if (sizeMode == "normal") _segWindowSize.SelectedIndex = 2;
                else if (sizeMode == "large") _segWindowSize.SelectedIndex = 3;
                else if (sizeMode == "custom") _segWindowSize.SelectedIndex = -1;
                else _segWindowSize.SelectedIndex = 0;

                if (sizeMode == "custom" && _settings.CustomWidth > 0 && _settings.CustomHeight > 0)
                    _lblWindowSizeStatus.Text = "自定义：" + _settings.CustomWidth + " × " + _settings.CustomHeight;
                else
                    _lblWindowSizeStatus.Text = "支持拖拽边框自由缩放";
                LayoutWindowSizeStatus();

                _excludedApps = new List<string>(_settings.ExcludedApps ?? new List<string>());
                RebuildChips();

                _swEncryption.Checked = _settings.EnableEncryption;
                int clampedEntries = ClipLiteSettings.ClampMaxEntries(_settings.MaxEntries);
                long clampedSize = ClipLiteSettings.ClampMaxTotalSize(_settings.MaxTotalSize);
                _txtMaxEntries.Text = clampedEntries.ToString();
                _txtMaxSizeMb.Text = Math.Max(10, clampedSize / (1024L * 1024L)).ToString();

                long totalSize = (_storage != null) ? _storage.GetTotalSize() : 0;
                _lblStorageText.Text = "存储占用：" + ClipboardEntry.FormatBytes(totalSize) + " / " + ClipboardEntry.FormatBytes(clampedSize);
                _lblEntryText.Text = _entryCount + " / " + clampedEntries + " 条";
                _storageBar.Ratio = clampedSize > 0 ? Math.Min(1.0f, (float)totalSize / clampedSize) : 0f;
            }
            finally
            {
                _loading = false;
            }
        }

        private void SelectThemeOption(string mode)
        {
            SelectThemeOption(mode, true);
        }

        private void SelectThemeOption(string mode, bool notifyPreview)
        {
            string norm = ClipLiteSettings.NormalizeThemeMode(mode);
            _settings.ThemeMode = norm;
            _optSystem.Selected = (norm == "system");
            _optLight.Selected = (norm == "light");
            _optDark.Selected = (norm == "dark");

            if (notifyPreview && ThemePreviewChanged != null)
            {
                ThemePreviewChanged(norm);
                ApplyTheme();
            }
        }

        private void OnToastPositionChanged(object sender, EventArgs e)
        {
            if (_loading || _segToastPosition.SelectedIndex < 0) return;
            string pos = _segToastPosition.SelectedIndex == 1 ? "bottom" : "cursor";
            _settings.ToastPosition = pos;
            _settings.Save();
            if (ToastPositionChanged != null)
                ToastPositionChanged(pos);
        }

        private void UpdateHotkeyText()
        {
            _hotkeyBox.Text = HotkeyManager.FormatHotkey(_hotkeyModifiers, _hotkeyKey);
            _hotkeyBox.InnerTextBox.ForeColor = UiTheme.Current.TextPrimary;
        }

        private void OnHotkeyEnter(object sender, EventArgs e)
        {
            _hotkeyCapturing = true;
            _hotkeyBox.Text = "按下快捷键…";
            _hotkeyBox.InnerTextBox.ForeColor = UiTheme.Current.TextMuted;
        }

        private void OnHotkeyLeave(object sender, EventArgs e)
        {
            _hotkeyCapturing = false;
            UpdateHotkeyText();
        }

        private void OnHotkeyKeyDown(object sender, KeyEventArgs e)
        {
            if (!_hotkeyCapturing) return;
            e.SuppressKeyPress = true;
            e.Handled = true;

            if (e.KeyCode == Keys.Back || e.KeyCode == Keys.Delete)
            {
                _hotkeyModifiers = 0;
                _hotkeyKey = 0;
                UpdateHotkeyText();
                return;
            }

            int modifiers;
            int key;
            if (HotkeyManager.TryCapture(e.KeyData, out modifiers, out key))
            {
                _hotkeyModifiers = modifiers;
                _hotkeyKey = key;
                UpdateHotkeyText();
            }
            else if (e.KeyCode == Keys.ControlKey || e.KeyCode == Keys.ShiftKey || e.KeyCode == Keys.Menu)
            {
                _hotkeyBox.Text = "继续按下主键…";
            }
            else
            {
                _hotkeyBox.Text = "需要 Ctrl / Alt + 主键";
            }
        }

        private void RebuildChips()
        {
            _chipsPanel.SuspendLayout();
            try
            {
                while (_chipsPanel.Controls.Count > 0)
                {
                    var c = _chipsPanel.Controls[0];
                    _chipsPanel.Controls.RemoveAt(0);
                    c.Dispose();
                }

                for (int i = 0; i < _excludedApps.Count; i++)
                {
                    string appName = _excludedApps[i];
                    var chip = new AppChipControl(appName, _metaFont);
                    chip.RemoveClicked += delegate(string target)
                    {
                        _excludedApps.Remove(target);
                        RebuildChips();
                    };
                    _chipsPanel.Controls.Add(chip);
                }
            }
            finally
            {
                _chipsPanel.ResumeLayout();
            }
        }

        private void AddExcludedApp()
        {
            string name = (_txtNewApp.Text ?? "").Trim().Trim('"');
            if (name.Length == 0) return;

            try { name = Path.GetFileName(name).Trim(); }
            catch { return; }
            if (name.Length == 0) return;

            char[] invalid = Path.GetInvalidFileNameChars();
            for (int i = 0; i < invalid.Length; i++)
            {
                if (name.IndexOf(invalid[i]) >= 0) return;
            }

            if (!name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                name += ".exe";
            name = name.ToLowerInvariant();

            for (int i = 0; i < _excludedApps.Count; i++)
            {
                if (string.Equals(_excludedApps[i], name, StringComparison.OrdinalIgnoreCase))
                    return;
            }

            _excludedApps.Add(name);
            _txtNewApp.Text = "";
            RebuildChips();
        }

        private void OpenDataDir()
        {
            if (_storage == null || string.IsNullOrEmpty(_storage.DataDir)) return;
            try
            {
                if (Directory.Exists(_storage.DataDir))
                    Process.Start("explorer.exe", "\"" + _storage.DataDir + "\"");
            }
            catch { }
        }

        private void OnClearHistory()
        {
            if (MessageBox.Show("确定清空全部剪贴板历史？此操作不可撤销。",
                "ClipLite", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) == DialogResult.Yes)
            {
                this.Tag = "clear";
                _savedOk = true;
                this.DialogResult = DialogResult.Abort;
                this.Close();
            }
        }

        private void SaveAndClose()
        {
            _settings.ClickBehavior = _segClickBehavior.SelectedIndex == 1 ? "copy" : "paste";
            _settings.CaptureMode = _segCaptureMode.SelectedIndex == 1 ? "text_only" : "full";
            _settings.ShowFileDetails = _swShowFileDetails.Checked;
            _settings.AutoStart = _swAutoStart.Checked;
            _settings.HotkeyModifiers = _hotkeyModifiers;
            _settings.HotkeyKey = _hotkeyKey;
            _settings.ShowCopyToast = _swCopyToast.Checked;
            _settings.ToastPosition = _segToastPosition.SelectedIndex == 1 ? "bottom" : "cursor";
            _settings.EnableEncryption = _swEncryption.Checked;

            int wsIdx = _segWindowSize.SelectedIndex;
            if (wsIdx == 0) _settings.WindowSizeMode = "auto";
            else if (wsIdx == 1) _settings.WindowSizeMode = "compact";
            else if (wsIdx == 2) _settings.WindowSizeMode = "normal";
            else if (wsIdx == 3) _settings.WindowSizeMode = "large";
            else _settings.WindowSizeMode = "custom";

            int parsedEntries;
            if (!int.TryParse((_txtMaxEntries.Text ?? "").Trim(), out parsedEntries))
                parsedEntries = _settings.MaxEntries;
            _settings.MaxEntries = ClipLiteSettings.ClampMaxEntries(parsedEntries);

            long parsedMb;
            if (!long.TryParse((_txtMaxSizeMb.Text ?? "").Trim(), out parsedMb))
                parsedMb = _settings.MaxTotalSize / (1024L * 1024L);
            _settings.MaxTotalSize = ClipLiteSettings.ClampMaxTotalSize(parsedMb * 1024L * 1024L);

            _settings.ExcludedApps.Clear();
            for (int i = 0; i < _excludedApps.Count; i++)
                _settings.ExcludedApps.Add(_excludedApps[i]);

            if (_settings.EnableEncryption)
                _settings.EnsureEncryptionKey();
            else
                _settings.EncryptionKey = "";

            if (_onSave != null)
                _onSave(_settings);

            _settings.Save();
            _savedOk = true;
            this.DialogResult = DialogResult.OK;
            this.Close();
        }

        private void OnTitleMouseDown(object sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left) return;
            _dragging = true;
            Point screen = this.PointToScreen(e.Location);
            _dragOffset = new Point(screen.X - this.Left, screen.Y - this.Top);
        }

        private void OnTitleMouseMove(object sender, MouseEventArgs e)
        {
            if (!_dragging) return;
            Point screen = this.PointToScreen(e.Location);
            this.Location = new Point(screen.X - _dragOffset.X, screen.Y - _dragOffset.Y);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                if (_messageFilterAdded)
                {
                    Application.RemoveMessageFilter(this);
                    _messageFilterAdded = false;
                }
                if (_titleFont != null) _titleFont.Dispose();
                if (_sectionFont != null) _sectionFont.Dispose();
                if (_bodyFont != null) _bodyFont.Dispose();
                if (_metaFont != null) _metaFont.Dispose();
                if (_monoFont != null) _monoFont.Dispose();
                if (_btnFont != null) _btnFont.Dispose();
            }
            base.Dispose(disposing);
        }

        // ── Helper UI controls ──

        private class FluentScrollPanel : Panel
        {
            private readonly Panel _contentPanel;
            private int _contentHeight;
            private int _scrollOffset;
            private bool _scrollHovered;
            private bool _scrollDragging;
            private int _scrollDragStartY;
            private int _scrollDragStartOffset;

            public Panel ContentPanel
            {
                get { return _contentPanel; }
            }

            public int ScrollOffset
            {
                get { return _scrollOffset; }
            }

            public bool NeedsScrollbar
            {
                get { return _contentHeight > Height && Height > 0; }
            }

            public int ContentWidth
            {
                get
                {
                    if (!NeedsScrollbar) return Math.Max(40, Width);
                    float scale = UiTheme.GetDpiScale(this);
                    return Math.Max(40, Width - UiTheme.Scale(12, scale));
                }
            }

            public FluentScrollPanel()
            {
                SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
                    | ControlStyles.ResizeRedraw | ControlStyles.UserPaint, true);
                _contentPanel = new Panel();
                this.Controls.Add(_contentPanel);
            }

            public void ApplyTheme(Color bg)
            {
                this.BackColor = bg;
                _contentPanel.BackColor = bg;
                Invalidate();
            }

            public void PrepareContentHeight(int contentHeight)
            {
                _contentHeight = Math.Max(0, contentHeight);
            }

            public void SetContentHeight(int contentHeight)
            {
                _contentHeight = Math.Max(0, contentHeight);
                ClampScroll();
                UpdateContentBounds();
                Invalidate();
            }

            public void ResetScroll()
            {
                _scrollOffset = 0;
                UpdateContentBounds();
                Invalidate();
            }

            public void ScrollBy(int deltaY)
            {
                if (!NeedsScrollbar) return;
                int prev = _scrollOffset;
                _scrollOffset += deltaY;
                ClampScroll();
                if (_scrollOffset != prev)
                {
                    UpdateContentBounds();
                    Invalidate();
                }
            }

            private void ClampScroll()
            {
                int maxScroll = Math.Max(0, _contentHeight - Height);
                if (_scrollOffset < 0) _scrollOffset = 0;
                if (_scrollOffset > maxScroll) _scrollOffset = maxScroll;
            }

            private void UpdateContentBounds()
            {
                int w = ContentWidth;
                int h = Math.Max(Height, _contentHeight);
                _contentPanel.SetBounds(0, -_scrollOffset, w, h);
            }

            protected override void OnResize(EventArgs e)
            {
                base.OnResize(e);
                ClampScroll();
                UpdateContentBounds();
            }

            private Rectangle GetTrackRect(float scale)
            {
                int w = (_scrollHovered || _scrollDragging) ? UiTheme.Scale(7, scale) : UiTheme.Scale(5, scale);
                int marginRight = UiTheme.Scale(2, scale);
                int padY = UiTheme.Scale(4, scale);
                return new Rectangle(Width - w - marginRight, padY, w, Math.Max(20, Height - padY * 2));
            }

            private Rectangle GetThumbRect(float scale)
            {
                if (!NeedsScrollbar) return Rectangle.Empty;
                Rectangle track = GetTrackRect(scale);
                int thumbH = Math.Max(UiTheme.Scale(28, scale), (int)((Height / (float)_contentHeight) * track.Height));
                int maxScroll = Math.Max(1, _contentHeight - Height);
                int maxThumbY = Math.Max(0, track.Height - thumbH);
                int thumbY = track.Top + (int)((_scrollOffset / (float)maxScroll) * maxThumbY);
                return new Rectangle(track.Left, thumbY, track.Width, thumbH);
            }

            protected override void OnMouseMove(MouseEventArgs e)
            {
                base.OnMouseMove(e);
                float scale = UiTheme.GetDpiScale(this);
                if (_scrollDragging)
                {
                    Rectangle track = GetTrackRect(scale);
                    Rectangle thumb = GetThumbRect(scale);
                    int travel = Math.Max(1, track.Height - thumb.Height);
                    int dy = e.Y - _scrollDragStartY;
                    int maxScroll = Math.Max(1, _contentHeight - Height);
                    _scrollOffset = _scrollDragStartOffset + (int)((dy / (float)travel) * maxScroll);
                    ClampScroll();
                    UpdateContentBounds();
                    Invalidate();
                    return;
                }

                bool hit = NeedsScrollbar && e.X >= Width - UiTheme.Scale(14, scale);
                if (hit != _scrollHovered)
                {
                    _scrollHovered = hit;
                    Cursor = hit ? Cursors.Hand : Cursors.Default;
                    Invalidate();
                }
            }

            protected override void OnMouseLeave(EventArgs e)
            {
                base.OnMouseLeave(e);
                if (_scrollHovered)
                {
                    _scrollHovered = false;
                    Cursor = Cursors.Default;
                    Invalidate();
                }
            }

            protected override void OnMouseDown(MouseEventArgs e)
            {
                base.OnMouseDown(e);
                if (e.Button != MouseButtons.Left || !NeedsScrollbar) return;
                float scale = UiTheme.GetDpiScale(this);
                Rectangle track = GetTrackRect(scale);
                Rectangle hitZone = new Rectangle(track.Left - UiTheme.Scale(6, scale), track.Top,
                    track.Width + UiTheme.Scale(8, scale), track.Height);
                if (!hitZone.Contains(e.Location)) return;

                Rectangle thumb = GetThumbRect(scale);
                if (!thumb.Contains(e.Location))
                {
                    int maxScroll = Math.Max(1, _contentHeight - Height);
                    float ratio = Math.Max(0, Math.Min(1, (e.Y - track.Top - thumb.Height / 2.0f) / Math.Max(1, track.Height - thumb.Height)));
                    _scrollOffset = (int)(ratio * maxScroll);
                    ClampScroll();
                    UpdateContentBounds();
                    thumb = GetThumbRect(scale);
                }

                _scrollDragging = true;
                _scrollDragStartY = e.Y;
                _scrollDragStartOffset = _scrollOffset;
                Capture = true;
                Invalidate();
            }

            protected override void OnMouseUp(MouseEventArgs e)
            {
                base.OnMouseUp(e);
                if (_scrollDragging)
                {
                    _scrollDragging = false;
                    Capture = false;
                    Invalidate();
                }
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                var g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                var p = UiTheme.Current;
                g.Clear(p.Surface);

                if (!NeedsScrollbar) return;

                float scale = UiTheme.GetDpiScale(this);
                Rectangle thumb = GetThumbRect(scale);
                if (!thumb.IsEmpty)
                {
                    Color c = (_scrollHovered || _scrollDragging) ? p.ScrollHover : p.ScrollThumb;
                    using (var path = UiTheme.RoundedRectF(new RectangleF(thumb.X, thumb.Y, thumb.Width, thumb.Height), thumb.Width / 2.0f))
                    using (var brush = new SolidBrush(c))
                    {
                        g.FillPath(brush, path);
                    }
                }
            }
        }

        private class ThemeOptionCard : Control
        {
            private readonly string _mode;
            private readonly string _title;
            private readonly string _desc;
            private readonly Font _titleFont;
            private readonly Font _descFont;
            private bool _selected;
            private bool _hovered;

            public bool Selected
            {
                get { return _selected; }
                set { _selected = value; Invalidate(); }
            }

            public ThemeOptionCard(string mode, string title, string desc, Font titleFont, Font descFont)
            {
                _mode = mode;
                _title = title;
                _desc = desc;
                _titleFont = titleFont;
                _descFont = descFont;
                Cursor = Cursors.Hand;
                SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
                    | ControlStyles.ResizeRedraw | ControlStyles.UserPaint | ControlStyles.SupportsTransparentBackColor, true);
                BackColor = Color.Transparent;
            }

            protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); _hovered = true; Invalidate(); }
            protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); _hovered = false; Invalidate(); }

            protected override void OnPaint(PaintEventArgs e)
            {
                var g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                var p = UiTheme.Current;
                float scale = UiTheme.GetDpiScale(this);
                float rad = UiTheme.ScaleF(9, scale);

                var bounds = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
                Color bg = _selected ? p.AccentSoft : (_hovered ? p.CardHover : p.InputBg);
                Color border = _selected ? p.Accent : p.Border;

                using (var path = UiTheme.RoundedRectF(bounds, rad))
                using (var brush = new SolidBrush(bg))
                using (var pen = new Pen(border, _selected ? 1.4f : 1.0f))
                {
                    g.FillPath(brush, path);
                    g.DrawPath(pen, path);
                }

                int pad = UiTheme.Scale(8, scale);
                var swatchRect = new RectangleF(pad, pad, Width - pad * 2, UiTheme.Scale(34, scale));
                using (var sPath = UiTheme.RoundedRectF(swatchRect, UiTheme.ScaleF(6, scale)))
                {
                    if (_mode == "light")
                    {
                        using (var br = new SolidBrush(Color.White))
                            g.FillPath(br, sPath);
                    }
                    else if (_mode == "dark")
                    {
                        using (var br = new SolidBrush(Color.FromArgb(30, 31, 34)))
                            g.FillPath(br, sPath);
                    }
                    else
                    {
                        var st = g.Save();
                        try
                        {
                            g.SetClip(sPath);
                            using (var lightBr = new SolidBrush(Color.White))
                                g.FillRectangle(lightBr, swatchRect);
                            using (var darkBr = new SolidBrush(Color.FromArgb(30, 31, 34)))
                            {
                                g.FillPolygon(darkBr, new PointF[]
                                {
                                    new PointF(swatchRect.Right, swatchRect.Top),
                                    new PointF(swatchRect.Right, swatchRect.Bottom),
                                    new PointF(swatchRect.Left, swatchRect.Bottom)
                                });
                            }
                        }
                        finally { g.Restore(st); }
                    }

                    using (var pen = new Pen(Color.FromArgb(148, 163, 184)))
                        g.DrawPath(pen, sPath);
                }

                int titleY = (int)swatchRect.Bottom + UiTheme.Scale(6, scale);
                TextRenderer.DrawText(g, _title, _titleFont,
                    new Rectangle(pad, titleY, Width - pad * 2, UiTheme.Scale(18, scale)), p.TextPrimary,
                    TextFormatFlags.Left | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);

                TextRenderer.DrawText(g, _desc, _descFont,
                    new Rectangle(pad, titleY + UiTheme.Scale(18, scale), Width - pad * 2, UiTheme.Scale(16, scale)), p.TextMuted,
                    TextFormatFlags.Left | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
            }
        }

        private class AppChipControl : Control
        {
            private readonly string _app;
            private readonly Font _font;
            private bool _closeHovered;

            public event Action<string> RemoveClicked;

            public AppChipControl(string app, Font font)
            {
                _app = app;
                _font = font;
                Cursor = Cursors.Hand;
                Margin = new Padding(0, 0, 6, 6);
                SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
                    | ControlStyles.UserPaint | ControlStyles.SupportsTransparentBackColor, true);
                BackColor = Color.Transparent;

                float scale = UiTheme.GetDpiScale(this);
                Size sz = TextRenderer.MeasureText(app, font, new Size(int.MaxValue, int.MaxValue),
                    TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
                this.Size = new Size(sz.Width + UiTheme.Scale(32, scale), UiTheme.Scale(24, scale));
            }

            protected override void OnMouseMove(MouseEventArgs e)
            {
                base.OnMouseMove(e);
                bool closeHit = e.X >= Width - Height;
                if (closeHit != _closeHovered)
                {
                    _closeHovered = closeHit;
                    Invalidate();
                }
            }

            protected override void OnMouseLeave(EventArgs e)
            {
                base.OnMouseLeave(e);
                _closeHovered = false;
                Invalidate();
            }

            protected override void OnClick(EventArgs e)
            {
                base.OnClick(e);
                if (RemoveClicked != null)
                    RemoveClicked(_app);
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                var g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                var p = UiTheme.Current;
                float scale = UiTheme.GetDpiScale(this);

                var rect = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
                using (var path = UiTheme.RoundedRectF(rect, rect.Height / 2.0f))
                using (var fill = new SolidBrush(p.ControlBg))
                using (var pen = new Pen(_closeHovered ? p.Danger : p.Border))
                {
                    g.FillPath(fill, path);
                    g.DrawPath(pen, path);
                }

                int padL = UiTheme.Scale(10, scale);
                int closeW = UiTheme.Scale(18, scale);
                TextRenderer.DrawText(g, _app, _font,
                    new Rectangle(padL, 0, Math.Max(10, Width - padL - closeW), Height), p.TextPrimary,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);

                TextRenderer.DrawText(g, "×", _font,
                    new Rectangle(Width - closeW - UiTheme.Scale(4, scale), 0, closeW, Height),
                    _closeHovered ? p.Danger : p.TextMuted,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
            }
        }

        private class ProgressBarPanel : Control
        {
            private float _ratio;

            public float Ratio
            {
                get { return _ratio; }
                set { _ratio = Math.Max(0f, Math.Min(1f, value)); Invalidate(); }
            }

            public ProgressBarPanel()
            {
                SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
                    | ControlStyles.ResizeRedraw | ControlStyles.UserPaint | ControlStyles.SupportsTransparentBackColor, true);
                BackColor = Color.Transparent;
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                var g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                var p = UiTheme.Current;
                float rad = Height / 2.0f;

                var track = new RectangleF(0, 0, Width - 0.5f, Height - 0.5f);
                using (var tPath = UiTheme.RoundedRectF(track, rad))
                using (var tBrush = new SolidBrush(p.ControlBg))
                {
                    g.FillPath(tBrush, tPath);
                }

                if (_ratio > 0.005f)
                {
                    float fillW = Math.Max(Height, Width * _ratio);
                    var bar = new RectangleF(0, 0, Math.Min(Width - 0.5f, fillW), Height - 0.5f);
                    using (var bPath = UiTheme.RoundedRectF(bar, rad))
                    using (var bBrush = new SolidBrush(_ratio > 0.9f ? p.Danger : p.Accent))
                    {
                        g.FillPath(bBrush, bPath);
                    }
                }
            }
        }
    }
}
