using System.Text.RegularExpressions;
using Overtune.Core.Localization;
using Overtune.Core.Scanning;

namespace Overtune.Core.Updates;

/// <summary>A program with a newer version in winget.</summary>
public sealed record AppUpdate(string Name, string Id, string Version, string Available, string Source);

public sealed record UpdateResult(string Id, bool Ok, string? Error);

/// <summary>Lists and installs program updates through winget. Pinned packages are left out by winget itself, so a
/// program the user pinned is never updated. Ids and sources are validated before they reach the command line.</summary>
public sealed partial class UpdateService(ICommandRunner runner)
{
    /// <summary>winget's "no package found" exit code (APPINSTALLER_CLI_ERROR_NO_APPLICATIONS_FOUND).</summary>
    private const int NothingFound = unchecked((int)0x8A150014);

    /// <summary>App Installer carries winget itself: updating it in the middle of a batch would stop the rest.</summary>
    public const string WingetPackage = "Microsoft.AppInstaller";

    /// <summary>The programs with an update, as winget lists them.</summary>
    /// <exception cref="InvalidOperationException">winget is missing or did not answer.</exception>
    public async Task<IReadOnlyList<AppUpdate>> ListAsync(CancellationToken ct)
    {
        if (!runner.Exists("winget"))
        {
            throw new InvalidOperationException(L.T("winget (Microsoft App Installer) is not available on this Windows."));
        }
        var r = await runner.RunAsync("winget", "list --upgrade-available --accept-source-agreements --disable-interactivity",
            TimeSpan.FromMinutes(3), ct).ConfigureAwait(false);
        if (r.TimedOut)
        {
            throw new InvalidOperationException(L.T("winget took too long to answer."));
        }
        if (Parse(r.Output) is { } updates)
        {
            return updates;
        }
        return r.ExitCode is 0 or NothingFound ? [] : throw new InvalidOperationException(L.T("winget could not list the updates."));
    }

    /// <summary>Installs the newer version of one program, silently.</summary>
    public async Task<UpdateResult> UpdateAsync(AppUpdate update, CancellationToken ct)
    {
        if (!PackageId().IsMatch(update.Id) || !SourceName().IsMatch(update.Source))
        {
            return new UpdateResult(update.Id, false, L.T("Not a valid winget package."));
        }
        var r = await runner.RunAsync("winget",
            $"upgrade --id {update.Id} --exact --source {update.Source} --silent --accept-source-agreements --accept-package-agreements --disable-interactivity",
            TimeSpan.FromMinutes(30), ct).ConfigureAwait(false);
        if (r.Ok)
        {
            return new UpdateResult(update.Id, true, null);
        }
        var why = r.TimedOut ? L.T("The update took too long.")
            : LastLine(r.Output) ?? L.F("winget stopped with code 0x{0:X8}.", r.ExitCode);
        return new UpdateResult(update.Id, false, why);
    }

    /// <summary>Opens Windows Update, where Windows and driver updates come from.</summary>
    public void OpenWindowsUpdate() => runner.StartDetached("explorer.exe", "ms-settings:windowsupdate");

    /// <summary>Opens a web page (release notes) in the browser; anything but an https address is ignored.</summary>
    public void OpenUrl(string url)
    {
        if (Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps)
        {
            runner.StartDetached("explorer.exe", $"\"{uri.AbsoluteUri}\"");
        }
    }

    /// <summary>Reads winget's table. Columns are found by where the header words start, so it works in any Windows
    /// language; rows end at the summary line. Returns null when there is no table.</summary>
    internal static IReadOnlyList<AppUpdate>? Parse(string output)
    {
        // winget draws a spinner with carriage returns before the table: keep only what each line ends with.
        var lines = output.Split('\n')
            .Select(l => l.TrimEnd('\r'))
            .Select(l => l.LastIndexOf('\r') is var i and >= 0 ? l[(i + 1)..] : l)
            .ToList();
        var rule = lines.FindIndex(l => l.Trim().Length >= 10 && l.Trim().All(c => c == '-'));
        if (rule < 1)
        {
            return null;
        }
        var header = lines[rule - 1];
        var starts = Enumerable.Range(0, header.Length).Where(i => header[i] != ' ' && (i == 0 || header[i - 1] == ' ')).ToList();
        if (starts.Count != 5)
        {
            throw new InvalidOperationException(L.T("winget answered in a format Overtune does not know."));
        }
        var updates = new List<AppUpdate>();
        foreach (var line in lines.Skip(rule + 1))
        {
            if (line.Length <= starts[4])
            {
                break;
            }
            string Column(int c) => line[starts[c]..(c == 4 ? line.Length : Math.Min(starts[c + 1], line.Length))].Trim();
            var update = new AppUpdate(Column(0), Column(1), Column(2), Column(3), Column(4));
            if (PackageId().IsMatch(update.Id) && SourceName().IsMatch(update.Source))
            {
                updates.Add(update);
            }
        }
        return updates;
    }

    private static string? LastLine(string output) =>
        output.Split('\n').Select(l => l.Trim('\r', ' ')).Where(l => l.Length > 1 && !l.All(c => c is '-' or '\\' or '|' or '/'))
            .LastOrDefault();

    /// <summary>winget ids: letters, digits, dots, dashes, underscores and plus signs (e.g. Microsoft.VCRedist.2015+.x64).</summary>
    [GeneratedRegex("^[A-Za-z0-9][A-Za-z0-9._+-]*$")]
    private static partial Regex PackageId();

    [GeneratedRegex("^[A-Za-z0-9._-]+$")]
    private static partial Regex SourceName();
}
