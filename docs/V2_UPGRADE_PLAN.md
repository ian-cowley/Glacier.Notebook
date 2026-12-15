# Glacier.Notebook v2.0.0 Upgrade Plan

**Target Version:** `1.0.0` -> `2.0.0`  
**Branch:** `feat/v2-major-upgrade` (off `main`)  
**Status:** Implemented & Verified (`32/32` tests passing, `0` compiler/trim/AOT warnings, `0` security findings)  
**Scope:** `Glacier.Notebook.Core`, `Glacier.Notebook.App`, `Glacier.Notebook.Tests`, `Glacier.Notebook.Benchmarks`, `samples/*.glnb`, and documentation.

---

## 1. Goals & Architectural Invariants

1. **100% v1.0.0 Public API Backward Compatibility**
   - Preserve every public type, namespace, constructor, method, property, and record positional signature across `Glacier.Notebook.Core.Models`, `Glacier.Notebook.Core.Kernel`, `Glacier.Notebook.Core.Rendering`, `Glacier.Notebook.Core.Format`, and `Glacier.Notebook.Core.Templates`.
   - Preserve `.glnb` (`1.0` and `2.0`) and Jupyter `.ipynb` (nbformat `4.5`) round-trip compatibility via source-generated `System.Text.Json` (`NotebookJsonContext`).
2. **Ecosystem v2.0.0 Dependency Alignment**
   - Bump `Glacier.Graphics`, `Glacier.Plot`, `Glacier.Scrape`, `Glacier.Sql`, and `Glacier.Vision` to `2.0.0` in `Glacier.Notebook/Directory.Packages.props`.
   - Integrate `Glacier.ML` (`2.0.0`) and `Glacier.Onnx` (`2.0.0`) into `Glacier.Notebook/Directory.Packages.props` and `Glacier.Notebook.Core.csproj` (local `<ProjectReference>` when available, `<PackageReference>` fallback for standalone builds).
   - Keep `Glacier.Polaris` (`1.2.7`), `Glacier.DocTree` (`1.3.2`), and `Glacier.Sci` (`1.0.0`) aligned with `main`.
   - Set `<Version>2.0.0</Version>` in `Glacier.Notebook.Core.csproj` and `Glacier.Notebook.App.csproj`.
3. **Trimming, Native AOT Analyzer & Zero-Warning Discipline**
   - Preserve `<TreatWarningsAsErrors>true</TreatWarningsAsErrors>` across all projects and verify `0` warnings under `dotnet test Glacier.Notebook.slnx -c Release -p:NuGetAudit=false`.
   - Enable `<EnableTrimAnalyzer>true</EnableTrimAnalyzer>` and `<EnableAotAnalyzer>true</EnableAotAnalyzer>` in `Glacier.Notebook.Core.csproj`.
   - Keep all non-Roslyn core modules (`Models`, `Format`, `Rendering`, `Reactivity`, `Widgets`, `SqlCellExecutor`, `MarkdownCellRenderer`, `StarterNotebooks`) completely AOT- and trim-clean using source-generated JSON (`NotebookJsonContext`, `RichOutputJsonContext`) and zero arbitrary `System.Reflection`.
   - Scope `[RequiresDynamicCode]` / `[RequiresUnreferencedCode]` (and explicit boundary suppression only where Roslyn dynamic script loading via `AssemblyLoadContext.LoadFromStream`, script entry-point invocation, and submission field capture inherently requires runtime emit) strictly to the Roslyn execution boundary in `RoslynNotebookKernel`, keeping `Glacier.Notebook.Core` analyzer-clean.
4. **CI-Safe Headless Execution & Understated Naming**
   - Keep `.github/workflows/publish-nuget.yml` (`--filter "Category!=E2E"`) green on headless Windows/Linux runners; all browser/WebView2 E2E tests remain tagged `[Trait("Category", "E2E")]`, and new unit/UI tests run purely in-process (`xUnit` + `bUnit`).
   - Enforce understated, professional technical wording across all code, UI labels, and documentation (avoiding hype or promotional adjectives).

---

## 2. Planned Capabilities for v2.0.0

### 2.1 Reactive Cell Dependency DAG Execution & Classic Linear Mode

- **Models (`NotebookModels.cs`):**
  - Add `NotebookExecutionMode` enum (`ReactiveDag`, `Linear`) with `NotebookDocument.ExecutionMode` (default `NotebookExecutionMode.ReactiveDag` for reactive workflows; existing single-cell APIs on `RoslynNotebookKernel` remain unchanged for 100% v1.0.0 compatibility).
  - Add `CellDependencyEdge` and `NotebookDependencyGraph` records describing declared symbols, referenced symbols, topological order, and any detected cycles.
