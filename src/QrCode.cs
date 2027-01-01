using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Text;

namespace Companian
{
    /// <summary>
    /// Minimal ISO/IEC 18004 QR Code generator (Byte mode, Error Correction Level L, Versions 1-9).
    /// Zero external dependencies; encodes up to 230 UTF-8 bytes (LAN URLs with tokens and Wi-Fi payloads).
    /// </summary>
    internal static class QrCode
    {
        // Version metadata (index 0 unused; 1..9): total data codewords, EC codewords per block, block count.
        private static readonly int[] DataCodewords = { 0, 19, 34, 55, 80, 108, 136, 156, 194, 232 };
        private static readonly int[] EcPerBlock = { 0, 7, 10, 15, 20, 26, 18, 20, 24, 30 };
        private static readonly int[] BlockCount = { 0, 1, 1, 1, 1, 1, 2, 2, 2, 2 };
        private static readonly int[] MaxBytes = { 0, 17, 32, 53, 78, 106, 134, 154, 192, 230 };
        private static readonly int[][] AlignmentCoords =
        {
            null,
            new int[0],
            new[] { 6, 18 },
            new[] { 6, 22 },
            new[] { 6, 26 },
            new[] { 6, 30 },
            new[] { 6, 34 },
            new[] { 6, 22, 38 },
            new[] { 6, 24, 42 },
            new[] { 6, 26, 46 }
        };

        private static readonly byte[] GfExp = new byte[512];
        private static readonly byte[] GfLog = new byte[256];

        static QrCode()
        {
            int x = 1;
            for (int i = 0; i < 255; i++)
            {
                GfExp[i] = (byte)x;
                GfLog[x] = (byte)i;
                x <<= 1;
                if ((x & 0x100) != 0) x ^= 0x11D;
            }
            for (int i = 255; i < 512; i++)
                GfExp[i] = GfExp[i - 255];
        }

        public static string BuildWifiPayload(string ssid, string password)
        {
            string s = EscapeWifi(ssid ?? "");
            string p = EscapeWifi(password ?? "");
            if (p.Length == 0)
                return "WIFI:T:nopass;S:" + s + ";;";
            return "WIFI:T:WPA;S:" + s + ";P:" + p + ";;";
        }

        private static string EscapeWifi(string value)
        {
            StringBuilder sb = new StringBuilder(value.Length + 8);
            foreach (char ch in value)
            {
                if (ch == '\\' || ch == ';' || ch == ',' || ch == ':' || ch == '"')
                    sb.Append('\\');
                sb.Append(ch);
            }
            return sb.ToString();
        }

        public static bool[,] Encode(string text)
        {
            byte[] payload = Encoding.UTF8.GetBytes(text ?? "");
            int version = 0;
            for (int v = 1; v <= 9; v++)
            {
                if (payload.Length <= MaxBytes[v]) { version = v; break; }
            }
            if (version == 0)
                throw new ArgumentException("QR payload exceeds 230 UTF-8 bytes.");

            byte[] data = BuildDataCodewords(payload, version);
            byte[] finalBytes = InterleaveWithEcc(data, version);

            int size = 17 + version * 4;
            bool[,] bestMatrix = null;
            int bestPenalty = int.MaxValue;

            for (int mask = 0; mask < 8; mask++)
            {
                bool[,] isFunc = new bool[size, size];
                bool[,] modules = new bool[size, size];

                DrawFunctionPatterns(modules, isFunc, version);
                DrawCodewords(modules, isFunc, finalBytes);
                ApplyMask(modules, isFunc, mask);
                DrawFormatBits(modules, mask);

                int penalty = ComputePenalty(modules);
                if (penalty < bestPenalty)
                {
                    bestPenalty = penalty;
                    bestMatrix = modules;
                }
            }
            return bestMatrix;
        }

