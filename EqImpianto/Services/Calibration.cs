using System.Globalization;
using EqImpianto.Dsp;
using EqImpianto.Models;

namespace EqImpianto.Services;

/// <summary>Lettura di file "frequenza valore" (calibrazione microfono, export di REW).</summary>
public static class Calibration
{
    public static List<CalPoint> ParsePairs(string text)
    {
        var list = new List<CalPoint>();
        foreach (var raw in text.Split('\n'))
        {
            var line = raw.Trim();
            if (line.Length == 0 || "*\"#;".Contains(line[0]) || char.IsLetter(line[0])) continue;
            if (line.Contains(';')) line = line.Replace(',', '.');
            var parts = line.Split(new[] { ' ', '\t', ',', ';' }, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length < 2) continue;
            if (!double.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out var f)) continue;
            if (!double.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var v)) continue;
            if (f > 0 && double.IsFinite(v)) list.Add(new CalPoint { F = f, Db = v });
        }
        list.Sort((a, b) => a.F.CompareTo(b.F));
        return list;
    }

    /// <summary>Interpola sulla griglia. Fuori dall'intervallo: valore ai bordi (clamp) oppure NaN.</summary>
    public static double[] ToGrid(IReadOnlyList<CalPoint> pts, bool clamp)
    {
        var g = new double[FreqGrid.Count];
        if (pts.Count == 0) return g;
        var j = 0;
        for (var i = 0; i < g.Length; i++)
        {
            var f = FreqGrid.F[i];
            if (f < pts[0].F || f > pts[^1].F)
            {
                g[i] = clamp ? (f < pts[0].F ? pts[0].Db : pts[^1].Db) : double.NaN;
                continue;
            }
            while (j < pts.Count - 2 && pts[j + 1].F < f) j++;
            var a = pts[j];
            var b = pts[Math.Min(j + 1, pts.Count - 1)];
            var t = b.F > a.F ? Math.Log(f / a.F) / Math.Log(b.F / a.F) : 0;
            g[i] = a.Db + (b.Db - a.Db) * t;
        }
        return g;
    }
}
