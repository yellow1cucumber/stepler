using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Stepler.Core.Interfaces;
using Stepler.Core.Models;

namespace Stepler.Core.Services;

/// <summary>Безопасный движок замен: regex выполняется с таймаутом.</summary>
public static class RuleEngine
{
    public static string Apply(RuleSpec rule, string input)
    {
        if (string.IsNullOrEmpty(rule.Find))
            return input;

        var options = RegexOptions.CultureInvariant | RegexOptions.Compiled;
        if (rule.IgnoreCase) options |= RegexOptions.IgnoreCase;
        if (rule.Multiline) options |= RegexOptions.Multiline;
        if (rule.Singleline) options |= RegexOptions.Singleline;

        if (rule.IsRegex)
        {
            try
            {
                var regex = new Regex(rule.Find, options, TimeSpan.FromMilliseconds(100));
                if (rule.WholeWord)
                    return regex.Replace(input, m => IsWholeWord(input, m.Index, m.Length) ? rule.Replace : m.Value);
                return regex.Replace(input, rule.Replace);
            }
            catch (RegexMatchTimeoutException)
            {
                return input;
            }
            catch (ArgumentException)
            {
                return input;
            }
        }

        if (rule.WholeWord)
        {
            var comparison = rule.IgnoreCase ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
            var result = new StringBuilder();
            var position = 0;
            while (position <= input.Length - rule.Find.Length && rule.Find.Length > 0)
            {
                var found = input.IndexOf(rule.Find, position, comparison);
                if (found < 0)
                    break;
                if (IsWholeWord(input, found, rule.Find.Length))
                {
                    result.Append(input, position, found - position).Append(rule.Replace);
                    position = found + rule.Find.Length;
                }
                else
                {
                    result.Append(input, position, found + 1 - position);
                    position = found + 1;
                }
            }
            result.Append(input, position, input.Length - position);
            return result.ToString();
        }

        return rule.IgnoreCase
            ? Regex.Replace(input, Regex.Escape(rule.Find), rule.Replace, RegexOptions.IgnoreCase, TimeSpan.FromMilliseconds(100))
            : input.Replace(rule.Find, rule.Replace, rule.IgnoreCase ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);
    }

    /// <summary>Проверяет совпадение без замены — используется режимом удаления.</summary>
    public static bool Matches(RuleSpec rule, string input)
    {
        if (string.IsNullOrEmpty(rule.Find)) return false;
        var options = RegexOptions.CultureInvariant;
        if (rule.IgnoreCase) options |= RegexOptions.IgnoreCase;
        if (rule.Multiline) options |= RegexOptions.Multiline;
        if (rule.Singleline) options |= RegexOptions.Singleline;
        try
        {
            if (rule.IsRegex)
            {
                var regex = new Regex(rule.Find, options, TimeSpan.FromMilliseconds(100));
                if (!rule.WholeWord) return regex.IsMatch(input);
                foreach (Match match in regex.Matches(input))
                    if (IsWholeWord(input, match.Index, match.Length)) return true;
                return false;
            }
            var comparison = rule.IgnoreCase ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
            var position = 0;
            while (position <= input.Length - rule.Find.Length && rule.Find.Length > 0)
            {
                var found = input.IndexOf(rule.Find, position, comparison);
                if (found < 0) return false;
                if (!rule.WholeWord || IsWholeWord(input, found, rule.Find.Length)) return true;
                position = found + 1;
            }
            return false;
        }
        catch (RegexMatchTimeoutException) { return false; }
        catch (ArgumentException) { return false; }
    }

    private static bool IsWholeWord(string text, int index, int length)
    {
        var before = index == 0 || !char.IsLetterOrDigit(text[index - 1]);
        var after = index + length >= text.Length || !char.IsLetterOrDigit(text[index + length]);
        return before && after;
    }
}

public sealed class ContentRule : IContentRule
{
    public ContentRule(RuleSpec spec) => Spec = spec;

    public string Id => Spec.Id;
    public RuleSpec Spec { get; }
    public string Apply(string text)
        => Spec.Mode == "delete" && RuleEngine.Matches(Spec, text) ? string.Empty : RuleEngine.Apply(Spec, text);
}

