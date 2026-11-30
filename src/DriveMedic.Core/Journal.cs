using System.Text.Json;
using System.Text.Json.Serialization;
using DriveMedic.Core.Localization;

namespace DriveMedic.Core;

public enum JournalAction
{
    Deleted,
    Cleaned,
    RecycleBin,
    Quarantined,
    Moved,
    Special,
}

/// <summary>One history line. Quarantined and moved items can be undone.</summary>
public sealed record JournalEntry
{
    public string Id { get; init; } = Guid.NewGuid().ToString("N")[..12];

    public required string Batch { get; init; }

    public DateTime When { get; init; } = DateTime.Now;

    public JournalAction Action { get; init; }

    public required string Source { get; init; }

    public string? Destination { get; init; }

    public long Size { get; init; }

    public string Category { get; init; } = "";

    public string Reason { get; init; } = "";

    public bool Undone { get; set; }

    /// <summary>Deleted from quarantine: can no longer be undone.</summary>
    public bool Purged { get; set; }

    [JsonIgnore]
    public bool CanUndo => !Undone && !Purged && Action is JournalAction.Quarantined or JournalAction.Moved;

    [JsonIgnore]
    public string ActionText => Action switch
    {
        JournalAction.Deleted => L.T("Deleted"),
        JournalAction.Cleaned => L.T("Cleaned"),
        JournalAction.RecycleBin => L.T("Recycle Bin"),
        JournalAction.Quarantined => Purged ? L.T("Quarantine emptied") : L.T("Quarantine"),
        JournalAction.Moved => L.T("Moved"),
        JournalAction.Special => L.T("System action"),
        _ => Action.ToString(),
    };
}

/// <summary>History as JSONL (one line per action). Survives a crash in the middle of a cleanup.</summary>
public sealed class Journal(AppPaths paths)
{
    private static readonly JsonSerializerOptions Json = new()
    {
        Converters = { new JsonStringEnumConverter() },
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    private readonly Lock gate = new();

    public void Append(JournalEntry entry)
    {
        lock (gate)
        {
            Directory.CreateDirectory(paths.Root);
            File.AppendAllText(paths.Journal, JsonSerializer.Serialize(entry, Json) + "\n");
        }
    }

    public List<JournalEntry> ReadAll()
    {
        lock (gate)
        {
            if (!File.Exists(paths.Journal))
            {
                return [];
            }
            var list = new List<JournalEntry>();
            foreach (var line in File.ReadLines(paths.Journal))
            {
                if (string.IsNullOrWhiteSpace(line))
                {
                    continue;
                }
                try
                {
                    if (JsonSerializer.Deserialize<JournalEntry>(line, Json) is { } e)
                    {
                        list.Add(e);
                    }
                }
                catch (JsonException)
                {
                    // corrupt line (crash mid-write): skip it
                }
            }
            return list;
        }
    }

    /// <summary>Undoes quarantined or moved items, putting them back where they were.</summary>
    public (int Restored, List<string> Warnings) Undo(IEnumerable<string> ids)
    {
        var wanted = ids.ToHashSet(StringComparer.Ordinal);
        var all = ReadAll();
        var warnings = new List<string>();
        var restored = 0;
        foreach (var e in all.Where(e => wanted.Contains(e.Id)))
        {
            if (!e.CanUndo)
            {
                warnings.Add(e.Action is JournalAction.RecycleBin
                    ? L.F("{0}: it is in the Windows Recycle Bin; restore it from there", Path.GetFileName(e.Source))
                    : L.F("{0}: it cannot be undone", Path.GetFileName(e.Source)));
                continue;
            }
            if (e.Destination is null || !(File.Exists(e.Destination) || Directory.Exists(e.Destination)))
            {
                warnings.Add(L.F("{0}: it is no longer at {1}", Path.GetFileName(e.Source), e.Destination));
                continue;
            }
            try
            {
                var back = FileOps.MoveUnique(e.Destination, e.Source);
                if (!string.Equals(back, e.Source, StringComparison.OrdinalIgnoreCase))
                {
                    warnings.Add(L.F("{0}: another item with the same name already existed; it came back as {1}", Path.GetFileName(e.Source), Path.GetFileName(back)));
                }
                e.Undone = true;
                restored++;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                warnings.Add($"{Path.GetFileName(e.Source)}: {ex.Message}");
            }
        }
        Rewrite(all);
        return (restored, warnings);
    }

    /// <summary>Permanently deletes what is in quarantine. Returns the bytes freed.</summary>
    public long PurgeQuarantine(CancellationToken ct = default)
    {
        var all = ReadAll();
        long freed = 0;
        if (Directory.Exists(paths.Quarantine))
        {
            freed = FileOps.DeleteBestEffort(paths.Quarantine, ct).FreedBytes;
        }
        foreach (var e in all.Where(e => e.Action == JournalAction.Quarantined && !e.Undone))
        {
            e.Purged = true;
        }
        Rewrite(all);
        return freed;
    }

    public long QuarantineBytes() =>
        Directory.Exists(paths.Quarantine) ? FileOps.Measure(paths.Quarantine, TimeSpan.FromSeconds(20)).Bytes : 0;

    private void Rewrite(List<JournalEntry> all)
    {
        lock (gate)
        {
            Directory.CreateDirectory(paths.Root);
            var tmp = paths.Journal + ".tmp";
            File.WriteAllLines(tmp, all.Select(e => JsonSerializer.Serialize(e, Json)));
            File.Move(tmp, paths.Journal, overwrite: true);
        }
    }
}
