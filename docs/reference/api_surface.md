# API Surface Reference: Glacier.Notebook 2.0.0

## Namespace `Glacier.Notebook.Core.Models`

| Type | Kind | Description |
| :--- | :--- | :--- |
| `CellKind` | `enum` | `CSharp`, `Sql`, `Markdown` |
| `NotebookExecutionMode` | `enum` | `ReactiveDag`, `Linear` |
| `NotebookMimeTypes` | `static class` | `TextPlain`, `TextHtml`, `ImageSvg`, `ImagePngBase64`, `ImageJpegBase64`, `ImageWebpBase64`, `GlacierDataFrameJson`, `GlacierWidgetJson`, `Error` |
| `CellDiagnostic` | `record` | `(Severity, Id, Message, StartLine, StartColumn, EndLine, EndColumn)` |
| `NotebookOutput` | `record` | `(MimeType, Content, PlainText, Title, JsonData, Metadata)` |
| `VariableSnapshot` | `record` | `(Name, TypeName, Preview, IsDataFrame, RowCount, ColumnCount)` |
| `CellExecutionResult` | `record` | `(ExecutionOrder, Success, StdOut, Outputs, Diagnostics, ErrorMessage, StackTrace, ElapsedMs, AllocatedBytes, Variables)` |
| `CellDependencyNode` | `record` | `(CellId, Defines, References, UpstreamCellIds, DownstreamCellIds, InCycle)` |
| `NotebookDependencyGraph` | `record` | `(Nodes, TopologicalOrder, Cycles)` with `HasCycles` |
| `NotebookCell` | `class` | `Id`, `Kind`, `Source`, `ExecutionCount`, `LastResult`, `IsRunning`, `IsStale`, `Metadata` |
| `NotebookDocument` | `class` | `Id`, `Title`, `FormatVersion`, `ExecutionMode`, `CreatedUtc`, `ModifiedUtc`, `Cells`, `Metadata` |

## Namespace `Glacier.Notebook.Core.Kernel`

### `RoslynNotebookKernel : IDisposable`
- `NotebookSessionState Session { get; }`
- `int ExecutionCounter { get; }`
- `bool AllowExternalFileQueries { get; set; }`
- `string? ExternalFileBaseDirectory { get; set; }`
- `Task<CellExecutionResult> ExecuteCellAsync(NotebookCell cell, CancellationToken cancellationToken = default)`
- `Task<IReadOnlyList<CellExecutionResult>> ExecuteDocumentAsync(NotebookDocument document, CancellationToken cancellationToken = default)`
- `Task<IReadOnlyList<CellExecutionResult>> RunCellReactiveAsync(NotebookDocument document, string cellId, CancellationToken cancellationToken = default)`
- `Task<IReadOnlyList<CellExecutionResult>> UpdateWidgetValueAsync(NotebookDocument document, string variableName, object? newValue, CancellationToken cancellationToken = default)`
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
- `IReadOnlyDictionary<string, object?> GetScalarParameters()`
- `NotebookWidgetDefinition RegisterWidget(NotebookWidgetDefinition widget)`
- `IReadOnlyList<NotebookWidgetDefinition> GetWidgets()`
- `bool TryGetWidget(string variableName, out NotebookWidgetDefinition? widget)`
- `IReadOnlyList<VariableSnapshot> CaptureSnapshots()`

### `NotebookHostGlobals`
- `NotebookSessionState State { get; }`
- `CancellationToken CancellationToken { get; }`
- `void Display(object? value, string? title = null)`
- `void DisplayMarkdown(string markdown, string? title = null)`
- `void Print(object? value)`
- `T Get<T>(string name)` / `void Set<T>(string name, T value)`
- `double Slider(string name, double min = 0, double max = 100, double step = 1, double? defaultValue = null, string? label = null)`
- `string Dropdown(string name, IEnumerable<string> options, string? defaultValue = null, string? label = null)`
- `bool Toggle(string name, bool defaultValue = false, string? label = null)`
- `string TextInput(string name, string defaultValue = "", string? label = null, string? placeholder = null)`

