# Changelog

All notable changes to `Glacier.Notebook` are documented in this file.

## [2.0.0] - 2026-12-15

### Added
- **Reactive Cell Dependency DAG Execution (`CellDependencyAnalyzer`):**
  - Static and syntax-aware dependency extraction over C# cells (top-level declarations, mutations, local functions, types, `State.Set`/`State.Get`, reactive widgets) and SQL cells (`FROM`/`JOIN` tables excluding CTE aliases, plus `@param`/`$param` bound parameters).
  - Kahn topological sorting with deterministic tie-breaking, automatic transitive downstream cascade (`RoslynNotebookKernel.RunCellReactiveAsync`), out-of-order reactive resolution (`ExecuteDocumentAsync`), and explicit `DAG0001` circular dependency diagnostics.
  - Opt-in classic sequential execution via `NotebookExecutionMode.Linear` and toolbar toggle (`toolbar-exec-mode`).
- **Roslyn IntelliSense, Hover QuickInfo & Live Inline Diagnostics (`RoslynLanguageService`):**
  - Pure `Microsoft.CodeAnalysis.CSharp` semantic compilation over cumulative prior and upstream dependency cells without emitting IL during editing.
  - Lexical and dot-member completions (`GetCompletionsAsync` / `Ctrl+Space` / `.`), Hover QuickInfo tooltips (`GetQuickInfoAsync` / `Ctrl+I`), and live inline C# & `Glacier.Sql` syntax diagnostics (`GetDiagnosticsAsync`).
- **Two-Way Reactive UI Widgets (`NotebookHostGlobals`, `NotebookWidgetModels`):**
  - Added `Slider`, `Dropdown`, `Toggle`, and `TextInput` helpers bound directly to `NotebookSessionState`, emitted via `application/vnd.glacier.widget+json`, rendered as interactive HTML controls in `NotebookCellCard.razor`, and automatically cascading downstream C#, SQL, and Plot cells on user edits (`UpdateWidgetValueAsync`).
- **Ecosystem v2.0.0 Integrations:**
  - Updated `Glacier.Graphics`, `Glacier.Plot`, `Glacier.Scrape`, `Glacier.Sql`, and `Glacier.Vision` to `2.0.0`, and integrated `Glacier.ML 2.0.0` and `Glacier.Onnx 2.0.0`.
  - Added `image/jpeg;base64` and `image/webp;base64` MIME rendering and `.ipynb`/`.glnb` round-trip support (`PlotOutputFormat`, `FormatFramebufferAsJpeg`, `FormatFramebufferAsWebp`), Readability/Markdown formatting (`ExtractedContent`, `MarkdownDocumentResult`, `DisplayMarkdown`), Vision `ImageBuffer<Rgb24>` / `ImageBuffer<Gray8>` formatting, and automatic `@parameter` SQL binding from `NotebookSessionState` (`CTEs`, window functions, external file query guards).
  - Upgraded built-in starter notebooks (`01`–`07`, adding `06-reactive-widgets` and `07-ml-onnx-pipeline`) and runnable `samples/*.glnb` workflows.
- **Trimming & Native AOT Hardening:**
  - Enabled `<EnableTrimAnalyzer>true</EnableTrimAnalyzer>` and `<EnableAotAnalyzer>true</EnableAotAnalyzer>` on `Glacier.Notebook.Core` (`Version=2.0.0`), keeping Roslyn dynamic emit/load cleanly scoped with `0` warnings under `TreatWarningsAsErrors=true`.

### Compatibility
- 100% backward compatible with `v1.0.0` public APIs across `Glacier.Notebook.Core.Models`, `Kernel`, `Rendering`, `Format`, and `Templates`.

## [1.0.0] - 2026-10-01

### Added
- Initial release with chained Roslyn script compilation, collectible `AssemblyLoadContext`, `Glacier.Polaris` + `Glacier.Sql` bridge, `Glacier.Plot` SVG/PNG rendering, `Glacier.DocTree` Markdown cells, `.glnb` / `.ipynb` v4.5 serialization, and Photino.Blazor desktop IDE.
