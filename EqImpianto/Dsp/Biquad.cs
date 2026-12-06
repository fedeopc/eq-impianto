namespace EqImpianto.Dsp;

public enum FilterType { Peaking, LowShelf, HighShelf }

/// <summary>Risposta dei filtri biquad (formule RBJ), calcolata a 48 kHz come nei DSP.</summary>
public static class Biquad
{
    public const double Fs = 48000;
    public const double ShelfQ = 0.7071;

    public readonly record struct Point(double C1, double S1, double C2, double S2)
    {
        public static Point At(double f)
        {
            var w = 2 * Math.PI * f / Fs;
            return new Point(Math.Cos(w), Math.Sin(w), Math.Cos(2 * w), Math.Sin(2 * w));
        }
    }

    public static double ResponseDb(FilterType type, double f, double fc, double gain, double q) =>
        ResponseDb(type, Point.At(f), fc, gain, q);

    public static double ResponseDb(FilterType type, in Point p, double fc, double gain, double q)
    {
        if (Math.Abs(gain) < 1e-4) return 0;
        Coeffs(type, fc, gain, q, out var b0, out var b1, out var b2, out var a0, out var a1, out var a2);
        var nr = b0 + b1 * p.C1 + b2 * p.C2;
        var ni = b1 * p.S1 + b2 * p.S2;
        var dr = a0 + a1 * p.C1 + a2 * p.C2;
        var di = a1 * p.S1 + a2 * p.S2;
        return 10 * Math.Log10((nr * nr + ni * ni) / (dr * dr + di * di));
    }

    public static void Coeffs(FilterType type, double fc, double gain, double q,
        out double b0, out double b1, out double b2, out double a0, out double a1, out double a2)
    {
        var a = Math.Pow(10, gain / 40);
        var w0 = 2 * Math.PI * fc / Fs;
        var cw = Math.Cos(w0);
        var alpha = Math.Sin(w0) / (2 * q);
        var sa = 2 * Math.Sqrt(a) * alpha;

        switch (type)
        {
            case FilterType.LowShelf:
                b0 = a * ((a + 1) - (a - 1) * cw + sa);
                b1 = 2 * a * ((a - 1) - (a + 1) * cw);
                b2 = a * ((a + 1) - (a - 1) * cw - sa);
                a0 = (a + 1) + (a - 1) * cw + sa;
                a1 = -2 * ((a - 1) + (a + 1) * cw);
                a2 = (a + 1) + (a - 1) * cw - sa;
                break;
            case FilterType.HighShelf:
                b0 = a * ((a + 1) + (a - 1) * cw + sa);
                b1 = -2 * a * ((a - 1) + (a + 1) * cw);
                b2 = a * ((a + 1) + (a - 1) * cw - sa);
                a0 = (a + 1) - (a - 1) * cw + sa;
                a1 = 2 * ((a - 1) - (a + 1) * cw);
                a2 = (a + 1) - (a - 1) * cw - sa;
                break;
            default:
                b0 = 1 + alpha * a;
                b1 = -2 * cw;
                b2 = 1 - alpha * a;
                a0 = 1 + alpha / a;
                a1 = -2 * cw;
                a2 = 1 - alpha / a;
                break;
        }
    }

    public static double QToOctaves(double q) => 2 / Math.Log(2) * Math.Asinh(1 / (2 * q));
    public static double OctavesToQ(double bw) => 1 / (2 * Math.Sinh(Math.Log(2) / 2 * bw));
}
