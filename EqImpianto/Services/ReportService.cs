using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Text;
using EqImpianto.Dsp;
using EqImpianto.Models;

namespace EqImpianto.Services;

/// <summary>Dati calcolati da mostrare nel report (curve già pronte).</summary>
public sealed class ReportData
{
    public double[] Measured { get; init; } = [];
    public double[] Target { get; init; } = [];
    public double[] Eq { get; init; } = [];
    public double[] Result { get; init; } = [];
    public double RmsBefore { get; init; }
    public double RmsAfter { get; init; }
    public IReadOnlyList<DiagItem> Diagnosis { get; init; } = [];
    public double[] Rt60 { get; init; } = [];
}

/// <summary>
/// Report di collaudo in HTML: si apre nel browser e da lì si salva in PDF (Ctrl+P → Salva come PDF).
/// </summary>
public static class ReportService
{
    private static readonly CultureInfo It = CultureInfo.GetCultureInfo("it-IT");
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    public static string SaveAndOpen(Project p, ReportData d)
    {
        var name = $"Report {ExportService.SafeFileName(ExportService.Title(p))} {DateTime.Now:yyyy-MM-dd HHmm}.html";
        var path = Path.Combine(DataPaths.Documents, name);
        File.WriteAllText(path, Build(p, d), Encoding.UTF8);
        Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
        return path;
    }

    private static string E(string s) => WebUtility.HtmlEncode(s);

