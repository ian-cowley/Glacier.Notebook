# API Surface Reference: Glacier.Notebook

## Namespace `Glacier.Notebook.Core.Models`

| Type | Kind | Description |
| :--- | :--- | :--- |
| `CellKind` | `enum` | `CSharp`, `Sql`, `Markdown` |
| `NotebookMimeTypes` | `static class` | `TextPlain`, `TextHtml`, `ImageSvg`, `ImagePngBase64`, `GlacierDataFrameJson`, `Error` |
| `CellDiagnostic` | `record` | `(Severity, Id, Message, StartLine, StartColumn, EndLine, EndColumn)` |
| `NotebookOutput` | `record` | `(MimeType, Content, PlainText, Title, JsonData, Metadata)` |
| `VariableSnapshot` | `record` | `(Name, TypeName, Preview, IsDataFrame, RowCount, ColumnCount)` |
| `CellExecutionResult` | `record` | `(ExecutionOrder, Success, StdOut, Outputs, Diagnostics, ErrorMessage, StackTrace, ElapsedMs, AllocatedBytes, Variables)` |
| `NotebookCell` | `class` | `Id`, `Kind`, `Source`, `ExecutionCount`, `LastResult`, `IsRunning`, `Metadata` |
| `NotebookDocument` | `class` | `Id`, `Title`, `FormatVersion`, `CreatedUtc`, `ModifiedUtc`, `Cells`, `Metadata` |

## Namespace `Glacier.Notebook.Core.Kernel`

### `RoslynNotebookKernel : IDisposable`
- `NotebookSessionState Session { get; }`
- `int ExecutionCounter { get; }`
- `Task<CellExecutionResult> ExecuteCellAsync(NotebookCell cell, CancellationToken cancellationToken = default)`
- `Task<CellExecutionResult> ExecuteCSharpAsync(string code, CancellationToken cancellationToken = default)`
- `Task<CellExecutionResult> ExecuteSqlAsync(string sqlText, CancellationToken cancellationToken = default)`
- `CellExecutionResult ExecuteMarkdown(string markdown)`
- `void Interrupt()`
- `Task RestartAsync()`

### `NotebookSessionState`
- `void Set<T>(string name, T value)` / `void Set(string name, object? value, Type? declaredType = null)`
- `T Get<T>(string name)` / `bool TryGet<T>(string name, out T value)`
- `object? GetRaw(string name)` / `bool TryGetRaw(string name, out object? value)`
- `bool Contains(string name)` / `bool Remove(string name)` / `void Clear()`
- `IReadOnlyDictionary<string, DataFrame> GetDataFrames()`
- `IReadOnlyList<VariableSnapshot> CaptureSnapshots()`

### `NotebookHostGlobals`
- `NotebookSessionState State { get; }`
- `CancellationToken CancellationToken { get; }`
- `void Display(object? value, string? title = null)`
- `void Print(object? value)`
- `T Get<T>(string name)` / `void Set<T>(string name, T value)`

### `SqlCellExecutor : IDisposable`
- `Task<CellExecutionResult> ExecuteAsync(string sqlText, int executionOrder, NotebookSessionState session, CancellationToken cancellationToken = default)`
- `void Reset()`

### `MarkdownCellRenderer`
- `static CellExecutionResult Execute(string markdown, int executionOrder, NotebookSessionState session)`
- `static string RenderHtml(string markdown)`

## Namespace `Glacier.Notebook.Core.Rendering`

### `RichOutputFormatter`
- `static NotebookOutput Format(object? value, string? title = null, int maxTableRows = 100, int plotWidth = 760, int plotHeight = 380, bool preferSvgPlots = true)`
- `static NotebookOutput FormatDataFrame(DataFrame df, string? title = null, int maxRows = 100)`
- `static NotebookOutput FormatSeries(ISeries series, string? title = null, int maxRows = 100)`
- `static NotebookOutput FormatFigure(Figure figure, string? title = null, int width = 760, int height = 380, bool preferSvg = true)`
- `static NotebookOutput FormatFramebuffer(LinearFramebuffer framebuffer, string? title = null)`
- `static NotebookOutput FormatException(Exception exception, string? title = null)`

## Namespace `Glacier.Notebook.Core.Format`

### `NotebookSerializer`
- `static string SerializeGlnb(NotebookDocument document)`
- `static NotebookDocument DeserializeGlnb(string json)`
- `static string ExportIpynb(NotebookDocument document)`
- `static NotebookDocument ImportIpynb(string json, string? titleOverride = null)`
- `static NotebookDocument DeserializeAuto(string json, string? fileName = null)`

## Namespace `Glacier.Notebook.Core.Templates`

### `StarterNotebooks`
- `static IReadOnlyList<StarterNotebookInfo> All { get; }`
- `static NotebookDocument CreateById(string id)`
- `static NotebookDocument CreateQuickstart()`
- `static NotebookDocument CreatePolarisAndSql()`
- `static NotebookDocument CreateGlacierPlot()`
- `static NotebookDocument CreatePerformanceProfiling()`
