using System.Text.Json.Serialization;
using EqImpianto.Mvvm;

namespace EqImpianto.Models;

/// <summary>Una misura in una posizione del microfono (risposta sulla griglia logaritmica).</summary>
public sealed class Measurement : ObservableObject
{
    private string _name = "";
    private bool _isActive = true;

    public string Name { get => _name; set => Set(ref _name, value); }
    public bool IsActive { get => _isActive; set => Set(ref _isActive, value); }
    public DateTime Date { get; set; } = DateTime.Now;
    public double[] Db { get; set; } = [];
    /// <summary>Misura fatta col microfono: va applicata la calibrazione.</summary>
    public bool NeedsCalibration { get; set; }
    public bool IsDemo { get; set; }
    public double PeakDbfs { get; set; } = double.NaN;
    public double InrDb { get; set; } = double.NaN;
    public double[] Rt60 { get; set; } = [];

    /// <summary>0 = buona, 1 = attenzione, 2 = da rifare, 3 = neutro.</summary>
    [JsonIgnore]
    public int Level
    {
        get
        {
            if (IsDemo || double.IsNaN(InrDb)) return 3;
            if (PeakDbfs > -1 || InrDb < 35) return 2;
            return InrDb < 50 ? 1 : 0;
        }
    }

    [JsonIgnore]
    public string QualityText
    {
        get
        {
            if (IsDemo) return "Esempio";
            if (double.IsNaN(InrDb)) return "Importata";
            if (PeakDbfs > -1) return "Clipping: abbassa il livello";
            if (InrDb < 35) return "Segnale debole: alza il volume";
            return InrDb < 50 ? "Rumore un po' alto" : "Buona";
        }
    }

    [JsonIgnore]
    public string Detail => IsDemo || double.IsNaN(InrDb)
        ? Date.ToString("dd/MM HH:mm")
        : $"{Date:dd/MM HH:mm} · picco {PeakDbfs:0} dBFS · rapporto segnale/rumore {InrDb:0} dB";
}
