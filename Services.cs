using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Windows.Forms;

namespace ClipLite
{
    /// <summary>
    /// Message-driven clipboard monitor using AddClipboardFormatListener (zero CPU polling).
    /// Supports multi-format detection: text, image (PNG/DIB/Bitmap), HTML, file list, RTF.
    /// Includes 200ms debounce and self-write guard.
    /// </summary>
    public class ClipboardMonitor : NativeWindow, IDisposable
    {
        private const int WM_CLIPBOARDUPDATE = 0x031D;

        [DllImport("user32.dll")]
        private static extern bool AddClipboardFormatListener(IntPtr hwnd);

        [DllImport("user32.dll")]
        private static extern bool RemoveClipboardFormatListener(IntPtr hwnd);

        [DllImport("user32.dll")]
        private static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

        public delegate void ClipboardDataHandler(ClipboardFormatFlags formats, string text, Image image, string[] files, string rtf, string html, byte[] audio);

        public event ClipboardDataHandler ClipboardDataAvailable;
        public event Action<Message> WindowMessageReceived;

        private HashSet<string> _knownHashes = new HashSet<string>();
        private bool _initialized;
        private bool _skipNext;

        private DateTime _lastSelfWriteTime = DateTime.MinValue;
        private readonly object _writeLock = new object();

        private Timer _debounceTimer;
        private DateTime _lastChangeTime = DateTime.MinValue;

        public ClipboardMonitor()
        {
            _debounceTimer = new Timer { Interval = 200 };
            _debounceTimer.Tick += OnDebounceElapsed;
        }

        public void EnsureHandle()
        {
            if (_initialized) return;
            CreateHandle(new CreateParams());
            AddClipboardFormatListener(Handle);
            _initialized = true;
        }

        public IntPtr WindowHandle { get { return _initialized ? Handle : IntPtr.Zero; } }

        public List<string> ExcludedApps { get; set; }
        public string CaptureMode { get; set; }

        public void SkipNextUpdate()
        {
            _skipNext = true;
        }

        public void SetKnownHashes(HashSet<string> hashes)
        {
            _knownHashes = hashes ?? new HashSet<string>();
        }

        public bool IsKnownHash(string hash)
        {
            return !string.IsNullOrEmpty(hash) && _knownHashes.Contains(hash);
        }

        public void AddHash(string hash)
        {
            if (!string.IsNullOrEmpty(hash))
                _knownHashes.Add(hash);
        }

        public void RemoveHash(string hash)
        {
            if (!string.IsNullOrEmpty(hash))
                _knownHashes.Remove(hash);
        }

        public string ComputeHash(string text)
        {
            byte[] bytes = Encoding.UTF8.GetBytes(text ?? "");
            using (var sha = SHA256.Create())
            {
                byte[] hash = sha.ComputeHash(bytes);
                return BitConverter.ToString(hash).Replace("-", "").Substring(0, 16);
            }
        }

        public string ComputeBlobHash(byte[] data)
        {
            using (var sha = SHA256.Create())
            {
                byte[] hash = sha.ComputeHash(data);
                return BitConverter.ToString(hash).Replace("-", "").Substring(0, 16);
            }
        }

        // ── Self-write helpers ──

        private bool TryWithClipboardRetry(Action writeAction)
        {
            lock (_writeLock)
            {
                _lastSelfWriteTime = DateTime.Now;
                for (int attempt = 0; attempt < 3; attempt++)
                {
                    try
                    {
                        writeAction();
                        _lastSelfWriteTime = DateTime.Now;
                        return true;
                    }
                    catch
                    {
                        if (attempt < 2)
                            System.Threading.Thread.Sleep(15);
                    }
                }
                return false;
            }
        }

        public bool CopyText(string text)
        {
            if (string.IsNullOrEmpty(text)) return false;
            return TryWithClipboardRetry(delegate
            {
                Clipboard.SetText(text);
            });
        }

        public bool CopyRichText(string rtf, string plainText)
        {
            if (string.IsNullOrEmpty(rtf) && string.IsNullOrEmpty(plainText)) return false;
            return TryWithClipboardRetry(delegate
            {
                var data = new DataObject();
                if (!string.IsNullOrEmpty(rtf))
                    data.SetData(DataFormats.Rtf, rtf);
                if (!string.IsNullOrEmpty(plainText))
                    data.SetData(DataFormats.UnicodeText, plainText);
                Clipboard.SetDataObject(data, true);
            });
        }