public sealed class NameRuleTransformer
{
    private readonly RuleSpec _spec;
    private readonly string _mode;
    private readonly string _caseMode;
    private readonly string _template;
    private readonly bool _transliterate;
    private readonly int _start;
    private readonly int _step;
    private readonly int _padding;
    private readonly bool _applyToName;
    private readonly bool _applyToExtension;
    private readonly bool _applyToParent;
    private readonly IReadOnlyDictionary<string, string> _mapping;
    private readonly string _mappingMode;
    private int _index;

    public NameRuleTransformer(Dictionary<string, object?> p)
    {
        var id = Convert.ToString(p.GetValueOrDefault("id")) ?? "name";
        _mode = Convert.ToString(p.GetValueOrDefault("mode")) ?? "replace";
        _caseMode = Convert.ToString(p.GetValueOrDefault("case")) ?? "none";
        _template = Convert.ToString(p.GetValueOrDefault("template")) ?? "{name}{ext}";
        _transliterate = p.GetValueOrDefault("transliterate") is bool b && b;
        _start = Convert.ToInt32(p.GetValueOrDefault("start", 1), CultureInfo.InvariantCulture);
        _step = Convert.ToInt32(p.GetValueOrDefault("step", 1), CultureInfo.InvariantCulture);
        _padding = Convert.ToInt32(p.GetValueOrDefault("padding", 0), CultureInfo.InvariantCulture);
        _applyToName = p.GetValueOrDefault("applyToName") is not bool nameFlag || nameFlag;
        _applyToExtension = p.GetValueOrDefault("applyToExtension") is not bool extFlag || extFlag;
        _applyToParent = p.GetValueOrDefault("applyToParent") is bool parentFlag && parentFlag;
        _mapping = p.GetValueOrDefault("mapping") as IReadOnlyDictionary<string, string>
                   ?? new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        _mappingMode = Convert.ToString(p.GetValueOrDefault("mappingMode")) ?? "exact";
        _index = _start - _step; // Interlocked.Add в Expand даёт первое значение _start
        _spec = new RuleSpec(
            id,
            Convert.ToString(p.GetValueOrDefault("find")) ?? string.Empty,
            Convert.ToString(p.GetValueOrDefault("replace")) ?? string.Empty,
            p.GetValueOrDefault("regex") is bool r && r,
            p.GetValueOrDefault("ignoreCase") is bool ic && ic,
            p.GetValueOrDefault("wholeWord") is bool ww && ww);
    }

    public string Apply(string name, string extension, string parent)
    {
        if (!_applyToName) return name;
        var current = name;
        switch (_mode)
        {
            case "case":
                current = ApplyCase(current, _caseMode);
                break;
            case "template":
                current = Expand(_template, current, extension, parent).Replace("{ext}", string.Empty, StringComparison.Ordinal);
                break;
            case "mapping":
                current = ApplyMapping(current);
                break;
            default:
                current = IsCaseMode(_mode) ? ApplyCase(current, _mode) : RuleEngine.Apply(_spec, current);
                break;
        }

        if (_transliterate)
            current = Transliterate(current);

        return current;
    }

    public string ApplyToExtension(string extension)
    {
        if (!_applyToExtension || extension.Length == 0) return extension;
        var dot = extension.StartsWith('.') ? "." : string.Empty;
        var value = extension.TrimStart('.');
        var changed = _mode switch
        {
            "template" => string.Empty,
            "mapping" => ApplyMapping(value),
            _ => IsCaseMode(_mode) ? ApplyCase(value, _mode) : RuleEngine.Apply(_spec, value),
        };
        return changed.Length == 0 ? string.Empty : dot + changed;
    }

    /// <summary>Применяет правило к имени родительской папки.</summary>
    public string ApplyToParent(string parent)
    {
        if (!_applyToParent || string.IsNullOrEmpty(parent)) return parent;
        var current = _mode switch
        {
            "case" => ApplyCase(parent, _caseMode),
            "template" => Expand(_template, parent, string.Empty, parent)
                .Replace("{ext}", string.Empty, StringComparison.Ordinal),
            "mapping" => ApplyMapping(parent),
            _ => IsCaseMode(_mode) ? ApplyCase(parent, _mode) : RuleEngine.Apply(_spec, parent),
        };
        return _transliterate ? Transliterate(current) : current;
    }

