using System.Collections.Concurrent;
using System.IO;
using System.Text.RegularExpressions;
using Stepler.Core.Interfaces;
using Stepler.Core.Models;

namespace Stepler.Core.Services;

public sealed class GraphExecutor : IGraphExecutor
{
    private static readonly HashSet<char> InvalidNameChars = [.. Path.GetInvalidFileNameChars()];
    private static readonly HashSet<string> ReservedNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "CON", "PRN", "AUX", "NUL", "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
        "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9",
    };

    private const int CacheLimit = 1024;

    private readonly IFileScanner _scanner;
    private readonly IReadOnlyDictionary<string, IContentHandler> _handlers;
    private readonly IMappingTableLoader? _mappingLoader;
    private readonly ConcurrentDictionary<string, CachedDocument> _cache = new(StringComparer.OrdinalIgnoreCase);

    public GraphExecutor(
        IFileScanner scanner,
        IEnumerable<IContentHandler>? handlers = null,
        IMappingTableLoader? mappingLoader = null)
    {
        _scanner = scanner;
        _handlers = handlers?.ToDictionary(h => h.GetType().Name, StringComparer.OrdinalIgnoreCase)
            ?? new Dictionary<string, IContentHandler>(StringComparer.OrdinalIgnoreCase);
        _mappingLoader = mappingLoader;
    }

    public IReadOnlyList<GraphNode> GetExecutionOrder(GraphModel graph)
    {
        var nodes = graph.Nodes.Where(n => n.Enabled).ToList();
        var byId = nodes.ToDictionary(n => n.Id, StringComparer.Ordinal);
        var edges = graph.Edges
            .Where(e => byId.ContainsKey(e.From) && byId.ContainsKey(e.To))
            .ToList();

        var indegree = nodes.ToDictionary(n => n.Id, _ => 0, StringComparer.Ordinal);
        var outgoing = nodes.ToDictionary(n => n.Id, _ => new List<string>(), StringComparer.Ordinal);
        foreach (var edge in edges)
        {
            indegree[edge.To]++;
            outgoing[edge.From].Add(edge.To);
        }

        var queue = new Queue<GraphNode>(nodes.Where(n => indegree[n.Id] == 0));
        var ordered = new List<GraphNode>();
        while (queue.Count > 0)
        {
            var node = queue.Dequeue();
            ordered.Add(node);
            foreach (var next in outgoing[node.Id])
            {
                if (--indegree[next] == 0)
                    queue.Enqueue(byId[next]);
            }
        }

        if (ordered.Count != nodes.Count)
            throw new InvalidOperationException("Граф содержит цикл. Уберите замкнутую связь между узлами.");

        return ordered;
    }

    public IReadOnlyList<FilePlan> Execute(GraphModel graph, IEnumerable<string> files, CancellationToken ct = default)
    {
        var order = GetExecutionOrder(graph);
        var source = order.FirstOrDefault(n => n.Type == NodeType.FolderSource);
        var roots = order.Where(n => n.Type == NodeType.FolderSource).Select(n => n.Param("root")).ToList();
        var filters = order.Where(n => n.Type == NodeType.Filter).ToList();
        var nameRules = order.Where(n => n.Type == NodeType.NameRule && n.Enabled)
            .Select(n => new NameRuleTransformer(WithMapping(n))).ToList();
        var contentRules = order.Where(n => n.Type == NodeType.ContentRule && n.Enabled)
            .Select(n => new ContentRule(ToRuleSpec(n)))
            .Cast<IContentRule>().ToList();
        var disabledContentRules = graph.Nodes.Where(n => n.Type == NodeType.ContentRule && !n.Enabled)
            .Select(n => new ContentRule(ToRuleSpec(n))).Cast<IContentRule>().ToList();

        var scope = order.Where(n => n.Type == NodeType.ContentRule)
            .SelectMany(n => n.Params.TryGetValue("scope", out var s) && s is IEnumerable<object?> list
                ? list.Select(x => Convert.ToString(x) ?? string.Empty)
                : (n.Param("scope").Split(['|', ',', ' ', '\t'], StringSplitOptions.RemoveEmptyEntries)))
            .Select(x => x.Trim().ToLowerInvariant())
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var input = files.ToList();
        var rootPath = roots.FirstOrDefault(r => !string.IsNullOrWhiteSpace(r));
        if (source is not null && !string.IsNullOrWhiteSpace(rootPath) && input.Count == 0)
            input = _scanner.Scan(rootPath, scope.Count > 0 ? scope.Select(x => "." + x.TrimStart('.')).ToArray() : null, ct).ToList();
        if (string.IsNullOrWhiteSpace(rootPath) && input.Count > 0)
            rootPath = CommonRoot(input);

        var include = filters
            .Where(f => f.ParamBool("enabled", true))
            .Select(f => f.Param("pattern"))
            .Where(p => !string.IsNullOrWhiteSpace(p))
            .ToList();
        if (include.Count > 0)
        {
            input = input.Where(path => include.Any(p => GlobMatches(p, Path.GetFileName(path)))).ToList();
        }

        var plans = new FilePlan[input.Count];
        var options = new ParallelOptions
        {
            CancellationToken = ct,
            MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount),
        };
        Parallel.ForEachAsync(Enumerable.Range(0, input.Count), options, async (i, token) =>
        {
            plans[i] = await Task.Run(
                () => BuildPlan(input[i], rootPath, nameRules, contentRules, token, disabledContentRules),
                CancellationToken.None);
        }).GetAwaiter().GetResult();

        var result = plans.ToList();
        Validate(result, input);
        return result;
    }

    private Dictionary<string, object?> WithMapping(GraphNode node)
    {
        var parameters = new Dictionary<string, object?>(node.Params, StringComparer.Ordinal);
        var file = node.Param("mappingFile");
        if (string.IsNullOrWhiteSpace(file)) return parameters;
        if (_mappingLoader is null)
            throw new InvalidDataException($"Узел '{node.Id}' использует таблицу соответствий, но загрузчик не настроен.");
        parameters["mapping"] = _mappingLoader.Load(file);
        return parameters;
    }

    private sealed record CachedDocument(
        DateTimeOffset LastWriteUtc, long Length, IContentHandler Handler, DocumentStructure Document);

    private DocumentStructure GetCached(IContentHandler handler, string path, CancellationToken ct)
    {
        var info = new FileInfo(path);
        var stamp = new DateTimeOffset(info.LastWriteTimeUtc, TimeSpan.Zero);
        if (_cache.TryGetValue(path, out var cached) &&
            cached.Handler == handler && cached.LastWriteUtc == stamp && cached.Length == info.Length)
            return cached.Document;

        var parsed = handler.Parse(path, ct);
        _cache[path] = new CachedDocument(stamp, info.Length, handler, parsed);
        if (_cache.Count > CacheLimit)
            _cache.Clear();
        return parsed;
    }

    private FilePlan BuildPlan(
        string path,
        string? rootPath,
        IReadOnlyList<NameRuleTransformer> nameRules,
        IReadOnlyList<IContentRule> contentRules,
        CancellationToken ct,
        IReadOnlyList<IContentRule> disabledContentRules)
    {
        var directory = Path.GetDirectoryName(path) ?? string.Empty;
        var segments = RelativeSegments(directory, rootPath);
        var name = Path.GetFileNameWithoutExtension(path);
        var extension = Path.GetExtension(path);
        var afterName = name;
        var afterExt = extension;

        foreach (var rule in nameRules)
        {
            afterName = rule.Apply(afterName, afterExt, segments.LastOrDefault() ?? string.Empty);
            afterExt = rule.ApplyToExtension(afterExt);
            for (var i = 0; i < segments.Length; i++)
                segments[i] = rule.ApplyToParent(segments[i]);
        }

        string newDirectory;
        if (segments.Length == 0)
            newDirectory = directory;
        else if (!string.IsNullOrWhiteSpace(rootPath))
            newDirectory = Path.Combine([rootPath, .. segments]);
        else
            newDirectory = ReplaceLastSegment(directory, segments[^1]);
        var newPath = Path.Combine(newDirectory, afterName + afterExt);

        var edits = new List<ContentEdit>();
        string? message = null;
        if (contentRules.Count > 0 || disabledContentRules.Count > 0)
        {
            var handler = _handlers.Values.FirstOrDefault(h => h.CanHandle(extension));
            if (handler is not null)
            {
                try
                {
                    var doc = GetCached(handler, path, ct);
                    edits = handler.ComputeEdits(doc, contentRules, ct).ToList();
                    if (disabledContentRules.Count > 0)
                        message = "Отключённые правила содержимого пропущены.";
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
                {
                    return new FilePlan(path, newPath, [], PlanStatus.Error, $"Не удалось прочитать документ: {ex.Message}");
                }
            }
            else
            {
                message = $"Нет обработчика для '{extension}'.";
            }
        }

        var status = edits.Count > 0 || !string.Equals(path, newPath, StringComparison.OrdinalIgnoreCase)
            ? PlanStatus.Changed
            : PlanStatus.Ok;
        return new FilePlan(path, newPath, edits, status, message);
    }

    private static void Validate(List<FilePlan> plans, IReadOnlyList<string> input)
    {
        var targets = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var sources = new HashSet<string>(input, StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < plans.Count; i++)
        {
            var plan = plans[i];
            var reason = ValidateName(plan.PathAfter);
            if (reason is not null)
            {
                plans[i] = plan with { Status = PlanStatus.Error, Message = reason };
                continue;
            }

            if (plan.IsChanged && IsLocked(plan.PathBefore))
            {
                plans[i] = plan with
                {
                    Status = PlanStatus.Error,
                    Message = "Файл заблокирован другим процессом и не может быть изменён.",
                };
                continue;
            }

            if (targets.TryGetValue(plan.PathAfter, out var other))
            {
                plans[i] = plan with
                {
                    Status = PlanStatus.Conflict,
                    Message = $"Коллизия: другой файл уже занимает этот путь ({Path.GetFileName(other)}).",
                };
                continue;
            }
            targets[plan.PathAfter] = plan.PathBefore;

            if (!string.Equals(plan.PathBefore, plan.PathAfter, StringComparison.OrdinalIgnoreCase) &&
                File.Exists(plan.PathAfter) && !sources.Contains(plan.PathAfter))
            {
                plans[i] = plan with
                {
                    Status = PlanStatus.Conflict,
                    Message = "Целевой файл уже существует и не входит в обрабатываемый набор.",
                };
            }
        }
    }

    private static bool IsLocked(string path)
    {
        if (!File.Exists(path)) return false;
        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
            return false;
        }
        catch (IOException) { return true; }
        catch (UnauthorizedAccessException) { return true; }
    }

    private static string? ValidateName(string path)
    {
        var segments = path.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        foreach (var segment in segments)
        {
            if (segment.Length == 0 || segment is "." or "..")
                return "Путь содержит пустой сегмент или выход за каталог.";
            if (segment.EndsWith(":", StringComparison.Ordinal)) // буква диска
                continue;
            if (segment.Any(ch => InvalidNameChars.Contains(ch)))
                return "Имя содержит недопустимые для Windows символы.";
            var nameOnly = Path.GetFileNameWithoutExtension(segment);
            if (ReservedNames.Contains(nameOnly))
                return $"Зарезервированное имя Windows: {nameOnly}.";
        }
        return path.Length > 260 ? "Длина пути превышает 260 символов (включите long-path)." : null;
    }

    /// <summary>Общий предок входных файлов — корень, который сам не переименовывается.</summary>
    private static string? CommonRoot(IReadOnlyList<string> paths)
    {
        var candidate = Path.GetDirectoryName(Path.GetFullPath(paths[0])) ?? string.Empty;
        if (candidate.Length == 0) return null;
        foreach (var path in paths.Skip(1))
        {
            var directory = Path.GetDirectoryName(Path.GetFullPath(path)) ?? string.Empty;
            while (directory.Length > 0 &&
                   !directory.Equals(candidate, StringComparison.OrdinalIgnoreCase) &&
                   !directory.StartsWith(candidate + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) &&
                   !directory.StartsWith(candidate + Path.AltDirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            {
                var parent = Path.GetDirectoryName(candidate);
                if (string.IsNullOrEmpty(parent) || parent == candidate) return null;
                candidate = parent;
            }
        }
        // Если все файлы лежат в одной папке, корнем считаем её родителя —
        // иначе не останется ни одного сегмента, который можно переименовать.
        if (paths.All(p => string.Equals(
                Path.GetDirectoryName(Path.GetFullPath(p)), candidate, StringComparison.OrdinalIgnoreCase)))
        {
            var parent = Path.GetDirectoryName(candidate);
            if (!string.IsNullOrEmpty(parent) && parent != candidate) candidate = parent;
        }
        return candidate;
    }

    /// <summary>Сегменты папок ниже корня; без корня — только ближайшая родительская папка.</summary>
    private static string[] RelativeSegments(string directory, string? rootPath)
    {
        if (!string.IsNullOrWhiteSpace(rootPath) && Path.IsPathRooted(directory))
        {
            var relative = Path.GetRelativePath(rootPath, directory);
            if (relative == ".") return [];
            if (!Path.IsPathRooted(relative) && !relative.StartsWith("..", StringComparison.Ordinal))
                return relative.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar,
                    StringSplitOptions.RemoveEmptyEntries);
        }
        var trimmed = directory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        var parent = Path.GetFileName(trimmed);
        return string.IsNullOrEmpty(parent) ? [] : [parent];
    }

    private static string ReplaceLastSegment(string directory, string newName)
    {
        var parent = Path.GetDirectoryName(directory);
        return string.IsNullOrEmpty(parent) ? newName : Path.Combine(parent, newName);
    }

    private static bool GlobMatches(string pattern, string value)
    {
        try
        {
            var regex = "^" + Regex.Escape(pattern).Replace("\\*", ".*").Replace("\\?", ".") + "$";
            return Regex.IsMatch(value, regex, RegexOptions.IgnoreCase, TimeSpan.FromMilliseconds(50));
        }
        catch (ArgumentException)
        {
            return value.Contains(pattern, StringComparison.OrdinalIgnoreCase);
        }
    }

    private static RuleSpec ToRuleSpec(GraphNode node) => new(
        node.Param("id", node.Id),
        node.Param("find"),
        node.Param("replace"),
        node.ParamBool("regex"),
        node.ParamBool("ignoreCase"),
        node.ParamBool("wholeWord"),
        node.ParamBool("multiline"),
        node.ParamBool("singleline"),
        node.Param("mode", "replace"));
}
