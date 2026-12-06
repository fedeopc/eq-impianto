namespace EqImpianto.Models;

public enum DspKind { QSys, Bose, KArray }

/// <summary>Dove verranno inseriti i filtri, con i limiti di quel DSP.</summary>
public sealed class DspProfile
{
    public DspKind Kind { get; init; }
    public string Name { get; init; } = "";
    public int DefaultBands { get; init; }
    public bool AllowShelves { get; init; }
    public string Instructions { get; init; } = "";
    public string Checklist { get; init; } = "";

    public override string ToString() => Name;

    public static IReadOnlyList<DspProfile> All { get; } =
    [
        new()
        {
            Kind = DspKind.KArray,
            Name = "K-array Kommander",
            DefaultBands = 8,
            AllowShelves = true,
            Instructions = "K-framework3 o web app del Kommander → Output EQ del canale (8 bande). Per ogni banda scegli il tipo (Peaking, Low-Shelf, High-Shelf) e imposta frequenza, guadagno e Q.",
            Checklist = "Sull'amplificatore è caricato il preset corretto per le casse collegate",
        },
        new()
        {
            Kind = DspKind.QSys,
            Name = "QSC Q-SYS",
            DefaultBands = 8,
            AllowShelves = false,
            Instructions = "Q-SYS Designer → componente Parametric Equalizer sul percorso dell'impianto. Per ogni banda imposta frequenza, guadagno e Q (o la larghezza in ottave, se il campo la chiede così).",
            Checklist = "Il crossover e i limiter dell'impianto sono già impostati",
        },
        new()
        {
            Kind = DspKind.Bose,
            Name = "Bose ControlSpace",
            DefaultBands = 8,
            AllowShelves = false,
            Instructions = "ControlSpace Designer → blocco PEQ sull'uscita dell'impianto. Per ogni banda imposta frequenza, guadagno e Q (o la larghezza in ottave, se il campo la chiede così).",
            Checklist = "Il crossover e i limiter dell'impianto sono già impostati",
        },
    ];

    public static DspProfile Get(DspKind kind) => All.First(p => p.Kind == kind);
}
