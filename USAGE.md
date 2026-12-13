# Glacier Notebook Usage Guide

This guide provides problem-oriented recipes for running interactive C#, SQL, Markdown, visualization, and serialization workflows in Glacier Notebook.

## 1. Run Multi-Cell C# Sessions

**Prerequisites:** Reference `Glacier.Notebook.Core` in your application or open the desktop IDE.

1. Create a `RoslynNotebookKernel` instance.
2. Run a first cell that declares top-level variables or calls `State.Set`.
3. Run a second cell that reads those variables directly or calls `State.Get<T>`.

```csharp
using Glacier.Notebook.Core.Kernel;

using var kernel = new RoslynNotebookKernel();
await kernel.ExecuteCSharpAsync("var rate = 0.05; State.Set(\"tag\", \"prod\");");
var result = await kernel.ExecuteCSharpAsync("Display(rate * 100, \"RatePct\"); State.Get<string>(\"tag\")");
```

## 2. Query Polaris DataFrames in SQL Cells

1. Create a `DataFrame` variable in a C# cell.
2. Switch to an SQL cell or call `ExecuteSqlAsync`.
3. Reference the C# variable name directly in your `SELECT` statement.

```csharp
await kernel.ExecuteCSharpAsync("""
    var metrics = new DataFrame(new ISeries[]
    {
        new Int32Series("id", new[] { 1, 2 }),
        new Utf8StringSeries("node", new[] { "alpha", "beta" }),
        new Float64Series("latency_ms", new[] { 1.2, 3.8 })
    });
    """);

var sqlResult = await kernel.ExecuteSqlAsync(
    "SELECT node, latency_ms FROM metrics WHERE latency_ms < 2.0;");
```

## 3. Render Glacier.Plot Figures Inline

1. Build a `Figure` and add series via `PlotLine`, `PlotScatter`, or `PlotBars`.
2. Pass the `Figure` to `Display(fig)` inside a C# cell.
3. Read `NotebookMimeTypes.ImageSvg` from `CellExecutionResult.Outputs`.

## 4. Import and Export Jupyter `.ipynb` Files

1. Call `NotebookSerializer.ExportIpynb(document)` to produce nbformat 4.5 JSON.
2. Call `NotebookSerializer.ImportIpynb(json)` or `DeserializeAuto(json, fileName)` to load `.ipynb` or `.glnb` files.

## 5. Restart the Kernel Cleanly

1. Click **Restart Kernel** in the desktop toolbar, or call `await kernel.RestartAsync()`.
2. Confirm that `Session.CaptureSnapshots()` is empty and execution numbers reset to `[1]`.