        public static Bitmap Render(string text, int pixelSize, Color dark, Color light)
        {
            bool[,] matrix = Encode(text);
            int n = matrix.GetLength(0);
            int quiet = 4;
            int total = n + quiet * 2;
            int scale = Math.Max(2, pixelSize / total);
            int canvas = total * scale;

            Bitmap raw = new Bitmap(canvas, canvas);
            using (Graphics g = Graphics.FromImage(raw))
            {
                g.Clear(light);
                using (SolidBrush br = new SolidBrush(dark))
                {
                    for (int y = 0; y < n; y++)
                    {
                        for (int x = 0; x < n; x++)
                        {
                            if (matrix[y, x])
                                g.FillRectangle(br, (x + quiet) * scale, (y + quiet) * scale, scale, scale);
                        }
                    }
                }
            }

            if (canvas == pixelSize) return raw;
            Bitmap scaled = new Bitmap(pixelSize, pixelSize);
            using (Graphics g = Graphics.FromImage(scaled))
            {
                g.InterpolationMode = InterpolationMode.NearestNeighbor;
                g.PixelOffsetMode = PixelOffsetMode.Half;
                g.Clear(light);
                g.DrawImage(raw, 0, 0, pixelSize, pixelSize);
            }
            raw.Dispose();
            return scaled;
        }

        private static byte[] BuildDataCodewords(byte[] payload, int version)
        {
            int capBits = DataCodewords[version] * 8;
            bool[] bits = new bool[capBits];
            int pos = 0;

            // Byte mode indicator: 0100
            AppendBits(bits, ref pos, 0x4, 4);
            // Character count indicator: 8 bits for Versions 1-9
            AppendBits(bits, ref pos, payload.Length, 8);
            for (int i = 0; i < payload.Length; i++)
                AppendBits(bits, ref pos, payload[i], 8);

            // Terminator (up to 4 zero bits)
            int term = Math.Min(4, capBits - pos);
            pos += term;
            // Pad to byte boundary
            while ((pos % 8) != 0 && pos < capBits) pos++;

            int byteCount = DataCodewords[version];
            byte[] data = new byte[byteCount];
            for (int i = 0; i < pos; i++)
            {
                if (bits[i])
                    data[i / 8] |= (byte)(1 << (7 - (i % 8)));
            }
            int idx = pos / 8;
            bool toggle = true;
            while (idx < byteCount)
            {
                data[idx++] = toggle ? (byte)0xEC : (byte)0x11;
                toggle = !toggle;
            }
            return data;
        }

        private static void AppendBits(bool[] bits, ref int pos, int value, int count)
        {
            for (int i = count - 1; i >= 0; i--)
                bits[pos++] = ((value >> i) & 1) != 0;
        }

        private static byte[] InterleaveWithEcc(byte[] data, int version)
        {
            int blocks = BlockCount[version];
            int ecLen = EcPerBlock[version];
            int blockDataLen = data.Length / blocks;

            byte[][] dataBlocks = new byte[blocks][];
            byte[][] ecBlocks = new byte[blocks][];
            byte[] poly = RsGeneratorPoly(ecLen);

            for (int b = 0; b < blocks; b++)
            {
                byte[] chunk = new byte[blockDataLen];
                Buffer.BlockCopy(data, b * blockDataLen, chunk, 0, blockDataLen);
                dataBlocks[b] = chunk;
                ecBlocks[b] = RsRemainder(chunk, poly);
            }

            byte[] result = new byte[data.Length + blocks * ecLen];
            int outIdx = 0;
            for (int i = 0; i < blockDataLen; i++)
                for (int b = 0; b < blocks; b++)
                    result[outIdx++] = dataBlocks[b][i];
            for (int i = 0; i < ecLen; i++)
                for (int b = 0; b < blocks; b++)
                    result[outIdx++] = ecBlocks[b][i];
            return result;
        }

        private static byte GfMul(byte a, byte b)
        {
            if (a == 0 || b == 0) return 0;
            return GfExp[GfLog[a] + GfLog[b]];
        }

        private static byte[] RsGeneratorPoly(int degree)
        {
            byte[] poly = { 1 };
            for (int i = 0; i < degree; i++)
            {
                byte[] next = new byte[poly.Length + 1];
                byte factor = GfExp[i];
                for (int j = 0; j < poly.Length; j++)
                {
                    next[j] ^= poly[j];
                    next[j + 1] ^= GfMul(poly[j], factor);
                }
                poly = next;
            }
            return poly;
        }

        private static byte[] RsRemainder(byte[] data, byte[] gen)
        {
            int ecLen = gen.Length - 1;
            byte[] rem = new byte[ecLen];
            for (int i = 0; i < data.Length; i++)
            {
                byte factor = (byte)(data[i] ^ rem[0]);
                Buffer.BlockCopy(rem, 1, rem, 0, ecLen - 1);
                rem[ecLen - 1] = 0;
                for (int j = 0; j < ecLen; j++)
                    rem[j] ^= GfMul(gen[j + 1], factor);
            }
            return rem;
        }

