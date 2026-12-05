using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace ClipLite
{
    public class ClipLiteSettings
    {
        public const int MinEntriesLimit = 50;
        public const int MaxEntriesLimit = 5000;
        public const long MinTotalSizeBytes = 10L * 1024 * 1024;
        public const long MaxTotalSizeBytes = 500L * 1024 * 1024;

        public List<string> ExcludedApps { get; set; }
        public bool ShowFileDetails { get; set; }
        public bool AutoStart { get; set; }
        public string CaptureMode { get; set; }
        public bool EnableEncryption { get; set; }
        public string EncryptionKey { get; set; }   // Base64, empty = auto-gen on enable
        public int MaxEntries { get; set; }
        public long MaxTotalSize { get; set; }
        public int Version { get; set; }

        // Win32 modifier mask (Alt=1, Ctrl=2, Shift=4) and virtual-key code.
        // Zero in either field disables the global hotkey.
        public int HotkeyModifiers { get; set; }
        public int HotkeyKey { get; set; }
        public bool ShowCopyToast { get; set; }
        public string ToastPosition { get; set; }   // "cursor" | "bottom"
        public string ThemeMode { get; set; }       // "system" | "light" | "dark"
        public string ClickBehavior { get; set; }   // "paste" | "copy"
        public string WindowSizeMode { get; set; }  // "auto" | "compact" | "normal" | "large" | "custom"
        public int CustomWidth { get; set; }
        public int CustomHeight { get; set; }

        private static readonly string _settingsPath = Path.Combine(
            Path.GetDirectoryName(typeof(Program).Assembly.Location),
            "cliplite_settings.json"
        );

        public ClipLiteSettings()
        {
            ExcludedApps = new List<string>();
            ShowFileDetails = true;
            AutoStart = true;
            CaptureMode = "full";
            EnableEncryption = false;
            EncryptionKey = "";
            MaxEntries = 500;
            MaxTotalSize = 50L * 1024 * 1024;
            HotkeyModifiers = 2 | 4; // Ctrl + Shift
            HotkeyKey = 0x56;        // V
            ShowCopyToast = true;
            ToastPosition = "cursor";
            ThemeMode = "system";
            ClickBehavior = "paste";
            WindowSizeMode = "auto";
            CustomWidth = 0;
            CustomHeight = 0;
            Version = 4;
        }

        public static int ClampMaxEntries(int value)
        {
            if (value <= 0) return 500;
            if (value < MinEntriesLimit) return MinEntriesLimit;
            if (value > MaxEntriesLimit) return MaxEntriesLimit;
            return value;
        }

        public static long ClampMaxTotalSize(long value)
        {
            if (value <= 0) return 50L * 1024 * 1024;
            if (value < MinTotalSizeBytes) return MinTotalSizeBytes;
            if (value > MaxTotalSizeBytes) return MaxTotalSizeBytes;
            return value;
        }

        public static string NormalizeThemeMode(string mode)
        {
            if (string.Equals(mode, "light", StringComparison.OrdinalIgnoreCase)) return "light";
            if (string.Equals(mode, "dark", StringComparison.OrdinalIgnoreCase)) return "dark";
            return "system";
        }

        public static string NormalizeClickBehavior(string behavior)
        {
            if (string.Equals(behavior, "copy", StringComparison.OrdinalIgnoreCase)) return "copy";
            return "paste";
        }

        public static string NormalizeWindowSizeMode(string mode)
        {
            if (string.Equals(mode, "compact", StringComparison.OrdinalIgnoreCase)) return "compact";
            if (string.Equals(mode, "normal", StringComparison.OrdinalIgnoreCase)) return "normal";
            if (string.Equals(mode, "large", StringComparison.OrdinalIgnoreCase)) return "large";
            if (string.Equals(mode, "custom", StringComparison.OrdinalIgnoreCase)) return "custom";
            return "auto";
        }

        /// <summary>SettingsForm edits a copy so cancel is side-effect free and
        /// Program can compare the previous encryption/hotkey values on save.</summary>
        public ClipLiteSettings Clone()
        {
            return new ClipLiteSettings
            {
                ExcludedApps = new List<string>(ExcludedApps ?? new List<string>()),
                ShowFileDetails = ShowFileDetails,
                AutoStart = AutoStart,
                CaptureMode = CaptureMode,
                EnableEncryption = EnableEncryption,
                EncryptionKey = EncryptionKey,
                MaxEntries = MaxEntries,
                MaxTotalSize = MaxTotalSize,
                Version = Version,
                HotkeyModifiers = HotkeyModifiers,
                HotkeyKey = HotkeyKey,
                ShowCopyToast = ShowCopyToast,
                ToastPosition = ToastPosition,
                ThemeMode = ThemeMode,
                ClickBehavior = ClickBehavior,
                WindowSizeMode = WindowSizeMode,
                CustomWidth = CustomWidth,
                CustomHeight = CustomHeight
            };
        }

        public static ClipLiteSettings Load()
        {
            try
            {
                if (!File.Exists(_settingsPath))
                    return new ClipLiteSettings();
                string json = File.ReadAllText(_settingsPath, Encoding.UTF8);
                return Deserialize(json);
            }
            catch
            {
                return new ClipLiteSettings();
            }
        }

        public void Save()
        {
            try
            {
                string json = Serialize();
                File.WriteAllText(_settingsPath, json, Encoding.UTF8);
            }
            catch { }
        }

        public string EnsureEncryptionKey()
        {
            if (string.IsNullOrEmpty(EncryptionKey))
            {
                using (var aes = Aes.Create())
                {
                    aes.KeySize = 256;
                    aes.GenerateKey();
                    EncryptionKey = Convert.ToBase64String(aes.Key);
                }
                Save();
            }
            return EncryptionKey;
        }

        private string Serialize()
        {
            var sb = new StringBuilder();
            sb.Append("{");
            sb.Append("\"version\":").Append(Version);
            sb.Append(",\"maxEntries\":").Append(ClampMaxEntries(MaxEntries));
            sb.Append(",\"maxTotalSize\":").Append(ClampMaxTotalSize(MaxTotalSize));
            sb.Append(",\"showFileDetails\":").Append(ShowFileDetails ? "true" : "false");
            sb.Append(",\"autoStart\":").Append(AutoStart ? "true" : "false");
            sb.Append(",\"captureMode\":\"").Append(SafeStorage.JsonEscape(CaptureMode ?? "full")).Append("\"");
            sb.Append(",\"enableEncryption\":").Append(EnableEncryption ? "true" : "false");
            sb.Append(",\"encryptionKey\":\"").Append(SafeStorage.JsonEscape(EncryptionKey ?? "")).Append("\"");
            sb.Append(",\"hotkeyModifiers\":").Append(HotkeyModifiers);
            sb.Append(",\"hotkeyKey\":").Append(HotkeyKey);
            sb.Append(",\"showCopyToast\":").Append(ShowCopyToast ? "true" : "false");
            sb.Append(",\"toastPosition\":\"").Append(SafeStorage.JsonEscape(ToastPosition ?? "cursor")).Append("\"");
            sb.Append(",\"themeMode\":\"").Append(SafeStorage.JsonEscape(NormalizeThemeMode(ThemeMode))).Append("\"");
            sb.Append(",\"clickBehavior\":\"").Append(SafeStorage.JsonEscape(NormalizeClickBehavior(ClickBehavior))).Append("\"");
            sb.Append(",\"windowSizeMode\":\"").Append(SafeStorage.JsonEscape(NormalizeWindowSizeMode(WindowSizeMode))).Append("\"");
            sb.Append(",\"customWidth\":").Append(CustomWidth);
            sb.Append(",\"customHeight\":").Append(CustomHeight);
            sb.Append(",\"excludedApps\":[");
            for (int i = 0; i < ExcludedApps.Count; i++)
            {
                if (i > 0) sb.Append(",");
                sb.Append("\"").Append(SafeStorage.JsonEscape(ExcludedApps[i])).Append("\"");
            }
            sb.Append("]");
            sb.Append("}");
            return sb.ToString();
        }

        private static ClipLiteSettings Deserialize(string json)
        {
            var s = new ClipLiteSettings();
            s.MaxEntries = ClampMaxEntries((int)SafeStorage.ExtractLong(json, "maxEntries"));
            s.MaxTotalSize = ClampMaxTotalSize(SafeStorage.ExtractLong(json, "maxTotalSize"));

            s.Version = (int)SafeStorage.ExtractLong(json, "version");
            if (s.Version <= 0) s.Version = 4;

            string showFileRaw = SafeStorage.ExtractRaw(json, "showFileDetails");
            s.ShowFileDetails = (showFileRaw == null) ? true : showFileRaw == "true";

            // Older settings files have no autoStart key at all; keep the historical
            // default (enabled) for those, but honour an explicit "false".
            string autoStartRaw = SafeStorage.ExtractRaw(json, "autoStart");
            s.AutoStart = (autoStartRaw == null) ? true : autoStartRaw == "true";

            string capMode = SafeStorage.ExtractStr(json, "captureMode");
            s.CaptureMode = (capMode == "text_only") ? "text_only" : "full";

            s.EnableEncryption = SafeStorage.ExtractRaw(json, "enableEncryption") == "true";
            s.EncryptionKey = SafeStorage.ExtractStr(json, "encryptionKey") ?? "";

            string hotkeyModifiersRaw = SafeStorage.ExtractRaw(json, "hotkeyModifiers");
            if (hotkeyModifiersRaw != null)
                s.HotkeyModifiers = (int)SafeStorage.ExtractLong(json, "hotkeyModifiers");
            string hotkeyKeyRaw = SafeStorage.ExtractRaw(json, "hotkeyKey");
            if (hotkeyKeyRaw != null)
                s.HotkeyKey = (int)SafeStorage.ExtractLong(json, "hotkeyKey");
            s.HotkeyModifiers &= 1 | 2 | 4;
            if (s.HotkeyModifiers == 0 || s.HotkeyKey <= 0 || s.HotkeyKey > 255
                || (s.HotkeyModifiers & (1 | 2)) == 0)
            {
                // Shift-only is rejected by the capture UI; keep hand-edited files consistent.
                s.HotkeyModifiers = 0;
                s.HotkeyKey = 0;
            }

            string showToastRaw = SafeStorage.ExtractRaw(json, "showCopyToast");
            s.ShowCopyToast = (showToastRaw == null) ? true : showToastRaw != "false";

            s.ToastPosition = SafeStorage.ExtractStr(json, "toastPosition");
            if (s.ToastPosition != "bottom") s.ToastPosition = "cursor";

            s.ThemeMode = NormalizeThemeMode(SafeStorage.ExtractStr(json, "themeMode"));
            s.ClickBehavior = NormalizeClickBehavior(SafeStorage.ExtractStr(json, "clickBehavior"));
            s.WindowSizeMode = NormalizeWindowSizeMode(SafeStorage.ExtractStr(json, "windowSizeMode"));
            s.CustomWidth = (int)SafeStorage.ExtractLong(json, "customWidth");
            s.CustomHeight = (int)SafeStorage.ExtractLong(json, "customHeight");
            if (s.CustomWidth < 0) s.CustomWidth = 0;
            if (s.CustomHeight < 0) s.CustomHeight = 0;

            // Parse excluded apps array
            string appsRaw = SafeStorage.ExtractRaw(json, "excludedApps");
            if (!string.IsNullOrEmpty(appsRaw) && appsRaw.StartsWith("["))
            {
                string inner = appsRaw.Substring(1, appsRaw.Length - 2);
                int start = -1;
                for (int i = 0; i < inner.Length; i++)
                {
                    if (inner[i] == '"')
                    {
                        if (start == -1) start = i + 1;
                        else
                        {
                            s.ExcludedApps.Add(inner.Substring(start, i - start));
                            start = -1;
                        }
                    }
                }
            }
            return s;
        }
    }
}
