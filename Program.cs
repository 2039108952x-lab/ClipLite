using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;
using Microsoft.Win32;

namespace ClipLite
{
    static class Program
    {
        private static System.Threading.Mutex _mutex;

        [STAThread]
        static void Main()
        {
            UiTheme.EnableDpiAwareness();

            bool firstInstance;
            _mutex = new System.Threading.Mutex(true, "ClipLite-Singleton-Mutex", out firstInstance);

            if (!firstInstance)
            {
                _mutex.Close();
                MessageBox.Show("ClipLite 已经在运行了。", "ClipLite",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            using (var context = new ClipLiteContext())
            {
                Application.Run(context);
            }

            _mutex.Close();
        }
    }

    public class ClipLiteContext : ApplicationContext
    {
        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool DestroyIcon(IntPtr hIcon);

        private NotifyIcon _trayIcon;
        private HistoryForm _historyForm;
        private PreviewForm _previewForm;
        private ClipboardMonitor _clipboardMonitor;
        private HotkeyManager _hotkeyManager;
        private SafeStorage _storage;
        private ClipLiteSettings _settings;
        private ThumbnailCache _thumbCache;
        private ToastForm _toast;
        private bool _paused;
        private bool _hotkeyRegistered;
        private Icon _appIcon;
        private IntPtr _previousForegroundWindow;

        public ClipLiteContext()
        {
            CreateAppIcon();

            _storage = new SafeStorage();
            _settings = ClipLiteSettings.Load();
            UiTheme.ApplyTheme(_settings.ThemeMode);
            SystemEvents.UserPreferenceChanged += OnUserPreferenceChanged;

            _storage.EncryptionKey = _settings.EnableEncryption ? _settings.EncryptionKey : "";

            if (_storage.HasV1Data())
                _storage.MigrateFromV1();

            var savedEntries = _storage.Load();

            if (_storage.LastLoadFailed)
                _storage.BlockWrites = true;
            else
                _storage.CleanupOrphans(savedEntries);

            _thumbCache = new ThumbnailCache();
            _clipboardMonitor = new ClipboardMonitor();

            _clipboardMonitor.ExcludedApps = _settings.ExcludedApps;
            ClipboardEntry.ShowFileDetails = _settings.ShowFileDetails;
            _clipboardMonitor.CaptureMode = _settings.CaptureMode;
            SetAutoStart(_settings.AutoStart);

            var knownHashes = new HashSet<string>(savedEntries.Select(e => e.Id));
            _clipboardMonitor.SetKnownHashes(knownHashes);
            _clipboardMonitor.ClipboardDataAvailable += OnClipboardData;

            _hotkeyManager = new HotkeyManager();
            _clipboardMonitor.WindowMessageReceived += OnWindowMessage;
            _hotkeyManager.HotkeyPressed += OnHotkeyPressed;
            _clipboardMonitor.EnsureHandle();
            bool hotkeyOk = _hotkeyManager.Configure(_clipboardMonitor.WindowHandle,
                _settings.HotkeyModifiers, _settings.HotkeyKey);
            _hotkeyRegistered = hotkeyOk;

            _previewForm = new PreviewForm();
            _previewForm.TextSaved += OnPreviewTextSaved;
            _previewForm.ReuseRequested += OnEntryReused;

            _historyForm = new HistoryForm(_storage, _thumbCache);
            _historyForm.MaxEntries = _settings.MaxEntries;
            _historyForm.MaxTotalSize = _settings.MaxTotalSize;
            _historyForm.ClickBehavior = _settings.ClickBehavior;
            _historyForm.WindowSizeMode = _settings.WindowSizeMode;
            _historyForm.CustomLogicalWidth = _settings.CustomWidth;
            _historyForm.CustomLogicalHeight = _settings.CustomHeight;
            _historyForm.SetEntries(savedEntries);
            _historyForm.IsChildWindowActive = delegate
            {
                return _previewForm != null && !_previewForm.IsDisposed
                    && _previewForm.Visible && _previewForm.ContainsFocus;
            };
            _historyForm.EntryReused += OnEntryReused;
            _historyForm.EntryPreviewRequested += OnEntryPreviewRequested;
            _historyForm.EntryRemoved += OnEntryRemoved;
            _historyForm.EntryEvicted += OnEntryEvicted;
            _historyForm.HistoryChanged += SaveHistory;
            _historyForm.SettingsRequested += ShowSettings;
            _historyForm.PauseToggleRequested += TogglePause;
            _historyForm.WindowSizeChanged += delegate(string mode, int cw, int ch)
            {
                if (_settings != null)
                {
                    _settings.WindowSizeMode = mode;
                    _settings.CustomWidth = cw;
                    _settings.CustomHeight = ch;
                    _settings.Save();
                }
            };

            _trayIcon = new NotifyIcon
            {
                Icon = _appIcon,
                Text = "ClipLite",
                Visible = true
            };

            var trayMenu = new ContextMenuStrip();
            trayMenu.Items.Add("显示历史", null, (s, e) => ShowHistory());
            trayMenu.Items.Add(new ToolStripSeparator());
            trayMenu.Items.Add("暂停监听", null, (s, e) => TogglePause());
            trayMenu.Items.Add(new ToolStripSeparator());
            trayMenu.Items.Add("清空历史", null, (s, e) => ClearHistory());
            trayMenu.Items.Add(new ToolStripSeparator());
            trayMenu.Items.Add("设置", null, (s, e) => ShowSettings());
            trayMenu.Items.Add(new ToolStripSeparator());
            trayMenu.Items.Add("退出", null, (s, e) => ExitApp());

            _trayIcon.ContextMenuStrip = trayMenu;
            _trayIcon.DoubleClick += (s, e) => ShowHistory();

            if (!hotkeyOk)
            {
                _trayIcon.ShowBalloonTip(3000, "ClipLite",
                    "全局热键 " + HotkeyManager.FormatHotkey(_settings.HotkeyModifiers, _settings.HotkeyKey)
                    + " 注册失败，可能被其他程序占用。可以从托盘菜单打开历史。",
                    ToolTipIcon.Warning);
            }

            if (_storage.LastLoadFailed)
            {
                MessageBox.Show(
                    "历史记录存在，但当前无法解密或解析（密钥丢失或文件损坏）。\n\n"
                    + "本次运行已进入保护模式：不会写入磁盘，也不会删除任何数据。\n"
                    + "如需重新开始，请在托盘菜单执行「清空历史」。",
                    "ClipLite", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }

            TryCaptureCurrentClipboard();
            ShowStartupToast();
        }

        private void OnUserPreferenceChanged(object sender, UserPreferenceChangedEventArgs e)
        {
            if (_settings != null && ClipLiteSettings.NormalizeThemeMode(_settings.ThemeMode) == "system")
            {
                if (_historyForm != null && !_historyForm.IsDisposed && _historyForm.IsHandleCreated)
                {
                    _historyForm.BeginInvoke(new Action(delegate
                    {
                        UiTheme.ApplyTheme("system");
                        ApplyThemeToForms();
                    }));
                }
            }
        }

        private void ApplyThemeToForms()
        {
            if (_historyForm != null && !_historyForm.IsDisposed)
                _historyForm.ApplyTheme();
            if (_previewForm != null && !_previewForm.IsDisposed)
                _previewForm.ApplyTheme();
        }

        private void ShowStartupToast()
        {
            string detail = _hotkeyRegistered
                ? "按 " + HotkeyManager.FormatHotkey(_settings.HotkeyModifiers, _settings.HotkeyKey) + " 打开历史"
                : "可从托盘图标打开历史";

            if (_toast == null || _toast.IsDisposed)
                _toast = new ToastForm();
            _toast.PositionMode = _settings.ToastPosition == "bottom" ? "bottom" : "cursor";
            _toast.ShowToast(detail, "ClipLite 已启动", true);
        }

        private void OnWindowMessage(Message m)
        {
            _hotkeyManager.HandleMessage(ref m);
        }

        private void CreateAppIcon()
        {
            using (var bmp = new Bitmap(16, 16))
            {
                using (var g = Graphics.FromImage(bmp))
                {
                    g.Clear(Color.Transparent);
                    g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;

                    using (var pen = new Pen(Color.FromArgb(15, 108, 189), 1.5f))
                    {
                        g.DrawRectangle(pen, 2, 2, 12, 12);
                        g.DrawLine(pen, 5, 5, 11, 5);
                        g.DrawLine(pen, 5, 8, 11, 8);
                        g.DrawLine(pen, 5, 11, 9, 11);
                    }

                    using (var brush = new SolidBrush(Color.FromArgb(15, 108, 189)))
                    {
                        g.FillRectangle(brush, 5, 1, 6, 2);
                    }
                }

                IntPtr hIcon = bmp.GetHicon();
                try
                {
                    using (var temp = Icon.FromHandle(hIcon))
                        _appIcon = (Icon)temp.Clone();
                }
                finally
                {
                    DestroyIcon(hIcon);
                }
            }
        }

        // ── Multi-format clipboard handler ──

        private void OnClipboardData(ClipboardFormatFlags formats, string text, Image image, string[] files, string rtf, string html, byte[] audio)
        {
            if (_paused)
            {
                if (image != null) { try { image.Dispose(); } catch { } }
                return;
            }

            // Priority prevents rich spreadsheet cells (Excel Bitmap+RTF+HTML+Text) from being degraded to plain image.
            string primaryType = "text";
            if (formats.HasFlag(ClipboardFormatFlags.FileList) && files != null && files.Length > 0)
                primaryType = "filelist";
            else if (formats.HasFlag(ClipboardFormatFlags.Image) && image != null
                && !formats.HasFlag(ClipboardFormatFlags.RichText)
                && !formats.HasFlag(ClipboardFormatFlags.Html)
                && string.IsNullOrWhiteSpace(text))
                primaryType = "image";
            else if (formats.HasFlag(ClipboardFormatFlags.RichText) && !string.IsNullOrEmpty(rtf))
                primaryType = "richtext";
            else if (formats.HasFlag(ClipboardFormatFlags.Html) && !string.IsNullOrEmpty(html))
                primaryType = "html";
            else if (formats.HasFlag(ClipboardFormatFlags.Image) && image != null)
                primaryType = "image";

            string fallbackText = text ?? "";

            string hash = null;
            if (primaryType == "text" || primaryType == "richtext" || primaryType == "html")
            {
                string keySource = !string.IsNullOrEmpty(fallbackText)
                    ? fallbackText
                    : (primaryType == "richtext" ? (rtf ?? "") : (html ?? ""));
                hash = _clipboardMonitor.ComputeHash(keySource);
            }
            else if (primaryType == "image" && image != null)
            {
                var hashData = ThumbnailCache.GetImageHashData(image);
                if (hashData != null)
                    hash = _clipboardMonitor.ComputeBlobHash(hashData);
            }
            else if (primaryType == "filelist" && files != null && files.Length > 0)
            {
                hash = _clipboardMonitor.ComputeHash(string.Join("|", files));
            }

            if (string.IsNullOrEmpty(hash))
                hash = Guid.NewGuid().ToString("N");

            if (_clipboardMonitor.IsKnownHash(hash))
            {
                _historyForm.MoveToTop(hash);
                SaveHistory();
                ShowActionToast("已复制到剪贴板", BuildClipboardPreview(primaryType, fallbackText, files, rtf, image));
                if (image != null) { try { image.Dispose(); } catch { } }
                return;
            }

            var entry = new ClipboardEntry
            {
                Id = hash,
                Type = primaryType,
                Text = fallbackText,
                Timestamp = DateTime.Now
            };

            if (primaryType == "image" && image != null)
            {
                SaveImageEntryData(entry, image, hash);
                if (string.IsNullOrEmpty(entry.ImageFile))
                {
                    try { image.Dispose(); } catch { }
                    return;
                }
            }
            else if (primaryType == "filelist" && files != null && files.Length > 0)
            {
                entry.SetFilePaths(files);
                entry.Size = ComputeFilesSize(files);
            }
            else if (primaryType == "richtext" && rtf != null)
            {
                if (rtf.Length <= SafeStorage.InlineThreshold)
                {
                    entry.RtfData = rtf;
                    entry.Size = Encoding.UTF8.GetByteCount(rtf);
                }
                else
                {
                    string rtfHash = ClipboardEntry.ComputeSha1(rtf);
                    byte[] rtfBytes = Encoding.UTF8.GetBytes(rtf);
                    entry.RtfFile = _storage.SaveAsset(rtfHash, rtfBytes, ".rtf");
                    entry.Size = rtfBytes.Length;
                }
                entry.RtfPreview = ExtractRtfText(rtf);
                if (string.IsNullOrEmpty(entry.Text))
                    entry.Text = entry.RtfPreview;
            }
            else if (primaryType == "html" && html != null)
            {
                if (html.Length <= SafeStorage.InlineThreshold)
                {
                    entry.HtmlData = html;
                    entry.Size = Encoding.UTF8.GetByteCount(html);
                }
                else
                {
                    string htmlHash = ClipboardEntry.ComputeSha1(html);
                    byte[] htmlBytes = Encoding.UTF8.GetBytes(html);
                    entry.HtmlFile = _storage.SaveAsset(htmlHash, htmlBytes, ".html");
                    entry.Size = htmlBytes.Length;
                }
            }
            else
            {
                entry.Size = Encoding.UTF8.GetByteCount(fallbackText);
            }

            if (files != null && files.Length > 0 && string.IsNullOrEmpty(entry.FilePathsRaw))
            {
                entry.SetFilePaths(files);
                if (entry.Size == 0)
                    entry.Size = ComputeFilesSize(files);
            }

            _historyForm.AddEntry(entry);
            _clipboardMonitor.AddHash(hash);

            if (image != null)
            {
                try { image.Dispose(); } catch { }
            }

            SaveHistory();
            ShowActionToast("已复制到剪贴板", entry.CleanTitle);
        }

        private void SaveImageEntryData(ClipboardEntry entry, Image image, string hash)
        {
            try
            {
                entry.ImageWidth = image.Width;
                entry.ImageHeight = image.Height;

                using (var ms = new MemoryStream())
                {
                    image.Save(ms, ImageFormat.Png);
                    byte[] pngData = ms.ToArray();
                    if (pngData.Length <= SafeStorage.MaxFileSize)
                    {
                        entry.Size = pngData.Length;
                        entry.ImageFile = _storage.SaveAsset(hash, pngData, ".png");
                        return;
                    }
                }

                // Fallback to high-quality JPEG if PNG exceeds 5 MB limit
                ImageCodecInfo jpgCodec = GetJpegEncoder();
                if (jpgCodec != null)
                {
                    using (var encParams = new EncoderParameters(1))
                    using (var msJpg = new MemoryStream())
                    {
                        encParams.Param[0] = new EncoderParameter(System.Drawing.Imaging.Encoder.Quality, 90L);
                        image.Save(msJpg, jpgCodec, encParams);
                        byte[] jpgData = msJpg.ToArray();
                        if (jpgData.Length <= SafeStorage.MaxFileSize)
                        {
                            entry.Size = jpgData.Length;
                            entry.ImageFile = _storage.SaveAsset(hash, jpgData, ".jpg");
                        }
                    }
                }
            }
            catch { }
        }

        private static ImageCodecInfo GetJpegEncoder()
        {
            ImageCodecInfo[] codecs = ImageCodecInfo.GetImageEncoders();
            for (int i = 0; i < codecs.Length; i++)
            {
                if (codecs[i].FormatID == ImageFormat.Jpeg.Guid)
                    return codecs[i];
            }
            return null;
        }

        private static long ComputeFilesSize(string[] files)
        {
            long sum = 0;
            int limit = Math.Min(files.Length, 20);
            for (int i = 0; i < limit; i++)
            {
                try
                {
                    if (File.Exists(files[i]))
                        sum += new FileInfo(files[i]).Length;
                }
                catch { }
            }
            return sum;
        }

        private string ExtractRtfText(string rtf)
        {
            if (string.IsNullOrEmpty(rtf)) return "";
            try
            {
                using (var rtb = new RichTextBox())
                {
                    rtb.Rtf = rtf;
                    string text = rtb.Text;
                    if (text.Length > 300) text = text.Substring(0, 300);
                    return text;
                }
            }
            catch { return ""; }
        }

        // ── Reuse & Preview handlers ──

        private void OnEntryReused(ClipboardEntry entry, bool forcePlainText)
        {
            if (entry == null) return;
            bool copied = false;

            if (forcePlainText)
            {
                if (entry.Type == "image")
                    copied = CopyImageEntry(entry);
                else if (entry.Type == "filelist")
                    copied = _clipboardMonitor.CopyText(string.Join("\r\n", entry.GetFilePaths()));
                else
                {
                    string plain = !string.IsNullOrEmpty(entry.Text) ? entry.Text : (entry.RtfPreview ?? "");
                    copied = _clipboardMonitor.CopyText(plain);
                }
            }
            else
            {
                switch (entry.Type)
                {
                    case "richtext":
                        string rtf = _storage.LoadRtfData(entry);
                        string rtfPlain = !string.IsNullOrEmpty(entry.Text) ? entry.Text : (entry.RtfPreview ?? "");
                        copied = !string.IsNullOrEmpty(rtf)
                            ? _clipboardMonitor.CopyRichText(rtf, rtfPlain)
                            : _clipboardMonitor.CopyText(rtfPlain);
                        break;

                    case "html":
                        string html = _storage.LoadHtmlData(entry);
                        copied = !string.IsNullOrEmpty(html)
                            ? _clipboardMonitor.CopyHtml(html, entry.Text ?? "")
                            : _clipboardMonitor.CopyText(entry.Text ?? "");
                        break;

                    case "image":
                        copied = CopyImageEntry(entry);
                        break;

                    case "filelist":
                        var paths = entry.GetFilePaths();
                        if (paths.Length > 0)
                            copied = _clipboardMonitor.CopyFilePaths(paths);
                        break;

                    default:
                        copied = _clipboardMonitor.CopyText(entry.Text ?? "");
                        break;
                }
            }

            if (!copied) return;

            bool shouldPaste = ClipLiteSettings.NormalizeClickBehavior(_settings.ClickBehavior) == "paste";
            if (shouldPaste)
            {
                if (_previewForm != null && !_previewForm.IsDisposed && _previewForm.Visible)
                    _previewForm.Hide();
                if (_historyForm != null && !_historyForm.IsDisposed && _historyForm.Visible)
                    _historyForm.Hide();

                PasteHelper.PasteToWindow(_previousForegroundWindow);
                ShowActionToast(forcePlainText ? "已粘贴纯文本" : "已粘贴到目标窗口", entry.CleanTitle);
            }
            else
            {
                ShowActionToast(forcePlainText ? "已复制纯文本" : "已复制到剪贴板", entry.CleanTitle);
            }
        }

        private bool CopyImageEntry(ClipboardEntry entry)
        {
            if (string.IsNullOrEmpty(entry.ImageFile)) return false;
            byte[] imgData = _storage.LoadAsset(entry.ImageFile);
            if (imgData == null) return false;
            try
            {
                using (var ms = new MemoryStream(imgData))
                using (var img = Image.FromStream(ms))
                {
                    return _clipboardMonitor.CopyImage(img);
                }
            }
            catch
            {
                return false;
            }
        }

        private void OnEntryPreviewRequested(ClipboardEntry entry)
        {
            if (entry == null || _previewForm == null || _previewForm.IsDisposed) return;
            _historyForm.SuppressDeactivateFor(400);
            _previewForm.ShowForEntry(entry, _historyForm.Bounds, _storage);
        }

        private void OnPreviewTextSaved(ClipboardEntry entry, string newText)
        {
            if (entry == null) return;
            string oldId = entry.Id;
            entry.Text = newText ?? "";
            entry.Size = Encoding.UTF8.GetByteCount(entry.Text);
            entry.Timestamp = DateTime.Now;

            string newHash = _clipboardMonitor.ComputeHash(entry.Text);
            _clipboardMonitor.RemoveHash(oldId);
            if (!_clipboardMonitor.IsKnownHash(newHash))
                entry.Id = newHash;
            _clipboardMonitor.AddHash(entry.Id);

            _historyForm.RefreshList();
            SaveHistory();
            ShowActionToast("已保存修改", entry.CleanTitle);
        }

        private string BuildClipboardPreview(string primaryType, string text, string[] files,
            string rtf, Image image)
        {
            string preview = text ?? "";

            if (string.IsNullOrWhiteSpace(preview))
            {
                if (primaryType == "image" && image != null)
                    preview = image.Width + " × " + image.Height + " · 图片截图";
                else if (primaryType == "filelist" && files != null && files.Length > 0)
                {
                    preview = files.Length > 1
                        ? Path.GetFileName(files[0]) + " 等 " + files.Length + " 个文件"
                        : Path.GetFileName(files[0]);
                }
                else if (primaryType == "richtext")
                    preview = ExtractRtfText(rtf);
                else if (primaryType == "html" && !string.IsNullOrEmpty(text))
                    preview = text;
                if (string.IsNullOrEmpty(preview)) preview = "内容已复制";
            }

            return preview;
        }

        private void ShowActionToast(string title, string preview)
        {
            if (_settings == null || !_settings.ShowCopyToast) return;

            string text = (preview ?? "").Replace("\r", " ").Replace("\n", " ").Trim();
            if (text.Length > 48) text = text.Substring(0, 48) + "…";
            if (_toast == null || _toast.IsDisposed)
                _toast = new ToastForm();
            if (_historyForm != null && _historyForm.Visible)
                _historyForm.SuppressDeactivateFor(600);
            _toast.PositionMode = _settings.ToastPosition == "bottom" ? "bottom" : "cursor";
            _toast.ShowToast(text, title, false);
        }

        private void OnEntryRemoved(ClipboardEntry entry)
        {
            if (entry == null) return;
            _clipboardMonitor.RemoveHash(entry.Id);
            if (!string.IsNullOrEmpty(entry.ImageFile))
                _thumbCache.Remove(entry.ImageFile);
            _storage.DeleteAsset(entry.ImageFile);
            _storage.DeleteAsset(entry.RtfFile);
            _storage.DeleteAsset(entry.HtmlFile);
            _storage.DeleteAsset(entry.AudioFile);
            SaveHistory();
        }

        private void OnEntryEvicted(ClipboardEntry entry)
        {
            if (entry == null) return;
            _clipboardMonitor.RemoveHash(entry.Id);
            if (!string.IsNullOrEmpty(entry.ImageFile))
                _thumbCache.Remove(entry.ImageFile);
            _storage.DeleteAsset(entry.ImageFile);
            _storage.DeleteAsset(entry.RtfFile);
            _storage.DeleteAsset(entry.HtmlFile);
            _storage.DeleteAsset(entry.AudioFile);
        }

        private void TryCaptureCurrentClipboard()
        {
            try
            {
                if (Clipboard.ContainsText())
                {
                    string text = Clipboard.GetText();
                    if (!string.IsNullOrWhiteSpace(text))
                    {
                        string hash = _clipboardMonitor.ComputeHash(text);
                        if (!_clipboardMonitor.IsKnownHash(hash))
                        {
                            var entry = new ClipboardEntry { Id = hash, Text = text, Timestamp = DateTime.Now };
                            entry.Size = Encoding.UTF8.GetByteCount(text);
                            _historyForm.AddEntry(entry);
                            _clipboardMonitor.AddHash(hash);
                            SaveHistory();
                        }
                    }
                }
            }
            catch { }
        }

        // ── UI events ──

        private void OnHotkeyPressed() { ShowHistory(); }

        private void ShowHistory()
        {
            if (_historyForm.Visible)
            {
                if (_previewForm != null && !_previewForm.IsDisposed && _previewForm.Visible)
                    _previewForm.Hide();
                _historyForm.Hide();
                return;
            }

            IntPtr fg = PasteHelper.GetCurrentForegroundWindow();
            if (fg != IntPtr.Zero && fg != _historyForm.Handle
                && (_previewForm == null || fg != _previewForm.Handle))
            {
                _previousForegroundWindow = fg;
            }

            var cursor = Cursor.Position;
            var screen = Screen.FromPoint(cursor).WorkingArea;
            float monitorScale = UiTheme.GetMonitorDpiScale(cursor);
            _historyForm.ApplySizeForScreen(screen, monitorScale);

            int x = cursor.X - 20;
            int y = cursor.Y - 20;

            if (x + _historyForm.Width > screen.Right - 8)
                x = screen.Right - _historyForm.Width - 8;
            if (x < screen.Left + 8) x = screen.Left + 8;
            if (y + _historyForm.Height > screen.Bottom - 8)
                y = screen.Bottom - _historyForm.Height - 8;
            if (y < screen.Top + 8) y = screen.Top + 8;

            _historyForm.Location = new Point(x, y);
            _historyForm.Show();
            _historyForm.Activate();
            _historyForm.FocusSearch();
        }

        private void TogglePause()
        {
            _paused = !_paused;
            _historyForm.SetPaused(_paused);
            if (_paused)
            {
                _trayIcon.Text = "ClipLite (Paused)";
                _trayIcon.ContextMenuStrip.Items[2].Text = "恢复监听";
            }
            else
            {
                _trayIcon.Text = "ClipLite";
                _trayIcon.ContextMenuStrip.Items[2].Text = "暂停监听";
            }
        }

        private void ClearHistory()
        {
            if (MessageBox.Show("确定清空全部剪贴板历史？此操作不可撤销。", "ClipLite",
                MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
            {
                ClearHistoryCore();
            }
        }

        private void ClearHistoryCore()
        {
            if (_previewForm != null && !_previewForm.IsDisposed && _previewForm.Visible)
                _previewForm.Hide();
            _storage.ClearAll();
            _historyForm.ClearEntries();
            _clipboardMonitor.SetKnownHashes(new HashSet<string>());
            SaveHistory();
        }

        private void SaveHistory()
        {
            _storage.Save(_historyForm.GetAllEntries());
        }

        private void ShowSettings()
        {
            _hotkeyManager.Unregister(_clipboardMonitor.WindowHandle);

            using (var form = new SettingsForm(_settings.Clone(), OnSettingsChanged,
                _storage, _historyForm.GetAllEntries().Count))
            {
                form.ToastPositionChanged += OnToastPositionChanged;
                form.ThemePreviewChanged += delegate(string mode)
                {
                    UiTheme.ApplyTheme(mode);
                    ApplyThemeToForms();
                };
                form.TestToastRequested += delegate(string pos)
                {
                    if (_toast == null || _toast.IsDisposed)
                        _toast = new ToastForm();
                    _toast.PositionMode = pos == "bottom" ? "bottom" : "cursor";
                    string title = ClipLiteSettings.NormalizeClickBehavior(_settings.ClickBehavior) == "paste"
                        ? "已粘贴到目标窗口" : "已复制到剪贴板";
                    _toast.ShowToast("位置：" + (pos == "bottom" ? "屏幕底部居中" : "跟随光标"), title, false);
                };
                form.ShowDialog();
                if ((form.Tag as string) == "clear")
                    ClearHistoryCore();
            }

            bool hotkeyOk = _hotkeyManager.Configure(_clipboardMonitor.WindowHandle,
                _settings.HotkeyModifiers, _settings.HotkeyKey);
            _hotkeyRegistered = hotkeyOk;
            if (!hotkeyOk && _trayIcon != null)
            {
                _trayIcon.ShowBalloonTip(3000, "ClipLite",
                    "热键 " + HotkeyManager.FormatHotkey(_settings.HotkeyModifiers, _settings.HotkeyKey)
                    + " 注册失败，可能被其他程序占用。",
                    ToolTipIcon.Warning);
            }
        }

        private void OnToastPositionChanged(string position)
        {
            if (_settings != null)
                _settings.ToastPosition = position;
        }

        private void OnSettingsChanged(ClipLiteSettings newSettings)
        {
            bool encryptionChanged = newSettings.EnableEncryption != _settings.EnableEncryption
                                     || newSettings.EncryptionKey != _settings.EncryptionKey;
            _settings = newSettings;

            UiTheme.ApplyTheme(_settings.ThemeMode);
            _clipboardMonitor.ExcludedApps = _settings.ExcludedApps;
            ClipboardEntry.ShowFileDetails = _settings.ShowFileDetails;
            _clipboardMonitor.CaptureMode = _settings.CaptureMode;

            _historyForm.MaxEntries = _settings.MaxEntries;
            _historyForm.MaxTotalSize = _settings.MaxTotalSize;
            _historyForm.ClickBehavior = _settings.ClickBehavior;
            _historyForm.WindowSizeMode = _settings.WindowSizeMode;
            _historyForm.CustomLogicalWidth = _settings.CustomWidth;
            _historyForm.CustomLogicalHeight = _settings.CustomHeight;
            if (_historyForm.Visible)
            {
                Point pt = _historyForm.Location;
                _historyForm.ApplySizeForScreen(Screen.FromPoint(pt).WorkingArea, UiTheme.GetMonitorDpiScale(pt));
            }
            _historyForm.TrimEntries();
            _historyForm.RefreshList();
            ApplyThemeToForms();

            SetAutoStart(_settings.AutoStart);

            if (encryptionChanged && !_storage.BlockWrites)
            {
                _storage.EncryptionKey = _settings.EnableEncryption ? _settings.EncryptionKey : "";
            }
            SaveHistory();
        }

        private void SetAutoStart(bool enabled)
        {
            try
            {
                string keyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
                using (var key = Registry.CurrentUser.OpenSubKey(keyPath, true))
                {
                    if (key == null) return;
                    if (enabled)
                    {
                        key.SetValue("ClipLite", "\"" + Application.ExecutablePath + "\"");
                        ClearStartupApproval();
                    }
                    else
                    {
                        key.DeleteValue("ClipLite", false);
                    }
                }
            }
            catch { }
        }

        private static void ClearStartupApproval()
        {
            try
            {
                using (var approved = Registry.CurrentUser.OpenSubKey(
                    @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run", true))
                {
                    byte[] state = approved == null ? null : approved.GetValue("ClipLite") as byte[];
                    if (state != null && state.Length > 0 && (state[0] & 1) == 0)
                        approved.DeleteValue("ClipLite", false);
                }
            }
            catch { }
        }

        private void ExitApp()
        {
            SystemEvents.UserPreferenceChanged -= OnUserPreferenceChanged;
            _trayIcon.Visible = false;
            _trayIcon.Dispose();
            _hotkeyManager.Unregister(_clipboardMonitor.WindowHandle);
            _clipboardMonitor.Dispose();
            _thumbCache.Dispose();
            if (_previewForm != null && !_previewForm.IsDisposed)
                _previewForm.Dispose();
            _historyForm.Dispose();
            if (_toast != null && !_toast.IsDisposed)
                _toast.Dispose();
            _toast = null;
            if (_appIcon != null)
                _appIcon.Dispose();
            Application.Exit();
        }

        protected override void ExitThreadCore()
        {
            if (_trayIcon != null) _trayIcon.Visible = false;
            base.ExitThreadCore();
        }
    }
}
