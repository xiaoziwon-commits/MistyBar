using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using Microsoft.Win32;
using Forms = System.Windows.Forms;

namespace MistyBar {
    public static class Win32Interop {
        public const int GWL_EXSTYLE = -20;
        public const int GWLP_HWNDPARENT = -8;
        public const int WS_EX_TOOLWINDOW = 0x00000080;
        public const uint SWP_NOSIZE = 0x0001;
        public const uint SWP_NOMOVE = 0x0002;
        public const uint SWP_NOACTIVATE = 0x0010;
        public const int WM_HOTKEY = 0x0312;
        public const uint MOD_ALT = 0x0001;
        public static readonly IntPtr HWND_BOTTOM = new IntPtr(1);

        [DllImport("user32.dll")] public static extern int GetWindowLong(IntPtr hwnd, int idx);
        [DllImport("user32.dll")] public static extern int SetWindowLong(IntPtr hwnd, int idx, int val);
        [DllImport("user32.dll", EntryPoint = "SetWindowLongPtr")] public static extern IntPtr SetWindowLongPtr(IntPtr hWnd, int nIndex, IntPtr dwNewLong);
        [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);
        [DllImport("user32.dll")] public static extern IntPtr FindWindow(string cls, string name);
        [DllImport("user32.dll")] public static extern IntPtr FindWindowEx(IntPtr p, IntPtr a, string cls, string name);
        [DllImport("user32.dll")] public static extern bool EnumWindows(EnumWindowsProc cb, IntPtr lParam);
        [DllImport("user32.dll")] public static extern IntPtr SendMessage(IntPtr hWnd, uint Msg, IntPtr wParam, IntPtr lParam);
        [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr hWnd);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern bool SystemParametersInfo(int uAction, int uParam, string lpvParam, int fuWinIni);
        [DllImport("user32.dll")] public static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);
        [DllImport("user32.dll")] public static extern bool UnregisterHotKey(IntPtr hWnd, int id);
        [DllImport("user32.dll")] public static extern bool DestroyIcon(IntPtr hIcon);
        public delegate bool EnumWindowsProc(IntPtr h, IntPtr l);

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        public struct SHFILEINFO {
            public IntPtr hIcon;
            public int iIcon;
            public uint dwAttributes;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string szDisplayName;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)] public string szTypeName;
        }
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        public static extern IntPtr SHGetFileInfo(string pszPath, uint dwFileAttributes, ref SHFILEINFO psfi, uint cbSizeFileInfo, uint uFlags);

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        public static extern uint ExtractIconEx(string lpszFile, int nIconIndex, IntPtr[] phiconLarge, IntPtr[] phiconSmall, uint nIcons);

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct SHFILEOPSTRUCT {
            public IntPtr hwnd;
            public uint wFunc;
            public string pFrom;
            public string pTo;
            public ushort fFlags;
            public bool fAnyOperationsAborted;
            public IntPtr hNameMappings;
            public string lpszProgressTitle;
        }
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        static extern int SHFileOperation(ref SHFILEOPSTRUCT FileOp);

        public static void SendToRecycleBin(string path) {
            try {
                var op = new SHFILEOPSTRUCT {
                    wFunc = 3,
                    pFrom = path + "\0\0",
                    fFlags = 0x0040 | 0x0010 | 0x0004 | 0x0400
                };
                SHFileOperation(ref op);
            } catch { }
        }

        static IntPtr GetDesktopDefView() {
            IntPtr progman = FindWindow("Progman", null);
            IntPtr dv = FindWindowEx(progman, IntPtr.Zero, "SHELLDLL_DefView", null);
            if (dv == IntPtr.Zero) {
                EnumWindows((h, l) => {
                    var x = FindWindowEx(h, IntPtr.Zero, "SHELLDLL_DefView", null);
                    if (x != IntPtr.Zero) { dv = x; return false; }
                    return true;
                }, IntPtr.Zero);
            }
            return dv;
        }

        public static bool AreDesktopIconsVisible() {
            IntPtr dv = GetDesktopDefView();
            if (dv == IntPtr.Zero) return true;
            IntPtr lv = FindWindowEx(dv, IntPtr.Zero, "SysListView32", "FolderView");
            return lv != IntPtr.Zero && IsWindowVisible(lv);
        }

        public static void ToggleDesktopIcons() {
            IntPtr dv = GetDesktopDefView();
            if (dv != IntPtr.Zero) SendMessage(dv, 0x0111, (IntPtr)0x7402, IntPtr.Zero);
        }

        public static void EnsureDesktopIconsVisible() {
            if (!AreDesktopIconsVisible()) ToggleDesktopIcons();
        }

        // DPI-aware work area for any selected monitor (supports 100%-200% DPI & multi-monitor)
        public static Rect GetMonitorWorkAreaDips(Window window, int monitorIndex) {
            var screens = Forms.Screen.AllScreens;
            Forms.Screen target = (monitorIndex >= 0 && monitorIndex < screens.Length)
                ? screens[monitorIndex]
                : Forms.Screen.PrimaryScreen;
            var wa = target.WorkingArea;

            double dpiX = 1.0, dpiY = 1.0;
            try {
                var source = PresentationSource.FromVisual(window);
                if (source != null && source.CompositionTarget != null) {
                    dpiX = source.CompositionTarget.TransformToDevice.M11;
                    dpiY = source.CompositionTarget.TransformToDevice.M22;
                }
            } catch { }

            return new Rect(wa.Left / dpiX, wa.Top / dpiY, wa.Width / dpiX, wa.Height / dpiY);
        }

        public static uint KeyStringToVk(string key) {
            if (string.IsNullOrEmpty(key)) return 0x51; // 'Q'
            char ch = char.ToUpperInvariant(key.Trim()[0]);
            if ((ch >= 'A' && ch <= 'Z') || (ch >= '0' && ch <= '9')) return (uint)ch;
            return 0x51;
        }

        public static void SetAutoStart(bool enable) {
            try {
                const string runPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
                using (var rk = Registry.CurrentUser.OpenSubKey(runPath, true)) {
                    if (rk == null) return;
                    if (enable) {
                        string exe = Process.GetCurrentProcess().MainModule.FileName;
                        rk.SetValue("MistyBar", "\"" + exe + "\"");
                    } else {
                        rk.DeleteValue("MistyBar", false);
                    }
                }
            } catch { }
        }

        public static void CreateShortcut(string lnkPath, string targetExe) {
            try {
                Type shellType = Type.GetTypeFromProgID("WScript.Shell");
                dynamic shell = Activator.CreateInstance(shellType);
                dynamic sc = shell.CreateShortcut(lnkPath);
                sc.TargetPath = targetExe;
                sc.WorkingDirectory = Path.GetDirectoryName(targetExe);
                sc.Save();
            } catch { }
        }
    }
}
