namespace EdgeRail;

/// <summary>
/// Reads a drawn capital letter by comparing point clouds (the published "$P" method), so stroke order, direction and
/// count do not matter. Each point also carries the slope of the line there, which tells crossing lines from parallel
/// ones, and small tilts are straightened out. A drawing is compared with the whole alphabet: one that looks most like a letter with no
/// shortcut is refused rather than forced onto the nearest one that has.
/// </summary>
public static class LetterReader
{
    const int N = 48;
    const double SlopeWeight = 0.03;
    const double MaxDistance = 0.17; // average gap between matched points, where the letter is 1 wide and 1 tall
    const double Rival = 1.06;       // an allowed letter may be this much worse than the best of the alphabet

    readonly record struct Dot(double X, double Y, double SlopeX, double SlopeY);

    // One entry per way of writing a letter: strokes split by '/', points as "x,y" in tenths.
    static readonly (string Letter, Dot[] Cloud)[] Templates = new (string, string)[]
    {
        ("A", "0,10 5,0 10,10/2,6 8,6"), ("A", "0,10 5,0 10,10 2,6 8,6"),
        ("B", "0,0 0,10/0,0 6,0 9,2 6,5 0,5/0,5 7,5 10,7 7,10 0,10"),
        ("C", "10,2 8,0 5,0 2,1 0,4 0,6 2,9 5,10 8,10 10,8"),
        ("D", "0,0 0,10/0,0 5,0 9,2 10,5 9,8 5,10 0,10"),
        ("E", "10,0 0,0 0,10 10,10/0,5 8,5"), ("E", "10,2 7,0 3,0 1,2 4,5 7,5 3,5 0,7 2,10 7,10 10,8"),
        ("F", "10,0 0,0 0,10/0,5 8,5"),
        ("G", "10,2 8,0 5,0 2,1 0,4 0,6 2,9 5,10 8,10 10,8 10,6 6,6"),
        ("G", "10,2 8,0 5,0 2,1 0,4 0,6 2,9 5,10 8,10 10,8 10,6 6,6/10,6 10,10"),
        ("G", "10,1 6,0 3,1 0,3 0,6 2,9 6,10 9,9 10,6 6,6"), ("G", "9,1 6,0 3,1 0,4 0,7 3,10 7,10 10,8 10,5 5,5"),
        ("H", "0,0 0,10/10,0 10,10/0,5 10,5"),
        ("I", "5,0 5,10"), ("I", "0,0 10,0/5,0 5,10/0,10 10,10"),
        ("J", "10,0 10,7 8,10 3,10 0,7"), ("J", "0,0 10,0/6,0 6,8 4,10 1,10 0,8"),
        ("K", "0,0 0,10/10,0 0,6/2,5 10,10"),
        ("L", "0,0 0,10 10,10"),
        ("M", "0,10 0,0 5,7 10,0 10,10"), ("M", "0,10 1,1 3,0 5,3 5,10 6,2 8,0 10,2 10,10"),
        ("N", "0,10 0,0 10,10 10,0"),
        ("O", "5,0 2,1 0,4 0,6 2,9 5,10 8,9 10,6 10,4 8,1 5,0"),
        ("P", "0,0 0,10/0,0 6,0 10,1 10,4 6,5 0,5"),
        ("Q", "5,0 2,1 0,4 0,6 2,8 5,9 8,8 10,6 10,4 8,1 5,0/6,6 10,10"),
        ("R", "0,0 0,10/0,0 6,0 10,1 10,4 6,5 0,5/4,5 10,10"),
        ("S", "10,2 8,0 4,0 1,1 1,4 5,5 9,6 10,8 7,10 3,10 0,8"),
        ("T", "0,0 10,0/5,0 5,10"),
        ("U", "0,0 0,6 2,9 5,10 8,9 10,6 10,0"),
        ("V", "0,0 5,10 10,0"),
        ("W", "0,0 3,10 5,3 7,10 10,0"), ("W", "0,0 1,7 3,10 5,7 5,2 5,7 7,10 9,7 10,0"), ("W", "0,0 3,10 5,0 7,10 10,0"),
        ("X", "0,0 10,10/10,0 0,10"),
        ("Y", "0,0 5,5 10,0/5,5 5,10"), ("Y", "0,0 5,5/10,0 0,10"),
        ("Y", "0,0 1,4 4,5 8,4 10,0 9,6 7,9 3,10 0,9"),
        ("Z", "0,0 10,0 0,10 10,10"),
    }.Select(t => (t.Item1, Normalise(Parse(t.Item2), 0)!)).ToArray();

