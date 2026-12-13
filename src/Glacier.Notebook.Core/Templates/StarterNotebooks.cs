using System;
using System.Collections.Generic;
using Glacier.Notebook.Core.Models;

namespace Glacier.Notebook.Core.Templates;

/// <summary>
/// Metadata descriptor for a built-in starter notebook template.
/// </summary>
public sealed record StarterNotebookInfo(
    string Id,
    string Title,
    string Description,
    Func<NotebookDocument> Factory);

/// <summary>
/// Provides five built-in runnable starter notebooks covering Roslyn C# state,
/// Glacier.Polaris + Glacier.Sql analytics, Glacier.Plot visualization, zero-allocation profiling,
/// and the full cross-suite scientific stack (Sci + Vision + Scrape + Polaris + Plot).
/// </summary>
public static class StarterNotebooks
{
    public static IReadOnlyList<StarterNotebookInfo> All { get; } =
    [
        new StarterNotebookInfo(
            Id: "01-quickstart",
            Title: "01. Quickstart: C# Cells & Variables",
            Description: "Persistent top-level C# variables, Console.Out capture, Display(), and Session State.",
            Factory: CreateQuickstart),
        new StarterNotebookInfo(
            Id: "02-polars-sql",
            Title: "02. DataFrames with Glacier.Polaris & SQL",
            Description: "Build columnar Polaris DataFrames in C# and query them seamlessly in SQL cells.",
            Factory: CreatePolarisAndSql),
        new StarterNotebookInfo(
            Id: "03-glacier-plot",
            Title: "03. High-Speed Charts with Glacier.Plot",
            Description: "Render crisp vector SVG line and scatter figures directly inside notebook cells.",
            Factory: CreateGlacierPlot),
        new StarterNotebookInfo(
            Id: "04-zero-alloc",
            Title: "04. Performance & Zero-Allocation Profiling",
            Description: "Measure exact Stopwatch timings and thread GC allocations across Span<double> kernels.",
            Factory: CreatePerformanceProfiling),
        new StarterNotebookInfo(
            Id: "05-full-stack",
            Title: "05. Full Glacier Scientific Stack: Sci + Vision + Scrape + Polaris + Plot",
            Description: "Scrape HTML5 catalogs, query with Polaris/SQL, compute FFT spectra in Sci, and detect edges in Vision.",
            Factory: CreateFullScientificStack)
    ];

    public static NotebookDocument CreateById(string id)
    {
        foreach (StarterNotebookInfo info in All)
        {
            if (string.Equals(info.Id, id, StringComparison.OrdinalIgnoreCase))
                return info.Factory();
        }
        return CreateQuickstart();
    }

    public static NotebookDocument CreateQuickstart()
    {
        return new NotebookDocument
        {
            Title = "01. Quickstart: C# Cells & Variables",
            Cells =
            [
                new NotebookCell
                {
                    Kind = CellKind.Markdown,
                    Source = "# Glacier Notebook Quickstart\n\nWelcome to **Glacier Notebook**, a pure C# .NET 10 interactive environment.\n\n- Press `Shift+Enter` to run a cell and advance.\n- Variables declared at top level persist automatically across cells."
                },
                new NotebookCell
                {
                    Kind = CellKind.CSharp,
                    Source = "var project = \"Glacier Notebook\";\nint majorVersion = 10;\ndouble[] latenciesMs = [1.4, 1.1, 0.9, 1.3];\nState.Set(\"sessionTag\", \"roslyn-aot-ready\");\nConsole.WriteLine($\"Initialized {project} on .NET {majorVersion}\");"
                },
                new NotebookCell
                {
                    Kind = CellKind.CSharp,
                    Source = "double avgLatency = latenciesMs.Average();\nDisplay(new Dictionary<string, object>\n{\n    [\"Project\"] = project,\n    [\"SessionTag\"] = State.Get<string>(\"sessionTag\"),\n    [\"AvgLatencyMs\"] = Math.Round(avgLatency, 3)\n}, title: \"Session Summary\");\navgLatency"
                }
            ]
        };
    }

