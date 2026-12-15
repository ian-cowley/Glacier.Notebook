using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Glacier.Notebook.Core.Models;
using Glacier.Notebook.Core.Rendering;
using Glacier.Polaris;
using Glacier.Polaris.Data;
using Glacier.Sql.Catalog;
using Glacier.Sql.Engine;

namespace Glacier.Notebook.Core.Kernel;

/// <summary>
/// Executes SQL notebook cells against <see cref="Glacier.Sql.Engine.SqlEngine"/>.
/// Automatically exposes all <see cref="DataFrame"/> variables stored in <see cref="NotebookSessionState"/>
/// as queryable SQL tables.
/// </summary>
public sealed class SqlCellExecutor : IDisposable
{
    private readonly object _sync = new();
    private string _catalogDir;
    private CatalogManager _catalog;
    private SqlEngine _engine;
    private Glacier.Sql.Engine.ExecutionContext _context;
    private readonly Dictionary<string, string> _syncedSchemaSignatures = new(StringComparer.OrdinalIgnoreCase);
    private bool _disposed;

    public SqlCellExecutor()
    {
        _catalogDir = CreateTempCatalogDir();
        _catalog = new CatalogManager(_catalogDir);
        _engine = new SqlEngine(_catalog);
        _context = new Glacier.Sql.Engine.ExecutionContext(_catalog);
    }

    /// <summary>
    /// Controls whether direct queries against <c>.parquet</c>, <c>.csv</c>, and <c>.ipc</c> files are permitted.
    /// </summary>
    public bool AllowExternalFileQueries
    {
        get => _context.AllowExternalFileQueries;
        set => _context.AllowExternalFileQueries = value;
    }

    /// <summary>
    /// Optional base directory confining external file queries in <c>Glacier.Sql 2.0.0</c>.
    /// </summary>
    public string? ExternalFileBaseDirectory
    {
        get => _context.ExternalFileBaseDirectory;
        set => _context.ExternalFileBaseDirectory = value;
    }

    /// <summary>
    /// Resets the underlying SQL catalog and deletes temporary backing tables.
    /// </summary>
    public void Reset()
    {
        lock (_sync)
        {
            if (_disposed) return;
            bool allowExternal = _context.AllowExternalFileQueries;
            string? baseDir = _context.ExternalFileBaseDirectory;
            string oldDir = _catalogDir;
            _catalog.Dispose();
            TryDeleteDirectory(oldDir);

            _syncedSchemaSignatures.Clear();
            _catalogDir = CreateTempCatalogDir();
            _catalog = new CatalogManager(_catalogDir);
            _engine = new SqlEngine(_catalog);
            _context = new Glacier.Sql.Engine.ExecutionContext(_catalog)
            {
                AllowExternalFileQueries = allowExternal,
                ExternalFileBaseDirectory = baseDir
            };
        }
    }

