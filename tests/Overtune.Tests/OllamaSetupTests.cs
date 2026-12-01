using System.Net;
using System.Text;
using Overtune.Core;
using Overtune.Core.Ai;

namespace Overtune.Tests;

public sealed class OllamaSetupTests
{
    private const long GiB = 1024L * 1024 * 1024;

    [Theory]
    [InlineData(32, 100, OllamaSetup.MediumModel)]
    [InlineData(8, 100, OllamaSetup.SmallModel)]
    [InlineData(32, 10, OllamaSetup.SmallModel)]
    [InlineData(32, 3, null)]
    public void Model_to_download_depends_on_memory_and_free_disk(int memoryGiB, int freeGB, string? expected) =>
        Assert.Equal(expected, OllamaSetup.ChooseModel(memoryGiB * GiB, freeGB * 1_000_000_000L));

    [Theory]
    [InlineData("Valid|CN=Ollama Inc., O=Ollama Inc., L=Toronto, S=Ontario, C=CA", true)]
    [InlineData("HashMismatch|CN=Ollama Inc., O=Ollama Inc.", false)]
    [InlineData("Valid|CN=Ollama Incorporated Evil, O=X", false)]
    [InlineData("Valid|CN=Someone Else", false)]
    [InlineData("NotSigned|", false)]
    public void Only_a_valid_ollama_signature_is_trusted(string output, bool trusted) =>
        Assert.Equal(trusted, OllamaSetup.IsTrustedSignature(output));

    [Fact]
    public async Task Running_server_with_a_model_is_ready_without_installing_or_starting_anything()
    {
        using var box = new Sandbox();
        var server = new FakeOllama { Running = true, Models = ["qwen3:8b"] };
        var runner = new FakeRunner();
        using var http = new HttpClient(server);

        var result = await new OllamaSetup(new OllamaClient(http, "http://ollama"), http, runner, box.Env)
            .EnsureReadyAsync("", allowDownloads: true, null, CancellationToken.None);

        Assert.True(result.Ready);
        Assert.Equal("qwen3:8b", result.Model);
        Assert.Empty(runner.Started);
        Assert.Empty(runner.Ran);
        Assert.Empty(server.Pulled);
    }

    [Fact]
    public async Task During_a_scan_a_missing_ollama_is_reported_and_nothing_is_installed()
    {
        using var box = new Sandbox();
        var runner = new FakeRunner();
        runner.Existing.Add("winget");
        using var http = new HttpClient(new FakeOllama());

        var result = await new OllamaSetup(new OllamaClient(http, "http://ollama"), http, runner, box.Env)
            .EnsureReadyAsync("", allowDownloads: false, null, CancellationToken.None);

        Assert.False(result.Ready);
        Assert.Empty(runner.Ran);
        Assert.Empty(runner.Started);
    }

    [Fact]
    public async Task Installed_but_stopped_ollama_is_started_through_the_tray_app_and_gets_a_model()
    {
        using var box = new Sandbox();
        var exe = Path.Combine(box.Env.LocalAppData, "Programs", "Ollama", "ollama.exe");
        var tray = Path.Combine(box.Env.LocalAppData, "Programs", "Ollama", "ollama app.exe");
        var server = new FakeOllama();
        var runner = new FakeRunner { OnStart = _ => server.Running = true };
        runner.Existing.UnionWith([exe, tray]);
        using var http = new HttpClient(server);
        var stages = new List<AiSetupStage>();

        var result = await new OllamaSetup(new OllamaClient(http, "http://ollama"), http, runner, box.Env)
            .EnsureReadyAsync("", allowDownloads: true, new SyncProgress<AiSetupProgress>(p => stages.Add(p.Stage)), CancellationToken.None);

        Assert.True(result.Ready, result.Message);
        Assert.Equal([tray], runner.Started);
        Assert.Single(server.Pulled);
        Assert.Equal(server.Pulled[0], result.Model);
        Assert.Contains(AiSetupStage.DownloadingModel, stages);
        Assert.Equal(AiSetupStage.Ready, stages[^1]);
    }

    /// <summary>A fake Ollama: /api/version, /api/tags and /api/pull.</summary>
    internal sealed class FakeOllama : HttpMessageHandler
    {
        public bool Running { get; set; }

        public List<string> Models { get; init; } = [];

        public List<string> Pulled { get; } = [];

        /// <summary>Host of every request, including the ones refused while stopped.</summary>
        public List<string> Hosts { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Hosts.Add(request.RequestUri!.Host);
            if (!Running)
            {
                throw new HttpRequestException("connection refused");
            }
            var path = request.RequestUri!.AbsolutePath;
            if (path == "/api/version")
            {
                return Json("{\"version\":\"0.13.0\"}");
            }
            if (path == "/api/tags")
            {
                var items = string.Join(",", Models.Select(m => $"{{\"name\":\"{m}\",\"size\":4900000000}}"));
                return Json($"{{\"models\":[{items}]}}");
            }
            if (path == "/api/pull")
            {
                var body = await request.Content!.ReadAsStringAsync(cancellationToken);
                var model = System.Text.Json.Nodes.JsonNode.Parse(body)!["model"]!.GetValue<string>();
                Pulled.Add(model);
                Models.Add(model);
                return Json("{\"status\":\"pulling\",\"total\":100,\"completed\":50}\n{\"status\":\"success\"}\n");
            }
            return new HttpResponseMessage(HttpStatusCode.NotFound);
        }

        private static HttpResponseMessage Json(string body) =>
            new(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
    }
}
