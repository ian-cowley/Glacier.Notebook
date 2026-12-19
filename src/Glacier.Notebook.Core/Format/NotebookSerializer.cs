using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Glacier.Notebook.Core.Models;
using Glacier.Notebook.Core.Rendering;

namespace Glacier.Notebook.Core.Format;

// ── Native .glnb DTOs (source-generated System.Text.Json) ────────────────────

internal sealed class GlnbDocumentDto
{
    public string Id { get; set; } = string.Empty;
    public string Title { get; set; } = "Untitled Notebook";
    public string FormatVersion { get; set; } = "2.0";
    public NotebookExecutionMode ExecutionMode { get; set; } = NotebookExecutionMode.ReactiveDag;
    public DateTimeOffset CreatedUtc { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset ModifiedUtc { get; set; } = DateTimeOffset.UtcNow;
    public Dictionary<string, string> Metadata { get; set; } = new();
    public List<GlnbCellDto> Cells { get; set; } = new();
}

internal sealed class GlnbCellDto
{
    public string Id { get; set; } = string.Empty;
    public CellKind Kind { get; set; } = CellKind.CSharp;
    public string Source { get; set; } = string.Empty;
    public int? ExecutionCount { get; set; }
    public Dictionary<string, string> Metadata { get; set; } = new();
    public GlnbExecutionDto? LastResult { get; set; }
}

internal sealed class GlnbExecutionDto
{
    public int ExecutionOrder { get; set; }
    public bool Success { get; set; }
    public string StdOut { get; set; } = string.Empty;
    public List<NotebookOutput> Outputs { get; set; } = new();
    public List<CellDiagnostic> Diagnostics { get; set; } = new();
    public string? ErrorMessage { get; set; }
    public string? StackTrace { get; set; }
    public double ElapsedMs { get; set; }
    public long AllocatedBytes { get; set; }
}

// ── Jupyter .ipynb (nbformat 4.5) DTOs ───────────────────────────────────────

internal sealed class IpynbNotebookDto
{
    [JsonPropertyName("nbformat")]
    public int NbFormat { get; set; } = 4;

    [JsonPropertyName("nbformat_minor")]
    public int NbFormatMinor { get; set; } = 5;

    [JsonPropertyName("metadata")]
    public IpynbMetadataDto Metadata { get; set; } = new();

    [JsonPropertyName("cells")]
    public List<IpynbCellDto> Cells { get; set; } = new();
}

internal sealed class IpynbMetadataDto
{
    [JsonPropertyName("kernelspec")]
    public IpynbKernelSpecDto? KernelSpec { get; set; }

    [JsonPropertyName("language_info")]
    public IpynbLanguageInfoDto? LanguageInfo { get; set; }

    [JsonPropertyName("glacier_title")]
    public string? GlacierTitle { get; set; }
}

internal sealed class IpynbKernelSpecDto
{
    [JsonPropertyName("display_name")]
    public string DisplayName { get; set; } = ".NET (C# · Glacier Notebook)";

    [JsonPropertyName("language")]
    public string Language { get; set; } = "C#";

    [JsonPropertyName("name")]
    public string Name { get; set; } = "glacier-csharp";
}

internal sealed class IpynbLanguageInfoDto
{
    [JsonPropertyName("name")]
    public string Name { get; set; } = "C#";

    [JsonPropertyName("version")]
    public string Version { get; set; } = "14.0";

    [JsonPropertyName("file_extension")]
    public string FileExtension { get; set; } = ".cs";
}

internal sealed class IpynbCellDto
{
    [JsonPropertyName("id")]
    public string? Id { get; set; }

    [JsonPropertyName("cell_type")]
    public string CellType { get; set; } = "code";

    [JsonPropertyName("execution_count")]
    public int? ExecutionCount { get; set; }

    [JsonPropertyName("metadata")]
    public Dictionary<string, JsonElement>? Metadata { get; set; }

    [JsonPropertyName("source")]
    public JsonElement Source { get; set; }

    [JsonPropertyName("outputs")]
    public List<IpynbOutputDto>? Outputs { get; set; }
}

internal sealed class IpynbOutputDto
{
    [JsonPropertyName("output_type")]
    public string OutputType { get; set; } = "display_data";

    [JsonPropertyName("name")]
    public string? Name { get; set; }

