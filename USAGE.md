# Glacier Notebook Usage Guide

This guide provides problem-oriented recipes for running interactive C#, SQL 2.0, Markdown, reactive DAG workflows, Roslyn IntelliSense, interactive widgets, visualization, and serialization in Glacier Notebook 2.0.

See also the consolidated [Usage Manual](docs/manual.md) and [Tutorial 01: Getting Started](docs/tutorials/01_getting_started.md).

## 1. Run Multi-Cell C# Sessions

1. Create a `RoslynNotebookKernel` instance.
2. Run a first cell that declares top-level variables or calls `State.Set`.
3. Run a second cell that reads those variables directly or calls `State.Get<T>`.

```csharp
using Glacier.Notebook.Core.Kernel;

using var kernel = new RoslynNotebookKernel();
await kernel.ExecuteCSharpAsync("var rate = 0.05; State.Set(\"tag\", \"prod\");");
var result = await kernel.ExecuteCSharpAsync("Display(rate * 100, \"RatePct\"); State.Get<string>(\"tag\")");
```

## 2. Reactive DAG Cascade & Linear Mode

- Use `await kernel.RunCellReactiveAsync(document, cellId)` in `NotebookExecutionMode.ReactiveDag` to cascade updates topologically to all dependent C# and SQL cells.
- Use `await kernel.ExecuteDocumentAsync(document)` to resolve out-of-order dependencies or catch `DAG0001` cycles cleanly.
- Switch `document.ExecutionMode = NotebookExecutionMode.Linear` for isolated single-cell execution.

## 3. Bind Reactive UI Widgets (`Slider`, `Dropdown`, `Toggle`, `TextInput`)

```csharp
double cutoff = Slider("cutoff", min: 0, max: 100, step: 5, defaultValue: 25, label: "Cutoff");
await kernel.UpdateWidgetValueAsync(document, "cutoff", 80.0);
```

## 4. Query Polaris DataFrames with Glacier.Sql 2.0

```sql
WITH ranked AS (
    SELECT symbol, notional, RANK() OVER (ORDER BY notional DESC) AS rk
    FROM trades
    WHERE notional >= @cutoff
)
SELECT symbol, notional, rk FROM ranked;
```

## 5. Render Glacier.Plot 2.0 Figures & Media Codecs

1. Build a `Figure` and add line, scatter, bar, candlestick, contour, or 3D surface series.
2. Pass `Figure` to `Display(fig)` for inline SVG, or `RichOutputFormatter.FormatFigure(fig, PlotOutputFormat.Webp)` / `PlotOutputFormat.Jpeg` for raster WebP/JPEG outputs.

## 6. Import, Export & Restart Cleanly

1. Call `NotebookSerializer.ExportIpynb(document)` / `ImportIpynb(json)` for Jupyter nbformat `4.5`.
2. Call `NotebookSerializer.SerializeGlnb(document)` / `DeserializeAuto(json, fileName)` for `.glnb`.
3. Call `await kernel.RestartAsync()` to unload the collectible `AssemblyLoadContext` and clear session state.
