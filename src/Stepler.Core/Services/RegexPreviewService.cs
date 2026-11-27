using System.Text.RegularExpressions;
using Stepler.Core.Interfaces;
using Stepler.Core.Models;

namespace Stepler.Core.Services;

public sealed class RegexPreviewService : IRegexPreviewService
{
    private const int TimeoutMs = 100;
    private const int MaxSampleLength = 64 * 1024;

    public RegexPreviewResult Preview(string pattern, RegexFlags flags, string sample, string replacement, CancellationToken ct = default)
    {
        if (string.IsNullOrEmpty(pattern))
            return new RegexPreviewResult { Success = true, Replaced = sample, Explanation = ["Паттерн не задан — замен нет."] };

        if (sample.Length > MaxSampleLength)
            return new RegexPreviewResult { Error = $"Образец слишком длинный (лимит {MaxSampleLength / 1024} КБ)." };

        var options = RegexOptions.Compiled | RegexOptions.CultureInvariant;
        if (flags.IgnoreCase) options |= RegexOptions.IgnoreCase;
        if (flags.Multiline) options |= RegexOptions.Multiline;
        if (flags.Singleline) options |= RegexOptions.Singleline;

        try
        {
            ct.ThrowIfCancellationRequested();
            var regex = new Regex(pattern, options, TimeSpan.FromMilliseconds(TimeoutMs));
            var matches = regex.Matches(sample);
            var info = matches.Cast<Match>()
                .Select(m => new RegexMatchInfo(
                    m.Index,
                    m.Length,
                    m.Value,
                    m.Groups.Cast<Group>().Skip(1).Select(g => g.Value).ToArray()))
                .ToArray();

            return new RegexPreviewResult
            {
                Success = true,
                Replaced = regex.Replace(sample, replacement),
                Matches = info,
                Explanation = Explain(pattern),
            };
        }
        catch (RegexMatchTimeoutException)
        {
            return new RegexPreviewResult { Error = "Паттерн слишком медленный (возможна ReDoS). Сохранение запрещено." };
        }
        catch (ArgumentException ex)
        {
            return new RegexPreviewResult { Error = $"Ошибка в паттерне: {ex.Message}" };
        }
        catch (OperationCanceledException)
        {
            return new RegexPreviewResult { Error = "Проверка отменена." };
        }
    }

    private static IReadOnlyList<string> Explain(string pattern)
    {
        var result = new List<string>();
        foreach (var ch in pattern)
        {
            var text = ch switch
            {
                '^' => "начало строки",
                '$' => "конец строки",
                '.' => "любой символ",
                '*' => "ноль или более повторений",
                '+' => "один или более повторений",
                '?' => "ноль или одно повторение",
                '[' => "начало набора символов",
                ']' => "конец набора символов",
                '(' => "начало группы",
                ')' => "конец группы",
                '|' => "alternative",
                '\\' => "escape-последовательность",
                _ => null,
            };
            if (text is not null)
                result.Add($"'{ch}' — {text}");
        }
        return result.Count > 0 ? result : ["Паттерн не содержит специальных символов — поиск точного совпадения."];
    }
}
