using System.Text.Json;
using System.Text.Json.Serialization;
using WHDM.Models;

namespace WHDM.Core;

/// <summary>Reads and writes settings and the download list in %APPDATA%\fezcode\WHDM.</summary>
public static class Store
{
    public static readonly string DataDir = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "fezcode", "WHDM");

    public static readonly string ToolsDir = Path.Combine(DataDir, "tools");
    static readonly string SettingsFile = Path.Combine(DataDir, "settings.json");
    static readonly string DownloadsFile = Path.Combine(DataDir, "downloads.json");

    static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    public static AppSettings LoadSettings() => Load<AppSettings>(SettingsFile) ?? new AppSettings();
    public static void SaveSettings(AppSettings s) => Save(SettingsFile, s);

    public static List<DownloadItem> LoadDownloads() => Load<List<DownloadItem>>(DownloadsFile) ?? new();

    public static void SaveDownloads(IEnumerable<DownloadItem> items)
    {
        // Snapshot under each item's lock so segment lists are not mutated mid-serialization.
        var list = items.ToList();
        string json;
        var locks = new List<object>();
        try
        {
            foreach (var i in list) { Monitor.Enter(i.Sync); locks.Add(i.Sync); }
            json = JsonSerializer.Serialize(list, Options);
        }
        finally
        {
            foreach (var l in locks) Monitor.Exit(l);
        }
        WriteAtomic(DownloadsFile, json);
    }

    static T? Load<T>(string file) where T : class
    {
        try
        {
            if (!File.Exists(file)) return null;
            return JsonSerializer.Deserialize<T>(File.ReadAllText(file), Options);
        }
        catch
        {
            return null;
        }
    }

    static void Save<T>(string file, T value) => WriteAtomic(file, JsonSerializer.Serialize(value, Options));

    static void WriteAtomic(string file, string content)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        var tmp = file + ".tmp";
        File.WriteAllText(tmp, content);
        File.Move(tmp, file, true);
    }
}
