# Architecture Specification: Glacier.Notebook
**DMC:** DMC-GLACIER-NOTEBOOK-040-001  
**Standard:** Arc42 Version 8.2

> Mirror of [ARCHITECTURE.md](../ARCHITECTURE.md).

## 1. Introduction and Goals

Glacier Notebook 2.0 provides a pure C# .NET 10 interactive Roslyn notebook engine and Photino.Blazor desktop IDE. It compiles C# cells incrementally, schedules reactive dependency DAG cascades across C# and `Glacier.Sql 2.0` cells, surfaces Roslyn completions/QuickInfo/diagnostics, binds two-way interactive UI widgets, and integrates `Glacier.Polaris`, `Glacier.Plot 2.0`, `Glacier.Graphics 2.0`, `Glacier.DocTree`, `Glacier.Scrape 2.0`, `Glacier.Vision 2.0`, `Glacier.ML 2.0`, and `Glacier.Onnx 2.0` with `.ipynb` (v4.5) interoperability.

| Priority | Quality Goal | Architectural Mechanism |
| :--- | :--- | :--- |
| 1 | Clean Session Isolation | Collectible `AssemblyLoadContext` unloads compiled cells on kernel restart. |
| 2 | Multi-Cell State Continuity | `CSharpCompilation.CreateScriptCompilation` chains submissions and mirrors variables to `NotebookSessionState`. |
| 3 | Reactive DAG Determinism | `CellDependencyAnalyzer` executes cells in Kahn topological order with `DAG0001` cycle detection and opt-in `Linear` mode. |
| 4 | Zero-Bloat Compatibility | Source-generated `System.Text.Json` handles `.glnb` (`1.0`/`2.0`) and Jupyter `.ipynb` (v4.5) without reflection. |

## 2. Architecture Constraints

- **Runtime and Language:** Pure C# .NET 10 with `<Nullable>enable</Nullable>`, `<AllowUnsafeBlocks>true</AllowUnsafeBlocks>`, `<TreatWarningsAsErrors>true</TreatWarningsAsErrors>`, and `<EnableTrimAnalyzer>true</EnableTrimAnalyzer>` + `<EnableAotAnalyzer>true</EnableAotAnalyzer>` on `Glacier.Notebook.Core` (with Roslyn dynamic script emit/load/capture cleanly scoped to the `RoslynNotebookKernel` boundary).
- **Package Policy:** Central Package Management (`ManagePackageVersionsCentrally=true`) using approved packages.
- **Desktop Security Boundary:** Zero JS `eval`, strict 4-variable hex allowlist in `NotebookThemeService`, and HTML-encoded Markdown and table outputs.
- **Target Platforms:** Windows 11 x64, Linux Ubuntu 24.04 x64, and macOS ARM64.

## 3. Solution Strategy

- **Chained Roslyn Script Compilation:** `RoslynNotebookKernel` compiles each C# cell via `CSharpCompilation.CreateScriptCompilation` against the previous compilation so top-level variables, records, and functions persist naturally.
- **Reactive DAG Scheduler (`CellDependencyAnalyzer`):** Extracts C# symbol definitions/mutations/references and SQL `FROM`/`JOIN`/`@param` references into a directed acyclic graph with Kahn topological sorting, `DAG0001` cycle detection, automatic downstream cascade, and opt-in `Linear` execution mode.
- **Roslyn IntelliSense (`RoslynLanguageService`):** Speculatively compiles cumulative prior/upstream cells using `Microsoft.CodeAnalysis.CSharp` to return lexical/dot completions, Hover QuickInfo tooltips, and inline C#/SQL diagnostics without emitting IL.
- **Two-Way Reactive Widgets (`NotebookWidgetModels`):** `Slider`, `Dropdown`, `Toggle`, and `TextInput` helpers bind directly to `NotebookSessionState`, emit `application/vnd.glacier.widget+json`, and trigger topological cascades when adjusted in the UI.
- **Automatic SQL 2.0 Catalog & Parameter Bridge:** `SqlCellExecutor` syncs active `DataFrame` variables and scalar parameters (`@name`/`$name`) into `Glacier.Sql 2.0` (`CTEs`, window functions, external file query guards) before executing SQL statements.
- **Source-Generated Serialization:** `NotebookJsonContext` and `NotebookWidgetJsonContext` generate serialization metadata at compile time for `.glnb` (`1.0`/`2.0`) and Jupyter `.ipynb` v4.5 payloads (including JPEG, WebP, SVG, PNG, HTML, and widget MIME types).
