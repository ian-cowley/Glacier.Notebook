using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Glacier.DocTree.Core;
using Glacier.Graphics;
using Glacier.ML.Trees;
using Glacier.Notebook.Core.Models;
using Glacier.Notebook.Core.Reactivity;
using Glacier.Notebook.Core.Rendering;
using Glacier.Notebook.Core.Widgets;
using Glacier.Onnx.Runtime;
using Glacier.Plot.Figures;
using Glacier.Polaris;
using Glacier.Sci.Signal;
using Glacier.Scrape.Dom;
using Glacier.Sql.Engine;
using Glacier.Vision.Core;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Emit;

namespace Glacier.Notebook.Core.Kernel;

/// <summary>
/// Globals object exposed directly to every C# notebook cell.
/// </summary>
public sealed class NotebookHostGlobals
{
    private readonly Action<object?, string?> _displaySink;
    private readonly string? _sourceCellId;

    public NotebookHostGlobals(NotebookSessionState state, Action<object?, string?> displaySink, CancellationToken cancellationToken)
        : this(state, displaySink, cancellationToken, null)
    {
    }

    public NotebookHostGlobals(NotebookSessionState state, Action<object?, string?> displaySink, CancellationToken cancellationToken, string? sourceCellId)
    {
        State = state ?? throw new ArgumentNullException(nameof(state));
        _displaySink = displaySink ?? throw new ArgumentNullException(nameof(displaySink));
        CancellationToken = cancellationToken;
        _sourceCellId = sourceCellId;
    }

    /// <summary>
    /// Persistent session variable store shared across C# and SQL cells.
    /// </summary>
    public NotebookSessionState State { get; }

    /// <summary>
    /// Cooperative cancellation token signalled when the user clicks Interrupt.
    /// </summary>
    public CancellationToken CancellationToken { get; }

    /// <summary>
    /// Emits a rich formatted output (DataFrame table, Figure SVG/PNG/JPEG/WebP, framebuffer, or object) into the cell output area.
    /// </summary>
    public void Display(object? value, string? title = null) => _displaySink(value, title);

    /// <summary>
    /// Renders Markdown content via <c>Glacier.DocTree</c> directly into the cell output area.
    /// </summary>
    public void DisplayMarkdown(string markdown, string? title = null)
    {
        string html = MarkdownCellRenderer.RenderHtml(markdown ?? string.Empty);
        _displaySink(new NotebookOutput(NotebookMimeTypes.TextHtml, html, PlainText: markdown ?? string.Empty, Title: title), title);
    }

    /// <summary>
    /// Writes a plain-text value to cell standard output.
    /// </summary>
    public void Print(object? value) => Console.WriteLine(value);

    /// <summary>
    /// Reads a typed variable from <see cref="State"/>.
    /// </summary>
    public T Get<T>(string name) => State.Get<T>(name);

    /// <summary>
    /// Stores a typed variable in <see cref="State"/>.
    /// </summary>
    public void Set<T>(string name, T value) => State.Set(name, value);

    /// <summary>
    /// Declares or reads a two-way bound numeric <see cref="NotebookWidgetKind.Slider"/> widget.
    /// </summary>
    public double Slider(string name, double min = 0, double max = 100, double step = 1, double? defaultValue = null, string? label = null)
    {
        if (string.IsNullOrWhiteSpace(name))
            throw new ArgumentException("Widget name cannot be null or whitespace.", nameof(name));
        if (max < min)
            (min, max) = (max, min);
        double safeStep = step <= 0 ? 1 : step;

        double value;
        if (State.TryGetRaw(name, out object? existing) && existing is IConvertible && existing is not bool && existing is not string)
        {
            value = Math.Clamp(Convert.ToDouble(existing, CultureInfo.InvariantCulture), min, max);
        }
        else if (State.TryGet<double>(name, out double typedExisting))
        {
            value = Math.Clamp(typedExisting, min, max);
        }
        else
        {
            value = Math.Clamp(defaultValue ?? min, min, max);
            State.Set(name, value);
        }

        var widget = new NotebookWidgetDefinition(
            Id: $"w-{name}",
            VariableName: name,
            Kind: NotebookWidgetKind.Slider,
            Label: string.IsNullOrWhiteSpace(label) ? name : label,
            NumericValue: value,
            Min: min,
            Max: max,
            Step: safeStep,
            SourceCellId: _sourceCellId);

        State.RegisterWidget(widget);
        _displaySink(widget, widget.Label);
        return value;
    }

