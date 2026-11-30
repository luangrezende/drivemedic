using System.Text.Json;
using System.Text.Json.Serialization;

namespace DriveMedic.Core.Monitoring;

/// <summary>The spikes recorded on this PC, one JSON line each in <c>spikes.jsonl</c>. Only the newest
/// <see cref="Keep"/> are kept.</summary>
public sealed class SpikeLog(string path)
{
    public const int Keep = 1000;
    private const long TrimAbove = 512 * 1024;

    private static readonly JsonSerializerOptions Json = new() { Converters = { new JsonStringEnumConverter() } };

    public static string Default(AppPaths app) => Path.Combine(app.Root, "spikes.jsonl");

    public void Append(Spike spike)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.AppendAllText(path, JsonSerializer.Serialize(spike, Json) + "\n");
        if (new FileInfo(path).Length > TrimAbove)
        {
            var lines = File.ReadAllLines(path);
            var temp = path + ".tmp";
            File.WriteAllLines(temp, lines.Skip(Math.Max(0, lines.Length - Keep)));
            File.Move(temp, path, overwrite: true);
        }
    }

    /// <summary>The newest spikes first. Lines that cannot be read are skipped.</summary>
    public IReadOnlyList<Spike> Recent(int max = 200)
    {
        if (!File.Exists(path))
        {
            return [];
        }
        var spikes = new List<Spike>();
        foreach (var line in File.ReadLines(path))
        {
            try
            {
                if (JsonSerializer.Deserialize<Spike>(line, Json) is { } spike)
                {
                    spikes.Add(spike);
                }
            }
            catch (JsonException)
            {
            }
        }
        return [.. spikes.OrderByDescending(s => s.End).Take(max)];
    }

    public void Clear() => File.Delete(path);
}
