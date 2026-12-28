using System;
using System.Collections.Generic;
using System.Text;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace VideoKioskSync
{
    /// <summary>
    /// Gerador de QR Code puro em C# 5 (ISO 18004, versões 1–10, ECC M, modo Byte UTF-8).
    /// Zero dependências externas; compatível com .NET Framework 4.x / csc.exe.
    /// </summary>
    public static class QrCodeGenerator
    {
        // Capacidade de bytes (modo Byte, ECC M) para versões 1..18
        private static readonly int[] ByteCapacityM = new int[] {
            0, 14, 26, 42, 62, 84, 106, 122, 152, 180, 213,
            251, 287, 331, 362, 412, 450, 504, 560
        };

        // Total de codewords de dados (ECC M) para versões 1..18
        private static readonly int[] DataCodewordsM = new int[] {
            0, 16, 28, 44, 64, 86, 108, 124, 154, 182, 216,
            254, 290, 334, 365, 415, 453, 507, 563
        };

        // Codewords de ECC por bloco (ECC M) para versões 1..18
        private static readonly int[] EccPerBlockM = new int[] {
            0, 10, 16, 26, 18, 24, 16, 18, 22, 22, 26,
            30, 22, 22, 24, 24, 28, 28, 26
        };

        // Quantidade de blocos grupo 1 e grupo 2 (ECC M) para versões 1..18
        private static readonly int[] NumBlocks1M = new int[] {
            0, 1, 1, 1, 2, 2, 4, 4, 2, 3, 4,
            1, 6, 8, 4, 5, 7, 10, 9
        };
        private static readonly int[] DataPerBlock1M = new int[] {
            0, 16, 28, 44, 32, 43, 27, 31, 38, 36, 43,
            50, 36, 37, 40, 41, 45, 46, 43
        };
        private static readonly int[] NumBlocks2M = new int[] {
            0, 0, 0, 0, 0, 0, 0, 0, 2, 2, 1,
            4, 2, 1, 5, 5, 3, 1, 4
        };
        private static readonly int[] DataPerBlock2M = new int[] {
            0, 0, 0, 0, 0, 0, 0, 0, 39, 37, 44,
            51, 37, 38, 41, 42, 46, 47, 44
        };

        // Posições de alignment patterns para versões 1..18
        private static readonly int[][] AlignmentPositions = new int[][] {
            new int[0],
            new int[0],
            new int[] { 6, 18 },
            new int[] { 6, 22 },
            new int[] { 6, 26 },
            new int[] { 6, 30 },
            new int[] { 6, 34 },
            new int[] { 6, 22, 38 },
            new int[] { 6, 24, 42 },
            new int[] { 6, 26, 46 },
            new int[] { 6, 28, 50 },
            new int[] { 6, 30, 54 },
            new int[] { 6, 32, 58 },
            new int[] { 6, 34, 62 },
            new int[] { 6, 26, 46, 66 },
            new int[] { 6, 26, 48, 70 },
            new int[] { 6, 26, 50, 74 },
            new int[] { 6, 30, 54, 78 },
            new int[] { 6, 30, 56, 82 }
        };

        private static readonly int[] GfExp = new int[512];
        private static readonly int[] GfLog = new int[256];

        static QrCodeGenerator()
        {
            int x = 1;
            for (int i = 0; i < 255; i++)
            {
                GfExp[i] = x;
                GfLog[x] = i;
                x <<= 1;
                if ((x & 0x100) != 0)
                {
                    x ^= 0x11D;
                }
            }
            for (int i = 255; i < 512; i++)
            {
                GfExp[i] = GfExp[i - 255];
            }
        }

        public static bool IsSupportedUrl(string text, out string error)
        {
            error = null;
            if (string.IsNullOrWhiteSpace(text))
            {
                return true;
            }
            string trimmed = text.Trim();
            Uri uri;
            if (!Uri.TryCreate(trimmed, UriKind.Absolute, out uri) ||
                (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
            {
                error = "Informe uma URL completa iniciando com http:// ou https://.";
                return false;
            }
            byte[] utf8 = Encoding.UTF8.GetBytes(trimmed);
            if (utf8.Length > ByteCapacityM[18])
            {
                error = string.Format("URL muito longa para o QR Code (máximo {0} bytes).", ByteCapacityM[18]);
                return false;
            }
            return true;
        }

        public static string NormalizeUrlForQr(string rawUrl, string fallbackTitle)
        {
            if (string.IsNullOrWhiteSpace(rawUrl))
            {
                return string.Empty;
            }
            string trimmed = rawUrl.Trim();
            Uri uri;
            if (!Uri.TryCreate(trimmed, UriKind.Absolute, out uri) ||
                (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
            {
                return string.Empty;
            }

            string clean = StripTrackingParams(uri);
            if (Encoding.UTF8.GetByteCount(clean) <= ByteCapacityM[18])
            {
                return clean;
            }

            if (!string.IsNullOrWhiteSpace(fallbackTitle))
            {
                string t = fallbackTitle.Trim();
                if (t.Length > 90) t = t.Substring(0, 90).TrimEnd();
                return "https://news.google.com/search?q=" + Uri.EscapeDataString(t) + "&hl=pt-BR";
            }
            return string.Empty;
        }

        private static string StripTrackingParams(Uri uri)
        {
            try
            {
                string q = uri.Query;
                if (string.IsNullOrEmpty(q) || q == "?")
                {
                    return uri.GetLeftPart(UriPartial.Path) + uri.Fragment;
                }
                string raw = q.StartsWith("?") ? q.Substring(1) : q;
                string[] parts = raw.Split(new char[] { '&' }, StringSplitOptions.RemoveEmptyEntries);
                var kept = new List<string>(parts.Length);
                for (int i = 0; i < parts.Length; i++)
                {
                    string part = parts[i];
                    int eq = part.IndexOf('=');
                    string key = (eq >= 0 ? part.Substring(0, eq) : part).ToLowerInvariant();
                    if (key == "utm_source" || key == "utm_medium" || key == "utm_campaign" ||
                        key == "utm_term" || key == "utm_content" || key == "fbclid" || key == "gclid")
                    {
                        continue;
                    }
                    kept.Add(part);
                }
                string basePath = uri.GetLeftPart(UriPartial.Path);
                if (kept.Count == 0)
                {
                    return basePath + uri.Fragment;
                }
                return basePath + "?" + string.Join("&", kept.ToArray()) + uri.Fragment;
            }
            catch
            {
                return uri.AbsoluteUri;
            }
        }

        public static bool[,] EncodeMatrix(string text)
        {
            if (string.IsNullOrEmpty(text))
            {
                return null;
            }

            byte[] dataBytes = Encoding.UTF8.GetBytes(text);
            int version = -1;
            for (int v = 1; v <= 18; v++)
            {
                if (dataBytes.Length <= ByteCapacityM[v])
                {
                    version = v;
                    break;
                }
            }
            if (version < 0)
            {
                return null;
            }

            // 1. Monta stream de bits (Modo Byte = 0100)
            int totalDataCw = DataCodewordsM[version];
            var bits = new List<int>(totalDataCw * 8);

            AppendBits(bits, 0x4, 4); // Mode indicator: Byte
            int ccBits = version <= 9 ? 8 : 16;
            AppendBits(bits, dataBytes.Length, ccBits);
            for (int i = 0; i < dataBytes.Length; i++)
            {
                AppendBits(bits, dataBytes[i], 8);
            }

            int maxBits = totalDataCw * 8;
            int termLen = Math.Min(4, maxBits - bits.Count);
            AppendBits(bits, 0, termLen);
            while (bits.Count % 8 != 0)
            {
                bits.Add(0);
            }

            byte[] dataCw = new byte[totalDataCw];
            int cwIdx = 0;
            for (int i = 0; i < bits.Count; i += 8)
            {
                int val = 0;
                for (int b = 0; b < 8; b++)
                {
                    val = (val << 1) | bits[i + b];
                }
                dataCw[cwIdx++] = (byte)val;
            }
            bool altPad = true;
            while (cwIdx < totalDataCw)
            {
                dataCw[cwIdx++] = (byte)(altPad ? 0xEC : 0x11);
                altPad = !altPad;
            }

            // 2. Divide em blocos e calcula ECC Reed-Solomon
            int eccLen = EccPerBlockM[version];
            int nb1 = NumBlocks1M[version];
            int db1 = DataPerBlock1M[version];
            int nb2 = NumBlocks2M[version];
            int db2 = DataPerBlock2M[version];
            int totalBlocks = nb1 + nb2;

            byte[][] dataBlocks = new byte[totalBlocks][];
            byte[][] eccBlocks = new byte[totalBlocks][];
            byte[] genPoly = BuildRsGenerator(eccLen);

            int offset = 0;
            for (int b = 0; b < totalBlocks; b++)
            {
                int bLen = b < nb1 ? db1 : db2;
                dataBlocks[b] = new byte[bLen];
                Array.Copy(dataCw, offset, dataBlocks[b], 0, bLen);
                offset += bLen;
                eccBlocks[b] = ComputeRsEcc(dataBlocks[b], eccLen, genPoly);
            }

            // 3. Interleave data + ecc codewords
            var finalCw = new List<byte>(totalDataCw + totalBlocks * eccLen);
            int maxDataLen = Math.Max(db1, db2);
            for (int i = 0; i < maxDataLen; i++)
            {
                for (int b = 0; b < totalBlocks; b++)
                {
                    if (i < dataBlocks[b].Length)
                    {
                        finalCw.Add(dataBlocks[b][i]);
                    }
                }
            }
            for (int i = 0; i < eccLen; i++)
            {
                for (int b = 0; b < totalBlocks; b++)
                {
                    finalCw.Add(eccBlocks[b][i]);
                }
            }

            // 4. Constrói matriz e aplica melhor máscara (0..7)
            int size = version * 4 + 17;
            bool[,] bestMatrix = null;
            int bestPenalty = int.MaxValue;

            for (int mask = 0; mask < 8; mask++)
            {
                bool[,] modules = new bool[size, size];
                bool[,] isFunc = new bool[size, size];
                DrawFunctionPatterns(modules, isFunc, version, size);
                PlaceDataBits(modules, isFunc, size, finalCw);
                ApplyMask(modules, isFunc, size, mask);
                DrawFormatBits(modules, isFunc, size, mask);

                int penalty = CalculatePenalty(modules, size);
                if (penalty < bestPenalty)
                {
                    bestPenalty = penalty;
                    bestMatrix = modules;
                }
            }

            return bestMatrix;
        }

        public static BitmapSource CreateBitmapSource(string text, int targetSizePx)
        {
            bool[,] matrix = EncodeMatrix(text);
            if (matrix == null) return null;

            int modCount = matrix.GetLength(0);
            int quiet = 4;
            int totalMods = modCount + quiet * 2;
            int scale = Math.Max(1, targetSizePx / totalMods);
            int imgSize = totalMods * scale;

            byte[] pixels = new byte[imgSize * imgSize];
            for (int i = 0; i < pixels.Length; i++)
            {
                pixels[i] = 255; // branco
            }

            for (int r = 0; r < modCount; r++)
            {
                for (int c = 0; c < modCount; c++)
                {
                    if (!matrix[r, c]) continue;
                    int y0 = (r + quiet) * scale;
                    int x0 = (c + quiet) * scale;
                    for (int dy = 0; dy < scale; dy++)
                    {
                        int rowOffset = (y0 + dy) * imgSize + x0;
                        for (int dx = 0; dx < scale; dx++)
                        {
                            pixels[rowOffset + dx] = 0; // preto
                        }
                    }
                }
            }

            var bmp = BitmapSource.Create(
                imgSize,
                imgSize,
                96,
                96,
                PixelFormats.Gray8,
                null,
                pixels,
                imgSize);
            bmp.Freeze();
            return bmp;
        }

        private static void AppendBits(List<int> bits, int value, int count)
        {
            for (int i = count - 1; i >= 0; i--)
            {
                bits.Add((value >> i) & 1);
            }
        }

        private static byte[] BuildRsGenerator(int degree)
        {
            byte[] poly = new byte[degree];
            poly[degree - 1] = 1;
            int root = 1;
            for (int i = 0; i < degree; i++)
            {
                for (int j = 0; j < degree; j++)
                {
                    poly[j] = (byte)GfMul(poly[j], root);
                    if (j + 1 < degree)
                    {
                        poly[j] ^= poly[j + 1];
                    }
                }
                root = GfMul(root, 2);
            }
            return poly;
        }

        private static byte[] ComputeRsEcc(byte[] data, int eccLen, byte[] gen)
        {
            byte[] rem = new byte[eccLen];
            for (int i = 0; i < data.Length; i++)
            {
                byte factor = (byte)(data[i] ^ rem[0]);
                for (int j = 0; j < eccLen - 1; j++)
                {
                    rem[j] = rem[j + 1];
                }
                rem[eccLen - 1] = 0;
                for (int j = 0; j < eccLen; j++)
                {
                    rem[j] ^= (byte)GfMul(gen[j], factor);
                }
            }
            return rem;
        }

        private static int GfMul(int a, int b)
        {
            if (a == 0 || b == 0) return 0;
            return GfExp[GfLog[a] + GfLog[b]];
        }

        private static void DrawFunctionPatterns(bool[,] modules, bool[,] isFunc, int version, int size)
        {
            DrawFinderPattern(modules, isFunc, size, 0, 0);
            DrawFinderPattern(modules, isFunc, size, size - 7, 0);
            DrawFinderPattern(modules, isFunc, size, 0, size - 7);

            // Separators
            for (int i = 0; i < 8; i++)
            {
                SetFunc(modules, isFunc, size, 7, i, false);
                SetFunc(modules, isFunc, size, i, 7, false);
                SetFunc(modules, isFunc, size, size - 8, i, false);
                SetFunc(modules, isFunc, size, size - 1 - i, 7, false);
                SetFunc(modules, isFunc, size, 7, size - 1 - i, false);
                SetFunc(modules, isFunc, size, i, size - 8, false);
            }

            // Timing patterns
            for (int i = 8; i < size - 8; i++)
            {
                bool dark = (i % 2) == 0;
                SetFunc(modules, isFunc, size, 6, i, dark);
                SetFunc(modules, isFunc, size, i, 6, dark);
            }

            // Alignment patterns
            int[] pos = AlignmentPositions[version];
            for (int i = 0; i < pos.Length; i++)
            {
                for (int j = 0; j < pos.Length; j++)
                {
                    int r = pos[i];
                    int c = pos[j];
                    if (isFunc[r, c]) continue;
                    DrawAlignmentPattern(modules, isFunc, r, c);
                }
            }

            // Dark module
            SetFunc(modules, isFunc, size, size - 8, 8, true);

            // Reserve format info areas
            for (int i = 0; i < 9; i++)
            {
                if (i != 6)
                {
                    ReserveFunc(isFunc, 8, i);
                    ReserveFunc(isFunc, i, 8);
                }
            }
            for (int i = 0; i < 8; i++)
            {
                ReserveFunc(isFunc, 8, size - 1 - i);
                ReserveFunc(isFunc, size - 1 - i, 8);
            }

            // Version info (versions 7..10)
            if (version >= 7)
            {
                int rem = version;
                for (int i = 0; i < 12; i++)
                {
                    rem = (rem << 1) ^ (((rem >> 11) & 1) * 0x1F25);
                }
                int bits = (version << 12) | rem;
                for (int i = 0; i < 18; i++)
                {
                    bool bit = ((bits >> i) & 1) != 0;
                    int a = size - 11 + (i % 3);
                    int b = i / 3;
                    SetFunc(modules, isFunc, size, a, b, bit);
                    SetFunc(modules, isFunc, size, b, a, bit);
                }
            }
        }

        private static void DrawFinderPattern(bool[,] modules, bool[,] isFunc, int size, int r0, int c0)
        {
            for (int dr = 0; dr < 7; dr++)
            {
                for (int dc = 0; dc < 7; dc++)
                {
                    bool dark = dr == 0 || dr == 6 || dc == 0 || dc == 6 ||
                                (dr >= 2 && dr <= 4 && dc >= 2 && dc <= 4);
                    SetFunc(modules, isFunc, size, r0 + dr, c0 + dc, dark);
                }
            }
        }

        private static void DrawAlignmentPattern(bool[,] modules, bool[,] isFunc, int rCenter, int cCenter)
        {
            for (int dr = -2; dr <= 2; dr++)
            {
                for (int dc = -2; dc <= 2; dc++)
                {
                    int dist = Math.Max(Math.Abs(dr), Math.Abs(dc));
                    bool dark = dist != 1;
                    modules[rCenter + dr, cCenter + dc] = dark;
                    isFunc[rCenter + dr, cCenter + dc] = true;
                }
            }
        }

        private static void SetFunc(bool[,] modules, bool[,] isFunc, int size, int r, int c, bool dark)
        {
            if (r < 0 || r >= size || c < 0 || c >= size) return;
            modules[r, c] = dark;
            isFunc[r, c] = true;
        }

        private static void ReserveFunc(bool[,] isFunc, int r, int c)
        {
            isFunc[r, c] = true;
        }

        private static void PlaceDataBits(bool[,] modules, bool[,] isFunc, int size, List<byte> data)
        {
            int bitIdx = 0;
            int totalBits = data.Count * 8;
            bool upward = true;

            for (int right = size - 1; right >= 1; right -= 2)
            {
                if (right == 6) right = 5;
                for (int vert = 0; vert < size; vert++)
                {
                    int r = upward ? (size - 1 - vert) : vert;
                    for (int lr = 0; lr < 2; lr++)
                    {
                        int c = right - lr;
                        if (isFunc[r, c]) continue;
                        bool dark = false;
                        if (bitIdx < totalBits)
                        {
                            dark = ((data[bitIdx >> 3] >> (7 - (bitIdx & 7))) & 1) != 0;
                            bitIdx++;
                        }
                        modules[r, c] = dark;
                    }
                }
                upward = !upward;
            }
        }

        private static void ApplyMask(bool[,] modules, bool[,] isFunc, int size, int mask)
        {
            for (int r = 0; r < size; r++)
            {
                for (int c = 0; c < size; c++)
                {
                    if (isFunc[r, c]) continue;
                    bool invert = false;
                    switch (mask)
                    {
                        case 0: invert = ((r + c) % 2) == 0; break;
                        case 1: invert = (r % 2) == 0; break;
                        case 2: invert = (c % 3) == 0; break;
                        case 3: invert = ((r + c) % 3) == 0; break;
                        case 4: invert = (((r / 2) + (c / 3)) % 2) == 0; break;
                        case 5: invert = ((r * c) % 2 + (r * c) % 3) == 0; break;
                        case 6: invert = ((((r * c) % 2) + ((r * c) % 3)) % 2) == 0; break;
                        case 7: invert = ((((r + c) % 2) + ((r * c) % 3)) % 2) == 0; break;
                    }
                    if (invert)
                    {
                        modules[r, c] = !modules[r, c];
                    }
                }
            }
        }

        private static void DrawFormatBits(bool[,] modules, bool[,] isFunc, int size, int mask)
        {
            // ECC Level M = 00
            int data = (0 << 3) | mask;
            int rem = data;
            for (int i = 0; i < 10; i++)
            {
                rem = (rem << 1) ^ (((rem >> 9) & 1) * 0x537);
            }
            int bits = ((data << 10) | rem) ^ 0x5412;

            for (int i = 0; i <= 5; i++)
            {
                bool bit = ((bits >> i) & 1) != 0;
                modules[8, i] = bit;
            }
            modules[8, 7] = ((bits >> 6) & 1) != 0;
            modules[8, 8] = ((bits >> 7) & 1) != 0;
            modules[7, 8] = ((bits >> 8) & 1) != 0;
            for (int i = 9; i < 15; i++)
            {
                modules[14 - i, 8] = ((bits >> i) & 1) != 0;
            }

            for (int i = 0; i < 8; i++)
            {
                modules[size - 1 - i, 8] = ((bits >> i) & 1) != 0;
            }
            for (int i = 8; i < 15; i++)
            {
                modules[8, size - 15 + i] = ((bits >> i) & 1) != 0;
            }
        }

        private static int CalculatePenalty(bool[,] modules, int size)
        {
            int penalty = 0;

            // Rule 1: horizontal & vertical runs >= 5
            for (int r = 0; r < size; r++)
            {
                int runH = 1;
                int runV = 1;
                for (int c = 1; c < size; c++)
                {
                    if (modules[r, c] == modules[r, c - 1]) runH++;
                    else
                    {
                        if (runH >= 5) penalty += 3 + (runH - 5);
                        runH = 1;
                    }

                    if (modules[c, r] == modules[c - 1, r]) runV++;
                    else
                    {
                        if (runV >= 5) penalty += 3 + (runV - 5);
                        runV = 1;
                    }
                }
                if (runH >= 5) penalty += 3 + (runH - 5);
                if (runV >= 5) penalty += 3 + (runV - 5);
            }

            // Rule 2: 2x2 blocks
            for (int r = 0; r < size - 1; r++)
            {
                for (int c = 0; c < size - 1; c++)
                {
                    bool v = modules[r, c];
                    if (modules[r, c + 1] == v && modules[r + 1, c] == v && modules[r + 1, c + 1] == v)
                    {
                        penalty += 3;
                    }
                }
            }

            // Rule 4: dark ratio
            int darkCount = 0;
            for (int r = 0; r < size; r++)
            {
                for (int c = 0; c < size; c++)
                {
                    if (modules[r, c]) darkCount++;
                }
            }
            int total = size * size;
            int k = Math.Abs((darkCount * 20 - total * 10) / total);
            penalty += k * 10;

            return penalty;
        }
    }
}
