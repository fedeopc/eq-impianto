using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.Text;
using System.Windows;
using System.Windows.Input;
using EqImpianto.Audio;
using EqImpianto.Controls;
using EqImpianto.Dsp;
using EqImpianto.Models;
using EqImpianto.Mvvm;
using EqImpianto.Services;
using Microsoft.Win32;

namespace EqImpianto.ViewModels;

public sealed class MainViewModel : ObservableObject, IDisposable
{
    private static readonly CultureInfo It = CultureInfo.GetCultureInfo("it-IT");
    private static readonly int[] SmoothingPoints = [2, 4, 8, 16];
    private static readonly double[] SweepSeconds = [2, 3, 5, 8];
    private static readonly double[] Levels = [-30, -24, -18, -12, -6];
    private static readonly double[] WindowMsOptions = [100, 300, 500];

    private readonly AudioEngine _audio = new();
    private Project _project = new();
    private CancellationTokenSource? _noiseCts;
    private ReportData? _report;
    private DateTime _lastMeter;

    public MainViewModel()
    {
        Settings = SettingsStore.Load();
        _isDark = Settings.IsDark;
        ThemeService.Apply(_isDark);

        Steps =
        [
            new() { Number = "1", Title = "Impianto", Subtitle = "Cliente, sala e DSP" },
            new() { Number = "2", Title = "Audio", Subtitle = "Microfono e uscite" },
            new() { Number = "3", Title = "Subwoofer", Subtitle = "Allineamento con le casse" },
            new() { Number = "4", Title = "Misure", Subtitle = "Posizioni d'ascolto" },
            new() { Number = "5", Title = "Correzione", Subtitle = "Filtri da impostare" },
            new() { Number = "6", Title = "Consegna", Subtitle = "Report e salvataggio" },
        ];

        _audio.LevelChanged += OnLevel;

        NextCommand = new RelayCommand(_ => StepIndex = Math.Min(Steps.Count - 1, StepIndex + 1), _ => StepIndex < Steps.Count - 1);
        BackCommand = new RelayCommand(_ => StepIndex = Math.Max(0, StepIndex - 1), _ => StepIndex > 0);
        ToggleThemeCommand = new RelayCommand(_ => IsDark = !IsDark);
        RefreshDevicesCommand = new RelayCommand(_ => RefreshDevices(), _ => !IsBusy);
        LoadCalibrationCommand = new RelayCommand(_ => LoadCalibration());
        ClearCalibrationCommand = new RelayCommand(_ => SetCalibration("", []), _ => _project.Calibration.Count > 0);
        TestNoiseCommand = new RelayCommand(_ => ToggleNoise(), _ => SelectedOutput != null && (!IsBusy || IsNoisePlaying));
        MeasureCommand = new RelayCommand(_ => Run(MeasureAsync), _ => !IsBusy && CanMeasure);
        AlignCommand = new RelayCommand(_ => Run(AlignAsync), _ => !IsBusy && CanMeasure && HasSub);
        ImportCommand = new RelayCommand(_ => ImportMeasurements(), _ => !IsBusy);
        DemoCommand = new RelayCommand(_ => LoadDemo(), _ => !IsBusy);
        RemoveMeasurementCommand = new RelayCommand(p => { if (p is Measurement m) { Measurements.Remove(m); Recompute(); } }, _ => !IsBusy);
        CopyFiltersCommand = new RelayCommand(_ => CopyFilters());
        ExportTextCommand = new RelayCommand(_ => ExportFile(false));
        ExportCsvCommand = new RelayCommand(_ => ExportFile(true));
        ReportCommand = new RelayCommand(_ => CreateReport(), _ => Measurements.Any(m => m.IsActive));
        SaveProjectCommand = new RelayCommand(_ => SaveProject(false));
        SaveProjectAsCommand = new RelayCommand(_ => SaveProject(true));
        OpenProjectCommand = new RelayCommand(_ => OpenProject(), _ => !IsBusy);
        NewProjectCommand = new RelayCommand(_ => NewProject(), _ => !IsBusy);
        ResetAdvancedCommand = new RelayCommand(_ => ResetAdvanced());

        Measurements.CollectionChanged += (_, e) =>
        {
            if (e.NewItems != null) foreach (Measurement m in e.NewItems) m.PropertyChanged += OnMeasurementChanged;
            if (e.OldItems != null) foreach (Measurement m in e.OldItems) m.PropertyChanged -= OnMeasurementChanged;
            OnPropertyChanged(nameof(HasMeasurements));
            OnPropertyChanged(nameof(NoMeasurements));
            OnPropertyChanged(nameof(MeasureHint));
        };

        Recompute();
    }

    public AppSettings Settings { get; }

    // ===================== Navigazione =====================

    public List<StepItem> Steps { get; }

    private int _stepIndex;
    public int StepIndex
    {
        get => _stepIndex;
        set
        {
            if (!Set(ref _stepIndex, value)) return;
            OnPropertyChanged(nameof(IsLastStep));
            if (value == 4) Recompute();
        }
    }

    public bool IsLastStep => StepIndex == Steps.Count - 1;

    public ICommand NextCommand { get; }
    public ICommand BackCommand { get; }

    // ===================== Tema e stato =====================

    private bool _isDark;
    public bool IsDark
    {
        get => _isDark;
        set
        {
            if (!Set(ref _isDark, value)) return;
            OnPropertyChanged(nameof(IsLight));
            ThemeService.Apply(value);
            Settings.IsDark = value;
            SettingsStore.Save(Settings);
        }
    }