    public static string Build(Project p, ReportData d)
    {
        var prof = DspProfile.Get(p.Dsp);
        var sb = new StringBuilder();
        sb.Append("""
<!DOCTYPE html><html lang="it"><head><meta charset="utf-8"><title>Report EQ Impianto</title>
<style>
body{font:14px/1.5 "Segoe UI",system-ui,sans-serif;color:#111827;margin:0;background:#fff}
main{max-width:860px;margin:0 auto;padding:32px 28px}
h1{font-size:26px;margin:0 0 4px}h2{font-size:17px;margin:28px 0 10px;padding-bottom:6px;border-bottom:1px solid #e3e6ec}
.meta{color:#4b5563}.grid{display:grid;grid-template-columns:repeat(2,minmax(0,1fr));gap:4px 24px;margin-top:14px}
.grid b{display:inline-block;min-width:120px;color:#6b7280;font-weight:500}
table{width:100%;border-collapse:collapse;font-variant-numeric:tabular-nums}th,td{padding:7px 8px;border-bottom:1px solid #e3e6ec;text-align:left;vertical-align:top}
th{font-size:12px;color:#6b7280;font-weight:600}td.n{text-align:right;white-space:nowrap}
.lg{display:flex;flex-wrap:wrap;gap:6px 18px;font-size:12px;color:#374151;margin-top:6px}.lg i{display:inline-block;width:16px;height:3px;vertical-align:middle;margin-right:6px}
.d{padding:8px 12px;border-radius:8px;margin:6px 0}.l0{background:#e7f6ec;color:#166534}.l1{background:#fef6e0;color:#92400e}.l2{background:#fdecec;color:#991b1b}.l3{background:#eef0f4;color:#374151}
.big{font-size:20px;font-weight:600}.note{color:#6b7280;font-size:12px}
@media print{main{padding:0}h2{break-after:avoid}table,svg{break-inside:avoid}}
</style></head><body><main>
""");
        sb.Append("<h1>Report di taratura impianto audio</h1>");
        sb.Append($"<div class='meta'>{E(ExportService.Title(p))}</div><div class='grid'>");
        Row(sb, "Data", DateTime.Now.ToString("dd/MM/yyyy HH:mm", It));
        Row(sb, "Tecnico", p.Technician);
        Row(sb, "Cliente", p.Client);
        Row(sb, "Sala / zona", p.Room);
        Row(sb, "DSP", prof.Name + (string.IsNullOrWhiteSpace(p.OutputChannelLabel) ? "" : " – " + p.OutputChannelLabel));
        Row(sb, "Microfono", string.IsNullOrWhiteSpace(p.CalibrationName) ? "senza file di calibrazione" : "calibrato (" + p.CalibrationName + ")");
        sb.Append("</div>");

        // Risultato
        sb.Append("<h2>Risposta in frequenza</h2>");
        sb.Append($"<p>Scostamento medio dal target nella zona corretta: <span class='big'>{d.RmsBefore.ToString("0.0", It)} dB</span> prima, " +
                  $"<span class='big'>{d.RmsAfter.ToString("0.0", It)} dB</span> con l'equalizzazione.</p>");
        sb.Append(Chart([
            (d.Measured, "#dc2626", 2.0, false),
            (d.Target, "#6b7280", 1.5, true),
            (d.Eq, "#2563eb", 2.0, false),
            (d.Result, "#111827", 2.0, false),
        ], p.Settings.FMin, p.Settings.FMax, 20, 20000));
        sb.Append("<div class='lg'><span><i style='background:#dc2626'></i>Misura (media delle posizioni)</span><span><i style='background:#6b7280'></i>Target</span>" +
                  "<span><i style='background:#2563eb'></i>Correzione EQ</span><span><i style='background:#111827'></i>Risultato previsto</span></div>");

        // Filtri
        sb.Append("<h2>Filtri impostati</h2>");
        sb.Append($"<p class='note'>{E(prof.Instructions)}</p>");
        if (p.Filters.Count == 0) sb.Append("<p>Nessun filtro necessario entro i limiti impostati.</p>");
        else
        {
            sb.Append("<table><tr><th>Banda</th><th>Tipo</th><th>Frequenza</th><th>Guadagno</th><th>Q</th><th>Perché</th></tr>");
            foreach (var f in p.Filters)
                sb.Append($"<tr><td>{f.Band}</td><td>{E(f.TypeName)}</td><td class='n'>{E(f.FreqText)}</td><td class='n'>{E(f.GainText)}</td><td class='n'>{E(f.QText)}</td><td>{E(f.Explanation)}</td></tr>");
            sb.Append("</table>");
        }

        // Sub
        if (p.HasSub)
        {
            sb.Append("<h2>Allineamento casse e subwoofer</h2>");
            if (p.Alignment == null) sb.Append("<p>Non eseguito.</p>");
            else
            {
                var a = p.Alignment;
                sb.Append($"<p>{E(a.Text)}</p>");
                sb.Append(Chart([
                    (a.SumNow, "#9ca3af", 2.0, true),
                    (a.SumBest, "#111827", 2.0, false),
                    (a.GridTop, "#2563eb", 1.2, false),
                    (a.GridSub, "#d97706", 1.2, false),
                ], a.CrossoverHz / 2, a.CrossoverHz * 2, 20, 1000));
                sb.Append("<div class='lg'><span><i style='background:#9ca3af'></i>Somma prima</span><span><i style='background:#111827'></i>Somma dopo</span>" +
                          "<span><i style='background:#2563eb'></i>Casse</span><span><i style='background:#d97706'></i>Sub</span></div>");
            }
        }

        // Diagnosi
        sb.Append("<h2>Osservazioni</h2>");
        foreach (var item in d.Diagnosis) sb.Append($"<div class='d l{item.Level}'>{E(item.Text)}</div>");

        // Riverbero
        if (d.Rt60.Any(double.IsFinite))
        {
            sb.Append("<h2>Tempo di riverbero (RT60)</h2><table><tr>");
            foreach (var b in Analysis.RtBands) sb.Append($"<th>{(b < 1000 ? b + " Hz" : b / 1000 + " kHz")}</th>");
            sb.Append("</tr><tr>");
            foreach (var v in d.Rt60) sb.Append($"<td>{(double.IsFinite(v) ? v.ToString("0.00", It) + " s" : "—")}</td>");
            sb.Append("</tr></table><p class='note'>Media delle posizioni misurate. Per sale riunioni si cerca in genere un valore sotto 0,6–0,8 s.</p>");
        }

        // Misure
        sb.Append("<h2>Misure utilizzate</h2><table><tr><th>Posizione</th><th>Data</th><th>Qualità</th></tr>");
        foreach (var m in p.Measurements.Where(m => m.IsActive))
            sb.Append($"<tr><td>{E(m.Name)}</td><td>{m.Date.ToString("dd/MM/yyyy HH:mm", It)}</td><td>{E(m.QualityText)}</td></tr>");
        sb.Append("</table>");

        if (!string.IsNullOrWhiteSpace(p.Notes)) sb.Append($"<h2>Note</h2><p>{E(p.Notes).Replace("\n", "<br>")}</p>");
        sb.Append("<p class='note' style='margin-top:32px'>Generato con EQ Impianto. Valori calcolati per DSP a 48 kHz.</p>");
        sb.Append("</main></body></html>");
        return sb.ToString();
    }

