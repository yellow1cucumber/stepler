using System.Text.RegularExpressions;
using Stepler.Core.Interfaces;

namespace Stepler.Core.Services;

public sealed class FileScanner : IFileScanner
{
    private static readonly HashSet<string> ExcludedFolders =
        new(StringComparer.OrdinalIgnoreCase) { ".git", "node_modules", ".stepler", "bin", "obj" };

    public IReadOnlyList<string> Scan(
        string root,
        IReadOnlyCollection<string>? extensions = null,
        CancellationToken ct = default,
        int maxDepth = int.MaxValue,
        IReadOnlyCollection<string>? excludeGlobs = null)
    {
        if (!Directory.Exists(root))
            return [];

        var options = new EnumerationOptions
        {
            RecurseSubdirectories = true,
            IgnoreInaccessible = true,
            AttributesToSkip = FileAttributes.Hidden | FileAttributes.System,
        };
        var globs = (excludeGlobs ?? [])
            .Where(g => !string.IsNullOrWhiteSpace(g))
            .Select(ToRegex)
            .ToList();

        var result = new List<string>();
        foreach (var path in Directory.EnumerateFiles(root, "*", options))
        {
            ct.ThrowIfCancellationRequested();
            var parts = path.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            if (parts.Any(part => ExcludedFolders.Contains(part)))
                continue;

            var relative = Path.GetRelativePath(root, path);
            var depth = relative.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar).Length - 1;
            if (depth > maxDepth)
                continue;

            if (extensions is { Count: > 0 } &&
                !extensions.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase))
                continue;

            var normalized = relative.Replace(Path.DirectorySeparatorChar, '/')
                .Replace(Path.AltDirectorySeparatorChar, '/');
            if (globs.Any(g => g.IsMatch(normalized) ||
                               g.IsMatch(Path.GetFileName(path))))
                continue;

            result.Add(path);
        }

        return result;
    }

    private static Regex ToRegex(string glob)
    {
        var pattern = glob.Trim().Replace('\\', '/');
        var sb = new System.Text.StringBuilder("^");
        for (var i = 0; i < pattern.Length; i++)
        {
            if (pattern[i] == '*' && i + 1 < pattern.Length && pattern[i + 1] == '*')
            {
                sb.Append(".*");
                i++;
            }
            else if (pattern[i] == '*') sb.Append("[^/\\\\]*");
            else if (pattern[i] == '?') sb.Append("[^/\\\\]");
            else sb.Append(Regex.Escape(pattern[i].ToString()));
        }
        sb.Append('$');
        return new Regex(sb.ToString(), RegexOptions.IgnoreCase | RegexOptions.CultureInvariant,
            TimeSpan.FromMilliseconds(50));
    }
}
