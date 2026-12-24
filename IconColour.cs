using System.Drawing.Imaging;

namespace EdgeRail;

/// <summary>Finds the colour an icon is known by.</summary>
public static unsafe class IconColour
{
    /// <summary>For icons that are only black, white or grey.</summary>
    public static readonly Color Neutral = Color.FromArgb(176, 190, 210);

    public static Color Of(Bitmap icon)
    {
        const int size = 40, bins = 24;
        using var small = new Bitmap(size, size, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(small)) g.DrawImage(icon, new Rectangle(0, 0, size, size));

        // Vivid pixels vote for their hue, so a white logo on an orange tile counts as orange.
        Span<double> weight = stackalloc double[bins], red = stackalloc double[bins], green = stackalloc double[bins], blue = stackalloc double[bins];
        weight.Clear(); red.Clear(); green.Clear(); blue.Clear();
        double solid = 0;
        var bits = small.LockBits(new Rectangle(0, 0, size, size), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        for (int y = 0; y < size; y++)
        {
            byte* p = (byte*)bits.Scan0 + y * bits.Stride;
            for (int x = 0; x < size; x++, p += 4)
            {
                var c = Color.FromArgb(p[2], p[1], p[0]);
                double alpha = p[3] / 255.0, value = Math.Max(c.R, Math.Max(c.G, c.B)) / 255.0;
                double vivid = value == 0 ? 0 : 1 - Math.Min(c.R, Math.Min(c.G, c.B)) / 255.0 / value;
                solid += alpha;
                if (vivid < 0.25 || value < 0.2) continue;
                double w = alpha * vivid * value;
                int bin = (int)(c.GetHue() / 360 * bins) % bins;
                weight[bin] += w; red[bin] += w * c.R; green[bin] += w * c.G; blue[bin] += w * c.B;
            }
        }
        small.UnlockBits(bits);

        // A colour can straddle two bins, so judge each with its neighbours.
        double best = 0, total = 0;
        int at = 0;
        for (int i = 0; i < bins; i++)
        {
            double sum = weight[(i + bins - 1) % bins] + weight[i] + weight[(i + 1) % bins];
            total += weight[i];
            if (sum > best) (best, at) = (sum, i);
        }
        if (total < solid * 0.03) return Neutral;
        double r = 0, gr = 0, b = 0;
        foreach (int i in (ReadOnlySpan<int>)[(at + bins - 1) % bins, at, (at + 1) % bins]) { r += red[i]; gr += green[i]; b += blue[i]; }
        return Color.FromArgb((int)(r / best), (int)(gr / best), (int)(b / best));
    }

    /// <summary>Lightens or darkens a colour just enough to stand out on the wheel, keeping its hue.</summary>
    public static Color Readable(Color c, bool dark)
    {
        for (int i = 0; i < 12; i++)
        {
            double light = (0.299 * c.R + 0.587 * c.G + 0.114 * c.B) / 255;
            if (dark ? light >= 0.42 : light <= 0.55) break;
            int to = dark ? 255 : 0;
            c = Color.FromArgb(c.R + (to - c.R) / 10, c.G + (to - c.G) / 10, c.B + (to - c.B) / 10);
        }
        return c;
    }
}
