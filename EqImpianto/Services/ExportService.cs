using System.Globalization;
using System.Text;
using EqImpianto.Models;

namespace EqImpianto.Services;

public static class ExportService
{
    public static string FiltersText(Project p, IReadOnlyList<EqFilter> filters)
    {
        var prof = DspProfile.Get(p.Dsp);
        var sb = new StringBuilder();
        sb.AppendLine($"EQ Impianto – {Title(p)}");
        sb.AppendLine($"DSP: {prof.Name}" + (string.IsNullOrWhiteSpace(p.OutputChannelLabel) ? "" : $" – {p.OutputChannelLabel}"));
        sb.AppendLine(prof.Instructions);
        sb.AppendLine();
        if (filters.Count == 0) sb.AppendLine("Nessun filtro necessario.");
        foreach (var f in filters) sb.AppendLine(f.ToDspLine());
        if (p.HasSub && p.Alignment != null)
        {
            sb.AppendLine();
            sb.AppendLine("Allineamento sub: " + p.Alignment.Text);
        }
        return sb.ToString();
    }

    public static string FiltersCsv(IReadOnlyList<EqFilter> filters)
    {
        var inv = CultureInfo.InvariantCulture;
        var sb = new StringBuilder("Banda;Tipo;Frequenza Hz;Guadagno dB;Q;Larghezza ottave;Spiegazione\n");
        foreach (var f in filters)
            sb.AppendLine(string.Join(";", f.Band, f.TypeName, Math.Round(f.Freq, 1).ToString(inv), f.Gain.ToString("0.0", inv),
                f.Q.ToString("0.00", inv), f.Type == Dsp.FilterType.Peaking ? Dsp.Biquad.QToOctaves(f.Q).ToString("0.00", inv) : "",
                f.Explanation.Replace(';', ',')));
        return sb.ToString();
    }

    public static string Title(Project p)
    {
        var parts = new[] { p.Client, p.Room }.Where(s => !string.IsNullOrWhiteSpace(s));
        var t = string.Join(" – ", parts);
        return t.Length > 0 ? t : "Impianto senza nome";
    }

    public static string SafeFileName(string s)
    {
        var bad = Path.GetInvalidFileNameChars();
        var clean = new string(s.Select(c => bad.Contains(c) ? '-' : c).ToArray()).Trim();
        return clean.Length > 0 ? clean : "Impianto";
    }
}
