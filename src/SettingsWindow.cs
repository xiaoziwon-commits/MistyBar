using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;
using Forms = System.Windows.Forms;

namespace MistyBar {
    public class SettingsWindow : Window {
        readonly AppConfig _cfg;
        readonly Action _onSaved;

        ComboBox _cbLang, _cbPos, _cbMonitor, _cbDlHours;
        TextBox _tbHotkey, _tbFeatured, _tbGames, _tbWallpapers, _tbNoteFile;
        CheckBox _chkAutoStart, _chkAdaptive, _chkRestoreExit;

        static Brush Br(string hex) {
            var b = (SolidColorBrush)new BrushConverter().ConvertFrom(hex);
            b.Freeze();
            return b;
        }

        public SettingsWindow(AppConfig cfg, Action onSaved) {
            _cfg = cfg;
            _onSaved = onSaved;

            Title = I18n.T("set_title");
            Width = 540;
            Height = 610;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            ResizeMode = ResizeMode.NoResize;
            Background = Br("#161F27");
            Foreground = Br("#E6ECF0");
            FontFamily = new FontFamily("Microsoft YaHei UI");
            Topmost = true;

            BuildUI();
        }

        void BuildUI() {
            var root = new DockPanel { Margin = new Thickness(22, 18, 22, 18) };

            // Bottom action buttons
            var btnRow = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 14, 0, 0) };
            var cancelBtn = MakeBtn(I18n.T("set_cancel"), "#25313B", "#D2DCE3");
            cancelBtn.Click += (s, e) => Close();
            var saveBtn = MakeBtn(I18n.T("set_save"), "#B87E5D", "#FFFFFF");
            saveBtn.Margin = new Thickness(10, 0, 0, 0);
            saveBtn.Click += (s, e) => SaveAndClose();
            btnRow.Children.Add(cancelBtn);
            btnRow.Children.Add(saveBtn);
            DockPanel.SetDock(btnRow, Dock.Bottom);
            root.Children.Add(btnRow);

            var sv = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            var stack = new StackPanel();

