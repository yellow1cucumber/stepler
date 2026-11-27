using Stepler.Core.Models;
using Stepler.Core.Services;

namespace Stepler.Tests;

public class FolderRenameTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "stepler-folders-" + Guid.NewGuid().ToString("N"));

    public FolderRenameTests()
    {
        Directory.CreateDirectory(Path.Combine(_root, "old_dir"));
        File.WriteAllText(Path.Combine(_root, "old_dir", "report.txt"), "old_value");
    }

    [Fact]
    public void GraphExecutor_RenamesParentFolder_WhenFlagEnabled()
    {
        var graph = new GraphModel
        {
            Nodes =
            [
                new GraphNode { Id = "n1", Type = NodeType.NameRule,
                    Params = new Dictionary<string, object?>
                    {
                        ["find"] = "old_", ["replace"] = "new_", ["applyToParent"] = true,
                        ["applyToName"] = false, ["applyToExtension"] = false,
                    } },
            ],
            Edges = [],
        };
        var file = Path.Combine(_root, "old_dir", "report.txt");
        var plan = Assert.Single(new GraphExecutor(new FileScanner()).Execute(graph, [file]));

        Assert.Equal(Path.Combine(_root, "new_dir", "report.txt"), plan.PathAfter);
        Assert.Equal(PlanStatus.Changed, plan.Status);
    }

    [Fact]
    public void Transaction_ApplyUndoRedo_RenamesParentFolder()
    {
        var before = Path.Combine(_root, "old_dir", "report.txt");
        var after = Path.Combine(_root, "new_dir", "report.txt");
        var plans = new[]
        {
            new FilePlan(before, after, [], PlanStatus.Changed, null),
        };
        var service = new TransactionService();
        var id = service.Begin(plans, _root);

        service.Apply(id, null);
        Assert.True(File.Exists(after));
        Assert.False(Directory.Exists(Path.Combine(_root, "old_dir")));

        service.Undo(id);
        Assert.True(File.Exists(before));
        Assert.False(Directory.Exists(Path.Combine(_root, "new_dir")));

        service.Redo(id);
        Assert.True(File.Exists(after));
        Assert.False(Directory.Exists(Path.Combine(_root, "old_dir")));
        Assert.Equal("old_value", File.ReadAllText(after));
    }

    public void Dispose()
    {
        if (Directory.Exists(_root))
            Directory.Delete(_root, recursive: true);
    }
}
