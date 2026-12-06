namespace EqImpianto.Dsp;

/// <summary>Griglia logaritmica di frequenze da 20 Hz a 20 kHz, 48 punti per ottava.</summary>
public static class FreqGrid
{
    public const int PointsPerOctave = 48;
    public static readonly double[] F = Build();
    public static int Count => F.Length;

    private static double[] Build()
    {
        var list = new List<double>();
        for (var i = 0; ; i++)
        {
            var f = 20 * Math.Pow(2, i / (double)PointsPerOctave);
            if (f > 20001) break;
            list.Add(f);
        }
        return list.ToArray();
    }

    /// <summary>Primo indice con frequenza maggiore o uguale a f.</summary>
    public static int IndexOf(double f)
    {
        for (var i = 0; i < F.Length; i++)
            if (F[i] >= f) return i;
        return F.Length - 1;
    }

    /// <summary>Media in potenza su una finestra di n punti (n = 8 → 1/6 di ottava).</summary>
    public static double[] Smooth(double[] db, int points)
    {
        var o = new double[db.Length];
        var h = points / 2;
        for (var i = 0; i < db.Length; i++)
        {
            if (!double.IsFinite(db[i])) { o[i] = double.NaN; continue; }
            double s = 0;
            var c = 0;
            for (var j = Math.Max(0, i - h); j <= Math.Min(db.Length - 1, i + h); j++)
            {
                if (!double.IsFinite(db[j])) continue;
                s += Math.Pow(10, db[j] / 10);
                c++;
            }
            o[i] = 10 * Math.Log10(s / c);
        }
        return o;
    }
}
