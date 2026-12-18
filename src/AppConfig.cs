using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;

namespace MistyBar {
    public class AppConfig {
        public string Language { get; set; }                  // "auto" | "en" | "zh"
        public string DockPosition { get; set; }              // "top" | "bottom"
        public int MonitorIndex { get; set; }                 // 0 = primary
        public string HotkeyKey { get; set; }                 // "Q" (used with Alt)
        public bool AutoStart { get; set; }
        public bool RestoreDesktopIconsOnExit { get; set; }
        public bool AdaptiveWallpaperAccent { get; set; }
        public int RecentDownloadsHours { get; set; }         // default 48
        public string PinnedFolder { get; set; }
        public string GamesFolder { get; set; }
        public List<string> ExtraAppFolders { get; set; }
        public string FeaturedDocsFolder { get; set; }        // optional highlighted folder (e.g., Current Semester / Active Project)
        public List<string> ArchiveDocsFolders { get; set; }  // empty = auto-discover Desktop directories
        public string WallpaperFolder { get; set; }           // optional folder for daily rotation
        public string QuickNoteFile { get; set; }             // Markdown file path (works seamlessly with Obsidian!)
        public string MarkdownAppPath { get; set; }           // optional path to Obsidian / Typora / VS Code

        public static readonly string DataDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "MistyBar");
        public static readonly string ConfigPath = Path.Combine(DataDir, "config.json");
        public static readonly string OrderPath  = Path.Combine(DataDir, "custom_order.txt");
        public static readonly string HiddenPath = Path.Combine(DataDir, "hidden_apps.txt");
        public static readonly string ErrorLog   = Path.Combine(DataDir, "error.log");

        public static AppConfig CreateDefault() {
            string docs = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
            return new AppConfig {
                Language = "auto",
                DockPosition = "top",
                MonitorIndex = 0,
                HotkeyKey = "Q",
                AutoStart = false,
                RestoreDesktopIconsOnExit = false,
                AdaptiveWallpaperAccent = true,
                RecentDownloadsHours = 48,
                PinnedFolder = Path.Combine(DataDir, "Pinned"),
                GamesFolder = Path.Combine(DataDir, "Games"),
                ExtraAppFolders = new List<string>(),
                FeaturedDocsFolder = "",
                ArchiveDocsFolders = new List<string>(),
                WallpaperFolder = "",
                QuickNoteFile = Path.Combine(docs, "MistyBar_QuickNotes.md"),
                MarkdownAppPath = ""
            };
        }

        public static AppConfig Load() {
            Directory.CreateDirectory(DataDir);
            var def = CreateDefault();
            if (!File.Exists(ConfigPath)) {
                def.Save();
                return def;
            }
            try {
                var ser = new JavaScriptSerializer();
                string json = File.ReadAllText(ConfigPath, Encoding.UTF8);
                var cfg = ser.Deserialize<AppConfig>(json);
                if (cfg == null) return def;
                if (string.IsNullOrEmpty(cfg.Language)) cfg.Language = "auto";
                if (string.IsNullOrEmpty(cfg.DockPosition)) cfg.DockPosition = "top";
                if (string.IsNullOrEmpty(cfg.HotkeyKey)) cfg.HotkeyKey = "Q";
                if (cfg.RecentDownloadsHours <= 0) cfg.RecentDownloadsHours = 48;
                if (string.IsNullOrEmpty(cfg.PinnedFolder)) cfg.PinnedFolder = def.PinnedFolder;
                if (string.IsNullOrEmpty(cfg.GamesFolder)) cfg.GamesFolder = def.GamesFolder;
                if (cfg.ExtraAppFolders == null) cfg.ExtraAppFolders = new List<string>();
                if (cfg.ArchiveDocsFolders == null) cfg.ArchiveDocsFolders = new List<string>();
                if (string.IsNullOrEmpty(cfg.QuickNoteFile)) cfg.QuickNoteFile = def.QuickNoteFile;
                return cfg;
            } catch {
                return def;
            }
        }

        public void Save() {
            try {
                Directory.CreateDirectory(DataDir);
                var ser = new JavaScriptSerializer();
                string raw = ser.Serialize(this);
                File.WriteAllText(ConfigPath, FormatJson(raw), Encoding.UTF8);
            } catch { }
        }

        // Minimal readable JSON pretty-printer (zero external dependencies)
        static string FormatJson(string json) {
            var sb = new StringBuilder();
            int indent = 0;
            bool inStr = false;
            for (int i = 0; i < json.Length; i++) {
                char c = json[i];
                if (c == '"' && (i == 0 || json[i - 1] != '\\')) inStr = !inStr;
                if (!inStr) {
                    if (c == '{' || c == '[') {
                        sb.Append(c).AppendLine().Append(new string(' ', ++indent * 2));
                    } else if (c == '}' || c == ']') {
                        sb.AppendLine().Append(new string(' ', Math.Max(0, --indent) * 2)).Append(c);
                    } else if (c == ',') {
                        sb.Append(c).AppendLine().Append(new string(' ', indent * 2));
                    } else if (c == ':') {
                        sb.Append(": ");
                    } else if (!char.IsWhiteSpace(c)) {
                        sb.Append(c);
                    }
                } else {
                    sb.Append(c);
                }
            }
            return sb.ToString();
        }
    }
}
