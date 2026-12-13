using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Glacier.Notebook.Core.Format;
using Glacier.Notebook.Core.Kernel;
using Glacier.Notebook.Core.Models;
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
    private bool _disposed;

    public NotebookWorkspaceService()
    {
        var initial = StarterNotebooks.CreateQuickstart();
        _openNotebooks.Add(initial);
        ActiveNotebook = initial;
        ActiveCellId = initial.Cells.FirstOrDefault()?.Id;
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
    public string? StatusMessage { get; private set; }
    public bool StatusIsError { get; private set; }
    public int ExecutionCounter => _kernel.ExecutionCounter;

    public NotebookCell? ActiveCell =>
        ActiveNotebook.Cells.FirstOrDefault(c => string.Equals(c.Id, ActiveCellId, StringComparison.Ordinal));

    public void SelectNotebook(string notebookId)
    {
        var found = _openNotebooks.FirstOrDefault(n => string.Equals(n.Id, notebookId, StringComparison.Ordinal));
        if (found is null) return;
        ActiveNotebook = found;
        ActiveCellId = found.Cells.FirstOrDefault()?.Id;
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
        Notify();
        return cell;
    }

    public void UpdateCellSource(string cellId, string source)
    {
        var cell = ActiveNotebook.Cells.FirstOrDefault(c => string.Equals(c.Id, cellId, StringComparison.Ordinal));
        if (cell is null) return;
        cell.Source = source ?? string.Empty;
        ActiveNotebook.ModifiedUtc = DateTimeOffset.UtcNow;
    }

    public void ChangeCellKind(string cellId, CellKind kind)
    {
        var cell = ActiveNotebook.Cells.FirstOrDefault(c => string.Equals(c.Id, cellId, StringComparison.Ordinal));
        if (cell is null) return;
        cell.Kind = kind;
        ActiveNotebook.ModifiedUtc = DateTimeOffset.UtcNow;
        Notify();
    }

    public bool MoveCellUp(string cellId)
    {
        int idx = ActiveNotebook.Cells.FindIndex(c => string.Equals(c.Id, cellId, StringComparison.Ordinal));
        if (idx <= 0) return false;
        (ActiveNotebook.Cells[idx - 1], ActiveNotebook.Cells[idx]) = (ActiveNotebook.Cells[idx], ActiveNotebook.Cells[idx - 1]);
        ActiveNotebook.ModifiedUtc = DateTimeOffset.UtcNow;
        Notify();
        return true;
    }

    public bool MoveCellDown(string cellId)
    {
        int idx = ActiveNotebook.Cells.FindIndex(c => string.Equals(c.Id, cellId, StringComparison.Ordinal));
        if (idx < 0 || idx >= ActiveNotebook.Cells.Count - 1) return false;
        (ActiveNotebook.Cells[idx + 1], ActiveNotebook.Cells[idx]) = (ActiveNotebook.Cells[idx], ActiveNotebook.Cells[idx + 1]);
        ActiveNotebook.ModifiedUtc = DateTimeOffset.UtcNow;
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

    public async Task<CellExecutionResult?> RunCellAsync(string cellId, bool advanceToNext = false, CancellationToken cancellationToken = default)
    {
        var cell = ActiveNotebook.Cells.FirstOrDefault(c => string.Equals(c.Id, cellId, StringComparison.Ordinal));
        if (cell is null) return null;

        ActiveCellId = cell.Id;
        StatusMessage = $"Running {cell.Kind} cell...";
        StatusIsError = false;
        Notify();

        CellExecutionResult result = await _kernel.ExecuteCellAsync(cell, cancellationToken).ConfigureAwait(true);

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

        StatusMessage = result.Success
            ? $"Cell [{result.ExecutionOrder}] finished in {result.ElapsedMs:F2} ms."
            : $"Cell [{result.ExecutionOrder}] failed: {result.ErrorMessage}";
        StatusIsError = !result.Success;
        Notify();
        return result;
    }

    public async Task RunAllCellsAsync(CancellationToken cancellationToken = default)
    {
        if (IsExecutingAll) return;
        IsExecutingAll = true;
        StatusMessage = "Running all cells...";
        StatusIsError = false;
        Notify();

        try
        {
            var snapshot = ActiveNotebook.Cells.ToList();
            foreach (NotebookCell cell in snapshot)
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
                StatusMessage = $"Completed {snapshot.Count} cells.";
            }
        }
        finally
        {
            IsExecutingAll = false;
            Notify();
        }
    }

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
        Notify();
        return imported;
    }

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