    [JsonPropertyName("text")]
    public JsonElement? Text { get; set; }

    [JsonPropertyName("data")]
    public Dictionary<string, JsonElement>? Data { get; set; }

    [JsonPropertyName("metadata")]
    public Dictionary<string, JsonElement>? Metadata { get; set; }

    [JsonPropertyName("execution_count")]
    public int? ExecutionCount { get; set; }

    [JsonPropertyName("ename")]
    public string? EName { get; set; }

    [JsonPropertyName("evalue")]
    public string? EValue { get; set; }

    [JsonPropertyName("traceback")]
    public List<string>? Traceback { get; set; }
}

[JsonSourceGenerationOptions(WriteIndented = true, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(GlnbDocumentDto))]
[JsonSerializable(typeof(IpynbNotebookDto))]
[JsonSerializable(typeof(List<string>))]
[JsonSerializable(typeof(Dictionary<string, JsonElement>))]
internal partial class NotebookJsonContext : JsonSerializerContext
{
}

/// <summary>
/// Source-generated <see cref="System.Text.Json"/> serializer for native <c>.glnb</c> notebooks
/// and Jupyter <c>.ipynb</c> (nbformat v4.5) import and export.
/// </summary>
public static class NotebookSerializer
{
    /// <summary>
    /// Serializes a <see cref="NotebookDocument"/> to native <c>.glnb</c> JSON.
    /// </summary>
    public static string SerializeGlnb(NotebookDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        var dto = new GlnbDocumentDto
        {
            Id = document.Id,
            Title = document.Title,
            FormatVersion = document.FormatVersion,
            ExecutionMode = document.ExecutionMode,
            CreatedUtc = document.CreatedUtc,
            ModifiedUtc = document.ModifiedUtc,
            Metadata = new Dictionary<string, string>(document.Metadata),
            Cells = document.Cells.Select(static c => new GlnbCellDto
            {
                Id = c.Id,
                Kind = c.Kind,
                Source = c.Source,
                ExecutionCount = c.ExecutionCount,
                Metadata = new Dictionary<string, string>(c.Metadata),
                LastResult = c.LastResult is null ? null : new GlnbExecutionDto
                {
                    ExecutionOrder = c.LastResult.ExecutionOrder,
                    Success = c.LastResult.Success,
                    StdOut = c.LastResult.StdOut,
                    Outputs = c.LastResult.Outputs.ToList(),
                    Diagnostics = c.LastResult.Diagnostics.ToList(),
                    ErrorMessage = c.LastResult.ErrorMessage,
                    StackTrace = c.LastResult.StackTrace,
                    ElapsedMs = c.LastResult.ElapsedMs,
                    AllocatedBytes = c.LastResult.AllocatedBytes
                }
            }).ToList()
        };

        return JsonSerializer.Serialize(dto, NotebookJsonContext.Default.GlnbDocumentDto);
    }

    /// <summary>
    /// Deserializes a native <c>.glnb</c> JSON payload into a <see cref="NotebookDocument"/>.
    /// </summary>
    public static NotebookDocument DeserializeGlnb(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
            throw new ArgumentException("Notebook JSON cannot be empty.", nameof(json));

        var dto = JsonSerializer.Deserialize(json, NotebookJsonContext.Default.GlnbDocumentDto)
            ?? throw new InvalidDataException("Invalid .glnb notebook payload.");

        var seenIds = new HashSet<string>(StringComparer.Ordinal);
        var cells = new List<NotebookCell>();
        foreach (var c in dto.Cells ?? new List<GlnbCellDto>())
        {
            if (c is null) continue;
            cells.Add(new NotebookCell
            {
                Id = MakeUniqueCellId(c.Id, seenIds),
                Kind = c.Kind,
                Source = c.Source ?? string.Empty,
                ExecutionCount = c.ExecutionCount,
                Metadata = c.Metadata ?? new Dictionary<string, string>(),
                LastResult = c.LastResult is null ? null : new CellExecutionResult(
                    c.LastResult.ExecutionOrder,
                    c.LastResult.Success,
                    c.LastResult.StdOut ?? string.Empty,
                    SanitizeImportedOutputs(c.LastResult.Outputs),
                    c.LastResult.Diagnostics ?? new List<CellDiagnostic>(),
                    c.LastResult.ErrorMessage,
                    c.LastResult.StackTrace,
                    c.LastResult.ElapsedMs,
                    c.LastResult.AllocatedBytes,
                    Array.Empty<VariableSnapshot>())
            });
        }

        return new NotebookDocument
        {
            Id = string.IsNullOrWhiteSpace(dto.Id) ? Guid.NewGuid().ToString("N")[..12] : dto.Id,
            Title = string.IsNullOrWhiteSpace(dto.Title) ? "Untitled Notebook" : dto.Title,
            FormatVersion = string.IsNullOrWhiteSpace(dto.FormatVersion) ? "2.0" : dto.FormatVersion,
            ExecutionMode = dto.ExecutionMode,
            CreatedUtc = dto.CreatedUtc,
            ModifiedUtc = dto.ModifiedUtc,
            Metadata = dto.Metadata ?? new Dictionary<string, string>(),
            IsTrusted = false,
            Cells = cells
        };
    }

