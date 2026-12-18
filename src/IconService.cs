using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace MistyBar {
    public class IconService {
        readonly ConcurrentDictionary<string, ImageSource> _cache =
            new ConcurrentDictionary<string, ImageSource>(StringComparer.OrdinalIgnoreCase);

        public void Preload(IEnumerable<string> paths) {
            try {
                ExtractSync("shell:MyComputerFolder", "computer");
                ExtractSync("shell:RecycleBinFolder", "recycle");
                foreach (var p in paths.Distinct(StringComparer.OrdinalIgnoreCase)) {
                    ExtractSync(p, "");
                }
            } catch { }
        }

        public ImageSource ExtractSync(string path, string special) {
            string key = string.IsNullOrEmpty(special) ? path : special;
            ImageSource cached;
            if (_cache.TryGetValue(key, out cached)) return cached;

            ImageSource result = null;
            try {
                if (special == "computer" || special == "recycle") {
                    IntPtr[] large = new IntPtr[1];
                    Win32Interop.ExtractIconEx(@"C:\Windows\System32\imageres.dll", (special == "computer") ? 109 : 55, large, null, 1);
                    if (large[0] != IntPtr.Zero) {
                        var src = Imaging.CreateBitmapSourceFromHIcon(large[0], Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                        src.Freeze();
                        Win32Interop.DestroyIcon(large[0]);
                        result = src;
                    }
                } else if (Directory.Exists(path)) {
                    string ini = Path.Combine(path, "desktop.ini");
                    if (File.Exists(ini)) {
                        foreach (var line in File.ReadAllLines(ini)) {
                            if (line.StartsWith("IconResource=", StringComparison.OrdinalIgnoreCase)) {
                                string ico = line.Substring("IconResource=".Length).Split(',')[0].Trim();
                                if (File.Exists(ico)) {
                                    var bmp = new BitmapImage();
                                    bmp.BeginInit();
                                    bmp.CacheOption = BitmapCacheOption.OnLoad;
                                    bmp.DecodePixelWidth = 64;
                                    bmp.UriSource = new Uri(ico, UriKind.Absolute);
                                    bmp.EndInit();
                                    bmp.Freeze();
                                    result = bmp;
                                    break;
                                }
                            }
                        }
                    }
                }

                if (result == null) {
                    var shfi = new Win32Interop.SHFILEINFO();
                    IntPtr res = Win32Interop.SHGetFileInfo(path, 0, ref shfi, (uint)Marshal.SizeOf(shfi), 0x000000100);
                    if (res != IntPtr.Zero && shfi.hIcon != IntPtr.Zero) {
                        var src = Imaging.CreateBitmapSourceFromHIcon(shfi.hIcon, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                        src.Freeze();
                        Win32Interop.DestroyIcon(shfi.hIcon);
                        result = src;
                    }
                }
            } catch { }

            if (result != null) _cache[key] = result;
            return result;
        }

        public void BindAsync(Image img, Dispatcher dispatcher, string path, string special) {
            string key = string.IsNullOrEmpty(special) ? path : special;
            ImageSource cached;
            if (_cache.TryGetValue(key, out cached)) {
                img.Source = cached;
                return;
            }
            Task.Run(() => {
                var src = ExtractSync(path, special);
                if (src != null) {
                    dispatcher.BeginInvoke(new Action(() => { img.Source = src; }), DispatcherPriority.Background);
                }
            });
        }
    }
}
