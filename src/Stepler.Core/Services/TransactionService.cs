using System.Security.Cryptography;
using System.Text.Json;
using Stepler.Core.Interfaces;
using Stepler.Core.Models;

namespace Stepler.Core.Services;

public sealed class TransactionService : ITransactionService
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };
    private readonly IReadOnlyDictionary<string, IContentHandler> _handlers;
    private readonly string _baseDirectory;
    private int _keepTransactions;
    private string? _currentRoot;

    public TransactionService(
        IEnumerable<IContentHandler>? handlers = null,
        string? baseDirectory = null,
        int keepTransactions = 10)
    {
        _handlers = handlers?.ToDictionary(h => h.GetType().Name, StringComparer.OrdinalIgnoreCase)
            ?? new Dictionary<string, IContentHandler>(StringComparer.OrdinalIgnoreCase);
        _baseDirectory = baseDirectory ?? Path.Combine(Directory.GetCurrentDirectory(), ".stepler", "backups");
        _keepTransactions = Math.Max(1, keepTransactions);
    }

    public void SetKeepTransactions(int count) => _keepTransactions = Math.Max(1, count);

    /// <summary>Переключает сервис на журналы указанной рабочей папки (в т.ч. после перезапуска).</summary>
    public void UseRoot(string root)
    {
        if (string.IsNullOrWhiteSpace(root)) return;
        _currentRoot = root;
    }

    public string Begin(IReadOnlyList<FilePlan> plans, string root)
    {
        _currentRoot = root;
        var backupRoot = BackupRoot;
        var id = DateTime.Now.ToString("yyyyMMdd-HHmmss", System.Globalization.CultureInfo.InvariantCulture)
            + "-" + Random.Shared.Next(0x1000, 0xffff).ToString("x4", System.Globalization.CultureInfo.InvariantCulture);
        var dir = Path.Combine(backupRoot, id);
        Directory.CreateDirectory(Path.Combine(dir, "before"));
        Directory.CreateDirectory(Path.Combine(dir, "after"));

        var journal = new Journal
        {
            Id = id,
            Root = root,
            StartedAt = DateTimeOffset.UtcNow,
            Status = "planned",
        };

        var index = 0;
        foreach (var plan in plans.Where(p => p.IsChanged && p.Status is PlanStatus.Ok or PlanStatus.Changed))
        {
            index++;
            var token = index.ToString("D4", System.Globalization.CultureInfo.InvariantCulture);
            var name = Path.GetFileName(plan.PathBefore);
            journal.Entries.Add(new JournalEntry(
                plan.Edits.Count > 0 ? "content" : "rename",
                plan.PathBefore,
                plan.PathAfter,
                Path.Combine("before", token + name),
                Path.Combine("after", token + name),
                string.Empty,
                string.Empty,
                plan.Edits));
        }

        WriteJournal(dir, journal);
        PruneOldTransactions(backupRoot, id);
        return id;
    }

    private void PruneOldTransactions(string backupRoot, string keepId)
    {
        if (!Directory.Exists(backupRoot)) return;
        var directories = Directory.EnumerateDirectories(backupRoot)
            .Where(d => !string.Equals(Path.GetFileName(d), keepId, StringComparison.Ordinal))
            .OrderByDescending(TransactionTime)
            .ThenByDescending(d => d, StringComparer.Ordinal)
            .Skip(Math.Max(0, _keepTransactions - 1));
        foreach (var old in directories)
        {
            try { Directory.Delete(old, recursive: true); }
            catch (IOException) { /* каталог может быть занят — пропускаем */ }
            catch (UnauthorizedAccessException) { }
        }
    }

    public void Apply(string transactionId, IProgress<ApplyProgress>? progress, CancellationToken ct = default)
    {
        var (dir, journal) = Load(transactionId);
        var applied = new List<JournalEntry>();
        try
        {
            for (var i = 0; i < journal.Entries.Count; i++)
            {
                ct.ThrowIfCancellationRequested();
                var entry = journal.Entries[i];
                progress?.Report(new ApplyProgress(i, journal.Entries.Count, Path.GetFileName(entry.PathBefore)));

                var beforePath = Path.Combine(dir, entry.BackupBefore);
                var afterPath = Path.Combine(dir, entry.BackupAfter);
                if (!File.Exists(entry.PathBefore))
                    throw new FileNotFoundException("Исходный файл не найден.", entry.PathBefore);

                File.Copy(entry.PathBefore, beforePath, overwrite: true);
                entry.HashBefore = Hash(beforePath);

                Directory.CreateDirectory(Path.GetDirectoryName(afterPath)!);
                var handler = _handlers.Values.FirstOrDefault(h => h.CanHandle(Path.GetExtension(entry.PathBefore)));
                if (entry.Edits.Count > 0)
                {
                    if (handler is null)
                        throw new InvalidDataException($"Нет обработчика для '{Path.GetExtension(entry.PathBefore)}'.");
                    handler.WriteEdits(entry.PathBefore, afterPath, entry.Edits);
                }
                else
                {
                    File.Copy(entry.PathBefore, afterPath, overwrite: true);
                }

                var targetDirectory = Path.GetDirectoryName(entry.PathAfter)!;
                Directory.CreateDirectory(targetDirectory);
                var temporary = Path.Combine(targetDirectory, "." + Path.GetFileName(entry.PathAfter) + ".stepler.tmp");
                File.Copy(afterPath, temporary, overwrite: true);
                File.Move(temporary, entry.PathAfter, overwrite: true);

                if (!string.Equals(entry.PathBefore, entry.PathAfter, StringComparison.OrdinalIgnoreCase) &&
                    File.Exists(entry.PathBefore))
                    File.Delete(entry.PathBefore);

                entry.HashAfter = Hash(entry.PathAfter);
                applied.Add(entry);
            }

            RemoveEmptyDirectories(MovedDirectories(journal), journal.Root);
            journal.Status = "applied";
            WriteJournal(dir, journal);
            progress?.Report(new ApplyProgress(journal.Entries.Count, journal.Entries.Count, "Готово"));
        }
        catch
        {
            foreach (var entry in applied.AsEnumerable().Reverse())
            {
                Restore(entry.PathBefore, Path.Combine(dir, entry.BackupBefore));
                if (!string.Equals(entry.PathBefore, entry.PathAfter, StringComparison.OrdinalIgnoreCase) &&
                    File.Exists(entry.PathAfter))
                    File.Delete(entry.PathAfter);
            }
            journal.Status = "failed";
            WriteJournal(dir, journal);
            throw;
        }
    }

    public void Undo(string transactionId)
    {
        var (dir, journal) = Load(transactionId);
        foreach (var entry in journal.Entries.AsEnumerable().Reverse())
        {
            Restore(entry.PathBefore, Path.Combine(dir, entry.BackupBefore));
            if (!string.Equals(entry.PathBefore, entry.PathAfter, StringComparison.OrdinalIgnoreCase) &&
                File.Exists(entry.PathAfter))
                File.Delete(entry.PathAfter);
        }
        RemoveEmptyDirectories(MovedDirectories(journal), journal.Root);
        journal.Status = "undone";
        WriteJournal(dir, journal);
    }

    public void Redo(string transactionId)
    {
        var (dir, journal) = Load(transactionId);
        foreach (var entry in journal.Entries)
        {
            Restore(entry.PathAfter, Path.Combine(dir, entry.BackupAfter));
            if (!string.Equals(entry.PathBefore, entry.PathAfter, StringComparison.OrdinalIgnoreCase) &&
                File.Exists(entry.PathBefore))
                File.Delete(entry.PathBefore);
        }
        RemoveEmptyDirectories(MovedDirectories(journal), journal.Root);
        journal.Status = "applied";
        WriteJournal(dir, journal);
    }

    private static IEnumerable<string> MovedDirectories(Journal journal)
        => journal.Entries
            .Where(e => !string.Equals(
                Path.GetDirectoryName(e.PathBefore), Path.GetDirectoryName(e.PathAfter),
                StringComparison.OrdinalIgnoreCase))
            .SelectMany(e => new[]
            {
                Path.GetDirectoryName(e.PathBefore) ?? string.Empty,
                Path.GetDirectoryName(e.PathAfter) ?? string.Empty,
            });

    private static void RemoveEmptyDirectories(IEnumerable<string> directories, string? root)
    {
        if (string.IsNullOrWhiteSpace(root)) return;
        var rootFull = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        var candidates = directories
            .Where(d => !string.IsNullOrWhiteSpace(d))
            .Select(d => Path.GetFullPath(d).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderByDescending(d => d.Length);

        foreach (var dir in candidates)
        {
            if (dir.Equals(rootFull, StringComparison.OrdinalIgnoreCase) ||
                !dir.StartsWith(rootFull + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                continue;
            if (Directory.Exists(dir) && !Directory.EnumerateFileSystemEntries(dir).Any())
                Directory.Delete(dir);
        }
    }

    private string BackupRoot => _currentRoot is null
        ? _baseDirectory
        : Path.Combine(_currentRoot, ".stepler", "backups");

    public IReadOnlyList<string> ListTransactions()
    {
        if (!Directory.Exists(BackupRoot))
            return [];
        return Directory.EnumerateDirectories(BackupRoot)
            .OrderByDescending(TransactionTime)
            .ThenByDescending(d => d, StringComparer.Ordinal)
            .Select(Path.GetFileName)
            .Where(x => x is not null)
            .Cast<string>()
            .ToList();
    }

    private static DateTimeOffset TransactionTime(string dir)
    {
        var journalPath = Path.Combine(dir, "journal.json");
        if (File.Exists(journalPath))
        {
            try
            {
                var journal = JsonSerializer.Deserialize<Journal>(File.ReadAllText(journalPath), JsonOptions);
                if (journal is not null && journal.StartedAt != default) return journal.StartedAt;
            }
            catch (JsonException) { }
            catch (IOException) { }
        }
        return Directory.GetCreationTimeUtc(dir);
    }

    private static void Restore(string destination, string backup)
    {
        if (!File.Exists(backup))
            throw new FileNotFoundException("Бэкап не найден.", backup);
        Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
        File.Copy(backup, destination, overwrite: true);
    }

    private static string Hash(string path)
    {
        using var stream = File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(stream));
    }

    private (string Dir, Journal Journal) Load(string id)
    {
        var candidates = new[]
        {
            Path.Combine(BackupRoot, id),
            Path.Combine(Directory.GetCurrentDirectory(), ".stepler", "backups", id),
            Path.Combine(_baseDirectory, id),
        };
        var dir = candidates.FirstOrDefault(Directory.Exists)
            ?? throw new DirectoryNotFoundException($"Транзакция '{id}' не найдена.");
        var json = File.ReadAllText(Path.Combine(dir, "journal.json"));
        var journal = JsonSerializer.Deserialize<Journal>(json, JsonOptions)
            ?? throw new InvalidDataException("Повреждён journal.json.");
        return (dir, journal);
    }

    private static void WriteJournal(string dir, Journal journal)
        => File.WriteAllText(Path.Combine(dir, "journal.json"), JsonSerializer.Serialize(journal, JsonOptions));
}
