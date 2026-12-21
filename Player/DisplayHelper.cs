using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Windows;
using System.Windows.Media;

namespace VideoKioskSync {
    public static class DisplayHelper {
        public static List<DisplayInfoItem> GetDisplays() {
            var list = new List<DisplayInfoItem>();
            try {
                var screens = System.Windows.Forms.Screen.AllScreens;
                if (screens == null || screens.Length == 0) return list;

                for (int i = 0; i < screens.Length; i++) {
                    var s = screens[i];
                    var b = s.Bounds;
                    string label = string.Format("Monitor {0} ({1}x{2}){3}",
                        i + 1,
                        b.Width,
                        b.Height,
                        s.Primary ? " - Principal" : "");
                    list.Add(new DisplayInfoItem {
                        Index = i,
                        DeviceName = s.DeviceName ?? ("DISPLAY" + (i + 1)),
                        FriendlyName = label,
                        IsPrimary = s.Primary,
                        Width = b.Width,
                        Height = b.Height,
                        X = b.X,
                        Y = b.Y
                    });
                }
            } catch { }
            return list;
        }

        public static System.Windows.Forms.Screen ResolveScreen(int targetIndex, out bool usedFallback) {
            usedFallback = false;
            var screens = System.Windows.Forms.Screen.AllScreens;
            if (screens == null || screens.Length == 0) {
                if (targetIndex >= 0) usedFallback = true;
                return null;
            }
            if (targetIndex >= 0 && targetIndex < screens.Length) {
                return screens[targetIndex];
            }
            if (targetIndex >= 0) {
                usedFallback = true;
            }
            var primary = System.Windows.Forms.Screen.PrimaryScreen;
            return primary != null ? primary : screens[0];
        }

        public static int ResolveEffectiveDisplayIndex(int targetIndex, out bool usedFallback) {
            usedFallback = false;
            var screens = System.Windows.Forms.Screen.AllScreens;
            if (screens == null || screens.Length == 0) {
                if (targetIndex >= 0) usedFallback = true;
                return -1;
            }
            if (targetIndex >= 0 && targetIndex < screens.Length) {
                return targetIndex;
            }
            if (targetIndex >= 0) {
                usedFallback = true;
            }
            for (int i = 0; i < screens.Length; i++) {
                if (screens[i].Primary) return i;
            }
            return 0;
        }

        public static void PositionWindowOnDisplay(Window window, int targetIndex, out bool usedFallback) {
            usedFallback = false;
            if (window == null) return;
            var screen = ResolveScreen(targetIndex, out usedFallback);
            if (screen == null) return;

            var bounds = screen.Bounds;
            double dpiX = 1.0;
            double dpiY = 1.0;
            try {
                var source = PresentationSource.FromVisual(window);
                if (source != null && source.CompositionTarget != null) {
                    var m = source.CompositionTarget.TransformFromDevice;
                    dpiX = m.M11 > 0 ? m.M11 : 1.0;
                    dpiY = m.M22 > 0 ? m.M22 : 1.0;
                }
            } catch { }

            double left = bounds.Left * dpiX;
            double top = bounds.Top * dpiY;
            double width = bounds.Width * dpiX;
            double height = bounds.Height * dpiY;

            window.WindowState = WindowState.Normal;
            window.Left = left;
            window.Top = top;
            window.Width = Math.Max(320, width);
            window.Height = Math.Max(200, height);
            window.WindowState = WindowState.Maximized;
        }

        public static void CenterWindowedOnDisplay(Window window, int targetIndex, double width, double height) {
            if (window == null) return;
            bool fallback;
            var screen = ResolveScreen(targetIndex, out fallback);
            if (screen == null) {
                Rect wa = SystemParameters.WorkArea;
                window.Left = wa.Left + Math.Max(0, (wa.Width - width) / 2.0);
                window.Top = wa.Top + Math.Max(0, (wa.Height - height) / 2.0);
                return;
            }

            var waPx = screen.WorkingArea;
            double dpiX = 1.0;
            double dpiY = 1.0;
            try {
                var source = PresentationSource.FromVisual(window);
                if (source != null && source.CompositionTarget != null) {
                    var m = source.CompositionTarget.TransformFromDevice;
                    dpiX = m.M11 > 0 ? m.M11 : 1.0;
                    dpiY = m.M22 > 0 ? m.M22 : 1.0;
                }
            } catch { }

            double left = waPx.Left * dpiX;
            double top = waPx.Top * dpiY;
            double areaW = waPx.Width * dpiX;
            double areaH = waPx.Height * dpiY;

            window.Left = left + Math.Max(0, (areaW - width) / 2.0);
            window.Top = top + Math.Max(0, (areaH - height) / 2.0);
        }

