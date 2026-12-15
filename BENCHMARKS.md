# Glacier Notebook Benchmarks (v2.0.0)

All measurements below were captured on Windows 11 x64 (`.NET 10` Release configuration) via `Glacier.Notebook.Benchmarks --quick`.

## Summary Telemetry

| Operation | Mean Latency (ms/op) | Allocated Memory (B/op) | Iterations | Notes |
| :--- | ---: | ---: | ---: | :--- |
| `RoslynColdCompileAndExecute` | 30.580 ms | 690,531 B | 5 | Fresh kernel + reference binding + emit + run |
| `RoslynWarmIncrementalExecute` | 29.624 ms | 1,060,157 B | 25 | Chained script submission + pooled `MemoryStream` |
| `SqlQueryOnSessionDataFrame` (500 rows) | 3.772 ms | 167,743 B | 20 | Sync `DataFrame` + `Glacier.Sql 2.0` filter/sort + HTML table |
| `SqlCteWindowParameterized` (500 rows) | 4.935 ms | 367,864 B | 20 | `WITH` CTE + `RANK() OVER` + `@minPrice` parameter binding |
| `ReactiveDagAnalyze` (3 cells) | 0.163 ms | 24,816 B | 200 | Roslyn + `SqlLexer` DAG analysis & Kahn topological sort |
| `RoslynCompletionsAndDiagnostics` | 21.418 ms | 1,566,966 B | 20 | Speculative compilation + dot member completion + diagnostics |
| `FormatDataFrameHtml` (500 rows, top 50) | 0.100 ms | 47,624 B | 200 | Paginated HTML table + schema badges + JSON summary |
| `FormatFigureSvg` (760x380, 200 pts) | 0.205 ms | 95,704 B | 200 | `Glacier.Plot 2.0` vector render via `SvgGraphicsCanvas` |
| `FormatFigureWebp` (640x360, 200 pts) | 22.737 ms | 10,310,629 B | 20 | `Glacier.Plot 2.0` raster + lossless `WebpEncoder` |
| `RenderMarkdownDocTree` | 0.012 ms | 4,442 B | 1,000 | `Glacier.DocTree` `SpanMarkdownParser` AST to HTML |
| `SerializeGlnb` | 0.011 ms | 4,384 B | 1,000 | Source-generated `System.Text.Json` write (`v2.0`) |
| `DeserializeGlnb` | 0.023 ms | 4,945 B | 1,000 | Source-generated `System.Text.Json` read (`v2.0`) |
| `ExportIpynb` (v4.5) | 0.047 ms | 12,456 B | 1,000 | Jupyter nbformat 4.5 JSON export |
| `ImportIpynb` (v4.5) | 0.052 ms | 13,472 B | 1,000 | Jupyter nbformat 4.5 JSON import |

## Reproduce Measurements

Run the quick telemetry harness or the full `BenchmarkDotNet` suite in Release mode:

```powershell
dotnet run --project benchmarks/Glacier.Notebook.Benchmarks/Glacier.Notebook.Benchmarks.csproj -c Release -p:NuGetAudit=false -- --quick
```

To execute full `BenchmarkDotNet` statistical trials:

```powershell
dotnet run --project benchmarks/Glacier.Notebook.Benchmarks/Glacier.Notebook.Benchmarks.csproj -c Release -- --filter *
```
