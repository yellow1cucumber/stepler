using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;
using Stepler.Core.Interfaces;
using Stepler.Core.Models;
using Stepler.Core.Services;

namespace Stepler.Documents;

/// <summary>Заменяет или удаляет текст в DOCX, сохраняя структуру документа.</summary>
public sealed class DocxContentHandler : IContentHandler
{
    public bool CanHandle(string extension)
        => string.Equals(extension, ".docx", StringComparison.OrdinalIgnoreCase);

    public DocumentStructure Parse(string path, CancellationToken ct)
    {
        using var doc = WordprocessingDocument.Open(path, false);
        var result = new DocumentStructure { Path = path };
        var body = doc.MainDocumentPart?.Document?.Body;
        if (body is null)
            return result;

        var paragraphs = body.Elements<Paragraph>().ToList();
        for (var pi = 0; pi < paragraphs.Count; pi++)
        {
            ct.ThrowIfCancellationRequested();
            var texts = paragraphs[pi].Descendants<Text>().ToList();
            var paragraphText = string.Concat(texts.Select(t => t.Text));
            var paragraphNode = new StructureNode
            {
                Path = $"paragraph[{pi}]",
                Display = string.IsNullOrWhiteSpace(paragraphText)
                    ? $"Абзац {pi + 1} (пусто)"
                    : $"Абзац {pi + 1}: {Trim(paragraphText)}",
                OldValue = paragraphText,
            };

            // Один текстовый фрагмент уже показан в заголовке абзаца — не дублируем его ребёнком.
            if (texts.Count(t => !string.IsNullOrWhiteSpace(t.Text)) > 1)
            {
                var visible = 0;
                for (var ti = 0; ti < texts.Count; ti++)
                {
                    var value = texts[ti].Text ?? string.Empty;
                    if (string.IsNullOrWhiteSpace(value)) continue;
                    paragraphNode.Children.Add(new StructureNode
                    {
                        Path = $"paragraph[{pi}].text[{ti}]",
                        Display = $"Фрагмент {++visible}: {Trim(value)}",
                        OldValue = value,
                    });
                }
            }
            result.Roots.Add(paragraphNode);
        }
        return result;
    }

    public IReadOnlyList<ContentEdit> ComputeEdits(DocumentStructure doc, IReadOnlyList<IContentRule> rules, CancellationToken ct)
    {
        var edits = new List<ContentEdit>();
        var deleteRules = rules.Where(r => r.Spec.Mode == "delete").ToList();

        foreach (var paragraph in doc.Roots)
        {
            ct.ThrowIfCancellationRequested();
            var paragraphText = paragraph.OldValue ?? string.Empty;
            var deleteRule = deleteRules.FirstOrDefault(r => RuleEngine.Matches(r.Spec, paragraphText));
            if (deleteRule is not null)
            {
                edits.Add(new ContentEdit(paragraph.Path, paragraphText, string.Empty, deleteRule.Id, deleteRule.Spec, Delete: true));
                continue;
            }

            var targets = paragraph.Children.Count > 0 ? paragraph.Children : [paragraph];
            foreach (var target in targets)
            {
                var original = target.OldValue ?? string.Empty;
                var current = original;
                IContentRule? last = null;
                foreach (var rule in rules)
                    current = (last = rule).Apply(current);
                if (!string.Equals(original, current, StringComparison.Ordinal) && last is not null)
                    edits.Add(new ContentEdit(target.Path, original, current, last.Id, last.Spec));
            }
        }
        return edits;
    }

    public void WriteEdits(string sourcePath, string tempPath, IReadOnlyList<ContentEdit> edits)
    {
        File.Copy(sourcePath, tempPath, overwrite: true);
        var byPath = edits.ToDictionary(e => e.NodePath, StringComparer.Ordinal);
        var deletions = byPath.Values
            .Where(e => e.Delete && TryParse(e.NodePath, out _, out var ti) && ti is null)
            .Select(e => ParseNumber(e.NodePath, 1))
            .Where(pi => pi >= 0)
            .OrderByDescending(pi => pi)
            .ToList();

        using var doc = WordprocessingDocument.Open(tempPath, true);
        var body = doc.MainDocumentPart?.Document?.Body;
        if (body is null)
            return;

        var paragraphs = body.Elements<Paragraph>().ToList();
        foreach (var edit in byPath.Values.Where(e => !e.Delete))
        {
            if (!TryParse(edit.NodePath, out var pi, out var ti) || pi >= paragraphs.Count) continue;
            var texts = paragraphs[pi].Descendants<Text>().ToList();
            if (texts.Count == 0) continue;

            if (ti is null)
            {
                // Правило применялось к абзацу целиком: сохраняем форматирование первого фрагмента.
                texts[0].Text = edit.NewValue;
                texts[0].Space = SpaceProcessingModeValues.Preserve;
                foreach (var extra in texts.Skip(1)) extra.Text = string.Empty;
            }
            else if (ti.Value < texts.Count)
            {
                texts[ti.Value].Text = edit.NewValue;
                texts[ti.Value].Space = SpaceProcessingModeValues.Preserve;
            }
        }

        foreach (var pi in deletions.Where(i => i < paragraphs.Count))
            paragraphs[pi].Remove();
    }

    private static bool TryParse(string path, out int paragraphIndex, out int? textIndex)
    {
        paragraphIndex = -1;
        textIndex = null;
        var parts = path.Split(['[', ']', '.'], StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length < 2 || parts[0] != "paragraph" || !int.TryParse(parts[1], out paragraphIndex))
            return false;
        if (parts.Length >= 4 && parts[2] == "text" && int.TryParse(parts[3], out var ti))
            textIndex = ti;
        return true;
    }

    private static int ParseNumber(string path, int part)
        => int.TryParse(path.Split(['[', ']'], StringSplitOptions.RemoveEmptyEntries).ElementAtOrDefault(part), out var value)
            ? value
            : -1;

    private static string Trim(string value)
    {
        var normalized = string.Join(' ', value.Split(['\r', '\n', '\t'], StringSplitOptions.RemoveEmptyEntries)).Trim();
        return normalized.Length <= 100 ? normalized : normalized[..100] + "…";
    }
}