    static List<List<PointF>> Parse(string text) => text.Split('/').Select(stroke => stroke.Split(' ').Select(p =>
    {
        int comma = p.IndexOf(',');
        return new PointF(int.Parse(p[..comma]) / 10f, int.Parse(p[(comma + 1)..]) / 10f);
    }).ToList()).Select(s => s.Zip(s.Skip(1), (a, b) => Enumerable.Range(0, 10).Select(k =>
        new PointF(a.X + (b.X - a.X) * k / 10, a.Y + (b.Y - a.Y) * k / 10))).SelectMany(p => p).Append(s[^1]).ToList()).ToList();

    public static string? Read(IReadOnlyList<List<PointF>> strokes, ICollection<string> allowed)
    {
        var clouds = new[] { -0.24, -0.12, 0, 0.12, 0.24 }.Select(tilt => Normalise(strokes, tilt)).OfType<Dot[]>().ToList();
        if (clouds.Count == 0) return null;
        var scores = Templates.GroupBy(t => t.Letter)
            .Select(g => (Letter: g.Key, Distance: g.Min(t => clouds.Min(c => Compare(c, t.Cloud)))))
            .OrderBy(s => s.Distance).ToList();
        var pick = scores.FirstOrDefault(s => allowed.Contains(s.Letter));
        return pick.Letter is not null && pick.Distance <= MaxDistance && pick.Distance <= scores[0].Distance * Rival ? pick.Letter : null;
    }

    /// <summary>Spreads N points evenly along the ink, then fits them to a unit box centred on zero.</summary>
    static Dot[]? Normalise(IReadOnlyList<List<PointF>> strokes, double tilt)
    {
        static double Gap(PointF a, PointF b) => Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));
        double total = strokes.Sum(s => s.Zip(s.Skip(1), Gap).Sum());
        if (total < 0.15) return null; // a dot, not a letter

        double cos = Math.Cos(tilt), sin = Math.Sin(tilt);
        var points = new List<(double X, double Y, double Dx, double Dy)>();
        double step = total / (N - 1), next = 0, travelled = 0;
        foreach (var s in strokes)
            for (int i = 1; i < s.Count; i++)
            {
                double length = Gap(s[i - 1], s[i]);
                while (length > 0 && points.Count < N && next <= travelled + length)
                {
                    float t = (float)((next - travelled) / length);
                    double x = s[i - 1].X + (s[i].X - s[i - 1].X) * t, y = s[i - 1].Y + (s[i].Y - s[i - 1].Y) * t;
                    // Slope over a few neighbours, as single steps from a trackpad are jittery.
                    var (from, to) = (s[Math.Max(0, i - 3)], s[Math.Min(s.Count - 1, i + 2)]);
                    if (from == to) (from, to) = (s[i - 1], s[i]);
                    double dx = to.X - from.X, dy = to.Y - from.Y;
                    points.Add((x * cos - y * sin, x * sin + y * cos, dx * cos - dy * sin, dx * sin + dy * cos));
                    next += step;
                }
                travelled += length;
            }
        while (points.Count < N) points.Add(points[^1]);

        double w = points.Max(p => p.X) - points.Min(p => p.X), h = points.Max(p => p.Y) - points.Min(p => p.Y);
        // Fit each axis on its own, since the pad is wide, but do not blow a straight line up into a square.
        double max = Math.Max(w, h), sx = w < 0.3 * max ? max : w, sy = h < 0.3 * max ? max : h;
        double cx = points.Average(p => p.X), cy = points.Average(p => p.Y);
        return points.Select(p =>
        {
            // Doubling the angle makes a line drawn upwards the same as one drawn downwards.
            double angle = 2 * Math.Atan2(p.Dy / sy, p.Dx / sx);
            return new Dot((p.X - cx) / sx, (p.Y - cy) / sy, Math.Cos(angle), Math.Sin(angle));
        }).ToArray();
    }

    static double Compare(Dot[] a, Dot[] b)
    {
        double best = double.MaxValue;
        for (int start = 0; start < N; start += 6)
            best = Math.Min(best, Math.Min(Match(a, b, start), Match(b, a, start)));
        return best;
    }

    static double Match(Dot[] a, Dot[] b, int start)
    {
        Span<bool> used = stackalloc bool[N];
        double sum = 0, weights = 0;
        for (int k = 0; k < N; k++)
        {
            var p = a[(start + k) % N];
            double nearest = double.MaxValue;
            int at = 0;
            for (int j = 0; j < N; j++)
            {
                if (used[j]) continue;
                double dx = p.X - b[j].X, dy = p.Y - b[j].Y, ex = p.SlopeX - b[j].SlopeX, ey = p.SlopeY - b[j].SlopeY;
                double d = dx * dx + dy * dy + SlopeWeight * (ex * ex + ey * ey);
                if (d < nearest) (nearest, at) = (d, j);
            }
            used[at] = true;
            double weight = 1 - (double)k / N; // early matches had the most choice, so they say the most
            sum += weight * Math.Sqrt(nearest);
            weights += weight;
        }
        return sum / weights;
    }
}