- **Static & Semantic Dependency Analyzer (`Glacier.Notebook.Core.Reactivity.CellDependencyAnalyzer`):**
  - **C# Cells:** Parse with `CSharpSyntaxTree.ParseText` + semantic/syntax walking to extract:
    - *Definitions / Mutations:* top-level variable declarations, top-level variable reassignments, local functions, user-defined types (`class`/`record`/`struct`/`enum`), `State.Set("key", ...)` / `Set("key", ...)`, and reactive widget declarations (`Slider`, `Dropdown`, `Toggle`, `TextInput`).
    - *References:* identifier reads and `State.Get<T>("key")` / `Get<T>("key")` lookups.
  - **SQL Cells:** Scan SQL tokens (`Glacier.Sql.Parsing.SqlLexer` / statement inspection) to extract referenced table identifiers (`FROM`, `JOIN`, excluding local CTE names) and bound parameters (`@param`, `$param`), linking SQL cells to upstream C# cells or reactive widgets that define those `DataFrame` variables or scalar values.
- **DAG Scheduler & Topological Cascade (`Glacier.Notebook.Core.Reactivity.ReactiveExecutionCoordinator`):**
  - Build directed dependency edges (`producerCell -> consumerCell`) and compute deterministic topological execution order using Kahn's algorithm with document cell order as tie-breaker.
  - Detect cycles cleanly and report an explicit `DIAG_CYCLE` (`CellDiagnostic` + `ErrorMessage`) without hanging or looping.
  - Provide `RoslynNotebookKernel.ExecuteDocumentAsync(NotebookDocument, ...)` and `RoslynNotebookKernel.RunCellReactiveAsync(NotebookDocument, string cellId, ...)`:
    - In `ReactiveDag` mode: running/updating a cell automatically cascades execution in topological order to all transitive downstream dependents whose inputs changed.
    - In `Linear` mode: executes only the target cell (or runs cells strictly top-to-bottom on `RunAll`) without downstream cascading.
- **Desktop UI (`NotebookMain.razor`, `NotebookCellCard.razor`, `NotebookWorkspaceService.cs`):**
  - Toolbar toggle between **Reactive DAG** and **Linear** execution modes (`data-testid="toolbar-exec-mode"`).
  - Subtle cell dependency pills showing upstream inputs (`← var1`) and downstream dependents (`→ 2 cells`) plus cascade status in the status bar.

### 2.2 Roslyn IntelliSense Completions, Hover QuickInfo & Inline Diagnostics

