using System.Text;
using Stepler.Core.Interfaces;
using Stepler.Core.Models;
using Stepler.Core.Services;

namespace Stepler.Documents;

/// <summary>Обработчик текстовых файлов, кода и JSON. Сохраняет исходные переводы строк и BOM.</summary>
public sealed class TextContentHandler : IContentHandler
{
    private static readonly HashSet<string> Extensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".txt", ".md", ".json", ".xml", ".yaml", ".yml", ".csv", ".tsv", ".log", ".ini", ".config",
        ".cs", ".cpp", ".h", ".hpp", ".py", ".js", ".ts", ".jsx", ".tsx", ".java", ".go", ".rs",
        ".php", ".rb", ".sh", ".ps1", ".bat", ".sql", ".html", ".htm", ".css", ".scss", ".less",
    };

    public bool CanHandle(string extension) => Extensions.Contains(extension);

    public DocumentStructure Parse(string path, CancellationToken ct)
    {
        var (text, _) = ReadText(path);
        var doc = new DocumentStructure { Path = path };
        var tokens = SplitLines(text);
        for (var i = 0; i < tokens.Count; i++)
        {
            ct.ThrowIfCancellationRequested();
            doc.Roots.Add(new StructureNode
            {
                Path = $"line[{i}]",
                Display = $"Строка {i + 1}: {Trim(tokens[i].Value)}",
                OldValue = tokens[i].Value,
            });
        }
        return doc;
    }

    public IReadOnlyList<ContentEdit> ComputeEdits(DocumentStructure doc, IReadOnlyList<IContentRule> rules, CancellationToken ct)
    {
        var edits = new List<ContentEdit>();
        var deleteRules = rules.Where(r => r.Spec.Mode == "delete").ToList();
        foreach (var node in doc.Roots)
        {
            ct.ThrowIfCancellationRequested();
            var original = node.OldValue ?? string.Empty;
            var deleteRule = deleteRules.FirstOrDefault(r => RuleEngine.Matches(r.Spec, original));
            if (deleteRule is not null)
            {
                edits.Add(new ContentEdit(node.Path, original, string.Empty, deleteRule.Id, deleteRule.Spec, Delete: true));
                continue;
            }

            var current = original;
            IContentRule? last = null;
            foreach (var rule in rules)
                current = (last = rule).Apply(current);
            if (!string.Equals(original, current, StringComparison.Ordinal) && last is not null)
                edits.Add(new ContentEdit(node.Path, original, current, last.Id, last.Spec));
        }
        return edits;
    }

    public void WriteEdits(string sourcePath, string tempPath, IReadOnlyList<ContentEdit> edits)
    {
        var (text, encoding) = ReadText(sourcePath);
        var tokens = SplitLines(text);
        var byPath = edits.ToDictionary(e => e.NodePath, StringComparer.Ordinal);
        var result = new StringBuilder();
        for (var i = 0; i < tokens.Count; i++)
        {
            var token = tokens[i];
            if (byPath.TryGetValue($"line[{i}]", out var edit))
            {
                if (edit.Delete) continue;
                token = token with { Value = edit.NewValue };
            }
            result.Append(token.Value).Append(token.Delimiter);
        }
        File.WriteAllText(tempPath, result.ToString(), encoding);
    }

    private static (string Text, Encoding Encoding) ReadText(string path)
    {
        var bytes = File.ReadAllBytes(path);
        var encoding = DetectEncoding(bytes);
        return (encoding.GetString(bytes), encoding);
    }

    private static Encoding DetectEncoding(byte[] bytes)
    {
        if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF)
            return new UTF8Encoding(encoderShouldEmitUTF8Identifier: true);
        if (bytes.Length >= 2 && bytes[0] == 0xFF && bytes[1] == 0xFE)
            return new UnicodeEncoding(bigEndian: false, byteOrderMark: true);
        if (bytes.Length >= 2 && bytes[0] == 0xFE && bytes[1] == 0xFF)
            return new UnicodeEncoding(bigEndian: true, byteOrderMark: true);
        return new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
    }

    private static List<(string Value, string Delimiter)> SplitLines(string text)
    {
        var result = new List<(string, string)>();
        var start = 0;
        for (var i = 0; i < text.Length; i++)
        {
            if (text[i] != '\r' && text[i] != '\n')
                continue;
            var delimiter = text[i] == '\r' && i + 1 < text.Length && text[i + 1] == '\n' ? "\r\n" : text[i].ToString();
            result.Add((text[start..i], delimiter));
            i += delimiter.Length - 1;
            start = i + 1;
        }
        if (start < text.Length)
            result.Add((text[start..], string.Empty));
        return result;
    }

    private static string Trim(string value)
    {
        var normalized = value.Trim();
        return normalized.Length <= 100 ? normalized : normalized[..100] + "…";
    }
}
