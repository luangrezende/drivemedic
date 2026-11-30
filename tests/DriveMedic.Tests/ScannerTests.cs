using DriveMedic.Core;
using DriveMedic.Core.Ai;
using DriveMedic.Core.Localization;
using DriveMedic.Core.Scanning;

namespace DriveMedic.Tests;

public sealed class ProjectsScannerTests
{
    [Fact]
    public void Finds_build_artifacts_next_to_their_project_file_and_ignores_lookalikes()
    {
        using var box = new Sandbox();
        box.Dir(@"REPO\web\.git");
        box.File(@"REPO\web\package.json");
        box.File(@"REPO\web\node_modules\react\index.js");
        box.File(@"REPO\api\Api.csproj");
        box.File(@"REPO\api\bin\Debug\Api.dll");
        box.File(@"REPO\api\obj\project.assets.json");
        box.File(@"REPO\notes\bin\recibo.pdf");
        box.File(@"REPO\py\pyproject.toml");
        box.File(@"REPO\py\.venv\pyvenv.cfg");

        var projects = ProjectsScanner.FindProjects([Path.Combine(box.Root, "REPO")], new Safety(box.Env, box.App), CancellationToken.None);

        var web = Assert.Single(projects, p => p.Root.EndsWith(@"\web", StringComparison.Ordinal));
        Assert.Equal([Path.Combine(box.Root, @"REPO\web\node_modules")], web.Artifacts);
        var api = Assert.Single(projects, p => p.Root.EndsWith(@"\api", StringComparison.Ordinal));
        Assert.Equal(2, api.Artifacts.Count);
        var py = Assert.Single(projects, p => p.Root.EndsWith(@"\py", StringComparison.Ordinal));
        Assert.Empty(py.Artifacts);
        Assert.Single(py.PythonEnvs);
        Assert.DoesNotContain(projects, p => p.Root.EndsWith(@"\notes", StringComparison.Ordinal));
    }
}

public sealed class DevCachesTests
{
    [Fact]
    public void Old_playwright_builds_are_listed_but_the_newest_of_each_browser_stays()
    {
        using var box = new Sandbox();
        var root = box.Dir("ms-playwright");
        foreach (var name in new[] { "chromium-1100", "chromium-1200", "firefox-1400", "ffmpeg-1010", ".links" })
        {
            Directory.CreateDirectory(Path.Combine(root, name));
        }

        var old = DevCachesScanner.OldPlaywrightBuilds(root).Select(Path.GetFileName).ToList();

        Assert.Equal(["chromium-1100"], old);
    }
}

public sealed class SystemActionsTests
{
    [Theory]
    [InlineData("1.5GB (30%)", 1_500_000_000)]
    [InlineData("512MB", 512_000_000)]
    [InlineData("0B (0%)", 0)]
    [InlineData("garbage", 0)]
    public void Docker_sizes_use_powers_of_1000(string text, long expected) =>
        Assert.Equal(expected, SystemActionsScanner.ParseDockerSize(text));
}

public sealed class DuplicatesTests
{
    private const string Downloads = @"C:\Users\me\Downloads";

    private static IndexedFile F(string path, int daysAgo = 0) => new(path, 100, DateTime.Now.AddDays(-daysAgo));

    [Fact]
    public void Copy_suffix_next_to_the_original_is_obvious()
    {
        var original = F(@"C:\Users\me\Documents\contrato.pdf", 10);
        var copy = F(@"C:\Users\me\Documents\contrato (1).pdf", 1);

        Assert.Same(original.Path, DuplicatesScanner.PickOriginal([copy, original], Downloads).Path);
        Assert.True(DuplicatesScanner.IsObviousCopy(copy, original, Downloads));
    }

    [Fact]
    public void Same_file_in_two_project_folders_is_not_obvious()
    {
        var a = F(@"C:\Users\me\Desktop\logo\final\logo.png", 5);
        var b = F(@"C:\Users\me\Desktop\logo\opcoes\logo.png", 1);

        var original = DuplicatesScanner.PickOriginal([a, b], Downloads);
        var copy = original == a ? b : a;

        Assert.False(DuplicatesScanner.IsObviousCopy(copy, original, Downloads));
    }

