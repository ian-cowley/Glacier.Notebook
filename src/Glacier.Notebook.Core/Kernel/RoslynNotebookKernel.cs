using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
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
using Glacier.Notebook.Core.Models;
using Glacier.Notebook.Core.Rendering;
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

    public NotebookHostGlobals(NotebookSessionState state, Action<object?, string?> displaySink, CancellationToken cancellationToken)
    {
        State = state ?? throw new ArgumentNullException(nameof(state));
        _displaySink = displaySink ?? throw new ArgumentNullException(nameof(displaySink));
        CancellationToken = cancellationToken;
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
    /// Emits a rich formatted output (DataFrame table, Figure SVG/PNG, framebuffer, or object) into the cell output area.
    /// </summary>
    public void Display(object? value, string? title = null) => _displaySink(value, title);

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
        "Glacier.Plot.Statistical.Grammar",
        "Glacier.Graphics",
        "Glacier.Graphics.Raster",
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
        "Glacier.Scrape.Crawl",
        "Glacier.Scrape.Samples",
        "Glacier.Notebook.Core.Kernel",
        "Glacier.Notebook.Core.Models",
        "Glacier.Notebook.Core.Rendering"
    ];

    private static readonly CSharpParseOptions s_scriptParseOptions =
        new(LanguageVersion.Latest, kind: SourceCodeKind.Script);

    private static readonly CSharpCompilationOptions s_scriptCompilationOptions =
        new(
            OutputKind.DynamicallyLinkedLibrary,
            optimizationLevel: OptimizationLevel.Release,
            allowUnsafe: true,
            usings: s_defaultUsings);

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
                CellKind.CSharp => await ExecuteCSharpAsync(cell.Source, cancellationToken).ConfigureAwait(false),
                CellKind.Sql => await ExecuteSqlAsync(cell.Source, cancellationToken).ConfigureAwait(false),
                CellKind.Markdown => ExecuteMarkdown(cell.Source),
                _ => throw new NotSupportedException($"Unsupported cell kind: {cell.Kind}")
            };

            cell.ExecutionCount = result.ExecutionOrder;
            cell.LastResult = result;
            return result;
        }
        finally
        {
            cell.IsRunning = false;
        }
    }

    /// <summary>
    /// Compiles and executes a C# interactive cell against the persistent Roslyn compilation chain.
    /// </summary>
    public async Task<CellExecutionResult> ExecuteCSharpAsync(string code, CancellationToken cancellationToken = default)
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
            Assembly compiledAssembly = _loadContext.LoadFromStream(peStream);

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
            MethodInfo factoryMethod = submissionType.GetMethod(
                entryPoint.Name,
                BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)
                ?? throw new InvalidOperationException($"Unable to locate entry method '{entryPoint.Name}'.");

            var globals = new NotebookHostGlobals(
                _session,
                (value, title) => outputs.Add(RichOutputFormatter.Format(value, title)),
                ct);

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