    /// <summary>
    /// Declares or reads a two-way bound <see cref="NotebookWidgetKind.Dropdown"/> widget.
    /// </summary>
    public string Dropdown(string name, IEnumerable<string> options, string? defaultValue = null, string? label = null)
    {
        if (string.IsNullOrWhiteSpace(name))
            throw new ArgumentException("Widget name cannot be null or whitespace.", nameof(name));
        ArgumentNullException.ThrowIfNull(options);

        var optionList = options.Where(static o => o is not null).ToList();
        string fallback = defaultValue ?? (optionList.Count > 0 ? optionList[0] : string.Empty);

        string value;
        if (State.TryGet<string>(name, out string existing) && (optionList.Count == 0 || optionList.Contains(existing, StringComparer.Ordinal)))
        {
            value = existing;
        }
        else
        {
            value = fallback;
            State.Set(name, value);
        }

        var widget = new NotebookWidgetDefinition(
            Id: $"w-{name}",
            VariableName: name,
            Kind: NotebookWidgetKind.Dropdown,
            Label: string.IsNullOrWhiteSpace(label) ? name : label,
            StringValue: value,
            Options: optionList,
            SourceCellId: _sourceCellId);

        State.RegisterWidget(widget);
        _displaySink(widget, widget.Label);
        return value;
    }

    /// <summary>
    /// Declares or reads a two-way bound boolean <see cref="NotebookWidgetKind.Toggle"/> widget.
    /// </summary>
    public bool Toggle(string name, bool defaultValue = false, string? label = null)
    {
        if (string.IsNullOrWhiteSpace(name))
            throw new ArgumentException("Widget name cannot be null or whitespace.", nameof(name));

        bool value;
        if (State.TryGet<bool>(name, out bool existing))
        {
            value = existing;
        }
        else
        {
            value = defaultValue;
            State.Set(name, value);
        }

        var widget = new NotebookWidgetDefinition(
            Id: $"w-{name}",
            VariableName: name,
            Kind: NotebookWidgetKind.Toggle,
            Label: string.IsNullOrWhiteSpace(label) ? name : label,
            BoolValue: value,
            SourceCellId: _sourceCellId);

        State.RegisterWidget(widget);
        _displaySink(widget, widget.Label);
        return value;
    }

    /// <summary>
    /// Declares or reads a two-way bound string <see cref="NotebookWidgetKind.TextInput"/> widget.
    /// </summary>
    public string TextInput(string name, string defaultValue = "", string? label = null, string? placeholder = null)
    {
        if (string.IsNullOrWhiteSpace(name))
            throw new ArgumentException("Widget name cannot be null or whitespace.", nameof(name));

        string value;
        if (State.TryGet<string>(name, out string existing))
        {
            value = existing;
        }
        else
        {
            value = defaultValue ?? string.Empty;
            State.Set(name, value);
        }

        var widget = new NotebookWidgetDefinition(
            Id: $"w-{name}",
            VariableName: name,
            Kind: NotebookWidgetKind.TextInput,
            Label: string.IsNullOrWhiteSpace(label) ? name : label,
            StringValue: value,
            InputHint: placeholder,
            SourceCellId: _sourceCellId);

        State.RegisterWidget(widget);
        _displaySink(widget, widget.Label);
        return value;
    }
}

internal sealed class NotebookAssemblyLoadContext : AssemblyLoadContext
{
    public NotebookAssemblyLoadContext() : base(name: "GlacierNotebookSession", isCollectible: true)
    {
    }

    protected override Assembly? Load(AssemblyName assemblyName) => null;
}

/// <summary>
/// Pure C# .NET 10 persistent Roslyn interactive notebook kernel.
/// Uses <see cref="CSharpCompilation.CreateScriptCompilation"/>, pooled <see cref="MemoryStream"/> emits,
/// and a collectible <see cref="AssemblyLoadContext"/> for clean multi-cell state and kernel restarts.
/// </summary>
public sealed class RoslynNotebookKernel : IDisposable
{
    private static readonly object s_compileSync = new();
    private static readonly Lazy<IReadOnlyList<MetadataReference>> s_defaultReferences = new(BuildDefaultMetadataReferences);

