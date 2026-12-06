using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Unicode;
using EqImpianto.Models;

namespace EqImpianto.Services;

/// <summary>
/// Cartella dei dati: accanto all'eseguibile (app portatile). Se non è scrivibile
/// si usa %AppData%\EqImpianto.
/// </summary>
public static class DataPaths
{
    public static string Folder { get; } = Resolve();

    private static string Resolve()
    {
        var exeDir = AppContext.BaseDirectory;
        try
        {
            var test = Path.Combine(exeDir, ".write-test");
            File.WriteAllText(test, "");
            File.Delete(test);
            return exeDir;
        }
        catch
        {
            var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "EqImpianto");
            Directory.CreateDirectory(dir);
            return dir;
        }
    }

    /// <summary>Cartella predefinita per progetti e report: Documenti\EQ Impianto.</summary>
    public static string Documents
    {
        get
        {
            var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "EQ Impianto");
            Directory.CreateDirectory(dir);
            return dir;
        }
    }
}

internal static class JsonFile
{
    public static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.Create(UnicodeRanges.All),
        // Le misure possono contenere NaN (frequenze fuori dalla misura)
        NumberHandling = JsonNumberHandling.AllowNamedFloatingPointLiterals,
        Converters = { new JsonStringEnumConverter() },
    };

    public static void WriteAtomic<T>(string path, T value)
    {
        var temp = path + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(value, Options));
        File.Move(temp, path, overwrite: true);
    }

    public static T? Read<T>(string path) => JsonSerializer.Deserialize<T>(File.ReadAllText(path), Options);
}

public sealed class AppSettings
{
    public bool IsDark { get; set; } = true;
    public string InputId { get; set; } = "";
    public string OutputId { get; set; } = "";
    public int InputChannel { get; set; }
    public double WindowLeft { get; set; } = double.NaN;
    public double WindowTop { get; set; } = double.NaN;
    public double WindowWidth { get; set; } = 1240;
    public double WindowHeight { get; set; } = 800;
    public bool Maximized { get; set; }
}

public static class SettingsStore
{
    private static string FilePath => Path.Combine(DataPaths.Folder, "settings.json");

    public static AppSettings Load()
    {
        try { return File.Exists(FilePath) ? JsonFile.Read<AppSettings>(FilePath) ?? new() : new(); }
        catch { return new(); }
    }

    public static void Save(AppSettings s)
    {
        try { JsonFile.WriteAtomic(FilePath, s); } catch { /* non bloccante */ }
    }
}

public static class ProjectStore
{
    public const string Filter = "Progetto EQ Impianto (*.eqp)|*.eqp";

    public static void Save(string path, Project p) => JsonFile.WriteAtomic(path, p);

    public static Project Load(string path) =>
        JsonFile.Read<Project>(path) ?? throw new InvalidDataException("File di progetto non valido.");
}
