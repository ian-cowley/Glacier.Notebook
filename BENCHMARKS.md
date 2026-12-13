# Glacier Notebook Benchmarks

All measurements below were captured on Windows 11 x64 (.NET 10.0.16 Release configuration) via `Glacier.Notebook.Benchmarks --quick`.

## Summary Telemetry

| Operation | Mean Latency (ms/op) | Allocated Memory (B/op) | Iterations | Notes |
| :--- | ---: | ---: | ---: | :--- |
| `RoslynColdCompileAndExecute` | 35.133 ms | 634,188 B | 5 | Fresh kernel + reference binding + emit + run |
| `RoslynWarmIncrementalExecute` | 33.212 ms | 967,406 B | 25 | Chained script submission + pooled `MemoryStream` |
| `SqlQueryOnSessionDataFrame` (500 rows) | 3.804 ms | 162,383 B | 20 | Sync `DataFrame` + `Glacier.Sql` filter/sort + HTML table |
| `FormatDataFrameHtml` (500 rows, top 50) | 0.120 ms | 47,624 B | 200 | Paginated HTML table + schema badges + JSON summary |
| `FormatFigureSvg` (760x380, 200 pts) | 0.235 ms | 86,791 B | 200 | `Glacier.Plot` vector render via `SvgGraphicsCanvas` |
| `RenderMarkdownDocTree` | 0.008 ms | 4,442 B | 1,000 | `Glacier.DocTree` `SpanMarkdownParser` AST to HTML |
| `SerializeGlnb` | 0.010 ms | 3,864 B | 1,000 | Source-generated `System.Text.Json` write |
| `DeserializeGlnb` | 0.015 ms | 4,512 B | 1,000 | Source-generated `System.Text.Json` read |
| `ExportIpynb` (v4.5) | 0.042 ms | 9,969 B | 1,000 | Jupyter nbformat 4.5 JSON export |
| `ImportIpynb` (v4.5) | 0.029 ms | 11,520 B | 1,000 | Jupyter nbformat 4.5 JSON import |

## Reproduce Measurements

Run the quick telemetry harness or the full `BenchmarkDotNet` suite in Release mode:

```powershell
dotnet run --project Glacier.Notebook/benchmarks/Glacier.Notebook.Benchmarks/Glacier.Notebook.Benchmarks.csproj -c Release -- --quick
```

To execute full `BenchmarkDotNet` statistical trials:

```powershell
dotnet run --project Glacier.Notebook/benchmarks/Glacier.Notebook.Benchmarks/Glacier.Notebook.Benchmarks.csproj -c Release -- --filter *
```