    private static void Row(StringBuilder sb, string k, string v)
    {
        if (!string.IsNullOrWhiteSpace(v)) sb.Append($"<div><b>{E(k)}</b>{E(v)}</div>");
    }

    /// <summary>Grafico SVG con asse delle frequenze logaritmico.</summary>
    private static string Chart(IReadOnlyList<(double[] V, string Color, double W, bool Dash)> series, double shadeLo, double shadeHi, double fLo, double fHi)
    {
        const double width = 800, height = 300, pl = 40, pr = 10, pt = 10, pb = 26;
        double pw = width - pl - pr, ph = height - pt - pb;
        double lo = double.PositiveInfinity, hi = double.NegativeInfinity;
        foreach (var s in series)
            for (var i = 0; i < s.V.Length && i < FreqGrid.Count; i++)
            {
                var f = FreqGrid.F[i];
                if (f < fLo || f > fHi || !double.IsFinite(s.V[i])) continue;
                lo = Math.Min(lo, s.V[i]);
                hi = Math.Max(hi, s.V[i]);
            }
        if (!double.IsFinite(lo)) { lo = -20; hi = 10; }
        lo = Math.Floor((lo - 3) / 5) * 5;
        hi = Math.Ceiling((hi + 3) / 5) * 5;
        if (hi - lo < 30) { var c = (hi + lo) / 2; lo = Math.Floor((c - 15) / 5) * 5; hi = lo + 30; }

        double X(double f) => pl + Math.Log(f / fLo) / Math.Log(fHi / fLo) * pw;
        double Y(double v) => pt + (hi - v) / (hi - lo) * ph;
        string N(double v) => v.ToString("0.0", Inv);

        var sb = new StringBuilder($"<svg viewBox='0 0 {width} {height}' width='100%' style='display:block;margin-top:8px' font-family='Segoe UI,sans-serif' font-size='11'>");
        var s0 = Math.Max(fLo, shadeLo);
        var s1 = Math.Min(fHi, shadeHi);
        if (s1 > s0) sb.Append($"<rect x='{N(X(s0))}' y='{pt}' width='{N(X(s1) - X(s0))}' height='{ph}' fill='#eef2f8'/>");
        foreach (var f in new double[] { 20, 50, 100, 200, 500, 1000, 2000, 5000, 10000, 20000 })
        {
            if (f < fLo || f > fHi) continue;
            sb.Append($"<line x1='{N(X(f))}' x2='{N(X(f))}' y1='{pt}' y2='{pt + ph}' stroke='#e3e6ec'/>");
            sb.Append($"<text x='{N(X(f))}' y='{height - 8}' text-anchor='middle' fill='#6b7280'>{(f >= 1000 ? f / 1000 + "k" : f.ToString(Inv))}</text>");
        }
        var step = hi - lo > 40 ? 10 : 5;
        for (var v = lo; v <= hi; v += step)
        {
            sb.Append($"<line x1='{pl}' x2='{pl + pw}' y1='{N(Y(v))}' y2='{N(Y(v))}' stroke='#e3e6ec'/>");
            sb.Append($"<text x='{pl - 6}' y='{N(Y(v) + 4)}' text-anchor='end' fill='#6b7280'>{v.ToString(Inv)}</text>");
        }
        foreach (var s in series)
        {
            var path = new StringBuilder();
            var on = false;
            for (var i = 0; i < s.V.Length && i < FreqGrid.Count; i++)
            {
                var f = FreqGrid.F[i];
                if (f < fLo || f > fHi || !double.IsFinite(s.V[i])) { on = false; continue; }
                var y = Math.Clamp(Y(s.V[i]), pt, pt + ph);
                path.Append(on ? " L" : " M").Append(N(X(f))).Append(',').Append(N(y));
                on = true;
            }
            if (path.Length == 0) continue;
            sb.Append($"<path d='{path}' fill='none' stroke='{s.Color}' stroke-width='{N(s.W)}'{(s.Dash ? " stroke-dasharray='6 4'" : "")}/>");
        }
        sb.Append("</svg>");
        return sb.ToString();
    }
}
