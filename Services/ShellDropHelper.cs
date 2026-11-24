using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using BG3ModdingDashboard.Models;

namespace BG3ModdingDashboard.Services;

public static class ShellDropHelper
{
    public static CardConfig? CreateCardFromDroppedPath(
        string? rawPath,
        string? targetSectionId,
        string defaultAppIconMode)
    {
        var path = InputValidator.SanitizePath(rawPath);
        if (string.IsNullOrEmpty(path))
        {
            return null;
        }

        var normalizedIconMode = IconModes.Normalize(defaultAppIconMode);
        if (normalizedIconMode == IconModes.Vector)
        {
            normalizedIconMode = IconModes.AppOriginal;
        }

        if (Directory.Exists(path))
        {
            var fullDir = Path.GetFullPath(path).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            var folderTitle = Path.GetFileName(fullDir);
            if (string.IsNullOrWhiteSpace(folderTitle))
            {
                folderTitle = fullDir;
            }

            return new CardConfig
            {
                SectionId = string.IsNullOrWhiteSpace(targetSectionId) ? "mod_projects" : targetSectionId,
                Type = CardTypes.Folder,
                Title = folderTitle,
                Subtitle = "Helyi mappa",
                Icon = "folder",
                IconMode = IconModes.Vector,
                AccentColor = "#d4a853",
                Path = fullDir,
            };
        }

        if (!File.Exists(path))
        {
            return null;
        }

        var fullFile = Path.GetFullPath(path);
        var ext = Path.GetExtension(fullFile);

        if (ext.Equals(".url", StringComparison.OrdinalIgnoreCase))
        {
            var parsedUrl = ParseInternetShortcutUrl(fullFile);
            if (!string.IsNullOrEmpty(parsedUrl) && InputValidator.TryValidateHttpUrl(parsedUrl, out var validUrl, out _))
            {
                var urlTitle = Path.GetFileNameWithoutExtension(fullFile);
                return new CardConfig
                {
                    SectionId = string.IsNullOrWhiteSpace(targetSectionId) ? "custom" : targetSectionId,
                    Type = CardTypes.Link,
                    Title = string.IsNullOrWhiteSpace(urlTitle) ? BuildTitleFromUrl(validUrl) : urlTitle,
                    Subtitle = "Webes hivatkozás",
                    Icon = "globe",
                    IconMode = IconModes.Vector,
                    AccentColor = "#4b90f5",
                    Url = validUrl,
                };
            }
            return null;
        }

        if (ext.Equals(".lnk", StringComparison.OrdinalIgnoreCase))
        {
            var lnkTitle = Path.GetFileNameWithoutExtension(fullFile);
            var resolved = TryResolveShortcut(fullFile);
            if (resolved is not null)
            {
                if (!string.IsNullOrWhiteSpace(resolved.TargetPath) && Directory.Exists(resolved.TargetPath))
                {
                    return new CardConfig
                    {
                        SectionId = string.IsNullOrWhiteSpace(targetSectionId) ? "mod_projects" : targetSectionId,
                        Type = CardTypes.Folder,
                        Title = string.IsNullOrWhiteSpace(lnkTitle) ? Path.GetFileName(resolved.TargetPath) : lnkTitle,
                        Subtitle = "Parancsikon mappa",
                        Icon = "folder",
                        IconMode = IconModes.Vector,
                        AccentColor = "#d4a853",
                        Path = resolved.TargetPath,
                    };
                }

                if (!string.IsNullOrWhiteSpace(resolved.TargetPath) && File.Exists(resolved.TargetPath))
                {
                    return new CardConfig
                    {
                        SectionId = string.IsNullOrWhiteSpace(targetSectionId) ? "game_tools" : targetSectionId,
                        Type = CardTypes.App,
                        Title = string.IsNullOrWhiteSpace(lnkTitle) ? Path.GetFileNameWithoutExtension(resolved.TargetPath) : lnkTitle,
                        Subtitle = string.Empty,
                        Icon = "app",
                        IconMode = normalizedIconMode,
                        CustomIconPath = resolved.IconPath,
                        AccentColor = "#4b90f5",
                        Path = resolved.TargetPath,
                        Args = InputValidator.ParseArguments(resolved.Arguments),
                    };
                }
            }

            return new CardConfig
            {
                SectionId = string.IsNullOrWhiteSpace(targetSectionId) ? "game_tools" : targetSectionId,
                Type = CardTypes.App,
                Title = string.IsNullOrWhiteSpace(lnkTitle) ? Path.GetFileName(fullFile) : lnkTitle,
                Subtitle = "Windows parancsikon",
                Icon = "app",
                IconMode = normalizedIconMode,
                AccentColor = "#4b90f5",
                Path = fullFile,
                Args = new List<string>(),
            };
        }

        var isExecutable = ext.Equals(".exe", StringComparison.OrdinalIgnoreCase)
            || ext.Equals(".com", StringComparison.OrdinalIgnoreCase)
            || ext.Equals(".bat", StringComparison.OrdinalIgnoreCase)
            || ext.Equals(".cmd", StringComparison.OrdinalIgnoreCase);

        var fileTitle = Path.GetFileNameWithoutExtension(fullFile);
        if (string.IsNullOrWhiteSpace(fileTitle))
        {
            fileTitle = Path.GetFileName(fullFile);
        }

        return new CardConfig
        {
            SectionId = string.IsNullOrWhiteSpace(targetSectionId)
                ? (isExecutable ? "game_tools" : "custom")
                : targetSectionId,
            Type = CardTypes.App,
            Title = fileTitle,
            Subtitle = isExecutable ? string.Empty : $"{ext.TrimStart('.').ToUpperInvariant()} fájl",
            Icon = isExecutable ? "app" : "scroll",
            IconMode = normalizedIconMode,
            AccentColor = isExecutable ? "#4b90f5" : "#2cb8b8",
            Path = fullFile,
            Args = new List<string>(),
        };
    }