    /// <summary>
    /// Synchronizes session DataFrames and executes one or more semicolon-separated SQL statements.
    /// </summary>
    public async Task<CellExecutionResult> ExecuteAsync(
        string sqlText,
        int executionOrder,
        NotebookSessionState session,
        CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(session);

        var sw = Stopwatch.StartNew();
        long allocBefore = GC.GetAllocatedBytesForCurrentThread();

        var outputs = new List<NotebookOutput>();
        var stdout = new StringBuilder();
        var diagnostics = new List<CellDiagnostic>();

        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            SyncSessionDataFrames(session);

            var statements = SplitStatements(sqlText ?? string.Empty);
            if (statements.Count == 0)
            {
                sw.Stop();
                long emptyAlloc = Math.Max(0, GC.GetAllocatedBytesForCurrentThread() - allocBefore);
                return new CellExecutionResult(
                    executionOrder,
                    Success: true,
                    StdOut: string.Empty,
                    Outputs: Array.Empty<NotebookOutput>(),
                    Diagnostics: Array.Empty<CellDiagnostic>(),
                    ErrorMessage: null,
                    StackTrace: null,
                    ElapsedMs: sw.Elapsed.TotalMilliseconds,
                    AllocatedBytes: emptyAlloc,
                    Variables: session.CaptureSnapshots());
            }

            var scalarParams = session.GetScalarParameters();
            foreach (string stmt in statements)
            {
                cancellationToken.ThrowIfCancellationRequested();
                ExecuteResult res = scalarParams.Count > 0
                    ? await _engine.ExecuteAsync(stmt, _context, scalarParams).ConfigureAwait(false)
                    : await _engine.ExecuteAsync(stmt, _context).ConfigureAwait(false);
                if (!res.Success)
                {
                    diagnostics.Add(new CellDiagnostic(
                        Severity: "Error",
                        Id: "SQL0001",
                        Message: res.Message,
                        StartLine: 1,
                        StartColumn: 1,
                        EndLine: 1,
                        EndColumn: 1));
                    sw.Stop();
                    long failAlloc = Math.Max(0, GC.GetAllocatedBytesForCurrentThread() - allocBefore);
                    return new CellExecutionResult(
                        executionOrder,
                        Success: false,
                        StdOut: stdout.ToString().TrimEnd(),
                        Outputs: outputs,
                        Diagnostics: diagnostics,
                        ErrorMessage: res.Message,
                        StackTrace: null,
                        ElapsedMs: sw.Elapsed.TotalMilliseconds,
                        AllocatedBytes: failAlloc,
                        Variables: session.CaptureSnapshots());
                }

                if (res.DataFrame != null)
                {
                    outputs.Add(RichOutputFormatter.FormatDataFrame(res.DataFrame, title: "SQL Query Result"));
                }
                else if (!string.IsNullOrWhiteSpace(res.Message))
                {
                    stdout.AppendLine(res.Message);
                }
            }

            sw.Stop();
            long allocBytes = Math.Max(0, GC.GetAllocatedBytesForCurrentThread() - allocBefore);
            return new CellExecutionResult(
                executionOrder,
                Success: true,
                StdOut: stdout.ToString().TrimEnd(),
                Outputs: outputs,
                Diagnostics: diagnostics,
                ErrorMessage: null,
                StackTrace: null,
                ElapsedMs: sw.Elapsed.TotalMilliseconds,
                AllocatedBytes: allocBytes,
                Variables: session.CaptureSnapshots());
        }
        catch (OperationCanceledException)
        {
            sw.Stop();
            return new CellExecutionResult(
                executionOrder,
                Success: false,
                StdOut: stdout.ToString().TrimEnd(),
                Outputs: outputs,
                Diagnostics: diagnostics,
                ErrorMessage: "SQL execution was cancelled.",
                StackTrace: null,
                ElapsedMs: sw.Elapsed.TotalMilliseconds,
                AllocatedBytes: 0,
                Variables: session.CaptureSnapshots());
        }
        catch (Exception ex)
        {
            sw.Stop();
            return new CellExecutionResult(
                executionOrder,
                Success: false,
                StdOut: stdout.ToString().TrimEnd(),
                Outputs: outputs,
                Diagnostics: diagnostics,
                ErrorMessage: ex.Message,
                StackTrace: ex.StackTrace,
                ElapsedMs: sw.Elapsed.TotalMilliseconds,
                AllocatedBytes: 0,
                Variables: session.CaptureSnapshots());
        }
    }

    private void SyncSessionDataFrames(NotebookSessionState session)
    {
        var dataFrames = session.GetDataFrames();
        lock (_sync)
        {
            foreach (var (name, df) in dataFrames)
            {
                var columns = BuildColumnMetadata(df);
                string schemaSig = string.Join("|", columns.ConvertAll(static c => $"{c.Name}:{c.DataType}"));
                if (_catalog.TableExists(name))
                {
                    if (_syncedSchemaSignatures.TryGetValue(name, out string? prevSig) && string.Equals(prevSig, schemaSig, StringComparison.Ordinal))
                    {
                        var existing = _catalog.GetTable(name);
                        if (existing != null)
                        {
                            TableStorage.WriteTable(df, existing.BackingFile, _catalog.BufferPool);
                            continue;
                        }
                    }
                    _catalog.RemoveTable(name);
                }

                _catalog.AddTable(name, columns);
                var meta = _catalog.GetTable(name);
                if (meta != null)
                {
                    TableStorage.WriteTable(df, meta.BackingFile, _catalog.BufferPool);
                    _syncedSchemaSignatures[name] = schemaSig;
                }
            }
        }
    }

    private static List<ColumnMetadata> BuildColumnMetadata(DataFrame df)
    {
        var list = new List<ColumnMetadata>(df.Columns.Count);
        foreach (ISeries col in df.Columns)
        {
            list.Add(new ColumnMetadata
            {
                Name = col.Name,
                DataType = MapSeriesTypeToSql(col.DataType),
                IsNullable = true
            });
        }
        return list;
    }

    private static string MapSeriesTypeToSql(Type type)
    {
        if (type == typeof(int) || type == typeof(long) || type == typeof(short) || type == typeof(byte) || type == typeof(sbyte))
            return "INT";
        if (type == typeof(float) || type == typeof(double) || type == typeof(decimal))
            return "FLOAT";
        if (type == typeof(bool))
            return "BIT";
        if (type == typeof(DateTime))
            return "DATETIME";
        return "VARCHAR";
    }

    internal static List<string> SplitStatements(string sql)
    {
        var statements = new List<string>();
        if (string.IsNullOrWhiteSpace(sql))
            return statements;

        var current = new StringBuilder();
        bool inSingleQuote = false;
        bool inLineComment = false;

        for (int i = 0; i < sql.Length; i++)
        {
            char ch = sql[i];
            if (inLineComment)
            {
                if (ch == '\n')
                {
                    inLineComment = false;
                    current.Append(ch);
                }
                continue;
            }

            if (!inSingleQuote && ch == '-' && i + 1 < sql.Length && sql[i + 1] == '-')
            {
                inLineComment = true;
                i++;
                continue;
            }

            if (ch == '\'')
            {
                current.Append(ch);
                if (inSingleQuote && i + 1 < sql.Length && sql[i + 1] == '\'')
                {
                    current.Append(sql[++i]);
                }
                else
                {
                    inSingleQuote = !inSingleQuote;
                }
                continue;
            }

            if (ch == ';' && !inSingleQuote)
            {
                string trimmed = current.ToString().Trim();
                if (!string.IsNullOrWhiteSpace(trimmed))
                {
                    statements.Add(trimmed);
                }
                current.Clear();
                continue;
            }

            current.Append(ch);
        }

        string tail = current.ToString().Trim();
        if (!string.IsNullOrWhiteSpace(tail))
        {
            statements.Add(tail);
        }

        return statements;
    }

    private static string CreateTempCatalogDir()
    {
        string path = Path.Combine(Path.GetTempPath(), "glacier_nb_sql_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(path);
        return path;
    }

    private static void TryDeleteDirectory(string path)
    {
        if (string.IsNullOrWhiteSpace(path) || !Directory.Exists(path)) return;
        try { Directory.Delete(path, recursive: true); }
        catch { }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        lock (_sync)
        {
            _catalog.Dispose();
            TryDeleteDirectory(_catalogDir);
        }
    }
}
