using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Text.Json.Serialization;

namespace BG3ModdingDashboard.Models;

public static class CardTypes
{
    public const string App = "app";
    public const string Folder = "folder";
    public const string Link = "link";
    public const string SplitApp = "split_app";

    public static string GetDisplayLabel(string? type) => type switch
    {
        App => "App",
        Folder => "Mappa",
        Link => "Link",
        SplitApp => "Split App",
        _ => type ?? "Ismeretlen",
    };
}

public static class IconModes
{
    public const string Vector = "vector";
    public const string AppOriginal = "app_original";
    public const string AppThemed = "app_themed";

    public static string Normalize(string? mode) => mode?.Trim().ToLowerInvariant() switch
    {
        AppOriginal => AppOriginal,
        AppThemed => AppThemed,
        _ => Vector,
    };
}

public static class GlobalIconStyles
{
    public const string PerCard = "per_card";
    public const string Original = "original";
    public const string Themed = "themed";

    public static string Normalize(string? style) => style?.Trim().ToLowerInvariant() switch
    {
        Original => Original,
        Themed => Themed,
        _ => PerCard,
    };
}

public static class DockEdges
{
    public const string None = "none";
    public const string Top = "top";
    public const string Bottom = "bottom";
    public const string Left = "left";
    public const string Right = "right";

    public static string Normalize(string? edge) => edge?.Trim().ToLowerInvariant() switch
    {
        Top => Top,
        Bottom => Bottom,
        Left => Left,
        Right => Right,
        _ => None,
    };

    public static bool IsVertical(string? edge) => Normalize(edge) is Left or Right;
}

public sealed class DashboardConfig
{
    [JsonPropertyName("version")]
    public int Version { get; set; } = 1;

    [JsonPropertyName("settings")]
    public AppSettings Settings { get; set; } = new();

    [JsonPropertyName("sections")]
    public List<SectionConfig> Sections { get; set; } = new();

    [JsonPropertyName("cards")]
    public List<CardConfig> Cards { get; set; } = new();

    [JsonPropertyName("todos")]
    public List<TodoItem> Todos { get; set; } = new();

    [JsonPropertyName("notes")]
    public string Notes { get; set; } = string.Empty;

    [JsonPropertyName("snippetTemplates")]
    public List<SnippetTemplate> SnippetTemplates { get; set; } = new();

    [JsonPropertyName("savedUuids")]
    public List<UuidEntry> SavedUuids { get; set; } = new();
}

public sealed class AppSettings
{
    [JsonPropertyName("notesPanelOpen")]
    public bool NotesPanelOpen { get; set; } = true;

    [JsonPropertyName("compactMode")]
    public bool CompactMode { get; set; }

    [JsonPropertyName("appIconStyle")]
    public string AppIconStyle { get; set; } = GlobalIconStyles.PerCard;

    [JsonPropertyName("windowLeft")]
    public double? WindowLeft { get; set; }

    [JsonPropertyName("windowTop")]
    public double? WindowTop { get; set; }

    [JsonPropertyName("windowWidth")]
    public double? WindowWidth { get; set; }

    [JsonPropertyName("windowHeight")]
    public double? WindowHeight { get; set; }

    [JsonPropertyName("windowMaximized")]
    public bool WindowMaximized { get; set; }

    [JsonPropertyName("dockMode")]
    public bool DockMode { get; set; }

    [JsonPropertyName("dockEdge")]
    public string DockEdge { get; set; } = DockEdges.None;

    [JsonPropertyName("dockLeft")]
    public double? DockLeft { get; set; }

    [JsonPropertyName("dockTop")]
    public double? DockTop { get; set; }

    [JsonPropertyName("alwaysOnTop")]
    public bool AlwaysOnTop { get; set; }

    [JsonPropertyName("glassTheme")]
    public bool GlassTheme { get; set; }

    [JsonPropertyName("glassOpacity")]
    public double GlassOpacity { get; set; } = 0.72;

    [JsonPropertyName("autoUpdateOnStartup")]
    public bool AutoUpdateOnStartup { get; set; } = true;

    [JsonPropertyName("updateRepo")]
    public string UpdateRepo { get; set; } = "kobalint/BG3ModdingDashboard";

    [JsonPropertyName("snippetWindowLeft")]
    public double? SnippetWindowLeft { get; set; }

    [JsonPropertyName("snippetWindowTop")]
    public double? SnippetWindowTop { get; set; }

    [JsonPropertyName("snippetWindowWidth")]
    public double? SnippetWindowWidth { get; set; }

    [JsonPropertyName("snippetWindowHeight")]
    public double? SnippetWindowHeight { get; set; }

    [JsonPropertyName("snippetWindowTopmost")]
    public bool SnippetWindowTopmost { get; set; } = true;

    [JsonPropertyName("linkSnippetWindowTopmost")]
    public bool LinkSnippetWindowTopmost { get; set; }

    [JsonPropertyName("snippetActiveTemplateId")]
    public string? SnippetActiveTemplateId { get; set; }

