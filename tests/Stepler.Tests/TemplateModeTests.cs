using Stepler.Core.Models;
using Stepler.Core.Services;

namespace Stepler.Tests;

public class TemplateModeTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "stepler-template-" + Guid.NewGuid().ToString("N"));

    public TemplateModeTests()
    {
        Directory.CreateDirectory(_root);
        File.WriteAllText(Path.Combine(_root, "old_a.txt"), "x");
    }

    [Fact]
    public void NameRule_TemplateMode_ProducesPlan()
    {
        var graph = new GraphModel
        {
            Nodes =
            [
                new GraphNode { Id = "n1", Type = NodeType.FolderSource,
                    Params = new Dictionary<string, object?> { ["root"] = _root, ["recursive"] = true } },
                new GraphNode { Id = "n2", Type = NodeType.NameRule,
                    Params = new Dictionary<string, object?> { ["mode"] = "template", ["template"] = "{name}_{index}" } },
                new GraphNode { Id = "n3", Type = NodeType.Output, Params = [] },
            ],
            Edges = [new GraphEdge { From = "n1", To = "n2" }, new GraphEdge { From = "n2", To = "n3" }],
        };
        var plan = Assert.Single(new GraphExecutor(new FileScanner()).Execute(graph, [Path.Combine(_root, "old_a.txt")]));
        Assert.True(plan.IsChanged);
        Assert.Contains("_1", plan.PathAfter, StringComparison.Ordinal);
    }

    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true);
    }
}