    /// <summary>
    /// Exports a <see cref="NotebookDocument"/> to Jupyter <c>.ipynb</c> (nbformat 4.5) JSON.
    /// </summary>
    public static string ExportIpynb(NotebookDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);

        var ipynb = new IpynbNotebookDto
        {
            NbFormat = 4,
            NbFormatMinor = 5,
            Metadata = new IpynbMetadataDto
            {
                GlacierTitle = document.Title,
                KernelSpec = new IpynbKernelSpecDto(),
                LanguageInfo = new IpynbLanguageInfoDto()
            },
            Cells = new List<IpynbCellDto>(document.Cells.Count)
        };

        foreach (NotebookCell cell in document.Cells)
        {
            var meta = new Dictionary<string, JsonElement>();
            if (cell.Kind == CellKind.Sql)
            {
                meta["glacier_cell_kind"] = JsonSerializer.SerializeToElement("sql", NotebookJsonContext.Default.String);
            }

            string sourceText = cell.Kind == CellKind.Sql && !cell.Source.TrimStart().StartsWith("%%sql", StringComparison.OrdinalIgnoreCase)
                ? $"%%sql\n{cell.Source}"
                : cell.Source;

            var dto = new IpynbCellDto
            {
                Id = cell.Id,
                CellType = cell.Kind == CellKind.Markdown ? "markdown" : "code",
                ExecutionCount = cell.Kind == CellKind.Markdown ? null : cell.ExecutionCount,
                Metadata = meta,
                Source = ToSourceLinesElement(sourceText),
                Outputs = cell.Kind == CellKind.Markdown ? null : ExportOutputs(cell)
            };

            ipynb.Cells.Add(dto);
        }

        return JsonSerializer.Serialize(ipynb, NotebookJsonContext.Default.IpynbNotebookDto);
    }

    /// <summary>
    /// Imports a Jupyter <c>.ipynb</c> (nbformat 4.x) JSON payload into a <see cref="NotebookDocument"/>.
    /// </summary>
    public static NotebookDocument ImportIpynb(string json, string? titleOverride = null)
    {
        if (string.IsNullOrWhiteSpace(json))
            throw new ArgumentException("Jupyter .ipynb JSON cannot be empty.", nameof(json));

        var ipynb = JsonSerializer.Deserialize(json, NotebookJsonContext.Default.IpynbNotebookDto)
            ?? throw new InvalidDataException("Invalid Jupyter .ipynb payload.");

        string title = !string.IsNullOrWhiteSpace(titleOverride)
            ? titleOverride
            : (!string.IsNullOrWhiteSpace(ipynb.Metadata?.GlacierTitle) ? ipynb.Metadata.GlacierTitle : "Imported Jupyter Notebook");

        var doc = new NotebookDocument
        {
            Title = title,
            FormatVersion = $"{ipynb.NbFormat}.{ipynb.NbFormatMinor}",
            IsTrusted = false
        };

        if (ipynb.Cells is null)
            return doc;

        var seenIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (IpynbCellDto cellDto in ipynb.Cells)
        {
            if (cellDto is null)
                continue;
            string rawSource = ReadJupyterText(cellDto.Source);
            CellKind kind = DetermineCellKind(cellDto, ref rawSource);

            var cell = new NotebookCell
            {
                Id = MakeUniqueCellId(cellDto.Id, seenIds),
                Kind = kind,
                Source = rawSource,
                ExecutionCount = cellDto.ExecutionCount
            };

            if (cellDto.Outputs is { Count: > 0 })
            {
                cell.LastResult = ImportOutputs(cellDto.Outputs, cellDto.ExecutionCount ?? 0);
            }

            doc.Cells.Add(cell);
        }

        return doc;
    }

