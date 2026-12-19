using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Glacier.Notebook.Core.Format;
using Glacier.Notebook.Core.Kernel;
using Glacier.Notebook.Core.Language;
using Glacier.Notebook.Core.Models;
using Glacier.Notebook.Core.Reactivity;
using Glacier.Notebook.Core.Templates;

namespace Glacier.Notebook.App.Services;

/// <summary>
/// Application state service orchestrating open notebooks, active cell selection,
/// Roslyn kernel execution, theme presets, and the Help Drawer.
/// </summary>
public sealed class NotebookWorkspaceService : IDisposable
{
    private readonly RoslynNotebookKernel _kernel = new();
    private readonly List<NotebookDocument> _openNotebooks = new();
    private NotebookDependencyGraph _dependencyGraph = new(Array.Empty<CellDependencyNode>(), Array.Empty<string>(), Array.Empty<IReadOnlyList<string>>());
    private bool _disposed;

    public NotebookWorkspaceService()
    {
        var initial = StarterNotebooks.CreateQuickstart();
        _openNotebooks.Add(initial);
        ActiveNotebook = initial;
        ActiveCellId = initial.Cells.FirstOrDefault()?.Id;
        RefreshDependencyGraph();
    }

    public event Action? OnStateChanged;

    public IReadOnlyList<NotebookDocument> OpenNotebooks => _openNotebooks;
    public NotebookDocument ActiveNotebook { get; private set; }
    public string? ActiveCellId { get; private set; }
    public IReadOnlyList<VariableSnapshot> Variables => _kernel.Session.CaptureSnapshots();

    public string Theme { get; private set; } = "dark";
    public string AccentPresetId { get; private set; } = NotebookThemeService.DefaultAccentPresetId;
    public int EditorFontSizePx { get; private set; } = 14;
    public bool IsHelpDrawerOpen { get; private set; }
    public bool IsExecutingAll { get; private set; }
    public NotebookExecutionMode ExecutionMode => ActiveNotebook.ExecutionMode;
    public NotebookDependencyGraph DependencyGraph => _dependencyGraph;
    public string? StatusMessage { get; private set; }
    public bool StatusIsError { get; private set; }
    public int ExecutionCounter => _kernel.ExecutionCounter;

    public NotebookCell? ActiveCell =>
        ActiveNotebook.Cells.FirstOrDefault(c => string.Equals(c.Id, ActiveCellId, StringComparison.Ordinal));

    public CellDependencyNode? GetCellDependencyNode(string cellId)
        => _dependencyGraph.Nodes.FirstOrDefault(n => string.Equals(n.CellId, cellId, StringComparison.Ordinal));

    public void SetExecutionMode(NotebookExecutionMode mode)
    {
        ActiveNotebook.ExecutionMode = mode;
        ActiveNotebook.ModifiedUtc = DateTimeOffset.UtcNow;
        StatusMessage = mode == NotebookExecutionMode.ReactiveDag
            ? "Execution mode: Reactive DAG (topological cascade enabled)."
            : "Execution mode: Classic Linear (single-cell & top-to-bottom).";
        StatusIsError = false;
        RefreshDependencyGraph();
        Notify();
    }

    public void ToggleExecutionMode()
        => SetExecutionMode(ActiveNotebook.ExecutionMode == NotebookExecutionMode.ReactiveDag
            ? NotebookExecutionMode.Linear
            : NotebookExecutionMode.ReactiveDag);

    public void SelectNotebook(string notebookId)
    {
        var found = _openNotebooks.FirstOrDefault(n => string.Equals(n.Id, notebookId, StringComparison.Ordinal));
        if (found is null) return;
        ActiveNotebook = found;
        ActiveCellId = found.Cells.FirstOrDefault()?.Id;
        RefreshDependencyGraph();
        Notify();
    }

