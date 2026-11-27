using Stepler.Core.Models;
using Stepler.Core.Services;

namespace Stepler.Tests;

public class CoreTests
{
    [Fact]
    public void ExecutionOrder_RespectsEdges_AndSkipsDisabled()
    {
        var graph = new GraphModel
        {
            Nodes =
            [
                new GraphNode { Id = "a", Type = NodeType.FolderSource },
                new GraphNode { Id = "b", Type = NodeType.NameRule },
                new GraphNode { Id = "c", Type = NodeType.ContentRule, Enabled = false },
                new GraphNode { Id = "d", Type = NodeType.Output },
            ],
            Edges =
            [
                new GraphEdge { From = "a", To = "b" },
                new GraphEdge { From = "b", To = "c" },
                new GraphEdge { From = "c", To = "d" },
                new GraphEdge { From = "a", To = "d" },
            ],
        };

        var order = new GraphExecutor(new FileScanner()).GetExecutionOrder(graph);
        Assert.Equal(["a", "b", "d"], order.Select(n => n.Id));
    }

    [Fact]
    public void ExecutionOrder_RejectsCycle()
    {
        var graph = new GraphModel
        {
            Nodes = [new GraphNode { Id = "a" }, new GraphNode { Id = "b" }],
            Edges = [new GraphEdge { From = "a", To = "b" }, new GraphEdge { From = "b", To = "a" }],
        };
        Assert.Throws<InvalidOperationException>(() => new GraphExecutor(new FileScanner()).GetExecutionOrder(graph));
    }

    [Fact]
    public void Yaml_RoundTrip_PreservesNodesAndPosition()
    {
        var graph = new GraphModel
        {
            Nodes =
            [
                new GraphNode { Id = "n1", Type = NodeType.NameRule, X = 40, Y = 80,
                    Params = new Dictionary<string, object?> { ["find"] = "old_", ["replace"] = "new_", ["regex"] = true } },
            ],
            Edges = [],
        };
        var serializer = new YamlGraphSerializer();
        var yaml = serializer.ToYaml(graph);
        var restored = serializer.ParseYaml(yaml);

        Assert.DoesNotContain(serializer.Validate(yaml), i => i.IsError);
        Assert.Single(restored.Nodes);
        Assert.Equal(40, restored.Nodes[0].X);
        Assert.Equal(80, restored.Nodes[0].Y);
        Assert.Equal("old_", restored.Nodes[0].Param("find"));
        Assert.True(restored.Nodes[0].ParamBool("regex"));
    }

    [Fact]
    public void RegexPreview_ShowsMatchesGroupsAndReplacement()
    {
        var result = new RegexPreviewService().Preview(
            @"(?<word>old)_(?<num>\d+)",
            new RegexFlags { IgnoreCase = true },
            "old_12 and OLD_7",
            "${word}-${num}");

        Assert.True(result.Success);
        Assert.Equal(2, result.Matches.Count);
        Assert.Equal("old-12 and OLD-7", result.Replaced);
        Assert.Equal(["12", "7"], result.Matches.Select(m => m.Groups[1]));
    }

    [Fact]
    public void RegexPreview_RejectsLongSample()
    {
        var result = new RegexPreviewService().Preview("a", new RegexFlags(), new string('a', 65 * 1024), "b");
        Assert.False(result.Success);
        Assert.Contains("слишком длинный", result.Error, StringComparison.OrdinalIgnoreCase);
    }
}
