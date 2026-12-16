# Tutorial: Glacier Notebook 2.0 Deep Dive

This tutorial builds a reactive multi-cell pipeline combining `CellDependencyAnalyzer`, Roslyn IntelliSense, two-way widgets, `Glacier.Sql 2.0` CTEs and window functions, and `Glacier.Plot 2.0` vector and raster outputs.

---

## Reactive DAG Mode vs. Linear Mode

Classic notebooks let you edit cell 1, forget to re-run cell 4, and spend twenty minutes debugging a chart that was technically accurate three edits ago. `NotebookExecutionMode.ReactiveDag` prevents that particular hobby.

`CellDependencyAnalyzer.Analyze(document)` parses every C# cell with Roslyn syntax trees and every SQL cell with `Glacier.Sql.Parser`. It links declared and mutated symbols to downstream readers, computes a Kahn topological order, and flags mutual dependencies with `DAG0001` instead of spinning forever.

```mermaid
%%{init: {'theme': 'base', 'themeVariables': {'background': '#0f1014', 'primaryColor': '#181a20', 'primaryTextColor': '#e6edf3', 'primaryBorderColor': '#06b6d4', 'lineColor': '#06b6d4', 'secondaryColor': '#181a20', 'tertiaryColor': '#0f1014'}}}%%
flowchart LR
    W["Widget Cell (Slider / Dropdown)"] --> C["C# Transform Cell (DataFrame)"]
    C --> S["SQL 2.0 Cell (CTE + RANK)"]
    C --> P["Plot 2.0 Cell (SVG / WebP)"]
```

1. Set `ExecutionMode = NotebookExecutionMode.ReactiveDag` on a `NotebookDocument` (or toggle **Reactive DAG / Linear** in the toolbar).
2. Call `kernel.RunCellReactiveAsync(doc, cellId)` to execute an upstream cell and cascade all transitive dependents.
3. Call `kernel.ExecuteDocumentAsync(doc)` to run out-of-order cells in topological order.

```csharp
using Glacier.Notebook.Core.Kernel;
using Glacier.Notebook.Core.Models;
using Glacier.Notebook.Core.Reactivity;

using var kernel = new RoslynNotebookKernel();
var doc = new NotebookDocument
{
    Title = "Reactive Order Check",
    ExecutionMode = NotebookExecutionMode.ReactiveDag,
    Cells =
    [
        new NotebookCell { Id = "consumer", Kind = CellKind.CSharp, Source = "int doubled = seed * 2; doubled" },
        new NotebookCell { Id = "producer", Kind = CellKind.CSharp, Source = "int seed = 21;" }
    ]
};

NotebookDependencyGraph graph = CellDependencyAnalyzer.Analyze(doc);
// TopologicalOrder is ["producer", "consumer"] despite document order.
IReadOnlyList<CellExecutionResult> results = await kernel.ExecuteDocumentAsync(doc);
```

Switch to `NotebookExecutionMode.Linear` when you want single-cell isolation—for example, when benchmarking one expensive cell without waking its entire downstream neighborhood.

---

## Roslyn IntelliSense, QuickInfo, and Live Diagnostics

`RoslynLanguageService` builds an in-memory `CSharpCompilation` across prior and upstream dependency cells before your cursor even leaves the line. In the desktop IDE, use these shortcuts:

| Shortcut | Action | Backing API |
| :--- | :--- | :--- |
| `Ctrl+Space` or `.` | Open completion listbox | `RoslynLanguageService.GetCompletionsAsync` |
| `Ctrl+I` | Show QuickInfo signature popover | `RoslynLanguageService.GetQuickInfoAsync` |
| Typing in C# or SQL | Update inline diagnostic strip (`CS*`, `SQL0001`) | `RoslynLanguageService.GetDiagnosticsAsync` |
| `Escape` | Dismiss completions, QuickInfo, or Help Drawer | UI keyboard handler |

