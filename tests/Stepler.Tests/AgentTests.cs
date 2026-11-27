using System.Net;
using System.Text;
using Stepler.Agent;
using Stepler.Core.Models;
using Stepler.Core.Services;

namespace Stepler.Tests;

public class AgentTests
{
    [Fact]
    public async Task Prompt_ExtractsYaml_AndAcceptanceRequiresValidGraph()
    {
        var serializer = new YamlGraphSerializer();
        var graph = new GraphModel
        {
            Nodes = [new GraphNode { Id = "n1", Type = NodeType.NameRule,
                Params = new Dictionary<string, object?> { ["find"] = "old_", ["replace"] = "new_" } }],
            Edges = [],
        };
        var yaml = serializer.ToYaml(graph);
        var promptBody = System.Text.Json.JsonSerializer.Serialize(new
        {
            parts = new[] { new { text = "Предлагаю граф:\n```yaml\n" + yaml + "\n```" } },
        });
        var handler = new FakeOpenCodeHandler(promptBody);
        using var http = new HttpClient(handler);
        using var bridge = new OpenCodeBridge(serializer, "http://localhost:1", http);

        Assert.True(await bridge.IsAvailableAsync());
        var reply = await bridge.Prompt("переименуй old_ в new_");

        Assert.NotNull(reply.SuggestedYaml);
        Assert.Contains("old_", reply.SuggestedYaml, StringComparison.Ordinal);
        Assert.True(reply.NeedsConfirmation);
        Assert.Contains(handler.Paths, p => p == "/api/session");
        Assert.Contains(handler.Paths, p => p.EndsWith("/prompt", StringComparison.Ordinal));

        await bridge.AcceptGraphSuggestion(reply.SuggestedYaml);
        Assert.Contains(bridge.Log, x => x == "graph suggestion accepted by user");
        var graphAfter = serializer.ParseYaml(reply.SuggestedYaml);
        Assert.Equal("n1", Assert.Single(graphAfter.Nodes).Id);

        await Assert.ThrowsAsync<InvalidOperationException>(() => bridge.AcceptGraphSuggestion("nodes: ["));
        Assert.DoesNotContain(bridge.Log, x => x.Contains("apply", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task Prompt_WhenServiceUnavailable_ReturnsGuidance_WithoutSession()
    {
        var handler = new FakeOpenCodeHandler("{}", available: false);
        using var http = new HttpClient(handler);
        using var bridge = new OpenCodeBridge(new YamlGraphSerializer(), "http://localhost:1", http);

        Assert.False(await bridge.IsAvailableAsync());
        var reply = await bridge.Prompt("сделай граф");
        Assert.Contains("opencode serve", reply.Text, StringComparison.OrdinalIgnoreCase);
        Assert.Null(reply.SuggestedYaml);
        Assert.Equal(2, handler.Paths.Count); // IsAvailable + проверка внутри Prompt
        Assert.DoesNotContain(handler.Paths, p => p.Contains("session", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Prompt_OpenCodeV2_WaitsForAssistantAndExtractsContentText()
    {
        var handler = new FakeV2Handler();
        using var http = new HttpClient(handler);
        using var bridge = new OpenCodeBridge(new YamlGraphSerializer(), "http://localhost:1", http);

        var reply = await bridge.Prompt("переименуй old_ в new_");

        Assert.Equal("V2_REPLY", reply.Text.Trim());
        Assert.Contains(handler.Paths, p => p == "/api/experimental/session/s2/wait");
        Assert.Contains(handler.Paths, p => p == "/api/session/s2/message");
        Assert.DoesNotContain(bridge.Log, x => x.Contains("apply", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task ConfigureConnection_UsesCustomUrlAndBasicAuth()
    {
        var handler = new AuthCapturingHandler();
        using var http = new HttpClient(handler);
        using var bridge = new OpenCodeBridge(new YamlGraphSerializer(), "http://localhost:1", http);

        bridge.ConfigureConnection("http://localhost:2", "tester", "secret");
        Assert.True(await bridge.IsAvailableAsync());

        var uri = Assert.Single(handler.Urls);
        Assert.Equal("http://localhost:2/api/info", uri.ToString());
        Assert.Equal(
            "Basic " + Convert.ToBase64String(Encoding.UTF8.GetBytes("tester:secret")),
            handler.Authorization);
    }

    private sealed class AuthCapturingHandler : HttpMessageHandler
    {
        public List<Uri> Urls { get; } = [];
        public string? Authorization { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Urls.Add(request.RequestUri!);
            Authorization = request.Headers.Authorization?.ToString();
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("{}", Encoding.UTF8, "application/json"),
            });
        }
    }

    private sealed class FakeV2Handler : HttpMessageHandler
    {
        public List<string> Paths { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var path = request.RequestUri!.AbsolutePath;
            Paths.Add(path);
            var body = path switch
            {
                "/api/info" => "{}",
                "/api/session" => "{\"data\":{\"id\":\"s2\"}}",
                "/api/session/s2/prompt" =>
                    "{\"data\":{\"id\":\"m1\",\"type\":\"user\",\"payload\":{\"text\":\"request\"}}}",
                "/api/experimental/session/s2/wait" => "{}",
                "/api/session/s2/message" =>
                    "{\"data\":[{\"type\":\"idle\"},{\"type\":\"assistant\",\"content\":[{\"type\":\"text\",\"text\":\"V2_REPLY\"}]}]}",
                _ => "{}",
            };
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(body, Encoding.UTF8, "application/json"),
            });
        }
    }

    private sealed class FakeOpenCodeHandler : HttpMessageHandler
    {
        private readonly string _promptBody;
        private readonly bool _available;

        public FakeOpenCodeHandler(string promptBody, bool available = true)
        {
            _promptBody = promptBody;
            _available = available;
        }

        public List<string> Paths { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var path = request.RequestUri!.AbsolutePath;
            Paths.Add(path);

            if (path == "/api/info")
                return new HttpResponseMessage(_available ? HttpStatusCode.OK : HttpStatusCode.ServiceUnavailable)
                {
                    Content = new StringContent("{}", Encoding.UTF8, "application/json"),
                };

            if (path == "/api/session")
                return Json("{\"id\":\"s1\"}");

            if (path.EndsWith("/prompt", StringComparison.Ordinal))
                return Json(_promptBody);

            return new HttpResponseMessage(HttpStatusCode.NotFound);
        }

        private static HttpResponseMessage Json(string body)
            => new(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
    }
}