    [JsonPropertyName("snippetActiveUuidId")]
    public string? SnippetActiveUuidId { get; set; }
}

public sealed class SectionConfig
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = string.Empty;

    [JsonPropertyName("title")]
    public string Title { get; set; } = string.Empty;

    [JsonPropertyName("icon")]
    public string Icon { get; set; } = "folder";

    [JsonPropertyName("collapsed")]
    public bool Collapsed { get; set; }
}

public sealed class SplitSideConfig
{
    [JsonPropertyName("label")]
    public string Label { get; set; } = string.Empty;

    [JsonPropertyName("path")]
    public string Path { get; set; } = string.Empty;

    [JsonPropertyName("args")]
    public List<string> Args { get; set; } = new();

    public SplitSideConfig Clone() => new()
    {
        Label = Label,
        Path = Path,
        Args = Args?.ToList() ?? new List<string>(),
    };
}

public sealed class CardConfig
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = string.Empty;

    [JsonPropertyName("sectionId")]
    public string SectionId { get; set; } = string.Empty;

    [JsonPropertyName("type")]
    public string Type { get; set; } = CardTypes.App;

    [JsonPropertyName("title")]
    public string Title { get; set; } = string.Empty;

    [JsonPropertyName("subtitle")]
    public string Subtitle { get; set; } = string.Empty;

    [JsonPropertyName("icon")]
    public string Icon { get; set; } = "app";

    [JsonPropertyName("iconMode")]
    public string IconMode { get; set; } = IconModes.Vector;

    [JsonPropertyName("customIconPath")]
    public string? CustomIconPath { get; set; }

    [JsonPropertyName("accentColor")]
    public string AccentColor { get; set; } = "#d4a853";

    [JsonPropertyName("includeInLaunchAll")]
    public bool IncludeInLaunchAll { get; set; }

    [JsonPropertyName("path")]
    public string? Path { get; set; }

    [JsonPropertyName("args")]
    public List<string>? Args { get; set; }

    [JsonPropertyName("url")]
    public string? Url { get; set; }

    [JsonPropertyName("left")]
    public SplitSideConfig? Left { get; set; }

    [JsonPropertyName("right")]
    public SplitSideConfig? Right { get; set; }

    public CardConfig Clone() => new()
    {
        Id = Id,
        SectionId = SectionId,
        Type = Type,
        Title = Title,
        Subtitle = Subtitle,
        Icon = Icon,
        IconMode = IconMode,
        CustomIconPath = CustomIconPath,
        AccentColor = AccentColor,
        IncludeInLaunchAll = IncludeInLaunchAll,
        Path = Path,
        Args = Args?.ToList(),
        Url = Url,
        Left = Left?.Clone(),
        Right = Right?.Clone(),
    };
}

public sealed class TodoItem
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = string.Empty;

    [JsonPropertyName("text")]
    public string Text { get; set; } = string.Empty;

    [JsonPropertyName("done")]
    public bool Done { get; set; }

    [JsonPropertyName("createdAt")]
    public string CreatedAt { get; set; } = string.Empty;
}

public sealed class SnippetTemplate
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = string.Empty;

    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    [JsonPropertyName("isFavorite")]
    public bool IsFavorite { get; set; }

    [JsonPropertyName("steps")]
    public List<SnippetStep> Steps { get; set; } = new();

    public SnippetTemplate Clone() => new()
    {
        Id = Id,
        Name = Name,
        IsFavorite = IsFavorite,
        Steps = Steps?.Select(s => s.Clone()).ToList() ?? new List<SnippetStep>(),
    };
}

public sealed class SnippetStep
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = string.Empty;

    [JsonPropertyName("note")]
    public string Note { get; set; } = string.Empty;

    [JsonPropertyName("command")]
    public string Command { get; set; } = string.Empty;

    public SnippetStep Clone() => new()
    {
        Id = Id,
        Note = Note,
        Command = Command,
    };
}

public sealed class UuidEntry
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = string.Empty;

    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    [JsonPropertyName("uuid")]
    public string Uuid { get; set; } = string.Empty;

    public UuidEntry Clone() => new()
    {
        Id = Id,
        Name = Name,
        Uuid = Uuid,
    };
}

public static class InputValidator
{
    private static readonly Regex HexColorRegex = new(@"^#[0-9a-fA-F]{6}$", RegexOptions.Compiled);
    private static readonly Regex ArgTokenRegex = new("\"([^\"]*)\"|'([^']*)'|(\\S+)", RegexOptions.Compiled);

    public static string SanitizePath(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return string.Empty;
        }

