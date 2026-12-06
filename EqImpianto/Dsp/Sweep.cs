namespace EqImpianto.Dsp;

/// <summary>
/// Sweep sinusoidale esponenziale. È definito in modo analitico, quindi si può
/// generare uguale a qualsiasi frequenza di campionamento (uscita e ingresso possono differire).
/// </summary>
public sealed record SweepSpec(double F1, double F2, double Seconds, double LevelDb)
{
    public float[] Generate(int fs)
    {
        var n = (int)Math.Round(Seconds * fs);
        var l = Seconds / Math.Log(F2 / F1);
        var amp = Math.Pow(10, LevelDb / 20);
        var fadeIn = (int)Math.Round(0.01 * fs);
        var fadeOut = (int)Math.Round(0.005 * fs);
        var x = new float[n];
        for (var i = 0; i < n; i++)
        {
            var g = amp;
            if (i < fadeIn) g *= 0.5 - 0.5 * Math.Cos(Math.PI * i / fadeIn);
            if (i > n - fadeOut) g *= 0.5 - 0.5 * Math.Cos(Math.PI * (n - i) / fadeOut);
            var t = i / (double)fs;
            x[i] = (float)(g * Math.Sin(2 * Math.PI * F1 * l * (Math.Exp(t / l) - 1)));
        }
        return x;
    }
}
