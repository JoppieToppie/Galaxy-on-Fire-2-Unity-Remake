// GifDecoder.cs
// Remake mods (2026-12-01, animated textures, ModAnimatedTextures): a GIF's frames as whole pictures. Unity reads no GIF, so
// this is the format's own decoder (GIF89a / 87a): the global and local colour tables, LZW, interlacing, the graphic
// control extension's delay, transparent colour and disposal (keep, clear to transparent, back to the previous picture).
// Each frame is the full canvas after drawing it, bottom row first (Unity's texture order). A delay under 2 centiseconds
// plays at 10, as browsers do. Plain C#: runs on a background thread.

using System;
using System.Collections.Generic;
using UnityEngine;

namespace GoF2Remake.Modding
{
    public static class GifDecoder
    {
        public sealed class Frame
        {
            public Color32[] pixels;   // width x height, bottom row first
            public int delayMs;
        }

        /// <summary>The GIF's frames (at most 'maxFrames'); null with the reason when it can't be read.</summary>
        public static List<Frame> Decode(byte[] b, out int width, out int height, out string error, int maxFrames = 512)
        {
            width = height = 0;
            error = null;
            var frames = new List<Frame>();
            try
            {
                if (b == null || b.Length < 13 || b[0] != 'G' || b[1] != 'I' || b[2] != 'F') { error = "not a GIF"; return null; }
                width = U16(b, 6);
                height = U16(b, 8);
                int flags = b[10];
                int p = 13;
                if (width <= 0 || height <= 0 || width > 8192 || height > 8192) { error = $"a GIF of {width} x {height} pixels"; return null; }
                // Reserve space for the canvas, restore snapshot and frame indices.
                maxFrames = Math.Min(maxFrames, (int)((512L << 20) / (4L * width * height)) - 3);
                if (maxFrames < 1) { error = "a GIF too large to animate"; return null; }
                var global = (flags & 0x80) != 0 ? Palette(b, ref p, 2 << (flags & 7)) : null;
                var canvas = new Color32[width * height];   // top row first while drawing; clear = transparent
                int delay = 100, transparent = -1, disposal = 0;
                while (p < b.Length)
                {
                    int block = b[p++];
                    if (block == 0x3B) break;   // the trailer
                    if (block == 0x21)
                    {
                        int label = b[p++];
                        if (label == 0xF9 && b[p] >= 4)
                        {
                            int pf = b[p + 1];
                            disposal = (pf >> 2) & 7;
                            int d = U16(b, p + 2) * 10;
                            delay = d < 20 ? 100 : d;
                            transparent = (pf & 1) != 0 ? b[p + 4] : -1;
                        }
                        SkipBlocks(b, ref p);
                        continue;
                    }
                    if (block != 0x2C) { if (frames.Count == 0) error = $"an unknown block 0x{block:x2}"; break; }
                    int fx = U16(b, p), fy = U16(b, p + 2), fw = U16(b, p + 4), fh = U16(b, p + 6), lf = b[p + 8];
                    p += 9;
                    var palette = (lf & 0x80) != 0 ? Palette(b, ref p, 2 << (lf & 7)) : global;
                    bool interlaced = (lf & 0x40) != 0;
                    if (fw == 0 || fh == 0 || fw > width || fh > height) { error = "invalid GIF frame dimensions"; break; }
                    var indices = Lzw(b, ref p, fw * fh, out int written);
                    if (written == 0) { error = "an empty GIF frame"; break; }
                    if (palette == null) { error = "a frame without colours"; break; }
                    Color32[] before = disposal == 3 ? (Color32[])canvas.Clone() : null;
                    for (int i = 0; i < fh; i++)
                    {
                        int y = fy + (interlaced ? InterlacedRow(i, fh) : i);
                        if (y >= height) continue;
                        for (int x = 0; x < fw; x++)
                        {
                            int cx = fx + x;
                            if (cx >= width) continue;
                            if (i * fw + x >= written) break;
                            int idx = indices[i * fw + x];
                            if (idx == transparent || idx >= palette.Length) continue;
                            canvas[y * width + cx] = palette[idx];
                        }
                    }
                    frames.Add(new Frame { pixels = Flip(canvas, width, height), delayMs = delay });
                    if (frames.Count >= maxFrames) break;
                    if (disposal == 2)
                        for (int y = fy; y < Math.Min(height, fy + fh); y++)
                            for (int x = fx; x < Math.Min(width, fx + fw); x++) canvas[y * width + x] = default;
                    else if (before != null) canvas = before;
                    delay = 100; transparent = -1; disposal = 0;
                }
            }
            catch (IndexOutOfRangeException) { if (frames.Count == 0) error = "a damaged GIF"; }   // a cut-off file: the frames so far
            if (frames.Count == 0) { error ??= "a GIF without frames"; return null; }
            error = null;
            return frames;
        }

