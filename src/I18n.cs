using System;
using System.Collections.Generic;
using System.Globalization;

namespace MistyBar {
    public static class I18n {
        static bool _isZh = true;

        public static bool IsZh { get { return _isZh; } }

        public static void Apply(string langSetting) {
            if (string.Equals(langSetting, "zh", StringComparison.OrdinalIgnoreCase)) _isZh = true;
            else if (string.Equals(langSetting, "en", StringComparison.OrdinalIgnoreCase)) _isZh = false;
            else _isZh = CultureInfo.CurrentUICulture.Name.StartsWith("zh", StringComparison.OrdinalIgnoreCase);
        }

        static readonly Dictionary<string, string[]> Strings = new Dictionary<string, string[]> {
            // key -> { en, zh }
            { "tab_pinned",        new[] { "Pinned", "常用" } },
            { "tab_games",         new[] { "Games", "游戏" } },
            { "tab_apps",          new[] { "Apps", "应用" } },
            { "tab_docs",          new[] { "Docs", "文档" } },
            { "tab_inbox",         new[] { "Inbox", "其他" } },
            { "tip_drag",          new[] { "Drag to move MistyBar", "按住可拖动胶囊位置" } },
            { "tip_notes",         new[] { "Quick Notes (Markdown / Obsidian)", "极简速记（支持 Obsidian）" } },
            { "tip_more",          new[] { "Wallpaper · Pomodoro · Settings", "壁纸 · 番茄钟 · 设置" } },
            { "tip_pomo",          new[] { "Click to pause / resume Pomodoro", "点击暂停 / 继续番茄钟" } },

            { "hdr_pinned",        new[] { "Pinned Apps", "高频常用" } },
            { "hdr_games",         new[] { "Games & Launchers", "游戏与启动器" } },
            { "hdr_apps",          new[] { "All Desktop Apps", "全部应用" } },
            { "hdr_docs",          new[] { "Documents & Folders", "文档与文件夹" } },
            { "hdr_inbox",         new[] { "Inbox · Unclassified & Downloads", "其他 · 未归类与近期下载" } },
            { "hdr_notes",         new[] { "Quick Notes · Markdown Sync", "极简速记 · Markdown 同步" } },

            { "btn_add",           new[] { "+ Add", "+ 添加" } },
            { "btn_add_game",      new[] { "+ Add Game", "+ 添加游戏" } },
            { "btn_add_file",      new[] { "+ Add File", "+ 放入文件" } },
            { "btn_open_dir",      new[] { "Open Folder ↗", "打开目录 ↗" } },
            { "btn_open_explorer", new[] { "Explorer ↗", "资源管理器 ↗" } },
            { "btn_open_dl",       new[] { "Downloads ↗", "打开下载 ↗" } },
            { "btn_open_desk",     new[] { "Desktop ↗", "打开桌面 ↗" } },
            { "btn_open_vault",    new[] { "Notes Folder ↗", "笔记目录 ↗" } },
            { "btn_open_md",       new[] { "Open Note ↗", "打开笔记 ↗" } },
            { "btn_back",          new[] { "← Back", "← 返回" } },
            { "btn_save_note",     new[] { "Save", "记录" } },

            { "sub_featured",      new[] { "Featured Workspace", "重点文件夹" } },
            { "sub_folders",       new[] { "Desktop Folders", "桌面分类目录" } },
            { "sub_desk_inbox",    new[] { "Unclassified on Desktop", "桌面未归类" } },
            { "sub_recent_dl",     new[] { "Recent Downloads ({0}h)", "最近 {0} 小时下载" } },
            { "sub_main_apps",     new[] { "Desktop & Shortcuts", "桌面与应用" } },
            { "sub_extra_apps",    new[] { "Extra App Folders", "扩展应用目录" } },

            { "empty_pinned",      new[] { "Drop shortcuts here or click + Add", "拖入快捷方式或点击「+ 添加」" } },
            { "empty_games",       new[] { "Drop game shortcuts here or click + Add Game", "拖入游戏快捷方式或点击「+ 添加游戏」" } },
            { "empty_folder",      new[] { "This folder is empty", "此文件夹暂无文件" } },
            { "empty_desk",        new[] { "Desktop is spotless — no unclassified files", "桌面暂无未归类文件" } },
            { "empty_dl",          new[] { "No recent downloads in the last {0}h", "近 {0} 小时内没有新下载的文件" } },
            { "empty_notes",       new[] { "Type a quick thought and press Enter to append to your Markdown file", "写下想法按 Enter，自动追加到 Markdown 笔记" } },

            { "this_pc",           new[] { "This PC", "此电脑" } },
            { "recycle_bin",       new[] { "Recycle Bin", "回收站" } },
            { "items_count",       new[] { "{0} items", "{0} 项" } },
            { "just_now",          new[] { "Just now", "刚刚" } },
            { "mins_ago",          new[] { "{0}m ago", "{0} 分钟前" } },
            { "hours_ago",         new[] { "{0}h ago", "{0} 小时前" } },
            { "yesterday",         new[] { "Yesterday {0}", "昨天 {0}" } },

            // Context menus
            { "ctx_open",          new[] { "Open", "打开" } },
            { "ctx_open_in_bar",   new[] { "Browse inside MistyBar", "在胶囊内打开" } },
            { "ctx_open_explorer", new[] { "Open in Explorer ↗", "在资源管理器中打开 ↗" } },
            { "ctx_reveal",        new[] { "Reveal in Explorer", "在资源管理器中定位" } },
            { "ctx_pin_top",       new[] { "Pin to Top", "移至最前（置顶）" } },
            { "ctx_move_prev",     new[] { "Move Earlier", "前移一位" } },
            { "ctx_move_next",     new[] { "Move Later", "后移一位" } },
            { "ctx_move_up",       new[] { "Move Up", "上移一行" } },
            { "ctx_move_down",     new[] { "Move Down", "下移一行" } },
            { "ctx_pin_to_freq",   new[] { "Pin to Pinned", "固定到「常用」" } },
            { "ctx_add_to_games",  new[] { "Add to Games", "添加到「游戏」" } },
            { "ctx_remove",        new[] { "Remove from Tab", "从此栏移除" } },
            { "ctx_triage_move",   new[] { "Move to Folder", "归类移动到" } },
            { "ctx_recycle",       new[] { "Move to Recycle Bin", "删除（移至回收站）" } },
            { "ctx_copy",          new[] { "Copy Text", "复制内容" } },
            { "ctx_del_note",      new[] { "Delete Note", "删除此条速记" } },

            // Quick Menu (...)
            { "menu_next_wp",      new[] { "Next Wallpaper", "切换下一张壁纸" } },
            { "menu_prev_wp",      new[] { "Previous Wallpaper", "切换上一张壁纸" } },
            { "menu_wp_dir",       new[] { "Open Wallpaper Folder", "打开壁纸文件夹" } },
            { "menu_pomo",         new[] { "Pomodoro Focus", "专注番茄钟" } },
            { "menu_pomo_25",      new[] { "25 min Focus", "25 分钟专注" } },
            { "menu_pomo_cycle",   new[] { "25 + 5 + 25 Cycle", "25+5+25 连贯番茄钟" } },
            { "menu_pomo_45",      new[] { "45 min Deep Focus", "45 分钟深度专注" } },
            { "menu_pomo_5",       new[] { "5 min Break", "5 分钟短休" } },
            { "menu_pomo_stop",    new[] { "Stop Timer", "停止番茄钟" } },
            { "pomo_next_body",    new[] { "{0} finished — starting {1} automatically.", "「{0}」结束，自动进入「{1}」。" } },
            { "menu_toggle_desk",  new[] { "Show / Hide Desktop Icons", "显示 / 隐藏原生桌面图标" } },
            { "menu_dock_bottom",  new[] { "Move to Bottom Center", "移至底部居中" } },
            { "menu_dock_top",     new[] { "Move to Top Center", "移至顶部居中" } },
            { "menu_settings",     new[] { "Settings...", "设置..." } },
            { "menu_hotkey_hint",  new[] { "Global Hotkey: Alt + {0}", "全局呼出快捷键：Alt + {0}" } },
            { "menu_exit",         new[] { "Quit MistyBar", "退出 MistyBar" } },
            { "pomo_done_title",   new[] { "Focus Session Complete", "专注时间到" } },
            { "pomo_done_body",    new[] { "Your {0} session is complete. Take a short breather!", "本轮「{0}」已完成，起身放松一下眼睛吧。" } },

            // Settings window
            { "set_title",         new[] { "MistyBar Settings", "MistyBar 设置" } },
            { "set_lang",          new[] { "Language", "界面语言" } },
            { "set_pos",           new[] { "Dock Position", "胶囊位置" } },
            { "set_top",           new[] { "Top Center", "顶部居中" } },
            { "set_bottom",        new[] { "Bottom Center", "底部居中" } },
            { "set_monitor",       new[] { "Display Monitor", "显示屏幕" } },
            { "set_hotkey",        new[] { "Global Hotkey (Alt + Key)", "全局呼出快捷键 (Alt + 键)" } },
            { "set_dl_hours",      new[] { "Recent Downloads Window (Hours)", "近期下载时间范围（小时）" } },
            { "set_featured_dir",  new[] { "Featured Folder (Optional)", "重点目录（可选，如本学期资料）" } },
            { "set_wp_dir",        new[] { "Daily Wallpaper Folder (Optional)", "每日壁纸轮换目录（可选）" } },
            { "set_note_file",     new[] { "Markdown Quick-Note File", "Markdown 速记文件（可填 Obsidian 路径）" } },
            { "set_games_dir",     new[] { "Games Shortcuts Folder", "游戏快捷方式目录" } },
            { "set_autostart",     new[] { "Start MistyBar automatically on Windows logon", "开机自动静默启动 MistyBar" } },
            { "set_adaptive",      new[] { "Sync accent dot color with current wallpaper", "根据当前壁纸自动联动强调色" } },
            { "set_restore_exit",  new[] { "Restore hidden desktop icons when quitting MistyBar", "退出 MistyBar 时自动恢复显示桌面图标" } },
            { "set_browse",        new[] { "Browse...", "选择..." } },
            { "set_save",          new[] { "Save & Apply", "保存并生效" } },
            { "set_cancel",        new[] { "Cancel", "取消" } }
        };

        public static string T(string key) {
            string[] pair;
            if (Strings.TryGetValue(key, out pair)) return _isZh ? pair[1] : pair[0];
            return key;
        }

        public static string F(string key, params object[] args) {
            return string.Format(T(key), args);
        }
    }
}