        public bool CopyHtml(string html, string plainText)
        {
            if (string.IsNullOrEmpty(html) && string.IsNullOrEmpty(plainText)) return false;
            return TryWithClipboardRetry(delegate
            {
                var data = new DataObject();
                if (!string.IsNullOrEmpty(html))
                    data.SetData(DataFormats.Html, html);
                if (!string.IsNullOrEmpty(plainText))
                    data.SetData(DataFormats.UnicodeText, plainText);
                Clipboard.SetDataObject(data, true);
            });
        }

        public bool CopyImage(Image image)
        {
            if (image == null) return false;
            return TryWithClipboardRetry(delegate
            {
                Clipboard.SetImage(image);
            });
        }

        public bool CopyFilePaths(string[] paths)
        {
            if (paths == null || paths.Length == 0) return false;
            return TryWithClipboardRetry(delegate
            {
                var col = new System.Collections.Specialized.StringCollection();
                col.AddRange(paths);
                Clipboard.SetFileDropList(col);
            });
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WM_CLIPBOARDUPDATE)
            {
                OnClipboardUpdate();
            }
            else
            {
                if (WindowMessageReceived != null)
                    WindowMessageReceived(m);
            }
            base.WndProc(ref m);
        }

        private bool IsExcludedApp()
        {
            if (ExcludedApps == null || ExcludedApps.Count == 0) return false;
            try
            {
                IntPtr hWnd = GetForegroundWindow();
                if (hWnd == IntPtr.Zero) return false;
                uint pid;
                GetWindowThreadProcessId(hWnd, out pid);
                using (var proc = Process.GetProcessById((int)pid))
                {
                    string name = proc.ProcessName.ToLowerInvariant() + ".exe";
                    for (int i = 0; i < ExcludedApps.Count; i++)
                    {
                        if (string.Equals(ExcludedApps[i], name, StringComparison.OrdinalIgnoreCase))
                            return true;
                    }
                    return false;
                }
            }
            catch { return false; }
        }

        private void OnClipboardUpdate()
        {
            if (_skipNext)
            {
                _skipNext = false;
                return;
            }

            lock (_writeLock)
            {
                if ((DateTime.Now - _lastSelfWriteTime).TotalMilliseconds < 350)
                    return;
            }

            _lastChangeTime = DateTime.Now;
            _debounceTimer.Stop();
            _debounceTimer.Start();
        }

        private void OnDebounceElapsed(object sender, EventArgs e)
        {
            _debounceTimer.Stop();

            if ((DateTime.Now - _lastChangeTime).TotalMilliseconds < 180)
            {
                _debounceTimer.Start();
                return;
            }

            ProcessClipboard();
        }

        private static Bitmap CloneToIndependentBitmap(Image src)
        {
            if (src == null || src.Width <= 0 || src.Height <= 0) return null;
            try
            {
                var copy = new Bitmap(src.Width, src.Height, PixelFormat.Format32bppArgb);
                using (var g = Graphics.FromImage(copy))
                {
                    g.DrawImage(src, 0, 0, src.Width, src.Height);
                }
                return copy;
            }
            catch
            {
                return null;
            }
        }

        private void ProcessClipboard()
        {
            if (IsExcludedApp()) return;

            string text = null;
            Image image = null;
            string[] files = null;
            string rtf = null;
            string html = null;
            ClipboardFormatFlags formats = ClipboardFormatFlags.None;

            for (int retry = 0; retry < 3; retry++)
            {
                try
                {
                    IDataObject data = Clipboard.GetDataObject();
                    if (data == null) return;

                    try
                    {
                        if (Clipboard.ContainsText())
                        {
                            string t = Clipboard.GetText();
                            if (!string.IsNullOrEmpty(t))
                            {
                                formats |= ClipboardFormatFlags.Text;
                                text = t;
                            }
                        }
                    }
                    catch { }

                    if (CaptureMode != "text_only")
                    {
                        try
                        {
                            if (data.GetDataPresent(DataFormats.Rtf))
                            {
                                string r = data.GetData(DataFormats.Rtf) as string;
                                if (!string.IsNullOrEmpty(r) && r.StartsWith("{\\rtf", StringComparison.Ordinal))
                                {
                                    formats |= ClipboardFormatFlags.RichText;
                                    rtf = r;
                                }
                            }
                        }
                        catch { }

                        try
                        {
                            if (data.GetDataPresent(DataFormats.Html))
                            {
                                string h = data.GetData(DataFormats.Html) as string;
                                if (!string.IsNullOrEmpty(h))
                                {
                                    formats |= ClipboardFormatFlags.Html;
                                    html = h;
                                }
                            }
                        }
                        catch { }

                        if (data.GetDataPresent("PNG") || data.GetDataPresent(DataFormats.Dib) || data.GetDataPresent(DataFormats.Bitmap))
                        {
                            image = ExtractClipboardImage(data);
                            if (image != null)
                                formats |= ClipboardFormatFlags.Image;
                            else
                                formats &= ~ClipboardFormatFlags.Image;
                        }

                        try
                        {
                            var cff = Clipboard.GetFileDropList();
                            if (cff != null && cff.Count > 0)
                            {
                                formats |= ClipboardFormatFlags.FileList;
                                files = new string[cff.Count];
                                cff.CopyTo(files, 0);
                            }
                        }
                        catch { }
                    }
                    break;
                }
                catch (ExternalException)
                {
                    if (retry < 2) System.Threading.Thread.Sleep(15);
                    else return;
                }
                catch
                {
                    return;
                }
            }

            if (formats == ClipboardFormatFlags.None) return;
            if (formats == ClipboardFormatFlags.Text && string.IsNullOrWhiteSpace(text)) return;

            if (ClipboardDataAvailable != null)
                ClipboardDataAvailable(formats, text, image, files, rtf, html, null);
        }