        private static void DrawFunctionPatterns(bool[,] m, bool[,] f, int version)
        {
            int size = m.GetLength(0);

            // Finder patterns + separators
            DrawFinder(m, f, 0, 0);
            DrawFinder(m, f, size - 7, 0);
            DrawFinder(m, f, 0, size - 7);

            // Timing patterns
            for (int i = 8; i < size - 8; i++)
            {
                SetFunc(m, f, i, 6, (i & 1) == 0);
                SetFunc(m, f, 6, i, (i & 1) == 0);
            }

            // Alignment patterns (Version >= 2)
            int[] coords = AlignmentCoords[version];
            for (int i = 0; i < coords.Length; i++)
            {
                for (int j = 0; j < coords.Length; j++)
                {
                    bool skip = (i == 0 && j == 0) ||
                                (i == 0 && j == coords.Length - 1) ||
                                (i == coords.Length - 1 && j == 0);
                    if (!skip) DrawAlignment(m, f, coords[i], coords[j]);
                }
            }

            // Dark module
            SetFunc(m, f, 8, 4 * version + 9, true);

            // Reserve format info areas
            for (int i = 0; i <= 8; i++)
            {
                if (i != 6)
                {
                    MarkFunc(f, 8, i);
                    MarkFunc(f, i, 8);
                }
            }
            for (int i = 0; i < 8; i++)
                MarkFunc(f, size - 1 - i, 8);
            for (int i = 0; i < 7; i++)
                MarkFunc(f, 8, size - 1 - i);

            // Version info areas (Version >= 7)
            if (version >= 7)
                DrawVersionBits(m, f, version);
        }

        public static int ComputeVersionBits(int version)
        {
            int rem = version;
            for (int i = 0; i < 12; i++)
                rem = (rem << 1) ^ (((rem >> 11) & 1) * 0x1F25);
            return (version << 12) | rem;
        }

        private static void DrawVersionBits(bool[,] m, bool[,] f, int version)
        {
            int size = m.GetLength(0);
            int bits = ComputeVersionBits(version);
            for (int i = 0; i < 18; i++)
            {
                bool bit = ((bits >> i) & 1) != 0;
                int a = size - 11 + (i % 3);
                int b = i / 3;
                SetFunc(m, f, a, b, bit); // top-right 3x6 block
                SetFunc(m, f, b, a, bit); // bottom-left 6x3 block
            }
        }

        private static void DrawFinder(bool[,] m, bool[,] f, int left, int top)
        {
            int size = m.GetLength(0);
            for (int dy = -1; dy <= 7; dy++)
            {
                for (int dx = -1; dx <= 7; dx++)
                {
                    int x = left + dx;
                    int y = top + dy;
                    if (x < 0 || y < 0 || x >= size || y >= size) continue;
                    bool on = dx >= 0 && dx <= 6 && dy >= 0 && dy <= 6 &&
                              (dx == 0 || dx == 6 || dy == 0 || dy == 6 ||
                               (dx >= 2 && dx <= 4 && dy >= 2 && dy <= 4));
                    SetFunc(m, f, x, y, on);
                }
            }
        }

        private static void DrawAlignment(bool[,] m, bool[,] f, int cx, int cy)
        {
            for (int dy = -2; dy <= 2; dy++)
            {
                for (int dx = -2; dx <= 2; dx++)
                {
                    int dist = Math.Max(Math.Abs(dx), Math.Abs(dy));
                    SetFunc(m, f, cx + dx, cy + dy, dist != 1);
                }
            }
        }

        private static void SetFunc(bool[,] m, bool[,] f, int x, int y, bool value)
        {
            m[y, x] = value;
            f[y, x] = true;
        }

        private static void MarkFunc(bool[,] f, int x, int y)
        {
            f[y, x] = true;
        }

