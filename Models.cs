using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace ClipLite
{
    [Flags]
    public enum ClipboardFormatFlags
    {
        None = 0,
        Text = 1,
        RichText = 2,
        Html = 4,
        Image = 8,
        FileList = 16,
        Audio = 32,
        Vector = 64
    }

    public class ClipboardEntry
    {
        // Core fields (always present)
        public string Id { get; set; }           // SHA256-16 hex or GUID
        public string Type { get; set; }         // "text" | "image" | "filelist" | "richtext" | "html"
        public string Text { get; set; }         // Plain text fallback
        public DateTime Timestamp { get; set; }
        public bool IsPinned { get; set; }
        public long Size { get; set; }           // Storage / file bytes occupied

        // Image specifics
        public string ImageFile { get; set; }    // "{hash}.png" or "{hash}.jpg" in assets/
        public int ImageWidth { get; set; }
        public int ImageHeight { get; set; }

        // File list specifics (paths joined with \0)
        public string FilePathsRaw { get; set; } // \0-separated

        // Rich Text
        public string RtfData { get; set; }      // Inline if <= 16KB
        public string RtfFile { get; set; }      // Asset file if > 16KB
        public string RtfPreview { get; set; }   // Plain text extracted

        // HTML
        public string HtmlData { get; set; }     // Full CF_HTML with format header
        public string HtmlFile { get; set; }
        public string AudioFile { get; set; }

        public ClipboardEntry()
        {
            Id = Guid.NewGuid().ToString("N");
            Timestamp = DateTime.Now;
            Type = "text";
        }

        public static bool ShowFileDetails { get; set; }

        public string[] GetFilePaths()
        {
            if (string.IsNullOrEmpty(FilePathsRaw)) return new string[0];
            return FilePathsRaw.Split(new char[] { '\0' }, StringSplitOptions.RemoveEmptyEntries);
        }

        public void SetFilePaths(string[] paths)
        {
            if (paths == null || paths.Length == 0)
                FilePathsRaw = null;
            else
                FilePathsRaw = string.Join("\0", paths);
        }

        private static string CleanSingleLine(string input, int maxLen)
        {
            if (string.IsNullOrEmpty(input)) return "";
            var sb = new StringBuilder(Math.Min(input.Length, maxLen + 8));
            bool prevSpace = false;
            for (int i = 0; i < input.Length; i++)
            {
                char c = input[i];
                if (c == '\r' || c == '\n' || c == '\t' || c == ' ')
                {
                    if (!prevSpace && sb.Length > 0)
                    {
                        sb.Append(' ');
                        prevSpace = true;
                    }
                }
                else
                {
                    sb.Append(c);
                    prevSpace = false;
                }
                if (sb.Length >= maxLen) break;
            }
            string res = sb.ToString().Trim();
            if (input.Length > maxLen && res.Length >= maxLen - 1)
                return res + "…";
            return res;
        }

        private static string GetFileDisplayName(string path)
        {
            if (string.IsNullOrEmpty(path)) return "";
            string trimmed = path.TrimEnd('\\', '/');
            if (trimmed.Length == 0) return path;
            string name = Path.GetFileName(trimmed);
            return string.IsNullOrEmpty(name) ? trimmed : name;
        }

        public string FileExtBadge
        {
            get
            {
                var paths = GetFilePaths();
                if (paths.Length == 0) return "FILE";
                string first = paths[0].TrimEnd('\\', '/');
                string ext = "";
                try { ext = Path.GetExtension(first); }
                catch { ext = ""; }

                if (string.IsNullOrEmpty(ext))
                {
                    if (paths[0].EndsWith("\\") || paths[0].EndsWith("/"))
                        return "DIR";
                    return "FILE";
                }
                string clean = ext.TrimStart('.').ToUpperInvariant();
                if (clean.Length > 4) clean = clean.Substring(0, 4);
                return clean.Length == 0 ? "FILE" : clean;
            }
        }

        public string CleanTitle
        {
            get
            {
                switch (Type)
                {
                    case "image":
                        return ImageWidth > 0 && ImageHeight > 0
                            ? (ImageWidth + " × " + ImageHeight + " · 图片截图")
                            : "图片截图";

                    case "filelist":
                        var paths = GetFilePaths();
                        if (paths.Length == 0) return "未知文件";
                        string first = GetFileDisplayName(paths[0]);
                        return paths.Length > 1
                            ? (first + " 等 " + paths.Length + " 个文件")
                            : first;

                    case "richtext":
                        string rtfText = !string.IsNullOrEmpty(RtfPreview) ? RtfPreview : Text;
                        string cleanRtf = CleanSingleLine(rtfText, 300);
                        return cleanRtf.Length > 0 ? cleanRtf : "富文本内容";

                    case "html":
                        string cleanHtml = CleanSingleLine(Text, 300);
                        return cleanHtml.Length > 0 ? cleanHtml : "HTML 富文本";

                    default:
                        string cleanText = CleanSingleLine(Text, 300);
                        return cleanText.Length > 0 ? cleanText : "（空白文本）";
                }
            }
        }

        public string MetaSubtitle
        {
            get
            {
                switch (Type)
                {
                    case "image":
                        string imgExt = "PNG";
                        if (!string.IsNullOrEmpty(ImageFile))
                        {
                            string e = Path.GetExtension(ImageFile).TrimStart('.').ToUpperInvariant();
                            if (!string.IsNullOrEmpty(e)) imgExt = e;
                        }
                        return Size > 0
                            ? (imgExt + " · " + FormatBytes(Size))
                            : (imgExt + " 图片");

                    case "filelist":
                        var paths = GetFilePaths();
                        if (paths.Length == 0) return "文件路径";
                        string dir = "";
                        try { dir = Path.GetDirectoryName(paths[0].TrimEnd('\\', '/')); }
                        catch { dir = ""; }
                        if (ShowFileDetails)
                        {
                            var parts = new List<string>();
                            parts.Add(FileExtBadge + " 文件");
                            if (Size > 0) parts.Add(FormatBytes(Size));
                            if (!string.IsNullOrEmpty(dir)) parts.Add(dir);
                            return string.Join(" · ", parts.ToArray());
                        }
                        return paths.Length > 1
                            ? ("共 " + paths.Length + " 个项目" + (string.IsNullOrEmpty(dir) ? "" : " · " + dir))
                            : (string.IsNullOrEmpty(dir) ? "文件路径" : dir);

                    case "richtext":
                    case "html":
                        string fmt = Type == "html" ? "HTML 富文本" : "RTF 富文本";
                        return Size > 0
                            ? (fmt + " · " + FormatBytes(Size) + " · 保留原格式")
                            : (fmt + " · 保留原格式");

                    default:
                        int len = (Text ?? "").Length;
                        return len + " 字";
                }
            }
        }

        public string PreviewText
        {
            get
            {
                if (!string.IsNullOrEmpty(Text))
                {
                    string s = CleanSingleLine(Text, 100);
                    return s;
                }
                switch (Type)
                {
                    case "image":
                        return CleanTitle;
                    case "filelist":
                        return CleanTitle;
                    case "richtext":
                        return CleanTitle;
                    case "audio":
                        return "[音频]";
                    case "html":
                        return CleanTitle;
                    default:
                        return "";
                }
            }
        }

        public string TypeDisplay
        {
            get
            {
                switch (Type)
                {
                    case "text": return "文本";
                    case "image": return "图片";
                    case "filelist": return "文件";
                    case "richtext": return "富文本";
                    case "audio": return "音频";
                    case "html": return "HTML";
                    default: return "未知";
                }
            }
        }

        public string TimeDisplay
        {
            get
            {
                var diff = DateTime.Now - Timestamp;
                if (diff.TotalMinutes < 1) return "刚刚";
                if (diff.TotalHours < 1) return ((int)diff.TotalMinutes).ToString() + " 分钟前";
                if (diff.TotalDays < 1) return ((int)diff.TotalHours).ToString() + " 小时前";
                return Timestamp.ToString("MM/dd HH:mm");
            }
        }

        public static string FormatBytes(long bytes)
        {
            if (bytes < 1024) return bytes + " B";
            if (bytes < 1024 * 1024) return Math.Round(bytes / 1024.0, 1) + " KB";
            return Math.Round(bytes / (1024.0 * 1024.0), 1) + " MB";
        }

        public static string ComputeSha1(string text)
        {
            if (string.IsNullOrEmpty(text)) return "";
            byte[] bytes = Encoding.UTF8.GetBytes(text);
            using (var sha = SHA1.Create())
            {
                byte[] hash = sha.ComputeHash(bytes);
                return BitConverter.ToString(hash).Replace("-", "").ToLower().Substring(0, 40);
            }
        }

        public static string ComputeSha1(byte[] data)
        {
            using (var sha = SHA1.Create())
            {
                byte[] hash = sha.ComputeHash(data);
                return BitConverter.ToString(hash).Replace("-", "").ToLower().Substring(0, 40);
            }
        }
    }

    // ──────────────────────────────────────────────────────────
    //  SafeStorage — JSON Lines format with atomic writes,
    //  rolling backups, asset dedup, and V1 migration
    // ──────────────────────────────────────────────────────────

    public class SafeStorage
    {
        public const int MaxEntries = 500;
        public const long MaxTotalSize = 50L * 1024 * 1024;    // 50 MB
        public const long MaxFileSize = 5L * 1024 * 1024;      // 5 MB per asset
        public const int InlineThreshold = 16 * 1024;          // 16 KB inline
        public const int MaxBackups = 3;

        private readonly string _exeDir;
        private readonly string _dataDir;
        private readonly string _assetsDir;
        private readonly string _indexFile;

        public SafeStorage()
        {
            _exeDir = Path.GetDirectoryName(typeof(Program).Assembly.Location);
            _dataDir = Path.Combine(_exeDir, "cliplite_data");
            _assetsDir = Path.Combine(_dataDir, "assets");
            _indexFile = Path.Combine(_dataDir, "index.jsonl");

            Directory.CreateDirectory(_assetsDir);
        }

        public SafeStorage(string customDataDir)
        {
            _dataDir = customDataDir;
            _exeDir = Path.GetDirectoryName(customDataDir) ?? customDataDir;
            _assetsDir = Path.Combine(_dataDir, "assets");
            _indexFile = Path.Combine(_dataDir, "index.jsonl");

            Directory.CreateDirectory(_assetsDir);
        }

        public string DataDir { get { return _dataDir; } }
        public string AssetsDir { get { return _assetsDir; } }
        public string EncryptionKey { get; set; }

        /// <summary>Set when the on-disk history exists but could not be decoded (lost key / corrupt file).
        /// While true, Save() is a no-op so a failed load can never overwrite recoverable data.</summary>
        public bool BlockWrites { get; set; }
        public bool LastLoadFailed { get; private set; }
        public bool LastLoadWasEncrypted { get; private set; }

        private string _lastSavedFingerprint;

        // ── Load ──

        public List<ClipboardEntry> Load()
        {
            LastLoadFailed = false;
            LastLoadWasEncrypted = false;

            for (int attempt = 0; attempt <= MaxBackups; attempt++)
            {
                string path = (attempt == 0) ? _indexFile : IndexBakPath(attempt);
                if (!File.Exists(path)) continue;

                try
                {
                    byte[] raw = File.ReadAllBytes(path);

                    if (IsEncryptedBlob(raw))
                    {
                        LastLoadWasEncrypted = true;
                        if (string.IsNullOrEmpty(EncryptionKey))
                        {
                            LastLoadFailed = true;
                            continue;
                        }

                        byte[] plain = DecryptBytes(raw);
                        if (plain == null)
                        {
                            LastLoadFailed = true;
                            continue;
                        }
                        raw = plain;
                    }

                    string json = Encoding.UTF8.GetString(raw);
                    var entries = DeserializeLines(json);

                    if (entries.Count > 0 || json.Trim().Length == 0)
                    {
                        _lastSavedFingerprint = ComputeFingerprint(json);
                        return entries;
                    }
                }
                catch
                {
                    continue;
                }
            }

            return new List<ClipboardEntry>();
        }

        // ── Save (full rewrite, atomic) ──

        public void Save(List<ClipboardEntry> entries)
        {
            if (BlockWrites) return;

            try
            {
                Directory.CreateDirectory(_assetsDir);
                string json = SerializeLines(entries);
                string fingerprint = ComputeFingerprint(json);
                if (fingerprint == _lastSavedFingerprint && File.Exists(_indexFile))
                    return;

                string tmpPath = _indexFile + ".tmp";
                byte[] saveData = EncryptBytes(Encoding.UTF8.GetBytes(json));
                File.WriteAllBytes(tmpPath, saveData);

                RollBackups();

                if (File.Exists(_indexFile)) File.Delete(_indexFile);
                File.Move(tmpPath, _indexFile);

                _lastSavedFingerprint = fingerprint;
            }
            catch
            {
                // Disk failures must not take the clipboard listener down.
            }
        }

        private string ComputeFingerprint(string json)
        {
            return ClipboardEntry.ComputeSha1(json)
                + "|" + (string.IsNullOrEmpty(EncryptionKey) ? "plain" : "enc");
        }

        private void RollBackups()
        {
            for (int i = MaxBackups - 1; i >= 0; i--)
            {
                string srcPath = (i == 0) ? _indexFile : IndexBakPath(i);
                string bakPath = IndexBakPath(i + 1);
                if (!File.Exists(srcPath)) continue;

                try
                {
                    if (File.Exists(bakPath)) File.Delete(bakPath);
                    File.Move(srcPath, bakPath);
                }
                catch { }
            }
        }

        public void ClearAll()
        {
            BlockWrites = false;
            LastLoadFailed = false;
            LastLoadWasEncrypted = false;
            _lastSavedFingerprint = null;

            try { if (File.Exists(_indexFile)) File.Delete(_indexFile); } catch { }
            for (int i = 1; i <= MaxBackups; i++)
            {
                try { if (File.Exists(IndexBakPath(i))) File.Delete(IndexBakPath(i)); } catch { }
            }
            try
            {
                if (Directory.Exists(_assetsDir))
                {
                    foreach (string f in Directory.GetFiles(_assetsDir))
                    {
                        try { File.Delete(f); } catch { }
                    }
                }
            }
            catch { }
        }

        // ── Asset management ──

        public string SaveAsset(string hash, byte[] data, string extension)
        {
            if (data == null || data.Length > MaxFileSize) return null;
            Directory.CreateDirectory(_assetsDir);
            string filename = hash + extension;
            string path = Path.Combine(_assetsDir, filename);
            if (!File.Exists(path))
                File.WriteAllBytes(path, data);
            return filename;
        }

        public byte[] LoadAsset(string filename)
        {
            if (string.IsNullOrEmpty(filename)) return null;
            string path = Path.Combine(_assetsDir, filename);
            if (!File.Exists(path)) return null;
            return File.ReadAllBytes(path);
        }

        public string LoadRtfData(ClipboardEntry entry)
        {
            if (entry == null) return null;
            if (!string.IsNullOrEmpty(entry.RtfData)) return entry.RtfData;
            if (!string.IsNullOrEmpty(entry.RtfFile))
            {
                byte[] bytes = LoadAsset(entry.RtfFile);
                if (bytes != null) return Encoding.UTF8.GetString(bytes);
            }
            return null;
        }

        public string LoadHtmlData(ClipboardEntry entry)
        {
            if (entry == null) return null;
            if (!string.IsNullOrEmpty(entry.HtmlData)) return entry.HtmlData;
            if (!string.IsNullOrEmpty(entry.HtmlFile))
            {
                byte[] bytes = LoadAsset(entry.HtmlFile);
                if (bytes != null) return Encoding.UTF8.GetString(bytes);
            }
            return null;
        }

        public void DeleteAsset(string filename)
        {
            if (string.IsNullOrEmpty(filename)) return;
            string path = Path.Combine(_assetsDir, filename);
            try { if (File.Exists(path)) File.Delete(path); } catch { }
        }

        // ── Orphan cleanup ──

        public void CleanupOrphans(List<ClipboardEntry> entries)
        {
            var referenced = new HashSet<string>();
            foreach (var e in entries)
            {
                if (!string.IsNullOrEmpty(e.ImageFile)) referenced.Add(e.ImageFile);
                if (!string.IsNullOrEmpty(e.HtmlFile)) referenced.Add(e.HtmlFile);
                if (!string.IsNullOrEmpty(e.RtfFile)) referenced.Add(e.RtfFile);
                if (!string.IsNullOrEmpty(e.AudioFile)) referenced.Add(e.AudioFile);
            }
            if (Directory.Exists(_assetsDir))
            {
                foreach (string f in Directory.GetFiles(_assetsDir))
                {
                    string name = Path.GetFileName(f);
                    if (!referenced.Contains(name))
                    {
                        try { File.Delete(f); } catch { }
                    }
                }
            }
        }

        // ── V1 -> V2 migration ──

        public bool HasV1Data()
        {
            return File.Exists(Path.Combine(_exeDir, "cliplite_history.json"));
        }

        public List<ClipboardEntry> MigrateFromV1()
        {
            string v1Path = Path.Combine(_exeDir, "cliplite_history.json");
            if (!File.Exists(v1Path)) return null;

            try
            {
                string bak = v1Path + ".v1.bak";
                File.Copy(v1Path, bak, overwrite: true);

                var oldStorage = new JsonStorage(v1Path);
                var entries = oldStorage.Load();

                foreach (var e in entries)
                {
                    e.Type = "text";
                    if (string.IsNullOrEmpty(e.Id))
                        e.Id = Guid.NewGuid().ToString("N");
                    e.Size = Encoding.UTF8.GetByteCount(e.Text ?? "");
                }

                Save(entries);
                File.Move(v1Path, v1Path + ".migrated");
                return entries;
            }
            catch
            {
                return null;
            }
        }

        // ── Total storage size ──

        public long GetTotalSize()
        {
            long size = 0;
            if (Directory.Exists(_assetsDir))
            {
                foreach (string f in Directory.GetFiles(_assetsDir))
                {
                    try { size += new FileInfo(f).Length; } catch { }
                }
            }
            if (File.Exists(_indexFile))
            {
                try { size += new FileInfo(_indexFile).Length; } catch { }
            }
            return size;
        }

        // ── JSON Lines serialize ──

        private static string SerializeLines(List<ClipboardEntry> entries)
        {
            var sb = new StringBuilder();
            foreach (var e in entries)
            {
                sb.AppendLine(SerializeEntry(e));
            }
            return sb.ToString();
        }

        internal static string SerializeEntry(ClipboardEntry e)
        {
            var sb = new StringBuilder();
            sb.Append("{\"id\":\"").Append(JsonEscape(e.Id ?? "")).Append("\"");
            sb.Append(",\"type\":\"").Append(JsonEscape(e.Type ?? "text")).Append("\"");
            sb.Append(",\"text\":\"").Append(JsonEscape(e.Text ?? "")).Append("\"");
            sb.Append(",\"time\":\"").Append(e.Timestamp.ToString("O")).Append("\"");
            sb.Append(",\"pinned\":").Append(e.IsPinned ? "true" : "false");
            sb.Append(",\"size\":").Append(e.Size);

            if (!string.IsNullOrEmpty(e.ImageFile))
                sb.Append(",\"imageFile\":\"").Append(JsonEscape(e.ImageFile)).Append("\"");
            if (e.ImageWidth > 0)
                sb.Append(",\"imageWidth\":").Append(e.ImageWidth);
            if (e.ImageHeight > 0)
                sb.Append(",\"imageHeight\":").Append(e.ImageHeight);

            if (!string.IsNullOrEmpty(e.FilePathsRaw))
                sb.Append(",\"filePaths\":\"").Append(JsonEscape(e.FilePathsRaw)).Append("\"");

            if (!string.IsNullOrEmpty(e.RtfData))
                sb.Append(",\"rtfData\":\"").Append(JsonEscape(e.RtfData)).Append("\"");
            if (!string.IsNullOrEmpty(e.RtfFile))
                sb.Append(",\"rtfFile\":\"").Append(JsonEscape(e.RtfFile)).Append("\"");
            if (!string.IsNullOrEmpty(e.RtfPreview))
                sb.Append(",\"rtfPreview\":\"").Append(JsonEscape(e.RtfPreview)).Append("\"");

            if (!string.IsNullOrEmpty(e.HtmlData))
                sb.Append(",\"htmlData\":\"").Append(JsonEscape(e.HtmlData)).Append("\"");
            if (!string.IsNullOrEmpty(e.AudioFile))
                sb.Append(",\"audioFile\":\"").Append(JsonEscape(e.AudioFile)).Append("\"");
            if (!string.IsNullOrEmpty(e.HtmlFile))
                sb.Append(",\"htmlFile\":\"").Append(JsonEscape(e.HtmlFile)).Append("\"");

            sb.Append("}");
            return sb.ToString();
        }

        internal static List<ClipboardEntry> DeserializeLines(string json)
        {
            var list = new List<ClipboardEntry>();
            using (var reader = new StringReader(json))
            {
                string line;
                while ((line = reader.ReadLine()) != null)
                {
                    line = line.Trim();
                    if (line.Length == 0) continue;
                    var entry = ParseEntry(line);
                    if (entry != null)
                        list.Add(entry);
                }
            }
            return list;
        }

        private static ClipboardEntry ParseEntry(string json)
        {
            try
            {
                DateTime t;
                var e = new ClipboardEntry
                {
                    Id = ExtractStr(json, "id") ?? Guid.NewGuid().ToString("N"),
                    Type = ExtractStr(json, "type") ?? "text",
                    Text = ExtractStr(json, "text") ?? "",
                    Timestamp = DateTime.TryParse(ExtractStr(json, "time"), out t) ? t : DateTime.Now,
                    IsPinned = ExtractRaw(json, "pinned") == "true",
                    Size = ExtractLong(json, "size"),
                    ImageFile = ExtractStr(json, "imageFile"),
                    ImageWidth = (int)ExtractLong(json, "imageWidth"),
                    ImageHeight = (int)ExtractLong(json, "imageHeight"),
                    FilePathsRaw = ExtractStr(json, "filePaths"),
                    RtfData = ExtractStr(json, "rtfData"),
                    RtfFile = ExtractStr(json, "rtfFile"),
                    RtfPreview = ExtractStr(json, "rtfPreview"),
                    HtmlData = ExtractStr(json, "htmlData"),
                    AudioFile = ExtractStr(json, "audioFile"),
                    HtmlFile = ExtractStr(json, "htmlFile")
                };
                return e;
            }
            catch
            {
                return null;
            }
        }

        private string IndexBakPath(int n)
        {
            return Path.Combine(_dataDir, "index.bak" + n + ".jsonl");
        }

        // ── JSON helpers ──

        internal static string ExtractStr(string json, string field)
        {
            string search = "\"" + field + "\":\"";
            int idx = json.IndexOf(search, StringComparison.Ordinal);
            if (idx < 0) return null;
            idx += search.Length;
            var sb = new StringBuilder();
            for (int i = idx; i < json.Length; i++)
            {
                char c = json[i];
                if (c == '\\' && i + 1 < json.Length)
                {
                    char n = json[++i];
                    if (n == 'n') sb.Append('\n');
                    else if (n == 'r') sb.Append('\r');
                    else if (n == 't') sb.Append('\t');
                    else if (n == '0') sb.Append('\0');
                    else if (n == 'u' && i + 4 < json.Length)
                    {
                        string hex = json.Substring(i + 1, 4);
                        int code;
                        if (int.TryParse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out code))
                        {
                            sb.Append((char)code);
                            i += 4;
                        }
                        else
                        {
                            sb.Append('u');
                        }
                    }
                    else sb.Append(n);
                }
                else if (c == '"') break;
                else sb.Append(c);
            }
            return sb.ToString();
        }

        internal static string ExtractRaw(string json, string field)
        {
            string search = "\"" + field + "\":";
            int idx = json.IndexOf(search, StringComparison.Ordinal);
            if (idx < 0) return null;
            idx += search.Length;
            var sb = new StringBuilder();
            for (int i = idx; i < json.Length; i++)
            {
                char c = json[i];
                if (c == ',' || c == '}' || c == '\n' || char.IsWhiteSpace(c)) break;
                sb.Append(c);
            }
            return sb.ToString().Trim();
        }

        internal static long ExtractLong(string json, string field)
        {
            string raw = ExtractRaw(json, field);
            if (string.IsNullOrEmpty(raw)) return 0;
            long result;
            long.TryParse(raw, out result);
            return result;
        }

        internal static string JsonEscape(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            var sb = new StringBuilder(s.Length);
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                switch (c)
                {
                    case '"': sb.Append("\\\""); break;
                    case '\\': sb.Append("\\\\"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    case '\0': sb.Append("\\u0000"); break;
                    default:
                        if (c < 0x20)
                            sb.Append("\\u").Append(((int)c).ToString("x4"));
                        else
                            sb.Append(c);
                        break;
                }
            }
            return sb.ToString();
        }

        // ── Encryption ──

        private static readonly byte[] MagicEncrypt = Encoding.ASCII.GetBytes("ENCR");

        private static bool IsEncryptedBlob(byte[] data)
        {
            return data != null && data.Length >= 4
                && data[0] == MagicEncrypt[0] && data[1] == MagicEncrypt[1]
                && data[2] == MagicEncrypt[2] && data[3] == MagicEncrypt[3];
        }

        private byte[] EncryptBytes(byte[] plaintext)
        {
            if (string.IsNullOrEmpty(EncryptionKey)) return plaintext;
            try
            {
                byte[] key = Convert.FromBase64String(EncryptionKey);
                using (var aes = Aes.Create())
                {
                    aes.KeySize = 256;
                    aes.Key = key;
                    aes.GenerateIV();
                    byte[] iv = aes.IV;
                    using (var transform = aes.CreateEncryptor())
                    using (var ms = new MemoryStream())
                    {
                        ms.Write(MagicEncrypt, 0, MagicEncrypt.Length);
                        ms.Write(iv, 0, iv.Length);
                        using (var cs = new CryptoStream(ms, transform, CryptoStreamMode.Write))
                        {
                            cs.Write(plaintext, 0, plaintext.Length);
                        }
                        return ms.ToArray();
                    }
                }
            }
            catch { return plaintext; }
        }

        private byte[] DecryptBytes(byte[] data)
        {
            if (data == null) return null;
            if (!IsEncryptedBlob(data)) return data;
            if (string.IsNullOrEmpty(EncryptionKey)) return null;

            try
            {
                byte[] key = Convert.FromBase64String(EncryptionKey);
                using (var aes = Aes.Create())
                {
                    aes.KeySize = 256;
                    aes.Key = key;
                    byte[] iv = new byte[16];
                    Array.Copy(data, 4, iv, 0, 16);
                    aes.IV = iv;
                    using (var transform = aes.CreateDecryptor())
                    using (var ms = new MemoryStream())
                    {
                        using (var cs = new CryptoStream(ms, transform, CryptoStreamMode.Write))
                        {
                            cs.Write(data, 20, data.Length - 20);
                        }
                        return ms.ToArray();
                    }
                }
            }
            catch { return null; }
        }
    }

    public class JsonStorage
    {
        private readonly string _filePath;

        public JsonStorage(string filePath)
        {
            _filePath = filePath;
        }

        public List<ClipboardEntry> Load()
        {
            try
            {
                if (!File.Exists(_filePath)) return new List<ClipboardEntry>();
                string json = File.ReadAllText(_filePath, Encoding.UTF8);
                if (json.TrimStart().StartsWith("["))
                    return DeserializeArray(json);
                return SafeStorage.DeserializeLines(json);
            }
            catch
            {
                return new List<ClipboardEntry>();
            }
        }

        private static List<ClipboardEntry> DeserializeArray(string json)
        {
            var list = new List<ClipboardEntry>();
            json = json.Trim();
            if (json.Length < 2 || json[0] != '[' || json[json.Length - 1] != ']')
                return list;

            string inner = json.Substring(1, json.Length - 2);
            int depth = 0, objStart = -1;
            for (int i = 0; i < inner.Length; i++)
            {
                char c = inner[i];
                if (c == '{') { if (depth == 0) objStart = i; depth++; }
                else if (c == '}') { depth--; if (depth == 0 && objStart >= 0) { var entry = ParseV1Entry(inner.Substring(objStart, i - objStart + 1)); if (entry != null) list.Add(entry); objStart = -1; } }
            }
            return list;
        }

        private static ClipboardEntry ParseV1Entry(string obj)
        {
            try
            {
                DateTime t;
                return new ClipboardEntry
                {
                    Id = SafeStorage.ExtractStr(obj, "id") ?? Guid.NewGuid().ToString("N"),
                    Text = SafeStorage.ExtractStr(obj, "text") ?? "",
                    Type = "text",
                    Timestamp = DateTime.TryParse(SafeStorage.ExtractStr(obj, "time"), out t) ? t : DateTime.Now,
                    IsPinned = SafeStorage.ExtractRaw(obj, "pinned") == "true"
                };
            }
            catch { return null; }
        }
    }
}