        private static Image ExtractClipboardImage(IDataObject data)
        {
            if (data == null) return null;

            // 1. Prefer native PNG stream (preserves alpha directly from Win10/11 snipping tool & browsers)
            try
            {
                if (data.GetDataPresent("PNG"))
                {
                    var pngStream = data.GetData("PNG") as Stream;
                    if (pngStream != null)
                    {
                        using (pngStream)
                        using (var img = Image.FromStream(pngStream))
                        {
                            var copy = CloneToIndependentBitmap(img);
                            if (copy != null) return copy;
                        }
                    }
                }
            }
            catch { }

            // 2. Try DIB (handles BI_BITFIELDS 12-byte mask + alpha)
            try
            {
                if (data.GetDataPresent(DataFormats.Dib))
                {
                    var dibStream = data.GetData(DataFormats.Dib) as MemoryStream;
                    if (dibStream != null)
                    {
                        Bitmap bmp = DibToBitmap(dibStream.ToArray());
                        if (bmp != null) return bmp;
                    }
                }
            }
            catch { }

            // 3. Try Clipboard.GetImage()
            try
            {
                if (Clipboard.ContainsImage())
                {
                    using (var img = Clipboard.GetImage())
                    {
                        var copy = CloneToIndependentBitmap(img);
                        if (copy != null) return copy;
                    }
                }
            }
            catch { }

            // 4. Fallback DataFormats.Bitmap
            try
            {
                if (data.GetDataPresent(DataFormats.Bitmap))
                {
                    var img = data.GetData(DataFormats.Bitmap) as Image;
                    if (img != null)
                    {
                        var copy = CloneToIndependentBitmap(img);
                        img.Dispose();
                        if (copy != null) return copy;
                    }
                }
            }
            catch { }

            return null;
        }

        /// <summary>
        /// Converts raw DIB bytes (BITMAPINFOHEADER + optional BI_BITFIELDS masks + palette + pixels)
        /// into an independent Bitmap decoupled from any MemoryStream.
        /// </summary>
        public static Bitmap DibToBitmap(byte[] dibData)
        {
            if (dibData == null || dibData.Length < 40) return null;

            try
            {
                int biSize = BitConverter.ToInt32(dibData, 0);
                int width = BitConverter.ToInt32(dibData, 4);
                int height = BitConverter.ToInt32(dibData, 8);
                short bpp = BitConverter.ToInt16(dibData, 14);
                int compression = BitConverter.ToInt32(dibData, 16);

                if (biSize < 40 || width <= 0 || height == 0 || bpp <= 0)
                    return null;

                // BI_BITFIELDS (compression == 3) with standard 40-byte BITMAPINFOHEADER stores 3 DWORD color masks (12 bytes)
                int maskSize = (compression == 3 && biSize == 40) ? 12 : 0;

                int paletteSize = 0;
                if (bpp <= 8)
                {
                    int colorCount = 1 << bpp;
                    int clrUsed = BitConverter.ToInt32(dibData, 32);
                    paletteSize = (clrUsed > 0) ? clrUsed * 4 : colorCount * 4;
                }

                int pixelOffset = biSize + maskSize + paletteSize;
                if (pixelOffset <= 0 || pixelOffset >= dibData.Length) return null;

                int bmpHeaderSize = 14;
                int fileSize = bmpHeaderSize + dibData.Length;

                using (var ms = new MemoryStream(fileSize))
                {
                    ms.WriteByte((byte)'B');
                    ms.WriteByte((byte)'M');
                    ms.Write(BitConverter.GetBytes(fileSize), 0, 4);
                    ms.Write(BitConverter.GetBytes(0), 0, 4);
                    ms.Write(BitConverter.GetBytes(bmpHeaderSize + pixelOffset), 0, 4);
                    ms.Write(dibData, 0, dibData.Length);

                    ms.Position = 0;
                    using (var decoded = new Bitmap(ms))
                    {
                        return CloneToIndependentBitmap(decoded);
                    }
                }
            }
            catch
            {
                return null;
            }
        }

