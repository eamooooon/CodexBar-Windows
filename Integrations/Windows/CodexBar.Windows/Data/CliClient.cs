using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace CodexBar.Windows.Data;

public sealed record CliResult(int ExitCode, string Stdout, string Stderr, bool TimedOut);

public sealed class CliException : Exception
{
    public CliException(string message) : base(message) { }
}

/// Runs the Swift `codexbar` CLI, which owns provider fetching and authentication (same split as the Linux desktop).
public sealed class CliClient
{
    private const int MaxOutputBytes = 8 * 1024 * 1024;

    public static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        NumberHandling = System.Text.Json.Serialization.JsonNumberHandling.AllowReadingFromString,
    };

    private readonly Func<string?> configuredPath;

    public CliClient(Func<string?> configuredPath)
    {
        this.configuredPath = configuredPath;
    }

    public string? ResolveExecutable()
    {
        var self = Environment.ProcessPath;
        foreach (var candidate in this.Candidates())
        {
            if (string.IsNullOrWhiteSpace(candidate) || !File.Exists(candidate))
            {
                continue;
            }
            var fullPath = Path.GetFullPath(candidate);
            // File names are case-insensitive: `codexbar.exe` next to the app would be the app itself.
            if (self != null && string.Equals(fullPath, Path.GetFullPath(self), StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }
            return fullPath;
        }
        return null;
    }

    private IEnumerable<string?> Candidates()
    {
        yield return this.configuredPath();
        yield return Environment.GetEnvironmentVariable("CODEXBAR_CLI");
        var appDir = AppContext.BaseDirectory;
        yield return Path.Combine(appDir, "cli", "codexbar.exe");

        // Development checkout: walk up to the repository root and use the SwiftPM Windows build.
        var dir = new DirectoryInfo(appDir);
        while (dir != null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "Package.swift")))
            {
                foreach (var config in new[] { "release", "debug" })
                {
                    yield return Path.Combine(
                        dir.FullName, ".build", "windows", "x86_64-unknown-windows-msvc", config, "CodexBarCLI.exe");
                }
                break;
            }
            dir = dir.Parent;
        }
    }

    public async Task<CliResult> RunAsync(
        IReadOnlyList<string> arguments,
        TimeSpan timeout,
        string? standardInput = null,
        CancellationToken cancellationToken = default)
    {
        var executable = this.ResolveExecutable()
            ?? throw new CliException(Localization.L("windows_cli_missing"));

        var startInfo = new ProcessStartInfo(executable)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            RedirectStandardInput = standardInput != null,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
            WorkingDirectory = Path.GetDirectoryName(executable) ?? AppContext.BaseDirectory,
        };
        foreach (var argument in arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }
        startInfo.Environment["NO_COLOR"] = "1";

        using var process = new Process { StartInfo = startInfo };
        if (!process.Start())
        {
            throw new CliException($"Failed to start {executable}");
        }

        if (standardInput != null)
        {
            await process.StandardInput.WriteAsync(standardInput);
            process.StandardInput.Close();
        }

        var stdoutTask = ReadCappedAsync(process.StandardOutput);
        var stderrTask = ReadCappedAsync(process.StandardError);

        using var timeoutSource = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutSource.CancelAfter(timeout);
        var timedOut = false;
        try
        {
            await process.WaitForExitAsync(timeoutSource.Token);
        }
        catch (OperationCanceledException)
        {
            timedOut = !cancellationToken.IsCancellationRequested;
            try
            {
                process.Kill(entireProcessTree: true);
            }
            catch (InvalidOperationException)
            {
            }
            if (!timedOut)
            {
                throw;
            }
        }

        var stdout = await stdoutTask;
        var stderr = await stderrTask;
        return new CliResult(timedOut ? -1 : process.ExitCode, stdout, stderr, timedOut);
    }

    private static async Task<string> ReadCappedAsync(StreamReader reader)
    {
        var builder = new StringBuilder();
        var buffer = new char[8192];
        int read;
        while ((read = await reader.ReadAsync(buffer, 0, buffer.Length)) > 0)
        {
            if (builder.Length + read <= MaxOutputBytes)
            {
                builder.Append(buffer, 0, read);
            }
        }
        return builder.ToString();
    }

    public async Task<T> RunJsonAsync<T>(
        IReadOnlyList<string> arguments,
        TimeSpan timeout,
        CancellationToken cancellationToken = default)
    {
        var result = await this.RunAsync(arguments, timeout, null, cancellationToken);
        if (result.TimedOut)
        {
            throw new CliException(Localization.L("windows_cli_timeout"));
        }
        var json = ExtractJson(result.Stdout);
        if (json == null)
        {
            App.Log(new CliException(
                $"codexbar {string.Join(' ', arguments)} exit={result.ExitCode} stdout={result.Stdout.Length} stderr={result.Stderr.Length}: {result.Stderr.Trim()}"));
            var message = string.IsNullOrWhiteSpace(result.Stderr) ? result.Stdout : result.Stderr;
            throw new CliException(string.IsNullOrWhiteSpace(message)
                ? $"codexbar exited with code {result.ExitCode}"
                : message.Trim());
        }
        try
        {
            return JsonSerializer.Deserialize<T>(json, JsonOptions)
                ?? throw new CliException("codexbar returned empty JSON");
        }
        catch (JsonException error)
        {
            throw new CliException($"Could not parse codexbar output: {error.Message}");
        }
    }

    /// The CLI may print log lines before the JSON document; keep the first array/object onward.
    private static string? ExtractJson(string stdout)
    {
        var trimmed = stdout.Trim();
        if (trimmed.Length == 0)
        {
            return null;
        }
        var start = trimmed.IndexOfAny(new[] { '[', '{' });
        return start < 0 ? null : trimmed[start..];
    }
}
