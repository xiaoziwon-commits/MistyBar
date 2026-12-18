using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using MediaColor = System.Windows.Media.Color;

namespace MistyBar {
    public class ThemeEngine {
        string _lastAppliedDayKey = "";
        int _manualIndex = -1;

        public string[] GetWallpapers(string folder) {
            if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder)) return new string[0];
            return Directory.GetFiles(folder, "*.png")
                .Concat(Directory.GetFiles(folder, "*.jpg"))
                .Concat(Directory.GetFiles(folder, "*.jpeg"))
                .OrderBy(f => Path.GetFileName(f), StringComparer.OrdinalIgnoreCase)
                .ToArray();
        }

        public int GetTodayIndex(int count) {
            if (count <= 0) return 0;
            int diff = (int)(DateTime.Today - new DateTime(2025, 1, 1)).TotalDays;
            int idx = diff % count;
            return idx < 0 ? idx + count : idx;
        }

        public int GetCurrentDisplayIndex(string folder, out int total, out string currentName) {
            var list = GetWallpapers(folder);
            total = list.Length;
            currentName = "";
            if (total == 0) return 0;
            int idx = (_manualIndex >= 0 && _manualIndex < total) ? _manualIndex : GetTodayIndex(total);
            currentName = Path.GetFileNameWithoutExtension(list[idx]);
            return idx + 1;
        }

        public string CheckDailyWallpaper(string folder) {
            if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder)) return null;
            string todayKey = DateTime.Today.ToString("yyyy-MM-dd");
            if (_lastAppliedDayKey == todayKey) return null;
            var list = GetWallpapers(folder);
            if (list.Length == 0) return null;

            _lastAppliedDayKey = todayKey;
            int idx = GetTodayIndex(list.Length);
            _manualIndex = idx;
            string target = list[idx];

            string current = GetActiveSystemWallpaper();
            if (!string.IsNullOrEmpty(current) && current.Equals(target, StringComparison.OrdinalIgnoreCase)) {
                return target;
            }
            ApplyWallpaper(target);
            return target;
        }

        public string SwitchWallpaper(string folder, int delta) {
            var list = GetWallpapers(folder);
            if (list.Length == 0) return null;
            if (_manualIndex < 0 || _manualIndex >= list.Length) _manualIndex = GetTodayIndex(list.Length);
            _manualIndex = (_manualIndex + delta + list.Length) % list.Length;
            string pick = list[_manualIndex];
            ApplyWallpaper(pick);
            return pick;
        }

        public static string GetActiveSystemWallpaper() {
            try {
                using (var rk = Registry.CurrentUser.OpenSubKey(@"Control Panel\Desktop", false)) {
                    return rk != null ? rk.GetValue("WallPaper") as string : null;
                }
            } catch { return null; }
        }

        public static void ApplyWallpaper(string path) {
            try {
                if (File.Exists(path)) {
                    Win32Interop.SystemParametersInfo(0x0014, 0, path, 0x01 | 0x02);
                }
            } catch { }
        }

        public static MediaColor? ExtractAdaptiveAccent(string imagePath) {
            if (string.IsNullOrEmpty(imagePath) || !File.Exists(imagePath)) return null;
            try {
                using (var orig = new Bitmap(imagePath))
                using (var small = new Bitmap(48, 27)) {
                    using (var g = Graphics.FromImage(small)) {
                        g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.Low;
                        g.DrawImage(orig, 0, 0, 48, 27);
                    }
                    double sumR = 0, sumG = 0, sumB = 0, totalW = 0;
                    for (int y = 0; y < 27; y++) {
                        for (int x = 0; x < 48; x++) {
                            var px = small.GetPixel(x, y);
                            int maxC = Math.Max(px.R, Math.Max(px.G, px.B));
                            int minC = Math.Min(px.R, Math.Min(px.G, px.B));
                            double sat = maxC > 0 ? (double)(maxC - minC) / maxC : 0;
                            double lum = (0.299 * px.R + 0.587 * px.G + 0.114 * px.B) / 255.0;
                            double w = 0.25 + sat * 3.5;
                            if (lum < 0.08 || lum > 0.94) w *= 0.2;
                            sumR += px.R * w; sumG += px.G * w; sumB += px.B * w; totalW += w;
                        }
                    }
                    if (totalW <= 0) return null;
                    double r = sumR / totalW, g2 = sumG / totalW, b = sumB / totalW;
                    double lumAvg = 0.299 * r + 0.587 * g2 + 0.114 * b;
                    double scale = lumAvg > 12 ? 185.0 / lumAvg : 1.0;
                    r = Math.Min(238, Math.Max(110, r * scale)) * 0.82 + 224 * 0.18;
                    g2 = Math.Min(235, Math.Max(110, g2 * scale)) * 0.82 + 216 * 0.18;
                    b = Math.Min(238, Math.Max(110, b * scale)) * 0.82 + 204 * 0.18;
                    return MediaColor.FromRgb((byte)r, (byte)g2, (byte)b);
                }
            } catch {
                return null;
            }
        }

        [DllImport("gdi32.dll")]
        static extern bool DeleteObject(IntPtr hObject);

        public static BitmapSource CreateBlurredGlassBackdrop(string imagePath) {
            if (string.IsNullOrEmpty(imagePath) || !File.Exists(imagePath)) return null;
            try {
                int w = 640, h = 360;
                using (var orig = new Bitmap(imagePath))
                using (var scaled = new Bitmap(w, h, System.Drawing.Imaging.PixelFormat.Format32bppArgb)) {
                    using (var g = Graphics.FromImage(scaled)) {
                        g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                        float scale = Math.Max((float)w / orig.Width, (float)h / orig.Height);
                        float dw = orig.Width * scale, dh = orig.Height * scale;
                        g.DrawImage(orig, (w - dw) / 2f, (h - dh) / 2f, dw, dh);
                    }
                    var rect = new System.Drawing.Rectangle(0, 0, w, h);
                    var bd = scaled.LockBits(rect, System.Drawing.Imaging.ImageLockMode.ReadWrite, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
                    int stride = bd.Stride, bytes = Math.Abs(stride) * h;
                    byte[] a = new byte[bytes], b = new byte[bytes];
                    Marshal.Copy(bd.Scan0, a, 0, bytes);
                    int radius = 8;
                    for (int pass = 0; pass < 3; pass++) {
                        for (int y = 0; y < h; y++) {
                            int row = y * stride, sb = 0, sg = 0, sr = 0, cnt = 0;
                            for (int x = 0; x <= Math.Min(radius, w - 1); x++) { int idx = row + x * 4; sb += a[idx]; sg += a[idx + 1]; sr += a[idx + 2]; cnt++; }
                            for (int x = 0; x < w; x++) {
                                int idx = row + x * 4;
                                b[idx] = (byte)(sb / cnt); b[idx + 1] = (byte)(sg / cnt); b[idx + 2] = (byte)(sr / cnt); b[idx + 3] = 255;
                                int ax = x + radius + 1; if (ax < w) { int p = row + ax * 4; sb += a[p]; sg += a[p + 1]; sr += a[p + 2]; cnt++; }
                                int rx = x - radius; if (rx >= 0) { int p = row + rx * 4; sb -= a[p]; sg -= a[p + 1]; sr -= a[p + 2]; cnt--; }
                            }
                        }
                        for (int x = 0; x < w; x++) {
                            int col = x * 4, sb = 0, sg = 0, sr = 0, cnt = 0;
                            for (int y = 0; y <= Math.Min(radius, h - 1); y++) { int idx = y * stride + col; sb += b[idx]; sg += b[idx + 1]; sr += b[idx + 2]; cnt++; }
                            for (int y = 0; y < h; y++) {
                                int idx = y * stride + col;
                                a[idx] = (byte)(sb / cnt); a[idx + 1] = (byte)(sg / cnt); a[idx + 2] = (byte)(sr / cnt); a[idx + 3] = 255;
                                int ay = y + radius + 1; if (ay < h) { int p = ay * stride + col; sb += b[p]; sg += b[p + 1]; sr += b[p + 2]; cnt++; }
                                int ry = y - radius; if (ry >= 0) { int p = ry * stride + col; sb -= b[p]; sg -= b[p + 1]; sr -= b[p + 2]; cnt--; }
                            }
                        }
                    }
                    Marshal.Copy(a, 0, bd.Scan0, bytes);
                    scaled.UnlockBits(bd);

                    IntPtr hBmp = scaled.GetHbitmap();
                    try {
                        var src = Imaging.CreateBitmapSourceFromHBitmap(hBmp, IntPtr.Zero, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                        src.Freeze();
                        return src;
                    } finally { DeleteObject(hBmp); }
                }
            } catch {
                return null;
            }
        }
    }
}