    public bool IsLight => !IsDark;
    public ICommand ToggleThemeCommand { get; }

    private bool _isBusy;
    public bool IsBusy
    {
        get => _isBusy;
        private set
        {
            if (!Set(ref _isBusy, value)) return;
            CommandManager.InvalidateRequerySuggested();
        }
    }

    private string _status = "Pronto.";
    public string StatusText { get => _status; private set => Set(ref _status, value); }

    private string _projectPath = "";
    public string ProjectTitle => ExportService.Title(_project) + (string.IsNullOrEmpty(_projectPath) ? "" : " · " + Path.GetFileName(_projectPath));

    // ===================== 1 · Impianto =====================

    public string Client { get => _project.Client; set { _project.Client = value; OnPropertyChanged(); OnPropertyChanged(nameof(ProjectTitle)); } }
    public string Room { get => _project.Room; set { _project.Room = value; OnPropertyChanged(); OnPropertyChanged(nameof(ProjectTitle)); } }
    public string Technician { get => _project.Technician; set { _project.Technician = value; OnPropertyChanged(); } }
    public string Notes { get => _project.Notes; set { _project.Notes = value; OnPropertyChanged(); } }
    public string OutputChannelLabel { get => _project.OutputChannelLabel; set { _project.OutputChannelLabel = value; OnPropertyChanged(); } }

    public IReadOnlyList<DspProfile> Profiles => DspProfile.All;

    public DspProfile SelectedProfile
    {
        get => DspProfile.Get(_project.Dsp);
        set
        {
            if (value == null || value.Kind == _project.Dsp) return;
            _project.Dsp = value.Kind;
            _project.Bands = value.DefaultBands;
            OnPropertyChanged();
            OnPropertyChanged(nameof(Bands));
            OnPropertyChanged(nameof(ProfileChecklist));
            OnPropertyChanged(nameof(ProfileInstructions));
            OnPropertyChanged(nameof(ShelvesText));
            Recompute();
        }
    }

    public string ProfileChecklist => SelectedProfile.Checklist;
    public string ProfileInstructions => SelectedProfile.Instructions;
    public string ShelvesText => SelectedProfile.AllowShelves
        ? "Questo DSP accetta anche filtri shelving: l'app li usa quando serve una correzione ampia."
        : "L'app userà solo filtri a campana (peaking).";

    public int Bands
    {
        get => _project.Bands;
        set { _project.Bands = Math.Clamp(value, 1, 31); OnPropertyChanged(); Recompute(); }
    }

    public bool HasSub
    {
        get => _project.HasSub;
        set { _project.HasSub = value; OnPropertyChanged(); OnPropertyChanged(nameof(NoSub)); Recompute(); }
    }

    public bool NoSub => !HasSub;

    public double CrossoverHz
    {
        get => _project.CrossoverHz;
        set { _project.CrossoverHz = Math.Clamp(value, 40, 250); OnPropertyChanged(); }
    }

    public bool CheckPreset { get => _project.CheckPreset; set { _project.CheckPreset = value; OnPropertyChanged(); } }
    public bool CheckBypass { get => _project.CheckBypass; set { _project.CheckBypass = value; OnPropertyChanged(); Recompute(); } }
    public bool CheckVolume { get => _project.CheckVolume; set { _project.CheckVolume = value; OnPropertyChanged(); } }

    // ===================== 2 · Audio =====================

    public ObservableCollection<DeviceInfo> Inputs { get; } = [];
    public ObservableCollection<DeviceInfo> Outputs { get; } = [];
    public ObservableCollection<ChannelItem> OutputChannels { get; } = [];

    private DeviceInfo? _selectedInput;
    public DeviceInfo? SelectedInput
    {
        get => _selectedInput;
        set
        {
            if (!Set(ref _selectedInput, value)) return;
            InputChannels = value == null ? new List<string>() : Enumerable.Range(1, value.Channels).Select(i => $"Ingresso {i}").ToList();
            OnPropertyChanged(nameof(InputChannels));
            _inputChannel = Math.Clamp(Settings.InputChannel, 0, Math.Max(0, InputChannels.Count - 1));
            OnPropertyChanged(nameof(InputChannel));
            StartInput();
        }
    }

    public List<string> InputChannels { get; private set; } = [];

    private int _inputChannel;
    public int InputChannel
    {
        get => _inputChannel;
        set
        {
            if (value < 0 || !Set(ref _inputChannel, value)) return;
            Settings.InputChannel = value;
            StartInput();
        }
    }

    private DeviceInfo? _selectedOutput;
    public DeviceInfo? SelectedOutput
    {
        get => _selectedOutput;
        set
        {
            if (!Set(ref _selectedOutput, value)) return;
            OutputChannels.Clear();
            var n = value?.Channels ?? 0;
            for (var i = 0; i < n; i++) OutputChannels.Add(new ChannelItem { Index = i, IsSelected = i < 2 });
            OutputChannelNames = Enumerable.Range(1, n).Select(i => $"Uscita {i}").ToList();
            OnPropertyChanged(nameof(OutputChannelNames));
            TopChannel = 0;
            SubChannel = Math.Min(2, Math.Max(0, n - 1));
            if (value != null) { Settings.OutputId = value.Id; SettingsStore.Save(Settings); }
            OnPropertyChanged(nameof(CanMeasure));
        }
    }

    public List<string> OutputChannelNames { get; private set; } = [];

    private int _topChannel;
    public int TopChannel { get => _topChannel; set => Set(ref _topChannel, Math.Max(0, value)); }

    private int _subChannel;
    public int SubChannel { get => _subChannel; set => Set(ref _subChannel, Math.Max(0, value)); }