    [Fact]
    public void A_redownloaded_file_loses_to_the_one_already_kept_elsewhere()
    {
        var kept = F(@"C:\Users\me\Documents\boleto.pdf", 1);
        var again = F(@"C:\Users\me\Downloads\boleto.pdf", 30);

        Assert.Equal(kept, DuplicatesScanner.PickOriginal([again, kept], Downloads));
        Assert.True(DuplicatesScanner.IsObviousCopy(again, kept, Downloads));
    }
}

public sealed class AiTests
{
    [Fact]
    public void Picks_a_chat_model_in_the_preferred_family_and_skips_embeddings()
    {
        OllamaModel[] models =
        [
            new("nomic-embed-text:latest", 270_000_000),
            new("llama3.1:70b", 40_000_000_000),
            new("llama3.1:8b", 4_900_000_000),
            new("qwen2.5:7b", 4_700_000_000),
        ];

        Assert.Equal("qwen2.5:7b", OllamaClient.PickModel(models));
        Assert.Equal("llama3.1:8b", OllamaClient.PickModel(models.Where(m => !m.Name.StartsWith("qwen", StringComparison.Ordinal))));
        Assert.Null(OllamaClient.PickModel([new("bge-m3", 1_000_000_000)]));
    }

    // Portuguese samples are model output the app must recognize; accents are escaped to keep the code ASCII.
    [Theory]
    [InlineData("D\u00E1 para liberar 38 GB com seguran\u00E7a. Os caches s\u00E3o recriados sozinhos pelos programas.", true)]
    [InlineData("You can safely free 38 GB. Caches are recreated by the programs.", false)]
    [InlineData("可以释放 38 GB 的空间", false)]
    [InlineData("", false)]
    public void Detects_portuguese_summaries(string text, bool expected) =>
        Assert.Equal(expected, Advisor.LooksPortuguese(text));

    [Theory]
    [InlineData("You can safely free most of this space. Caches are recreated by the programs that use them.", true)]
    [InlineData("D\u00E1 para liberar quase tudo com seguran\u00E7a. Os caches s\u00E3o recriados sozinhos pelos programas.", false)]
    [InlineData("可以释放 38 GB 的空间", false)]
    public void Detects_english_summaries(string text, bool expected) =>
        Assert.Equal(expected, Advisor.LooksEnglish(text));

    [Fact]
    public void Summary_language_check_follows_the_chosen_language()
    {
        const string english = "You can safely free most of this space. Caches are recreated by the programs that use them.";
        try
        {
            Assert.True(Advisor.LooksLikeCurrentLanguage(english));
            L.Use(L.Portuguese);
            Assert.False(Advisor.LooksLikeCurrentLanguage(english));
        }
        finally
        {
            L.Use(L.English);
        }
    }
}

public sealed class SummaryTests
{
    [Theory]
    [InlineData("\u00C9 poss\u00EDvel recuperar at\u00E9 35,6 GB, principalmente no cache.", true)]
    [InlineData("Libere uns 200MB de instaladores.", true)]
    [InlineData("You can free up to 4 gigabytes of old installers.", true)]
    [InlineData("Start with the development caches: they weigh the most and come back on their own.", false)]
    [InlineData("Os 3 projetos parados podem ir.", false)]
    public void Ai_advice_that_cites_sizes_is_rejected(string text, bool cites) =>
        Assert.Equal(cites, Advisor.CitesSizes(text));
}

public sealed class ScanEngineTests
{
    [Fact]
    public async Task Developer_categories_with_nothing_found_are_left_out_of_the_results()
    {
        using var box = new Sandbox();
        box.File(@"user\AppData\Local\Temp\old.tmp", modified: DateTime.Now.AddDays(-10));

        var result = await new ScanEngine(box.Context(new Settings { UseAi = false }))
            .RunAsync(["temp", "dev", "projects"], null, CancellationToken.None);

        Assert.Equal(["temp"], result.Groups.Select(g => g.ScannerId));
    }
}
