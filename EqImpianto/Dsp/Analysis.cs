namespace EqImpianto.Dsp;

/// <summary>Risultato di uno sweep: risposta all'impulso finestrata e dati ricavati.</summary>
public sealed class IrResult
{
    public double[] Window { get; init; } = [];
    public int Fs { get; init; }
    public double[] Grid { get; init; } = [];
    public double InrDb { get; init; }
    public double PeakDbfs { get; init; }
    public double[] Rt60 { get; init; } = [];
}

/// <summary>Dalla registrazione alla risposta in frequenza.</summary>
public static class Analysis
{
    public static readonly double[] RtBands = [125, 250, 500, 1000, 2000, 4000];
    private const double PreMs = 5;

    /// <summary>
    /// Elabora una registrazione che contiene uno o più sweep, partiti agli istanti offsetsSec
    /// rispetto all'inizio dell'uscita. Le finestre hanno tutte lo stesso riferimento temporale,
    /// così si possono confrontare i ritardi (serve per l'allineamento del sub).
    /// </summary>
    public static List<IrResult> Process(float[] rec, int fs, SweepSpec spec, IReadOnlyList<double> offsetsSec, double windowMs)
    {
        var x = spec.Generate(fs);
        var n = Fft.NextPow2(x.Length + rec.Length);
        var h = Deconvolve(x, rec, n);

        double peak = 0;
        foreach (var v in rec) peak = Math.Max(peak, Math.Abs(v));
        var peakDbfs = 20 * Math.Log10(peak + 1e-12);

        var offs = offsetsSec.Select(o => (int)Math.Round(o * fs)).ToArray();
        var search = fs; // la latenza dell'audio sta entro 1 secondo
        var peaks = new int[offs.Length];
        for (var k = 0; k < offs.Length; k++)
        {
            double best = -1;
            for (var i = offs[k]; i < offs[k] + search && i < n; i++)
            {
                var a = Math.Abs(h[i]);
                if (a > best) { best = a; peaks[k] = i; }
            }
        }

        var latency = peaks.Select((p, k) => p - offs[k]).Min();
        var pre = (int)(PreMs / 1000 * fs);
        var w = (int)(windowMs / 1000 * fs);

        var results = new List<IrResult>();
        for (var k = 0; k < offs.Length; k++)
        {
            var win = ExtractWindow(h, offs[k] + latency - pre, pre, w, n);
            var (pw, df) = PowerSpectrum(win, fs);
            results.Add(new IrResult
            {
                Window = win,
                Fs = fs,
                Grid = GridFromPower(pw, df, fs),
                PeakDbfs = peakDbfs,
                InrDb = Inr(h, peaks[k], fs, n),
                Rt60 = Rt60(h, peaks[k], fs, n),
            });
        }
        return results;
    }

    public static double[] Deconvolve(float[] x, float[] y, int n)
    {
        var xr = new double[n]; var xi = new double[n];
        var yr = new double[n]; var yi = new double[n];
        for (var i = 0; i < x.Length; i++) xr[i] = x[i];
        for (var i = 0; i < y.Length && i < n; i++) yr[i] = y[i];
        Fft.Transform(xr, xi, false);
        Fft.Transform(yr, yi, false);

        double max = 0;
        for (var k = 0; k < n; k++) max = Math.Max(max, xr[k] * xr[k] + xi[k] * xi[k]);
        var eps = max * 1e-5;
        for (var k = 0; k < n; k++)
        {
            var d = xr[k] * xr[k] + xi[k] * xi[k] + eps;
            var hr = (yr[k] * xr[k] + yi[k] * xi[k]) / d;
            var hi = (yi[k] * xr[k] - yr[k] * xi[k]) / d;
            yr[k] = hr;
            yi[k] = hi;
        }
        Fft.Transform(yr, yi, true);
        return yr;
    }

    /// <summary>Estrae una finestra dalla risposta all'impulso, con dissolvenze ai bordi.</summary>
    public static double[] ExtractWindow(double[] h, int start, int pre, int w, int n)
    {
        var len = pre + w;
        var m = Fft.NextPow2(Math.Max(65536, len));
        var o = new double[m];
        var fadeStart = pre + 0.7 * w;
        for (var j = 0; j < len; j++)
        {
            double g = 1;
            if (j < pre) g = 0.5 - 0.5 * Math.Cos(Math.PI * j / pre);
            else if (j > fadeStart) g = 0.5 + 0.5 * Math.Cos(Math.PI * (j - fadeStart) / (0.3 * w));
            var idx = ((start + j) % n + n) % n;
            o[j] = h[idx] * g;
        }
        return o;
    }

    public static (double[] Re, double[] Im) Spectrum(double[] win)
    {
        var re = (double[])win.Clone();
        var im = new double[re.Length];
        Fft.Transform(re, im, false);
        return (re, im);
    }

    public static (double[] Power, double Df) PowerSpectrum(double[] win, int fs)
    {
        var (re, im) = Spectrum(win);
        var half = re.Length / 2;
        var pw = new double[half + 1];
        for (var k = 0; k <= half; k++) pw[k] = re[k] * re[k] + im[k] * im[k];
        return (pw, fs / (double)re.Length);
    }

