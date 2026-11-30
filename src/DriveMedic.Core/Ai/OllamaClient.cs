using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using DriveMedic.Core.Localization;

namespace DriveMedic.Core.Ai;

public sealed class OllamaException(string message, Exception? inner = null) : Exception(message, inner);

public sealed record OllamaModel(string Name, long Size);

/// <summary>Minimal Ollama client. Runs locally: nothing leaves the machine.</summary>
public sealed class OllamaClient(HttpClient http, string baseUrl)
{
    private static readonly string[] NotChat = ["embed", "bge", "nomic", "minilm", "rerank", "clip", "whisper"];

    private static readonly string[] Preferred = ["qwen2.5", "qwen3", "llama3", "gemma", "mistral", "phi"];

    private readonly string url = baseUrl.TrimEnd('/');

    public string Model { get; set; } = "";

    public async Task<IReadOnlyList<OllamaModel>> ModelsAsync(CancellationToken ct)
    {
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromSeconds(4));
            var doc = await http.GetFromJsonAsync<JsonObject>($"{url}/api/tags", timeout.Token).ConfigureAwait(false);
            return doc?["models"]?.AsArray()
                .Select(m => new OllamaModel(m?["name"]?.GetValue<string>() ?? "", m?["size"]?.GetValue<long>() ?? 0))
                .Where(m => m.Name.Length > 0)
                .ToList() ?? [];
        }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException or JsonException or InvalidOperationException)
        {
            ct.ThrowIfCancellationRequested();
            return [];
        }
    }

    /// <summary>Picks an installed chat model: families that answer well in Portuguese and English, between 2 and 12 GB.</summary>
    public static string? PickModel(IEnumerable<OllamaModel> models)
    {
        var chat = models.Where(m => !NotChat.Any(n => m.Name.Contains(n, StringComparison.OrdinalIgnoreCase))).ToList();
        foreach (var family in Preferred)
        {
            var match = chat.Where(m => m.Name.StartsWith(family, StringComparison.OrdinalIgnoreCase))
                .OrderBy(m => m.Size is >= 2_000_000_000 and <= 12_000_000_000 ? 0 : 1)
                .ThenByDescending(m => m.Size)
                .FirstOrDefault();
            if (match is not null)
            {
                return match.Name;
            }
        }
        return chat.OrderBy(m => m.Size).FirstOrDefault()?.Name;
    }

    public async Task<string> ChatAsync(IEnumerable<(string Role, string Content)> messages, JsonNode? schema, double temperature,
        TimeSpan timeout, CancellationToken ct)
    {
        var payload = new JsonObject
        {
            ["model"] = Model,
            ["stream"] = false,
            ["think"] = false,
            ["messages"] = new JsonArray(messages.Select(m => (JsonNode)new JsonObject { ["role"] = m.Role, ["content"] = m.Content }).ToArray()),
            ["options"] = new JsonObject { ["temperature"] = temperature },
        };
        if (schema is not null)
        {
            payload["format"] = schema.DeepClone();
        }
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(timeout);
        try
        {
            using var response = await http.PostAsJsonAsync($"{url}/api/chat", payload, limit.Token).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                var body = await response.Content.ReadAsStringAsync(limit.Token).ConfigureAwait(false);
                // Models without "think" support reject the field: retry without it.
                if (body.Contains("think", StringComparison.OrdinalIgnoreCase) && payload.Remove("think"))
                {
                    using var retry = await http.PostAsJsonAsync($"{url}/api/chat", payload, limit.Token).ConfigureAwait(false);
                    retry.EnsureSuccessStatusCode();
                    return await ReadContentAsync(retry, limit.Token).ConfigureAwait(false);
                }
                throw new OllamaException(L.F("Ollama answered {0}: {1}", (int)response.StatusCode, body[..Math.Min(200, body.Length)]));
            }
            return await ReadContentAsync(response, limit.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException e) when (!ct.IsCancellationRequested)
        {
            throw new OllamaException(L.F("The model {0} took too long (>{1:N0}s). Try a smaller model.", Model, timeout.TotalSeconds), e);
        }
        catch (HttpRequestException e)
        {
            throw new OllamaException(L.F("Could not reach Ollama at {0}. Is it running?", url), e);
        }
    }

    /// <summary>True if the Ollama server is answering now.</summary>
    public async Task<bool> IsRunningAsync(CancellationToken ct)
    {
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromSeconds(3));
            using var response = await http.GetAsync($"{url}/api/version", timeout.Token).ConfigureAwait(false);
            return response.IsSuccessStatusCode;
        }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException)
        {
            ct.ThrowIfCancellationRequested();
            return false;
        }
    }

    /// <summary>Downloads a model, reporting the fraction already downloaded (0 to 1).</summary>
    public async Task PullAsync(string model, IProgress<double>? progress, CancellationToken ct)
    {
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, $"{url}/api/pull")
            {
                Content = JsonContent.Create(new JsonObject { ["model"] = model, ["stream"] = true }),
            };
            using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                throw new OllamaException(L.F("Ollama refused to download {0} ({1}).", model, (int)response.StatusCode));
            }
            using var reader = new StreamReader(await response.Content.ReadAsStreamAsync(ct).ConfigureAwait(false));
            while (await reader.ReadLineAsync(ct).ConfigureAwait(false) is { } line)
            {
                if (line.Length == 0)
                {
                    continue;
                }
                var node = JsonNode.Parse(line);
                if (node?["error"] is { } error)
                {
                    throw new OllamaException(L.F("Could not download {0}: {1}", model, error));
                }
                if (node?["status"]?.GetValue<string>() == "success")
                {
                    progress?.Report(1);
                    return;
                }
                var total = node?["total"]?.GetValue<long>() ?? 0;
                if (total > 0)
                {
                    progress?.Report((double)(node?["completed"]?.GetValue<long>() ?? 0) / total);
                }
            }
            throw new OllamaException(L.F("The download of {0} stopped midway.", model));
        }
        catch (HttpRequestException e)
        {
            throw new OllamaException(L.F("Could not reach Ollama at {0}.", url), e);
        }
        catch (JsonException e)
        {
            throw new OllamaException(L.F("Unexpected response while downloading {0}.", model), e);
        }
    }

    private static async Task<string> ReadContentAsync(HttpResponseMessage response, CancellationToken ct)
    {
        var doc = await response.Content.ReadFromJsonAsync<JsonObject>(ct).ConfigureAwait(false);
        return doc?["message"]?["content"]?.GetValue<string>() ?? throw new OllamaException(L.T("Unexpected response from Ollama."));
    }
}
