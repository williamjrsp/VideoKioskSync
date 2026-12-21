using System;
using System.IO;
using System.Text;
using System.Windows.Media.Imaging;

namespace VideoKioskSync {
    /// <summary>
    /// Detects display rotation metadata (0, 90, 180, 270 degrees clockwise)
    /// for MP4/MOV/M4V videos ('tkhd' matrix) and JPEG/image EXIF orientation.
    /// </summary>
    public static class MediaOrientationHelper {
        private const int MaxMp4RecursionDepth = 8;

        public static int GetVideoRotationDegrees(string filePath) {
            int angle;
            uint w, h;
            if (TryGetVideoInfo(filePath, out angle, out w, out h)) {
                return angle;
            }
            return 0;
        }

        public static bool TryGetVideoInfo(string filePath, out int rotationDegrees, out uint tkhdWidth, out uint tkhdHeight) {
            rotationDegrees = 0;
            tkhdWidth = 0;
            tkhdHeight = 0;
            if (string.IsNullOrEmpty(filePath) || !File.Exists(filePath)) return false;

            string ext = Path.GetExtension(filePath);
            if (string.IsNullOrEmpty(ext)) return false;
            ext = ext.ToLowerInvariant();
            if (ext != ".mp4" && ext != ".m4v" && ext != ".mov" && ext != ".3gp") {
                return false;
            }

            try {
                using (var fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite)) {
                    return TryFindMoovVideoInfo(fs, 0, fs.Length, out rotationDegrees, out tkhdWidth, out tkhdHeight);
                }
            } catch { }

            return false;
        }

        public static int GetImageRotationDegrees(string filePath) {
            int rotationDegrees;
            bool flipHorizontal;
            GetImageTransform(filePath, out rotationDegrees, out flipHorizontal);
            return rotationDegrees;
        }

