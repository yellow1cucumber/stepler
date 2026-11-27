using System.Diagnostics;
using Stepler.Core.Interfaces;

namespace Stepler.Agent;

/// <summary>Результат автоматического запуска локального сервиса OpenCode.</summary>
public enum OpenCodeServerStartResult
{
    /// <summary>Сервис уже отвечал — новый процесс не создавался.</summary>
    AlreadyRunning,

    /// <summary>Сервис запущен этим приложением и готов к работе.</summary>
    Started,

    /// <summary>Адрес не локальный: приложение не должно поднимать чужой сервис.</summary>
    RemoteSkipped,

    /// <summary>Исполняемый файл opencode не найден.</summary>
    NotFound,

    /// <summary>Процесс запущен, но сервис не ответил вовремя.</summary>
    Failed,
}

/// <summary>
/// Поднимает <c>opencode serve --service</c> вместе с приложением. Процессы,
/// запущенные самим приложением, завершаются при выходе.
/// </summary>
public sealed class OpenCodeServerLauncher : IDisposable
{
    private static readonly string[] ExecutableNames =
        ["opencode.exe", "opencode.cmd", "opencode.bat", "opencode"];

    private readonly IAgentBridge _bridge;
    private Process? _process;
    private bool _disposed;

    public OpenCodeServerLauncher(IAgentBridge bridge) => _bridge = bridge;

    /// <summary>Процесс, запущенный приложением. Null, если сервис уже работал.</summary>
    public Process? OwnedProcess => _process;

    public async Task<OpenCodeServerStartResult> StartAsync(
        string baseUrl, CancellationToken ct = default)
    {
        if (!TryGetLocalEndpoint(baseUrl, out var hostname, out var port))
            return OpenCodeServerStartResult.RemoteSkipped;

        if (await _bridge.IsAvailableAsync(ct).ConfigureAwait(false))
            return OpenCodeServerStartResult.AlreadyRunning;

        var executable = FindExecutable();
        if (executable is null)
            return OpenCodeServerStartResult.NotFound;

        var startInfo = new ProcessStartInfo
        {
            FileName = executable,
            Arguments = $"serve --service --hostname {hostname} --port {port}",
            UseShellExecute = true,
            WindowStyle = ProcessWindowStyle.Hidden,
            CreateNoWindow = true,
        };

        try
        {
            _process = Process.Start(startInfo);
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            return OpenCodeServerStartResult.Failed;
        }

        if (_process is null) return OpenCodeServerStartResult.Failed;

        // OpenCode 2.x записывает пароль в ~/.config/opencode/service.json при старте.
        // Мост перечитает его повторным ConfigureConnection после успешного запуска.
        for (var attempt = 0; attempt < 40; attempt++)
        {
            await Task.Delay(250, ct).ConfigureAwait(false);
            if (_process.HasExited) return OpenCodeServerStartResult.Failed;
            if (await _bridge.IsAvailableAsync(ct).ConfigureAwait(false))
                return OpenCodeServerStartResult.Started;
        }

        return OpenCodeServerStartResult.Failed;
    }

    /// <summary>Ищет opencode в PATH, переменных окружения и стандартных папках.</summary>
    public static string? FindExecutable()
    {
        var configured = Environment.GetEnvironmentVariable("OPENCODE_EXECUTABLE");
        if (!string.IsNullOrWhiteSpace(configured) && File.Exists(configured))
            return configured;

        var directories = new List<string>();
        var path = Environment.GetEnvironmentVariable("PATH");
        if (!string.IsNullOrWhiteSpace(path))
            directories.AddRange(path.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries));

        var profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var roaming = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        directories.AddRange(new[]
        {
            Path.Combine(AppContext.BaseDirectory, "opencode"),
            Path.Combine(local, "Programs", "opencode"),
            Path.Combine(local, "opencode", "bin"),
            Path.Combine(roaming, "npm"),
            Path.Combine(profile, ".opencode", "bin"),
        });

        foreach (var directory in directories.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (string.IsNullOrWhiteSpace(directory) || !Directory.Exists(directory)) continue;
            foreach (var name in ExecutableNames)
            {
                var candidate = Path.Combine(directory, name);
                if (File.Exists(candidate)) return candidate;
            }
        }

        return null;
    }

    private static bool TryGetLocalEndpoint(string baseUrl, out string hostname, out int port)
    {
        hostname = "127.0.0.1";
        port = 4096;
        if (!Uri.TryCreate(baseUrl, UriKind.Absolute, out var uri)) return false;
        if (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps) return false;
        if (!string.Equals(uri.Host, "localhost", StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(uri.Host, "127.0.0.1", StringComparison.Ordinal) &&
            !string.Equals(uri.Host, "::1", StringComparison.Ordinal))
            return false;
        hostname = uri.Host;
        port = uri.Port > 0 ? uri.Port : 4096;
        return true;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        if (_process is null) return;
        try
        {
            if (!_process.HasExited) _process.Kill(entireProcessTree: true);
            _process.Dispose();
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            // Процесс уже завершён — при выходе из приложения это нормально.
        }
        finally
        {
            _process = null;
        }
    }
}