    public List<string> SweepOptions { get; } = ["2 secondi", "3 secondi", "5 secondi", "8 secondi"];
    public List<string> LevelOptions { get; } = ["−30 dBFS", "−24 dBFS", "−18 dBFS", "−12 dBFS", "−6 dBFS"];
    public List<string> WindowOptions { get; } = ["100 ms (suono diretto)", "300 ms (consigliato)", "500 ms (sala grande)"];

    private int _sweepIndex = 1;
    public int SweepIndex { get => _sweepIndex; set => Set(ref _sweepIndex, Math.Max(0, value)); }
    private int _levelIndex = 2;
    public int LevelIndex { get => _levelIndex; set => Set(ref _levelIndex, Math.Max(0, value)); }
    private int _windowIndex = 1;
    public int WindowIndex { get => _windowIndex; set => Set(ref _windowIndex, Math.Max(0, value)); }

    public string CalibrationName => _project.Calibration.Count > 0 ? _project.CalibrationName : "Nessun file di calibrazione";

    private double _meterPercent;
    public double MeterPercent { get => _meterPercent; private set => Set(ref _meterPercent, value); }

    private DiagItem _meter = new(3, "Ingresso non attivo");
    public DiagItem Meter { get => _meter; private set => Set(ref _meter, value); }

    private bool _isNoisePlaying;
    public bool IsNoisePlaying
    {
        get => _isNoisePlaying;
        private set { Set(ref _isNoisePlaying, value); OnPropertyChanged(nameof(NoiseButtonText)); }
    }

    public string NoiseButtonText => IsNoisePlaying ? "Ferma rumore rosa" : "Prova livello (rumore rosa)";

    public bool CanMeasure => _audio.InputRunning && SelectedOutput != null && OutputChannels.Any(c => c.IsSelected);

    public ICommand RefreshDevicesCommand { get; }
    public ICommand LoadCalibrationCommand { get; }
    public ICommand ClearCalibrationCommand { get; }
    public ICommand TestNoiseCommand { get; }

    public void Initialize()
    {
        RefreshDevices();
    }

    private void RefreshDevices()
    {
        try
        {
            var ins = AudioEngine.ListDevices(true);
            var outs = AudioEngine.ListDevices(false);
            Inputs.Clear();
            foreach (var d in ins) Inputs.Add(d);
            Outputs.Clear();
            foreach (var d in outs) Outputs.Add(d);
            SelectedInput = Inputs.FirstOrDefault(d => d.Id == Settings.InputId)
                            ?? Inputs.FirstOrDefault(d => d.Name.Contains("UMIK", StringComparison.OrdinalIgnoreCase))
                            ?? Inputs.FirstOrDefault();
            SelectedOutput = Outputs.FirstOrDefault(d => d.Id == Settings.OutputId) ?? Outputs.FirstOrDefault();
            StatusText = $"Trovati {Inputs.Count} ingressi e {Outputs.Count} uscite audio.";
        }
        catch (Exception ex)
        {
            StatusText = "Impossibile leggere i dispositivi audio: " + ex.Message;
        }
    }

    private void StartInput()
    {
        try
        {
            if (SelectedInput == null) { _audio.StopInput(); Meter = new DiagItem(3, "Ingresso non attivo"); return; }
            _audio.StartInput(SelectedInput.Id, InputChannel);
            Settings.InputId = SelectedInput.Id;
            SettingsStore.Save(Settings);
            StatusText = $"Microfono attivo: {SelectedInput.Name} a {_audio.InputSampleRate} Hz.";
        }
        catch (Exception ex)
        {
            Meter = new DiagItem(2, "Errore ingresso");
            StatusText = "Impossibile aprire il microfono: " + ex.Message;
        }
        OnPropertyChanged(nameof(CanMeasure));
    }

    private void OnLevel(double db)
    {
        var now = DateTime.UtcNow;
        if ((now - _lastMeter).TotalMilliseconds < 60) return;
        _lastMeter = now;
        Application.Current?.Dispatcher.BeginInvoke(() =>
        {
            MeterPercent = Math.Clamp((db + 70) / 70 * 100, 0, 100);
            var t = db < -90 ? "—" : db.ToString("0", It) + " dBFS";
            Meter = db switch
            {
                < -70 => new DiagItem(3, $"Nessun segnale ({t})"),
                < -45 => new DiagItem(1, $"Basso ({t})"),
                <= -3 => new DiagItem(0, $"Buono ({t})"),
                _ => new DiagItem(2, $"Troppo alto ({t})"),
            };
        });
    }

    private void LoadCalibration()
    {
        var dlg = new OpenFileDialog { Title = "File di calibrazione del microfono", Filter = "Calibrazione (*.txt;*.cal;*.frd)|*.txt;*.cal;*.frd|Tutti i file|*.*" };
        if (dlg.ShowDialog() != true) return;
        var pts = Calibration.ParsePairs(File.ReadAllText(dlg.FileName));
        if (pts.Count < 5) { StatusText = "File di calibrazione non riconosciuto."; return; }
        SetCalibration(Path.GetFileName(dlg.FileName), pts);
    }

    private void SetCalibration(string name, List<CalPoint> pts)
    {
        _project.CalibrationName = name;
        _project.Calibration = pts;
        OnPropertyChanged(nameof(CalibrationName));
        StatusText = pts.Count > 0 ? $"Calibrazione caricata: {name}." : "Calibrazione rimossa.";
        Recompute();
    }