    public static CardConfig? TryCreateCardFromDroppedText(string? rawText, string? targetSectionId)
    {
        if (string.IsNullOrWhiteSpace(rawText))
        {
            return null;
        }

        var firstLine = rawText
            .Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)
            .FirstOrDefault()?.Trim();

        if (!InputValidator.TryValidateHttpUrl(firstLine, out var validUrl, out _))
        {
            return null;
        }

        return new CardConfig
        {
            SectionId = string.IsNullOrWhiteSpace(targetSectionId) ? "custom" : targetSectionId,
            Type = CardTypes.Link,
            Title = BuildTitleFromUrl(validUrl),
            Subtitle = "Webes hivatkozás",
            Icon = "globe",
            IconMode = IconModes.Vector,
            AccentColor = "#4b90f5",
            Url = validUrl,
        };
    }

    private static string? ParseInternetShortcutUrl(string urlFilePath)
    {
        try
        {
            foreach (var line in File.ReadLines(urlFilePath, Encoding.UTF8))
            {
                if (line.StartsWith("URL=", StringComparison.OrdinalIgnoreCase))
                {
                    return line[4..].Trim();
                }
            }
        }
        catch
        {
            return null;
        }
        return null;
    }

    private static string BuildTitleFromUrl(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri))
        {
            return "Web link";
        }

        var host = uri.Host.StartsWith("www.", StringComparison.OrdinalIgnoreCase)
            ? uri.Host[4..]
            : uri.Host;
        return string.IsNullOrWhiteSpace(host) ? "Web link" : host;
    }

    private sealed record ResolvedShortcut(string? TargetPath, string? Arguments, string? IconPath);

    private static ResolvedShortcut? TryResolveShortcut(string lnkPath)
    {
        object? shellObj = null;
        object? shortcutObj = null;
        try
        {
            var shellType = Type.GetTypeFromProgID("WScript.Shell");
            if (shellType is null) return null;

            shellObj = Activator.CreateInstance(shellType);
            if (shellObj is null) return null;

            shortcutObj = shellType.InvokeMember(
                "CreateShortcut",
                System.Reflection.BindingFlags.InvokeMethod,
                null,
                shellObj,
                new object[] { lnkPath });
            if (shortcutObj is null) return null;

            var scType = shortcutObj.GetType();
            var target = scType.InvokeMember("TargetPath", System.Reflection.BindingFlags.GetProperty, null, shortcutObj, null) as string;
            var args = scType.InvokeMember("Arguments", System.Reflection.BindingFlags.GetProperty, null, shortcutObj, null) as string;
            var iconLoc = scType.InvokeMember("IconLocation", System.Reflection.BindingFlags.GetProperty, null, shortcutObj, null) as string;

            string? cleanIconPath = null;
            if (!string.IsNullOrWhiteSpace(iconLoc))
            {
                var candidate = iconLoc.Split(',')[0].Trim();
                if (!string.IsNullOrEmpty(candidate) && File.Exists(candidate))
                {
                    cleanIconPath = candidate;
                }
            }

            return new ResolvedShortcut(target, args, cleanIconPath);
        }
        catch
        {
            return null;
        }
        finally
        {
            if (shortcutObj is not null && Marshal.IsComObject(shortcutObj))
            {
                Marshal.ReleaseComObject(shortcutObj);
            }
            if (shellObj is not null && Marshal.IsComObject(shellObj))
            {
                Marshal.ReleaseComObject(shellObj);
            }
        }
    }
}
