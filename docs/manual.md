# Glacier Notebook Usage Manual

This guide provides recipes for running interactive C#, SQL 2.0, Markdown, reactive DAG workflows, Roslyn IntelliSense, interactive widgets, visualization, and serialization in Glacier Notebook 2.0.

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

## 2. Reactive DAG vs. Classic Linear Execution

By default, `NotebookDocument.ExecutionMode` is `NotebookExecutionMode.ReactiveDag`:

- Running or redefining an upstream cell via `kernel.RunCellReactiveAsync(document, cellId)` automatically cascades execution in topological order to all transitive dependent C# and SQL cells.
- `kernel.ExecuteDocumentAsync(document)` resolves out-of-order cell dependencies using Kahn topological sorting and reports explicit `DAG0001` diagnostics if a cycle exists.
- Switch to `NotebookExecutionMode.Linear` (or click **Reactive DAG / Linear** in the desktop toolbar) for classic isolated single-cell and top-to-bottom execution.

## 3. Bind Two-Way Reactive UI Widgets

Declare `Slider`, `Dropdown`, `Toggle`, or `TextInput` controls in any C# cell:

```csharp
double cutoff = Slider("cutoff", min: 0, max: 100, step: 5, defaultValue: 25, label: "Score Cutoff");
string region = Dropdown("region", ["ALL", "US", "EU"], defaultValue: "ALL", label: "Region");
bool active = Toggle("active", defaultValue: true, label: "Filter Enabled");
string note = TextInput("note", defaultValue: "Q4", label: "Report Tag");
```

Updating a widget in the desktop UI or calling `await kernel.UpdateWidgetValueAsync(document, "cutoff", 75.0)` persists the new value in `NotebookSessionState`, binds `@cutoff` in SQL cells, and cascades downstream cells automatically in `ReactiveDag` mode.

## 4. Roslyn IntelliSense, QuickInfo & Inline Diagnostics

Use `RoslynLanguageService` (or `Ctrl+Space` / `Ctrl+I` in the desktop IDE) to query completions, hover QuickInfo, and live inline C#/SQL diagnostics over cumulative prior and upstream cells:

```csharp
var completions = await RoslynLanguageService.GetCompletionsAsync(doc, cellId, "trades.", 7);
var quickInfo = await RoslynLanguageService.GetQuickInfoAsync(doc, cellId, "threshold + 1", 3);
var diagnostics = await RoslynLanguageService.GetDiagnosticsAsync(doc, cellId, code);
```

## 5. Query Polaris DataFrames with Glacier.Sql 2.0

1. Create a `DataFrame` variable (and optional scalar parameters) in a C# cell.
2. Run a SQL cell using CTEs (`WITH`), window functions (`RANK() OVER (...)`), set operations, or `@parameter` bindings.

```sql
WITH ranked AS (
    SELECT symbol, notional, RANK() OVER (ORDER BY notional DESC) AS rk
    FROM trades
    WHERE notional >= @minNotional
)
SELECT symbol, notional, rk FROM ranked;
```

To disable external `.parquet`/`.csv`/`.ipc` file queries in restricted environments, set `kernel.AllowExternalFileQueries = false` (or confine paths via `kernel.ExternalFileBaseDirectory`).

## 6. Render Glacier.Plot 2.0, Graphics 2.0, Scrape 2.0, Vision 2.0, ML 2.0 & Onnx 2.0

- `Display(fig)` emits inline SVG via `Glacier.Graphics.Svg.SvgGraphicsCanvas`.
- `RichOutputFormatter.FormatFigure(fig, PlotOutputFormat.Webp)` or `PlotOutputFormat.Jpeg` emits lossless WebP or baseline JPEG outputs.
- `Display(mdResult)` / `DisplayMarkdown(...)` renders `Glacier.Scrape 2.0` `ExtractedContent` and `MarkdownDocumentResult`.
- `Display(imageBuffer)` renders `Glacier.Vision 2.0` `ImageBuffer<Rgb24>` / `ImageBuffer<Gray8>`.
- `Glacier.ML 2.0` (`FastGradientBoostedClassifier`, `TreeShapExplainer`) and `Glacier.Onnx 2.0` (`GraphSession`, `ExecutionWorkspace`) are pre-referenced and pre-imported in every C# cell.

## 7. Import, Export & Restart Cleanly

1. Call `NotebookSerializer.SerializeGlnb(document)` / `DeserializeAuto(json, fileName)` for `.glnb` (`1.0` & `2.0`).
2. Call `NotebookSerializer.ExportIpynb(document)` / `ImportIpynb(json)` for Jupyter nbformat `4.5` (preserving SVG, PNG, JPEG, WebP, HTML, and widget metadata).
3. Click **Restart Kernel** or call `await kernel.RestartAsync()` to unload the collectible `AssemblyLoadContext` and reset session state.