    public static NotebookDocument CreatePolarisAndSql()
    {
        return new NotebookDocument
        {
            Title = "02. DataFrames with Glacier.Polaris & SQL",
            Cells =
            [
                new NotebookCell
                {
                    Kind = CellKind.Markdown,
                    Source = "# Columnar Analytics with Glacier.Polaris & SQL\n\nAny `DataFrame` variable created in a C# cell is automatically registered as a SQL table in the notebook catalog."
                },
                new NotebookCell
                {
                    Kind = CellKind.CSharp,
                    Source = "var trades = new DataFrame(new ISeries[]\n{\n    new Int32Series(\"id\", new[] { 1, 2, 3, 4, 5 }),\n    new Utf8StringSeries(\"symbol\", new[] { \"BTC\", \"ETH\", \"BTC\", \"SOL\", \"ETH\" }),\n    new Float64Series(\"notional\", new[] { 42500.0, 18200.5, 61000.0, 9400.25, 22500.0 }),\n    new BooleanSeries(\"maker\", new[] { true, true, false, true, true })\n});\nDisplay(trades, title: \"Trades DataFrame\");"
                },
                new NotebookCell
                {
                    Kind = CellKind.Sql,
                    Source = "SELECT id, symbol, notional\nFROM trades\nWHERE notional >= 20000.0\nORDER BY notional DESC;"
                }
            ]
        };
    }

    public static NotebookDocument CreateGlacierPlot()
    {
        return new NotebookDocument
        {
            Title = "03. High-Speed Charts with Glacier.Plot",
            Cells =
            [
                new NotebookCell
                {
                    Kind = CellKind.Markdown,
                    Source = "# Vector Visualization with Glacier.Plot\n\nCall `Display(figure)` to render crisp inline SVG charts powered by `Glacier.Graphics`."
                },
                new NotebookCell
                {
                    Kind = CellKind.CSharp,
                    Source = "int n = 120;\nvar xs = new float[n];\nvar ys = new float[n];\nvar cosYs = new float[n];\nfor (int i = 0; i < n; i++)\n{\n    xs[i] = i * 0.1f;\n    ys[i] = MathF.Sin(xs[i]) * MathF.Exp(-xs[i] * 0.08f);\n    cosYs[i] = MathF.Cos(xs[i]) * 0.7f;\n}\n\nvar fig = new Figure\n{\n    Title = \"Damped Harmonic Oscillation\",\n    Theme = PlotTheme.Dark\n};\nfig.XAxis.Label = \"Time (s)\";\nfig.YAxis.Label = \"Amplitude\";\nfig.PlotLine(xs, ys, label: \"Sin Damped\", color: Colors.Cyan);\nfig.PlotLine(xs, cosYs, label: \"Cos Ref\", color: Colors.Emerald);\nDisplay(fig, title: \"Oscillation Telemetry\");"
                }
            ]
        };
    }

    public static NotebookDocument CreatePerformanceProfiling()
    {
        return new NotebookDocument
        {
            Title = "04. Performance & Zero-Allocation Profiling",
            Cells =
            [
                new NotebookCell
                {
                    Kind = CellKind.Markdown,
                    Source = "# Zero-Allocation Profiling\n\nEvery cell execution records wall-clock `Stopwatch` duration and `GC.GetAllocatedBytesForCurrentThread()` telemetry."
                },
                new NotebookCell
                {
                    Kind = CellKind.CSharp,
                    Source = "static double SumSpan(ReadOnlySpan<double> values)\n{\n    double total = 0;\n    for (int i = 0; i < values.Length; i++)\n        total += values[i];\n    return total;\n}\n\nvar buffer = Enumerable.Range(1, 10_000).Select(i => (double)i).ToArray();\nSumSpan(buffer); // JIT warmup\n\nlong allocBefore = GC.GetAllocatedBytesForCurrentThread();\nvar sw = Stopwatch.StartNew();\ndouble sum = SumSpan(buffer);\nsw.Stop();\nlong allocDelta = GC.GetAllocatedBytesForCurrentThread() - allocBefore;\n\nConsole.WriteLine($\"Sum={sum:N0}, Elapsed={sw.Elapsed.TotalMicroseconds:F1} us, KernelAlloc={allocDelta} B\");\nallocDelta"
                }
            ]
        };
    }

