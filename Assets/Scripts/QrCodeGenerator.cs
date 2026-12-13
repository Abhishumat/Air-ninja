using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

/// <summary>
/// Pure-C# ISO/IEC 18004 QR Code Model 2 generator (Byte mode, EC Level L, Versions 1..5).
/// Generates crisp point-filtered Texture2Ds with zero external dependencies.
/// </summary>
public static class QrCodeGenerator
{
    private struct VersionSpec
    {
        public int version;
        public int size;
        public int dataCodewords;
        public int ecCodewords;
        public int[] alignmentCenters;
    }

    private static readonly VersionSpec[] Versions =
    {
        new VersionSpec { version = 1, size = 21, dataCodewords = 19,  ecCodewords = 7,  alignmentCenters = Array.Empty<int>() },
        new VersionSpec { version = 2, size = 25, dataCodewords = 34,  ecCodewords = 10, alignmentCenters = new[] { 6, 18 } },
        new VersionSpec { version = 3, size = 29, dataCodewords = 55,  ecCodewords = 15, alignmentCenters = new[] { 6, 22 } },
        new VersionSpec { version = 4, size = 33, dataCodewords = 80,  ecCodewords = 20, alignmentCenters = new[] { 6, 26 } },
        new VersionSpec { version = 5, size = 37, dataCodewords = 108, ecCodewords = 26, alignmentCenters = new[] { 6, 30 } },
    };

    // BCH(15,5) format strings for EC Level L (01) and masks 0..7, XORed with 0x5412
    private static readonly int[] FormatBitsLevelL =
    {
        0x77C4, 0x72F3, 0x7DAA, 0x789D, 0x662F, 0x6318, 0x6C41, 0x6976
    };

    public static Texture2D GenerateTexture(string text, int quietZone = 4)
    {
        if (string.IsNullOrEmpty(text)) return null;

        byte[] payload = Encoding.UTF8.GetBytes(text);
        VersionSpec spec = default;
        bool found = false;
        for (int i = 0; i < Versions.Length; i++)
        {
            // Byte mode uses 4-bit mode + 8-bit length = 2 bytes overhead (rounded up)
            if (payload.Length <= Versions[i].dataCodewords - 2)
            {
                spec = Versions[i];
                found = true;
                break;
            }
        }
        if (!found) return null;

        byte[] allCodewords = BuildDataAndEc(payload, spec);
        bool[,] modules = BuildBestMatrix(allCodewords, spec);

        int size = spec.size;
        int texSize = size + quietZone * 2;
        var tex = new Texture2D(texSize, texSize, TextureFormat.RGBA32, false)
        {
            filterMode = FilterMode.Point,
            wrapMode = TextureWrapMode.Clamp,
            name = "AirSwordQR"
        };

        Color32 dark = new Color32(0, 0, 0, 255);
        Color32 light = new Color32(255, 255, 255, 255);
        var pixels = new Color32[texSize * texSize];

        for (int y = 0; y < texSize; y++)
        {
            // Unity Texture2D y=0 is bottom row; flip vertically so row 0 is at the top
            int qrRow = (texSize - 1 - y) - quietZone;
            for (int x = 0; x < texSize; x++)
            {
                int qrCol = x - quietZone;
                bool isDark = qrRow >= 0 && qrRow < size && qrCol >= 0 && qrCol < size && modules[qrRow, qrCol];
                pixels[y * texSize + x] = isDark ? dark : light;
            }
        }

        tex.SetPixels32(pixels);
        tex.Apply(false, false);
        return tex;
    }

    private static byte[] BuildDataAndEc(byte[] payload, VersionSpec spec)
    {
        var bits = new List<int>(spec.dataCodewords * 8);
        AppendBits(bits, 0b0100, 4); // Byte mode
        AppendBits(bits, payload.Length, 8);
        for (int i = 0; i < payload.Length; i++)
        {
            AppendBits(bits, payload[i], 8);
        }

        int maxDataBits = spec.dataCodewords * 8;
        int terminatorBits = Math.Min(4, maxDataBits - bits.Count);
        AppendBits(bits, 0, terminatorBits);

        while ((bits.Count & 7) != 0) bits.Add(0);

        byte[] data = new byte[spec.dataCodewords];
        int byteCount = bits.Count / 8;
        for (int i = 0; i < byteCount; i++)
        {
            int b = 0;
            for (int bit = 0; bit < 8; bit++)
            {
                b = (b << 1) | bits[i * 8 + bit];
            }
            data[i] = (byte)b;
        }

        bool toggle = true;
        for (int i = byteCount; i < spec.dataCodewords; i++)
        {
            data[i] = toggle ? (byte)0xEC : (byte)0x11;
            toggle = !toggle;
        }

        byte[] ec = ComputeReedSolomon(data, spec.ecCodewords);
        byte[] combined = new byte[data.Length + ec.Length];
        Buffer.BlockCopy(data, 0, combined, 0, data.Length);
        Buffer.BlockCopy(ec, 0, combined, data.Length, ec.Length);
        return combined;
    }