        public static void PositionWindowOppositeDisplay(Window window, int kioskTargetIndex) {
            if (window == null) return;
            var displays = GetDisplays();
            if (displays.Count <= 1) return;

            bool fb;
            int kioskIdx = ResolveEffectiveDisplayIndex(kioskTargetIndex, out fb);
            int oppositeIdx = -1;
            for (int i = 0; i < displays.Count; i++) {
                if (displays[i].Index != kioskIdx) {
                    oppositeIdx = displays[i].Index;
                    break;
                }
            }
            if (oppositeIdx < 0) return;

            int currentIdx = -1;
            try {
                var all = System.Windows.Forms.Screen.AllScreens;
                double w = window.ActualWidth > 0 ? window.ActualWidth : (window.Width > 0 ? window.Width : 980);
                double h = window.ActualHeight > 0 ? window.ActualHeight : (window.Height > 0 ? window.Height : 620);
                double cx = window.Left + w / 2.0;
                double cy = window.Top + h / 2.0;
                double dpiX = 1.0;
                double dpiY = 1.0;
                var source = PresentationSource.FromVisual(window);
                if (source != null && source.CompositionTarget != null) {
                    var m = source.CompositionTarget.TransformToDevice;
                    dpiX = m.M11 > 0 ? m.M11 : 1.0;
                    dpiY = m.M22 > 0 ? m.M22 : 1.0;
                }
                var pt = new System.Drawing.Point((int)Math.Round(cx * dpiX), (int)Math.Round(cy * dpiY));
                for (int i = 0; i < all.Length; i++) {
                    if (all[i].Bounds.Contains(pt)) {
                        currentIdx = i;
                        break;
                    }
                }
            } catch { }

            if (currentIdx == kioskIdx || currentIdx < 0) {
                double targetW = window.ActualWidth > 0 ? window.ActualWidth : (window.Width > 0 ? window.Width : 980);
                double targetH = window.ActualHeight > 0 ? window.ActualHeight : (window.Height > 0 ? window.Height : 620);
                if (window.WindowState == WindowState.Minimized) {
                    window.WindowState = WindowState.Normal;
                }
                CenterWindowedOnDisplay(window, oppositeIdx, targetW, targetH);
            }
        }

        public static byte[] CaptureDisplayJpeg(int targetIndex, int maxWidth = 1280, int quality = 75) {
            bool fallback;
            var screen = ResolveScreen(targetIndex, out fallback);
            Rectangle bounds = screen != null
                ? screen.Bounds
                : new Rectangle(0, 0,
                    Math.Max(1, (int)SystemParameters.PrimaryScreenWidth),
                    Math.Max(1, (int)SystemParameters.PrimaryScreenHeight));
            if (bounds.Width <= 0 || bounds.Height <= 0) return null;

            using (var rawBmp = new Bitmap(bounds.Width, bounds.Height, System.Drawing.Imaging.PixelFormat.Format24bppRgb)) {
                using (var g = Graphics.FromImage(rawBmp)) {
                    g.CopyFromScreen(bounds.Location, System.Drawing.Point.Empty, bounds.Size, CopyPixelOperation.SourceCopy);
                }

                Bitmap targetBmp = rawBmp;
                Bitmap resizedBmp = null;
                try {
                    if (maxWidth > 0 && rawBmp.Width > maxWidth) {
                        int newW = maxWidth;
                        int newH = Math.Max(1, (int)Math.Round(rawBmp.Height * ((double)maxWidth / rawBmp.Width)));
                        resizedBmp = new Bitmap(newW, newH, System.Drawing.Imaging.PixelFormat.Format24bppRgb);
                        using (var g2 = Graphics.FromImage(resizedBmp)) {
                            g2.InterpolationMode = InterpolationMode.HighQualityBicubic;
                            g2.DrawImage(rawBmp, 0, 0, newW, newH);
                        }
                        targetBmp = resizedBmp;
                    }

                    using (var ms = new MemoryStream()) {
                        ImageCodecInfo jpgCodec = GetJpegCodec();
                        if (jpgCodec != null) {
                            using (var encParams = new EncoderParameters(1)) {
                                encParams.Param[0] = new EncoderParameter(Encoder.Quality, (long)Math.Max(20, Math.Min(95, quality)));
                                targetBmp.Save(ms, jpgCodec, encParams);
                            }
                        } else {
                            targetBmp.Save(ms, ImageFormat.Jpeg);
                        }
                        return ms.ToArray();
                    }
                } finally {
                    if (resizedBmp != null) resizedBmp.Dispose();
                }
            }
        }

        private static ImageCodecInfo GetJpegCodec() {
            var codecs = ImageCodecInfo.GetImageDecoders();
            for (int i = 0; i < codecs.Length; i++) {
                if (codecs[i].FormatID == ImageFormat.Jpeg.Guid) return codecs[i];
            }
            return null;
        }

        public static void GetDiskFreeBytes(string folderPath, out long freeBytes, out long totalBytes) {
            freeBytes = 0;
            totalBytes = 0;
            try {
                string probe = folderPath;
                if (string.IsNullOrEmpty(probe) || !Directory.Exists(probe)) {
                    probe = AppDomain.CurrentDomain.BaseDirectory;
                }
                string root = Path.GetPathRoot(Path.GetFullPath(probe));
                if (string.IsNullOrEmpty(root)) return;
                if (root.StartsWith("\\\\", StringComparison.Ordinal)) return;
                var di = new DriveInfo(root);
                if (di.IsReady) {
                    freeBytes = di.AvailableFreeSpace;
                    totalBytes = di.TotalSize;
                }
            } catch { }
        }
    }
}
