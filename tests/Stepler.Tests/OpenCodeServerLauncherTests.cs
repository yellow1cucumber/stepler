using Stepler.Agent;
using Stepler.Core.Interfaces;
using Stepler.Core.Models;

namespace Stepler.Tests;

public class OpenCodeServerLauncherTests
{
    [Fact]
    public async Task AlreadyRunningServer_IsNotStartedAgain()
    {
        var bridge = new StubAgentBridge { Available = true };
        using var launcher = new OpenCodeServerLauncher(bridge);

        var result = await launcher.StartAsync("http://127.0.0.1:4096");

        Assert.Equal(OpenCodeServerStartResult.AlreadyRunning, result);
        Assert.Null(launcher.OwnedProcess);
    }

    [Fact]
    public async Task RemoteServer_IsNotStartedByApplication()
    {
        var bridge = new StubAgentBridge { Available = false };
        using var launcher = new OpenCodeServerLauncher(bridge);

        var result = await launcher.StartAsync("https://agent.example.com:4096");

        Assert.Equal(OpenCodeServerStartResult.RemoteSkipped, result);
        Assert.Null(launcher.OwnedProcess);
    }

    private sealed class StubAgentBridge : IAgentBridge
    {
        public bool Available { get; set; }

        public void ConfigureConnection(string baseUrl, string username, string password, string? model = null)
        {
        }

        public Task<bool> IsAvailableAsync(CancellationToken ct = default)
            => Task.FromResult(Available);

        public Task<IReadOnlyList<AgentModelInfo>> GetModelsAsync(CancellationToken ct = default)
            => Task.FromResult<IReadOnlyList<AgentModelInfo>>([]);

        public Task<AgentReply> Prompt(string text, CancellationToken ct = default)
            => Task.FromResult(new AgentReply(string.Empty, null, false));

        public Task AcceptGraphSuggestion(string yaml, CancellationToken ct = default)
            => Task.CompletedTask;
    }
}