    private void ToggleNoise()
    {
        if (IsNoisePlaying) { _noiseCts?.Cancel(); return; }
        if (SelectedOutput == null) return;
        var chans = SelectedChannels();
        var level = Levels[LevelIndex];
        var id = SelectedOutput.Id;
        _noiseCts = new CancellationTokenSource();
        var ct = _noiseCts.Token;
        IsNoisePlaying = true;
        StatusText = "Rumore rosa in uscita: regola il volume finché il livello è «Buono».";
        _ = Task.Run(async () =>
        {
            try { await _audio.PlayAsync(id, (fs, ch) => new PinkNoiseProvider(fs, ch, chans, level, 60), ct); }
            catch (Exception ex) { Application.Current?.Dispatcher.BeginInvoke(() => StatusText = "Errore uscita audio: " + ex.Message); }
            finally { Application.Current?.Dispatcher.BeginInvoke(() => IsNoisePlaying = false); }
        });
    }

    private int[] SelectedChannels() => OutputChannels.Where(c => c.IsSelected).Select(c => c.Index).ToArray();

    // ===================== 3 · Subwoofer =====================

    public List<string> AlignModes { get; } =
    [
        "Casse e sub su uscite separate della scheda audio",
        "Una sola uscita: muto le casse e attivo il sub nel DSP durante la pausa",
    ];

    private int _alignMode;
    public int AlignMode { get => _alignMode; set { Set(ref _alignMode, Math.Max(0, value)); OnPropertyChanged(nameof(SeparateOutputs)); } }
    public bool SeparateOutputs => AlignMode == 0;

    private IReadOnlyList<ChartSeries> _alignSeries = [];
    public IReadOnlyList<ChartSeries> AlignSeries { get => _alignSeries; private set => Set(ref _alignSeries, value); }

    private DiagItem? _alignResult;
    public DiagItem? AlignResult { get => _alignResult; private set { Set(ref _alignResult, value); OnPropertyChanged(nameof(HasAlignResult)); } }
    public bool HasAlignResult => AlignResult != null;

    private string _alignPrompt = "";
    public string AlignPrompt { get => _alignPrompt; private set => Set(ref _alignPrompt, value); }

    public double AlignShadeFrom => CrossoverHz / 2;
    public double AlignShadeTo => CrossoverHz * 2;

    public ICommand AlignCommand { get; }

    private async Task AlignAsync()
    {
        StopNoise();
        var output = SelectedOutput!;
        var spec = MakeSpec(output);
        var gap = SeparateOutputs ? 2.5 : 10.0;
        int[] top = SeparateOutputs ? new[] { TopChannel } : SelectedChannels();
        int[] sub = SeparateOutputs ? new[] { SubChannel } : SelectedChannels();
        var segments = new List<(double, int[])> { (0.0, top), (spec.Seconds + gap, sub) };

        using var prompts = new CancellationTokenSource();
        _ = ShowAlignPromptsAsync(spec.Seconds, gap, prompts.Token);
        StatusText = "Allineamento in corso…";
        var (rec, fs) = await _audio.PlayAndRecordAsync(output.Id,
            (rate, ch) => new SweepSequenceProvider(rate, ch, spec.Generate(rate), segments, 2.5), 0.3, CancellationToken.None);
        prompts.Cancel();
        AlignPrompt = "Calcolo…";

        var xo = CrossoverHz;
        var (results, align) = await Task.Run(() =>
        {
            var r = Analysis.Process(rec, fs, spec, [0.0, spec.Seconds + gap], 300);
            return (r, Alignment.Align(r[0].Window, r[1].Window, fs, xo));
        });
        AlignPrompt = "";

        var info = new AlignmentInfo
        {
            DelayMs = align.DelayMs,
            InvertSub = align.InvertSub,
            GainNowDb = align.ScoreNow,
            GainBestDb = align.ScoreBest,
            CrossoverHz = xo,
            GridTop = align.GridTop,
            GridSub = align.GridSub,
            SumNow = align.SumNow,
            SumBest = align.SumBest,
        };
        var gain = align.ScoreBest - align.ScoreNow;
        var level = 0;
        string text;
        if (Math.Abs(align.DelayMs) < 0.1 && !align.InvertSub)
            text = "Casse e sub sono già allineati: nessuna modifica necessaria.";
        else
        {
            var parts = new List<string>();
            if (align.DelayMs > 0) parts.Add($"ritarda il sub di {align.DelayMs.ToString("0.00", It)} ms");
            if (align.DelayMs < 0) parts.Add($"ritarda le casse di {(-align.DelayMs).ToString("0.00", It)} ms");
            if (align.InvertSub) parts.Add("inverti la polarità del sub");
            var action = string.Join(" e ", parts);
            text = char.ToUpper(action[0]) + action[1..] + ". " +
                   (gain < 0.5
                       ? "Il miglioramento è piccolo: la modifica è facoltativa."
                       : $"Nella zona d'incrocio la somma migliora di circa {gain.ToString("0.0", It)} dB.");
        }
        if (align.ScoreIdeal - align.ScoreBest > 3)
        {
            level = 1;
            text += " Anche dopo la correzione la somma non è piena: controlla la frequenza di crossover e la posizione del sub.";
        }
        info.Text = text;
        _project.Alignment = info;
        ShowAlignment(info, level);
        StatusText = "Allineamento completato.";
        Recompute();
        _ = results;
    }