    public void CreateEmptyNotebook(string? title = null)
    {
        var doc = new NotebookDocument
        {
            Title = string.IsNullOrWhiteSpace(title) ? $"Notebook {_openNotebooks.Count + 1}" : title.Trim()
        };
        _openNotebooks.Add(doc);
        ActiveNotebook = doc;
        ActiveCellId = null;
        StatusMessage = $"Created '{doc.Title}'.";
        StatusIsError = false;
        RefreshDependencyGraph();
        Notify();
    }

    public void LoadStarterNotebook(string starterId)
    {
        var doc = StarterNotebooks.CreateById(starterId);
        _openNotebooks.Add(doc);
        ActiveNotebook = doc;
        ActiveCellId = doc.Cells.FirstOrDefault()?.Id;
        StatusMessage = $"Loaded starter '{doc.Title}'.";
        StatusIsError = false;
        RefreshDependencyGraph();
        Notify();
    }

    public void RenameActiveNotebook(string newTitle)
    {
        if (string.IsNullOrWhiteSpace(newTitle)) return;
        ActiveNotebook.Title = newTitle.Trim();
        ActiveNotebook.ModifiedUtc = DateTimeOffset.UtcNow;
        Notify();
    }

    public void SelectCell(string? cellId)
    {
        ActiveCellId = cellId;
        Notify();
    }

    public NotebookCell AddCell(CellKind kind, string? initialSource = null, string? afterCellId = null)
    {
        var cell = new NotebookCell
        {
            Kind = kind,
            Source = initialSource ?? string.Empty
        };

        int insertAt = ActiveNotebook.Cells.Count;
        if (!string.IsNullOrWhiteSpace(afterCellId))
        {
            int idx = ActiveNotebook.Cells.FindIndex(c => string.Equals(c.Id, afterCellId, StringComparison.Ordinal));
            if (idx >= 0) insertAt = idx + 1;
        }
        else if (!string.IsNullOrWhiteSpace(ActiveCellId))
        {
            int idx = ActiveNotebook.Cells.FindIndex(c => string.Equals(c.Id, ActiveCellId, StringComparison.Ordinal));
            if (idx >= 0) insertAt = idx + 1;
        }

        ActiveNotebook.Cells.Insert(insertAt, cell);
        ActiveNotebook.ModifiedUtc = DateTimeOffset.UtcNow;
        ActiveCellId = cell.Id;
        RefreshDependencyGraph();
        Notify();
        return cell;
    }

    public void UpdateCellSource(string cellId, string source)
    {
        var cell = ActiveNotebook.Cells.FirstOrDefault(c => string.Equals(c.Id, cellId, StringComparison.Ordinal));
        if (cell is null) return;
        cell.Source = source ?? string.Empty;
        ActiveNotebook.ModifiedUtc = DateTimeOffset.UtcNow;
        RefreshDependencyGraph();
    }

    public void ChangeCellKind(string cellId, CellKind kind)
    {
        var cell = ActiveNotebook.Cells.FirstOrDefault(c => string.Equals(c.Id, cellId, StringComparison.Ordinal));
        if (cell is null) return;
        cell.Kind = kind;
        ActiveNotebook.ModifiedUtc = DateTimeOffset.UtcNow;
        RefreshDependencyGraph();
        Notify();
    }

    public bool MoveCellUp(string cellId)
    {
        int idx = ActiveNotebook.Cells.FindIndex(c => string.Equals(c.Id, cellId, StringComparison.Ordinal));
        if (idx <= 0) return false;
        (ActiveNotebook.Cells[idx - 1], ActiveNotebook.Cells[idx]) = (ActiveNotebook.Cells[idx], ActiveNotebook.Cells[idx - 1]);
        ActiveNotebook.ModifiedUtc = DateTimeOffset.UtcNow;
        RefreshDependencyGraph();
        Notify();
        return true;
    }

    public bool MoveCellDown(string cellId)
    {
        int idx = ActiveNotebook.Cells.FindIndex(c => string.Equals(c.Id, cellId, StringComparison.Ordinal));
        if (idx < 0 || idx >= ActiveNotebook.Cells.Count - 1) return false;
        (ActiveNotebook.Cells[idx + 1], ActiveNotebook.Cells[idx]) = (ActiveNotebook.Cells[idx], ActiveNotebook.Cells[idx + 1]);
        ActiveNotebook.ModifiedUtc = DateTimeOffset.UtcNow;
        RefreshDependencyGraph();
        Notify();
        return true;
    }

