using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Media;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using Microsoft.Win32;
using Forms = System.Windows.Forms;
using Brush = System.Windows.Media.Brush;
using Brushes = System.Windows.Media.Brushes;
using Color = System.Windows.Media.Color;
using Point = System.Windows.Point;
using Path = System.IO.Path;

namespace MistyBar {
    public class CapsuleWindow : Window {
        const int HOTKEY_ID_TOGGLE = 9001;

        readonly AppConfig _cfg;
        readonly IconService _icons = new IconService();
        readonly ThemeEngine _theme = new ThemeEngine();

        readonly string _userDesk = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
        readonly string _pubDesk  = Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory);
        readonly string _dlDir    = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");

        readonly Dictionary<string, List<string>> _customOrders = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        readonly HashSet<string> _hiddenApps = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        string _activeTab = null;
        string _lastOpenedTab = "pinned";
        string _browsingFolder = null;
        bool _suppressDeactivate = false;
        long _lastToggleTicks = 0;

        Color _accentColor = Color.FromRgb(212, 155, 120);

        // Pomodoro state (supports multi-stage cycles like 25 + 5 + 25!)
        int _pomoRemainingSec = 0;
        bool _pomoRunning = false;
        string _pomoLabel = "";
        readonly Queue<Tuple<int, string>> _pomoQueue = new Queue<Tuple<int, string>>();
        DispatcherTimer _pomoTimer;
        DispatcherTimer _dailyTimer;

        // Drag-to-reorder state
        Point _dragStartPt;
        string _dragItemKey = null;
        string _dragScopeKey = null;
        bool _isDragging = false;

        Button _btnPinned, _btnGames, _btnApps, _btnDocs, _btnInbox, _btnNotes, _btnMore;
        Ellipse _dragDot;
        TextBlock _pomoText;
        Border _pillBorder, _popoverCard;
        ImageBrush _pillBlurBrush, _popBlurBrush;
        BitmapSource _blurredWallpaper;
        ContentControl _popoverContent;
        StackPanel _rootStack;
        Forms.NotifyIcon _trayIcon;
        HwndSource _hwndSource;

        static Brush Br(string hex) {
            var b = (SolidColorBrush)new BrushConverter().ConvertFrom(hex);
            b.Freeze();
            return b;
        }
        static Brush BrC(Color c, byte alpha) {
            var b = new SolidColorBrush(Color.FromArgb(alpha, c.R, c.G, c.B));
            b.Freeze();
            return b;
        }
        static readonly Brush HitTransparent = Br("#01000000");

        public CapsuleWindow(AppConfig cfg) {
            _cfg = cfg;
            Title = "MistyBar";
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false;
            Topmost = false;
            SizeToContent = SizeToContent.WidthAndHeight;
            FontFamily = new System.Windows.Media.FontFamily("Microsoft YaHei UI, Segoe UI");
            AllowDrop = true;

            BuildUI();

            SourceInitialized += OnSourceInitialized;
            Loaded += (s, e) => { PositionWindow(); UpdateGlassRefraction(); };
            LocationChanged += (s, e) => UpdateGlassRefraction();
            SizeChanged += (s, e) => UpdateGlassRefraction();
            ContentRendered += (s, e) => {
                Dispatcher.BeginInvoke(new Action(() => SetupTray()), DispatcherPriority.Background);
                Task.Run(() => {
                    LoadOrders();
                    LoadHiddenApps();
                    EnsureDefaultDirs();
                    RunWallpaperSync();
                    PreloadIconsAsync();
                });
            };
            Deactivated += (s, e) => {
                if (_activeTab != null && !_suppressDeactivate && !_isDragging) {
                    if ((Environment.TickCount - _lastToggleTicks) > 220) Collapse();
                }
            };
            PreviewKeyDown += (s, e) => {
                if (e.Key == Key.Escape) {
                    if (_browsingFolder != null) { _browsingFolder = null; RefreshActivePanel(); }
                    else if (_activeTab != null) Collapse();
                }
            };

            _dailyTimer = new DispatcherTimer { Interval = TimeSpan.FromMinutes(2) };
            _dailyTimer.Tick += (s, e) => Task.Run(() => RunWallpaperSync());
            _dailyTimer.Start();

            _pomoTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            _pomoTimer.Tick += OnPomodoroTick;
        }

        void OnSourceInitialized(object sender, EventArgs e) {
            IntPtr hwnd = new WindowInteropHelper(this).Handle;
            int ex = Win32Interop.GetWindowLong(hwnd, Win32Interop.GWL_EXSTYLE);
            Win32Interop.SetWindowLong(hwnd, Win32Interop.GWL_EXSTYLE, ex | Win32Interop.WS_EX_TOOLWINDOW);
            IntPtr progman = Win32Interop.FindWindow("Progman", null);
            if (progman != IntPtr.Zero) Win32Interop.SetWindowLongPtr(hwnd, Win32Interop.GWLP_HWNDPARENT, progman);
            Win32Interop.SetWindowPos(hwnd, Win32Interop.HWND_BOTTOM, 0, 0, 0, 0,
                Win32Interop.SWP_NOMOVE | Win32Interop.SWP_NOSIZE | Win32Interop.SWP_NOACTIVATE);

            _hwndSource = HwndSource.FromHwnd(hwnd);
            if (_hwndSource != null) {
                _hwndSource.AddHook(WndProc);
                RegisterCurrentHotkey();
            }
        }

        void RegisterCurrentHotkey() {
            try {
                IntPtr hwnd = new WindowInteropHelper(this).Handle;
                if (hwnd == IntPtr.Zero) return;
                Win32Interop.UnregisterHotKey(hwnd, HOTKEY_ID_TOGGLE);
                Win32Interop.RegisterHotKey(hwnd, HOTKEY_ID_TOGGLE, Win32Interop.MOD_ALT, Win32Interop.KeyStringToVk(_cfg.HotkeyKey));
            } catch { }
        }

        IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled) {
            if (msg == Win32Interop.WM_HOTKEY && wParam.ToInt32() == HOTKEY_ID_TOGGLE) {
                if (_activeTab != null) Collapse();
                else ToggleTab(_lastOpenedTab);
                handled = true;
            }
            return IntPtr.Zero;
        }

        void EnsureDefaultDirs() {
            try {
                Directory.CreateDirectory(_cfg.PinnedFolder);
                Directory.CreateDirectory(_cfg.GamesFolder);
            } catch { }
        }

        void RunWallpaperSync() {
            try {
                string wp = _theme.CheckDailyWallpaper(_cfg.WallpaperFolder);
                if (string.IsNullOrEmpty(wp)) wp = ThemeEngine.GetActiveSystemWallpaper();
                if (!string.IsNullOrEmpty(wp)) {
                    ApplyWallpaperGlassAndAccent(wp);
                }
            } catch { }
        }

        void ApplyAdaptiveAccentFrom(string imagePath) {
            ApplyWallpaperGlassAndAccent(imagePath);
        }

        void ApplyWallpaperGlassAndAccent(string imagePath) {
            Color? picked = _cfg.AdaptiveWallpaperAccent ? ThemeEngine.ExtractAdaptiveAccent(imagePath) : (Color?)null;
            BitmapSource glassBmp = ThemeEngine.CreateBlurredGlassBackdrop(imagePath);
            Dispatcher.BeginInvoke(new Action(() => {
                if (picked.HasValue) {
                    _accentColor = picked.Value;
                    if (_dragDot != null) _dragDot.Fill = BrC(_accentColor, 255);
                    if (_pomoText != null) _pomoText.Foreground = BrC(_accentColor, 245);
                    UpdateTabHighlight();
                }
                if (glassBmp != null) {
                    _blurredWallpaper = glassBmp;
                    if (_pillBlurBrush != null) _pillBlurBrush.ImageSource = _blurredWallpaper;
                    if (_popBlurBrush != null) _popBlurBrush.ImageSource = _blurredWallpaper;
                    UpdateGlassRefraction();
                }
            }));
        }

        void UpdateGlassRefraction() {
            if (_blurredWallpaper == null) return;
            try {
                var area = Win32Interop.GetMonitorWorkAreaDips(this, _cfg.MonitorIndex);
                double sw = SystemParameters.PrimaryScreenWidth > 0 ? SystemParameters.PrimaryScreenWidth : area.Width;
                double sh = SystemParameters.PrimaryScreenHeight > 0 ? SystemParameters.PrimaryScreenHeight : area.Height;
                if (sw <= 0 || sh <= 0) return;

                if (_pillBorder != null && _pillBlurBrush != null && _pillBorder.ActualWidth > 0 && _pillBorder.ActualHeight > 0) {
                    Point p = _pillBorder.TranslatePoint(new Point(0, 0), this);
                    double sx = Math.Max(0, Math.Min(sw - 1, Left + p.X));
                    double sy = Math.Max(0, Math.Min(sh - 1, Top + p.Y));
                    double vw = Math.Min(sw - sx, _pillBorder.ActualWidth) / sw;
                    double vh = Math.Min(sh - sy, _pillBorder.ActualHeight) / sh;
                    _pillBlurBrush.Viewbox = new Rect(sx / sw, sy / sh, Math.Max(0.001, vw), Math.Max(0.001, vh));
                }
                if (_popoverCard != null && _popBlurBrush != null && _popoverCard.Visibility == Visibility.Visible && _popoverCard.ActualWidth > 0 && _popoverCard.ActualHeight > 0) {
                    Point p = _popoverCard.TranslatePoint(new Point(0, 0), this);
                    double sx = Math.Max(0, Math.Min(sw - 1, Left + p.X));
                    double sy = Math.Max(0, Math.Min(sh - 1, Top + p.Y));
                    double vw = Math.Min(sw - sx, _popoverCard.ActualWidth) / sw;
                    double vh = Math.Min(sh - sy, _popoverCard.ActualHeight) / sh;
                    _popBlurBrush.Viewbox = new Rect(sx / sw, sy / sh, Math.Max(0.001, vw), Math.Max(0.001, vh));
                }
            } catch { }
        }

        static LinearGradientBrush MakeGlassRimBrush(byte topAlpha, byte midAlpha, byte botAlpha) {
            var lg = new LinearGradientBrush { StartPoint = new Point(0.15, 0), EndPoint = new Point(0.85, 1) };
            lg.GradientStops.Add(new GradientStop(Color.FromArgb(topAlpha, 255, 255, 255), 0.0));
            lg.GradientStops.Add(new GradientStop(Color.FromArgb(midAlpha, 225, 238, 248), 0.45));
            lg.GradientStops.Add(new GradientStop(Color.FromArgb(botAlpha, 255, 252, 246), 1.0));
            lg.Freeze();
            return lg;
        }

        static LinearGradientBrush MakeGlassTintBrush(byte topAlpha, byte botAlpha, bool isPill) {
            var lg = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) };
            if (isPill) {
                lg.GradientStops.Add(new GradientStop(Color.FromArgb(22, 255, 255, 255), 0.0));
                lg.GradientStops.Add(new GradientStop(Color.FromArgb(topAlpha, 16, 26, 36), 0.14));
                lg.GradientStops.Add(new GradientStop(Color.FromArgb(botAlpha, 12, 20, 29), 0.86));
                lg.GradientStops.Add(new GradientStop(Color.FromArgb((byte)Math.Max(18, botAlpha - 12), 28, 42, 56), 1.0));
            } else {
                lg.GradientStops.Add(new GradientStop(Color.FromArgb(18, 255, 255, 255), 0.0));
                lg.GradientStops.Add(new GradientStop(Color.FromArgb(topAlpha, 14, 22, 31), 0.07));
                lg.GradientStops.Add(new GradientStop(Color.FromArgb(botAlpha, 10, 17, 25), 1.0));
            }
            lg.Freeze();
            return lg;
        }

        void PreloadIconsAsync() {
            var paths = new List<string>();
            var appDirs = new List<string> { _cfg.PinnedFolder, _cfg.GamesFolder, _userDesk, _pubDesk };
            if (_cfg.ExtraAppFolders != null) appDirs.AddRange(_cfg.ExtraAppFolders);
            foreach (var d in appDirs) {
                if (string.IsNullOrEmpty(d) || !Directory.Exists(d)) continue;
                try {
                    foreach (var f in Directory.GetFiles(d)) {
                        string ext = Path.GetExtension(f).ToLowerInvariant();
                        if (ext == ".lnk" || ext == ".exe") paths.Add(f);
                    }
                } catch { }
            }
            if (!string.IsNullOrEmpty(_cfg.FeaturedDocsFolder) && Directory.Exists(_cfg.FeaturedDocsFolder)) {
                try { paths.AddRange(Directory.GetDirectories(_cfg.FeaturedDocsFolder)); } catch { }
            }
            foreach (var d in GetManagedDocFolders()) paths.Add(d);
            _icons.Preload(paths);
        }

        // ---- Persistence ----
        void LoadOrders() {
            _customOrders.Clear();
            if (!File.Exists(AppConfig.OrderPath)) return;
            try {
                foreach (var line in File.ReadAllLines(AppConfig.OrderPath, Encoding.UTF8)) {
                    int sep = line.IndexOf('\t');
                    if (sep <= 0) continue;
                    _customOrders[line.Substring(0, sep)] = line.Substring(sep + 1).Split(new[] { '|' }, StringSplitOptions.RemoveEmptyEntries).ToList();
                }
            } catch { }
        }
        void SaveOrders() {
            try {
                Directory.CreateDirectory(AppConfig.DataDir);
                File.WriteAllLines(AppConfig.OrderPath, _customOrders.Select(kv => kv.Key + "\t" + string.Join("|", kv.Value)), Encoding.UTF8);
            } catch { }
        }
        void LoadHiddenApps() {
            _hiddenApps.Clear();
            if (!File.Exists(AppConfig.HiddenPath)) return;
            try {
                foreach (var line in File.ReadAllLines(AppConfig.HiddenPath, Encoding.UTF8)) {
                    string t = line.Trim();
                    if (!string.IsNullOrEmpty(t)) _hiddenApps.Add(t);
                }
            } catch { }
        }
        void SaveHiddenApps() {
            try {
                Directory.CreateDirectory(AppConfig.DataDir);
                File.WriteAllLines(AppConfig.HiddenPath, _hiddenApps.OrderBy(x => x), Encoding.UTF8);
            } catch { }
        }
        List<T> ApplyCustomOrder<T>(string scope, IEnumerable<T> items, Func<T, string> keyFn) {
            var list = items.ToList();
            if (!_customOrders.ContainsKey(scope)) return list;
            var ord = _customOrders[scope];
            var idxMap = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < ord.Count; i++) if (!idxMap.ContainsKey(ord[i])) idxMap[ord[i]] = i;
            return list.OrderBy(it => { int pos; return idxMap.TryGetValue(keyFn(it), out pos) ? pos : 999999; }).ToList();
        }
        void ReorderInScope(string scope, List<string> currentKeys, string movedKey, string targetKey) {
            if (string.IsNullOrEmpty(movedKey) || string.IsNullOrEmpty(targetKey)) return;
            if (movedKey.Equals(targetKey, StringComparison.OrdinalIgnoreCase)) return;
            var list = new List<string>(currentKeys);
            int fromIdx = list.FindIndex(x => x.Equals(movedKey, StringComparison.OrdinalIgnoreCase));
            int toIdx = list.FindIndex(x => x.Equals(targetKey, StringComparison.OrdinalIgnoreCase));
            if (fromIdx < 0 || toIdx < 0) return;
            string item = list[fromIdx]; list.RemoveAt(fromIdx); list.Insert(toIdx, item);
            _customOrders[scope] = list; SaveOrders(); RefreshActivePanel();
        }
        void MoveStepInScope(string scope, List<string> currentKeys, string key, int delta, bool pinTop) {
            var list = new List<string>(currentKeys);
            int idx = list.FindIndex(x => x.Equals(key, StringComparison.OrdinalIgnoreCase));
            if (idx < 0) return;
            string item = list[idx]; list.RemoveAt(idx);
            int newIdx = pinTop ? 0 : Math.Max(0, Math.Min(list.Count, idx + delta));
            list.Insert(newIdx, item);
            _customOrders[scope] = list; SaveOrders(); RefreshActivePanel();
        }

        // ---- Pomodoro ----
        void StartPomodoro(int minutes, string label) {
            _pomoQueue.Clear();
            _pomoRemainingSec = minutes * 60;
            _pomoLabel = label;
            _pomoRunning = true;
            UpdatePomodoroDisplay();
            _pomoTimer.Start();
        }
        void StartPomodoroCycle25525() {
            _pomoQueue.Clear();
            _pomoQueue.Enqueue(Tuple.Create(5,  I18n.IsZh ? "第 1 轮短休" : "5m Break"));
            _pomoQueue.Enqueue(Tuple.Create(25, I18n.IsZh ? "第 2 轮专注" : "Focus #2"));
            _pomoRemainingSec = 25 * 60;
            _pomoLabel = I18n.IsZh ? "第 1 轮专注" : "Focus #1";
            _pomoRunning = true;
            UpdatePomodoroDisplay();
            _pomoTimer.Start();
        }
        void StopPomodoro() {
            _pomoTimer.Stop();
            _pomoQueue.Clear();
            _pomoRunning = false;
            _pomoRemainingSec = 0;
            if (_pomoText != null) _pomoText.Visibility = Visibility.Collapsed;
            PositionWindow();
        }
        void TogglePausePomodoro() {
            if (_pomoRemainingSec <= 0) return;
            _pomoRunning = !_pomoRunning;
            if (_pomoRunning) _pomoTimer.Start(); else _pomoTimer.Stop();
            UpdatePomodoroDisplay();
        }
        void OnPomodoroTick(object sender, EventArgs e) {
            if (_pomoRemainingSec > 0) { _pomoRemainingSec--; UpdatePomodoroDisplay(); }
            if (_pomoRemainingSec <= 0) {
                try { SystemSounds.Asterisk.Play(); } catch { }
                string finishedLabel = _pomoLabel;
                if (_pomoQueue.Count > 0) {
                    var next = _pomoQueue.Dequeue();
                    _pomoRemainingSec = next.Item1 * 60;
                    _pomoLabel = next.Item2;
                    UpdatePomodoroDisplay();
                    try {
                        if (_trayIcon != null)
                            _trayIcon.ShowBalloonTip(4500, I18n.T("pomo_done_title"), I18n.F("pomo_next_body", finishedLabel, _pomoLabel), Forms.ToolTipIcon.None);
                    } catch { }
                } else {
                    _pomoTimer.Stop(); _pomoRunning = false;
                    if (_pomoText != null) _pomoText.Visibility = Visibility.Collapsed;
                    PositionWindow();
                    try {
                        if (_trayIcon != null)
                            _trayIcon.ShowBalloonTip(4500, I18n.T("pomo_done_title"), I18n.F("pomo_done_body", finishedLabel), Forms.ToolTipIcon.None);
                    } catch { }
                }
            }
        }
        void UpdatePomodoroDisplay() {
            if (_pomoText == null) return;
            if (_pomoRemainingSec <= 0) { _pomoText.Visibility = Visibility.Collapsed; return; }
            _pomoText.Text = (_pomoRunning ? "" : "⏸ ") + string.Format("{0:D2}:{1:D2}", _pomoRemainingSec / 60, _pomoRemainingSec % 60);
            _pomoText.Foreground = BrC(_accentColor, 240);
            _pomoText.Visibility = Visibility.Visible;
            PositionWindow();
        }

        // ---- Folder Discovery (100% Generic, Zero Hardcoded User Paths!) ----
        bool IsExcludedFromDocs(string folderPath) {
            if (string.IsNullOrEmpty(folderPath)) return true;
            string full = Path.GetFullPath(folderPath).TrimEnd('\\');
            if (!string.IsNullOrEmpty(_cfg.FeaturedDocsFolder) &&
                full.Equals(Path.GetFullPath(_cfg.FeaturedDocsFolder).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)) return true;
            if (!string.IsNullOrEmpty(_cfg.GamesFolder) &&
                full.Equals(Path.GetFullPath(_cfg.GamesFolder).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)) return true;
            if (!string.IsNullOrEmpty(_cfg.PinnedFolder) &&
                full.Equals(Path.GetFullPath(_cfg.PinnedFolder).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)) return true;
            if (_cfg.ExtraAppFolders != null) {
                foreach (var ef in _cfg.ExtraAppFolders) {
                    if (!string.IsNullOrEmpty(ef) && full.Equals(Path.GetFullPath(ef).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)) return true;
                }
            }
            return false;
        }

        List<string> GetManagedDocFolders() {
            if (_cfg.ArchiveDocsFolders != null && _cfg.ArchiveDocsFolders.Count > 0) {
                return _cfg.ArchiveDocsFolders.Where(Directory.Exists).ToList();
            }
            var dirs = new List<string>();
            if (Directory.Exists(_userDesk)) {
                try {
                    foreach (var d in Directory.GetDirectories(_userDesk).OrderBy(x => Path.GetFileName(x), StringComparer.OrdinalIgnoreCase)) {
                        if (!IsExcludedFromDocs(d)) dirs.Add(d);
                    }
                } catch { }
            }
            return dirs;
        }

        List<string> GetUnclassifiedDesktopEntries() {
            var known = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var d in GetManagedDocFolders()) known.Add(Path.GetFullPath(d).TrimEnd('\\'));
            if (!string.IsNullOrEmpty(_cfg.FeaturedDocsFolder)) known.Add(Path.GetFullPath(_cfg.FeaturedDocsFolder).TrimEnd('\\'));
            if (!string.IsNullOrEmpty(_cfg.GamesFolder)) known.Add(Path.GetFullPath(_cfg.GamesFolder).TrimEnd('\\'));
            if (!string.IsNullOrEmpty(_cfg.PinnedFolder)) known.Add(Path.GetFullPath(_cfg.PinnedFolder).TrimEnd('\\'));
            if (_cfg.ExtraAppFolders != null) foreach (var ef in _cfg.ExtraAppFolders) if (!string.IsNullOrEmpty(ef)) known.Add(Path.GetFullPath(ef).TrimEnd('\\'));

            var list = new List<string>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var rootDir in new[] { _userDesk, _pubDesk }) {
                if (!Directory.Exists(rootDir)) continue;
                try {
                    foreach (var entry in Directory.GetFileSystemEntries(rootDir)) {
                        string name = Path.GetFileName(entry);
                        if (name.Equals("desktop.ini", StringComparison.OrdinalIgnoreCase) || name.StartsWith("~$")) continue;
                        if (Directory.Exists(entry)) {
                            if (known.Contains(Path.GetFullPath(entry).TrimEnd('\\'))) continue;
                        } else {
                            string ext = Path.GetExtension(entry).ToLowerInvariant();
                            if (ext == ".lnk" || ext == ".exe") continue;
                        }
                        if (seen.Add(name)) list.Add(entry);
                    }
                } catch { }
            }
            return list.OrderByDescending(p => Directory.Exists(p)).ThenByDescending(p => { try { return File.GetLastWriteTime(p); } catch { return DateTime.MinValue; } }).ToList();
        }

        List<string> GetRecentDownloads() {
            var list = new List<string>();
            if (!Directory.Exists(_dlDir)) return list;
            DateTime cutoff = DateTime.Now.AddHours(-Math.Max(1, _cfg.RecentDownloadsHours));
            try {
                foreach (var entry in Directory.GetFileSystemEntries(_dlDir)) {
                    string name = Path.GetFileName(entry);
                    if (name.Equals("desktop.ini", StringComparison.OrdinalIgnoreCase) || name.StartsWith("~$")) continue;
                    string ext = Path.GetExtension(entry).ToLowerInvariant();
                    if (ext == ".crdownload" || ext == ".tmp" || ext == ".part") continue;
                    DateTime mtime = Directory.Exists(entry) ? Directory.GetLastWriteTime(entry) : File.GetLastWriteTime(entry);
                    if (mtime >= cutoff) list.Add(entry);
                }
            } catch { }
            return list.OrderByDescending(p => { try { return Directory.Exists(p) ? Directory.GetLastWriteTime(p) : File.GetLastWriteTime(p); } catch { return DateTime.MinValue; } }).Take(12).ToList();
        }

        // ---- UI Construction (Liquid Frosted Glassmorphism) ----
        void BuildUI() {
            _rootStack = new StackPanel { Orientation = Orientation.Vertical, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(20, 14, 20, 22) };

            _pillBlurBrush = new ImageBrush {
                Stretch = Stretch.Fill,
                Opacity = 0.72,
                ViewboxUnits = BrushMappingMode.RelativeToBoundingBox,
                Viewbox = new Rect(0.4, 0.0, 0.2, 0.04)
            };
            _popBlurBrush = new ImageBrush {
                Stretch = Stretch.Fill,
                Opacity = 0.82,
                ViewboxUnits = BrushMappingMode.RelativeToBoundingBox,
                Viewbox = new Rect(0.35, 0.05, 0.3, 0.35)
            };

            _pillBorder = new Border {
                Height = 42,
                CornerRadius = new CornerRadius(21),
                HorizontalAlignment = HorizontalAlignment.Center,
                Background = _pillBlurBrush,
                BorderBrush = MakeGlassRimBrush(165, 38, 90),
                BorderThickness = new Thickness(1.1),
                Effect = new DropShadowEffect { Color = Color.FromRgb(4, 8, 14), BlurRadius = 20, ShadowDepth = 4, Opacity = 0.30 }
            };
            _pillBorder.MouseLeftButtonDown += (s, e) => {
                if (e.OriginalSource == _pillBorder || e.OriginalSource == _dragDot || (e.OriginalSource is Border && ((Border)e.OriginalSource).Name == "pillGlassGlaze")) {
                    try { DragMove(); } catch { }
                }
            };

            var pillGlaze = new Border {
                Name = "pillGlassGlaze",
                CornerRadius = new CornerRadius(20),
                Padding = new Thickness(13, 0, 9, 0),
                Background = MakeGlassTintBrush(28, 44, true)
            };

            var pillRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            _dragDot = new Ellipse {
                Width = 7, Height = 7, Fill = BrC(_accentColor, 255), Margin = new Thickness(2, 0, 8, 0),
                VerticalAlignment = VerticalAlignment.Center, Cursor = Cursors.SizeAll, ToolTip = I18n.T("tip_drag")
            };
            pillRow.Children.Add(_dragDot);

            _pomoText = new TextBlock {
                Foreground = BrC(_accentColor, 245), FontSize = 12, FontWeight = FontWeights.SemiBold,
                VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0),
                Visibility = Visibility.Collapsed, Cursor = Cursors.Hand, ToolTip = I18n.T("tip_pomo"),
                Effect = new DropShadowEffect { Color = Colors.Black, BlurRadius = 4, ShadowDepth = 1, Opacity = 0.45 }
            };
            _pomoText.MouseLeftButtonDown += (s, e) => { TogglePausePomodoro(); e.Handled = true; };
            pillRow.Children.Add(_pomoText);

            _btnPinned = MakeTabButton(I18n.T("tab_pinned"), "pinned", false);
            _btnGames  = MakeTabButton(I18n.T("tab_games"),  "games",  false);
            _btnApps   = MakeTabButton(I18n.T("tab_apps"),   "apps",   false);
            _btnDocs   = MakeTabButton(I18n.T("tab_docs"),   "docs",   true);
            _btnInbox  = MakeTabButton(I18n.T("tab_inbox"),  "inbox",  false);

            pillRow.Children.Add(_btnPinned);
            pillRow.Children.Add(_btnGames);
            pillRow.Children.Add(_btnApps);
            pillRow.Children.Add(_btnDocs);
            pillRow.Children.Add(_btnInbox);
            pillRow.Children.Add(MakeDivider());

            _btnNotes = new Button {
                Content = "✎", Foreground = Br("#E6EFF6"), Background = HitTransparent, BorderThickness = new Thickness(0),
                FontSize = 13.5, Width = 30, Height = 32, Cursor = Cursors.Hand, VerticalAlignment = VerticalAlignment.Center,
                ToolTip = I18n.T("tip_notes"), Style = MakePillButtonStyle(true)
            };
            _btnNotes.Click += (s, e) => ToggleTab("notes");
            pillRow.Children.Add(_btnNotes);

            _btnMore = new Button {
                Content = "⋯", Foreground = Br("#E6EFF6"), Background = HitTransparent, BorderThickness = new Thickness(0),
                FontSize = 15, Width = 30, Height = 32, Cursor = Cursors.Hand, VerticalAlignment = VerticalAlignment.Center,
                ToolTip = I18n.T("tip_more"), Style = MakePillButtonStyle(false)
            };
            _btnMore.Click += (s, e) => ShowQuickMenu();
            pillRow.Children.Add(_btnMore);

            pillGlaze.Child = pillRow;
            _pillBorder.Child = pillGlaze;

            _popoverCard = new Border {
                Width = 676, CornerRadius = new CornerRadius(20), Margin = new Thickness(0, 10, 0, 0),
                Background = _popBlurBrush, BorderBrush = MakeGlassRimBrush(138, 42, 76), BorderThickness = new Thickness(1.15),
                Visibility = Visibility.Collapsed, Opacity = 0, AllowDrop = true, HorizontalAlignment = HorizontalAlignment.Center,
                Effect = new DropShadowEffect { Color = Color.FromRgb(4, 8, 12), BlurRadius = 24, ShadowDepth = 8, Opacity = 0.45 }
            };
            _popoverCard.DragOver += (s, e) => { if (e.Data.GetDataPresent(DataFormats.FileDrop)) { e.Effects = DragDropEffects.Copy; e.Handled = true; } };
            _popoverCard.Drop += (s, e) => {
                if (e.Data.GetDataPresent(DataFormats.FileDrop)) {
                    AddExternalFiles((string[])e.Data.GetData(DataFormats.FileDrop), ResolveDropFolder(_activeTab));
                    e.Handled = true;
                }
            };

            var popGlaze = new Border {
                CornerRadius = new CornerRadius(19),
                Padding = new Thickness(20, 16, 20, 16),
                Background = MakeGlassTintBrush(78, 112, false)
            };
            _popoverContent = new ContentControl();
            popGlaze.Child = _popoverContent;
            _popoverCard.Child = popGlaze;

            _rootStack.Children.Add(_pillBorder);
            _rootStack.Children.Add(_popoverCard);
            Content = _rootStack;
        }

        void RefreshLocalizedPillLabels() {
            _btnPinned.Content = I18n.T("tab_pinned");
            _btnGames.Content  = I18n.T("tab_games");
            _btnApps.Content   = I18n.T("tab_apps");
            _btnDocs.Content   = I18n.T("tab_docs");
            _btnInbox.Content  = I18n.T("tab_inbox");
            _dragDot.ToolTip   = I18n.T("tip_drag");
            _btnNotes.ToolTip  = I18n.T("tip_notes");
            _btnMore.ToolTip   = I18n.T("tip_more");
            _pomoText.ToolTip  = I18n.T("tip_pomo");
            RebuildTrayMenu();
        }

        Border MakeDivider() {
            return new Border { Width = 1, Height = 16, Background = Br("#26FFFFFF"), Margin = new Thickness(4, 0, 4, 0), VerticalAlignment = VerticalAlignment.Center };
        }

        Style MakePillButtonStyle(bool isAccent) {
            var style = new Style(typeof(Button));
            var tpl = new ControlTemplate(typeof(Button));
            var bd = new FrameworkElementFactory(typeof(Border)); bd.Name = "bd";
            bd.SetValue(Border.CornerRadiusProperty, new CornerRadius(15));
            bd.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Button.BackgroundProperty));
            bd.SetValue(Border.PaddingProperty, new TemplateBindingExtension(Button.PaddingProperty));
            var cp = new FrameworkElementFactory(typeof(ContentPresenter));
            cp.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            cp.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
            bd.AppendChild(cp); tpl.VisualTree = bd;
            var hover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
            hover.Setters.Add(new Setter(Border.BackgroundProperty, isAccent ? Br("#32FFFFFF") : Br("#24FFFFFF"), "bd"));
            tpl.Triggers.Add(hover); style.Setters.Add(new Setter(Control.TemplateProperty, tpl)); return style;
        }

        Button MakeTabButton(string text, string tabKey, bool warm) {
            var b = new Button {
                Content = text, Foreground = warm ? BrC(_accentColor, 250) : Br("#EFF5FA"), Background = HitTransparent,
                BorderThickness = new Thickness(0), FontSize = 12.5, Height = 32, Padding = new Thickness(12, 0, 12, 0),
                Margin = new Thickness(2, 0, 2, 0), Cursor = Cursors.Hand, AllowDrop = true, VerticalAlignment = VerticalAlignment.Center,
                Effect = new DropShadowEffect { Color = Colors.Black, BlurRadius = 3, ShadowDepth = 0.8, Opacity = 0.35 },
                Style = MakePillButtonStyle(warm)
            };
            b.Click += (s, e) => ToggleTab(tabKey);
            b.DragOver += (s, e) => { if (e.Data.GetDataPresent(DataFormats.FileDrop)) { e.Effects = DragDropEffects.Copy; e.Handled = true; } };
            b.Drop += (s, e) => {
                if (e.Data.GetDataPresent(DataFormats.FileDrop)) {
                    AddExternalFiles((string[])e.Data.GetData(DataFormats.FileDrop), ResolveDropFolder(tabKey));
                    if (_activeTab != tabKey) ToggleTab(tabKey);
                    e.Handled = true;
                }
            };
            return b;
        }

        void UpdateTabHighlight() {
            if (_btnPinned == null) return;
            _btnPinned.Background = _activeTab == "pinned" ? Br("#38FFFFFF") : HitTransparent;
            _btnPinned.Foreground = _activeTab == "pinned" ? Br("#FFFFFF")   : Br("#EFF5FA");
            _btnGames.Background  = _activeTab == "games"  ? Br("#38FFFFFF") : HitTransparent;
            _btnGames.Foreground  = _activeTab == "games"  ? Br("#FFFFFF")   : Br("#EFF5FA");
            _btnApps.Background   = _activeTab == "apps"   ? Br("#38FFFFFF") : HitTransparent;
            _btnApps.Foreground   = _activeTab == "apps"   ? Br("#FFFFFF")   : Br("#EFF5FA");
            _btnDocs.Background   = _activeTab == "docs"   ? BrC(_accentColor, 78) : HitTransparent;
            _btnDocs.Foreground   = _activeTab == "docs"   ? Br("#FFFFFF")   : BrC(_accentColor, 250);
            _btnInbox.Background  = _activeTab == "inbox"  ? Br("#38FFFFFF") : HitTransparent;
            _btnInbox.Foreground  = _activeTab == "inbox"  ? Br("#FFFFFF")   : Br("#EFF5FA");
            _btnNotes.Background  = _activeTab == "notes"  ? BrC(_accentColor, 78) : HitTransparent;
            _btnNotes.Foreground  = _activeTab == "notes"  ? Br("#FFFFFF")   : Br("#E6EFF6");
        }

        void RefreshActivePanel() {
            if (_activeTab == null) return;
            if (_activeTab == "pinned")     _popoverContent.Content = BuildPinnedPanel();
            else if (_activeTab == "games") _popoverContent.Content = BuildGamesPanel();
            else if (_activeTab == "apps")  _popoverContent.Content = BuildAllAppsPanel();
            else if (_activeTab == "docs")  _popoverContent.Content = string.IsNullOrEmpty(_browsingFolder) ? BuildDocsPanel() : BuildSingleFolderView(_browsingFolder);
            else if (_activeTab == "inbox") _popoverContent.Content = string.IsNullOrEmpty(_browsingFolder) ? BuildInboxPanel() : BuildSingleFolderView(_browsingFolder);
            else if (_activeTab == "notes") _popoverContent.Content = BuildQuickNotesPanel();
            UpdateLayout();
            PositionWindow();
        }

        public void ToggleTab(string tabKey) {
            _lastToggleTicks = Environment.TickCount;
            if (_activeTab == tabKey && _browsingFolder == null) { Collapse(); return; }
            bool wasCollapsed = (_activeTab == null);
            _activeTab = tabKey;
            _lastOpenedTab = tabKey;
            _browsingFolder = null;
            UpdateTabHighlight();

            bool dockBottom = string.Equals(_cfg.DockPosition, "bottom", StringComparison.OrdinalIgnoreCase);
            if (wasCollapsed) {
                _rootStack.Children.Clear();
                if (dockBottom) {
                    _popoverCard.Margin = new Thickness(0, 0, 0, 10);
                    _rootStack.Children.Add(_popoverCard); _rootStack.Children.Add(_pillBorder);
                } else {
                    _popoverCard.Margin = new Thickness(0, 10, 0, 0);
                    _rootStack.Children.Add(_pillBorder); _rootStack.Children.Add(_popoverCard);
                }
                _popoverCard.Visibility = Visibility.Visible;
                Topmost = true;
            }

            RefreshActivePanel();
            Activate();

            if (wasCollapsed) {
                var fade = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(110)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } };
                _popoverCard.BeginAnimation(OpacityProperty, fade);
            } else {
                _popoverCard.BeginAnimation(OpacityProperty, null);
                _popoverCard.Opacity = 1;
            }
        }

        public void Collapse() {
            _activeTab = null;
            _browsingFolder = null;
            UpdateTabHighlight();
            _popoverCard.BeginAnimation(OpacityProperty, null);
            _popoverCard.Visibility = Visibility.Collapsed;
            _popoverCard.Opacity = 0;
            Topmost = false;
            UpdateLayout();
            PositionWindow();
            IntPtr hwnd = new WindowInteropHelper(this).Handle;
            if (hwnd != IntPtr.Zero) Win32Interop.SetWindowPos(hwnd, Win32Interop.HWND_BOTTOM, 0, 0, 0, 0,
                Win32Interop.SWP_NOMOVE | Win32Interop.SWP_NOSIZE | Win32Interop.SWP_NOACTIVATE);
        }

        void PositionWindow() {
            var area = Win32Interop.GetMonitorWorkAreaDips(this, _cfg.MonitorIndex);
            UpdateLayout();
            double w = ActualWidth > 0 ? ActualWidth : 380;
            double h = ActualHeight > 0 ? ActualHeight : 80;
            bool dockBottom = string.Equals(_cfg.DockPosition, "bottom", StringComparison.OrdinalIgnoreCase);
            Left = area.Left + (area.Width - w) / 2.0;
            Top = dockBottom ? (area.Bottom - h - 4) : (area.Top + 6);
            UpdateGlassRefraction();
        }

        string CleanDisplayName(string filePath) {
            string name = Path.GetFileNameWithoutExtension(filePath);
            if (name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) name = name.Substring(0, name.Length - 4);
            return name;
        }

        string ResolveDropFolder(string tabKey) {
            if (tabKey == "pinned") return _cfg.PinnedFolder;
            if (tabKey == "games")  return _cfg.GamesFolder;
            if (tabKey == "apps")   return _userDesk;
            if ((tabKey == "docs" || tabKey == "inbox") && !string.IsNullOrEmpty(_browsingFolder)) return _browsingFolder;
            return _userDesk;
        }

        void AddExternalFiles(string[] droppedPaths, string destDir) {
            if (droppedPaths == null || droppedPaths.Length == 0 || string.IsNullOrEmpty(destDir)) return;
            Directory.CreateDirectory(destDir);
            bool isAppTarget = destDir.Equals(_cfg.PinnedFolder, StringComparison.OrdinalIgnoreCase)
                            || destDir.Equals(_cfg.GamesFolder, StringComparison.OrdinalIgnoreCase);
            foreach (var src in droppedPaths) {
                try {
                    if (!File.Exists(src)) continue;
                    string ext = Path.GetExtension(src).ToLowerInvariant();
                    string fn = Path.GetFileName(src);
                    if (_hiddenApps.Remove(fn)) SaveHiddenApps();
                    if (isAppTarget) {
                        if (ext == ".lnk") File.Copy(src, Path.Combine(destDir, fn), true);
                        else if (ext == ".exe") Win32Interop.CreateShortcut(Path.Combine(destDir, Path.GetFileNameWithoutExtension(src) + ".lnk"), src);
                        else File.Copy(src, Path.Combine(destDir, fn), true);
                    } else {
                        string dst = Path.Combine(destDir, fn);
                        if (!Path.GetFullPath(src).Equals(Path.GetFullPath(dst), StringComparison.OrdinalIgnoreCase)) File.Copy(src, dst, true);
                    }
                } catch { }
            }
            RefreshActivePanel();
        }

        void PromptAddFile(string destDir, string filter) {
            _suppressDeactivate = true;
            try {
                var dlg = new OpenFileDialog { Filter = filter, Multiselect = true, DereferenceLinks = false };
                if (dlg.ShowDialog() == true) AddExternalFiles(dlg.FileNames, destDir);
            } finally { _suppressDeactivate = false; Activate(); }
        }

        void RemoveFromAllApps(string fullPath) {
            string fn = Path.GetFileName(fullPath);
            bool deleted = false;
            try {
                if (Path.GetExtension(fullPath).Equals(".lnk", StringComparison.OrdinalIgnoreCase) && File.Exists(fullPath)) {
                    File.Delete(fullPath); deleted = true;
                }
            } catch { }
            if (!deleted) { _hiddenApps.Add(fn); SaveHiddenApps(); }
            RefreshActivePanel();
        }

        void MoveItemToFolder(string srcPath, string destDir) {
            try {
                Directory.CreateDirectory(destDir);
                string name = Path.GetFileName(srcPath);
                string dst = Path.Combine(destDir, name);
                bool isDir = Directory.Exists(srcPath);
                if (File.Exists(dst) || Directory.Exists(dst)) {
                    string baseName = isDir ? name : Path.GetFileNameWithoutExtension(name);
                    string ext = isDir ? "" : Path.GetExtension(name);
                    int i = 2;
                    do { dst = Path.Combine(destDir, string.Format("{0}_{1}{2}", baseName, i, ext)); i++; } while (File.Exists(dst) || Directory.Exists(dst));
                }
                if (isDir) Directory.Move(srcPath, dst); else File.Move(srcPath, dst);
            } catch { }
            RefreshActivePanel();
        }

        // ---- Panels ----
        UIElement BuildPinnedPanel() {
            Directory.CreateDirectory(_cfg.PinnedFolder);
            string scope = "tab:pinned";
            var rawItems = new List<Tuple<string, string, string, string>>();
            foreach (var f in Directory.GetFiles(_cfg.PinnedFolder).Where(f => !Path.GetFileName(f).Equals("desktop.ini", StringComparison.OrdinalIgnoreCase))) {
                rawItems.Add(Tuple.Create(Path.GetFileName(f), CleanDisplayName(f), f, ""));
            }
            rawItems.Add(Tuple.Create("::computer", I18n.T("this_pc"),     "shell:MyComputerFolder", "computer"));
            rawItems.Add(Tuple.Create("::recycle",  I18n.T("recycle_bin"), "shell:RecycleBinFolder", "recycle"));

            var ordered = ApplyCustomOrder(scope, rawItems, x => x.Item1);
            var keys = ordered.Select(x => x.Item1).ToList();

            var root = new StackPanel();
            root.Children.Add(MakeHeaderWithActions(I18n.T("hdr_pinned"), _accentColor, new[] {
                Tuple.Create(I18n.T("btn_add"), (Action)(() => PromptAddFile(_cfg.PinnedFolder, "Apps (*.lnk;*.exe)|*.lnk;*.exe|All Files (*.*)|*.*"))),
                Tuple.Create(I18n.T("btn_open_dir"), (Action)(() => LaunchPath(_cfg.PinnedFolder)))
            }));

            var grid = new UniformGrid { Columns = 6, Margin = new Thickness(0, 10, 0, 2) };
            foreach (var it in ordered) grid.Children.Add(MakeAppTile(scope, keys, it.Item1, it.Item2, it.Item3, it.Item4, true, false));
            root.Children.Add(grid);
            return root;
        }

        UIElement BuildGamesPanel() {
            Directory.CreateDirectory(_cfg.GamesFolder);
            string scope = "tab:games";
            var files = Directory.GetFiles(_cfg.GamesFolder)
                .Where(f => !Path.GetFileName(f).Equals("desktop.ini", StringComparison.OrdinalIgnoreCase))
                .OrderBy(f => Path.GetFileName(f), StringComparer.OrdinalIgnoreCase).ToList();
            files = ApplyCustomOrder(scope, files, f => Path.GetFileName(f));
            var keys = files.Select(f => Path.GetFileName(f)).ToList();

            var root = new StackPanel();
            root.Children.Add(MakeHeaderWithActions(I18n.T("hdr_games"), Color.FromRgb(155, 158, 194), new[] {
                Tuple.Create(I18n.T("btn_add_game"), (Action)(() => PromptAddFile(_cfg.GamesFolder, "Games (*.lnk;*.exe)|*.lnk;*.exe|All Files (*.*)|*.*"))),
                Tuple.Create(I18n.T("btn_open_dir"), (Action)(() => LaunchPath(_cfg.GamesFolder)))
            }));

            if (files.Count == 0) {
                root.Children.Add(new TextBlock { Text = I18n.T("empty_games"), Foreground = Br("#738593"), FontSize = 12, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 28, 0, 22) });
            } else {
                var grid = new UniformGrid { Columns = 6, Margin = new Thickness(0, 10, 0, 2) };
                foreach (var f in files) grid.Children.Add(MakeAppTile(scope, keys, Path.GetFileName(f), CleanDisplayName(f), f, "", false, true));
                root.Children.Add(grid);
            }
            return root;
        }

        UIElement BuildAllAppsPanel() {
            string scopeMain = "tab:apps_main";
            var outer = new StackPanel();
            outer.Children.Add(MakeHeaderWithActions(I18n.T("hdr_apps"), Color.FromRgb(137, 164, 184), new[] {
                Tuple.Create(I18n.T("btn_add"), (Action)(() => PromptAddFile(_userDesk, "Apps (*.lnk;*.exe)|*.lnk;*.exe|All Files (*.*)|*.*")))
            }));

            var sv = new ScrollViewer { MaxHeight = 460, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Margin = new Thickness(0, 8, -6, 0), Padding = new Thickness(0, 0, 6, 0) };
            var body = new StackPanel();

            var g1List = new List<string>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var dir in new[] { _userDesk, _pubDesk }) {
                if (!Directory.Exists(dir)) continue;
                foreach (var f in Directory.GetFiles(dir)) {
                    string fn = Path.GetFileName(f);
                    string ext = Path.GetExtension(f).ToLowerInvariant();
                    if ((ext != ".lnk" && ext != ".exe") || _hiddenApps.Contains(fn)) continue;
                    if (seen.Add(fn)) g1List.Add(f);
                }
            }
            g1List.Sort((a, b) => string.Compare(CleanDisplayName(a), CleanDisplayName(b), StringComparison.OrdinalIgnoreCase));
            g1List = ApplyCustomOrder(scopeMain, g1List, f => Path.GetFileName(f));
            var keys1 = g1List.Select(f => Path.GetFileName(f)).ToList();

            body.Children.Add(MakeSubLabel(I18n.T("sub_main_apps")));
            var g1 = new UniformGrid { Columns = 6, Margin = new Thickness(0, 4, 0, 10) };
            foreach (var f in g1List) g1.Children.Add(MakeAppTile(scopeMain, keys1, Path.GetFileName(f), CleanDisplayName(f), f, "", false, false));
            body.Children.Add(g1);

            if (_cfg.ExtraAppFolders != null && _cfg.ExtraAppFolders.Count > 0) {
                var extraFiles = new List<string>();
                foreach (var ed in _cfg.ExtraAppFolders) {
                    if (string.IsNullOrEmpty(ed) || !Directory.Exists(ed)) continue;
                    foreach (var f in Directory.GetFiles(ed)) {
                        string fn = Path.GetFileName(f);
                        string ext = Path.GetExtension(f).ToLowerInvariant();
                        if ((ext == ".lnk" || ext == ".exe") && !_hiddenApps.Contains(fn) && seen.Add(fn)) extraFiles.Add(f);
                    }
                }
                if (extraFiles.Count > 0) {
                    extraFiles = ApplyCustomOrder("tab:apps_extra", extraFiles, f => Path.GetFileName(f));
                    var ek = extraFiles.Select(f => Path.GetFileName(f)).ToList();
                    body.Children.Add(new Border { Height = 1, Background = Br("#1AFFFFFF"), Margin = new Thickness(0, 2, 0, 10) });
                    body.Children.Add(MakeSubLabel(I18n.T("sub_extra_apps")));
                    var g2 = new UniformGrid { Columns = 6, Margin = new Thickness(0, 4, 0, 4) };
                    foreach (var f in extraFiles) g2.Children.Add(MakeAppTile("tab:apps_extra", ek, Path.GetFileName(f), CleanDisplayName(f), f, "", false, false));
                    body.Children.Add(g2);
                }
            }
            sv.Content = body; outer.Children.Add(sv); return outer;
        }

        UIElement BuildDocsPanel() {
            var outer = new StackPanel();
            string openTarget = (!string.IsNullOrEmpty(_cfg.FeaturedDocsFolder) && Directory.Exists(_cfg.FeaturedDocsFolder)) ? _cfg.FeaturedDocsFolder : _userDesk;
            outer.Children.Add(MakeHeaderWithActions(I18n.T("hdr_docs"), _accentColor, new[] {
                Tuple.Create(I18n.T("btn_open_dir"), (Action)(() => LaunchPath(openTarget)))
            }));

            var sv = new ScrollViewer { MaxHeight = 470, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Margin = new Thickness(0, 8, -6, 0), Padding = new Thickness(0, 0, 6, 0) };
            var body = new StackPanel();

            if (!string.IsNullOrEmpty(_cfg.FeaturedDocsFolder) && Directory.Exists(_cfg.FeaturedDocsFolder)) {
                body.Children.Add(MakeSubLabel(Path.GetFileName(_cfg.FeaturedDocsFolder)));
                var featDirs = ApplyCustomOrder("docs:featured", Directory.GetDirectories(_cfg.FeaturedDocsFolder).OrderBy(d => Path.GetFileName(d)), d => Path.GetFileName(d));
                var featKeys = featDirs.Select(d => Path.GetFileName(d)).ToList();
                var featGrid = new UniformGrid { Columns = 2, Margin = new Thickness(0, 4, 0, 12) };
                foreach (var dir in featDirs) {
                    int cnt = 0; try { cnt = Directory.GetFileSystemEntries(dir).Length; } catch { }
                    featGrid.Children.Add(MakeFolderCard("docs:featured", featKeys, Path.GetFileName(dir), dir, I18n.F("items_count", cnt), true));
                }
                body.Children.Add(featGrid);
                body.Children.Add(new Border { Height = 1, Background = Br("#1EFFFFFF"), Margin = new Thickness(0, 0, 0, 10) });
            }

            body.Children.Add(MakeSubLabel(I18n.T("sub_folders")));
            var docDirs = ApplyCustomOrder("docs:archive", GetManagedDocFolders(), d => Path.GetFileName(d));
            var docKeys = docDirs.Select(d => Path.GetFileName(d)).ToList();
            if (docDirs.Count == 0) {
                body.Children.Add(new TextBlock { Text = I18n.T("empty_folder"), Foreground = Br("#738593"), FontSize = 12, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 20, 0, 20) });
            } else {
                var archGrid = new UniformGrid { Columns = 2, Margin = new Thickness(0, 4, 0, 2) };
                foreach (var full in docDirs) {
                    int cnt = 0;
                    try { cnt = Directory.GetFileSystemEntries(full).Count(f => !Path.GetFileName(f).Equals("desktop.ini", StringComparison.OrdinalIgnoreCase)); } catch { }
                    archGrid.Children.Add(MakeFolderCard("docs:archive", docKeys, Path.GetFileName(full), full, I18n.F("items_count", cnt), false));
                }
                body.Children.Add(archGrid);
            }

            sv.Content = body; outer.Children.Add(sv); return outer;
        }

        UIElement BuildInboxPanel() {
            string scopeDesk = "tab:inbox";
            var deskEntries = ApplyCustomOrder(scopeDesk, GetUnclassifiedDesktopEntries(), p => Path.GetFileName(p));
            var deskKeys = deskEntries.Select(p => Path.GetFileName(p)).ToList();
            var dlEntries = GetRecentDownloads();

            var outer = new StackPanel();
            outer.Children.Add(MakeHeaderWithActions(I18n.T("hdr_inbox"), Color.FromRgb(148, 168, 184), new[] {
                Tuple.Create(I18n.T("btn_open_dl"), (Action)(() => LaunchPath(_dlDir))),
                Tuple.Create(I18n.T("btn_open_desk"), (Action)(() => LaunchPath(_userDesk)))
            }));

            var sv = new ScrollViewer { MaxHeight = 470, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Margin = new Thickness(0, 8, -6, 0), Padding = new Thickness(0, 0, 6, 0) };
            var body = new StackPanel();

            body.Children.Add(MakeSubLabel(deskEntries.Count > 0 ? string.Format("{0} ({1})", I18n.T("sub_desk_inbox"), deskEntries.Count) : I18n.T("sub_desk_inbox")));
            if (deskEntries.Count == 0) {
                body.Children.Add(new TextBlock { Text = I18n.T("empty_desk"), Foreground = Br("#6F808D"), FontSize = 11.5, Margin = new Thickness(6, 6, 0, 10) });
            } else {
                foreach (var full in deskEntries) {
                    bool isDir = Directory.Exists(full);
                    body.Children.Add(MakeTriageRow(scopeDesk, deskKeys, Path.GetFileName(full), full, GetEntryMeta(full, isDir, false), isDir, true));
                }
            }

            body.Children.Add(new Border { Height = 1, Background = Br("#1EFFFFFF"), Margin = new Thickness(0, 8, 0, 8) });

            string dlLabel = I18n.F("sub_recent_dl", _cfg.RecentDownloadsHours);
            body.Children.Add(MakeSubLabel(dlEntries.Count > 0 ? string.Format("{0} ({1})", dlLabel, dlEntries.Count) : dlLabel));
            if (dlEntries.Count == 0) {
                body.Children.Add(new TextBlock { Text = I18n.F("empty_dl", _cfg.RecentDownloadsHours), Foreground = Br("#6F808D"), FontSize = 11.5, Margin = new Thickness(6, 6, 0, 6) });
            } else {
                var dlKeys = dlEntries.Select(p => Path.GetFileName(p)).ToList();
                foreach (var full in dlEntries) {
                    bool isDir = Directory.Exists(full);
                    body.Children.Add(MakeTriageRow("tab:downloads", dlKeys, Path.GetFileName(full), full, GetEntryMeta(full, isDir, true), isDir, false));
                }
            }

            sv.Content = body; outer.Children.Add(sv); return outer;
        }

        UIElement BuildQuickNotesPanel() {
            var outer = new StackPanel();
            string noteDir = Path.GetDirectoryName(_cfg.QuickNoteFile);
            outer.Children.Add(MakeHeaderWithActions(I18n.T("hdr_notes"), _accentColor, new[] {
                Tuple.Create(I18n.T("btn_open_vault"), (Action)(() => { if (!string.IsNullOrEmpty(noteDir)) { Directory.CreateDirectory(noteDir); LaunchPath(noteDir); } })),
                Tuple.Create(I18n.T("btn_open_md"), (Action)(() => {
                    if (!string.IsNullOrEmpty(_cfg.MarkdownAppPath) && File.Exists(_cfg.MarkdownAppPath)) LaunchPath(_cfg.MarkdownAppPath);
                    else { EnsureNoteFile(); LaunchPath(_cfg.QuickNoteFile); }
                }))
            }));

            var inputDock = new DockPanel { Margin = new Thickness(0, 10, 0, 10) };
            var tb = new TextBox {
                Background = Br("#1EFFFFFF"), Foreground = Br("#F0F4F8"), CaretBrush = BrC(_accentColor, 255),
                BorderBrush = Br("#30FFFFFF"), BorderThickness = new Thickness(1), FontSize = 12.5,
                Padding = new Thickness(10, 7, 10, 7), VerticalContentAlignment = VerticalAlignment.Center
            };
            var saveBtn = new Button {
                Content = I18n.T("btn_save_note"), Foreground = Br("#FFFFFF"), Background = BrC(_accentColor, 165),
                BorderThickness = new Thickness(0), FontSize = 12, Padding = new Thickness(16, 7, 16, 7),
                Margin = new Thickness(8, 0, 0, 0), Cursor = Cursors.Hand, Style = MakePillButtonStyle(true)
            };
            Action doSave = () => {
                if (!string.IsNullOrWhiteSpace(tb.Text)) { AppendQuickNote(tb.Text); RefreshActivePanel(); }
            };
            saveBtn.Click += (s, e) => doSave();
            tb.KeyDown += (s, e) => { if (e.Key == Key.Enter) { doSave(); e.Handled = true; } };
            tb.Loaded += (s, e) => { tb.Focus(); Keyboard.Focus(tb); };

            DockPanel.SetDock(saveBtn, Dock.Right);
            inputDock.Children.Add(saveBtn); inputDock.Children.Add(tb);
            outer.Children.Add(inputDock);

            var sv = new ScrollViewer { MaxHeight = 320, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Margin = new Thickness(0, 0, -6, 0), Padding = new Thickness(0, 0, 6, 0) };
            var listPanel = new StackPanel();
            var noteLines = new List<string>();
            try {
                if (File.Exists(_cfg.QuickNoteFile))
                    noteLines = File.ReadAllLines(_cfg.QuickNoteFile, Encoding.UTF8).Where(l => l.TrimStart().StartsWith("- ")).Take(15).ToList();
            } catch { }

            if (noteLines.Count == 0) {
                listPanel.Children.Add(new TextBlock { Text = I18n.T("empty_notes"), Foreground = Br("#738593"), FontSize = 12, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 18, 0, 18) });
            } else {
                foreach (var rawLine in noteLines) {
                    string captured = rawLine;
                    string display = rawLine.TrimStart().Substring(2).Replace("**", "");
                    var rowBtn = new Button {
                        Content = new TextBlock { Text = display, Foreground = Br("#DCE4EB"), FontSize = 12, TextWrapping = TextWrapping.Wrap },
                        HorizontalContentAlignment = HorizontalAlignment.Left, Background = Br("#12FFFFFF"), BorderThickness = new Thickness(0),
                        Padding = new Thickness(12, 8, 12, 8), Margin = new Thickness(0, 2.5, 0, 2.5), Cursor = Cursors.Hand, Style = MakeCardStyle(false)
                    };
                    rowBtn.Click += (s, e) => { try { Clipboard.SetText(display); } catch { } };
                    rowBtn.MouseRightButtonUp += (s, e) => {
                        _suppressDeactivate = true;
                        var cm = new ContextMenu(); cm.Closed += (cs, ce) => { _suppressDeactivate = false; };
                        var mCopy = new MenuItem { Header = I18n.T("ctx_copy") }; mCopy.Click += (ms, me) => { try { Clipboard.SetText(display); } catch { } };
                        var mDel = new MenuItem { Header = I18n.T("ctx_del_note") }; mDel.Click += (ms, me) => DeleteQuickNote(captured);
                        cm.Items.Add(mCopy); cm.Items.Add(mDel); cm.PlacementTarget = rowBtn; cm.IsOpen = true; e.Handled = true;
                    };
                    listPanel.Children.Add(rowBtn);
                }
            }
            sv.Content = listPanel; outer.Children.Add(sv); return outer;
        }

        void EnsureNoteFile() {
            try {
                string dir = Path.GetDirectoryName(_cfg.QuickNoteFile);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                if (!File.Exists(_cfg.QuickNoteFile)) File.WriteAllText(_cfg.QuickNoteFile, "# Quick Notes\r\n\r\n", Encoding.UTF8);
            } catch { }
        }
        void AppendQuickNote(string text) {
            try {
                EnsureNoteFile();
                string line = string.Format("- **{0}** {1}", DateTime.Now.ToString("yyyy-MM-dd HH:mm"), text.Trim());
                var lines = File.ReadAllLines(_cfg.QuickNoteFile, Encoding.UTF8).ToList();
                int insertAt = lines.FindIndex(l => l.StartsWith("- "));
                if (insertAt < 0) lines.Add(line); else lines.Insert(insertAt, line);
                File.WriteAllLines(_cfg.QuickNoteFile, lines, Encoding.UTF8);
            } catch { }
        }
        void DeleteQuickNote(string exactLine) {
            try {
                if (!File.Exists(_cfg.QuickNoteFile)) return;
                var lines = File.ReadAllLines(_cfg.QuickNoteFile, Encoding.UTF8).ToList();
                int idx = lines.FindIndex(l => l == exactLine);
                if (idx >= 0) { lines.RemoveAt(idx); File.WriteAllLines(_cfg.QuickNoteFile, lines, Encoding.UTF8); }
            } catch { }
            RefreshActivePanel();
        }

        UIElement BuildSingleFolderView(string folderPath) {
            string scope = "folder:" + folderPath;
            var outer = new StackPanel();
            var topBar = new DockPanel { Margin = new Thickness(2, 0, 2, 8) };
            var backBtn = new Button {
                Content = I18n.T("btn_back"), Foreground = BrC(_accentColor, 240), Background = Br("#1EFFFFFF"),
                BorderThickness = new Thickness(0), FontSize = 11.5, Padding = new Thickness(10, 4, 10, 4),
                Margin = new Thickness(0, 0, 10, 0), Cursor = Cursors.Hand, Style = MakePillButtonStyle(true)
            };
            backBtn.Click += (s, e) => {
                string parent = Path.GetDirectoryName(folderPath);
                if (!string.IsNullOrEmpty(parent) &&
                    !parent.Equals(_userDesk, StringComparison.OrdinalIgnoreCase) &&
                    !parent.Equals(_dlDir, StringComparison.OrdinalIgnoreCase) &&
                    (string.IsNullOrEmpty(_cfg.FeaturedDocsFolder) || !parent.Equals(_cfg.FeaturedDocsFolder, StringComparison.OrdinalIgnoreCase)) &&
                    parent.StartsWith(_userDesk, StringComparison.OrdinalIgnoreCase)) {
                    _browsingFolder = parent;
                } else { _browsingFolder = null; }
                RefreshActivePanel();
            };

            var rightBtns = new StackPanel { Orientation = Orientation.Horizontal };
            rightBtns.Children.Add(MakeSmallHeaderBtn(I18n.T("btn_add_file"), () => PromptAddFile(folderPath, "All Files (*.*)|*.*")));
            rightBtns.Children.Add(MakeSmallHeaderBtn(I18n.T("btn_open_explorer"), () => LaunchPath(folderPath)));
            DockPanel.SetDock(rightBtns, Dock.Right);

            var titleStack = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            titleStack.Children.Add(backBtn);
            titleStack.Children.Add(new TextBlock { Text = Path.GetFileName(folderPath), Foreground = Br("#F0ECE4"), FontSize = 13.5, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center });
            topBar.Children.Add(rightBtns); topBar.Children.Add(titleStack); outer.Children.Add(topBar);

            var entries = new List<string>();
            if (Directory.Exists(folderPath)) {
                entries = Directory.GetFileSystemEntries(folderPath)
                    .Where(p => !Path.GetFileName(p).Equals("desktop.ini", StringComparison.OrdinalIgnoreCase))
                    .OrderByDescending(p => Directory.Exists(p)).ThenBy(p => Path.GetFileName(p), StringComparer.OrdinalIgnoreCase).ToList();
            }
            entries = ApplyCustomOrder(scope, entries, p => Path.GetFileName(p));
            var keys = entries.Select(p => Path.GetFileName(p)).ToList();

            var sv = new ScrollViewer { MaxHeight = 450, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Margin = new Thickness(0, 0, -6, 0), Padding = new Thickness(0, 0, 6, 0) };
            var listPanel = new StackPanel();
            if (entries.Count == 0) {
                listPanel.Children.Add(new TextBlock { Text = I18n.T("empty_folder"), Foreground = Br("#7D8E9B"), FontSize = 12, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 36, 0, 36) });
            } else {
                foreach (var full in entries) {
                    bool isDir = Directory.Exists(full);
                    listPanel.Children.Add(MakeTriageRow(scope, keys, Path.GetFileName(full), full, GetEntryMeta(full, isDir, false), isDir, true));
                }
            }
            sv.Content = listPanel; outer.Children.Add(sv); return outer;
        }

        // ---- Widget Helpers ----
        string FormatRelativeTime(DateTime dt) {
            var span = DateTime.Now - dt;
            if (span.TotalMinutes < 1) return I18n.T("just_now");
            if (span.TotalMinutes < 60) return I18n.F("mins_ago", (int)span.TotalMinutes);
            if (span.TotalHours < 24) return I18n.F("hours_ago", (int)span.TotalHours);
            return I18n.F("yesterday", dt.ToString("HH:mm"));
        }

        string GetEntryMeta(string full, bool isDir, bool withTime) {
            try {
                if (isDir) return I18n.F("items_count", Directory.GetFileSystemEntries(full).Length) + " ›";
                var fi = new FileInfo(full);
                string sz = fi.Length >= 1048576 ? string.Format("{0:F1} MB", fi.Length / 1048576.0) : string.Format("{0} KB", Math.Max(1, fi.Length / 1024));
                return withTime ? (FormatRelativeTime(fi.LastWriteTime) + " · " + sz) : sz;
            } catch { return ""; }
        }

        UIElement MakeHeaderWithActions(string title, Color dotColor, Tuple<string, Action>[] actions) {
            var dock = new DockPanel { Margin = new Thickness(2, 0, 2, 2) };
            var right = new StackPanel { Orientation = Orientation.Horizontal };
            foreach (var a in actions) right.Children.Add(MakeSmallHeaderBtn(a.Item1, a.Item2));
            DockPanel.SetDock(right, Dock.Right);

            var left = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            left.Children.Add(new Ellipse { Width = 6, Height = 6, Fill = BrC(dotColor, 255), Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center });
            left.Children.Add(new TextBlock { Text = title, Foreground = Br("#F0ECE4"), FontSize = 13, FontWeight = FontWeights.SemiBold });
            dock.Children.Add(right); dock.Children.Add(left); return dock;
        }

        Button MakeSmallHeaderBtn(string label, Action onClick) {
            var b = new Button {
                Content = label, Foreground = Br("#A9BCC9"), Background = Br("#16FFFFFF"), BorderThickness = new Thickness(0),
                FontSize = 11, Padding = new Thickness(9, 3, 9, 3), Margin = new Thickness(6, 0, 0, 0), Cursor = Cursors.Hand, Style = MakePillButtonStyle(false)
            };
            b.Click += (s, e) => onClick(); return b;
        }

        TextBlock MakeSubLabel(string text) {
            return new TextBlock { Text = text, Foreground = Br("#8FA1AE"), FontSize = 11, FontWeight = FontWeights.SemiBold, Margin = new Thickness(4, 2, 0, 2) };
        }

        void AttachDragReorder(FrameworkElement el, string scope, List<string> allKeys, string itemKey) {
            el.AllowDrop = true;
            el.PreviewMouseLeftButtonDown += (s, e) => { _dragStartPt = e.GetPosition(null); _dragItemKey = itemKey; _dragScopeKey = scope; };
            el.PreviewMouseMove += (s, e) => {
                if (e.LeftButton == MouseButtonState.Pressed && _dragItemKey == itemKey && _dragScopeKey == scope && !_isDragging) {
                    Point pos = e.GetPosition(null);
                    if (Math.Abs(pos.X - _dragStartPt.X) > 7 || Math.Abs(pos.Y - _dragStartPt.Y) > 7) {
                        _isDragging = true;
                        try { DragDrop.DoDragDrop(el, new DataObject("MistyBarItem", scope + "\t" + itemKey), DragDropEffects.Move); }
                        finally { _isDragging = false; _dragItemKey = null; }
                    }
                }
            };
            el.DragOver += (s, e) => {
                if (e.Data.GetDataPresent("MistyBarItem")) {
                    string payload = e.Data.GetData("MistyBarItem") as string;
                    if (payload != null && payload.StartsWith(scope + "\t")) { e.Effects = DragDropEffects.Move; e.Handled = true; }
                }
            };
            el.Drop += (s, e) => {
                if (e.Data.GetDataPresent("MistyBarItem")) {
                    string payload = e.Data.GetData("MistyBarItem") as string;
                    if (payload != null && payload.StartsWith(scope + "\t")) {
                        ReorderInScope(scope, allKeys, payload.Substring(scope.Length + 1), itemKey); e.Handled = true;
                    }
                }
            };
        }

        Button MakeAppTile(string scope, List<string> allKeys, string key, string label, string path, string special, bool isPinnedTab, bool isGameTab) {
            var stack = new StackPanel { Orientation = Orientation.Vertical, HorizontalAlignment = HorizontalAlignment.Center };
            var img = new System.Windows.Controls.Image { Width = 34, Height = 34, Margin = new Thickness(0, 4, 0, 6), HorizontalAlignment = HorizontalAlignment.Center };
            RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
            _icons.BindAsync(img, Dispatcher, path, special);
            stack.Children.Add(img);
            stack.Children.Add(new TextBlock { Text = label, Foreground = Br("#DDE5EB"), FontSize = 11, TextAlignment = TextAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = 88 });

            var b = new Button { Content = stack, Background = HitTransparent, BorderThickness = new Thickness(0), Padding = new Thickness(6), Margin = new Thickness(2, 2, 2, 4), Cursor = Cursors.Hand, Style = MakeTileStyle(12) };
            b.Click += (s, e) => LaunchPath(path);
            AttachDragReorder(b, scope, allKeys, key);

            b.MouseRightButtonUp += (s, e) => {
                _suppressDeactivate = true;
                var cm = new ContextMenu(); cm.Closed += (cs, ce) => { _suppressDeactivate = false; };
                var mOpen = new MenuItem { Header = I18n.T("ctx_open") }; mOpen.Click += (ms, me) => LaunchPath(path); cm.Items.Add(mOpen);
                cm.Items.Add(new Separator());
                var mTop = new MenuItem { Header = I18n.T("ctx_pin_top") };   mTop.Click += (ms, me) => MoveStepInScope(scope, allKeys, key, 0, true);
                var mPre = new MenuItem { Header = I18n.T("ctx_move_prev") }; mPre.Click += (ms, me) => MoveStepInScope(scope, allKeys, key, -1, false);
                var mNxt = new MenuItem { Header = I18n.T("ctx_move_next") }; mNxt.Click += (ms, me) => MoveStepInScope(scope, allKeys, key, 1, false);
                cm.Items.Add(mTop); cm.Items.Add(mPre); cm.Items.Add(mNxt);

                if (string.IsNullOrEmpty(special) && File.Exists(path)) {
                    cm.Items.Add(new Separator());
                    if (!isPinnedTab) { var mPin = new MenuItem { Header = I18n.T("ctx_pin_to_freq") }; mPin.Click += (ms, me) => AddExternalFiles(new[] { path }, _cfg.PinnedFolder); cm.Items.Add(mPin); }
                    if (!isGameTab)   { var mGam = new MenuItem { Header = I18n.T("ctx_add_to_games") }; mGam.Click += (ms, me) => AddExternalFiles(new[] { path }, _cfg.GamesFolder); cm.Items.Add(mGam); }
                    var mRem = new MenuItem { Header = I18n.T("ctx_remove") };
                    if (isPinnedTab || isGameTab) mRem.Click += (ms, me) => { try { File.Delete(path); } catch { } RefreshActivePanel(); };
                    else mRem.Click += (ms, me) => RemoveFromAllApps(path);
                    cm.Items.Add(mRem);
                }
                cm.PlacementTarget = b; cm.IsOpen = true; e.Handled = true;
            };
            return b;
        }

        Button MakeFolderCard(string scope, List<string> allKeys, string label, string path, string meta, bool warmHover) {
            var dock = new DockPanel { VerticalAlignment = VerticalAlignment.Center };
            var metaTb = new TextBlock { Text = meta, Foreground = Br("#8596A3"), FontSize = 11, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 2, 0) };
            DockPanel.SetDock(metaTb, Dock.Right); dock.Children.Add(metaTb);

            var left = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            var img = new System.Windows.Controls.Image { Width = 22, Height = 22, Margin = new Thickness(0, 0, 10, 0) };
            RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
            _icons.BindAsync(img, Dispatcher, path, "");
            left.Children.Add(img);
            left.Children.Add(new TextBlock { Text = label, Foreground = Br("#E6ECF0"), FontSize = 12.2, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = 210 });
            dock.Children.Add(left);

            var b = new Button { Content = dock, HorizontalContentAlignment = HorizontalAlignment.Stretch, Background = Br("#14FFFFFF"), BorderThickness = new Thickness(0), Padding = new Thickness(12, 8, 12, 8), Margin = new Thickness(4, 3, 4, 3), Cursor = Cursors.Hand, Style = MakeCardStyle(warmHover) };
            b.Click += (s, e) => { _browsingFolder = path; RefreshActivePanel(); };
            AttachDragReorder(b, scope, allKeys, label);

            b.MouseRightButtonUp += (s, e) => {
                _suppressDeactivate = true;
                var cm = new ContextMenu(); cm.Closed += (cs, ce) => { _suppressDeactivate = false; };
                var mIn = new MenuItem { Header = I18n.T("ctx_open_in_bar") };   mIn.Click += (ms, me) => { _browsingFolder = path; RefreshActivePanel(); };
                var mEx = new MenuItem { Header = I18n.T("ctx_open_explorer") }; mEx.Click += (ms, me) => LaunchPath(path);
                var mTp = new MenuItem { Header = I18n.T("ctx_pin_top") };       mTp.Click += (ms, me) => MoveStepInScope(scope, allKeys, label, 0, true);
                cm.Items.Add(mIn); cm.Items.Add(mEx); cm.Items.Add(new Separator()); cm.Items.Add(mTp);
                cm.PlacementTarget = b; cm.IsOpen = true; e.Handled = true;
            };
            return b;
        }

        Button MakeTriageRow(string scope, List<string> allKeys, string fileName, string fullPath, string meta, bool isDir, bool allowReorder) {
            var dock = new DockPanel { VerticalAlignment = VerticalAlignment.Center };
            var metaTb = new TextBlock { Text = meta, Foreground = Br("#7F92A0"), FontSize = 11, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 4, 0) };
            DockPanel.SetDock(metaTb, Dock.Right); dock.Children.Add(metaTb);

            var left = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            if (allowReorder) left.Children.Add(new TextBlock { Text = "⋮⋮", Foreground = Br("#46FFFFFF"), FontSize = 11, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) });
            var img = new System.Windows.Controls.Image { Width = 20, Height = 20, Margin = new Thickness(0, 0, 10, 0) };
            RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
            _icons.BindAsync(img, Dispatcher, fullPath, "");
            left.Children.Add(img);
            left.Children.Add(new TextBlock { Text = fileName, Foreground = isDir ? BrC(_accentColor, 240) : Br("#E4EAEF"), FontSize = 12.2, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = 430 });
            dock.Children.Add(left);

            var b = new Button { Content = dock, HorizontalContentAlignment = HorizontalAlignment.Stretch, Background = Br("#12FFFFFF"), BorderThickness = new Thickness(0), Padding = new Thickness(10, 7, 10, 7), Margin = new Thickness(2, 2.5, 2, 2.5), Cursor = Cursors.Hand, Style = MakeCardStyle(isDir) };
            b.Click += (s, e) => { if (isDir) { _browsingFolder = fullPath; RefreshActivePanel(); } else LaunchPath(fullPath); };
            if (allowReorder) AttachDragReorder(b, scope, allKeys, fileName);

            b.MouseRightButtonUp += (s, e) => {
                _suppressDeactivate = true;
                var cm = new ContextMenu(); cm.Closed += (cs, ce) => { _suppressDeactivate = false; };
                var mOpen = new MenuItem { Header = I18n.T("ctx_open") }; mOpen.Click += (ms, me) => LaunchPath(fullPath);
                var mLoc  = new MenuItem { Header = I18n.T("ctx_reveal") }; mLoc.Click += (ms, me) => { Collapse(); try { Process.Start("explorer.exe", "/select,\"" + fullPath + "\""); } catch { } };
                cm.Items.Add(mOpen); cm.Items.Add(mLoc);

                var mMove = new MenuItem { Header = I18n.T("ctx_triage_move") };
                if (!string.IsNullOrEmpty(_cfg.FeaturedDocsFolder) && Directory.Exists(_cfg.FeaturedDocsFolder)) {
                    foreach (var d in Directory.GetDirectories(_cfg.FeaturedDocsFolder).OrderBy(x => Path.GetFileName(x))) {
                        string td = d;
                        var sub = new MenuItem { Header = Path.GetFileName(_cfg.FeaturedDocsFolder) + " / " + Path.GetFileName(d) };
                        sub.Click += (ms, me) => MoveItemToFolder(fullPath, td);
                        mMove.Items.Add(sub);
                    }
                    if (mMove.Items.Count > 0) mMove.Items.Add(new Separator());
                }
                foreach (var d in GetManagedDocFolders()) {
                    string td = d;
                    var sub = new MenuItem { Header = Path.GetFileName(d) };
                    sub.Click += (ms, me) => MoveItemToFolder(fullPath, td);
                    mMove.Items.Add(sub);
                }
                if (mMove.Items.Count > 0) { cm.Items.Add(new Separator()); cm.Items.Add(mMove); }

                if (allowReorder) {
                    var mTop = new MenuItem { Header = I18n.T("ctx_pin_top") };   mTop.Click += (ms, me) => MoveStepInScope(scope, allKeys, fileName, 0, true);
                    var mUp  = new MenuItem { Header = I18n.T("ctx_move_up") };   mUp.Click  += (ms, me) => MoveStepInScope(scope, allKeys, fileName, -1, false);
                    var mDn  = new MenuItem { Header = I18n.T("ctx_move_down") }; mDn.Click  += (ms, me) => MoveStepInScope(scope, allKeys, fileName, 1, false);
                    cm.Items.Add(new Separator()); cm.Items.Add(mTop); cm.Items.Add(mUp); cm.Items.Add(mDn);
                }
                var mDel = new MenuItem { Header = I18n.T("ctx_recycle") };
                mDel.Click += (ms, me) => { Win32Interop.SendToRecycleBin(fullPath); RefreshActivePanel(); };
                cm.Items.Add(new Separator()); cm.Items.Add(mDel);

                cm.PlacementTarget = b; cm.IsOpen = true; e.Handled = true;
            };
            return b;
        }

        Style MakeTileStyle(double radius) {
            var style = new Style(typeof(Button));
            var tpl = new ControlTemplate(typeof(Button));
            var bd = new FrameworkElementFactory(typeof(Border)); bd.Name = "bd";
            bd.SetValue(Border.CornerRadiusProperty, new CornerRadius(radius));
            bd.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Button.BackgroundProperty));
            bd.SetValue(Border.PaddingProperty, new TemplateBindingExtension(Button.PaddingProperty));
            var cp = new FrameworkElementFactory(typeof(ContentPresenter));
            cp.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            cp.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
            bd.AppendChild(cp); tpl.VisualTree = bd;
            var hover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
            hover.Setters.Add(new Setter(Border.BackgroundProperty, Br("#24FFFFFF"), "bd"));
            tpl.Triggers.Add(hover); style.Setters.Add(new Setter(Control.TemplateProperty, tpl)); return style;
        }

        Style MakeCardStyle(bool warm) {
            var style = new Style(typeof(Button));
            var tpl = new ControlTemplate(typeof(Button));
            var bd = new FrameworkElementFactory(typeof(Border)); bd.Name = "bd";
            bd.SetValue(Border.CornerRadiusProperty, new CornerRadius(11));
            bd.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Button.BackgroundProperty));
            bd.SetValue(Border.BorderBrushProperty, Br("#24FFFFFF"));
            bd.SetValue(Border.BorderThicknessProperty, new Thickness(0.8));
            bd.SetValue(Border.PaddingProperty, new TemplateBindingExtension(Button.PaddingProperty));
            var cp = new FrameworkElementFactory(typeof(ContentPresenter));
            cp.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Stretch);
            cp.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
            bd.AppendChild(cp); tpl.VisualTree = bd;
            var hover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
            hover.Setters.Add(new Setter(Border.BackgroundProperty, warm ? BrC(_accentColor, 58) : Br("#2EFFFFFF"), "bd"));
            hover.Setters.Add(new Setter(Border.BorderBrushProperty, Br("#55FFFFFF"), "bd"));
            tpl.Triggers.Add(hover); style.Setters.Add(new Setter(Control.TemplateProperty, tpl)); return style;
        }

        void LaunchPath(string path) {
            Collapse();
            try { Process.Start(new ProcessStartInfo { FileName = path, UseShellExecute = true }); } catch { }
        }

        void OpenSettings() {
            Collapse();
            _suppressDeactivate = true;
            try {
                var sw = new SettingsWindow(_cfg, () => {
                    I18n.Apply(_cfg.Language);
                    RefreshLocalizedPillLabels();
                    RegisterCurrentHotkey();
                    PositionWindow();
                    Task.Run(() => { RunWallpaperSync(); PreloadIconsAsync(); });
                });
                sw.ShowDialog();
            } finally { _suppressDeactivate = false; }
        }

        void ShowQuickMenu() {
            _suppressDeactivate = true;
            var cm = new ContextMenu();
            cm.Closed += (cs, ce) => { _suppressDeactivate = false; };

            if (!string.IsNullOrEmpty(_cfg.WallpaperFolder) && Directory.Exists(_cfg.WallpaperFolder)) {
                int total; string curName;
                int cur = _theme.GetCurrentDisplayIndex(_cfg.WallpaperFolder, out total, out curName);
                string wpLbl = total > 0 ? string.Format("{0} ({1:D2}/{2:D2} · {3})", I18n.T("menu_next_wp"), cur, total, curName) : I18n.T("menu_next_wp");
                var mNext = new MenuItem { Header = wpLbl };
                mNext.Click += (s, e) => Task.Run(() => { string p = _theme.SwitchWallpaper(_cfg.WallpaperFolder, 1); if (_cfg.AdaptiveWallpaperAccent && p != null) ApplyAdaptiveAccentFrom(p); });
                var mPrev = new MenuItem { Header = I18n.T("menu_prev_wp") };
                mPrev.Click += (s, e) => Task.Run(() => { string p = _theme.SwitchWallpaper(_cfg.WallpaperFolder, -1); if (_cfg.AdaptiveWallpaperAccent && p != null) ApplyAdaptiveAccentFrom(p); });
                var mWDir = new MenuItem { Header = I18n.T("menu_wp_dir") };
                mWDir.Click += (s, e) => LaunchPath(_cfg.WallpaperFolder);
                cm.Items.Add(mNext); cm.Items.Add(mPrev); cm.Items.Add(mWDir);
                cm.Items.Add(new Separator());
            }

            var mPomo = new MenuItem { Header = I18n.T("menu_pomo") };
            var pCyc = new MenuItem { Header = I18n.T("menu_pomo_cycle") }; pCyc.Click += (s, e) => StartPomodoroCycle25525();
            var p25  = new MenuItem { Header = I18n.T("menu_pomo_25") };    p25.Click  += (s, e) => StartPomodoro(25, I18n.T("menu_pomo_25"));
            var p45  = new MenuItem { Header = I18n.T("menu_pomo_45") };    p45.Click  += (s, e) => StartPomodoro(45, I18n.T("menu_pomo_45"));
            var p5   = new MenuItem { Header = I18n.T("menu_pomo_5") };     p5.Click   += (s, e) => StartPomodoro(5,  I18n.T("menu_pomo_5"));
            var pSt  = new MenuItem { Header = I18n.T("menu_pomo_stop"), IsEnabled = _pomoRemainingSec > 0 }; pSt.Click += (s, e) => StopPomodoro();
            mPomo.Items.Add(pCyc); mPomo.Items.Add(p25); mPomo.Items.Add(p45); mPomo.Items.Add(p5); mPomo.Items.Add(new Separator()); mPomo.Items.Add(pSt);
            cm.Items.Add(mPomo);
            cm.Items.Add(new Separator());

            var mDesk = new MenuItem { Header = I18n.T("menu_toggle_desk") }; mDesk.Click += (s, e) => Win32Interop.ToggleDesktopIcons();
            bool isBot = string.Equals(_cfg.DockPosition, "bottom", StringComparison.OrdinalIgnoreCase);
            var mPos  = new MenuItem { Header = isBot ? I18n.T("menu_dock_top") : I18n.T("menu_dock_bottom") };
            mPos.Click += (s, e) => { _cfg.DockPosition = isBot ? "top" : "bottom"; _cfg.Save(); Collapse(); PositionWindow(); };
            var mSet  = new MenuItem { Header = I18n.T("menu_settings") }; mSet.Click += (s, e) => OpenSettings();
            var mHint = new MenuItem { Header = I18n.F("menu_hotkey_hint", _cfg.HotkeyKey), IsEnabled = false };
            var mExit = new MenuItem { Header = I18n.T("menu_exit") }; mExit.Click += (s, e) => CleanExit();

            cm.Items.Add(mDesk); cm.Items.Add(mPos); cm.Items.Add(mSet); cm.Items.Add(mHint);
            cm.Items.Add(new Separator()); cm.Items.Add(mExit);
            cm.PlacementTarget = _btnMore; cm.Placement = PlacementMode.Bottom; cm.IsOpen = true;
        }

        void SetupTray() {
            System.Drawing.Icon trayIco;
            try {
                using (var b = new Bitmap(32, 32))
                using (var g = Graphics.FromImage(b)) {
                    g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.HighQuality;
                    g.Clear(System.Drawing.Color.Transparent);
                    using (var br = new System.Drawing.SolidBrush(System.Drawing.Color.FromArgb(255, 24, 34, 43))) g.FillEllipse(br, 2, 2, 28, 28);
                    using (var br2 = new System.Drawing.SolidBrush(System.Drawing.Color.FromArgb(255, 212, 155, 120))) g.FillEllipse(br2, 9, 9, 14, 14);
                    trayIco = System.Drawing.Icon.FromHandle(b.GetHicon());
                }
            } catch { trayIco = SystemIcons.Application; }
            _trayIcon = new Forms.NotifyIcon { Icon = trayIco, Text = "MistyBar", Visible = true };
            _trayIcon.DoubleClick += (s, e) => Dispatcher.Invoke(() => ToggleTab("pinned"));
            RebuildTrayMenu();
        }

        void RebuildTrayMenu() {
            if (_trayIcon == null) return;
            var menu = new Forms.ContextMenuStrip();
            menu.Items.Add(I18n.T("tab_pinned"), null, (s, e) => Dispatcher.Invoke(() => ToggleTab("pinned")));
            menu.Items.Add(I18n.T("tab_games"),  null, (s, e) => Dispatcher.Invoke(() => ToggleTab("games")));
            menu.Items.Add(I18n.T("tab_apps"),   null, (s, e) => Dispatcher.Invoke(() => ToggleTab("apps")));
            menu.Items.Add(I18n.T("tab_docs"),   null, (s, e) => Dispatcher.Invoke(() => ToggleTab("docs")));
            menu.Items.Add(I18n.T("tab_inbox"),  null, (s, e) => Dispatcher.Invoke(() => ToggleTab("inbox")));
            menu.Items.Add(I18n.T("tip_notes"),  null, (s, e) => Dispatcher.Invoke(() => ToggleTab("notes")));
            menu.Items.Add(new Forms.ToolStripSeparator());
            menu.Items.Add(I18n.T("menu_toggle_desk"), null, (s, e) => Dispatcher.Invoke(() => Win32Interop.ToggleDesktopIcons()));
            menu.Items.Add(I18n.T("menu_settings"),    null, (s, e) => Dispatcher.Invoke(() => OpenSettings()));
            menu.Items.Add(new Forms.ToolStripSeparator());
            menu.Items.Add(I18n.T("menu_exit"), null, (s, e) => Dispatcher.Invoke(() => CleanExit()));
            _trayIcon.ContextMenuStrip = menu;
        }

        void CleanExit() {
            try {
                IntPtr hwnd = new WindowInteropHelper(this).Handle;
                if (hwnd != IntPtr.Zero) Win32Interop.UnregisterHotKey(hwnd, HOTKEY_ID_TOGGLE);
            } catch { }
            if (_cfg.RestoreDesktopIconsOnExit) {
                try { Win32Interop.EnsureDesktopIconsVisible(); } catch { }
            }
            if (_trayIcon != null) { _trayIcon.Visible = false; _trayIcon.Dispose(); }
            Application.Current.Shutdown();
        }
    }
}