        public static void GetImageTransform(string filePath, out int rotationDegrees, out bool flipHorizontal) {
            rotationDegrees = 0;
            flipHorizontal = false;
            if (string.IsNullOrEmpty(filePath) || !File.Exists(filePath)) return;

            try {
                using (var fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite)) {
                    var decoder = BitmapDecoder.Create(fs, BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.None);
                    if (decoder.Frames.Count > 0) {
                        var meta = decoder.Frames[0].Metadata as BitmapMetadata;
                        if (meta != null) {
                            object val = null;
                            if (meta.ContainsQuery("System.Photo.Orientation")) {
                                val = meta.GetQuery("System.Photo.Orientation");
                            } else if (meta.ContainsQuery("/app1/ifd/{ushort=274}")) {
                                val = meta.GetQuery("/app1/ifd/{ushort=274}");
                            }
                            if (val != null) {
                                int orientation = Convert.ToInt32(val);
                                switch (orientation) {
                                    case 2: rotationDegrees = 0; flipHorizontal = true; break;
                                    case 3: rotationDegrees = 180; flipHorizontal = false; break;
                                    case 4: rotationDegrees = 180; flipHorizontal = true; break;
                                    case 5: rotationDegrees = 90; flipHorizontal = true; break;
                                    case 6: rotationDegrees = 90; flipHorizontal = false; break;
                                    case 7: rotationDegrees = 270; flipHorizontal = true; break;
                                    case 8: rotationDegrees = 270; flipHorizontal = false; break;
                                }
                            }
                        }
                    }
                }
            } catch { }
        }

        private static bool TryFindMoovVideoInfo(Stream fs, long startPos, long endPos, out int angle, out uint width, out uint height, int depth = 0) {
            angle = 0;
            width = 0;
            height = 0;

            if (depth > MaxMp4RecursionDepth || startPos < 0 || startPos >= endPos) return false;

            bool hasFallback = false;
            int fallbackAngle = 0;
            uint fallbackW = 0;
            uint fallbackH = 0;

            fs.Position = startPos;
            byte[] hdr = new byte[8];
            byte[] extBuf = new byte[8];

            int boxCount = 0;
            while (fs.Position + 8 <= endPos && boxCount < 2048) {
                boxCount++;
                long boxStart = fs.Position;
                if (ReadExact(fs, hdr, 8) != 8) break;

                uint size32 = ReadUInt32BE(hdr, 0);
                string type = Encoding.ASCII.GetString(hdr, 4, 4);

                long headerSize = 8;
                long boxSize = size32;
                if (size32 == 1) {
                    if (ReadExact(fs, extBuf, 8) != 8) break;
                    headerSize = 16;
                    ulong extSize = ReadUInt64BE(extBuf, 0);
                    if (extSize > (ulong)long.MaxValue) break;
                    boxSize = (long)extSize;
                } else if (size32 == 0) {
                    boxSize = endPos - boxStart;
                }

                if (boxSize < headerSize) break;
                long maxRemaining = endPos - boxStart;
                long boxEnd = boxSize >= maxRemaining ? endPos : boxStart + boxSize;
                long contentStart = boxStart + headerSize;

                if (type == "moov") {
                    if (TryFindMoovVideoInfo(fs, contentStart, boxEnd, out angle, out width, out height, depth + 1)) {
                        return true;
                    }
                } else if (type == "trak") {
                    int trakAngle;
                    uint trakW, trakH;
                    bool hasHdlr, isVideo;
                    if (TryParseTrak(fs, contentStart, boxEnd, out trakAngle, out trakW, out trakH, out hasHdlr, out isVideo)) {
                        if (hasHdlr && isVideo) {
                            angle = trakAngle;
                            width = trakW;
                            height = trakH;
                            return true;
                        }
                        if (!hasHdlr && !hasFallback) {
                            hasFallback = true;
                            fallbackAngle = trakAngle;
                            fallbackW = trakW;
                            fallbackH = trakH;
                        }
                    }
                }

                fs.Position = boxEnd;
            }

            if (hasFallback) {
                angle = fallbackAngle;
                width = fallbackW;
                height = fallbackH;
                return true;
            }

            return false;
        }

        private static bool TryParseTrak(Stream fs, long startPos, long endPos, out int angle, out uint width, out uint height, out bool hasHdlr, out bool isVideo) {
            angle = 0;
            width = 0;
            height = 0;
            hasHdlr = false;
            isVideo = false;
            bool hasTkhd = false;

            fs.Position = startPos;
            byte[] hdr = new byte[8];
            byte[] extBuf = new byte[8];

            int boxCount = 0;
            while (fs.Position + 8 <= endPos && boxCount < 2048) {
                boxCount++;
                long boxStart = fs.Position;
                if (ReadExact(fs, hdr, 8) != 8) break;

                uint size32 = ReadUInt32BE(hdr, 0);
                string type = Encoding.ASCII.GetString(hdr, 4, 4);

                long headerSize = 8;
                long boxSize = size32;
                if (size32 == 1) {
                    if (ReadExact(fs, extBuf, 8) != 8) break;
                    headerSize = 16;
                    ulong extSize = ReadUInt64BE(extBuf, 0);
                    if (extSize > (ulong)long.MaxValue) break;
                    boxSize = (long)extSize;
                } else if (size32 == 0) {
                    boxSize = endPos - boxStart;
                }

                if (boxSize < headerSize) break;
                long maxRemaining = endPos - boxStart;
                long boxEnd = boxSize >= maxRemaining ? endPos : boxStart + boxSize;
                long contentStart = boxStart + headerSize;

                if (type == "tkhd") {
                    if (TryParseTkhd(fs, contentStart, boxEnd, out angle, out width, out height)) {
                        hasTkhd = true;
                    }
                } else if (type == "mdia") {
                    bool mdiaHasHdlr, mdiaIsVideo;
                    TryFindMdiaHandler(fs, contentStart, boxEnd, out mdiaHasHdlr, out mdiaIsVideo);
                    if (mdiaHasHdlr) {
                        hasHdlr = true;
                        isVideo = mdiaIsVideo;
                    }
                }

                fs.Position = boxEnd;
            }

            return hasTkhd && width > 0 && height > 0;
        }

        private static void TryFindMdiaHandler(Stream fs, long startPos, long endPos, out bool hasHdlr, out bool isVideo) {
            hasHdlr = false;
            isVideo = false;

            fs.Position = startPos;
            byte[] hdr = new byte[8];
            byte[] extBuf = new byte[8];

            int boxCount = 0;
            while (fs.Position + 8 <= endPos && boxCount < 2048) {
                boxCount++;
                long boxStart = fs.Position;
                if (ReadExact(fs, hdr, 8) != 8) break;

                uint size32 = ReadUInt32BE(hdr, 0);
                string type = Encoding.ASCII.GetString(hdr, 4, 4);

                long headerSize = 8;
                long boxSize = size32;
                if (size32 == 1) {
                    if (ReadExact(fs, extBuf, 8) != 8) break;
                    headerSize = 16;
                    ulong extSize = ReadUInt64BE(extBuf, 0);
                    if (extSize > (ulong)long.MaxValue) break;
                    boxSize = (long)extSize;
                } else if (size32 == 0) {
                    boxSize = endPos - boxStart;
                }

                if (boxSize < headerSize) break;
                long maxRemaining = endPos - boxStart;
                long boxEnd = boxSize >= maxRemaining ? endPos : boxStart + boxSize;
                long contentStart = boxStart + headerSize;

                if (type == "hdlr") {
                    // FullBox hdlr: version(1) + flags(3) + pre_defined(4) + handler_type(4)
                    if (contentStart + 12 <= boxEnd) {
                        fs.Position = contentStart + 8;
                        byte[] hdlrType = new byte[4];
                        if (ReadExact(fs, hdlrType, 4) == 4) {
                            hasHdlr = true;
                            isVideo = string.Equals(Encoding.ASCII.GetString(hdlrType, 0, 4), "vide", StringComparison.Ordinal);
                            return;
                        }
                    }
                }

                fs.Position = boxEnd;
            }
        }

        private static bool TryParseTkhd(Stream fs, long contentStart, long boxEnd, out int angle, out uint widthPixels, out uint heightPixels) {
            angle = 0;
            widthPixels = 0;
            heightPixels = 0;
            if (contentStart + 4 > boxEnd) return false;

            fs.Position = contentStart;
            int version = fs.ReadByte();
            if (version != 0 && version != 1) return false;

            // Layout ISO 14496-12 tkhd após header (8 bytes):
            // version(1) + flags(3) = 4
            // v0: creation(4) + mod(4) + trackId(4) + reserved(4) + duration(4) = 20
            // v1: creation(8) + mod(8) + trackId(4) + reserved(4) + duration(8) = 32
            // comum: reserved(8) + layer(2) + altGroup(2) + volume(2) + reserved(2) = 16
            // matrix(36) + width(4) + height(4) = 44
            long matrixOffset = contentStart + 4 + (version == 1 ? 32 : 20) + 16;
            if (matrixOffset + 44 > boxEnd) return false;

            fs.Position = matrixOffset;
            byte[] buf = new byte[44];
            if (ReadExact(fs, buf, 44) != 44) return false;

            uint rawWidth = ReadUInt32BE(buf, 36);
            uint rawHeight = ReadUInt32BE(buf, 40);
            if (rawWidth == 0 || rawHeight == 0) {
                // Faixa de áudio ou metadados (sem dimensões de vídeo)
                return false;
            }

            widthPixels = rawWidth >> 16;
            heightPixels = rawHeight >> 16;
            if (widthPixels == 0) widthPixels = 1;
            if (heightPixels == 0) heightPixels = 1;

            double a = ReadInt32BE(buf, 0) / 65536.0;
            double b = ReadInt32BE(buf, 4) / 65536.0;

            double rad = Math.Atan2(b, a);
            int deg = ((int)Math.Round(rad * 180.0 / Math.PI) % 360 + 360) % 360;

            if (deg >= 45 && deg < 135) angle = 90;
            else if (deg >= 135 && deg < 225) angle = 180;
            else if (deg >= 225 && deg < 315) angle = 270;
            else angle = 0;

            return true;
        }

        private static int ReadExact(Stream s, byte[] buf, int count) {
            int offset = 0;
            while (offset < count) {
                int n = s.Read(buf, offset, count - offset);
                if (n <= 0) break;
                offset += n;
            }
            return offset;
        }

        private static uint ReadUInt32BE(byte[] b, int offset) {
            return ((uint)b[offset] << 24) |
                   ((uint)b[offset + 1] << 16) |
                   ((uint)b[offset + 2] << 8) |
                   b[offset + 3];
        }

        private static int ReadInt32BE(byte[] b, int offset) {
            return (int)ReadUInt32BE(b, offset);
        }

        private static ulong ReadUInt64BE(byte[] b, int offset) {
            return ((ulong)ReadUInt32BE(b, offset) << 32) | ReadUInt32BE(b, offset + 4);
        }
    }
}
