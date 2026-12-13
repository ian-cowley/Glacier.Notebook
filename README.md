![Glacier Notebook Banner](assets/banner.jpg)

# Glacier Notebook

[![NuGet CI](https://github.com/ian-cowley/Glacier.Notebook/actions/workflows/publish-nuget.yml/badge.svg)](https://github.com/ian-cowley/Glacier.Notebook/actions/workflows/publish-nuget.yml)
[![NuGet Version](https://img.shields.io/nuget/v/Glacier.Notebook.Core.svg)](https://www.nuget.org/packages/Glacier.Notebook.Core/)
[![License: MIT](https://img.shields.io/badge/License-MIT-0891b2.svg)](LICENSE)
[![.NET 10+](https://img.shields.io/badge/.NET-10%2B-512bd4.svg)](https://dotnet.microsoft.com/)

**Pure C# .NET 10 Interactive Roslyn Notebook Engine and Photino.Blazor Desktop IDE**

Glacier Notebook replaces external Python Jupyter kernels with an embedded .NET 10 Roslyn compilation chain. The engine persists C# variables across cells, executes SQL directly over `Glacier.Polaris` tables, renders `Glacier.Plot` vector figures, and imports or exports Jupyter `.ipynb` (v4.5) files.

## Key Capabilities

- **Persistent Roslyn C# Kernel:** Compiles interactive cells with `CSharpCompilation.CreateScriptCompilation`, pooled `MemoryStream` emits, and a collectible `AssemblyLoadContext` for clean restarts.
- **Automatic State and Variable Inspector:** Shares top-level C# variables and `NotebookSessionState` entries across cells while exposing live types and previews in the sidebar.
- **Native SQL Over DataFrames:** Exposes every `DataFrame` in the session to `Glacier.Sql` automatically so SQL cells query live in-memory tables.
- **Rich MIME Outputs:** Formats `Glacier.Polaris` DataFrames as paginated HTML tables with schema badges, `Glacier.Plot` figures as inline SVG or PNG, and `LinearFramebuffer` surfaces as Base64 PNG.
- **DocTree Markdown Rendering:** Parses Markdown cells via `Glacier.DocTree` (`SpanMarkdownParser`) into sanitized HTML.
- **Jupyter v4.5 Interoperability:** Serializes native `.glnb` notebooks with source-generated `System.Text.Json` and converts `.ipynb` (nbformat 4.5) notebooks in both directions.
- **Photino.Blazor Desktop IDE:** Delivers Matte Obsidian (`#0f1014`) and Glacial Cyan (`#06b6d4`) styling, Dark and Light themes, 4 starter notebooks, and a searchable Help Drawer (`?` / `F1` / `Ctrl+?`).

## Quickstart

1. Restore and build the solution in Release configuration:

```powershell
dotnet build Glacier.Notebook/Glacier.Notebook.slnx -c Release
```

2. Run all unit and `bunit` UI tests:

```powershell
dotnet test Glacier.Notebook/Glacier.Notebook.slnx -c Release
```

3. Launch the Photino.Blazor desktop application:

```powershell
dotnet run --project Glacier.Notebook/src/Glacier.Notebook.App/Glacier.Notebook.App.csproj -c Release
```

## Documentation Map

- [Architecture Specification (`ARCHITECTURE.md`)](ARCHITECTURE.md) — Arc42 12-section blueprint and C4 Mermaid diagrams (`DMC-GLACIER-NOTEBOOK-040-001`).
- [Usage Guide (`USAGE.md`)](USAGE.md) — Task recipes for C#, SQL, Polaris, Plot, and `.ipynb` workflows.
- [Benchmarks (`BENCHMARKS.md`)](BENCHMARKS.md) — Measured compilation, execution, rendering, and serialization telemetry.
- [Tutorial: Getting Started](docs/tutorials/01_getting_started.md) — Step-by-step introduction in under 10 minutes.
- [How-To: Polaris and SQL](docs/how-to/run_polars_and_sql.md) — Querying live `DataFrame` objects from SQL cells.
- [How-To: Import and Export `.ipynb`](docs/how-to/import_export_ipynb.md) — Exchanging notebooks with Jupyter tools.
- [Reference: API Surface](docs/reference/api_surface.md) — Complete public types and signatures.
- [Explanation: Architecture Rationale](docs/explanation/architecture_rationale.md) — Design choices for Roslyn scripting and collectible isolation.
