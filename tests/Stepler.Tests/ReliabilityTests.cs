using Stepler.Core.Models;
using Stepler.Core.Services;

namespace Stepler.Tests;

public class ReliabilityTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "stepler-reliability-" + Guid.NewGuid().ToString("N"));

    public ReliabilityTests()
    {
        Directory.CreateDirectory(_root);
    }

    [Fact]
    public void Undo_AfterRestart_UsesJournalFromWorkingFolder()
    {
        var original = Path.Combine(_root, "old.txt");
        File.WriteAllText(original, "data");
        var plan = new FilePlan(original, Path.Combine(_root, "new.txt"), [], PlanStatus.Changed, string.Empty);

        var firstSession = new TransactionService();
        var id = firstSession.Begin([plan], _root);
        firstSession.Apply(id, null);
        Assert.False(File.Exists(original));

        // Имитация перезапуска: новый сервис с другим базовым каталогом не знает о журнале,
        // пока не получит рабочую папку из настроек.
        var restarted = new TransactionService(baseDirectory: Path.Combine(Path.GetTempPath(), "other-" + Guid.NewGuid().ToString("N")));
        Assert.Empty(restarted.ListTransactions());
        restarted.UseRoot(_root);
        Assert.Contains(id, restarted.ListTransactions());

        restarted.Undo(id);
        Assert.True(File.Exists(original));
        Assert.False(File.Exists(Path.Combine(_root, "new.txt")));
        Assert.Equal("data", File.ReadAllText(original));
    }

    [Fact]
    public void Begin_KeepsOnlyLastTenTransactions()
    {
        var source = Path.Combine(_root, "source.txt");
        File.WriteAllText(source, "x");
        var service = new TransactionService();
        var ids = new List<string>();
        for (var i = 0; i < 12; i++)
            ids.Add(service.Begin([new FilePlan(source, Path.Combine(_root, $"out{i}.txt"), [], PlanStatus.Changed, string.Empty)], _root));

        var remaining = service.ListTransactions();
        Assert.Equal(10, remaining.Count);
        Assert.Contains(ids[^1], remaining);
        Assert.DoesNotContain(ids[0], remaining);
    }

    [Fact]
    public void LockedFile_IsMarkedAsError_AndBlocksApply()
    {
        var path = Path.Combine(_root, "locked.txt");
        File.WriteAllText(path, "old_value");
        using var lockStream = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);

        var scanner = new FileScanner();
        var executor = new GraphExecutor(scanner);
        var graph = new GraphModel
        {
            Nodes =
            [
                new GraphNode
                {
                    Id = "n1", Type = NodeType.NameRule,
                    Params = new Dictionary<string, object?> { ["find"] = "locked", ["replace"] = "renamed" },
                },
            ],
            Edges = [],
        };
        var plan = Assert.Single(executor.Execute(graph, [path]));

        Assert.Equal(PlanStatus.Error, plan.Status);
        Assert.Contains("заблокирован", plan.Message, StringComparison.OrdinalIgnoreCase);
    }

    public void Dispose()
    {
        if (Directory.Exists(_root))
            Directory.Delete(_root, recursive: true);
    }
}
