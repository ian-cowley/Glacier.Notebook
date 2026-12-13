![Glacier.Notebook Banner](assets/banner.jpg)

# Glacier.Notebook

[![NuGet CI](https://github.com/ian-cowley/Glacier.Notebook/actions/workflows/publish-nuget.yml/badge.svg)](https://github.com/ian-cowley/Glacier.Notebook/actions/workflows/publish-nuget.yml)
[![NuGet Version](https://img.shields.io/nuget/v/Glacier.Notebook.Core.svg)](https://www.nuget.org/packages/Glacier.Notebook.Core/)
[![License: MIT](https://img.shields.io/badge/License-MIT-0891b2.svg)](LICENSE)
[![.NET 10+](https://img.shields.io/badge/.NET-10%2B-512bd4.svg)](https://dotnet.microsoft.com/)
[![Website](https://img.shields.io/badge/Website-glaciersoftware.dev-06b6d4.svg)](https://glaciersoftware.dev/)
[![Glacier Ecosystem](https://img.shields.io/badge/Glacier-Ecosystem-0891b2.svg)](https://github.com/ian-cowley/Glacier.Ecosystem)

`Glacier.Notebook` replaces external Python Jupyter kernels with an embedded `.NET 10` Roslyn compilation chain and a Photino.Blazor desktop IDE. You write C# cells, query live `Glacier.Polaris` tables with `Glacier.Sql`, inspect variables in a live sidebar, and plot `Glacier.Plot` figures without leaving C#.

Each cell compiles through `CSharpCompilation.CreateScriptCompilation` with pooled `MemoryStream` emits inside a collectible `AssemblyLoadContext`, while source-generated `System.Text.Json` serialization converts between native `.glnb` notebooks and Jupyter `.ipynb` (nbformat 4.5) files.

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
| **State & SQL Bridge** | `NotebookSessionState`, `SqlCellExecutor` | Automatic Variable Inspector and live SQL `SELECT` queries over session `DataFrame` variables |
| **Rich MIME Outputs** | `RichOutputFormatter`, `MarkdownCellRenderer` | Paginated HTML tables, inline SVG/PNG `Glacier.Plot` charts, `Glacier.DocTree` Markdown |
| **Desktop IDE & Interop** | `Glacier.Notebook.App`, `NotebookSerializer` | Matte Obsidian (`#0f1014`) + Glacial Cyan (`#06b6d4`) UI, 4 starter notebooks, `.glnb` <-> `.ipynb` v4.5 |

## Benchmarks

Measured on Windows 11 x64 (`.NET 10.0.16` Release) via `Glacier.Notebook.Benchmarks --quick`:

| Operation | Mean Latency | Allocated Memory | Notes |
| :--- | ---: | ---: | :--- |
| `RoslynColdCompileAndExecute` | 35.133 ms | 634,188 B | Fresh kernel + reference binding + emit + run |
| `RoslynWarmIncrementalExecute` | 33.212 ms | 967,406 B | Chained submission + pooled `MemoryStream` |
| `SqlQueryOnSessionDataFrame` (500 rows) | 3.804 ms | 162,383 B | `DataFrame` sync + `Glacier.Sql` + HTML table |
| `FormatFigureSvg` (760x380, 200 pts) | 0.235 ms | 86,791 B | `Glacier.Plot` vector render via `SvgGraphicsCanvas` |

## Go Deeper

- [Tutorial 01: Getting Started](docs/tutorials/01_getting_started.md) — launch the desktop IDE, run C# and SQL cells, and export `.glnb` / `.ipynb`
- [Usage Guide (`USAGE.md`)](USAGE.md) — task recipes for `RoslynNotebookKernel`, Polaris SQL, plots, and restarts
- [Architecture Specification (`ARCHITECTURE.md`)](ARCHITECTURE.md) — Arc42 12-section blueprint (`DMC-GLACIER-NOTEBOOK-040-001`) and [Rationale](docs/explanation/architecture_rationale.md)
- [How-To: Polaris and SQL](docs/how-to/run_polars_and_sql.md) and [How-To: `.ipynb` Import/Export](docs/how-to/import_export_ipynb.md)
- [Reference: API Surface](docs/reference/api_surface.md) and [Benchmarks (`BENCHMARKS.md`)](BENCHMARKS.md)

## Part of the Glacier Ecosystem

`Glacier.Notebook` combines five core libraries from the [Glacier Ecosystem](https://github.com/ian-cowley/Glacier.Ecosystem) into an interactive analytical workbench:

- [Glacier.Polaris](https://github.com/ian-cowley/Glacier.Polaris) — columnar `DataFrame` engine shared between C# and SQL cells
- [Glacier.Sql](https://github.com/ian-cowley/Glacier.Sql) — embedded T-SQL engine querying live session tables
- [Glacier.Plot](https://github.com/ian-cowley/Glacier.Plot) — renders inline SVG and PNG figures via `Display(fig)`
- [Glacier.DocTree](https://github.com/ian-cowley/Glacier.DocTree) — parses Markdown cells with `SpanMarkdownParser`

## Credits & Support

Created by **Ian Cowley** — **[Glacier Software](https://glaciersoftware.dev/)** · MIT License ([LICENSE](LICENSE))  
Developed with Antigravity (Google DeepMind) and Claude.

- **Website & Docs:** [glaciersoftware.dev](https://glaciersoftware.dev/)
- **All Repositories:** [github.com/ian-cowley](https://github.com/ian-cowley)
- **GitHub Sponsors:** [github.com/sponsors/ian-cowley](https://github.com/sponsors/ian-cowley)
- **Buy Me a Coffee:** [buymeacoffee.com/glaciersoftware](https://buymeacoffee.com/glaciersoftware)