    public static NotebookDocument CreateFullScientificStack()
    {
        return new NotebookDocument
        {
            Title = "05. Full Glacier Scientific Stack: Sci + Vision + Scrape + Polaris + Plot",
            Cells =
            [
                new NotebookCell
                {
                    Kind = CellKind.Markdown,
                    Source = "# Full Glacier Scientific Stack\n\nExecute **Glacier.Scrape**, **Glacier.Polaris**, **Glacier.Sql**, **Glacier.Sci**, **Glacier.Plot**, and **Glacier.Vision** together inside one pure C# .NET 10 notebook."
                },
                new NotebookCell
                {
                    Kind = CellKind.CSharp,
                    Source = "var page = SampleHtmlCatalog.Pages[0];\nvar doc = CompactHtmlDocument.Parse(page.Html);\nvar cards = doc.QuerySelectorAll(\"article.product-card\");\n\nvar skus = new List<string>();\nvar names = new List<string>();\nvar prices = new List<double>();\nvar inStock = new List<bool>();\nforeach (var card in cards)\n{\n    skus.Add(card.GetAttribute(\"data-sku\") ?? string.Empty);\n    names.Add(card.QuerySelector(\"h2.title\")?.Text ?? string.Empty);\n    string rawPrice = (card.QuerySelector(\".price\")?.Text ?? \"0\").Replace(\"$\", \"\").Trim();\n    prices.Add(double.Parse(rawPrice, System.Globalization.CultureInfo.InvariantCulture));\n    inStock.Add(card.GetAttribute(\"data-in-stock\") == \"true\");\n}\n\nvar catalog = new DataFrame(new ISeries[]\n{\n    new Utf8StringSeries(\"sku\", skus.ToArray()),\n    new Utf8StringSeries(\"product\", names.ToArray()),\n    new Float64Series(\"price\", prices.ToArray()),\n    new BooleanSeries(\"in_stock\", inStock.ToArray())\n});\nDisplay(catalog, title: \"Scraped Catalog (Glacier.Scrape + Polaris)\");"
                },
                new NotebookCell
                {
                    Kind = CellKind.Sql,
                    Source = "SELECT sku, product, price\nFROM catalog\nWHERE in_stock = true AND price >= 100.0\nORDER BY price DESC;"
                },
                new NotebookCell
                {
                    Kind = CellKind.CSharp,
                    Source = "double[] priceArr = prices.ToArray();\ndouble meanPrice = DescriptiveStats.Mean(priceArr);\ndouble stdPrice = DescriptiveStats.StdDev(priceArr);\n\nint n = 128;\nvar sig = new double[n];\nvar win = new double[n];\nvar freqs = new double[SpectralAnalysis.GetBinCount(n)];\nvar psd = new double[freqs.Length];\nfor (int i = 0; i < n; i++)\n    sig[i] = Math.Sin(2.0 * Math.PI * 12.0 * i / n) + 0.5 * Math.Cos(2.0 * Math.PI * 28.0 * i / n);\nWindowFunctions.Hann(win);\nint bins = SpectralAnalysis.Periodogram(sig, sampleRateHz: 128.0, win, freqs, psd);\n\nvar xs = freqs.Take(bins).Select(f => (float)f).ToArray();\nvar ys = psd.Take(bins).Select(p => (float)p).ToArray();\nvar spectrumFig = new Figure\n{\n    Title = $\"Sci Periodogram (Mean=${meanPrice:F2}, SD=${stdPrice:F2})\",\n    Theme = PlotTheme.Dark\n};\nspectrumFig.XAxis.Label = \"Frequency (Hz)\";\nspectrumFig.YAxis.Label = \"PSD\";\nspectrumFig.PlotLine(xs, ys, label: \"Hann PSD\", color: Colors.Cyan);\nDisplay(spectrumFig, title: \"Glacier.Sci + Glacier.Plot Spectrum\");"
                },
                new NotebookCell
                {
                    Kind = CellKind.CSharp,
                    Source = "int imgW = 160, imgH = 120;\nusing (var rgb = ProceduralPatterns.CreateGeometricShapes(imgW, imgH))\nusing (var gray = new ImageBuffer<Gray8>(imgW, imgH))\nusing (var edges = new ImageBuffer<Gray8>(imgW, imgH))\n{\n    ColorConverter.Rgb24ToGray8(rgb.AsReadOnlyView(), gray.AsView());\n    EdgeDetectors.Sobel(gray.AsReadOnlyView(), edges.AsView());\n    byte[] edgePng = ImageCodecBridge.EncodePng(edges.AsReadOnlyView());\n    using (var edgeFb = Glacier.Graphics.Codecs.Png.PngDecoder.Decode(edgePng))\n    {\n        Display(edgeFb, title: \"Glacier.Vision Sobel Edge Map\");\n    }\n}\n$\"StackOK:mean={meanPrice:F2}:bins={bins}:edges={imgW}x{imgH}\""
                }
            ]
        };
    }
}
