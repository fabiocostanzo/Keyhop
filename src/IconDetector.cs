// Finds icon-like click targets in a screenshot from pixels alone, so hints work in any app
// (SAP GUI grids, remote desktops) without UI Automation. About 50-90 ms for a full HD screen.
//
// 1. Background: the colours that cover a large part of the image (row colour, white, panel grey).
//    Everything else is "ink": icons, text, lines.
// 2. Ink pixels are grouped into blobs. Small horizontal gaps are bridged, so letters join into
//    words and multi-part SAP icons become one blob; vertically only touching pixels join, so the
//    icons of two adjacent table rows stay apart.
// 3. A blob is an icon when it is icon-sized and either contains real colour (solid same-hue
//    areas, which ClearType text fringes never form) or, if grey, is taller than text, compact and
//    not followed by other letters on the same line.
//
// The screenshot only lives in memory for the duration of Detect; nothing is stored.

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace Keyhop
{
    static class IconDetector
    {
        const int MinChroma = 70;          // max-min of RGB for a "coloured" pixel
        const int MinBrightness = 60;
        const int MaxHueStep = 35;         // degrees between horizontal neighbours of one coloured area
        const int BackgroundPerMille = 15; // a colour covering >= 1.5% of the image is background
        const int MinColourPixels = 6;
        const int MaxBlobPixels = 4000;    // bigger blobs (pictures, selected rows) are not icons

        public static List<Rectangle> Detect(Bitmap bmp)
        {
            int w = bmp.Width, h = bmp.Height, n = w * h;
            BitmapData data = bmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            int stride = data.Stride;
            var px = new byte[stride * h];
            Marshal.Copy(data.Scan0, px, 0, px.Length);
            bmp.UnlockBits(data);

            // Pass 1: quantised colour histogram (5 bits per channel) and hue of saturated pixels.
            var q = new short[n];
            var hue = new short[n];
            var hist = new int[32768];
            for (int y = 0; y < h; y++)
            {
                int row = y * stride;
                for (int x = 0; x < w; x++)
                {
                    int i = row + x * 4, p = y * w + x;
                    int b = px[i], g = px[i + 1], r = px[i + 2];
                    short k = (short)(((r >> 3) << 10) | ((g >> 3) << 5) | (b >> 3));
                    q[p] = k;
                    hist[k]++;
                    int max = Math.Max(r, Math.Max(g, b)), min = Math.Min(r, Math.Min(g, b));
                    int c = max - min;
                    if (c > MinChroma && max > MinBrightness)
                    {
                        double hh;
                        if (max == r) hh = 60.0 * (((g - b) / (double)c) % 6);
                        else if (max == g) hh = 60.0 * ((b - r) / (double)c + 2);
                        else hh = 60.0 * ((r - g) / (double)c + 4);
                        if (hh < 0) hh += 360;
                        hue[p] = (short)hh;
                    }
                    else hue[p] = -1;
                }
            }
            px = null;

            var isBg = new bool[32768];
            int minBg = (int)((long)n * BackgroundPerMille / 1000);
            for (int k = 0; k < 32768; k++) isBg[k] = hist[k] >= minBg;

            // Pass 2: ink mask and "solid colour" mask (saturated, same hue on both horizontal sides).
            var ink = new bool[n];
            var colour = new bool[n];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    int p = y * w + x;
                    ink[p] = !isBg[q[p]];
                    if (x == 0 || x == w - 1) continue;
                    int a = hue[p];
                    if (a < 0) continue;
                    int l = hue[p - 1], rr = hue[p + 1];
                    colour[p] = l >= 0 && rr >= 0 && HueDiff(a, l) < MaxHueStep && HueDiff(a, rr) < MaxHueStep;
                }
            q = null;
            hue = null;

            // Pass 3: blobs. Bridge horizontal gaps up to 2 px, vertical only direct contact.
            var seen = new bool[n];
            var stack = new Stack<int>();
            var blobs = new List<int[]>();   // x0, y0, x1, y1, pixels, colour pixels
            for (int s = 0; s < n; s++)
            {
                if (!ink[s] || seen[s]) continue;
                int x0 = int.MaxValue, y0 = int.MaxValue, x1 = -1, y1 = -1, cnt = 0, cc = 0;
                bool tooBig = false;
                seen[s] = true;
                stack.Push(s);
                while (stack.Count > 0)
                {
                    int p = stack.Pop();
                    int x = p % w, y = p / w;
                    if (x < x0) x0 = x;
                    if (x > x1) x1 = x;
                    if (y < y0) y0 = y;
                    if (y > y1) y1 = y;
                    cnt++;
                    if (colour[p]) cc++;
                    if (cnt > MaxBlobPixels) tooBig = true;   // keep flooding so it is not split, but discard it
                    for (int dy = -1; dy <= 1; dy++)
                    {
                        int ny = y + dy;
                        if (ny < 0 || ny >= h) continue;
                        for (int dx = -3; dx <= 3; dx++)
                        {
                            int nx = x + dx;
                            if (nx < 0 || nx >= w) continue;
                            int qq = ny * w + nx;
                            if (ink[qq] && !seen[qq]) { seen[qq] = true; stack.Push(qq); }
                        }
                    }
                }
                if (!tooBig) blobs.Add(new int[] { x0, y0, x1, y1, cnt, cc });
            }

            // Pass 4: classify.
            var result = new List<Rectangle>();
            for (int i = 0; i < blobs.Count; i++)
            {
                int[] c = blobs[i];
                int bw = c[2] - c[0] + 1, bh = c[3] - c[1] + 1, cnt = c[4], cc = c[5];
                if (bw > 34 || bh > 34 || bw < 6 || bh < 6) continue;
                double aspect = (double)Math.Max(bw, bh) / Math.Min(bw, bh);
                double fill = cnt / (double)(bw * bh);
                if (cc >= MinColourPixels)
                {
                    if (bh < 12 && bw > bh * 1.3) continue;          // a coloured word
                    if (aspect <= 3 && fill >= 0.15) result.Add(new Rectangle(c[0], c[1], bw, bh));
                    continue;
                }
                // Grey: taller than text, compact, and not part of a line of text.
                if (bh < 12 || bh > 26 || bw > 26 || aspect > 2.2 || fill < 0.2) continue;
                if (InTextLine(blobs, i)) continue;
                result.Add(new Rectangle(c[0], c[1], bw, bh));
            }
            return result;
        }

        // A grey blob with another text-sized blob right next to it on the same line is a word.
        static bool InTextLine(List<int[]> blobs, int self)
        {
            int[] a = blobs[self];
            for (int j = 0; j < blobs.Count; j++)
            {
                if (j == self) continue;
                int[] b = blobs[j];
                int bh = b[3] - b[1] + 1;
                if (bh > 16 || bh < 4) continue;
                int overlap = Math.Min(a[3], b[3]) - Math.Max(a[1], b[1]);
                if (overlap < 4) continue;
                int gap = b[0] > a[2] ? b[0] - a[2] : a[0] - b[2];
                if (gap >= 0 && gap <= 5) return true;
            }
            return false;
        }

        static int HueDiff(int a, int b)
        {
            int d = Math.Abs(a - b);
            return d > 180 ? 360 - d : d;
        }
    }
}
