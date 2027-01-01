using System.Text.RegularExpressions;

namespace BG3ModdingDashboard.Services;

public static class UuidSubstitutionHelper
{
    private static readonly Regex StandardUuidRegex = new(
        @"(?<![0-9a-fA-F])[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}(?![0-9a-fA-F])",
        RegexOptions.Compiled);

    private static readonly Regex UuidSlotRegex = new(
        @"(?<![0-9a-fA-F])[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}(?![0-9a-fA-F])|\{\{\s*UUID\s*\}\}|\{\s*UUID\s*\}|<\s*UUID\s*>|\bITEM_ROOT_TEMPLATE_UUID\b|\bROOT_TEMPLATE_UUID\b|\bTEMPLATE_UUID\b|(?<=[""'])\s*TemplateId\s*(?=[""'])",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);

    public static string ExtractUuidFromClipboard(string? clipboardText)
    {
        if (string.IsNullOrWhiteSpace(clipboardText))
        {
            return string.Empty;
        }

        var match = StandardUuidRegex.Match(clipboardText);
        return match.Success ? match.Value : string.Empty;
    }

    public static bool HasUuidSlot(string? command) =>
        !string.IsNullOrWhiteSpace(command) && UuidSlotRegex.IsMatch(command);

    public static string ApplyUuid(string command, string? activeUuid)
    {
        if (string.IsNullOrEmpty(command) || string.IsNullOrWhiteSpace(activeUuid))
        {
            return command;
        }

        var cleaned = activeUuid.Trim();
        return UuidSlotRegex.Replace(command, _ => cleaned);
    }
}
