using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Stepler.Core.Interfaces;
using Stepler.Core.Models;

namespace Stepler.Agent;

/// <summary>
/// Минимальный мост к OpenCode HTTP API. Агент предлагает изменения, но не применяет их.
/// </summary>
public sealed class OpenCodeBridge : IAgentBridge, IDisposable
{
    private readonly HttpClient _http;
    private readonly IGraphSerializer _serializer;
    private string _baseUrl;
    private string _username = "opencode";
    private string? _password;
    private string? _model;
    private string? _sessionId;
    private readonly List<string> _log = [];

    public OpenCodeBridge(IGraphSerializer serializer, string? baseUrl = null, HttpClient? http = null)
    {
        _serializer = serializer;
        _baseUrl = (baseUrl ?? Environment.GetEnvironmentVariable("OPENCODE_BASE_URL") ?? "http://127.0.0.1:4096")
            .TrimEnd('/');
        _http = http ?? new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
        ConfigureAuthentication(ResolvePassword());
    }

    /// <summary>Применяет параметры подключения из настроек программы.</summary>
    public void ConfigureConnection(string baseUrl, string username, string password, string? model = null)
    {
        _baseUrl = (string.IsNullOrWhiteSpace(baseUrl)
            ? Environment.GetEnvironmentVariable("OPENCODE_BASE_URL") ?? "http://127.0.0.1:4096"
            : baseUrl).TrimEnd('/');
        _username = string.IsNullOrWhiteSpace(username) ? "opencode" : username;
        _password = string.IsNullOrWhiteSpace(password) ? ResolvePassword() : password;
        _model = string.IsNullOrWhiteSpace(model) ? Environment.GetEnvironmentVariable("OPENCODE_MODEL") : model;
        _sessionId = null;
        ConfigureAuthentication(_password);
    }

    private void ConfigureAuthentication(string? password)
    {
        if (string.IsNullOrEmpty(password))
        {
            _http.DefaultRequestHeaders.Authorization = null;
            return;
        }
        var token = Convert.ToBase64String(Encoding.UTF8.GetBytes($"{_username}:{password}"));
        _http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Basic", token);
    }