    public void DeleteCell(string cellId)
    {
        int idx = ActiveNotebook.Cells.FindIndex(c => string.Equals(c.Id, cellId, StringComparison.Ordinal));
        if (idx < 0) return;
        ActiveNotebook.Cells.RemoveAt(idx);
        ActiveNotebook.ModifiedUtc = DateTimeOffset.UtcNow;

        if (string.Equals(ActiveCellId, cellId, StringComparison.Ordinal))
        {
            if (ActiveNotebook.Cells.Count == 0)
                ActiveCellId = null;
            else
                ActiveCellId = ActiveNotebook.Cells[Math.Min(idx, ActiveNotebook.Cells.Count - 1)].Id;
        }
        RefreshDependencyGraph();
        Notify();
    }

    public void ClearCellOutput(string cellId)
    {
        var cell = ActiveNotebook.Cells.FirstOrDefault(c => string.Equals(c.Id, cellId, StringComparison.Ordinal));
        if (cell is null) return;
        cell.LastResult = null;
        cell.ExecutionCount = null;
        Notify();
    }

    public void InsertSnippetIntoCell(CellKind kind, string snippet)
    {
        var active = ActiveCell;
        if (active is not null && active.Kind == kind && string.IsNullOrWhiteSpace(active.Source))
        {
            active.Source = snippet;
            ActiveNotebook.ModifiedUtc = DateTimeOffset.UtcNow;
            StatusMessage = "Inserted snippet into active cell.";
            StatusIsError = false;
            Notify();
            return;
        }

        AddCell(kind, snippet);
        StatusMessage = $"Inserted {kind} snippet into new cell.";
        StatusIsError = false;
        Notify();
    }

    public void TrustActiveNotebook()
    {
        ActiveNotebook.IsTrusted = true;
        foreach (NotebookCell cell in ActiveNotebook.Cells)
        {
            if (cell.LastResult is null || cell.LastResult.Outputs.Count == 0)
                continue;

            bool hasUntrusted = false;
            for (int i = 0; i < cell.LastResult.Outputs.Count; i++)
            {
                if (cell.LastResult.Outputs[i].IsUntrusted)
                {
                    hasUntrusted = true;
                    break;
                }
            }

            if (hasUntrusted)
            {
                var updated = cell.LastResult.Outputs
                    .Select(static o => o.IsUntrusted ? o with { IsUntrusted = false } : o)
                    .ToList();
                cell.LastResult = cell.LastResult with { Outputs = updated };
            }
        }

        StatusMessage = $"Trusted '{ActiveNotebook.Title}'.";
        StatusIsError = false;
        Notify();
    }