### `SqlCellExecutor : IDisposable`
- `bool AllowExternalFileQueries { get; set; }`
- `string? ExternalFileBaseDirectory { get; set; }`
- `Task<CellExecutionResult> ExecuteAsync(string sqlText, int executionOrder, NotebookSessionState session, CancellationToken cancellationToken = default)`
- `void Reset()`

### `MarkdownCellRenderer`
- `static CellExecutionResult Execute(string markdown, int executionOrder, NotebookSessionState session)`
- `static string RenderHtml(string markdown)`

## Namespace `Glacier.Notebook.Core.Reactivity`

### `CellDependencyAnalyzer`
- `static NotebookDependencyGraph Analyze(NotebookDocument document)`
- `static IReadOnlyList<string> GetCascadeExecutionOrder(NotebookDependencyGraph graph, string originCellId, bool includeOrigin = false)`
- `static IReadOnlyList<string> GetVariableCascadeOrder(NotebookDependencyGraph graph, string variableName)`

## Namespace `Glacier.Notebook.Core.Language`

### `RoslynLanguageService`
- `static Task<IReadOnlyList<NotebookCompletionItem>> GetCompletionsAsync(...)` / `GetCompletions(...)`
- `static Task<NotebookQuickInfo?> GetQuickInfoAsync(...)` / `GetQuickInfo(...)`
- `static Task<IReadOnlyList<CellDiagnostic>> GetDiagnosticsAsync(...)` / `GetDiagnostics(...)`

## Namespace `Glacier.Notebook.Core.Widgets`

- `NotebookWidgetKind` (`Slider`, `Dropdown`, `Toggle`, `TextInput`)
- `NotebookWidgetDefinition` (with `static NotebookWidgetDefinition? TryFromJson(string? json)`)

## Namespace `Glacier.Notebook.Core.Rendering`

### `RichOutputFormatter`
- `PlotOutputFormat` (`Svg`, `Png`, `Jpeg`, `Webp`)
- `static NotebookOutput Format(object? value, string? title = null, int maxTableRows = 100, int plotWidth = 760, int plotHeight = 380, bool preferSvgPlots = true)`
- `static NotebookOutput FormatDataFrame(DataFrame df, string? title = null, int maxRows = 100)`
- `static NotebookOutput FormatSeries(ISeries series, string? title = null, int maxRows = 100)`
- `static NotebookOutput FormatFigure(Figure figure, string? title = null, int width = 760, int height = 380, bool preferSvg = true)`
- `static NotebookOutput FormatFigure(Figure figure, PlotOutputFormat format, string? title = null, int width = 760, int height = 380, int jpegQuality = 90)`
- `static NotebookOutput FormatFramebuffer(LinearFramebuffer framebuffer, string? title = null)`
- `static NotebookOutput FormatFramebufferAsJpeg(LinearFramebuffer framebuffer, string? title = null, int quality = 90)`
- `static NotebookOutput FormatFramebufferAsWebp(LinearFramebuffer framebuffer, string? title = null)`
- `static NotebookOutput FormatWidget(NotebookWidgetDefinition widget)`
- `static NotebookOutput FormatExtractedContent(ExtractedContent content, string? title = null)`
- `static NotebookOutput FormatMarkdownDocument(MarkdownDocumentResult document, string? title = null)`
- `static NotebookOutput FormatVisionImage(ImageBuffer<Rgb24> image, string? title = null)` / `ImageBuffer<Gray8>`
- `static NotebookOutput FormatException(Exception exception, string? title = null)`

## Namespace `Glacier.Notebook.Core.Format`

### `NotebookSerializer`
- `static string SerializeGlnb(NotebookDocument document)` / `DeserializeGlnb(string json)`
- `static string ExportIpynb(NotebookDocument document)` / `ImportIpynb(string json, string? titleOverride = null)`
- `static NotebookDocument DeserializeAuto(string json, string? fileName = null)`

## Namespace `Glacier.Notebook.Core.Templates`

### `StarterNotebooks`
- `static IReadOnlyList<StarterNotebookInfo> All { get; }` (`01-quickstart` through `07-ml-onnx-pipeline`)
- `static NotebookDocument CreateById(string id)`