```csharp
using Glacier.Notebook.Core.Language;

var completions = await RoslynLanguageService.GetCompletionsAsync(
    doc, cellId: "consumer", source: "seed.", caretOffset: 5);
var quickInfo = await RoslynLanguageService.GetQuickInfoAsync(
    doc, cellId: "consumer", source: "seed * 2", caretOffset: 2);
var diagnostics = await RoslynLanguageService.GetDiagnosticsAsync(
    doc, cellId: "consumer", source: "int broken = missingIdent;");
```

If `diagnostics` contains `CS0103`, the cell editor flags the missing identifier inline before you waste a `Shift+Enter` round-trip.

---

## Two-Way Interactive Widgets

`NotebookHostGlobals` exposes four typed controls that write straight into `NotebookSessionState`:

- `Slider(name, min, max, step, defaultValue, label)` returns `double`.
- `Dropdown(name, options, defaultValue, label)` returns `string`.
- `Toggle(name, defaultValue, label)` returns `bool`.
- `TextInput(name, defaultValue, label)` returns `string`.

1. Declare controls in an upstream C# cell.
2. Reference those variables in downstream C# cells or as `@name` parameters in SQL cells.
3. Move a slider in the UI or call `kernel.UpdateWidgetValueAsync(doc, "cutoff", 75.0)` in code.

```csharp
// Upstream widget cell
double cutoff = Slider("cutoff", min: 0, max: 100, step: 5, defaultValue: 25, label: "Score Cutoff");
string segment = Dropdown("segment", ["ALL", "CORE", "EDGE"], defaultValue: "ALL", label: "Segment");
bool includeOutliers = Toggle("includeOutliers", defaultValue: false, label: "Include Outliers");
string runLabel = TextInput("runLabel", defaultValue: "baseline", label: "Run Tag");
```

In `ReactiveDag` mode, changing `cutoff` skips re-inventing the universe and re-runs only the cells that depend on `cutoff`.

---

## SQL 2.0 CTEs, Windows, and Plot 2.0 MIME Cells

Any `DataFrame` variable in C# appears automatically as a queryable table in `CellKind.Sql` cells. Scalar variables (including widget values) bind as `@name` parameters.

```sql
WITH filtered AS (
    SELECT symbol, notional
    FROM trades
    WHERE notional >= @minNotional
)
SELECT symbol,
       notional,
       RANK() OVER (ORDER BY notional DESC) AS rank_order
FROM filtered
ORDER BY notional DESC;
```

Pair that result with `Glacier.Plot 2.0` (`Figure`) to emit inline SVG (`image/svg+xml`) via `SvgGraphicsCanvas`, or raster frames via `RichOutputFormatter.FormatFigure`:

```csharp
using Glacier.Notebook.Core.Rendering;
using Glacier.Plot.Core;
using Glacier.Plot.Figures;

var fig = new Figure { Title = $"Signal ({runLabel})", Theme = PlotTheme.Dark };
fig.PlotLine(new float[] { 0f, 1f, 2f, 3f }, new float[] { 1.0f, 2.4f, 1.9f, 3.1f }, label: segment, color: Colors.Cyan);

// Default Display(fig) emits inline vector SVG; FormatFigure selects WebP, JPEG, or PNG.
Display(fig, title: "Vector Telemetry");
Display(RichOutputFormatter.FormatFigure(fig, PlotOutputFormat.Webp, width: 640, height: 300), title: "WebP Snapshot");
```

Inline SVG scales cleanly at any DPI, whereas `PlotOutputFormat.Webp` keeps multi-thousand-point plots compact when exporting `.ipynb` files to teammates who prefer not to open a 14 MB JSON blob.

---

## Export and Kernel Hygiene

1. Export native `2.0` notebooks with `NotebookSerializer.SerializeGlnb(doc)` (preserves `ExecutionMode` and `ReactiveDag` metadata).
2. Export Jupyter `nbformat 4.5` files with `NotebookSerializer.ExportIpynb(doc)` (preserves SVG, PNG, JPEG, WebP, and widget outputs).
3. Click **Restart Kernel** or call `await kernel.RestartAsync()` to unload the collectible `AssemblyLoadContext` and drop stale assembly references before loading a fresh workspace.
