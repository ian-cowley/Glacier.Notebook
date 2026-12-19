using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace Glacier.Notebook.Core.Models;

/// <summary>
/// Execution language kind of a notebook cell.
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter<CellKind>))]
public enum CellKind
{
    CSharp,
    Sql,
    Markdown
}

/// <summary>
/// Execution scheduling mode for multi-cell notebooks.
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter<NotebookExecutionMode>))]
public enum NotebookExecutionMode
{
    ReactiveDag,
    Linear
}

/// <summary>
/// Canonical MIME type identifiers emitted by the notebook output pipeline.
/// </summary>
public static class NotebookMimeTypes
{
    public const string TextPlain = "text/plain";
    public const string TextHtml = "text/html";
    public const string ImageSvg = "image/svg+xml";
    public const string ImagePngBase64 = "image/png;base64";
    public const string ImageJpegBase64 = "image/jpeg;base64";
    public const string ImageWebpBase64 = "image/webp;base64";
    public const string GlacierDataFrameJson = "application/vnd.glacier.dataframe+json";
    public const string GlacierWidgetJson = "application/vnd.glacier.widget+json";
    public const string Error = "application/vnd.glacier.error+json";
}

/// <summary>
/// Compiler or parser diagnostic with 1-based line and column coordinates.
/// </summary>
public sealed record CellDiagnostic(
    string Severity,
    string Id,
    string Message,
    int StartLine,
    int StartColumn,
    int EndLine,
    int EndColumn);

/// <summary>
/// Rich MIME-typed output produced by a cell execution or Display(...) call.
/// </summary>
public sealed record NotebookOutput(
    string MimeType,
    string Content,
    string? PlainText = null,
    string? Title = null,
    string? JsonData = null,
    IReadOnlyDictionary<string, string>? Metadata = null,
    bool IsUntrusted = false);

/// <summary>
/// Live snapshot of a variable stored in the notebook session.
/// </summary>
public sealed record VariableSnapshot(
    string Name,
    string TypeName,
    string Preview,
    bool IsDataFrame = false,
    int? RowCount = null,
    int? ColumnCount = null);

/// <summary>
/// Complete execution record for a single cell run, including telemetry and rich outputs.
/// </summary>
public sealed record CellExecutionResult(
    int ExecutionOrder,
    bool Success,
    string StdOut,
    IReadOnlyList<NotebookOutput> Outputs,
    IReadOnlyList<CellDiagnostic> Diagnostics,
    string? ErrorMessage,
    string? StackTrace,
    double ElapsedMs,
    long AllocatedBytes,
    IReadOnlyList<VariableSnapshot> Variables);

/// <summary>
/// Dependency metadata computed for a single cell in a notebook DAG.
/// </summary>
public sealed record CellDependencyNode(
    string CellId,
    IReadOnlyList<string> Defines,
    IReadOnlyList<string> References,
    IReadOnlyList<string> UpstreamCellIds,
    IReadOnlyList<string> DownstreamCellIds,
    bool InCycle = false);

/// <summary>
/// Complete directed acyclic dependency graph across a <see cref="NotebookDocument"/>.
/// </summary>
public sealed record NotebookDependencyGraph(
    IReadOnlyList<CellDependencyNode> Nodes,
    IReadOnlyList<string> TopologicalOrder,
    IReadOnlyList<IReadOnlyList<string>> Cycles)
{
    public bool HasCycles => Cycles.Count > 0;
}

/// <summary>
/// Editable cell inside a notebook document.
/// </summary>
public sealed class NotebookCell
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N")[..12];
    public CellKind Kind { get; set; } = CellKind.CSharp;
    public string Source { get; set; } = string.Empty;
    public int? ExecutionCount { get; set; }
    public CellExecutionResult? LastResult { get; set; }

    [JsonIgnore]
    public bool IsRunning { get; set; }

    [JsonIgnore]
    public bool IsStale { get; set; }

    public Dictionary<string, string> Metadata { get; set; } = new();
}

/// <summary>
/// Top-level notebook document containing ordered cells and metadata.
/// </summary>
public sealed class NotebookDocument
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N")[..12];
    public string Title { get; set; } = "Untitled Notebook";
    public string FormatVersion { get; set; } = "2.0";
    public NotebookExecutionMode ExecutionMode { get; set; } = NotebookExecutionMode.ReactiveDag;
    public DateTimeOffset CreatedUtc { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset ModifiedUtc { get; set; } = DateTimeOffset.UtcNow;
    public List<NotebookCell> Cells { get; set; } = new();
    public Dictionary<string, string> Metadata { get; set; } = new();

    [JsonIgnore]
    public bool IsTrusted { get; set; } = true;
}