    private static string MakeUniqueCellId(string? rawId, HashSet<string> seenIds)
    {
        string baseId = string.IsNullOrWhiteSpace(rawId) ? Guid.NewGuid().ToString("N")[..12] : rawId.Trim();
        if (seenIds.Add(baseId))
            return baseId;

        int suffix = 2;
        while (true)
        {
            string candidate = $"{baseId}_{suffix}";
            if (seenIds.Add(candidate))
                return candidate;
            suffix++;
        }
    }

    /// <summary>
    /// Automatically detects <c>.glnb</c> vs <c>.ipynb</c> from file extension or JSON shape.
    /// </summary>
    public static NotebookDocument DeserializeAuto(string json, string? fileName = null)
    {
        if (!string.IsNullOrWhiteSpace(fileName) && fileName.EndsWith(".ipynb", StringComparison.OrdinalIgnoreCase))
        {
            return ImportIpynb(json, Path.GetFileNameWithoutExtension(fileName));
        }

        if (json.Contains("\"nbformat\"", StringComparison.Ordinal))
        {
            string? title = !string.IsNullOrWhiteSpace(fileName) ? Path.GetFileNameWithoutExtension(fileName) : null;
            return ImportIpynb(json, title);
        }

        return DeserializeGlnb(json);
    }