        private static void DrawCodewords(bool[,] m, bool[,] f, byte[] data)
        {
            int size = m.GetLength(0);
            int bitIndex = 0;
            int totalBits = data.Length * 8;
            bool upward = true;

            for (int right = size - 1; right >= 1; right -= 2)
            {
                if (right == 6) right = 5; // skip vertical timing pattern
                for (int step = 0; step < size; step++)
                {
                    int y = upward ? (size - 1 - step) : step;
                    for (int j = 0; j < 2; j++)
                    {
                        int x = right - j;
                        if (f[y, x]) continue;
                        bool bit = false;
                        if (bitIndex < totalBits)
                        {
                            bit = ((data[bitIndex >> 3] >> (7 - (bitIndex & 7))) & 1) != 0;
                            bitIndex++;
                        }
                        m[y, x] = bit;
                    }
                }
                upward = !upward;
            }
        }

        private static void ApplyMask(bool[,] m, bool[,] f, int mask)
        {
            int size = m.GetLength(0);
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    if (f[y, x]) continue;
                    bool invert;
                    switch (mask)
                    {
                        case 0: invert = ((x + y) % 2) == 0; break;
                        case 1: invert = (y % 2) == 0; break;
                        case 2: invert = (x % 3) == 0; break;
                        case 3: invert = ((x + y) % 3) == 0; break;
                        case 4: invert = ((y / 2 + x / 3) % 2) == 0; break;
                        case 5: invert = ((x * y) % 2 + (x * y) % 3) == 0; break;
                        case 6: invert = (((x * y) % 2 + (x * y) % 3) % 2) == 0; break;
                        default: invert = (((x + y) % 2 + (x * y) % 3) % 2) == 0; break;
                    }
                    if (invert) m[y, x] = !m[y, x];
                }
            }
        }

        private static void DrawFormatBits(bool[,] m, int mask)
        {
            int size = m.GetLength(0);
            // Error correction level L = 01
            int data = (0x01 << 3) | mask;
            int rem = data;
            for (int i = 0; i < 10; i++)
                rem = (rem << 1) ^ (((rem >> 9) & 1) * 0x537);
            int bits = ((data << 10) | rem) ^ 0x5412;

            // Top-left copy
            for (int i = 0; i <= 5; i++) m[i, 8] = GetBit(bits, i);
            m[7, 8] = GetBit(bits, 6);
            m[8, 8] = GetBit(bits, 7);
            m[8, 7] = GetBit(bits, 8);
            for (int i = 9; i < 15; i++) m[8, 14 - i] = GetBit(bits, i);

            // Split copies near bottom-left and top-right finders
            for (int i = 0; i < 8; i++) m[8, size - 1 - i] = GetBit(bits, i);
            for (int i = 8; i < 15; i++) m[size - 15 + i, 8] = GetBit(bits, i);
        }

        private static bool GetBit(int value, int bitIndex)
        {
            return ((value >> bitIndex) & 1) != 0;
        }

        private static int ComputePenalty(bool[,] m)
        {
            int size = m.GetLength(0);
            int score = 0;

            // Rule 1: runs of 5+ same-colored modules in rows and columns
            for (int r = 0; r < size; r++)
            {
                bool color = m[r, 0];
                int run = 1;
                for (int c = 1; c < size; c++)
                {
                    if (m[r, c] == color) { run++; }
                    else
                    {
                        if (run >= 5) score += run - 2;
                        color = m[r, c];
                        run = 1;
                    }
                }
                if (run >= 5) score += run - 2;
            }
            for (int c = 0; c < size; c++)
            {
                bool color = m[0, c];
                int run = 1;
                for (int r = 1; r < size; r++)
                {
                    if (m[r, c] == color) { run++; }
                    else
                    {
                        if (run >= 5) score += run - 2;
                        color = m[r, c];
                        run = 1;
                    }
                }
                if (run >= 5) score += run - 2;
            }

            // Rule 2: 2x2 blocks of same color
            for (int r = 0; r < size - 1; r++)
            {
                for (int c = 0; c < size - 1; c++)
                {
                    bool v = m[r, c];
                    if (m[r, c + 1] == v && m[r + 1, c] == v && m[r + 1, c + 1] == v)
                        score += 3;
                }
            }

            // Rule 4: balance of dark/light modules
            int dark = 0;
            for (int r = 0; r < size; r++)
                for (int c = 0; c < size; c++)
                    if (m[r, c]) dark++;
            int total = size * size;
            int k = Math.Abs(dark * 20 - total * 10) / total;
            score += k * 10;

            return score;
        }
    }
}
