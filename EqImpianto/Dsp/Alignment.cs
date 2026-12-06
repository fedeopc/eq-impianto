namespace EqImpianto.Dsp;

public sealed class AlignResult
{
    /// <summary>Ritardo consigliato in ms: positivo = ritarda il sub, negativo = ritarda le casse.</summary>
    public double DelayMs { get; init; }
    public bool InvertSub { get; init; }
    /// <summary>Livello medio della somma nella zona d'incrocio (dB), adesso e dopo la correzione.</summary>
    public double ScoreNow { get; init; }
    public double ScoreBest { get; init; }
    /// <summary>Somma ideale (casse e sub perfettamente in fase).</summary>
    public double ScoreIdeal { get; init; }
    public double[] GridTop { get; init; } = [];
    public double[] GridSub { get; init; } = [];
    public double[] SumNow { get; init; } = [];
    public double[] SumBest { get; init; } = [];
}

/// <summary>
/// Allineamento tra casse e sub: cerca ritardo e polarità che massimizzano la somma
/// nella zona d'incrocio (da metà a due volte la frequenza di crossover).
/// </summary>
public static class Alignment
{
    public static AlignResult Align(double[] topWin, double[] subWin, int fs, double crossoverHz)
    {
        var (tr, ti) = Analysis.Spectrum(topWin);
        var (sr, si) = Analysis.Spectrum(subWin);
        var m = tr.Length;
        var df = fs / (double)m;

        const int pts = 41;
        var bins = new int[pts];
        var w = new double[pts];
        for (var i = 0; i < pts; i++)
        {
            var f = crossoverHz / 2 * Math.Pow(4, i / (double)(pts - 1));
            bins[i] = (int)Math.Round(f / df);
            w[i] = 2 * Math.PI * bins[i] * df;
        }

        double Score(double delayMs, int pol)
        {
            var tt = Math.Max(0, -delayMs) / 1000;
            var ts = Math.Max(0, delayMs) / 1000;
            double s = 0;
            for (var i = 0; i < pts; i++)
            {
                var k = bins[i];
                double ct = Math.Cos(w[i] * tt), st = -Math.Sin(w[i] * tt);
                double cs = Math.Cos(w[i] * ts), ss = -Math.Sin(w[i] * ts);
                var re = tr[k] * ct - ti[k] * st + pol * (sr[k] * cs - si[k] * ss);
                var im = tr[k] * st + ti[k] * ct + pol * (sr[k] * ss + si[k] * cs);
                s += 10 * Math.Log10(re * re + im * im + 1e-30);
            }
            return s / pts;
        }

        double bestScore = double.NegativeInfinity, bestDelay = 0;
        var bestPol = 1;
        foreach (var pol in new[] { 1, -1 })
        {
            for (var d = -20.0; d <= 20.0001; d += 0.05)
            {
                // A parità di risultato preferiamo ritardi piccoli e polarità normale
                var sc = Score(d, pol) - 0.002 * Math.Abs(d) - (pol < 0 ? 0.05 : 0);
                if (sc <= bestScore) continue;
                bestScore = sc;
                bestDelay = Math.Round(d, 2);
                bestPol = pol;
            }
        }

        double ideal = 0;
        for (var i = 0; i < pts; i++)
        {
            var k = bins[i];
            var a = Math.Sqrt(tr[k] * tr[k] + ti[k] * ti[k]) + Math.Sqrt(sr[k] * sr[k] + si[k] * si[k]);
            ideal += 20 * Math.Log10(a + 1e-30);
        }
        ideal /= pts;

        return new AlignResult
        {
            DelayMs = bestDelay,
            InvertSub = bestPol < 0,
            ScoreNow = Score(0, 1),
            ScoreBest = Score(bestDelay, bestPol),
            ScoreIdeal = ideal,
            GridTop = Grid(tr, ti, null, null, 0, 0, 1, fs),
            GridSub = Grid(sr, si, null, null, 0, 0, 1, fs),
            SumNow = Grid(tr, ti, sr, si, 0, 0, 1, fs),
            SumBest = Grid(tr, ti, sr, si, Math.Max(0, -bestDelay) / 1000, Math.Max(0, bestDelay) / 1000, bestPol, fs),
        };
    }

    private static double[] Grid(double[] ar, double[] ai, double[]? br, double[]? bi, double ta, double tb, int pol, int fs)
    {
        var m = ar.Length;
        var df = fs / (double)m;
        var pw = new double[m / 2 + 1];
        for (var k = 0; k <= m / 2; k++)
        {
            var wk = 2 * Math.PI * k * df;
            double ca = Math.Cos(wk * ta), sa = -Math.Sin(wk * ta);
            var re = ar[k] * ca - ai[k] * sa;
            var im = ar[k] * sa + ai[k] * ca;
            if (br != null && bi != null)
            {
                double cb = Math.Cos(wk * tb), sb = -Math.Sin(wk * tb);
                re += pol * (br[k] * cb - bi[k] * sb);
                im += pol * (br[k] * sb + bi[k] * cb);
            }
            pw[k] = re * re + im * im;
        }
        return Analysis.GridFromPower(pw, df, fs);
    }
}