            // Language + Position row
            var row1 = new Grid { Margin = new Thickness(0, 0, 0, 10) };
            row1.ColumnDefinitions.Add(new ColumnDefinition());
            row1.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(14) });
            row1.ColumnDefinitions.Add(new ColumnDefinition());

            _cbLang = MakeCombo(new[] { "Auto", "English", "简体中文" }, _cfg.Language == "en" ? 1 : (_cfg.Language == "zh" ? 2 : 0));
            _cbPos  = MakeCombo(new[] { I18n.T("set_top"), I18n.T("set_bottom") }, _cfg.DockPosition == "bottom" ? 1 : 0);
            var gLang = WrapField(I18n.T("set_lang"), _cbLang); Grid.SetColumn(gLang, 0);
            var gPos  = WrapField(I18n.T("set_pos"), _cbPos);   Grid.SetColumn(gPos, 2);
            row1.Children.Add(gLang); row1.Children.Add(gPos);
            stack.Children.Add(row1);

            // Monitor + Hotkey + Downloads Hours row
            var row2 = new Grid { Margin = new Thickness(0, 0, 0, 10) };
            row2.ColumnDefinitions.Add(new ColumnDefinition());
            row2.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(10) });
            row2.ColumnDefinitions.Add(new ColumnDefinition());
            row2.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(10) });
            row2.ColumnDefinitions.Add(new ColumnDefinition());

            var screens = Forms.Screen.AllScreens;
            var monNames = new string[screens.Length];
            for (int i = 0; i < screens.Length; i++) {
                monNames[i] = string.Format("#{0} ({1}x{2})", i + 1, screens[i].Bounds.Width, screens[i].Bounds.Height);
            }
            _cbMonitor = MakeCombo(monNames, Math.Max(0, Math.Min(screens.Length - 1, _cfg.MonitorIndex)));
            _tbHotkey = MakeTextBox(_cfg.HotkeyKey);
            _tbHotkey.MaxLength = 1;
            _cbDlHours = MakeCombo(new[] { "24h", "48h", "72h", "168h (7d)" },
                _cfg.RecentDownloadsHours == 24 ? 0 : (_cfg.RecentDownloadsHours == 72 ? 2 : (_cfg.RecentDownloadsHours >= 168 ? 3 : 1)));

            var gMon = WrapField(I18n.T("set_monitor"), _cbMonitor); Grid.SetColumn(gMon, 0);
            var gHk  = WrapField(I18n.T("set_hotkey"), _tbHotkey);   Grid.SetColumn(gHk, 2);
            var gDl  = WrapField(I18n.T("set_dl_hours"), _cbDlHours);Grid.SetColumn(gDl, 4);
            row2.Children.Add(gMon); row2.Children.Add(gHk); row2.Children.Add(gDl);
            stack.Children.Add(row2);

            // Folder pickers
            _tbFeatured   = AddPathPicker(stack, I18n.T("set_featured_dir"), _cfg.FeaturedDocsFolder, true);
            _tbGames      = AddPathPicker(stack, I18n.T("set_games_dir"), _cfg.GamesFolder, true);
            _tbWallpapers = AddPathPicker(stack, I18n.T("set_wp_dir"), _cfg.WallpaperFolder, true);
            _tbNoteFile   = AddPathPicker(stack, I18n.T("set_note_file"), _cfg.QuickNoteFile, false);

            // Checkboxes
            _chkAutoStart   = MakeCheck(I18n.T("set_autostart"), _cfg.AutoStart);
            _chkAdaptive    = MakeCheck(I18n.T("set_adaptive"), _cfg.AdaptiveWallpaperAccent);
            _chkRestoreExit = MakeCheck(I18n.T("set_restore_exit"), _cfg.RestoreDesktopIconsOnExit);
            stack.Children.Add(_chkAutoStart);
            stack.Children.Add(_chkAdaptive);
            stack.Children.Add(_chkRestoreExit);

            sv.Content = stack;
            root.Children.Add(sv);
            Content = root;
        }

        StackPanel WrapField(string label, UIElement ctrl) {
            var sp = new StackPanel();
            sp.Children.Add(new TextBlock { Text = label, Foreground = Br("#9AB0BE"), FontSize = 11.5, Margin = new Thickness(0, 0, 0, 5) });
            sp.Children.Add(ctrl);
            return sp;
        }

        TextBox AddPathPicker(StackPanel parent, string label, string value, bool isFolder) {
            var sp = new StackPanel { Margin = new Thickness(0, 0, 0, 10) };
            sp.Children.Add(new TextBlock { Text = label, Foreground = Br("#9AB0BE"), FontSize = 11.5, Margin = new Thickness(0, 0, 0, 5) });
            var dock = new DockPanel();
            var tb = MakeTextBox(value);
            var btn = MakeBtn(I18n.T("set_browse"), "#25333E", "#DDE5EB");
            btn.Margin = new Thickness(8, 0, 0, 0);
            btn.Padding = new Thickness(12, 6, 12, 6);
            btn.Click += (s, e) => {
                if (isFolder) {
                    using (var fbd = new Forms.FolderBrowserDialog { SelectedPath = tb.Text }) {
                        if (fbd.ShowDialog() == Forms.DialogResult.OK) tb.Text = fbd.SelectedPath;
                    }
                } else {
                    var sfd = new SaveFileDialog {
                        Filter = "Markdown (*.md)|*.md|All Files (*.*)|*.*",
                        FileName = Path.GetFileName(tb.Text),
                        InitialDirectory = Directory.Exists(Path.GetDirectoryName(tb.Text)) ? Path.GetDirectoryName(tb.Text) : Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments)
                    };
                    if (sfd.ShowDialog() == true) tb.Text = sfd.FileName;
                }
            };
            DockPanel.SetDock(btn, Dock.Right);
            dock.Children.Add(btn);
            dock.Children.Add(tb);
            sp.Children.Add(dock);
            parent.Children.Add(sp);
            return tb;
        }

        TextBox MakeTextBox(string text) {
            return new TextBox {
                Text = text ?? "",
                Background = Br("#1E2A34"),
                Foreground = Br("#F0F4F8"),
                CaretBrush = Br("#D49B78"),
                BorderBrush = Br("#334452"),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(8, 6, 8, 6),
                FontSize = 12
            };
        }

        ComboBox MakeCombo(string[] items, int selectedIdx) {
            var cb = new ComboBox {
                FontSize = 12,
                Padding = new Thickness(8, 5, 8, 5),
                SelectedIndex = selectedIdx
            };
            foreach (var it in items) cb.Items.Add(it);
            cb.SelectedIndex = Math.Max(0, Math.Min(items.Length - 1, selectedIdx));
            return cb;
        }

        CheckBox MakeCheck(string text, bool isChecked) {
            return new CheckBox {
                Content = text,
                IsChecked = isChecked,
                Foreground = Br("#DDE5EB"),
                FontSize = 12,
                Margin = new Thickness(0, 7, 0, 0)
            };
        }

        Button MakeBtn(string text, string bg, string fg) {
            return new Button {
                Content = text,
                Background = Br(bg),
                Foreground = Br(fg),
                BorderThickness = new Thickness(0),
                Padding = new Thickness(16, 7, 16, 7),
                FontSize = 12,
                Cursor = System.Windows.Input.Cursors.Hand
            };
        }

        void SaveAndClose() {
            _cfg.Language = _cbLang.SelectedIndex == 1 ? "en" : (_cbLang.SelectedIndex == 2 ? "zh" : "auto");
            _cfg.DockPosition = _cbPos.SelectedIndex == 1 ? "bottom" : "top";
            _cfg.MonitorIndex = _cbMonitor.SelectedIndex;
            _cfg.HotkeyKey = string.IsNullOrWhiteSpace(_tbHotkey.Text) ? "Q" : _tbHotkey.Text.Trim().ToUpperInvariant().Substring(0, 1);
            int[] dlMap = { 24, 48, 72, 168 };
            _cfg.RecentDownloadsHours = dlMap[Math.Max(0, Math.Min(3, _cbDlHours.SelectedIndex))];
            _cfg.FeaturedDocsFolder = _tbFeatured.Text.Trim();
            _cfg.GamesFolder = string.IsNullOrWhiteSpace(_tbGames.Text) ? _cfg.GamesFolder : _tbGames.Text.Trim();
            _cfg.WallpaperFolder = _tbWallpapers.Text.Trim();
            _cfg.QuickNoteFile = string.IsNullOrWhiteSpace(_tbNoteFile.Text) ? _cfg.QuickNoteFile : _tbNoteFile.Text.Trim();
            _cfg.AutoStart = _chkAutoStart.IsChecked == true;
            _cfg.AdaptiveWallpaperAccent = _chkAdaptive.IsChecked == true;
            _cfg.RestoreDesktopIconsOnExit = _chkRestoreExit.IsChecked == true;

            _cfg.Save();
            Win32Interop.SetAutoStart(_cfg.AutoStart);
            if (_onSaved != null) _onSaved();
            Close();
        }
    }
}
