using Stepler.Core.Models;

namespace Stepler.Core.Interfaces;

public interface INameRule
{
    string Id { get; }
    string Apply(string fileNameWithoutExtension, string extension);
}

public interface IContentRule
{
    string Id { get; }
    RuleSpec Spec { get; }
    string Apply(string text);
}

public interface IContentHandler
{
    bool CanHandle(string extension);
    DocumentStructure Parse(string path, CancellationToken ct);
    IReadOnlyList<ContentEdit> ComputeEdits(DocumentStructure doc, IReadOnlyList<IContentRule> rules, CancellationToken ct);
    void WriteEdits(string sourcePath, string tempPath, IReadOnlyList<ContentEdit> edits);
}

public interface IFileScanner
{
    IReadOnlyList<string> Scan(
        string root,
        IReadOnlyCollection<string>? extensions = null,
        CancellationToken ct = default,
        int maxDepth = int.MaxValue,
        IReadOnlyCollection<string>? excludeGlobs = null);
}

public interface IGraphSerializer
{
    GraphModel ParseYaml(string yaml);
    string ToYaml(GraphModel graph);
    IReadOnlyList<ValidationIssue> Validate(string yaml);
}

public interface IGraphExecutor
{
    IReadOnlyList<GraphNode> GetExecutionOrder(GraphModel graph);
    IReadOnlyList<FilePlan> Execute(GraphModel graph, IEnumerable<string> files, CancellationToken ct = default);
}

public interface IRegexPreviewService
{
    RegexPreviewResult Preview(string pattern, RegexFlags flags, string sample, string replacement, CancellationToken ct = default);
}

/// <summary>Загружает таблицу соответствий «было → стало» из CSV или XLSX.</summary>
public interface IMappingTableLoader
{
    IReadOnlyDictionary<string, string> Load(string path, CancellationToken ct = default);
}

public interface ITransactionService
{
    string Begin(IReadOnlyList<FilePlan> plans, string root);
    void Apply(string transactionId, IProgress<ApplyProgress>? progress, CancellationToken ct = default);
    void Undo(string transactionId);
    void Redo(string transactionId);
    IReadOnlyList<string> ListTransactions();
    void UseRoot(string root);
    void SetKeepTransactions(int count);
}

public interface IAgentBridge
{
    void ConfigureConnection(string baseUrl, string username, string password, string? model = null);
    Task<bool> IsAvailableAsync(CancellationToken ct = default);
    Task<IReadOnlyList<AgentModelInfo>> GetModelsAsync(CancellationToken ct = default);
    Task<AgentReply> Prompt(string text, CancellationToken ct = default);
    Task AcceptGraphSuggestion(string yaml, CancellationToken ct = default);
}
