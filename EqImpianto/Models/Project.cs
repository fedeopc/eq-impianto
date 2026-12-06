namespace EqImpianto.Models;

public sealed class CalPoint
{
    public double F { get; set; }
    public double Db { get; set; }
}

public sealed class EqSettings
{
    public double FMin { get; set; } = 40;
    public double FMax { get; set; } = 10000;
    public double MaxCut { get; set; } = 12;
    public double MaxBoost { get; set; } = 3;
    public double QMax { get; set; } = 10;
    public int SmoothingPoints { get; set; } = 8;
    public double Tilt { get; set; }
    public double Bass { get; set; }
}

public sealed class AlignmentInfo
{
    public double DelayMs { get; set; }
    public bool InvertSub { get; set; }
    public double GainNowDb { get; set; }
    public double GainBestDb { get; set; }
    public double CrossoverHz { get; set; }
    public string Text { get; set; } = "";
    public double[] GridTop { get; set; } = [];
    public double[] GridSub { get; set; } = [];
    public double[] SumNow { get; set; } = [];
    public double[] SumBest { get; set; } = [];
}

/// <summary>Tutto ciò che riguarda un impianto: si salva in un file .eqp (JSON).</summary>
public sealed class Project
{
    public int Version { get; set; } = 1;
    public string Client { get; set; } = "";
    public string Room { get; set; } = "";
    public string Technician { get; set; } = "";
    public string Notes { get; set; } = "";
    public DspKind Dsp { get; set; } = DspKind.KArray;
    public int Bands { get; set; } = 8;
    public string OutputChannelLabel { get; set; } = "";
    public bool HasSub { get; set; }
    public double CrossoverHz { get; set; } = 100;
    public bool CheckPreset { get; set; }
    public bool CheckBypass { get; set; }
    public bool CheckVolume { get; set; }
    public string CalibrationName { get; set; } = "";
    public List<CalPoint> Calibration { get; set; } = [];
    public EqSettings Settings { get; set; } = new();
    public List<Measurement> Measurements { get; set; } = [];
    public List<EqFilter> Filters { get; set; } = [];
    public AlignmentInfo? Alignment { get; set; }
    public DateTime Created { get; set; } = DateTime.Now;
}

/// <summary>Una voce della diagnosi (stesso schema 0/1/2/3 del semaforo).</summary>
public sealed record DiagItem(int Level, string Text);

public sealed class StepItem
{
    public string Title { get; init; } = "";
    public string Subtitle { get; init; } = "";
    public string Number { get; init; } = "";
}

public sealed class ChannelItem : Mvvm.ObservableObject
{
    private bool _isSelected;
    public int Index { get; init; }
    public string Name => $"Uscita {Index + 1}";
    public bool IsSelected { get => _isSelected; set => Set(ref _isSelected, value); }
}
