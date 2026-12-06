using System.Globalization;
using System.Text.Json.Serialization;
using EqImpianto.Dsp;

namespace EqImpianto.Models;

/// <summary>Un filtro da inserire nel DSP, con la spiegazione in parole semplici.</summary>
public sealed class EqFilter
{
    private static readonly CultureInfo It = CultureInfo.GetCultureInfo("it-IT");

    public int Band { get; set; }
    public FilterType Type { get; set; }
    public double Freq { get; set; }
    public double Gain { get; set; }
    public double Q { get; set; }
    public string Explanation { get; set; } = "";

    [JsonIgnore] public string TypeName => Type switch
    {
        FilterType.LowShelf => "Low-Shelf",
        FilterType.HighShelf => "High-Shelf",
        _ => "Peaking",
    };

    [JsonIgnore] public string FreqText => FormatFreq(Freq);
    [JsonIgnore] public string GainText => (Gain > 0 ? "+" : "") + Gain.ToString("0.0", It) + " dB";
    [JsonIgnore] public string QText => Q.ToString("0.00", It);
    [JsonIgnore] public string OctText => Type == FilterType.Peaking ? Biquad.QToOctaves(Q).ToString("0.00", It) + " ott" : "—";

    public static string FormatFreq(double f) =>
        f < 100 ? f.ToString("0.0", It) + " Hz" :
        f < 1000 ? Math.Round(f).ToString("0", It) + " Hz" :
        (Math.Round(f / 10) * 10).ToString("#,0", It) + " Hz";

    /// <summary>Valori con il punto decimale, come li accettano i software dei DSP.</summary>
    public string ToDspLine() =>
        string.Format(CultureInfo.InvariantCulture, "Banda {0}: {1}  {2:0.#} Hz  {3:+0.0;-0.0;0.0} dB  Q {4:0.00}{5}",
            Band, TypeName, Math.Round(Freq, Freq < 100 ? 1 : 0), Gain, Q,
            Type == FilterType.Peaking ? string.Format(CultureInfo.InvariantCulture, "  ({0:0.00} ott)", Biquad.QToOctaves(Q)) : "");

    public static string Explain(FilterType type, double f, double g, double q)
    {
        var fs = FormatFreq(f);
        var gs = Math.Abs(g).ToString("0.0", It);
        return type switch
        {
            FilterType.HighShelf when g < 0 => $"Alti un po' troppo presenti sopra {fs}: li ammorbidiamo di {gs} dB.",
            FilterType.HighShelf => $"Alti un po' spenti sopra {fs}: li ravviviamo di {gs} dB.",
            FilterType.LowShelf when g < 0 => $"Bassi troppo abbondanti sotto {fs}: li riduciamo di {gs} dB.",
            FilterType.LowShelf => $"Bassi un po' leggeri sotto {fs}: piccolo rinforzo di {gs} dB.",
            _ when g < 0 && f < 300 && q >= 2 => $"Risonanza della sala intorno a {fs}: la abbassiamo di {gs} dB.",
            _ when g < 0 => $"Eccesso intorno a {fs}: lo riduciamo di {gs} dB.",
            _ => $"Zona un po' debole intorno a {fs}: leggero rinforzo di {gs} dB.",
        };
    }
}