    private async Task ShowAlignPromptsAsync(double sweep, double gap, CancellationToken ct)
    {
        try
        {
            AlignPrompt = "Misura delle casse…";
            await Task.Delay(TimeSpan.FromSeconds(sweep + 0.3), ct);
            if (SeparateOutputs) { AlignPrompt = "Pausa…"; }
            else
            {
                for (var s = (int)gap; s > 0; s--)
                {
                    AlignPrompt = $"ORA: muta le casse e attiva il sub nel DSP ({s} s)";
                    await Task.Delay(1000, ct);
                }
            }
            if (SeparateOutputs) await Task.Delay(TimeSpan.FromSeconds(gap), ct);
            AlignPrompt = "Misura del sub…";
        }
        catch (TaskCanceledException) { }
    }

    private void ShowAlignment(AlignmentInfo? a, int level = 0)
    {
        if (a == null) { AlignSeries = []; AlignResult = null; return; }
        AlignSeries =
        [
            new ChartSeries(a.GridTop, "ChartEq", 1.2, false, 0.8),
            new ChartSeries(a.GridSub, "ChartSub", 1.2, false, 0.8),
            new ChartSeries(a.SumNow, "ChartTarget", 2, true),
            new ChartSeries(a.SumBest, "ChartResult", 2),
        ];
        AlignResult = new DiagItem(level, a.Text);
        OnPropertyChanged(nameof(AlignShadeFrom));
        OnPropertyChanged(nameof(AlignShadeTo));
    }

    // ===================== 4 · Misure =====================

    public ObservableCollection<Measurement> Measurements { get; } = [];
    public bool HasMeasurements => Measurements.Count > 0;
    public bool NoMeasurements => Measurements.Count == 0;

    public string MeasureHint
    {
        get
        {
            var n = Measurements.Count(m => !m.IsDemo) + 1;
            return n switch
            {
                1 => "Posizione 1: metti il microfono nel punto d'ascolto principale, all'altezza delle orecchie (seduti o in piedi a seconda dell'uso).",
                <= 3 => $"Posizione {n}: sposta il microfono di almeno 50 cm, sempre nella zona dove sta il pubblico.",
                <= 8 => $"Posizione {n}: ancora qualche punto della zona d'ascolto, anche ai lati.",
                _ => "Hai già abbastanza posizioni: puoi passare alla correzione.",
            };
        }
    }

    public ICommand MeasureCommand { get; }
    public ICommand ImportCommand { get; }
    public ICommand DemoCommand { get; }
    public ICommand RemoveMeasurementCommand { get; }

    private SweepSpec MakeSpec(DeviceInfo output)
    {
        var fsIn = _audio.InputSampleRate;
        return new SweepSpec(15, Math.Min(20000, 0.45 * Math.Min(fsIn, output.SampleRate)), SweepSeconds[SweepIndex], Levels[LevelIndex]);
    }

    private async Task MeasureAsync()
    {
        StopNoise();
        var output = SelectedOutput!;
        var spec = MakeSpec(output);
        var chans = SelectedChannels();
        var windowMs = WindowMsOptions[WindowIndex];
        StatusText = "Sweep in corso: silenzio in sala…";

        var (rec, fs) = await _audio.PlayAndRecordAsync(output.Id,
            (rate, ch) => new SweepSequenceProvider(rate, ch, spec.Generate(rate), [(0.0, chans)], 2.5), 0.3, CancellationToken.None);
        StatusText = "Calcolo…";
        var r = (await Task.Run(() => Analysis.Process(rec, fs, spec, [0.0], windowMs)))[0];

        var m = new Measurement
        {
            Name = $"Posizione {Measurements.Count(x => !x.IsDemo) + 1}",
            Db = r.Grid,
            NeedsCalibration = true,
            PeakDbfs = r.PeakDbfs,
            InrDb = r.InrDb,
            Rt60 = r.Rt60,
        };
        Measurements.Add(m);
        Recompute();
        StatusText = m.Level switch
        {
            2 => $"Misura aggiunta ma da rifare: {m.QualityText.ToLowerInvariant()}.",
            1 => "Misura aggiunta. Il rumore di fondo è un po' alto: se puoi, alza il volume dell'impianto.",
            _ => "Misura aggiunta. " + MeasureHint,
        };
    }

    private void ImportMeasurements()
    {
        var dlg = new OpenFileDialog { Title = "Importa misure (testo frequenza / dB, es. export di REW)", Filter = "Misure (*.txt;*.frd;*.csv)|*.txt;*.frd;*.csv|Tutti i file|*.*", Multiselect = true };
        if (dlg.ShowDialog() != true) return;
        var added = 0;
        foreach (var file in dlg.FileNames)
        {
            var pts = Calibration.ParsePairs(File.ReadAllText(file));
            if (pts.Count < 5) continue;
            Measurements.Add(new Measurement { Name = Path.GetFileNameWithoutExtension(file), Db = Calibration.ToGrid(pts, false) });
            added++;
        }
        StatusText = $"Importate {added} misure.";
        Recompute();
    }

    private void LoadDemo()
    {
        foreach (var m in Measurements.Where(m => m.IsDemo).ToList()) Measurements.Remove(m);
        foreach (var m in DemoData.Create()) Measurements.Add(m);
        StatusText = "Caricate 3 misure di esempio.";
        Recompute();
    }