    private string ApplyMapping(string value)
    {
        if (_mapping.Count == 0 || value.Length == 0) return value;
        if (!string.Equals(_mappingMode, "contains", StringComparison.OrdinalIgnoreCase))
            return _mapping.TryGetValue(value, out var exact) ? exact : value;

        var keys = _mapping.Keys.Where(k => k.Length > 0).OrderByDescending(k => k.Length);
        var pattern = string.Join("|", keys.Select(Regex.Escape));
        if (pattern.Length == 0) return value;
        return Regex.Replace(
            value, pattern,
            m => _mapping.TryGetValue(m.Value, out var replacement) ? replacement : m.Value,
            RegexOptions.IgnoreCase, TimeSpan.FromMilliseconds(100));
    }

    private string Expand(string template, string name, string extension, string parent)
    {
        var index = Interlocked.Add(ref _index, _step)
            .ToString($"D{Math.Max(0, _padding)}", CultureInfo.InvariantCulture);
        return template
            .Replace("{name}", name, StringComparison.Ordinal)
            .Replace("{ext}", extension, StringComparison.Ordinal)
            .Replace("{index}", index, StringComparison.Ordinal)
            .Replace("{date}", DateTime.Now.ToString("yyyyMMdd", CultureInfo.InvariantCulture), StringComparison.Ordinal)
            .Replace("{parent}", parent, StringComparison.Ordinal)
            .Replace("{hash}", ((uint)name.GetHashCode()).ToString("X8", CultureInfo.InvariantCulture), StringComparison.Ordinal);
    }

    private static bool IsCaseMode(string mode)
        => mode is "none" or "lower" or "upper" or "title" or "snake" or "kebab";

    private static string ApplyCase(string value, string mode) => mode switch
    {
        "lower" => value.ToLowerInvariant(),
        "upper" => value.ToUpperInvariant(),
        "title" => CultureInfo.InvariantCulture.TextInfo.ToTitleCase(value),
        "snake" => ToSeparated(value, '_', lower: true),
        "kebab" => ToSeparated(value, '-', lower: true),
        _ => value,
    };

    private static string ToSeparated(string value, char separator, bool lower)
    {
        var sb = new StringBuilder();
        for (var i = 0; i < value.Length; i++)
        {
            var ch = value[i];
            if (char.IsUpper(ch) && i > 0 && !char.IsWhiteSpace(value[i - 1]) && value[i - 1] != separator)
                sb.Append(separator);
            if (char.IsWhiteSpace(ch) || ch == '-' || ch == '_')
                sb.Append(separator);
            else
                sb.Append(lower ? char.ToLowerInvariant(ch) : ch);
        }
        return sb.ToString();
    }

    private static string Transliterate(string value)
    {
        var map = new Dictionary<char, string>
        {
            ['а'] = "a", ['б'] = "b", ['в'] = "v", ['г'] = "g", ['д'] = "d", ['е'] = "e", ['ё'] = "e",
            ['ж'] = "zh", ['з'] = "z", ['и'] = "i", ['й'] = "y", ['к'] = "k", ['л'] = "l", ['м'] = "m",
            ['н'] = "n", ['о'] = "o", ['п'] = "p", ['р'] = "r", ['с'] = "s", ['т'] = "t", ['у'] = "u",
            ['ф'] = "f", ['х'] = "h", ['ц'] = "ts", ['ч'] = "ch", ['ш'] = "sh", ['щ'] = "sch", ['ъ'] = "",
            ['ы'] = "y", ['ь'] = "", ['э'] = "e", ['ю'] = "yu", ['я'] = "ya",
        };
        var sb = new StringBuilder();
        foreach (var ch in value)
            sb.Append(map.TryGetValue(char.ToLowerInvariant(ch), out var replacement) ? replacement : ch.ToString());
        return sb.ToString();
    }
}
