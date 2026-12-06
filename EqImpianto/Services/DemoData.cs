using EqImpianto.Dsp;
using EqImpianto.Models;

namespace EqImpianto.Services;

/// <summary>Misure di esempio per provare l'app senza microfono.</summary>
public static class DemoData
{
    public static List<Measurement> Create()
    {
        var list = new List<Measurement>();
        for (var p = 0; p < 3; p++)
        {
            var rnd = new Random(1234 + p * 977);
            double J(double span) => (rnd.NextDouble() - 0.5) * span;
            var modes = new (double F, double G, double Q)[]
            {
                (46, 8, 4), (112, 6, 5), (180 * (1 + p * 0.08), -9 - p * 2, 6), (900, 3, 1.5), (3100, -4, 2), (7000, 2.5, 3),
            }.Select(m => (m.F * (1 + J(0.06)), m.G + J(3), m.Q)).ToArray();

            var db = new double[FreqGrid.Count];
            for (var i = 0; i < db.Length; i++)
            {
                var f = FreqGrid.F[i];
                var v = 75 - 10 * Math.Log10(1 + Math.Pow(35 / f, 4)) - 10 * Math.Log10(1 + Math.Pow(f / 16000, 4))
                        + 1.5 * Math.Log2(1000 / Math.Max(f, 300)) * (f > 3000 ? 1 : 0) + J(1.6);
                foreach (var (fc, g, q) in modes) v += Biquad.ResponseDb(FilterType.Peaking, f, fc, g, q);
                db[i] = v;
            }

            list.Add(new Measurement
            {
                Name = $"Esempio posizione {p + 1}",
                Db = db,
                IsDemo = true,
                Rt60 = [0.95, 0.85, 0.75, 0.7, 0.65, 0.6],
            });
        }
        return list;
    }
}