        public void Dispose()
        {
            try
            {
                _debounceTimer.Dispose();
                if (_initialized)
                    RemoveClipboardFormatListener(Handle);
                _initialized = false;
                DestroyHandle();
            }
            catch { }
        }
    }

    // ── HotkeyManager ──

    public class HotkeyManager
    {
        private const int WM_HOTKEY = 0x0312;
        private const int HOTKEY_ID = 9001;

        [DllImport("user32.dll")]
        private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

        [DllImport("user32.dll")]
        private static extern bool UnregisterHotKey(IntPtr hWnd, int id);

        private const uint MOD_ALT = 0x0001;
        private const uint MOD_CONTROL = 0x0002;
        private const uint MOD_SHIFT = 0x0004;
        private const uint MOD_NOREPEAT = 0x4000;

        private IntPtr _windowHandle;
        private int _modifiers;
        private int _key;
        private bool _registered;

        public event Action HotkeyPressed;

        public bool Register(IntPtr hWnd)
        {
            return Configure(hWnd, (int)(MOD_CONTROL | MOD_SHIFT), 0x56);
        }

        public bool Configure(IntPtr hWnd, int modifiers, int key)
        {
            Unregister(hWnd);
            _windowHandle = hWnd;
            _modifiers = modifiers & (int)(MOD_ALT | MOD_CONTROL | MOD_SHIFT);
            _key = key;

            if (hWnd == IntPtr.Zero || key <= 0 || key > 255 || _modifiers == 0)
                return true;

            _registered = RegisterHotKey(hWnd, HOTKEY_ID,
                (uint)_modifiers | MOD_NOREPEAT, (uint)key);
            return _registered;
        }

        public static bool TryCapture(Keys keyData, out int modifiers, out int key)
        {
            Keys code = keyData & Keys.KeyCode;
            modifiers = 0;
            key = 0;
            if (code == Keys.ControlKey || code == Keys.ShiftKey || code == Keys.Menu
                || code == Keys.LWin || code == Keys.RWin)
                return false;

            if ((keyData & Keys.Control) != 0) modifiers |= (int)MOD_CONTROL;
            if ((keyData & Keys.Alt) != 0) modifiers |= (int)MOD_ALT;
            if ((keyData & Keys.Shift) != 0) modifiers |= (int)MOD_SHIFT;

            if ((modifiers & (int)(MOD_CONTROL | MOD_ALT)) == 0) return false;

            int vk = (int)code;
            if (vk <= 0 || vk > 255) return false;
            key = vk;
            return true;
        }

        public static string FormatHotkey(int modifiers, int key)
        {
            if (key <= 0 || modifiers == 0) return "无";
            var parts = new List<string>();
            if ((modifiers & (int)MOD_CONTROL) != 0) parts.Add("Ctrl");
            if ((modifiers & (int)MOD_ALT) != 0) parts.Add("Alt");
            if ((modifiers & (int)MOD_SHIFT) != 0) parts.Add("Shift");
            parts.Add(KeyName(key));
            return string.Join(" + ", parts.ToArray());
        }

        private static string KeyName(int key)
        {
            if (key >= 0x70 && key <= 0x87) return "F" + (key - 0x6F);
            if (key >= 0x41 && key <= 0x5A) return ((char)key).ToString();
            if (key >= 0x30 && key <= 0x39) return ((char)key).ToString();
            switch ((Keys)key)
            {
                case Keys.Space: return "Space";
                case Keys.Enter: return "Enter";
                case Keys.Tab: return "Tab";
                case Keys.Home: return "Home";
                case Keys.End: return "End";
                case Keys.PageUp: return "PageUp";
                case Keys.PageDown: return "PageDown";
                case Keys.Insert: return "Insert";
                case Keys.Delete: return "Delete";
                case Keys.Up: return "↑";
                case Keys.Down: return "↓";
                case Keys.Left: return "←";
                case Keys.Right: return "→";
                default: return "0x" + key.ToString("X2");
            }
        }

        public void Unregister(IntPtr hWnd)
        {
            IntPtr target = _windowHandle != IntPtr.Zero ? _windowHandle : hWnd;
            if (_registered && target != IntPtr.Zero)
                UnregisterHotKey(target, HOTKEY_ID);
            _registered = false;
        }

        public bool HandleMessage(ref Message m)
        {
            if (m.Msg == WM_HOTKEY && (int)m.WParam == HOTKEY_ID)
            {
                if (HotkeyPressed != null)
                    HotkeyPressed();
                return true;
            }
            return false;
        }
    }

    // ── PasteHelper (64-bit safe SendInput auto-paste) ──

    internal static class PasteHelper
    {
        private const uint INPUT_KEYBOARD = 1;
        private const uint KEYEVENTF_KEYUP = 0x0002;
        private const ushort VK_SHIFT = 0x10;
        private const ushort VK_CONTROL = 0x11;
        private const ushort VK_MENU = 0x12;
        private const ushort VK_LSHIFT = 0xA0;
        private const ushort VK_RSHIFT = 0xA1;
        private const ushort VK_V = 0x56;

        [StructLayout(LayoutKind.Sequential)]
        private struct MOUSEINPUT
        {
            public int dx;
            public int dy;
            public uint mouseData;
            public uint dwFlags;
            public uint time;
            public IntPtr dwExtraInfo;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct KEYBDINPUT
        {
            public ushort wVk;
            public ushort wScan;
            public uint dwFlags;
            public uint time;
            public IntPtr dwExtraInfo;
        }

        [StructLayout(LayoutKind.Explicit)]
        private struct INPUTUNION
        {
            [FieldOffset(0)] public MOUSEINPUT mi;
            [FieldOffset(0)] public KEYBDINPUT ki;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct INPUT
        {
            public uint type;
            public INPUTUNION u;
        }

        [DllImport("user32.dll")]
        private static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll")]
        private static extern bool SetForegroundWindow(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern bool IsWindow(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern short GetAsyncKeyState(int vKey);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern uint SendInput(uint nInputs, INPUT[] pInputs, int cbSize);

        public static IntPtr GetCurrentForegroundWindow()
        {
            try { return GetForegroundWindow(); }
            catch { return IntPtr.Zero; }
        }

        public static void PasteToWindow(IntPtr targetHwnd)
        {
            if (targetHwnd != IntPtr.Zero && IsWindow(targetHwnd))
            {
                try { SetForegroundWindow(targetHwnd); }
                catch { }
            }

            var timer = new Timer { Interval = 55 };
            timer.Tick += delegate
            {
                timer.Stop();
                timer.Dispose();
                SendCtrlV();
            };
            timer.Start();
        }

        private static INPUT KeyInput(ushort vk, uint flags)
        {
            var inp = new INPUT();
            inp.type = INPUT_KEYBOARD;
            inp.u.ki.wVk = vk;
            inp.u.ki.wScan = 0;
            inp.u.ki.dwFlags = flags;
            inp.u.ki.time = 0;
            inp.u.ki.dwExtraInfo = IntPtr.Zero;
            return inp;
        }

        private static void SendCtrlV()
        {
            try
            {
                var list = new List<INPUT>();

                // Release modifier keys if physically held (e.g. Shift+Click or Ctrl+1)
                ushort[] modifiers = new ushort[] { VK_SHIFT, VK_LSHIFT, VK_RSHIFT, VK_MENU, VK_CONTROL };
                for (int i = 0; i < modifiers.Length; i++)
                {
                    if ((GetAsyncKeyState(modifiers[i]) & 0x8000) != 0)
                        list.Add(KeyInput(modifiers[i], KEYEVENTF_KEYUP));
                }

                list.Add(KeyInput(VK_CONTROL, 0));
                list.Add(KeyInput(VK_V, 0));
                list.Add(KeyInput(VK_V, KEYEVENTF_KEYUP));
                list.Add(KeyInput(VK_CONTROL, KEYEVENTF_KEYUP));

                INPUT[] arr = list.ToArray();
                SendInput((uint)arr.Length, arr, Marshal.SizeOf(typeof(INPUT)));
            }
            catch { }
        }
    }
}