    private static readonly string[] s_defaultUsings =
    [
        "System",
        "System.Collections.Generic",
        "System.Diagnostics",
        "System.IO",
        "System.Linq",
        "System.Text",
        "System.Threading",
        "System.Threading.Tasks",
        "Glacier.Polaris",
        "Glacier.Polaris.Data",
        "Glacier.Plot.Core",
        "Glacier.Plot.Figures",
        "Glacier.Plot.Plottables",
        "Glacier.Plot.Statistical.Grammar",
        "Glacier.Graphics",
        "Glacier.Graphics.Raster",
        "Glacier.Graphics.Svg",
        "Glacier.Graphics.Codecs.Png",
        "Glacier.Graphics.Codecs.Jpeg",
        "Glacier.Graphics.Codecs.Webp",
        "Glacier.DocTree.Core",
        "Glacier.Sql.Engine",
        "Glacier.Sci.Signal",
        "Glacier.Sci.Stats",
        "Glacier.Sci.Optimize",
        "Glacier.Sci.Integrate",
        "Glacier.Sci.Interpolate",
        "Glacier.Sci.Sparse",
        "Glacier.Sci.Special",
        "Glacier.Vision.Core",
        "Glacier.Vision.Color",
        "Glacier.Vision.Filters",
        "Glacier.Vision.Edges",
        "Glacier.Vision.Threshold",
        "Glacier.Vision.Morphology",
        "Glacier.Vision.Features",
        "Glacier.Vision.Geometry",
        "Glacier.Vision.Motion",
        "Glacier.Vision.Enhance",
        "Glacier.Vision.Io",
        "Glacier.Scrape.Html",
        "Glacier.Scrape.Dom",
        "Glacier.Scrape.Selectors",
        "Glacier.Scrape.Extract",
        "Glacier.Scrape.Sanitization",
        "Glacier.Scrape.Crawl",
        "Glacier.Scrape.Browser",
        "Glacier.Scrape.Samples",
        "Glacier.ML.Core",
        "Glacier.ML.Trees",
        "Glacier.ML.Linear",
        "Glacier.ML.Clustering",
        "Glacier.ML.Decomposition",
        "Glacier.ML.Explainability",
        "Glacier.ML.ModelSelection",
        "Glacier.ML.Pipelines",
        "Glacier.ML.Preprocessing",
        "Glacier.Onnx.Ir",
        "Glacier.Onnx.Runtime",
        "Glacier.Notebook.Core.Kernel",
        "Glacier.Notebook.Core.Models",
        "Glacier.Notebook.Core.Rendering",
        "Glacier.Notebook.Core.Widgets"
    ];

    private static readonly CSharpParseOptions s_scriptParseOptions =
        new(LanguageVersion.Latest, kind: SourceCodeKind.Script);

    private static readonly CSharpCompilationOptions s_scriptCompilationOptions =
        new(
            OutputKind.DynamicallyLinkedLibrary,
            optimizationLevel: OptimizationLevel.Release,
            allowUnsafe: true,
            usings: s_defaultUsings);

    internal static IReadOnlyList<MetadataReference> DefaultMetadataReferences => s_defaultReferences.Value;
    internal static CSharpCompilationOptions ScriptCompilationOptions => s_scriptCompilationOptions;

    private readonly ConcurrentBag<MemoryStream> _streamPool = new();
    private readonly SemaphoreSlim _executionGate = new(1, 1);
    private readonly NotebookSessionState _session = new();
    private readonly SqlCellExecutor _sqlExecutor = new();
    private readonly string _kernelId = Guid.NewGuid().ToString("N")[..8];

    private NotebookAssemblyLoadContext _loadContext = new();
    private CSharpCompilation? _previousCompilation;
    private readonly List<object?> _submissionInstances = new();
    private int _submissionIndex;
    private int _executionCounter;
    private CancellationTokenSource? _activeCts;
    private bool _disposed;

    /// <summary>
    /// Persistent session variable store shared by all cells in this kernel.
    /// </summary>
    public NotebookSessionState Session => _session;

    /// <summary>
    /// Current 1-based execution counter (incremented for every executed cell).
    /// </summary>
    public int ExecutionCounter => Volatile.Read(ref _executionCounter);

    /// <summary>
    /// Controls whether SQL cells may query external <c>.parquet</c>, <c>.csv</c>, and <c>.ipc</c> files.
    /// </summary>
    public bool AllowExternalFileQueries
    {
        get => _sqlExecutor.AllowExternalFileQueries;
        set => _sqlExecutor.AllowExternalFileQueries = value;
    }

    /// <summary>
    /// Optional base directory confining external file queries in SQL cells.
    /// </summary>
    public string? ExternalFileBaseDirectory
    {
        get => _sqlExecutor.ExternalFileBaseDirectory;
        set => _sqlExecutor.ExternalFileBaseDirectory = value;
    }

    /// <summary>
    /// Executes a <see cref="NotebookCell"/> according to its <see cref="CellKind"/> and updates its execution telemetry.
    /// </summary>
    public async Task<CellExecutionResult> ExecuteCellAsync(NotebookCell cell, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(cell);
        cell.IsRunning = true;
        try
        {
            CellExecutionResult result = cell.Kind switch
            {
                CellKind.CSharp => await ExecuteCSharpCoreAsync(cell.Source, cell.Id, cancellationToken).ConfigureAwait(false),
                CellKind.Sql => await ExecuteSqlAsync(cell.Source, cancellationToken).ConfigureAwait(false),
                CellKind.Markdown => ExecuteMarkdown(cell.Source),
                _ => throw new NotSupportedException($"Unsupported cell kind: {cell.Kind}")
            };

            cell.ExecutionCount = result.ExecutionOrder;
            cell.LastResult = result;
            cell.IsStale = false;
            return result;
        }
        finally
        {
            cell.IsRunning = false;
        }
    }

