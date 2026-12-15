using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace Glacier.Notebook.Core.Widgets;

/// <summary>
/// Supported reactive UI widget control kinds bound to notebook session variables.
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter<NotebookWidgetKind>))]
public enum NotebookWidgetKind
{
    Slider,
    Dropdown,
    Toggle,
    TextInput
}

/// <summary>
/// Serializable widget descriptor emitted via <c>application/vnd.glacier.widget+json</c>.
/// </summary>
public sealed record NotebookWidgetDefinition(
    string Id,
    string VariableName,
    NotebookWidgetKind Kind,
    string Label,
    string? StringValue = null,
    double? NumericValue = null,
    bool? BoolValue = null,
    double Min = 0,
    double Max = 100,
    double Step = 1,
    IReadOnlyList<string>? Options = null,
    string? InputHint = null,
    string? SourceCellId = null)
{
    /// <summary>
    /// Deserializes a widget payload using the source-generated <see cref="System.Text.Json.Serialization.JsonSerializerContext"/>.
    /// </summary>
    public static NotebookWidgetDefinition? TryFromJson(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
            return null;
        try
        {
            return System.Text.Json.JsonSerializer.Deserialize(json, NotebookWidgetJsonContext.Default.NotebookWidgetDefinition);
        }
        catch
        {
            return null;
        }
    }
}

[JsonSourceGenerationOptions(WriteIndented = false, PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(NotebookWidgetDefinition))]
internal partial class NotebookWidgetJsonContext : JsonSerializerContext
{
}