    private static CellKind DetermineCellKind(IpynbCellDto cellDto, ref string source)
    {
        if (string.Equals(cellDto.CellType, "markdown", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(cellDto.CellType, "raw", StringComparison.OrdinalIgnoreCase))
        {
            return CellKind.Markdown;
        }

        if (cellDto.Metadata != null &&
            cellDto.Metadata.TryGetValue("glacier_cell_kind", out JsonElement kindEl) &&
            kindEl.ValueKind == JsonValueKind.String &&
            string.Equals(kindEl.GetString(), "sql", StringComparison.OrdinalIgnoreCase))
        {
            source = StripSqlMagic(source);
            return CellKind.Sql;
        }

        string trimmed = source.TrimStart();
        if (trimmed.StartsWith("%%sql", StringComparison.OrdinalIgnoreCase) ||
            trimmed.StartsWith("#!sql", StringComparison.OrdinalIgnoreCase))
        {
            source = StripSqlMagic(source);
            return CellKind.Sql;
        }

        return CellKind.CSharp;
    }

    private static string StripSqlMagic(string source)
    {
        string normalized = source.Replace("\r\n", "\n");
        int nl = normalized.IndexOf('\n');
        string firstLine = nl >= 0 ? normalized[..nl].Trim() : normalized.Trim();
        if (firstLine.Equals("%%sql", StringComparison.OrdinalIgnoreCase) ||
            firstLine.Equals("#!sql", StringComparison.OrdinalIgnoreCase))
        {
            return nl >= 0 ? normalized[(nl + 1)..] : string.Empty;
        }
        return source;
    }

    private static List<IpynbOutputDto> ExportOutputs(NotebookCell cell)
    {
        var result = new List<IpynbOutputDto>();
        if (cell.LastResult is null) return result;

        if (!string.IsNullOrEmpty(cell.LastResult.StdOut))
        {
            result.Add(new IpynbOutputDto
            {
                OutputType = "stream",
                Name = "stdout",
                Text = ToSourceLinesElement(cell.LastResult.StdOut)
            });
        }

        foreach (NotebookOutput output in cell.LastResult.Outputs)
        {
            var data = new Dictionary<string, JsonElement>();
            if (string.Equals(output.MimeType, NotebookMimeTypes.ImagePngBase64, StringComparison.OrdinalIgnoreCase))
            {
                data["image/png"] = JsonSerializer.SerializeToElement(output.Content, NotebookJsonContext.Default.String);
            }
            else if (string.Equals(output.MimeType, NotebookMimeTypes.ImageJpegBase64, StringComparison.OrdinalIgnoreCase))
            {
                data["image/jpeg"] = JsonSerializer.SerializeToElement(output.Content, NotebookJsonContext.Default.String);
            }
            else if (string.Equals(output.MimeType, NotebookMimeTypes.ImageWebpBase64, StringComparison.OrdinalIgnoreCase))
            {
                data["image/webp"] = JsonSerializer.SerializeToElement(output.Content, NotebookJsonContext.Default.String);
            }
            else if (string.Equals(output.MimeType, NotebookMimeTypes.ImageSvg, StringComparison.OrdinalIgnoreCase))
            {
                data["image/svg+xml"] = ToSourceLinesElement(output.Content);
            }
            else if (string.Equals(output.MimeType, NotebookMimeTypes.GlacierWidgetJson, StringComparison.OrdinalIgnoreCase))
            {
                data[NotebookMimeTypes.GlacierWidgetJson] = JsonSerializer.SerializeToElement(output.Content, NotebookJsonContext.Default.String);
            }
            else if (string.Equals(output.MimeType, NotebookMimeTypes.TextHtml, StringComparison.OrdinalIgnoreCase))
            {
                data["text/html"] = ToSourceLinesElement(output.Content);
            }
            else
            {
                data["text/plain"] = ToSourceLinesElement(output.Content);
            }

            if (!string.IsNullOrEmpty(output.PlainText) && !data.ContainsKey("text/plain"))
            {
                data["text/plain"] = ToSourceLinesElement(output.PlainText);
            }

            if (!string.IsNullOrEmpty(output.JsonData))
            {
                data[NotebookMimeTypes.GlacierDataFrameJson] = JsonSerializer.SerializeToElement(output.JsonData, NotebookJsonContext.Default.String);
            }

            result.Add(new IpynbOutputDto
            {
                OutputType = "display_data",
                Data = data,
                Metadata = new Dictionary<string, JsonElement>()
            });
        }

        if (!cell.LastResult.Success && !string.IsNullOrEmpty(cell.LastResult.ErrorMessage))
        {
            var tb = new List<string> { cell.LastResult.ErrorMessage };
            if (!string.IsNullOrEmpty(cell.LastResult.StackTrace))
                tb.Add(cell.LastResult.StackTrace);

            result.Add(new IpynbOutputDto
            {
                OutputType = "error",
                EName = "ExecutionError",
                EValue = cell.LastResult.ErrorMessage,
                Traceback = tb
            });
        }

        return result;
    }

    private static CellExecutionResult ImportOutputs(List<IpynbOutputDto> outputs, int executionCount)
    {
        var stdout = new StringBuilder();
        var mappedOutputs = new List<NotebookOutput>();
        string? errMsg = null;
        string? stackTrace = null;
        bool success = true;

        foreach (IpynbOutputDto item in outputs)
        {
            if (item is null)
                continue;
            if (string.Equals(item.OutputType, "stream", StringComparison.OrdinalIgnoreCase) && item.Text.HasValue)
            {
                stdout.AppendLine(ReadJupyterText(item.Text.Value));
            }
            else if (string.Equals(item.OutputType, "error", StringComparison.OrdinalIgnoreCase))
            {
                success = false;
                errMsg = item.EValue ?? item.EName ?? "Error";
                if (item.Traceback is { Count: > 0 })
                    stackTrace = string.Join('\n', item.Traceback);
            }
            else if (item.Data is { Count: > 0 })
            {
                string? plain = item.Data.TryGetValue("text/plain", out var pEl) ? ReadJupyterText(pEl) : null;
                string? json = item.Data.TryGetValue(NotebookMimeTypes.GlacierDataFrameJson, out var jEl) ? ReadJupyterText(jEl) : null;

                if (item.Data.TryGetValue(NotebookMimeTypes.GlacierWidgetJson, out var widgetEl))
                {
                    string widgetJson = ReadJupyterText(widgetEl);
                    mappedOutputs.Add(new NotebookOutput(NotebookMimeTypes.GlacierWidgetJson, widgetJson, plain, JsonData: widgetJson, IsUntrusted: true));
                }
                else if (item.Data.TryGetValue("image/svg+xml", out var svgEl))
                {
                    string cleanSvg = NotebookHtmlSanitizer.SanitizeSvg(ReadJupyterText(svgEl));
                    mappedOutputs.Add(new NotebookOutput(NotebookMimeTypes.ImageSvg, cleanSvg, plain, JsonData: json, IsUntrusted: true));
                }
                else if (item.Data.TryGetValue("image/png", out var pngEl))
                {
                    mappedOutputs.Add(new NotebookOutput(NotebookMimeTypes.ImagePngBase64, ReadJupyterText(pngEl).Trim(), plain, JsonData: json, IsUntrusted: true));
                }
                else if (item.Data.TryGetValue("image/jpeg", out var jpegEl))
                {
                    mappedOutputs.Add(new NotebookOutput(NotebookMimeTypes.ImageJpegBase64, ReadJupyterText(jpegEl).Trim(), plain, JsonData: json, IsUntrusted: true));
                }
                else if (item.Data.TryGetValue("image/webp", out var webpEl))
                {
                    mappedOutputs.Add(new NotebookOutput(NotebookMimeTypes.ImageWebpBase64, ReadJupyterText(webpEl).Trim(), plain, JsonData: json, IsUntrusted: true));
                }
                else if (item.Data.TryGetValue("text/html", out var htmlEl))
                {
                    string cleanHtml = NotebookHtmlSanitizer.SanitizeHtml(ReadJupyterText(htmlEl));
                    mappedOutputs.Add(new NotebookOutput(NotebookMimeTypes.TextHtml, cleanHtml, plain, JsonData: json, IsUntrusted: true));
                }
                else if (plain is not null)
                {
                    mappedOutputs.Add(new NotebookOutput(NotebookMimeTypes.TextPlain, plain, plain, JsonData: json, IsUntrusted: true));
                }
            }
        }

        return new CellExecutionResult(
            ExecutionOrder: executionCount,
            Success: success,
            StdOut: stdout.ToString().TrimEnd(),
            Outputs: mappedOutputs,
            Diagnostics: Array.Empty<CellDiagnostic>(),
            ErrorMessage: errMsg,
            StackTrace: stackTrace,
            ElapsedMs: 0,
            AllocatedBytes: 0,
            Variables: Array.Empty<VariableSnapshot>());
    }

    private static IReadOnlyList<NotebookOutput> SanitizeImportedOutputs(List<NotebookOutput>? outputs)
    {
        if (outputs is null || outputs.Count == 0)
        {
            return Array.Empty<NotebookOutput>();
        }

        var result = new List<NotebookOutput>(outputs.Count);
        foreach (NotebookOutput output in outputs)
        {
            if (output is null) continue;
            string content = output.Content ?? string.Empty;
            if (string.Equals(output.MimeType, NotebookMimeTypes.TextHtml, StringComparison.OrdinalIgnoreCase))
            {
                content = NotebookHtmlSanitizer.SanitizeHtml(content);
            }
            else if (string.Equals(output.MimeType, NotebookMimeTypes.ImageSvg, StringComparison.OrdinalIgnoreCase))
            {
                content = NotebookHtmlSanitizer.SanitizeSvg(content);
            }
            result.Add(output with { Content = content, IsUntrusted = true });
        }

        return result;
    }

    private static JsonElement ToSourceLinesElement(string text)
    {
        if (string.IsNullOrEmpty(text))
            return JsonSerializer.SerializeToElement(new List<string>(), NotebookJsonContext.Default.ListString);

        string normalized = text.Replace("\r\n", "\n");
        string[] rawLines = normalized.Split('\n');
        var list = new List<string>(rawLines.Length);
        for (int i = 0; i < rawLines.Length; i++)
        {
            list.Add(i < rawLines.Length - 1 ? rawLines[i] + "\n" : rawLines[i]);
        }
        return JsonSerializer.SerializeToElement(list, NotebookJsonContext.Default.ListString);
    }

    private static string ReadJupyterText(JsonElement el)
    {
        if (el.ValueKind == JsonValueKind.String)
            return el.GetString() ?? string.Empty;

        if (el.ValueKind == JsonValueKind.Array)
        {
            var sb = new StringBuilder();
            foreach (JsonElement item in el.EnumerateArray())
            {
                if (item.ValueKind == JsonValueKind.String)
                    sb.Append(item.GetString());
            }
            return sb.ToString();
        }

        return string.Empty;
    }
}