    /// <summary>
    /// Executes an entire <see cref="NotebookDocument"/> either in <see cref="NotebookExecutionMode.ReactiveDag"/>
    /// topological order or <see cref="NotebookExecutionMode.Linear"/> document order.
    /// </summary>
    public async Task<IReadOnlyList<CellExecutionResult>> ExecuteDocumentAsync(
        NotebookDocument document,
        CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(document);

        if (document.ExecutionMode == NotebookExecutionMode.Linear)
        {
            var linearResults = new List<CellExecutionResult>(document.Cells.Count);
            foreach (NotebookCell cell in document.Cells.ToList())
            {
                cancellationToken.ThrowIfCancellationRequested();
                CellExecutionResult res = await ExecuteCellAsync(cell, cancellationToken).ConfigureAwait(false);
                linearResults.Add(res);
                if (!res.Success)
                    break;
            }
            return linearResults;
        }

        NotebookDependencyGraph graph = CellDependencyAnalyzer.Analyze(document);
        if (graph.HasCycles)
        {
            return [BuildCycleErrorResult(graph, document)];
        }

        var cellById = BuildUniqueCellMap(document.Cells);
        var results = new List<CellExecutionResult>(graph.TopologicalOrder.Count);
        foreach (string cellId in graph.TopologicalOrder)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!cellById.TryGetValue(cellId, out NotebookCell? cell))
                continue;
            CellExecutionResult res = await ExecuteCellAsync(cell, cancellationToken).ConfigureAwait(false);
            results.Add(res);
            if (!res.Success)
                break;
        }
        return results;
    }

    private static Dictionary<string, NotebookCell> BuildUniqueCellMap(IReadOnlyList<NotebookCell> cells)
    {
        var map = new Dictionary<string, NotebookCell>(cells.Count, StringComparer.Ordinal);
        foreach (var cell in cells)
        {
            map.TryAdd(cell.Id, cell);
        }
        return map;
    }

    /// <summary>
    /// Runs <paramref name="cellId"/> and, when <see cref="NotebookDocument.ExecutionMode"/> is
    /// <see cref="NotebookExecutionMode.ReactiveDag"/>, automatically cascades execution in topological order
    /// to all transitive downstream dependents.
    /// </summary>
    public async Task<IReadOnlyList<CellExecutionResult>> RunCellReactiveAsync(
        NotebookDocument document,
        string cellId,
        CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(document);

        var cellById = BuildUniqueCellMap(document.Cells);
        if (!cellById.TryGetValue(cellId, out NotebookCell? origin))
            return Array.Empty<CellExecutionResult>();

        if (document.ExecutionMode == NotebookExecutionMode.Linear)
        {
            return [await ExecuteCellAsync(origin, cancellationToken).ConfigureAwait(false)];
        }

        NotebookDependencyGraph graph = CellDependencyAnalyzer.Analyze(document);
        if (graph.HasCycles)
        {
            var cycleNode = graph.Nodes.FirstOrDefault(n => string.Equals(n.CellId, cellId, StringComparison.Ordinal));
            if (cycleNode is { InCycle: true })
            {
                var err = BuildCycleErrorResult(graph, document);
                origin.LastResult = err;
                return [err];
            }
        }

        IReadOnlyList<string> order = CellDependencyAnalyzer.GetCascadeExecutionOrder(graph, cellId, includeOrigin: true);
        foreach (string depId in order)
        {
            if (depId != cellId && cellById.TryGetValue(depId, out var depCell))
                depCell.IsStale = true;
        }

        var results = new List<CellExecutionResult>(order.Count);
        foreach (string targetId in order)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!cellById.TryGetValue(targetId, out NotebookCell? targetCell))
                continue;
            CellExecutionResult res = await ExecuteCellAsync(targetCell, cancellationToken).ConfigureAwait(false);
            results.Add(res);
            if (!res.Success)
                break;
        }
        return results;
    }

    /// <summary>
    /// Updates a reactive widget's bound session value and, in <see cref="NotebookExecutionMode.ReactiveDag"/> mode,
    /// re-executes the widget source cell (if present) and all transitive dependent cells.
    /// </summary>
    public async Task<IReadOnlyList<CellExecutionResult>> UpdateWidgetValueAsync(
        NotebookDocument document,
        string variableName,
        object? newValue,
        CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(document);
        if (string.IsNullOrWhiteSpace(variableName))
            throw new ArgumentException("Widget variable name cannot be null or whitespace.", nameof(variableName));

        _session.Set(variableName, newValue);

        string? sourceCellId = null;
        if (_session.TryGetWidget(variableName, out var existingWidget) && existingWidget is not null)
        {
            sourceCellId = existingWidget.SourceCellId;
            NotebookWidgetDefinition updated = existingWidget.Kind switch
            {
                NotebookWidgetKind.Slider => existingWidget with { NumericValue = Convert.ToDouble(newValue, CultureInfo.InvariantCulture) },
                NotebookWidgetKind.Toggle => existingWidget with { BoolValue = Convert.ToBoolean(newValue, CultureInfo.InvariantCulture) },
                _ => existingWidget with { StringValue = Convert.ToString(newValue, CultureInfo.InvariantCulture) ?? string.Empty }
            };
            _session.RegisterWidget(updated);
        }

        if (document.ExecutionMode == NotebookExecutionMode.Linear)
        {
            return Array.Empty<CellExecutionResult>();
        }

        NotebookDependencyGraph graph = CellDependencyAnalyzer.Analyze(document);
        var cellById = document.Cells.ToDictionary(static c => c.Id, StringComparer.Ordinal);
        var executionIds = new HashSet<string>(StringComparer.Ordinal);

        if (!string.IsNullOrWhiteSpace(sourceCellId) && cellById.ContainsKey(sourceCellId))
        {
            foreach (string id in CellDependencyAnalyzer.GetCascadeExecutionOrder(graph, sourceCellId, includeOrigin: true))
                executionIds.Add(id);
        }

        foreach (string id in CellDependencyAnalyzer.GetVariableCascadeOrder(graph, variableName))
            executionIds.Add(id);

        if (executionIds.Count == 0)
            return Array.Empty<CellExecutionResult>();

        var ordered = graph.TopologicalOrder.Where(executionIds.Contains).ToList();
        foreach (string id in ordered)
        {
            if (cellById.TryGetValue(id, out var c))
                c.IsStale = true;
        }

        var results = new List<CellExecutionResult>(ordered.Count);
        foreach (string id in ordered)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!cellById.TryGetValue(id, out var c))
                continue;
            CellExecutionResult res = await ExecuteCellAsync(c, cancellationToken).ConfigureAwait(false);
            results.Add(res);
            if (!res.Success)
                break;
        }
        return results;
    }

    private CellExecutionResult BuildCycleErrorResult(NotebookDependencyGraph graph, NotebookDocument document)
    {
        int order = Interlocked.Increment(ref _executionCounter);
        string cycleIds = string.Join(" -> ", graph.Cycles.SelectMany(static c => c));
        string msg = $"Circular cell dependency detected: {cycleIds}";
        var diag = new CellDiagnostic("Error", "DAG0001", msg, 1, 1, 1, 1);
        return new CellExecutionResult(
            order,
            Success: false,
            StdOut: string.Empty,
            Outputs: Array.Empty<NotebookOutput>(),
            Diagnostics: [diag],
            ErrorMessage: msg,
            StackTrace: null,
            ElapsedMs: 0,
            AllocatedBytes: 0,
            Variables: _session.CaptureSnapshots());
    }

    /// <summary>
    /// Compiles and executes a C# interactive cell against the persistent Roslyn compilation chain.
    /// </summary>
    public Task<CellExecutionResult> ExecuteCSharpAsync(string code, CancellationToken cancellationToken = default)
        => ExecuteCSharpCoreAsync(code, sourceCellId: null, cancellationToken);

    private async Task<CellExecutionResult> ExecuteCSharpCoreAsync(string code, string? sourceCellId, CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        await _executionGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        using var linkedCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        Volatile.Write(ref _activeCts, linkedCts);
        CancellationToken ct = linkedCts.Token;

        int order = Interlocked.Increment(ref _executionCounter);
        var outputs = new List<NotebookOutput>();
        var diagnostics = new List<CellDiagnostic>();
        var stdoutWriter = new StringWriter();

        MemoryStream peStream = RentStream();
        try
        {
            ct.ThrowIfCancellationRequested();

            string source = code ?? string.Empty;
            SyntaxTree syntaxTree;
            CSharpCompilation compilation;
            System.Collections.Immutable.ImmutableArray<Diagnostic> compileDiagnostics;
            EmitResult emitResult;

            lock (s_compileSync)
            {
                syntaxTree = CSharpSyntaxTree.ParseText(source, s_scriptParseOptions, cancellationToken: ct);

                compilation = CSharpCompilation.CreateScriptCompilation(
                    assemblyName: $"GlacierNotebook_{_kernelId}_S{_submissionIndex}",
                    syntaxTree: syntaxTree,
                    references: s_defaultReferences.Value,
                    options: s_scriptCompilationOptions,
                    previousScriptCompilation: _previousCompilation,
                    returnType: typeof(object),
                    globalsType: typeof(NotebookHostGlobals));

                compileDiagnostics = compilation.GetDiagnostics(ct);
                bool hasCompileErrors = false;
                foreach (Diagnostic d in compileDiagnostics)
                {
                    if (d.Severity == DiagnosticSeverity.Hidden)
                        continue;
                    if (d.Severity == DiagnosticSeverity.Error)
                        hasCompileErrors = true;
                    FileLinePositionSpan span = d.Location.GetLineSpan();
                    diagnostics.Add(new CellDiagnostic(
                        Severity: d.Severity.ToString(),
                        Id: d.Id,
                        Message: d.GetMessage(),
                        StartLine: span.StartLinePosition.Line + 1,
                        StartColumn: span.StartLinePosition.Character + 1,
                        EndLine: span.EndLinePosition.Line + 1,
                        EndColumn: span.EndLinePosition.Character + 1));
                }

                if (hasCompileErrors)
                {
                    string firstErr = diagnostics.FirstOrDefault(static d => d.Severity == "Error")?.Message ?? "Compilation failed.";
                    return new CellExecutionResult(
                        order,
                        Success: false,
                        StdOut: string.Empty,
                        Outputs: outputs,
                        Diagnostics: diagnostics,
                        ErrorMessage: firstErr,
                        StackTrace: null,
                        ElapsedMs: 0,
                        AllocatedBytes: 0,
                        Variables: _session.CaptureSnapshots());
                }

                emitResult = compilation.Emit(peStream, cancellationToken: ct);
            }

            if (!emitResult.Success)
            {
                foreach (Diagnostic d in emitResult.Diagnostics)
                {
                    if (d.Severity == DiagnosticSeverity.Hidden) continue;
                    FileLinePositionSpan span = d.Location.GetLineSpan();
                    diagnostics.Add(new CellDiagnostic(
                        d.Severity.ToString(),
                        d.Id,
                        d.GetMessage(),
                        span.StartLinePosition.Line + 1,
                        span.StartLinePosition.Character + 1,
                        span.EndLinePosition.Line + 1,
                        span.EndLinePosition.Character + 1));
                }

                string firstErr = diagnostics.FirstOrDefault(static d => d.Severity == "Error")?.Message ?? "Emit failed.";
                return new CellExecutionResult(
                    order,
                    Success: false,
                    StdOut: string.Empty,
                    Outputs: outputs,
                    Diagnostics: diagnostics,
                    ErrorMessage: firstErr,
                    StackTrace: null,
                    ElapsedMs: 0,
                    AllocatedBytes: 0,
                    Variables: _session.CaptureSnapshots());
            }

            peStream.Position = 0;
            Assembly compiledAssembly = LoadSubmissionAssembly(peStream);

            IMethodSymbol? entryPoint = compilation.GetEntryPoint(ct);
            if (entryPoint is null)
            {
                return new CellExecutionResult(
                    order,
                    Success: false,
                    StdOut: string.Empty,
                    Outputs: outputs,
                    Diagnostics: diagnostics,
                    ErrorMessage: "Roslyn script compilation produced no entry point.",
                    StackTrace: null,
                    ElapsedMs: 0,
                    AllocatedBytes: 0,
                    Variables: _session.CaptureSnapshots());
            }

            Type submissionType = ResolveSubmissionType(compiledAssembly, entryPoint.ContainingType.Name)
                ?? throw new InvalidOperationException($"Unable to locate submission type '{entryPoint.ContainingType.Name}'.");
            MethodInfo factoryMethod = ResolveEntryMethod(submissionType, entryPoint.Name)
                ?? throw new InvalidOperationException($"Unable to locate entry method '{entryPoint.Name}'.");

            var globals = new NotebookHostGlobals(
                _session,
                (value, title) => outputs.Add(RichOutputFormatter.Format(value, title)),
                ct,
                sourceCellId);

            object?[] submissionArray = new object?[_submissionInstances.Count + 2];
            submissionArray[0] = globals;
            for (int i = 0; i < _submissionInstances.Count; i++)
            {
                submissionArray[i + 1] = _submissionInstances[i];
            }

            using var consoleScope = ConsoleCaptureRouter.BeginScope(stdoutWriter);

            var sw = Stopwatch.StartNew();
            long allocBefore = GC.GetAllocatedBytesForCurrentThread();
            int startThreadId = Environment.CurrentManagedThreadId;

            Task<object?> execTask = (Task<object?>)factoryMethod.Invoke(null, new object?[] { submissionArray })!;
            object? returnValue = await execTask.ConfigureAwait(false);

            long allocBytes = Environment.CurrentManagedThreadId == startThreadId
                ? Math.Max(0, GC.GetAllocatedBytesForCurrentThread() - allocBefore)
                : 0;
            sw.Stop();

            object? currentSubmission = submissionArray[^1];
            _previousCompilation = compilation;
            _submissionInstances.Add(currentSubmission);
            _submissionIndex++;

            foreach (object? sub in _submissionInstances)
            {
                if (sub is not null)
                {
                    CaptureSubmissionFields(sub);
                }
            }

            if (returnValue is not null)
            {
                outputs.Add(RichOutputFormatter.Format(returnValue));
            }

            return new CellExecutionResult(
                order,
                Success: true,
                StdOut: stdoutWriter.ToString().TrimEnd(),
                Outputs: outputs,
                Diagnostics: diagnostics,
                ErrorMessage: null,
                StackTrace: null,
                ElapsedMs: sw.Elapsed.TotalMilliseconds,
                AllocatedBytes: allocBytes,
                Variables: _session.CaptureSnapshots());
        }
        catch (OperationCanceledException)
        {
            return new CellExecutionResult(
                order,
                Success: false,
                StdOut: stdoutWriter.ToString().TrimEnd(),
                Outputs: outputs,
                Diagnostics: diagnostics,
                ErrorMessage: "Cell execution was cancelled.",
                StackTrace: null,
                ElapsedMs: 0,
                AllocatedBytes: 0,
                Variables: _session.CaptureSnapshots());
        }
        catch (TargetInvocationException tie) when (tie.InnerException is not null)
        {
            Exception inner = tie.InnerException;
            outputs.Add(RichOutputFormatter.FormatException(inner));
            return new CellExecutionResult(
                order,
                Success: false,
                StdOut: stdoutWriter.ToString().TrimEnd(),
                Outputs: outputs,
                Diagnostics: diagnostics,
                ErrorMessage: inner.Message,
                StackTrace: inner.StackTrace,
                ElapsedMs: 0,
                AllocatedBytes: 0,
                Variables: _session.CaptureSnapshots());
        }
        catch (Exception ex)
        {
            outputs.Add(RichOutputFormatter.FormatException(ex));
            return new CellExecutionResult(
                order,
                Success: false,
                StdOut: stdoutWriter.ToString().TrimEnd(),
                Outputs: outputs,
                Diagnostics: diagnostics,
                ErrorMessage: ex.Message,
                StackTrace: ex.StackTrace,
                ElapsedMs: 0,
                AllocatedBytes: 0,
                Variables: _session.CaptureSnapshots());
        }
        finally
        {
            Volatile.Write(ref _activeCts, null);
            ReturnStream(peStream);
            _executionGate.Release();
        }
    }

    /// <summary>
    /// Executes a SQL cell using <see cref="SqlCellExecutor"/> against all session DataFrames.
    /// </summary>
    public async Task<CellExecutionResult> ExecuteSqlAsync(string sqlText, CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        await _executionGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        using var linkedCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        Volatile.Write(ref _activeCts, linkedCts);
        try
        {
            int order = Interlocked.Increment(ref _executionCounter);
            return await _sqlExecutor.ExecuteAsync(sqlText, order, _session, linkedCts.Token).ConfigureAwait(false);
        }
        finally
        {
            Volatile.Write(ref _activeCts, null);
            _executionGate.Release();
        }
    }

    /// <summary>
    /// Renders a Markdown cell via Glacier.DocTree.
    /// </summary>
    public CellExecutionResult ExecuteMarkdown(string markdown)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        int order = Interlocked.Increment(ref _executionCounter);
        return MarkdownCellRenderer.Execute(markdown, order, _session);
    }

    /// <summary>
    /// Signals cooperative cancellation to any actively running cell.
    /// </summary>
    public void Interrupt()
    {
        CancellationTokenSource? cts = Volatile.Read(ref _activeCts);
        if (cts is null) return;
        try { cts.Cancel(); }
        catch (ObjectDisposedException) { }
    }

    /// <summary>
    /// Unloads the collectible <see cref="AssemblyLoadContext"/>, clears session state, resets SQL tables,
    /// and initializes a fresh compilation chain.
    /// </summary>
    public async Task RestartAsync()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        Interrupt();

        await _executionGate.WaitAsync().ConfigureAwait(false);
        try
        {
            _previousCompilation = null;
            _submissionInstances.Clear();
            _submissionIndex = 0;
            Volatile.Write(ref _executionCounter, 0);
            _session.Clear();
            _sqlExecutor.Reset();

            var oldContext = _loadContext;
            _loadContext = new NotebookAssemblyLoadContext();
            oldContext.Unload();
        }
        finally
        {
            _executionGate.Release();
        }
    }

    [UnconditionalSuppressMessage("Trimming", "IL2026:RequiresUnreferencedCode", Justification = "Roslyn script execution dynamically loads freshly emitted PE assemblies.")]
    private Assembly LoadSubmissionAssembly(MemoryStream peStream)
        => _loadContext.LoadFromStream(peStream);

    [UnconditionalSuppressMessage("Trimming", "IL2075:DynamicallyAccessedMembers", Justification = "Roslyn script submissions expose compiler-generated fields for session inspection.")]
    private void CaptureSubmissionFields(object submissionInstance)
    {
        Type type = submissionInstance.GetType();
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

        foreach (FieldInfo field in type.GetFields(flags))
        {
            if (field.Name.StartsWith('<') || field.IsDefined(typeof(CompilerGeneratedAttribute), inherit: false))
                continue;

            object? value = field.GetValue(submissionInstance);
            _session.Set(field.Name, value, field.FieldType);
        }
    }

    [UnconditionalSuppressMessage("Trimming", "IL2026:RequiresUnreferencedCode", Justification = "Roslyn script submissions are resolved by compiler-emitted type name.")]
    private static Type? ResolveSubmissionType(Assembly assembly, string metadataName)
    {
        Type? direct = assembly.GetType(metadataName);
        if (direct is not null) return direct;

        foreach (Type t in assembly.GetTypes())
        {
            if (string.Equals(t.Name, metadataName, StringComparison.Ordinal))
                return t;
        }
        return null;
    }

    [UnconditionalSuppressMessage("Trimming", "IL2070:DynamicallyAccessedMembers", Justification = "Roslyn script entry point is invoked on freshly emitted submission type.")]
    private static MethodInfo? ResolveEntryMethod(Type submissionType, string entryName)
        => submissionType.GetMethod(entryName, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);

    private MemoryStream RentStream()
    {
        if (_streamPool.TryTake(out MemoryStream? stream))
        {
            stream.Position = 0;
            stream.SetLength(0);
            return stream;
        }
        return new MemoryStream(64 * 1024);
    }

    private void ReturnStream(MemoryStream stream)
    {
        if (stream.Capacity <= 4 * 1024 * 1024)
        {
            stream.Position = 0;
            stream.SetLength(0);
            _streamPool.Add(stream);
        }
        else
        {
            stream.Dispose();
        }
    }

    private static IReadOnlyList<MetadataReference> BuildDefaultMetadataReferences()
    {
        var seenPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var refs = new List<MetadataReference>();

        void AddFromPath(string? path)
        {
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
                return;
            if (seenPaths.Add(path))
                refs.Add(MetadataReference.CreateFromFile(path));
        }

        if (AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") is string tpa)
        {
            foreach (string path in tpa.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
            {
                AddFromPath(path);
            }
        }

        Assembly[] explicitAssemblies =
        [
            typeof(object).Assembly,
            typeof(Console).Assembly,
            typeof(Enumerable).Assembly,
            typeof(Task).Assembly,
            typeof(DataFrame).Assembly,
            typeof(Figure).Assembly,
            typeof(Glacier.Graphics.Rgba32).Assembly,
            typeof(DocNode).Assembly,
            typeof(SqlEngine).Assembly,
            typeof(Fft).Assembly,
            typeof(PixelFormat).Assembly,
            typeof(CompactHtmlDocument).Assembly,
            typeof(FastGradientBoostedClassifier).Assembly,
            typeof(GraphSession).Assembly,
            typeof(RoslynNotebookKernel).Assembly,
            typeof(DynamicAttribute).Assembly
        ];

        foreach (Assembly asm in explicitAssemblies)
        {
            AddFromPath(asm.Location);
        }

        return refs;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        Interrupt();
        _sqlExecutor.Dispose();
        _executionGate.Dispose();
        _previousCompilation = null;
        _submissionInstances.Clear();
        _loadContext.Unload();
        while (_streamPool.TryTake(out var ms))
        {
            ms.Dispose();
        }
    }
}

internal sealed class ConsoleCaptureRouter : TextWriter
{
    private static readonly object s_installLock = new();
    private static readonly AsyncLocal<TextWriter?> s_currentWriter = new();
    private static TextWriter? s_underlyingOut;
    private static ConsoleCaptureRouter? s_instance;

    private ConsoleCaptureRouter() { }

    public override Encoding Encoding => (s_currentWriter.Value ?? s_underlyingOut ?? TextWriter.Null).Encoding;

    public static IDisposable BeginScope(TextWriter target)
    {
        EnsureInstalled();
        TextWriter? previous = s_currentWriter.Value;
        s_currentWriter.Value = target;
        return new Scope(previous);
    }

    private static void EnsureInstalled()
    {
        if (s_instance is not null) return;
        lock (s_installLock)
        {
            if (s_instance is not null) return;
            s_underlyingOut = Console.Out;
            s_instance = new ConsoleCaptureRouter();
            Console.SetOut(s_instance);
        }
    }

    public override void Write(char value)
        => (s_currentWriter.Value ?? s_underlyingOut ?? TextWriter.Null).Write(value);

    public override void Write(string? value)
        => (s_currentWriter.Value ?? s_underlyingOut ?? TextWriter.Null).Write(value);

    public override void WriteLine(string? value)
        => (s_currentWriter.Value ?? s_underlyingOut ?? TextWriter.Null).WriteLine(value);

    public override void Write(char[] buffer, int index, int count)
        => (s_currentWriter.Value ?? s_underlyingOut ?? TextWriter.Null).Write(buffer, index, count);

    public override void Flush()
        => (s_currentWriter.Value ?? s_underlyingOut ?? TextWriter.Null).Flush();

    private sealed class Scope(TextWriter? previous) : IDisposable
    {
        public void Dispose() => s_currentWriter.Value = previous;
    }
}