        var cleaned = raw.Trim();
        while (cleaned.Length >= 2 &&
               ((cleaned.StartsWith('"') && cleaned.EndsWith('"')) ||
                (cleaned.StartsWith('\'') && cleaned.EndsWith('\''))))
        {
            cleaned = cleaned[1..^1].Trim();
        }
        return cleaned;
    }

    public static bool TryValidateHttpUrl(string? raw, out string normalized, out string error)
    {
        normalized = (raw ?? string.Empty).Trim();
        if (string.IsNullOrEmpty(normalized) || normalized.Any(ch => char.IsWhiteSpace(ch) || char.IsControl(ch)))
        {
            error = "Érvénytelen URL. Csak http:// vagy https:// kezdetű webcím adható meg.";
            return false;
        }

        if (!Uri.TryCreate(normalized, UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps) ||
            string.IsNullOrWhiteSpace(uri.Host))
        {
            error = "Érvénytelen URL. Csak http:// vagy https:// kezdetű webcím adható meg.";
            return false;
        }

        error = string.Empty;
        return true;
    }

    public static string NormalizeAccentColor(string? raw)
    {
        var cleaned = (raw ?? string.Empty).Trim();
        if (!HexColorRegex.IsMatch(cleaned))
        {
            throw new ArgumentException("A kiemelő szín formátuma #RRGGBB kell legyen.");
        }
        return cleaned.ToLowerInvariant();
    }

    public static void ValidateAndNormalizeCard(CardConfig card)
    {
        ArgumentNullException.ThrowIfNull(card);

        card.SectionId = (card.SectionId ?? string.Empty).Trim();
        if (string.IsNullOrEmpty(card.SectionId))
        {
            throw new ArgumentException("A szekció azonosítója kötelező.");
        }

        card.Title = (card.Title ?? string.Empty).Trim();
        if (string.IsNullOrEmpty(card.Title))
        {
            throw new ArgumentException("A gomb neve nem lehet üres.");
        }

        card.Subtitle = (card.Subtitle ?? string.Empty).Trim();
        card.Icon = string.IsNullOrWhiteSpace(card.Icon) ? "app" : card.Icon.Trim();
        card.IconMode = IconModes.Normalize(card.IconMode);
        var sanitizedIconPath = SanitizePath(card.CustomIconPath);
        card.CustomIconPath = string.IsNullOrEmpty(sanitizedIconPath) ? null : sanitizedIconPath;
        card.AccentColor = NormalizeAccentColor(card.AccentColor);

        switch (card.Type)
        {
            case CardTypes.Folder:
            case CardTypes.App:
                var sanitizedPath = SanitizePath(card.Path);
                if (string.IsNullOrEmpty(sanitizedPath))
                {
                    var label = card.Type == CardTypes.Folder ? "mappa" : "alkalmazás (.exe)";
                    throw new ArgumentException($"A(z) {label} elérési útja kötelező.");
                }
                card.Path = sanitizedPath;
                card.Args = card.Type == CardTypes.App ? (card.Args ?? new List<string>()) : null;
                card.Url = null;
                card.Left = null;
                card.Right = null;
                break;

            case CardTypes.Link:
                if (!TryValidateHttpUrl(card.Url, out var normalizedUrl, out var urlError))
                {
                    throw new ArgumentException(urlError);
                }
                card.Url = normalizedUrl;
                card.Path = null;
                card.Args = null;
                card.Left = null;
                card.Right = null;
                break;

            case CardTypes.SplitApp:
                if (card.Left is null || card.Right is null)
                {
                    throw new ArgumentException("A Split App típushoz mindkét fél (bal és jobb oldal) kitöltése kötelező.");
                }
                card.Left.Label = (card.Left.Label ?? string.Empty).Trim();
                card.Left.Path = SanitizePath(card.Left.Path);
                card.Right.Label = (card.Right.Label ?? string.Empty).Trim();
                card.Right.Path = SanitizePath(card.Right.Path);

                if (string.IsNullOrEmpty(card.Left.Label) || string.IsNullOrEmpty(card.Right.Label))
                {
                    throw new ArgumentException("A split gomb felirata nem lehet üres.");
                }
                if (string.IsNullOrEmpty(card.Left.Path) || string.IsNullOrEmpty(card.Right.Path))
                {
                    throw new ArgumentException("A split gomb .exe útvonala nem lehet üres.");
                }

                card.Left.Args ??= new List<string>();
                card.Right.Args ??= new List<string>();
                card.Path = null;
                card.Args = null;
                card.Url = null;
                break;

            default:
                throw new ArgumentException($"Ismeretlen gomb típus: {card.Type}");
        }
    }

    public static List<string> ParseArguments(string? raw)
    {
        var result = new List<string>();
        if (string.IsNullOrWhiteSpace(raw))
        {
            return result;
        }

        foreach (Match match in ArgTokenRegex.Matches(raw))
        {
            if (match.Groups[1].Success) result.Add(match.Groups[1].Value);
            else if (match.Groups[2].Success) result.Add(match.Groups[2].Value);
            else if (match.Groups[3].Success) result.Add(match.Groups[3].Value);
        }
        return result;
    }

    public static string FormatArguments(IReadOnlyList<string>? args)
    {
        if (args is null || args.Count == 0)
        {
            return string.Empty;
        }

        return string.Join(" ", args.Select(a =>
            a.Any(char.IsWhiteSpace) ? $"\"{a}\"" : a));
    }
}