    /// <summary>Porta lo spettro di potenza sulla griglia logaritmica (media su 1/48 di ottava).</summary>
    public static double[] GridFromPower(double[] pw, double df, int fs)
    {
        var half = pw.Length - 1;
        var cs = new double[pw.Length + 1];
        for (var k = 0; k < pw.Length; k++) cs[k + 1] = cs[k] + pw[k];
        var bw = Math.Pow(2, 1 / 96.0);
        var grid = new double[FreqGrid.Count];
        for (var i = 0; i < grid.Length; i++)
        {
            var f = FreqGrid.F[i];
            if (f >= fs / 2.0) { grid[i] = double.NaN; continue; }
            var kl = (int)Math.Ceiling(f / bw / df);
            var kh = Math.Min(half, (int)Math.Floor(f * bw / df));
            double p;
            if (kh >= kl) p = (cs[kh + 1] - cs[kl]) / (kh - kl + 1);
            else
            {
                var kf = f / df;
                var k0 = Math.Min(half - 1, (int)Math.Floor(kf));
                var t = kf - k0;
                p = pw[k0] * (1 - t) + pw[k0 + 1] * t;
            }
            grid[i] = 10 * Math.Log10(p + 1e-30);
        }
        return grid;
    }

    /// <summary>Rapporto tra picco della risposta all'impulso e rumore di fondo (dB).</summary>
    public static double Inr(double[] h, int peak, int fs, int n)
    {
        int a = peak + (int)(1.2 * fs), b = peak + (int)(1.5 * fs);
        double s = 0;
        for (var i = a; i < b; i++)
        {
            var v = h[i % n];
            s += v * v;
        }
        var rms = Math.Sqrt(s / Math.Max(1, b - a));
        return 20 * Math.Log10(Math.Abs(h[peak]) / (rms + 1e-30));
    }

    /// <summary>
    /// Tempo di riverbero per bande d'ottava (125 Hz - 4 kHz), con integrazione di Schroeder e
    /// stima T20 (da -5 a -25 dB). NaN se il segnale non basta.
    /// </summary>
    public static double[] Rt60(double[] h, int peak, int fs, int n)
    {
        var total = (int)(1.5 * fs);
        var end = (int)(1.2 * fs);
        var m = Fft.NextPow2(total);
        var re0 = new double[m];
        var im0 = new double[m];
        for (var j = 0; j < total; j++) re0[j] = h[(peak + j) % n];
        Fft.Transform(re0, im0, false);
        var df = fs / (double)m;

        var result = new double[RtBands.Length];
        for (var b = 0; b < RtBands.Length; b++)
        {
            var fc = RtBands[b];
            var re = new double[m];
            var im = new double[m];
            for (var k = 0; k <= m / 2; k++)
            {
                var g = BandWeight(k * df, fc);
                if (g <= 0) continue;
                re[k] = re0[k] * g; im[k] = im0[k] * g;
                if (k > 0 && k < m / 2) { re[m - k] = re0[m - k] * g; im[m - k] = im0[m - k] * g; }
            }
            Fft.Transform(re, im, true);

            double noise = 0;
            for (var j = end; j < total; j++) noise += re[j] * re[j];
            noise /= total - end;

            var e = new double[end];
            double sum = 0;
            for (var j = 0; j < end; j++)
            {
                e[j] = Math.Max(0, re[j] * re[j] - noise);
                sum += e[j];
            }
            if (sum <= 0 || sum / (noise * end + 1e-30) < Math.Pow(10, 3.0)) { result[b] = double.NaN; continue; }

            var sch = new double[end];
            double acc = 0;
            for (var j = end - 1; j >= 0; j--) { acc += e[j]; sch[j] = acc; }

            int i5 = -1, i25 = -1;
            for (var j = 0; j < end; j++)
            {
                var db = 10 * Math.Log10(sch[j] / sch[0] + 1e-30);
                if (i5 < 0 && db <= -5) i5 = j;
                if (db <= -25) { i25 = j; break; }
            }
            if (i5 < 0 || i25 <= i5 + 10) { result[b] = double.NaN; continue; }

            double sx = 0, sy = 0, sxx = 0, sxy = 0;
            var cnt = 0;
            var step = Math.Max(1, (i25 - i5) / 400);
            for (var j = i5; j <= i25; j += step)
            {
                var t = j / (double)fs;
                var y = 10 * Math.Log10(sch[j] / sch[0]);
                sx += t; sy += y; sxx += t * t; sxy += t * y; cnt++;
            }
            var slope = (cnt * sxy - sx * sy) / (cnt * sxx - sx * sx);
            result[b] = slope < 0 ? -60 / slope : double.NaN;
        }
        return result;
    }

    private static double BandWeight(double f, double fc)
    {
        if (f <= 0) return 0;
        var oct = Math.Abs(Math.Log2(f / fc));
        if (oct <= 0.5) return 1;
        if (oct >= 0.5 + 1 / 6.0) return 0;
        return 0.5 + 0.5 * Math.Cos(Math.PI * (oct - 0.5) / (1 / 6.0));
    }
}
