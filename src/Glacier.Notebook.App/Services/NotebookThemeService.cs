using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace Glacier.Notebook.App.Services;

public sealed record AccentPreset(
    string Id,
    string DisplayName,
    string SwatchHex,
    string DarkPrimaryHex,
    string DarkHoverHex,
    string DarkTextHex,
    string DarkSubtleHex,
    string LightPrimaryHex,
    string LightHoverHex,
    string LightTextHex,
    string LightSubtleHex);

/// <summary>
/// Strict allowlisted accent-color preset catalog matching the Glacier brand guidelines.
/// Exposes exactly 4 validated hex CSS variables per preset with zero arbitrary CSS injection.
/// </summary>
public static partial class NotebookThemeService
{
    public const string DefaultAccentPresetId = "cyan";

    [GeneratedRegex(@"^#[0-9a-fA-F]{6}([0-9a-fA-F]{2})?$")]
    private static partial Regex SafeHexColorRegex();

    private static readonly IReadOnlyList<AccentPreset> Catalog =
    [
        new AccentPreset(
            Id: "cyan",
            DisplayName: "Glacial Cyan",
            SwatchHex: "#06b6d4",
            DarkPrimaryHex: "#06b6d4",
            DarkHoverHex: "#0891b2",
            DarkTextHex: "#22d3ee",
            DarkSubtleHex: "#06b6d426",
            LightPrimaryHex: "#0891b2",
            LightHoverHex: "#0e7490",
            LightTextHex: "#0e7490",
            LightSubtleHex: "#0891b21f"),
        new AccentPreset(
            Id: "emerald",
            DisplayName: "Emerald",
            SwatchHex: "#10b981",
            DarkPrimaryHex: "#10b981",
            DarkHoverHex: "#059669",
            DarkTextHex: "#34d399",
            DarkSubtleHex: "#10b98126",
            LightPrimaryHex: "#059669",
            LightHoverHex: "#047857",
            LightTextHex: "#047857",
            LightSubtleHex: "#0596691f"),
        new AccentPreset(
            Id: "amber",
            DisplayName: "Amber",
            SwatchHex: "#f59e0b",
            DarkPrimaryHex: "#f59e0b",
            DarkHoverHex: "#d97706",
            DarkTextHex: "#fbbf24",
            DarkSubtleHex: "#f59e0b26",
            LightPrimaryHex: "#d97706",
            LightHoverHex: "#b45309",
            LightTextHex: "#b45309",
            LightSubtleHex: "#d977061f"),
        new AccentPreset(
            Id: "violet",
            DisplayName: "Violet",
            SwatchHex: "#8b5cf6",
            DarkPrimaryHex: "#8b5cf6",
            DarkHoverHex: "#7c3aed",
            DarkTextHex: "#a78bfa",
            DarkSubtleHex: "#8b5cf626",
            LightPrimaryHex: "#7c3aed",
            LightHoverHex: "#6d28d9",
            LightTextHex: "#6d28d9",
            LightSubtleHex: "#7c3aed1f"),
        new AccentPreset(
            Id: "rose",
            DisplayName: "Rose",
            SwatchHex: "#f43f5e",
            DarkPrimaryHex: "#f43f5e",
            DarkHoverHex: "#e11d48",
            DarkTextHex: "#fb7185",
            DarkSubtleHex: "#f43f5e26",
            LightPrimaryHex: "#e11d48",
            LightHoverHex: "#be123c",
            LightTextHex: "#be123c",
            LightSubtleHex: "#e11d481f")
    ];

    private static readonly Dictionary<string, AccentPreset> PresetsById =
        Catalog.ToDictionary(p => p.Id, StringComparer.OrdinalIgnoreCase);

    public static IReadOnlyList<AccentPreset> Presets => Catalog;

    public static string NormalizePresetId(string? rawId)
    {
        if (string.IsNullOrWhiteSpace(rawId))
            return DefaultAccentPresetId;

        string trimmed = rawId.Trim();
        if (trimmed.Equals("glacial", StringComparison.OrdinalIgnoreCase) ||
            trimmed.Equals("ice", StringComparison.OrdinalIgnoreCase) ||
            trimmed.Equals("glacial-cyan", StringComparison.OrdinalIgnoreCase))
        {
            return DefaultAccentPresetId;
        }

        return PresetsById.ContainsKey(trimmed) ? PresetsById[trimmed].Id : DefaultAccentPresetId;
    }

    public static IReadOnlyDictionary<string, string> GetCssVariables(string? rawId, bool isLightTheme)
    {
        AccentPreset preset = PresetsById[NormalizePresetId(rawId)];
        var dict = isLightTheme
            ? new Dictionary<string, string>(4, StringComparer.Ordinal)
            {
                ["--accent-primary"] = preset.LightPrimaryHex,
                ["--accent-hover"] = preset.LightHoverHex,
                ["--accent-text"] = preset.LightTextHex,
                ["--accent-subtle"] = preset.LightSubtleHex
            }
            : new Dictionary<string, string>(4, StringComparer.Ordinal)
            {
                ["--accent-primary"] = preset.DarkPrimaryHex,
                ["--accent-hover"] = preset.DarkHoverHex,
                ["--accent-text"] = preset.DarkTextHex,
                ["--accent-subtle"] = preset.DarkSubtleHex
            };

        foreach (var kvp in dict)
        {
            if (!SafeHexColorRegex().IsMatch(kvp.Value))
                throw new InvalidOperationException($"Unsafe accent hex token '{kvp.Value}' for {kvp.Key}.");
        }

        return dict;
    }
}