    private static void AppendBits(List<int> bits, int value, int count)
    {
        for (int i = count - 1; i >= 0; i--)
        {
            bits.Add((value >> i) & 1);
        }
    }

    private static byte[] ComputeReedSolomon(byte[] data, int ecCount)
    {
        byte[] gen = new byte[ecCount];
        gen[ecCount - 1] = 1;
        byte root = 1;
        for (int i = 0; i < ecCount; i++)
        {
            for (int j = 0; j < ecCount; j++)
            {
                gen[j] = GfMul(gen[j], root);
                if (j + 1 < ecCount)
                {
                    gen[j] ^= gen[j + 1];
                }
            }
            root = GfMul(root, 2);
        }

        byte[] rem = new byte[ecCount];
        for (int i = 0; i < data.Length; i++)
        {
            byte factor = (byte)(data[i] ^ rem[0]);
            Buffer.BlockCopy(rem, 1, rem, 0, ecCount - 1);
            rem[ecCount - 1] = 0;
            for (int j = 0; j < ecCount; j++)
            {
                rem[j] ^= GfMul(gen[j], factor);
            }
        }
        return rem;
    }

    private static byte GfMul(byte a, byte b)
    {
        int res = 0;
        int x = a;
        int y = b;
        for (int i = 0; i < 8; i++)
        {
            if ((y & 1) != 0) res ^= x;
            bool carry = (x & 0x80) != 0;
            x = (x << 1) & 0xFF;
            if (carry) x ^= 0x1D; // 0x11D without 0x100 bit
            y >>= 1;
        }
        return (byte)res;
    }

    private static bool[,] BuildBestMatrix(byte[] codewords, VersionSpec spec)
    {
        int size = spec.size;
        bool[,] baseModules = new bool[size, size];
        bool[,] isFunction = new bool[size, size];

        DrawFinderAndSeparator(baseModules, isFunction, 0, 0, size);
        DrawFinderAndSeparator(baseModules, isFunction, 0, size - 7, size);
        DrawFinderAndSeparator(baseModules, isFunction, size - 7, 0, size);

        // Timing patterns
        for (int i = 8; i < size - 8; i++)
        {
            bool dark = (i & 1) == 0;
            SetFunc(baseModules, isFunction, 6, i, dark);
            SetFunc(baseModules, isFunction, i, 6, dark);
        }

        // Alignment patterns
        int[] centers = spec.alignmentCenters;
        for (int i = 0; i < centers.Length; i++)
        {
            for (int j = 0; j < centers.Length; j++)
            {
                int ar = centers[i];
                int ac = centers[j];
                if ((ar <= 8 && ac <= 8) || (ar <= 8 && ac >= size - 8) || (ar >= size - 8 && ac <= 8))
                {
                    continue;
                }
                DrawAlignmentPattern(baseModules, isFunction, ar, ac);
            }
        }

        // Dark module & reserve format info positions
        SetFunc(baseModules, isFunction, size - 8, 8, true);
        ReserveFormatAreas(isFunction, size);

        // Place data bits in zig-zag
        PlaceCodewords(baseModules, isFunction, codewords, size);

        int bestPenalty = int.MaxValue;
        bool[,] bestModules = null;

        for (int mask = 0; mask < 8; mask++)
        {
            bool[,] candidate = (bool[,])baseModules.Clone();
            ApplyMask(candidate, isFunction, size, mask);
            DrawFormatBits(candidate, size, FormatBitsLevelL[mask]);

            int penalty = ComputePenalty(candidate, size);
            if (penalty < bestPenalty)
            {
                bestPenalty = penalty;
                bestModules = candidate;
            }
        }

        return bestModules;
    }

    private static void SetFunc(bool[,] modules, bool[,] isFunc, int r, int c, bool dark)
    {
        modules[r, c] = dark;
        isFunc[r, c] = true;
    }

    private static void DrawFinderAndSeparator(bool[,] modules, bool[,] isFunc, int topR, int leftC, int size)
    {
        for (int dr = -1; dr <= 7; dr++)
        {
            for (int dc = -1; dc <= 7; dc++)
            {
                int r = topR + dr;
                int c = leftC + dc;
                if (r < 0 || r >= size || c < 0 || c >= size) continue;
                bool inFinder = dr >= 0 && dr <= 6 && dc >= 0 && dc <= 6;
                int dist = Math.Max(Math.Abs(dr - 3), Math.Abs(dc - 3));
                bool dark = inFinder && (dist != 2);
                SetFunc(modules, isFunc, r, c, dark);
            }
        }
    }