        static int U16(byte[] b, int p) => b[p] | b[p + 1] << 8;

        static Color32[] Palette(byte[] b, ref int p, int n)
        {
            var c = new Color32[n];
            for (int i = 0; i < n; i++, p += 3) c[i] = new Color32(b[p], b[p + 1], b[p + 2], 255);
            return c;
        }

        static void SkipBlocks(byte[] b, ref int p)
        {
            for (int n = b[p++]; n > 0; n = b[p++]) p += n;
        }

        /// <summary>Row 'i' of the data of an interlaced picture 'h' rows high: its row in the picture (passes every 8th from
        /// 0, every 8th from 4, every 4th from 2, every 2nd from 1).</summary>
        public static int InterlacedRow(int i, int h)
        {
            int n = (h + 7) / 8;
            if (i < n) return i * 8;
            i -= n; n = (h + 3) / 8;
            if (i < n) return 4 + i * 8;
            i -= n; n = (h + 1) / 4;
            if (i < n) return 2 + i * 4;
            return 1 + (i - n) * 2;
        }

        /// <summary>A picture's LZW data (its minimum code size, then sub-blocks) as 'count' colour indices; p after it.</summary>
        static byte[] Lzw(byte[] b, ref int p, int count, out int written)
        {
            var output = new byte[count];
            int min = b[p++];
            if (min < 1 || min > 11) throw new IndexOutOfRangeException();
            int clear = 1 << min, eoi = clear + 1, size = min + 1, mask = (1 << size) - 1, next = clear + 2, old = -1, first = 0;
            var prefix = new short[4096];
            var suffix = new byte[4096];
            var stack = new byte[4097];
            for (int i = 0; i < clear; i++) suffix[i] = (byte)i;
            int bits = 0, datum = 0, outPos = 0, left = 0;
            bool ended = false;   // the sub-blocks' terminator read
            while (outPos < count)
            {
                while (bits < size)
                {
                    if (left == 0) { left = b[p++]; if (left == 0) { ended = true; break; } }
                    datum |= b[p++] << bits;
                    bits += 8;
                    left--;
                }
                if (ended) break;
                int code = datum & mask;
                datum >>= size;
                bits -= size;
                if (code == clear) { size = min + 1; mask = (1 << size) - 1; next = clear + 2; old = -1; continue; }
                if (code == eoi) break;
                if (old == -1)
                {
                    output[outPos++] = suffix[code & 4095];
                    old = first = code & 4095;
                    continue;
                }
                int incoming = code, top = 0;
                if (code >= next) { stack[top++] = (byte)first; code = old; }
                while (code >= clear && top < 4096) { stack[top++] = suffix[code]; code = prefix[code]; }
                first = suffix[code];
                stack[top++] = (byte)first;
                if (next < 4096)
                {
                    prefix[next] = (short)old;
                    suffix[next] = (byte)first;
                    next++;
                    if (next == mask + 1 && size < 12) { size++; mask = (1 << size) - 1; }
                }
                old = incoming;
                while (top > 0 && outPos < count) output[outPos++] = stack[--top];
            }
            if (!ended) { p += left; SkipBlocks(b, ref p); }
            written = outPos;
            return output;
        }

        static Color32[] Flip(Color32[] top, int w, int h)
        {
            var o = new Color32[top.Length];
            for (int y = 0; y < h; y++) Array.Copy(top, y * w, o, (h - 1 - y) * w, w);
            return o;
        }
    }
}
