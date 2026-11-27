using Stepler.Core.Interfaces;
using Stepler.Core.Models;
using YamlDotNet.Core;
using YamlDotNet.Serialization;
using YamlDotNet.Serialization.NamingConventions;

namespace Stepler.Core.Services;

public sealed class YamlGraphSerializer : IGraphSerializer
{
    private readonly ISerializer _serializer = new SerializerBuilder()
        .WithNamingConvention(CamelCaseNamingConvention.Instance)
        .Build();

    private readonly IDeserializer _deserializer = new DeserializerBuilder()
        .WithNamingConvention(CamelCaseNamingConvention.Instance)
        .IgnoreUnmatchedProperties()
        .Build();

    public GraphModel ParseYaml(string yaml)
        => _deserializer.Deserialize<GraphModel>(yaml) ?? new GraphModel();

    public string ToYaml(GraphModel graph) => _serializer.Serialize(graph);

    public IReadOnlyList<ValidationIssue> Validate(string yaml)
    {
        var issues = new List<ValidationIssue>();
        GraphModel graph;
        try
        {
            graph = ParseYaml(yaml);
        }
        catch (YamlException ex)
        {
            issues.Add(new ValidationIssue("yaml", ex.Message, true));
            return issues;
        }

        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var node in graph.Nodes)
        {
            if (string.IsNullOrWhiteSpace(node.Id))
                issues.Add(new ValidationIssue("nodes", "У узла отсутствует id.", true));
            else if (!ids.Add(node.Id))
                issues.Add(new ValidationIssue(node.Id, "Дублирующийся id узла.", true));
        }

        foreach (var edge in graph.Edges)
        {
            if (!ids.Contains(edge.From))
                issues.Add(new ValidationIssue(edge.From, "Ребро ссылается на несуществующий узел.", true));
            if (!ids.Contains(edge.To))
                issues.Add(new ValidationIssue(edge.To, "Ребро ссылается на несуществующий узел.", true));
        }

        if (HasCycle(graph))
            issues.Add(new ValidationIssue("edges", "Граф содержит цикл.", true));

        return issues;
    }

    private static bool HasCycle(GraphModel graph)
    {
        var ids = graph.Nodes.Select(n => n.Id).ToHashSet(StringComparer.Ordinal);
        var outgoing = ids.ToDictionary(id => id, _ => new List<string>(), StringComparer.Ordinal);
        foreach (var edge in graph.Edges.Where(e => ids.Contains(e.From) && ids.Contains(e.To)))
            outgoing[edge.From].Add(edge.To);

        var state = ids.ToDictionary(id => id, _ => 0, StringComparer.Ordinal);
        bool Visit(string id)
        {
            if (state[id] == 1) return true;
            if (state[id] == 2) return false;
            state[id] = 1;
            foreach (var next in outgoing[id])
                if (Visit(next)) return true;
            state[id] = 2;
            return false;
        }
        return ids.Any(Visit);
    }
}