    /// <summary>
    /// OpenCode 2.x закрывает HTTP API Basic-авторизацией. Пароль берётся из OPENCODE_PASSWORD
    /// (или legacy OPENCODE_SERVER_PASSWORD), либо из файла настроек сервиса.
    /// </summary>
    private static string? ResolvePassword()
    {
        var fromEnv = Environment.GetEnvironmentVariable("OPENCODE_PASSWORD")
                      ?? Environment.GetEnvironmentVariable("OPENCODE_SERVER_PASSWORD");
        if (!string.IsNullOrEmpty(fromEnv)) return fromEnv;

        var path = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            ".config", "opencode", "service.json");
        if (!File.Exists(path)) return null;
        try
        {
            using var json = JsonDocument.Parse(File.ReadAllText(path));
            return json.RootElement.TryGetProperty("password", out var p) && p.ValueKind == JsonValueKind.String
                ? p.GetString()
                : null;
        }
        catch (JsonException)
        {
            return null;
        }
        catch (IOException)
        {
            return null;
        }
    }

    public IReadOnlyList<string> Log => _log;

    public async Task<bool> IsAvailableAsync(CancellationToken ct = default)
    {
        try
        {
            using var response = await _http.GetAsync($"{_baseUrl}/api/info", ct);
            return response.IsSuccessStatusCode;
        }
        catch (HttpRequestException)
        {
            return false;
        }
        catch (TaskCanceledException)
        {
            return false;
        }
    }

    /// <summary>Список моделей локального OpenCode. Бесплатные — opencode-модели с нулевой ценой входа.</summary>
    public async Task<IReadOnlyList<AgentModelInfo>> GetModelsAsync(CancellationToken ct = default)
    {
        try
        {
            using var response = await _http.GetAsync($"{_baseUrl}/api/model?types=chat", ct);
            if (!response.IsSuccessStatusCode) return [];
            var body = await response.Content.ReadAsStringAsync(ct);
            using var doc = JsonDocument.Parse(body);
            var data = doc.RootElement.ValueKind == JsonValueKind.Object &&
                       doc.RootElement.TryGetProperty("data", out var wrapped) &&
                       wrapped.ValueKind == JsonValueKind.Array
                ? wrapped
                : doc.RootElement;
            if (data.ValueKind != JsonValueKind.Array) return [];

            var result = new List<AgentModelInfo>();
            foreach (var item in data.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.Object) continue;
                var id = GetString(item, "id") ?? GetString(item, "modelID");
                var provider = GetString(item, "providerID") ?? "opencode";
                if (string.IsNullOrWhiteSpace(id)) continue;
                var name = GetString(item, "name") ?? id;
                var free = provider is "opencode" or "opencode-go" && GetInputPrice(item) <= 0;
                var context = ReadContext(item);
                result.Add(new AgentModelInfo($"{provider}/{id}", name, free, context));
            }
            return result.OrderByDescending(x => x.IsFree).ThenBy(x => x.Title, StringComparer.OrdinalIgnoreCase).ToList();
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or TaskCanceledException)
        {
            return [];
        }
    }

    private static string? GetString(JsonElement element, string name)
        => element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;

    private static decimal GetInputPrice(JsonElement item)
    {
        if (!item.TryGetProperty("cost", out var cost)) return decimal.MaxValue;
        var entry = cost.ValueKind == JsonValueKind.Array ? cost.EnumerateArray().FirstOrDefault() : cost;
        if (!entry.TryGetProperty("input", out var input)) return decimal.MaxValue;
        if (input.ValueKind == JsonValueKind.Number && input.TryGetDecimal(out var price)) return price;
        if (input.ValueKind == JsonValueKind.Object)
        {
            if (input.TryGetProperty("price", out var nested) && nested.ValueKind == JsonValueKind.Number &&
                nested.TryGetDecimal(out var nestedPrice)) return nestedPrice;
            if (input.TryGetProperty("input", out var inner) && inner.ValueKind == JsonValueKind.Number &&
                inner.TryGetDecimal(out var innerPrice)) return innerPrice;
        }
        return decimal.MaxValue;
    }

    private static int ReadContext(JsonElement item)
    {
        if (item.TryGetProperty("limit", out var limit) && limit.ValueKind == JsonValueKind.Object &&
            limit.TryGetProperty("context", out var context) && context.ValueKind == JsonValueKind.Number &&
            context.TryGetInt32(out var value)) return value;
        return 0;
    }

    public async Task<AgentReply> Prompt(string text, CancellationToken ct = default)
    {
        _log.Add($"prompt: {Truncate(text)}");
        if (!await IsAvailableAsync(ct))
            return new AgentReply("Сервис OpenCode не найден. Запустите `opencode serve --service`.", null, false);

        try
        {
            _sessionId ??= await CreateSession(ct);
            var url = $"{_baseUrl}/api/session/{_sessionId}/prompt";
            // OpenCode 2.x ожидает {"text": ...}, 1.x — массив parts.
            using var response = await _http.PostAsJsonAsync(url, new { text }, ct);
            var body = await response.Content.ReadAsStringAsync(ct);
            if (response.StatusCode == System.Net.HttpStatusCode.BadRequest)
            {
                var legacy = new { parts = new[] { new { type = "text", text } } };
                using var fallback = await _http.PostAsJsonAsync(url, legacy, ct);
                body = await fallback.Content.ReadAsStringAsync(ct);
                if (!fallback.IsSuccessStatusCode)
                    return new AgentReply($"OpenCode вернул {fallback.StatusCode}: {Truncate(body)}", null, false);
            }
            else if (!response.IsSuccessStatusCode)
            {
                return new AgentReply($"OpenCode вернул {response.StatusCode}: {Truncate(body)}", null, false);
            }

            var answer = IsAsyncPromptResponse(body)
                ? await ReadAssistantReply(_sessionId, ct)
                : ExtractText(body);
            var yaml = ExtractYaml(answer);
            var needsConfirmation = yaml is not null || answer.Contains("apply", StringComparison.OrdinalIgnoreCase);
            _log.Add($"reply: {Truncate(answer)}");
            return new AgentReply(answer, yaml, needsConfirmation);
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or TaskCanceledException)
        {
            return new AgentReply($"Ошибка связи с OpenCode: {ex.Message}", null, false);
        }
    }

    public Task AcceptGraphSuggestion(string yaml, CancellationToken ct = default)
    {
        var issues = _serializer.Validate(yaml);
        if (issues.Any(i => i.IsError))
            throw new InvalidOperationException(string.Join("; ", issues.Select(i => i.Message)));
        _log.Add("graph suggestion accepted by user");
        return Task.CompletedTask;
    }

    private async Task<string> CreateSession(CancellationToken ct)
    {
        var payload = string.IsNullOrWhiteSpace(_model)
            ? new Dictionary<string, object?>()
            : new Dictionary<string, object?> { ["model"] = _model };
        using var response = await _http.PostAsJsonAsync($"{_baseUrl}/api/session", payload, ct);
        var body = await response.Content.ReadAsStringAsync(ct);
        response.EnsureSuccessStatusCode();
        using var json = JsonDocument.Parse(body);
        var root = Unwrap(json.RootElement);
        return root.TryGetProperty("id", out var id)
            ? id.GetString() ?? Guid.NewGuid().ToString("N")
            : Guid.NewGuid().ToString("N");
    }

    /// <summary>В OpenCode 2.x prompt возвращает сообщение пользователя, ответ приходит позже.</summary>
    private static bool IsAsyncPromptResponse(string body)
    {
        try
        {
            using var doc = JsonDocument.Parse(body);
            var root = Unwrap(doc.RootElement);
            return root.TryGetProperty("type", out var type) && type.GetString() == "user";
        }
        catch (JsonException)
        {
            return false;
        }
    }

    private async Task<string> ReadAssistantReply(string sessionId, CancellationToken ct)
    {
        try
        {
            using var wait = await _http.PostAsJsonAsync(
                $"{_baseUrl}/api/experimental/session/{sessionId}/wait", new { }, ct);
            using var messages = await _http.GetAsync($"{_baseUrl}/api/session/{sessionId}/message", ct);
            var body = await messages.Content.ReadAsStringAsync(ct);
            if (!messages.IsSuccessStatusCode) return string.Empty;

            using var doc = JsonDocument.Parse(body);
            var array = doc.RootElement.ValueKind == JsonValueKind.Object &&
                        doc.RootElement.TryGetProperty("data", out var data) &&
                        data.ValueKind == JsonValueKind.Array
                ? data
                : doc.RootElement;
            if (array.ValueKind != JsonValueKind.Array) return string.Empty;

            foreach (var message in array.EnumerateArray())
            {
                if (!message.TryGetProperty("type", out var type) || type.GetString() != "assistant")
                    continue;
                if (message.TryGetProperty("content", out var content) && content.ValueKind == JsonValueKind.Array)
                    return string.Join("\n", content.EnumerateArray()
                        .Where(p => p.ValueKind == JsonValueKind.Object &&
                                    p.TryGetProperty("type", out var t) && t.GetString() == "text" &&
                                    p.TryGetProperty("text", out var v) && v.ValueKind == JsonValueKind.String)
                        .Select(p => p.GetProperty("text").GetString() ?? string.Empty));
                if (message.TryGetProperty("parts", out _))
                    return ExtractText(message.GetRawText());
            }
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or TaskCanceledException)
        {
            return string.Empty;
        }
        return string.Empty;
    }

    /// <summary>OpenCode 2.x оборачивает ответы в {"data": ...}; 1.x возвращает объект напрямую.</summary>
    private static JsonElement Unwrap(JsonElement root)
        => root.ValueKind == JsonValueKind.Object && root.TryGetProperty("data", out var data) &&
           data.ValueKind == JsonValueKind.Object
            ? data
            : root;

    private static string ExtractText(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var root = Unwrap(doc.RootElement);
        if (root.TryGetProperty("parts", out var parts) && parts.ValueKind == JsonValueKind.Array)
            return string.Join("\n", parts.EnumerateArray()
                .Where(p => p.ValueKind == JsonValueKind.Object &&
                            p.TryGetProperty("text", out var t) && t.ValueKind == JsonValueKind.String)
                .Select(p => p.GetProperty("text").GetString() ?? string.Empty));
        if (root.TryGetProperty("content", out var content) && content.ValueKind == JsonValueKind.Array)
            return string.Join("\n", content.EnumerateArray()
                .Where(p => p.ValueKind == JsonValueKind.Object &&
                            p.TryGetProperty("type", out var k) && k.GetString() == "text" &&
                            p.TryGetProperty("text", out var v) && v.ValueKind == JsonValueKind.String)
                .Select(p => p.GetProperty("text").GetString() ?? string.Empty));
        if (root.TryGetProperty("text", out var text))
            return text.GetString() ?? string.Empty;
        return json;
    }

    private static string? ExtractYaml(string text)
    {
        var start = text.IndexOf("```yaml", StringComparison.OrdinalIgnoreCase);
        start = start < 0 ? text.IndexOf("```yml", StringComparison.OrdinalIgnoreCase) : start;
        if (start < 0) return null;
        start = text.IndexOf('\n', start) + 1;
        var end = text.IndexOf("```", start, StringComparison.Ordinal);
        return end > start ? text[start..end].Trim() : null;
    }

    private static string Truncate(string value) => value.Length <= 500 ? value : value[..500] + "…";

    public void Dispose() => _http.Dispose();
}