    public async Task<CellExecutionResult?> RunCellAsync(string cellId, bool advanceToNext = false, CancellationToken cancellationToken = default)
    {
        if (!ActiveNotebook.IsTrusted)
        {
            StatusMessage = "Notebook is untrusted. Review imported cells and click 'Trust Notebook' before running code.";
            StatusIsError = true;
            Notify();
            return null;
        }

        var cell = ActiveNotebook.Cells.FirstOrDefault(c => string.Equals(c.Id, cellId, StringComparison.Ordinal));
        if (cell is null) return null;

        ActiveCellId = cell.Id;
        StatusMessage = $"Running {cell.Kind} cell...";
        StatusIsError = false;
        Notify();

        RefreshDependencyGraph();
        IReadOnlyList<CellExecutionResult> cascadeResults = ActiveNotebook.ExecutionMode == NotebookExecutionMode.ReactiveDag
            ? await _kernel.RunCellReactiveAsync(ActiveNotebook, cellId, cancellationToken).ConfigureAwait(true)
            : [await _kernel.ExecuteCellAsync(cell, cancellationToken).ConfigureAwait(true)];

        CellExecutionResult result = cascadeResults[0];
        CellExecutionResult? failedInCascade = cascadeResults.FirstOrDefault(static r => !r.Success);

        if (advanceToNext)
        {
            int idx = ActiveNotebook.Cells.FindIndex(c => string.Equals(c.Id, cell.Id, StringComparison.Ordinal));
            if (idx >= 0 && idx + 1 < ActiveNotebook.Cells.Count)
            {
                ActiveCellId = ActiveNotebook.Cells[idx + 1].Id;
            }
            else if (idx == ActiveNotebook.Cells.Count - 1)
            {
                AddCell(CellKind.CSharp, string.Empty, cell.Id);
            }
        }

        if (failedInCascade is not null)
        {
            StatusMessage = $"Cell [{failedInCascade.ExecutionOrder}] failed: {failedInCascade.ErrorMessage}";
            StatusIsError = true;
            result = failedInCascade == result ? result : result;
        }
        else if (cascadeResults.Count > 1)
        {
            StatusMessage = $"Cell [{result.ExecutionOrder}] + {cascadeResults.Count - 1} reactive dependent(s) finished.";
            StatusIsError = false;
        }
        else
        {
            StatusMessage = result.Success
                ? $"Cell [{result.ExecutionOrder}] finished in {result.ElapsedMs:F2} ms."
                : $"Cell [{result.ExecutionOrder}] failed: {result.ErrorMessage}";
            StatusIsError = !result.Success;
        }

        Notify();
        return result;
    }

    public async Task RunAllCellsAsync(CancellationToken cancellationToken = default)
    {
        if (!ActiveNotebook.IsTrusted)
        {
            StatusMessage = "Notebook is untrusted. Review imported cells and click 'Trust Notebook' before running code.";
            StatusIsError = true;
            Notify();
            return;
        }

        if (IsExecutingAll) return;
        IsExecutingAll = true;
        StatusMessage = ActiveNotebook.ExecutionMode == NotebookExecutionMode.ReactiveDag
            ? "Running all cells in DAG topological order..."
            : "Running all cells in linear order...";
        StatusIsError = false;
        RefreshDependencyGraph();
        Notify();

        try
        {
            List<NotebookCell> orderedCells;
            if (ActiveNotebook.ExecutionMode == NotebookExecutionMode.ReactiveDag)
            {
                if (_dependencyGraph.HasCycles)
                {
                    StatusMessage = "Cannot run in Reactive DAG mode: circular dependency detected across cells.";
                    StatusIsError = true;
                    return;
                }
                var byId = ActiveNotebook.Cells.ToDictionary(static c => c.Id, StringComparer.Ordinal);
                orderedCells = _dependencyGraph.TopologicalOrder
                    .Where(byId.ContainsKey)
                    .Select(id => byId[id])
                    .ToList();
            }
            else
            {
                orderedCells = ActiveNotebook.Cells.ToList();
            }

            foreach (NotebookCell cell in orderedCells)
            {
                if (cancellationToken.IsCancellationRequested) break;
                ActiveCellId = cell.Id;
                Notify();
                CellExecutionResult res = await _kernel.ExecuteCellAsync(cell, cancellationToken).ConfigureAwait(true);
                Notify();
                if (!res.Success)
                {
                    StatusMessage = $"Stopped at cell [{res.ExecutionOrder}]: {res.ErrorMessage}";
                    StatusIsError = true;
                    break;
                }
            }

            if (!StatusIsError)
            {
                StatusMessage = $"Completed {orderedCells.Count} cells.";
            }
        }
        finally
        {
            IsExecutingAll = false;
            Notify();
        }
    }

