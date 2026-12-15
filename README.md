![Glacier.Notebook Banner](assets/banner.jpg)

# Glacier.Notebook

[![NuGet CI](https://github.com/ian-cowley/Glacier.Notebook/actions/workflows/publish-nuget.yml/badge.svg)](https://github.com/ian-cowley/Glacier.Notebook/actions/workflows/publish-nuget.yml)
[![NuGet Version](https://img.shields.io/nuget/v/Glacier.Notebook.Core.svg)](https://www.nuget.org/packages/Glacier.Notebook.Core/)
[![License: MIT](https://img.shields.io/badge/License-MIT-0891b2.svg)](LICENSE)
[![.NET 10+](https://img.shields.io/badge/.NET-10%2B-512bd4.svg)](https://dotnet.microsoft.com/)
[![Website](https://img.shields.io/badge/Website-glaciersoftware.dev-06b6d4.svg)](https://glaciersoftware.dev/)
[![Glacier Ecosystem](https://img.shields.io/badge/Glacier-Ecosystem-0891b2.svg)](https://github.com/ian-cowley/Glacier.Ecosystem)

`Glacier.Notebook` (`2.0.0`) replaces external Python Jupyter kernels with an embedded `.NET 10` Roslyn compilation chain, a reactive cell dependency DAG scheduler, Roslyn IntelliSense completions/QuickInfo/diagnostics, two-way interactive UI widgets, and a Photino.Blazor desktop IDE. Write C# cells, query live `Glacier.Polaris` tables with `Glacier.Sql 2.0`, inspect variables in a live sidebar, plot `Glacier.Plot 2.0` figures, and run `Glacier.Scrape 2.0`, `Glacier.Vision 2.0`, `Glacier.ML 2.0`, and `Glacier.Onnx 2.0` pipelines without leaving C#.

Each cell compiles through `CSharpCompilation.CreateScriptCompilation` with pooled `MemoryStream` emits inside a collectible `AssemblyLoadContext`, while source-generated `System.Text.Json` serialization converts between native `.glnb` (`1.0`/`2.0`) notebooks and Jupyter `.ipynb` (nbformat 4.5) files.

![Glacier.Notebook Overview](assets/overview.jpg)

## Quick Start

```powershell
dotnet add package Glacier.Notebook.Core
```

Build, test, and launch the Photino.Blazor desktop IDE from the repository root:

```powershell
dotnet build Glacier.Notebook.slnx -c Release
dotnet test Glacier.Notebook.slnx -c Release
dotnet run --project src/Glacier.Notebook.App/Glacier.Notebook.App.csproj -c Release
```

## Key Capabilities

| Area | Implementation | Highlights |
| :--- | :--- | :--- |
| **Roslyn C# Kernel** | `RoslynNotebookKernel`, `NotebookAssemblyLoadContext` | Persistent script submissions, pooled PE streams, clean kernel unload on restart |
| **Reactive Cell DAG** | `CellDependencyAnalyzer`, `NotebookExecutionMode` | Topological cascade on variable/widget edits, cycle detection (`DAG0001`), opt-in `Linear` mode |
| **Roslyn IntelliSense** | `RoslynLanguageService` | Lexical & dot-member completions (`Ctrl+Space`), Hover QuickInfo (`Ctrl+I`), inline C#/SQL diagnostics |
| **Interactive Widgets** | `NotebookHostGlobals`, `NotebookWidgetDefinition` | Two-way `Slider`, `Dropdown`, `Toggle`, and `TextInput` bound to session state and `@sql` params |
| **State & SQL 2.0 Bridge** | `NotebookSessionState`, `SqlCellExecutor` | CTEs, window functions, set ops, `@parameter` binding, and automatic `DataFrame` table sync |
| **Rich MIME Outputs** | `RichOutputFormatter`, `MarkdownCellRenderer` | Paginated HTML tables, SVG/PNG/JPEG/WebP `Glacier.Plot 2.0` & `Graphics 2.0`, `DocTree` Markdown |
| **Desktop IDE & Interop** | `Glacier.Notebook.App`, `NotebookSerializer` | Matte Obsidian (`#0f1014`) + Glacial Cyan (`#06b6d4`) UI, 7 starter notebooks, `.glnb` <-> `.ipynb` v4.5 |

## Benchmarks

Measured on Windows 11 x64 (`.NET 10` Release) via `Glacier.Notebook.Benchmarks --quick`:

| Operation | Mean Latency | Allocated Memory | Notes |
| :--- | ---: | ---: | :--- |
| `RoslynColdCompileAndExecute` | 30.580 ms | 690,531 B | Fresh kernel + reference binding + emit + run |
| `RoslynWarmIncrementalExecute` | 29.624 ms | 1,060,157 B | Chained submission + pooled `MemoryStream` |
| `SqlQueryOnSessionDataFrame` (500 rows) | 3.772 ms | 167,743 B | `DataFrame` sync + `Glacier.Sql 2.0` + HTML table |
| `SqlCteWindowParameterized` (500 rows) | 4.935 ms | 367,864 B | `WITH` CTE + `RANK() OVER` + `@minPrice` binding |
| `ReactiveDagAnalyze` (3 cells) | 0.163 ms | 24,816 B | Roslyn + `SqlLexer` DAG analysis & Kahn sort |
| `RoslynCompletionsAndDiagnostics` | 21.418 ms | 1,566,966 B | Speculative compilation + dot completion + diagnostics |
| `FormatFigureSvg` (760x380, 200 pts) | 0.205 ms | 95,704 B | `Glacier.Plot 2.0` vector render via `SvgGraphicsCanvas` |

## Go Deeper

- [Tutorial 01: Getting Started](docs/tutorials/01_getting_started.md) — launch the desktop IDE, explore Reactive DAG & IntelliSense, and export `.glnb` / `.ipynb`
- [Usage Guide (`USAGE.md`)](USAGE.md) & [Manual (`docs/manual.md`)](docs/manual.md) — task recipes for `RoslynNotebookKernel`, Reactive DAG, widgets, SQL 2.0, plots, and restarts
- [Architecture Specification (`ARCHITECTURE.md`)](ARCHITECTURE.md) & [docs/architecture.md](docs/architecture.md) — Arc42 12-section blueprint (`DMC-GLACIER-NOTEBOOK-040-001`) and [Rationale](docs/explanation/architecture_rationale.md)
- [How-To: Polaris and SQL](docs/how-to/run_polars_and_sql.md) and [How-To: `.ipynb` Import/Export](docs/how-to/import_export_ipynb.md)
- [Reference: API Surface](docs/reference/api_surface.md), [Benchmarks (`BENCHMARKS.md`)](BENCHMARKS.md), and [Changelog (`CHANGELOG.md`)](CHANGELOG.md)

## Part of the Glacier Ecosystem

`Glacier.Notebook` combines the core libraries of the [Glacier Ecosystem](https://github.com/ian-cowley/Glacier.Ecosystem) into an interactive analytical workbench:

- [Glacier.Polaris](https://github.com/ian-cowley/Glacier.Polaris) — columnar `DataFrame` engine shared between C# and SQL cells
- [Glacier.Sql](https://github.com/ian-cowley/Glacier.Sql) (`2.0.0`) — embedded T-SQL engine with CTEs, window functions, and `@parameter` binding
- [Glacier.Plot](https://github.com/ian-cowley/Glacier.Plot) (`2.0.0`) & [Glacier.Graphics](https://github.com/ian-cowley/Glacier.Graphics) (`2.0.0`) — SVG, PNG, JPEG, and WebP figures
- [Glacier.DocTree](https://github.com/ian-cowley/Glacier.DocTree) — parses Markdown cells with `SpanMarkdownParser`
- [Glacier.Scrape](https://github.com/ian-cowley/Glacier.Scrape) (`2.0.0`), [Glacier.Vision](https://github.com/ian-cowley/Glacier.Vision) (`2.0.0`), [Glacier.ML](https://github.com/ian-cowley/Glacier.ML) (`2.0.0`), and [Glacier.Onnx](https://github.com/ian-cowley/Glacier.Onnx) (`2.0.0`)

## Credits & Support

Created by **Ian Cowley** — **[Glacier Software](https://glaciersoftware.dev/)** · MIT License ([LICENSE](LICENSE))  
Developed with Antigravity (Google DeepMind) and Claude.

- **Website & Docs:** [glaciersoftware.dev](https://glaciersoftware.dev/)
- **All Repositories:** [github.com/ian-cowley](https://github.com/ian-cowley)
- **GitHub Sponsors:** [github.com/sponsors/ian-cowley](https://github.com/sponsors/ian-cowley)
- **Buy Me a Coffee:** [buymeacoffee.com/glaciersoftware](https://buymeacoffee.com/glaciersoftware)
