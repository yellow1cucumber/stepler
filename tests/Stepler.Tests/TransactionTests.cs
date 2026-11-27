using Stepler.Core.Models;
using Stepler.Core.Services;
using Stepler.Documents;

namespace Stepler.Tests;

public class TransactionTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "stepler-tests-" + Guid.NewGuid().ToString("N"));

    public TransactionTests() => Directory.CreateDirectory(_root);

    [Fact]
    public void ApplyUndoRedo_RestoresNamesAndContent()
    {
        var original = Path.Combine(_root, "old_report.txt");
        var renamed = Path.Combine(_root, "new_report.txt");
        File.WriteAllText(original, "old_value here");

        var spec = new RuleSpec("r1", "old_", "new_", false);
        var edit = new ContentEdit("line[0]", "old_value here", "new_value here", "r1", spec);
        var plan = new FilePlan(original, renamed, [edit], PlanStatus.Changed, null);

        var service = new TransactionService([new TextContentHandler()]);
        var id = service.Begin([plan], _root);
        service.Apply(id, null);

        Assert.False(File.Exists(original));
        Assert.True(File.Exists(renamed));
        Assert.Equal("new_value here", File.ReadAllText(renamed));

        service.Undo(id);
        Assert.True(File.Exists(original));
        Assert.False(File.Exists(renamed));
        Assert.Equal("old_value here", File.ReadAllText(original));

        service.Redo(id);
        Assert.False(File.Exists(original));
        Assert.Equal("new_value here", File.ReadAllText(renamed));
    }

    [Fact]
    public void TextHandler_PreservesLineEndings()
    {
        var path = Path.Combine(_root, "lines.txt");
        File.WriteAllText(path, "old a\r\nold b\nold c");
        var handler = new TextContentHandler();
        var doc = handler.Parse(path, CancellationToken.None);
        var rule = new ContentRule(new RuleSpec("r", "old", "new", false));

        var edits = handler.ComputeEdits(doc, [rule], CancellationToken.None);
        Assert.Equal(3, edits.Count);
        var target = Path.Combine(_root, "lines-out.txt");
        handler.WriteEdits(path, target, edits);
        Assert.Equal("new a\r\nnew b\nnew c", File.ReadAllText(target));
    }

    public void Dispose()
    {
        if (Directory.Exists(_root))
            Directory.Delete(_root, recursive: true);
    }
}