    public async Task UpdateWidgetValueAsync(string variableName, object? value, CancellationToken cancellationToken = default)
    {
        if (!ActiveNotebook.IsTrusted)
        {
            StatusMessage = "Notebook is untrusted. Review imported cells and click 'Trust Notebook' before running code.";
            StatusIsError = true;
            Notify();
            return;
        }

        RefreshDependencyGraph();
        var results = await _kernel.UpdateWidgetValueAsync(ActiveNotebook, variableName, value, cancellationToken).ConfigureAwait(true);
        if (results.Any(static r => !r.Success))
        {
            var err = results.First(static r => !r.Success);
            StatusMessage = $"Reactive widget '{variableName}' update failed: {err.ErrorMessage}";
            StatusIsError = true;
        }
        else if (results.Count > 0)
        {
            StatusMessage = $"Widget '{variableName}' cascaded across {results.Count} cell(s).";
            StatusIsError = false;
        }
        else
        {
            StatusMessage = $"Widget '{variableName}' updated in session state.";
            StatusIsError = false;
        }
        Notify();
    }

    public Task<IReadOnlyList<NotebookCompletionItem>> GetCompletionsAsync(
        string cellId,
        string source,
        int caretOffset,
        CancellationToken cancellationToken = default)
        => RoslynLanguageService.GetCompletionsAsync(ActiveNotebook, cellId, source, caretOffset, cancellationToken: cancellationToken);

    public Task<NotebookQuickInfo?> GetQuickInfoAsync(
        string cellId,
        string source,
        int caretOffset,
        CancellationToken cancellationToken = default)
        => RoslynLanguageService.GetQuickInfoAsync(ActiveNotebook, cellId, source, caretOffset, cancellationToken: cancellationToken);

    public Task<IReadOnlyList<CellDiagnostic>> GetLiveDiagnosticsAsync(
        string cellId,
        string source,
        CancellationToken cancellationToken = default)
        => RoslynLanguageService.GetDiagnosticsAsync(ActiveNotebook, cellId, source, cancellationToken: cancellationToken);

    public void InterruptExecution()
    {
        _kernel.Interrupt();
        StatusMessage = "Interrupt signal sent to kernel.";
        StatusIsError = false;
        Notify();
    }

    public async Task RestartKernelAsync()
    {
        await _kernel.RestartAsync().ConfigureAwait(true);
        foreach (NotebookCell cell in ActiveNotebook.Cells)
        {
            cell.ExecutionCount = null;
            cell.IsRunning = false;
        }
        StatusMessage = "Kernel restarted and collectible assembly context unloaded.";
        StatusIsError = false;
        Notify();
    }

    public string ExportActiveGlnb() => NotebookSerializer.SerializeGlnb(ActiveNotebook);

    public string ExportActiveIpynb() => NotebookSerializer.ExportIpynb(ActiveNotebook);

    public NotebookDocument ImportNotebookText(string content, string? fileName = null)
    {
        NotebookDocument imported = NotebookSerializer.DeserializeAuto(content, fileName);
        _openNotebooks.Add(imported);
        ActiveNotebook = imported;
        ActiveCellId = imported.Cells.FirstOrDefault()?.Id;
        StatusMessage = $"Imported '{imported.Title}' ({imported.Cells.Count} cells).";
        StatusIsError = false;
        RefreshDependencyGraph();
        Notify();
        return imported;
    }

    private void RefreshDependencyGraph()
        => _dependencyGraph = CellDependencyAnalyzer.Analyze(ActiveNotebook);

    public void SetTheme(string theme)
    {
        Theme = string.Equals(theme, "light", StringComparison.OrdinalIgnoreCase) ? "light" : "dark";
        Notify();
    }

    public void ToggleTheme() => SetTheme(Theme == "dark" ? "light" : "dark");

    public void SetAccentPreset(string presetId)
    {
        AccentPresetId = NotebookThemeService.NormalizePresetId(presetId);
        Notify();
    }

    public void OpenHelpDrawer()
    {
        IsHelpDrawerOpen = true;
        Notify();
    }

    public void CloseHelpDrawer()
    {
        IsHelpDrawerOpen = false;
        Notify();
    }

    public void ToggleHelpDrawer()
    {
        IsHelpDrawerOpen = !IsHelpDrawerOpen;
        Notify();
    }

    private void Notify() => OnStateChanged?.Invoke();

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _kernel.Dispose();
    }
}
