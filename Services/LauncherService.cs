using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using BG3ModdingDashboard.Models;

namespace BG3ModdingDashboard.Services;

public sealed class LaunchException : Exception
{
    public LaunchException(string message, Exception? inner = null)
        : base(message, inner)
    {
    }
}

public interface IProcessStarter
{
    void Start(ProcessStartInfo startInfo);
}

public sealed class WindowsProcessStarter : IProcessStarter
{
    public void Start(ProcessStartInfo startInfo)
    {
        Process.Start(startInfo);
    }
}

public sealed record LaunchResult(string CardId, string Title, string Target, string Message);

public sealed record LaunchFailure(string CardId, string Title, string Message);

public sealed record LaunchAllSummary(List<LaunchResult> Launched, List<LaunchFailure> Failed);

public sealed class LauncherService
{
    private readonly IProcessStarter _starter;

    public LauncherService(IProcessStarter? starter = null)
    {
        _starter = starter ?? new WindowsProcessStarter();
    }

    public static string ResolveLocalPath(string? rawPath)
    {
        var sanitized = InputValidator.SanitizePath(rawPath);
        return string.IsNullOrEmpty(sanitized)
            ? string.Empty
            : Environment.ExpandEnvironmentVariables(sanitized);
    }

    public static bool? CheckLocalPathExists(string? rawPath, bool expectDir)
    {
        if (string.IsNullOrWhiteSpace(rawPath))
        {
            return null;
        }

        var resolved = ResolveLocalPath(rawPath);
        if (string.IsNullOrEmpty(resolved) || resolved.StartsWith(@"\\", StringComparison.Ordinal))
        {
            return null;
        }

        return expectDir ? Directory.Exists(resolved) : File.Exists(resolved);
    }

    public string OpenFolder(string? rawPath)
    {
        var resolved = ResolveLocalPath(rawPath);
        if (string.IsNullOrEmpty(resolved) || !Directory.Exists(resolved))
        {
            if (!string.IsNullOrEmpty(resolved) && File.Exists(resolved))
            {
                throw new LaunchException($"A megadott útvonal nem mappa: {resolved}");
            }
            throw new LaunchException($"A megadott mappa nem található: {resolved}");
        }

        try
        {
            _starter.Start(new ProcessStartInfo
            {
                FileName = resolved,
                UseShellExecute = true,
            });
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException)
        {
            throw new LaunchException($"Nem sikerült megnyitni a mappát: {ex.Message}", ex);
        }

        return resolved;
    }

    public string LaunchApp(string? rawPath, IReadOnlyList<string>? args = null)
    {
        var resolved = ResolveLocalPath(rawPath);
        if (string.IsNullOrEmpty(resolved) || !File.Exists(resolved))
        {
            throw new LaunchException($"Az alkalmazás (.exe) nem található: {resolved}");
        }

        var fullPath = Path.GetFullPath(resolved);
        var workingDir = Path.GetDirectoryName(fullPath) ?? string.Empty;
        var ext = Path.GetExtension(fullPath);
        var isDirectExecutable = ext.Equals(".exe", StringComparison.OrdinalIgnoreCase)
            || ext.Equals(".com", StringComparison.OrdinalIgnoreCase)
            || ext.Equals(".bat", StringComparison.OrdinalIgnoreCase)
            || ext.Equals(".cmd", StringComparison.OrdinalIgnoreCase);

        ProcessStartInfo psi;
        if (isDirectExecutable)
        {
            psi = new ProcessStartInfo
            {
                FileName = fullPath,
                WorkingDirectory = workingDir,
                UseShellExecute = false,
            };
            if (args is not null)
            {
                foreach (var arg in args)
                {
                    psi.ArgumentList.Add(arg);
                }
            }
        }
        else
        {
            // Shell-open shortcuts (.lnk), scripts, or project files via their Windows handler.
            psi = new ProcessStartInfo
            {
                FileName = fullPath,
                WorkingDirectory = workingDir,
                Arguments = InputValidator.FormatArguments(args),
                UseShellExecute = true,
            };
        }

        try
        {
            _starter.Start(psi);
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == 740)
        {
            // UAC elevation required; retry through Windows shell execute.
            try
            {
                _starter.Start(new ProcessStartInfo
                {
                    FileName = fullPath,
                    WorkingDirectory = workingDir,
                    Arguments = InputValidator.FormatArguments(args),
                    UseShellExecute = true,
                });
            }
            catch (Exception shellEx)
            {
                throw new LaunchException(
                    $"Nem sikerült rendszergazdai joggal elindítani: {shellEx.Message}",
                    shellEx);
            }
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException)
        {
            throw new LaunchException($"Nem sikerült elindítani az alkalmazást: {ex.Message}", ex);
        }

        return fullPath;
    }

    public string OpenUrl(string? rawUrl)
    {
        if (!InputValidator.TryValidateHttpUrl(rawUrl, out var validated, out var error))
        {
            throw new LaunchException(error);
        }

        try
        {
            _starter.Start(new ProcessStartInfo
            {
                FileName = validated,
                UseShellExecute = true,
            });
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException)
        {
            throw new LaunchException($"Nem sikerült megnyitni a hivatkozást: {ex.Message}", ex);
        }

        return validated;
    }

    public LaunchResult LaunchCard(CardConfig card, string? side = null)
    {
        ArgumentNullException.ThrowIfNull(card);

        switch (card.Type)
        {
            case CardTypes.Folder:
            {
                var target = OpenFolder(card.Path);
                return new LaunchResult(card.Id, card.Title, target, $"Mappa megnyitva: {card.Title}");
            }

            case CardTypes.App:
            {
                var target = LaunchApp(card.Path, card.Args);
                return new LaunchResult(card.Id, card.Title, target, $"Elindítva: {card.Title}");
            }

            case CardTypes.Link:
            {
                var target = OpenUrl(card.Url);
                return new LaunchResult(card.Id, card.Title, target, $"Link megnyitva: {card.Title}");
            }

            case CardTypes.SplitApp:
            {
                if (side is not (null or "left" or "right"))
                {
                    throw new LaunchException($"Érvénytelen split oldal: {side}");
                }
                var chosen = side == "right" ? card.Right : card.Left;
                if (chosen is null)
                {
                    throw new LaunchException("A választott split oldal nincs konfigurálva.");
                }
                var target = LaunchApp(chosen.Path, chosen.Args);
                return new LaunchResult(
                    card.Id,
                    $"{card.Title} ({chosen.Label})",
                    target,
                    $"Elindítva: {card.Title} — {chosen.Label}");
            }

            default:
                throw new LaunchException($"Ismeretlen kártya típus: {card.Type}");
        }
    }

    public LaunchAllSummary LaunchAll(DashboardConfig config)
    {
        var launched = new List<LaunchResult>();
        var failed = new List<LaunchFailure>();

        foreach (var card in config.Cards.Where(c => c.IncludeInLaunchAll))
        {
            try
            {
                launched.Add(LaunchCard(card));
            }
            catch (LaunchException ex)
            {
                failed.Add(new LaunchFailure(card.Id, card.Title, ex.Message));
            }
        }

        return new LaunchAllSummary(launched, failed);
    }
}