    private void OnMeasurementChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(Measurement.IsActive)) Recompute();
    }

    // ===================== 5 · Correzione =====================

    public ObservableCollection<EqFilter> Filters { get; } = [];
    public ObservableCollection<DiagItem> Diagnosis { get; } = [];

    private IReadOnlyList<ChartSeries> _series = [];
    public IReadOnlyList<ChartSeries> Series { get => _series; private set => Set(ref _series, value); }

    private string _stats = "";
    public string StatsText { get => _stats; private set => Set(ref _stats, value); }

    public List<string> SmoothingOptions { get; } = ["1/24 di ottava", "1/12 di ottava", "1/6 di ottava", "1/3 di ottava"];

    public int SmoothingIndex
    {
        get => Math.Max(0, Array.IndexOf(SmoothingPoints, _project.Settings.SmoothingPoints));
        set { _project.Settings.SmoothingPoints = SmoothingPoints[Math.Clamp(value, 0, 3)]; OnPropertyChanged(); Recompute(); }
    }

    public double FMin { get => _project.Settings.FMin; set { _project.Settings.FMin = Math.Clamp(value, 20, FMax / 2); OnPropertyChanged(); Recompute(); } }
    public double FMax { get => _project.Settings.FMax; set { _project.Settings.FMax = Math.Clamp(value, FMin * 2, 20000); OnPropertyChanged(); Recompute(); } }
    public double MaxCut { get => _project.Settings.MaxCut; set { _project.Settings.MaxCut = Math.Clamp(value, 0, 24); OnPropertyChanged(); Recompute(); } }
    public double MaxBoost { get => _project.Settings.MaxBoost; set { _project.Settings.MaxBoost = Math.Clamp(value, 0, 12); OnPropertyChanged(); Recompute(); } }
    public double QMax { get => _project.Settings.QMax; set { _project.Settings.QMax = Math.Clamp(value, 0.5, 20); OnPropertyChanged(); Recompute(); } }
    public double Tilt { get => _project.Settings.Tilt; set { _project.Settings.Tilt = Math.Round(value * 2) / 2; OnPropertyChanged(); OnPropertyChanged(nameof(TiltText)); Recompute(); } }
    public double Bass { get => _project.Settings.Bass; set { _project.Settings.Bass = Math.Round(value * 2) / 2; OnPropertyChanged(); OnPropertyChanged(nameof(BassText)); Recompute(); } }
    public string TiltText => (Tilt > 0 ? "+" : "") + Tilt.ToString("0.0", It) + " dB";
    public string BassText => "+" + Bass.ToString("0.0", It) + " dB";

    private bool _showAdvanced;
    public bool ShowAdvanced { get => _showAdvanced; set => Set(ref _showAdvanced, value); }

    public ICommand CopyFiltersCommand { get; }
    public ICommand ExportTextCommand { get; }
    public ICommand ExportCsvCommand { get; }
    public ICommand ResetAdvancedCommand { get; }

    private void ResetAdvanced()
    {
        _project.Settings = new EqSettings();
        foreach (var p in new[] { nameof(FMin), nameof(FMax), nameof(MaxCut), nameof(MaxBoost), nameof(QMax), nameof(Tilt), nameof(Bass), nameof(TiltText), nameof(BassText), nameof(SmoothingIndex) })
            OnPropertyChanged(p);
        Recompute();
    }

    private void Recompute()
    {
        var act = Measurements.Where(m => m.IsActive && m.Db.Length == FreqGrid.Count).ToList();
        Filters.Clear();
        Diagnosis.Clear();
        _project.Filters = [];

        if (act.Count == 0)
        {
            Series = [];
            StatsText = "";
            _report = null;
            Diagnosis.Add(new DiagItem(3, "Nessuna misura attiva: fai almeno 3 misure nel passo «Misure» (oppure carica l'esempio)."));
            return;
        }

        var n = FreqGrid.Count;
        var s = _project.Settings;
        var cal = _project.Calibration.Count > 0 ? Calibration.ToGrid(_project.Calibration, true) : null;
        int lo = FreqGrid.IndexOf(200), hi = FreqGrid.IndexOf(2000);

        // Ogni misura viene normalizzata sulla zona 200 Hz - 2 kHz, poi media in potenza
        var ind = act.Select(m =>
        {
            var d = new double[n];
            for (var i = 0; i < n; i++) d[i] = m.Db[i] - (m.NeedsCalibration && cal != null ? cal[i] : 0);
            double sum = 0;
            var c = 0;
            for (var i = lo; i < hi; i++) if (double.IsFinite(d[i])) { sum += d[i]; c++; }
            var off = c > 0 ? sum / c : 0;
            for (var i = 0; i < n; i++) d[i] -= off;
            return d;
        }).ToList();

        var avg = new double[n];
        for (var i = 0; i < n; i++)
        {
            double sum = 0;
            var c = 0;
            foreach (var d in ind) if (double.IsFinite(d[i])) { sum += Math.Pow(10, d[i] / 10); c++; }
            avg[i] = c > 0 ? 10 * Math.Log10(sum / c) : double.NaN;
        }

        var measured = FreqGrid.Smooth(avg, s.SmoothingPoints);
        var target = FreqGrid.F.Select(f => s.Tilt * Math.Log2(f / 20) / Math.Log2(1000) + s.Bass / (1 + Math.Pow(f / 100, 2))).ToArray();
        var range = Enumerable.Range(0, n).Where(i => FreqGrid.F[i] >= s.FMin && FreqGrid.F[i] <= s.FMax && double.IsFinite(measured[i])).ToArray();
        var offset = range.Length > 0 ? range.Average(i => measured[i] - target[i]) : 0;
        for (var i = 0; i < n; i++) target[i] += offset;
        var err = range.Select(i => measured[i] - target[i]).ToArray();

        var prof = SelectedProfile;
        var fl = range.Length > 8
            ? EqOptimizer.Optimize(range.Select(i => FreqGrid.F[i]).ToArray(), err, new OptimizerLimits
            {
                FMin = s.FMin, FMax = s.FMax, MaxCut = s.MaxCut, MaxBoost = s.MaxBoost, QMax = s.QMax,
                Bands = _project.Bands, AllowShelves = prof.AllowShelves,
            })
            : new List<FilterParams>();

        var band = 1;
        foreach (var p in fl)
        {
            var f = new EqFilter
            {
                Band = band++, Type = p.Type, Freq = p.Fc, Gain = Math.Round(p.Gain, 1), Q = Math.Round(p.Q, 2),
                Explanation = EqFilter.Explain(p.Type, p.Fc, p.Gain, p.Q),
            };
            Filters.Add(f);
            _project.Filters.Add(f);
        }

        var eq = FreqGrid.F.Select(f => fl.Sum(p => Biquad.ResponseDb(p.Type, f, p.Fc, p.Gain, p.Q))).ToArray();
        var result = measured.Select((v, i) => v + eq[i]).ToArray();
        double Rms(Func<int, double> g) => range.Length == 0 ? 0 : Math.Sqrt(range.Average(i => Math.Pow(g(i), 2)));
        var before = Rms(i => measured[i] - target[i]);
        var after = Rms(i => result[i] - target[i]);

        var smoothedInd = ind.Select(d => FreqGrid.Smooth(d, s.SmoothingPoints)).ToList();
        var list = new List<ChartSeries>();
        if (act.Count > 1) list.AddRange(smoothedInd.Select(d => new ChartSeries(d, "ChartMeasured", 1, false, 0.22)));
        list.Add(new ChartSeries(target, "ChartTarget", 1.5, true));
        list.Add(new ChartSeries(eq, "ChartEq", 2));
        list.Add(new ChartSeries(measured, "ChartMeasured", 2));
        list.Add(new ChartSeries(result, "ChartResult", 2));
        Series = list;
        StatsText = $"Scostamento dal target: {before.ToString("0.0", It)} dB → {after.ToString("0.0", It)} dB con {fl.Count} {(fl.Count == 1 ? "filtro" : "filtri")} su {_project.Bands} disponibili";

        var rt = Analysis.RtBands.Select((_, b) =>
        {
            var v = act.Where(m => m.Rt60.Length > b && double.IsFinite(m.Rt60[b])).Select(m => m.Rt60[b]).ToList();
            return v.Count > 0 ? v.Average() : double.NaN;
        }).ToArray();

        foreach (var d in BuildDiagnosis(act, smoothedInd, measured, target, range, rt, fl.Count, after)) Diagnosis.Add(d);

        _report = new ReportData
        {
            Measured = measured, Target = target, Eq = eq, Result = result,
            RmsBefore = before, RmsAfter = after, Diagnosis = Diagnosis.ToList(), Rt60 = rt,
        };
    }

    private List<DiagItem> BuildDiagnosis(List<Measurement> act, List<double[]> ind, double[] measured, double[] target, int[] range, double[] rt, int filters, double after)
    {
        var d = new List<DiagItem>();
        var s = _project.Settings;

        var bad = act.Count(m => m.Level == 2);
        if (bad > 0) d.Add(new DiagItem(2, $"{bad} {(bad == 1 ? "misura ha" : "misure hanno")} problemi (clipping o segnale debole): rifalle o escludile."));
        if (act.Count == 1) d.Add(new DiagItem(1, "Hai misurato una sola posizione: aggiungine almeno altre 2 per una correzione affidabile."));
        if (!CheckBypass) d.Add(new DiagItem(1, "Ricorda: le misure vanno fatte con le EQ già presenti nel DSP in bypass (passo «Impianto»)."));
        if (HasSub && _project.Alignment == null) d.Add(new DiagItem(1, "Non hai ancora allineato il sub: conviene farlo prima dell'equalizzazione."));

        // Buchi: se cambiano tra le posizioni sono cancellazioni, non vanno corretti
        var dips = new List<string>();
        var runStart = -1;
        for (var k = 0; k <= range.Length; k++)
        {
            var isDip = false;
            if (k < range.Length)
            {
                var i = range[k];
                var dev = measured[i] - target[i];
                if (act.Count >= 2)
                {
                    var vals = ind.Select(x => x[i]).Where(double.IsFinite).ToList();
                    var mean = vals.Average();
                    var sd = Math.Sqrt(vals.Average(v => (v - mean) * (v - mean)));
                    isDip = dev < -4 && sd > 3;
                }
                else isDip = dev < -6;
            }
            if (isDip && runStart < 0) runStart = k;
            if (!isDip && runStart >= 0)
            {
                var len = k - runStart;
                if (act.Count >= 2 || len < 16)
                    dips.Add(EqFilter.FormatFreq(FreqGrid.F[range[runStart + len / 2]]));
                runStart = -1;
            }
        }
        foreach (var f in dips.Take(3))
            d.Add(new DiagItem(1, act.Count >= 2
                ? $"Buco intorno a {f} che cambia molto tra le posizioni: è una cancellazione, l'EQ non lo sistema. Si migliora spostando casse o sub."
                : $"Buco stretto intorno a {f}: probabile cancellazione, l'app non lo corregge."));

        // Bassi che calano naturalmente all'inizio dell'intervallo
        var first = range.Take(16).Where(i => double.IsFinite(measured[i])).ToList();
        if (first.Count > 0 && first.Average(i => measured[i] - target[i]) < -6)
            d.Add(new DiagItem(3, $"Intorno a {EqFilter.FormatFreq(s.FMin)} l'impianto cala naturalmente: non lo forziamo. Se serve, alza «Correggi da» nelle impostazioni avanzate."));

        // Riverbero
        var mid = new[] { rt[2], rt[3] }.Where(double.IsFinite).ToList();
        if (mid.Count > 0)
        {
            var v = mid.Average();
            var t = v.ToString("0.0", It);
            d.Add(v > 1.2
                ? new DiagItem(2, $"Sala molto riverberante (RT60 ≈ {t} s a 500–1000 Hz): l'EQ migliora il tono ma non la chiarezza del parlato. Servono pannelli fonoassorbenti.")
                : v > 0.8
                    ? new DiagItem(1, $"Riverbero un po' alto (RT60 ≈ {t} s): per il parlato conviene qualche trattamento acustico.")
                    : new DiagItem(0, $"Riverbero nella norma (RT60 ≈ {t} s a 500–1000 Hz)."));
        }

        d.Add(after < 1.5
            ? new DiagItem(0, $"Con {filters} {(filters == 1 ? "filtro" : "filtri")} la risposta resta in media entro {after.ToString("0.0", It)} dB dal target.")
            : new DiagItem(1, "Restano scostamenti dal target: in genere sono buchi o zone che l'EQ non deve forzare. Controlla le osservazioni qui sopra."));
        return d;
    }

    private void CopyFilters()
    {
        try
        {
            Clipboard.SetText(ExportService.FiltersText(_project, Filters.ToList()));
            StatusText = "Filtri copiati negli appunti.";
        }
        catch (Exception ex) { StatusText = "Copia non riuscita: " + ex.Message; }
    }

    private void ExportFile(bool csv)
    {
        var dlg = new SaveFileDialog
        {
            Title = csv ? "Esporta filtri (CSV)" : "Esporta filtri per il DSP",
            Filter = csv ? "CSV (*.csv)|*.csv" : "Testo (*.txt)|*.txt",
            FileName = "Filtri " + ExportService.SafeFileName(ExportService.Title(_project)),
            InitialDirectory = DataPaths.Documents,
        };
        if (dlg.ShowDialog() != true) return;
        File.WriteAllText(dlg.FileName, csv ? ExportService.FiltersCsv(Filters.ToList()) : ExportService.FiltersText(_project, Filters.ToList()), Encoding.UTF8);
        StatusText = "Filtri esportati in " + dlg.FileName;
    }

    // ===================== 6 · Consegna =====================

    public ICommand ReportCommand { get; }
    public ICommand SaveProjectCommand { get; }
    public ICommand SaveProjectAsCommand { get; }
    public ICommand OpenProjectCommand { get; }
    public ICommand NewProjectCommand { get; }

    private void CreateReport()
    {
        Recompute();
        if (_report == null) return;
        _project.Measurements = Measurements.ToList();
        try
        {
            var path = ReportService.SaveAndOpen(_project, _report);
            StatusText = "Report creato: " + path + " — dal browser usa Stampa → Salva come PDF.";
        }
        catch (Exception ex) { StatusText = "Impossibile creare il report: " + ex.Message; }
    }

    private void SaveProject(bool askPath)
    {
        if (askPath || string.IsNullOrEmpty(_projectPath))
        {
            var dlg = new SaveFileDialog
            {
                Title = "Salva progetto",
                Filter = ProjectStore.Filter,
                FileName = ExportService.SafeFileName(ExportService.Title(_project)),
                InitialDirectory = DataPaths.Documents,
            };
            if (dlg.ShowDialog() != true) return;
            _projectPath = dlg.FileName;
        }
        _project.Measurements = Measurements.ToList();
        try
        {
            ProjectStore.Save(_projectPath, _project);
            StatusText = "Progetto salvato.";
            OnPropertyChanged(nameof(ProjectTitle));
        }
        catch (Exception ex) { StatusText = "Salvataggio non riuscito: " + ex.Message; }
    }

    private void OpenProject()
    {
        var dlg = new OpenFileDialog { Title = "Apri progetto", Filter = ProjectStore.Filter, InitialDirectory = DataPaths.Documents };
        if (dlg.ShowDialog() != true) return;
        try
        {
            LoadProject(ProjectStore.Load(dlg.FileName));
            _projectPath = dlg.FileName;
            OnPropertyChanged(nameof(ProjectTitle));
            StatusText = "Progetto aperto.";
        }
        catch (Exception ex) { StatusText = "Impossibile aprire il progetto: " + ex.Message; }
    }

    private void NewProject()
    {
        if (Measurements.Any(m => !m.IsDemo) &&
            MessageBox.Show("Iniziare un nuovo impianto? Le modifiche non salvate andranno perse.", "EQ Impianto",
                MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        _projectPath = "";
        LoadProject(new Project());
        StepIndex = 0;
        StatusText = "Nuovo impianto.";
    }

    private void LoadProject(Project p)
    {
        _project = p;
        Measurements.Clear();
        foreach (var m in p.Measurements) Measurements.Add(m);
        ShowAlignment(p.Alignment);
        // Aggiorna tutti i campi collegati all'interfaccia
        OnPropertyChanged(string.Empty);
        Recompute();
    }

    // ===================== Utilità =====================

    private void StopNoise() => _noiseCts?.Cancel();

    private async void Run(Func<Task> action)
    {
        if (IsBusy) return;
        IsBusy = true;
        try { await action(); }
        catch (Exception ex)
        {
            StatusText = "Errore: " + ex.Message;
            AlignPrompt = "";
        }
        finally { IsBusy = false; }
    }

    public void Dispose()
    {
        _noiseCts?.Cancel();
        _audio.Dispose();
        SettingsStore.Save(Settings);
    }
}
