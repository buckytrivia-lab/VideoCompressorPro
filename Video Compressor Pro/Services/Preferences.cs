using System.Text.Json;
using System.Text.Json.Serialization;

namespace Video_Compressor_Pro.Services;

internal sealed record Choices(int Method = 5, double Value = 2000, int Resolution = 0,
    int Frames = 0, int Sound = 0, bool Hardware = true, bool Retry = false, bool Hevc = false)
{
    public bool Valid() => Method is >= 0 and <= 6 && Resolution is >= 0 and <= 4 &&
        Frames is >= 0 and <= 3 && Sound is >= 0 and <= 3 && double.IsFinite(Value) &&
        Value > 0 && Value <= 9_000_000_000 && (Method != 0 || Compression.ValidRate(Value)) &&
        (Method != 3 || Value < 100);
}

internal sealed record SavedPreset(string Name, Choices Options);
internal sealed record HistoryEntry(DateTimeOffset When, long Original, long Output, bool Hevc, string? FileName = null);

internal sealed class Preferences
{
    public int Version { get; set; } = 1;
    public Choices Defaults { get; set; } = new();
    public int Theme { get; set; }
    public string? DefaultFolder { get; set; }
    public List<SavedPreset> Presets { get; set; } = [];
    public bool RememberHistory { get; set; } = true;
    public List<HistoryEntry> History { get; set; } = [];

    public void Record(HistoryEntry item)
    {
        if (!RememberHistory) return;
        History.Insert(0, item with { FileName = Path.GetFileName(item.FileName) });
        if (History.Count > 50) History.RemoveAt(50);
    }

    public static Preferences Load(string path)
    {
        if (!File.Exists(path)) return new();
        using var file = File.OpenRead(path);
        if (file.Length > 131072) throw new InvalidDataException();
        var value = JsonSerializer.Deserialize(file, LocalJson.Default.Preferences);
        if (value is not { Version: 1, Theme: >= 0 and <= 2, Presets.Count: <= 20, History.Count: <= 50 }
            || value.Defaults?.Valid() != true ||
            value.Presets.Any(x => x?.Name is not { Length: > 0 and <= 40 } || x.Options?.Valid() != true) ||
            value.History.Any(x => x is not { Original: > 0, Output: > 0 })) throw new InvalidDataException();
        return value;
    }

    public void Save(string path)
    {
        var temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        using var file = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        try
        {
            JsonSerializer.Serialize(file, this, LocalJson.Default.Preferences);
            file.Dispose();
            File.Move(temp, path, true);
        }
        catch
        {
            file.Dispose();
            File.Delete(temp);
            throw;
        }
    }
}

[JsonSerializable(typeof(Preferences))]
internal partial class LocalJson : JsonSerializerContext { }