- **Language Service (`Glacier.Notebook.Core.Language.RoslynLanguageService`):**
  - Uses pure `Microsoft.CodeAnalysis.CSharp` (`CSharpCompilation.CreateScriptCompilation` + `SemanticModel`) without adding heavy Roslyn Workspaces dependencies or emitting IL during authoring:
  - Constructs a speculative chained compilation over cumulative prior/dependency cells up to the target cell so completions, QuickInfo, and diagnostics understand variables, functions, types, `NotebookHostGlobals` (`Display`, `Print`, `State`, `Get`, `Set`, `Slider`, `Dropdown`, `Toggle`, `TextInput`), and all pre-imported Glacier v2.0.0 namespaces.
  - **`GetCompletionsAsync(NotebookDocument, string cellId, string source, int caretOffset, ...)`:**
    - Supports both member completions after `.` (`SemanticModel.GetTypeInfo` + `LookupSymbols(pos, container)`) and lexical/global completions (`LookupSymbols(pos)` + C# keywords), returning ranked `NotebookCompletionItem` entries (`Label`, `Kind`, `Detail`, `Documentation`, `InsertText`).
  - **`GetQuickInfoAsync(NotebookDocument, string cellId, string source, int caretOffset, ...)`:**
    - Resolves the syntax token at `caretOffset` and returns `NotebookQuickInfo` (`SymbolName`, `Kind`, `Signature`, `Documentation`, span) with XML `<summary>` doc extraction when present.
  - **`GetDiagnosticsAsync(NotebookDocument, string cellId, string source, ...)`:**
    - Returns live inline `IReadOnlyList<CellDiagnostic>` for C# cells (via Roslyn `SemanticModel` / compilation diagnostics scoped to the cell tree) and SQL cells (via `Glacier.Sql.Parsing.SqlLexer` + `TSqlParser` syntax validation).
- **Desktop Editor Integration (`NotebookCellCard.razor`, `notebookInterop.js`, `app.css`):**
  - Debounced live inline diagnostic bar & line badges on cell editors (`data-testid="cell-live-diagnostics-@Cell.Id"`).
  - Keyboard-navigable completion popup (`Ctrl+Space` or `.` trigger; `ArrowUp`/`ArrowDown`, `Tab`/`Enter` accept, `Escape` dismiss) (`data-testid="cell-completion-menu-@Cell.Id"`).
  - Hover / cursor QuickInfo tooltip card (`data-testid="cell-quickinfo-@Cell.Id"`).

### 2.3 Reactive UI Widgets (`Slider`, `Dropdown`, `Toggle`, `TextInput`) with Two-Way Binding

- **Widget Models & Host API (`Glacier.Notebook.Core.Widgets` + `NotebookHostGlobals`):**
  - Add `NotebookMimeTypes.GlacierWidgetJson = "application/vnd.glacier.widget+json"`.
  - Add `NotebookWidgetKind` (`Slider`, `Dropdown`, `Toggle`, `TextInput`) and `NotebookWidgetDefinition` (source-generated via `NotebookJsonContext`).
  - Expose strongly typed reactive widget helpers on `NotebookHostGlobals`:
    - `double Slider(string name, double min = 0, double max = 100, double step = 1, double? defaultValue = null, string? label = null)`
    - `string Dropdown(string name, IEnumerable<string> options, string? defaultValue = null, string? label = null)`
    - `bool Toggle(string name, bool defaultValue = false, string? label = null)`
    - `string TextInput(string name, string defaultValue = "", string? label = null, string? placeholder = null)`
  - **Two-Way Variable Binding:**
    - First cell execution initializes the widget variable in `NotebookSessionState` (and registers widget metadata) using the default value if not yet user-modified; subsequent reactive re-runs preserve the live bound value.
    - Updating any widget via `RoslynNotebookKernel.UpdateWidgetValueAsync(NotebookDocument, string name, object? value)` or `NotebookWorkspaceService.UpdateWidgetValueAsync(...)` updates `NotebookSessionState`, binds the updated scalar into SQL parameters and C# globals/session variables, and in `ReactiveDag` mode automatically re-executes all cells that depend on that widget variable.
- **UI Rendering (`NotebookCellCard.razor` / `NotebookWidgetControl.razor`):**
  - Accessible native `<input type="range">`, `<select>`, `<input type="checkbox" role="switch">`, and `<input type="text">` controls with live value readouts, `data-testid="widget-<name>"`, and instant reactive cascade on change.

### 2.4 Ecosystem v2.0.0 Integrations & Upgraded Starter Notebooks / `.glnb` Workflows

- **`Glacier.Graphics 2.0.0` & `Glacier.Plot 2.0.0`:**
  - Add `NotebookMimeTypes.ImageJpegBase64` (`"image/jpeg;base64"`) and `NotebookMimeTypes.ImageWebpBase64` (`"image/webp;base64"`).
  - Add `PlotOutputFormat` (`Svg`, `Png`, `Jpeg`, `Webp`) + `FormatFigure(..., PlotOutputFormat)` / `FormatFramebufferAsJpeg` / `FormatFramebufferAsWebp` + JPEG/WebP `byte[]` magic-header detection in `RichOutputFormatter`, keeping all existing v1.0.0 `FormatFigure` / `FormatFramebuffer` signatures unchanged.
  - Render JPEG and WebP MIME blocks in `NotebookCellCard.razor` and round-trip them in `NotebookSerializer` (`.glnb` + `.ipynb`).
- **`Glacier.Sql 2.0.0`:**
  - Pass scalar `NotebookSessionState` variables (including reactive widget values) as named `IReadOnlyDictionary<string, object?>` parameters into `SqlEngine.ExecuteAsync(sql, context, parameters)` so SQL cells directly reference `@cutoff`, `@region`, etc.
  - Support `WITH` / `WITH RECURSIVE` CTEs, window functions (`OVER (...)`), `UNION`/`INTERSECT`/`EXCEPT`, range joins, and configurable `AllowExternalFileQueries` / `ExternalFileBaseDirectory` for direct `.parquet`/`.csv`/`.ipc` queries.
- **`Glacier.Scrape 2.0.0`, `Glacier.Vision 2.0.0`, `Glacier.ML 2.0.0`, `Glacier.Onnx 2.0.0`:**
  - Pre-reference and add default `using` directives in `RoslynNotebookKernel` for `Glacier.Scrape.Extract`, `Glacier.Scrape.Sanitization`, `Glacier.Scrape.Browser`, `Glacier.ML`, `Glacier.ML.Trees`, `Glacier.ML.Linear`, `Glacier.ML.Evaluation`, `Glacier.ML.Explainability`, `Glacier.ML.Pipelines`, `Glacier.Onnx.Ir`, and `Glacier.Onnx.Runtime`.
  - Add `DisplayMarkdown(string markdown, string? title = null)` on `NotebookHostGlobals` and clean formatting for `ExtractedDocument` / `MarkdownConversionResult` in `RichOutputFormatter`.
- **Upgraded Starter Notebooks & Sample `.glnb` Workflows:**
  - Upgrade built-in starter templates in `StarterNotebooks`:
    - `01-quickstart`: C# cells, `Display()`, `State`, and quick reactive toggle/slider intro.
    - `02-polars-sql`: Polaris `DataFrame` + `Glacier.Sql 2.0.0` `WITH` CTE + window `RANK() OVER (...)` + `@minNotional` bound parameter.
    - `03-glacier-plot`: `Glacier.Plot 2.0.0` financial `CandlestickPlot` + `OhlcBar` + SVG/WebP/JPEG vector & raster rendering.
    - `04-zero-alloc`: `Span<T>` kernel profiling + telemetry.
    - `05-full-stack`: `Glacier.Scrape 2.0.0` (`ContentExtractor` + `HtmlToMarkdownConverter`) + `Glacier.Polaris` + `Glacier.Sql 2.0.0` + `Glacier.Sci` + `Glacier.Plot 2.0.0` + `Glacier.Vision 2.0.0` (`Sobel` + WebP/PNG).
    - `06-reactive-widgets`: Interactive `Slider`, `Dropdown`, `Toggle`, `TextInput` driving parameterized `Glacier.Sql 2.0.0` queries and live `Glacier.Plot 2.0.0` charts via Reactive DAG cascade.
    - `07-ml-onnx-pipeline`: `Glacier.ML 2.0.0` (`FastGradientBoostedClassifier` + `TreeShapExplainer`) + `Glacier.Onnx 2.0.0` (`GraphSession` + `ExecutionWorkspace`) + `Glacier.Plot 2.0.0` feature importance visualization.
  - Export and commit runnable `.glnb` workflow files under `samples/` showcasing these v2.0.0 workflows, verified by automated unit tests.

---

## 3. Verification, Benchmarks & Documentation Deliverables

1. **Tests (`tests/Glacier.Notebook.Tests`):**
   - Preserve all 26 existing tests passing and add comprehensive unit + bUnit tests covering:
     - Reactive DAG dependency extraction (C# + SQL), topological cascade on redefinition, cycle detection, and opt-in `Linear` mode.
     - Roslyn completions (member dot + lexical), Hover QuickInfo, and live inline C#/SQL diagnostics.
     - Reactive widgets (`Slider`, `Dropdown`, `Toggle`, `TextInput`) two-way state binding & reactive cascade in both Core and bUnit UI.
     - `Glacier.Graphics 2.0.0` (JPEG/WebP MIME formatting & `.ipynb`/`.glnb` round-trip), `Glacier.Plot 2.0.0` (`CandlestickPlot` / `SvgGraphicsCanvas`), `Glacier.Sql 2.0.0` (CTEs, windows, parameterized `@var` binding), `Glacier.Scrape 2.0.0` (`ContentExtractor` + `HtmlToMarkdownConverter`), `Glacier.Vision 2.0.0`, `Glacier.ML 2.0.0`, `Glacier.Onnx 2.0.0`, all 7 `StarterNotebooks`, and `samples/*.glnb` execution.
   - Verify `dotnet test Glacier.Notebook.slnx -c Release -p:NuGetAudit=false` (`0` warnings) AND CI filter `--filter "Category!=E2E"`.
2. **Benchmarks (`benchmarks/Glacier.Notebook.Benchmarks`):**
   - Add v2.0.0 benchmarks for Reactive DAG analysis/cascade, Roslyn IntelliSense (`GetCompletionsAsync` / `GetQuickInfoAsync` / `GetDiagnosticsAsync`), parameterized SQL 2.0.0 queries, and WebP/JPEG figure formatting.
   - Execute `--quick` in Release and record results in `BENCHMARKS.md` and `docs/benchmarks.md`.
3. **Documentation:**
   - Update `README.md`, `CHANGELOG.md`, `docs/V2_UPGRADE_PLAN.md`, `BENCHMARKS.md` & `docs/benchmarks.md`, `ARCHITECTURE.md` & `docs/architecture.md`, `USAGE.md` & `docs/manual.md`, `docs/tutorials/01_getting_started.md`, and `docs/reference/api_surface.md`.
4. **Security & Local Git Hygiene:**
   - Run `python ..\scripts\security_check.py .` (exit `0`), commit locally on `feat/v2-major-upgrade` (no push), and ping `@verifier [ready] Glacier.Notebook`.
