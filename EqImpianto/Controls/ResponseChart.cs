using System.Globalization;
using System.Windows;
using System.Windows.Media;
using EqImpianto.Dsp;

namespace EqImpianto.Controls;

/// <summary>Una curva sulla griglia di frequenze; il colore è il nome di un pennello del tema.</summary>
public sealed record ChartSeries(double[] Values, string BrushKey, double Thickness = 2, bool Dashed = false, double Opacity = 1);

/// <summary>Grafico della risposta in frequenza (asse logaritmico), disegnato direttamente.</summary>
public sealed class ResponseChart : FrameworkElement
{
    public static readonly DependencyProperty SeriesProperty = DependencyProperty.Register(
        nameof(Series), typeof(IReadOnlyList<ChartSeries>), typeof(ResponseChart),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty ShadeFromProperty = DependencyProperty.Register(
        nameof(ShadeFrom), typeof(double), typeof(ResponseChart),
        new FrameworkPropertyMetadata(double.NaN, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty ShadeToProperty = DependencyProperty.Register(
        nameof(ShadeTo), typeof(double), typeof(ResponseChart),
        new FrameworkPropertyMetadata(double.NaN, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty FLoProperty = DependencyProperty.Register(
        nameof(FLo), typeof(double), typeof(ResponseChart),
        new FrameworkPropertyMetadata(20.0, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty FHiProperty = DependencyProperty.Register(
        nameof(FHi), typeof(double), typeof(ResponseChart),
        new FrameworkPropertyMetadata(20000.0, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty EmptyTextProperty = DependencyProperty.Register(
        nameof(EmptyText), typeof(string), typeof(ResponseChart),
        new FrameworkPropertyMetadata("Nessuna misura", FrameworkPropertyMetadataOptions.AffectsRender));

    public IReadOnlyList<ChartSeries>? Series { get => (IReadOnlyList<ChartSeries>?)GetValue(SeriesProperty); set => SetValue(SeriesProperty, value); }
    public double ShadeFrom { get => (double)GetValue(ShadeFromProperty); set => SetValue(ShadeFromProperty, value); }
    public double ShadeTo { get => (double)GetValue(ShadeToProperty); set => SetValue(ShadeToProperty, value); }
    public double FLo { get => (double)GetValue(FLoProperty); set => SetValue(FLoProperty, value); }
    public double FHi { get => (double)GetValue(FHiProperty); set => SetValue(FHiProperty, value); }
    public string EmptyText { get => (string)GetValue(EmptyTextProperty); set => SetValue(EmptyTextProperty, value); }

    private Brush B(string key) => TryFindResource(key) as Brush ?? Brushes.Gray;

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight;
        if (w < 50 || h < 50) return;
        const double pl = 42, pr = 12, pt = 10, pb = 26;
        double pw = w - pl - pr, ph = h - pt - pb;
        double fLo = FLo, fHi = FHi;
        var dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        var typeface = new Typeface("Segoe UI");
        var muted = B("MutedBrush");
        var grid = new Pen(B("LineBrush"), 1);
        grid.Freeze();

        // Area trasparente per ricevere il mouse e dare dimensione al disegno
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, w, h));

        var series = Series ?? Array.Empty<ChartSeries>();
        double lo = double.PositiveInfinity, hi = double.NegativeInfinity;
        foreach (var s in series)
            for (var i = 0; i < s.Values.Length && i < FreqGrid.Count; i++)
            {
                var f = FreqGrid.F[i];
                if (f < fLo || f > fHi || !double.IsFinite(s.Values[i])) continue;
                lo = Math.Min(lo, s.Values[i]);
                hi = Math.Max(hi, s.Values[i]);
            }
        var empty = !double.IsFinite(lo);
        if (empty) { lo = -20; hi = 10; }
        lo = Math.Floor((lo - 3) / 5) * 5;
        hi = Math.Ceiling((hi + 3) / 5) * 5;
        if (hi - lo < 30) { var c = (hi + lo) / 2; lo = Math.Floor((c - 15) / 5) * 5; hi = lo + 30; }

        double X(double f) => pl + Math.Log(f / fLo) / Math.Log(fHi / fLo) * pw;
        double Y(double v) => pt + (hi - v) / (hi - lo) * ph;

        if (double.IsFinite(ShadeFrom) && double.IsFinite(ShadeTo))
        {
            var a = X(Math.Max(fLo, ShadeFrom));
            var b = X(Math.Min(fHi, ShadeTo));
            if (b > a) dc.DrawRectangle(B("ChartRange"), null, new Rect(a, pt, b - a, ph));
        }

        void Text(string t, double x, double y, TextAlignment align)
        {
            var ft = new FormattedText(t, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, typeface, 11, muted, dpi);
            var dx = align == TextAlignment.Center ? -ft.Width / 2 : align == TextAlignment.Right ? -ft.Width : 0;
            dc.DrawText(ft, new Point(x + dx, y - ft.Height / 2));
        }

        var ticks = pw < 420
            ? new double[] { 20, 100, 1000, 10000 }
            : new double[] { 20, 50, 100, 200, 500, 1000, 2000, 5000, 10000, 20000 };
        foreach (var f in ticks)
        {
            if (f < fLo || f > fHi) continue;
            var x = Math.Round(X(f)) + 0.5;
            dc.DrawLine(grid, new Point(x, pt), new Point(x, pt + ph));
            Text(f >= 1000 ? (f / 1000) + "k" : f.ToString(CultureInfo.InvariantCulture), Math.Clamp(x, pl + 8, w - 14), h - 11, TextAlignment.Center);
        }
        var step = hi - lo > 40 ? 10 : 5;
        for (var v = lo; v <= hi + 0.01; v += step)
        {
            var y = Math.Round(Y(v)) + 0.5;
            dc.DrawLine(grid, new Point(pl, y), new Point(pl + pw, y));
            Text(v.ToString("0", CultureInfo.InvariantCulture), pl - 6, y, TextAlignment.Right);
        }

        if (empty)
        {
            Text(EmptyText, pl + pw / 2, pt + ph / 2, TextAlignment.Center);
            return;
        }

        dc.PushClip(new RectangleGeometry(new Rect(pl, pt, pw, ph)));
        foreach (var s in series)
        {
            var geo = new StreamGeometry();
            using (var ctx = geo.Open())
            {
                var on = false;
                for (var i = 0; i < s.Values.Length && i < FreqGrid.Count; i++)
                {
                    var f = FreqGrid.F[i];
                    var v = s.Values[i];
                    if (f < fLo || f > fHi || !double.IsFinite(v)) { on = false; continue; }
                    var p = new Point(X(f), Math.Clamp(Y(v), pt - 2, pt + ph + 2));
                    if (on) ctx.LineTo(p, true, false);
                    else ctx.BeginFigure(p, false, false);
                    on = true;
                }
            }
            geo.Freeze();
            var pen = new Pen(B(s.BrushKey), s.Thickness) { LineJoin = PenLineJoin.Round };
            if (s.Dashed) pen.DashStyle = new DashStyle(new[] { 4.0, 3.0 }, 0);
            pen.Freeze();
            dc.PushOpacity(s.Opacity);
            dc.DrawGeometry(null, pen, geo);
            dc.Pop();
        }
        dc.Pop();
    }
}
