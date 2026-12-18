using System.Text.Json;
using System.Text.Json.Nodes;

namespace Mico.Core;

/// <summary>
/// Saved settings: the native counterpart of the page's localStorage. Same keys as the browser
/// version (mico.keys, mico.scale, mico.tab, mico.settings, ...), values stored as JSON in
/// Profile/settings.json. Written at once on every Set.
/// </summary>
public static class Store
{
    static readonly object gate = new();
    static JsonObject? data;
    static string FilePath => Path.Combine(Paths.Profile, "settings.json");

    static JsonObject Data
    {
        get
        {
            if (data != null) return data;
            try { data = JsonNode.Parse(File.ReadAllText(FilePath)) as JsonObject; } catch { }
            return data ??= new JsonObject();
        }
    }

    public static T Get<T>(string key, T fallback)
    {
        lock (gate)
        {
            try { var n = Data[key]; return n == null ? fallback : n.Deserialize<T>() ?? fallback; }
            catch { return fallback; }
        }
    }

    public static void Set<T>(string key, T value)
    {
        lock (gate)
        {
            Data[key] = JsonSerializer.SerializeToNode(value);
            Save();
        }
    }

    public static void Remove(string key) { lock (gate) { Data.Remove(key); Save(); } }

    public static bool Has(string key) { lock (gate) return Data.ContainsKey(key); }

    public static IEnumerable<string> Keys { get { lock (gate) return Data.Select(p => p.Key).ToList(); } }

    static void Save()
    {
        var tmp = FilePath + ".tmp";
        File.WriteAllText(tmp, Data.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
        File.Move(tmp, FilePath, true);
    }
}