    private static void DrawAlignmentPattern(bool[,] modules, bool[,] isFunc, int cr, int cc)
    {
        for (int dr = -2; dr <= 2; dr++)
        {
            for (int dc = -2; dc <= 2; dc++)
            {
                int dist = Math.Max(Math.Abs(dr), Math.Abs(dc));
                SetFunc(modules, isFunc, cr + dr, cc + dc, dist != 1);
            }
        }
    }

    private static void ReserveFormatAreas(bool[,] isFunc, int size)
    {
        for (int i = 0; i <= 8; i++)
        {
            if (i != 6)
            {
                isFunc[8, i] = true;
                isFunc[i, 8] = true;
            }
        }
        for (int i = 0; i < 8; i++)
        {
            isFunc[8, size - 1 - i] = true;
            if (i < 7) isFunc[size - 1 - i, 8] = true;
        }
    }

    private static void PlaceCodewords(bool[,] modules, bool[,] isFunc, byte[] codewords, int size)
    {
        int bitIndex = 0;
        int totalBits = codewords.Length * 8;
        int dir = -1;

        for (int right = size - 1; right >= 1; right -= 2)
        {
            if (right == 6) right = 5;
            for (int vert = 0; vert < size; vert++)
            {
                int r = dir < 0 ? (size - 1 - vert) : vert;
                for (int dx = 0; dx < 2; dx++)
                {
                    int c = right - dx;
                    if (isFunc[r, c]) continue;

                    bool bit = false;
                    if (bitIndex < totalBits)
                    {
                        bit = ((codewords[bitIndex >> 3] >> (7 - (bitIndex & 7))) & 1) != 0;
                        bitIndex++;
                    }
                    modules[r, c] = bit;
                }
            }
            dir = -dir;
        }
    }

    private static void ApplyMask(bool[,] modules, bool[,] isFunc, int size, int mask)
    {
        for (int r = 0; r < size; r++)
        {
            for (int c = 0; c < size; c++)
            {
                if (isFunc[r, c]) continue;
                bool flip;
                switch (mask)
                {
                    case 0: flip = ((r + c) & 1) == 0; break;
                    case 1: flip = (r & 1) == 0; break;
                    case 2: flip = (c % 3) == 0; break;
                    case 3: flip = ((r + c) % 3) == 0; break;
                    case 4: flip = (((r / 2) + (c / 3)) & 1) == 0; break;
                    case 5: flip = ((r * c) & 1) + ((r * c) % 3) == 0; break;
                    case 6: flip = ((((r * c) & 1) + ((r * c) % 3)) & 1) == 0; break;
                    default: flip = ((((r + c) & 1) + ((r * c) % 3)) & 1) == 0; break;
                }
                if (flip) modules[r, c] = !modules[r, c];
            }
        }
    }

    private static void DrawFormatBits(bool[,] modules, int size, int formatBits)
    {
        // Copy 1 around top-left finder: bits 0..7 vertical in col 8, bits 8..14 horizontal in row 8
        for (int i = 0; i <= 5; i++) modules[i, 8] = ((formatBits >> i) & 1) != 0;
        modules[7, 8] = ((formatBits >> 6) & 1) != 0;
        modules[8, 8] = ((formatBits >> 7) & 1) != 0;
        modules[8, 7] = ((formatBits >> 8) & 1) != 0;
        for (int i = 9; i < 15; i++) modules[8, 14 - i] = ((formatBits >> i) & 1) != 0;

        // Copy 2: bits 0..7 horizontal in row 8 (top-right), bits 8..14 vertical in col 8 (bottom-left)
        for (int i = 0; i < 8; i++) modules[8, size - 1 - i] = ((formatBits >> i) & 1) != 0;
        for (int i = 8; i < 15; i++) modules[size - 15 + i, 8] = ((formatBits >> i) & 1) != 0;
    }

    private static int ComputePenalty(bool[,] modules, int size)
    {
        int penalty = 0;

        // Rule 1: 5+ consecutive same-color modules in rows & cols
        for (int r = 0; r < size; r++)
        {
            int runRow = 1, runCol = 1;
            for (int c = 1; c < size; c++)
            {
                if (modules[r, c] == modules[r, c - 1]) runRow++;
                else { if (runRow >= 5) penalty += 3 + (runRow - 5); runRow = 1; }

                if (modules[c, r] == modules[c - 1, r]) runCol++;
                else { if (runCol >= 5) penalty += 3 + (runCol - 5); runCol = 1; }
            }
            if (runRow >= 5) penalty += 3 + (runRow - 5);
            if (runCol >= 5) penalty += 3 + (runCol - 5);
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

        // Rule 4: dark module balance
        int darkCount = 0;
        for (int r = 0; r < size; r++)
            for (int c = 0; c < size; c++)
                if (modules[r, c]) darkCount++;

        int total = size * size;
        int pct5 = Math.Abs((darkCount * 20) - (total * 10)) / total;
        penalty += pct5 * 10;
        return penalty;
    }
}
