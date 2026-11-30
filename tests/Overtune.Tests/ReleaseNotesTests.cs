using System.Net;
using Overtune.Core.Updates;

namespace Overtune.Tests;

public sealed class ReleaseNotesTests
{
    private const string Root = "https://manifests.test/";

    /// <summary>Answers manifest requests from a table of URL → body; anything else is a 404.</summary>
    private sealed class FakeRepository(Dictionary<string, string> files) : HttpMessageHandler
    {
        public List<string> Asked { get; } = [];

        /// <summary>Every request fails as when the PC is offline.</summary>
        public bool Offline { get; init; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var url = request.RequestUri!.AbsoluteUri;
            Asked.Add(url);
            if (Offline)
            {
                throw new HttpRequestException("offline");
            }
            return Task.FromResult(files.TryGetValue(url, out var body)
                ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body) }
                : new HttpResponseMessage(HttpStatusCode.NotFound));
        }
    }

    private static (ReleaseNotesSource Source, FakeRepository Repo) Source(Dictionary<string, string> files)
    {
        var repo = new FakeRepository(files);
        return (new ReleaseNotesSource(new HttpClient(repo), Root), repo);
    }

    private static readonly AppUpdate Zip = new("7-Zip", "7zip.7zip", "26.02", "26.06", "winget");

    [Fact]
    public void A_block_of_release_notes_is_read_line_by_line()
    {
        const string yaml = "PackageName: 7-Zip\nReleaseNotes: |-\n  - Faster archives.\n  - Some bugs were fixed.\nReleaseNotesUrl: https://example.test/26.06\n";

        Assert.Equal("- Faster archives.\n- Some bugs were fixed.", ReleaseNotesSource.Field(yaml, "ReleaseNotes"));
    }

    [Fact]
    public void A_one_line_note_loses_its_quotes() =>
        Assert.Equal("It's faster", ReleaseNotesSource.Field("ReleaseNotes: 'It''s faster'\n", "ReleaseNotes"));

    [Fact]
    public void The_manifest_folder_has_one_level_per_part_of_the_id() =>
        Assert.Equal("m/Microsoft/VCRedist/2015+/x64/14.40.33810.0/", ReleaseNotesSource.ManifestFolder("Microsoft.VCRedist.2015+.x64", "14.40.33810.0"));

    [Fact]
    public void The_summary_leaves_out_headings_and_markdown() =>
        Assert.Equal("Faster start. Fixes a crash.",
            ReleaseNotesSource.Summarize("## What's new\n- **Faster** start\n- Fixes [a crash](https://example.test/1)", 180));

    [Fact]
    public void A_long_summary_stops_at_a_word_with_an_ellipsis() =>
        Assert.Equal("Improved support for…", ReleaseNotesSource.Summarize("Improved support for split files created by the split tool.", 24));

    [Fact]
    public async Task The_notes_come_from_the_default_locale_of_the_new_version()
    {
        var (source, _) = Source(new()
        {
            [Root + "7/7zip/7zip/26.06/7zip.7zip.yaml"] = "PackageIdentifier: 7zip.7zip\nDefaultLocale: de-DE\n",
            [Root + "7/7zip/7zip/26.06/7zip.7zip.locale.de-DE.yaml"] = "ReleaseNotes: Schneller.\nReleaseNotesUrl: https://example.test/26.06\n",
        });

        var notes = await source.GetAsync(Zip, CancellationToken.None);

        Assert.Equal(new ReleaseNotes("Schneller.", "https://example.test/26.06"), notes);
    }

    [Fact]
    public async Task A_program_from_another_source_asks_for_nothing()
    {
        var (source, repo) = Source([]);

        var notes = await source.GetAsync(Zip with { Source = "msstore" }, CancellationToken.None);

        Assert.Null(notes);
        Assert.Empty(repo.Asked);
    }

    [Fact]
    public async Task Offline_there_are_no_notes_and_no_error() =>
        Assert.Null(await new ReleaseNotesSource(new HttpClient(new FakeRepository([]) { Offline = true }), Root).GetAsync(Zip, CancellationToken.None));

    [Fact]
    public async Task A_manifest_without_notes_gives_none()
    {
        var (source, _) = Source(new()
        {
            [Root + "7/7zip/7zip/26.06/7zip.7zip.yaml"] = "DefaultLocale: en-US\n",
            [Root + "7/7zip/7zip/26.06/7zip.7zip.locale.en-US.yaml"] = "PackageName: 7-Zip\nLicense: LGPL-2.1\n",
        });

        Assert.Null(await source.GetAsync(Zip, CancellationToken.None));
    }

    [Fact]
    public async Task A_notes_link_that_is_not_https_is_dropped()
    {
        var (source, _) = Source(new()
        {
            [Root + "7/7zip/7zip/26.06/7zip.7zip.yaml"] = "DefaultLocale: en-US\n",
            [Root + "7/7zip/7zip/26.06/7zip.7zip.locale.en-US.yaml"] = "ReleaseNotes: Faster.\nReleaseNotesUrl: http://example.test/26.06\n",
        });

        var notes = await source.GetAsync(Zip, CancellationToken.None);

        Assert.Null(notes?.Url);
    }
}
