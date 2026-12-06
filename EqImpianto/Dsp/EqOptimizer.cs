namespace EqImpianto.Dsp;

public sealed class OptimizerLimits
{
    public double FMin { get; init; } = 40;
    public double FMax { get; init; } = 10000;
    public double MaxCut { get; init; } = 12;
    public double MaxBoost { get; init; } = 3;
    public double QMax { get; init; } = 10;
    public int Bands { get; init; } = 8;
    public bool AllowShelves { get; init; }
}

public sealed class FilterParams
{
    public FilterType Type { get; set; }
    public double Fc { get; set; }
    public double Gain { get; set; }
    public double Q { get; set; }
    internal double[] R = [];
}

/// <summary>
/// Calcola i filtri che avvicinano la misura al target. Approccio prudente:
/// privilegia i tagli, limita i boost (anche sommati) e non insegue i buchi stretti.
/// </summary>
public static class EqOptimizer
{
    public static List<FilterParams> Optimize(double[] f, double[] err, OptimizerLimits lim)
    {
        var n = f.Length;
        if (n < 8 || lim.Bands <= 0) return [];
        var pts = f.Select(Biquad.Point.At).ToArray();
        var fLo = Math.Max(15, lim.FMin * 0.8);
        var fHi = Math.Min(20000, lim.FMax * 1.2);

        double[] Resp(FilterParams p)
        {
            var r = new double[n];
            for (var j = 0; j < n; j++) r[j] = Biquad.ResponseDb(p.Type, pts[j], p.Fc, p.Gain, p.Q);
            return r;
        }

        double Cost(double[] sum)
        {
            double c = 0;
            for (var j = 0; j < n; j++)
            {
                var r = err[j] + sum[j];
                var x = sum[j] > lim.MaxBoost ? sum[j] - lim.MaxBoost : sum[j] < -lim.MaxCut ? -lim.MaxCut - sum[j] : 0;
                c += (r < 0 ? 0.5 * r * r : r * r) + 20 * x * x;
            }
            return c;
        }

        void Clamp(FilterParams p)
        {
            p.Gain = Math.Clamp(p.Gain, -lim.MaxCut, lim.MaxBoost);
            switch (p.Type)
            {
                case FilterType.LowShelf:
                    p.Fc = Math.Clamp(p.Fc, Math.Max(40, fLo), Math.Max(Math.Max(40, fLo), Math.Min(400, fHi)));
                    p.Q = Biquad.ShelfQ;
                    break;
                case FilterType.HighShelf:
                    p.Fc = Math.Clamp(p.Fc, Math.Min(1500, fHi), Math.Max(Math.Min(1500, fHi), Math.Min(12000, fHi)));
                    p.Q = Biquad.ShelfQ;
                    break;
                default:
                    p.Fc = Math.Clamp(p.Fc, fLo, fHi);
                    p.Q = Math.Clamp(p.Q, 0.3, p.Gain > 0 ? Math.Min(lim.QMax, 2.5) : lim.QMax);
                    break;
            }
        }

        var fl = new List<FilterParams>();
        var sum = new double[n];
        var excl = new bool[n];
        var shelfTried = new HashSet<FilterType>();
        var best = Cost(sum);

        void Refine(int passes)
        {
            double sf = 1 / 12.0, sg = 1, sq = 0.25;
            for (var pass = 0; pass < passes; pass++)
            {
                var improved = false;
                foreach (var p in fl)
                {
                    var keys = p.Type == FilterType.Peaking ? 3 : 2;
                    for (var key = 0; key < keys; key++)
                    {
                        foreach (var dir in new[] { 1, -1 })
                        {
                            var t = new FilterParams { Type = p.Type, Fc = p.Fc, Gain = p.Gain, Q = p.Q };
                            if (key == 0) t.Fc *= Math.Pow(2, dir * sf);
                            else if (key == 1) t.Gain += dir * sg;
                            else t.Q *= Math.Pow(2, dir * sq);
                            Clamp(t);
                            var nr = Resp(t);
                            var ns = new double[n];
                            for (var j = 0; j < n; j++) ns[j] = sum[j] - p.R[j] + nr[j];
                            var c = Cost(ns);
                            if (c >= best - 1e-9) continue;
                            p.Fc = t.Fc; p.Gain = t.Gain; p.Q = t.Q; p.R = nr;
                            Array.Copy(ns, sum, n);
                            best = c;
                            improved = true;
                            break;
                        }
                    }
                }
                if (improved) continue;
                sf /= 2; sg /= 2; sq /= 2;
                if (sg < 0.04) break;
            }
        }

        for (var tries = 0; fl.Count < lim.Bands && tries < lim.Bands * 3; tries++)
        {
            var r = new double[n];
            for (var j = 0; j < n; j++) r[j] = err[j] + sum[j];
            var rw = new double[n];
            for (var j = 0; j < n; j++)
            {
                double s = 0;
                var c = 0;
                for (var k = Math.Max(0, j - 16); k <= Math.Min(n - 1, j + 16); k++) { s += r[k]; c++; }
                rw[j] = s / c;
            }

            var candidates = new List<(FilterParams P, int Lo, int Hi)>();

            // Candidato a campana: il picco più alto (taglio) o la zona bassa più ampia (boost)
            int ci = -1, bi = -1;
            double cs = 0, bs = 0;
            for (var j = 0; j < n; j++)
            {
                if (excl[j]) continue;
                if (r[j] > cs) { cs = r[j]; ci = j; }
                if (lim.MaxBoost > 0 && -rw[j] > bs) { bs = -rw[j]; bi = j; }
            }
            var boost = bs > cs;
            var i = boost ? bi : ci;
            var score = boost ? bs : cs;
            if (i >= 0 && score >= 0.75)
            {
                var a = boost ? rw : r;
                var half = a[i] / 2;
                int lo = i, hi = i;
                while (lo > 0 && Math.Abs(a[lo - 1]) > Math.Abs(half) && Math.Sign(a[lo - 1]) == Math.Sign(a[i])) lo--;
                while (hi < n - 1 && Math.Abs(a[hi + 1]) > Math.Abs(half) && Math.Sign(a[hi + 1]) == Math.Sign(a[i])) hi++;
                var bw = Math.Clamp(Math.Log2(f[hi] / f[lo]) + 1 / 48.0, 1 / 12.0, 3);
                var p = new FilterParams { Type = FilterType.Peaking, Fc = f[i], Gain = -a[i], Q = Biquad.OctavesToQ(bw) };
                Clamp(p);
                p.R = Resp(p);
                candidates.Add((p, lo, hi));
            }

            // Candidati shelving (solo sui DSP che li supportano)
            if (lim.AllowShelves)
            {
                foreach (var (type, freqs) in new[]
                         {
                             (FilterType.HighShelf, new double[] { 2000, 4000, 8000 }),
                             (FilterType.LowShelf, new double[] { 80, 150, 250 }),
                         })
                {
                    if (shelfTried.Contains(type) || fl.Any(x => x.Type == type)) continue;
                    foreach (var fc in freqs)
                    {
                        if (fc < lim.FMin * 1.5 || fc > lim.FMax / 1.5) continue;
                        double s = 0;
                        var c = 0;
                        for (var j = 0; j < n; j++)
                        {
                            if (type == FilterType.HighShelf ? f[j] < fc : f[j] > fc) continue;
                            s += r[j];
                            c++;
                        }
                        if (c < 8) continue;
                        var g = -s / c;
                        if (Math.Abs(g) < 1) continue;
                        var p = new FilterParams { Type = type, Fc = fc, Gain = g, Q = Biquad.ShelfQ };
                        Clamp(p);
                        p.R = Resp(p);
                        candidates.Add((p, -1, -1));
                    }
                }
            }

            if (candidates.Count == 0) break;

            var choice = candidates
                .Select(cand =>
                {
                    var ns = new double[n];
                    for (var j = 0; j < n; j++) ns[j] = sum[j] + cand.P.R[j];
                    return (cand, cost: Cost(ns));
                })
                .OrderBy(x => x.cost)
                .First().cand;

            var prev = best;
            fl.Add(choice.P);
            for (var j = 0; j < n; j++) sum[j] += choice.P.R[j];
            best = Cost(sum);
            Refine(15);

            if (prev - best >= Math.Max(0.02 * prev, 0.05 * n)) continue;

            // Il filtro non serve abbastanza: lo togliamo e non riproviamo in quella zona
            fl.Remove(choice.P);
            for (var j = 0; j < n; j++) sum[j] -= choice.P.R[j];
            best = Cost(sum);
            if (choice.P.Type == FilterType.Peaking)
                for (var j = choice.Lo; j <= choice.Hi; j++) excl[j] = true;
            else
                shelfTried.Add(choice.P.Type);
        }

        Refine(40);
        return fl.Where(p => Math.Abs(p.Gain) >= 0.3).OrderBy(p => p.Fc).ToList();
    }
}
