using System.Text;
using System.Text.RegularExpressions;

namespace Overtune.Core.Updates;

/// <summary>What changed in a version, as its winget manifest says: the notes (may be empty) and a link to the full
/// notes (may be null).</summary>
public sealed record ReleaseNotes(string Text, string? Url)
{
    /// <summary>The notes without markdown, line by line, for the expanded view.</summary>
    public string Plain => string.Join('\n', ReleaseNotesSource.PlainLines(Text));

    /// <summary>The first sentences of the notes, at most <paramref name="max"/> characters, cut at a word.</summary>
    public string Summary(int max = 180) => ReleaseNotesSource.Summarize(Text, max);
}

/// <summary>Reads release notes from the winget manifests in the public winget-pkgs repository, the same manifests winget
/// installs from. Only the package id and the new version are requested, and only for the winget source; YAML fields
/// are read by name, so nothing depends on the Windows language. Any failure means "no notes".</summary>
public sealed partial class ReleaseNotesSource(HttpClient http, string root = ReleaseNotesSource.Repository)
{
    public const string Repository = "https://raw.githubusercontent.com/microsoft/winget-pkgs/master/manifests/";

    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

    /// <summary>The notes of the version an update installs, or null when there are none or they could not be read.</summary>
    public async Task<ReleaseNotes?> GetAsync(AppUpdate update, CancellationToken ct)
    {
        if (!string.Equals(update.Source, "winget", StringComparison.OrdinalIgnoreCase) || !Segment().IsMatch(update.Id)
            || !Segment().IsMatch(update.Available))
        {
            return null;
        }
        var folder = root + ManifestFolder(update.Id, update.Available);
        var version = await ReadAsync(folder + update.Id + ".yaml", ct).ConfigureAwait(false);
        if (version is null)
        {
            return null;
        }
        var locale = Field(version, "DefaultLocale") is { } l && Segment().IsMatch(l) ? l : "en-US";
        var manifest = await ReadAsync($"{folder}{update.Id}.locale.{locale}.yaml", ct).ConfigureAwait(false);
        if (manifest is null)
        {
            return null;
        }
        var text = Field(manifest, "ReleaseNotes") ?? "";
        var url = Field(manifest, "ReleaseNotesUrl") is { } u && Uri.TryCreate(u, UriKind.Absolute, out var parsed)
            && parsed.Scheme == Uri.UriSchemeHttps ? parsed.AbsoluteUri : null;
        return text.Length == 0 && url is null ? null : new ReleaseNotes(text, url);
    }

    private async Task<string?> ReadAsync(string url, CancellationToken ct)
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(Timeout);
        try
        {
            using var response = await http.GetAsync(url, cts.Token).ConfigureAwait(false);
            return response.IsSuccessStatusCode ? await response.Content.ReadAsStringAsync(cts.Token).ConfigureAwait(false) : null;
        }
        catch (Exception e) when (!ct.IsCancellationRequested && e is HttpRequestException or OperationCanceledException)
        {
            return null;
        }
    }

    /// <summary>Where a version's manifests live: the first letter of the id, each part of the id as a folder, then the
    /// version (e.g. Microsoft.VCRedist.2015+.x64 14.40 → m/Microsoft/VCRedist/2015+/x64/14.40/).</summary>
    public static string ManifestFolder(string id, string version) =>
        $"{char.ToLowerInvariant(id[0])}/{id.Replace('.', '/')}/{version}/";

    /// <summary>A top-level scalar of a manifest: one line (quotes removed) or a block (| or >) of indented lines.</summary>
    public static string? Field(string yaml, string key)
    {
        var lines = yaml.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');
        var at = Array.FindIndex(lines, l => l.StartsWith(key + ":", StringComparison.Ordinal));
        if (at < 0)
        {
            return null;
        }
        var value = lines[at][(key.Length + 1)..].Trim();
        if (value.Length > 0 && value[0] is not '|' and not '>')
        {
            return Unquote(value);
        }
        var folded = value.StartsWith('>');
        var block = lines.Skip(at + 1).TakeWhile(l => l.Length == 0 || l[0] == ' ').ToList();
        while (block.Count > 0 && block[^1].Trim().Length == 0)
        {
            block.RemoveAt(block.Count - 1);
        }
        if (block.Count == 0)
        {
            return null;
        }
        var indent = block.Where(l => l.Trim().Length > 0).Min(l => l.Length - l.TrimStart(' ').Length);
        var text = block.Select(l => l.Length >= indent ? l[indent..] : "");
        return folded ? string.Join(' ', text).Trim() : string.Join('\n', text);
    }

    private static string Unquote(string value) =>
        value.Length >= 2 && value[0] == '\'' && value[^1] == '\'' ? value[1..^1].Replace("''", "'", StringComparison.Ordinal)
        : value.Length >= 2 && value[0] == '"' && value[^1] == '"' ? Regex.Unescape(value[1..^1])
        : value;

    /// <summary>The lines of the notes as plain text: no markdown marks, no empty lines, links as their text, list items
    /// with a bullet.</summary>
    public static IEnumerable<string> PlainLines(string notes) =>
        notes.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n')
            .Select(l => Link().Replace(l, "$1"))
            .Select(l => Emphasis().Replace(l, ""))
            .Select(l => l.Trim().TrimStart('#', '>').Trim())
            .Where(l => l.Any(char.IsLetter))
            .Select(l => Bullet().Replace(l, "• "));

    /// <summary>The first lines of the notes joined into sentences, cut at a word to at most <paramref name="max"/>
    /// characters. Headings (lines that started with #) are left out.</summary>
    public static string Summarize(string notes, int max)
    {
        var text = new StringBuilder();
        foreach (var raw in notes.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n'))
        {
            if (raw.TrimStart().StartsWith('#'))
            {
                continue;
            }
            foreach (var line in PlainLines(raw))
            {
                var sentence = Bullet().Replace(line, "");
                if (text.Length > 0)
                {
                    text.Append(' ');
                }
                text.Append(sentence);
                if (sentence[^1] is not ('.' or '!' or '?' or ':' or ';'))
                {
                    text.Append('.');
                }
            }
            if (text.Length > max)
            {
                break;
            }
        }
        if (text.Length <= max)
        {
            return text.ToString();
        }
        var cut = text.ToString(0, max + 1).LastIndexOf(' ');
        return text.ToString(0, cut > 0 ? cut : max).TrimEnd(',', ';', ':', '.', ' ') + "…";
    }

    /// <summary>One path segment of a manifest URL: ids, versions and locales never need more.</summary>
    [GeneratedRegex("^[A-Za-z0-9][A-Za-z0-9._+-]*$")]
    private static partial Regex Segment();

    [GeneratedRegex(@"\[([^\]]+)\]\([^)]*\)")]
    private static partial Regex Link();

    [GeneratedRegex(@"\*\*|__|`")]
    private static partial Regex Emphasis();

    [GeneratedRegex(@"^([-*+•]|\d+[.)])\s+")]
    private static partial Regex Bullet();
}
