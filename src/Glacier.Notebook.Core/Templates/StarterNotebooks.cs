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
/// Provides seven built-in runnable starter notebooks covering Roslyn C# state,
/// Glacier.Polaris + Glacier.Sql 2.0 CTEs/windows, Glacier.Plot 2.0 visualization,
/// zero-allocation profiling, reactive two-way widgets, the cross-suite scientific stack,
/// and Glacier.ML 2.0 + Glacier.Onnx 2.0 pipelines.
/// </summary>
public static class StarterNotebooks
{
    public static IReadOnlyList<StarterNotebookInfo> All { get; } =
    [
        new StarterNotebookInfo(
            Id: "01-quickstart",
            Title: "01. Quickstart: C# Cells & Variables",
            Description: "Persistent top-level C# variables, Console.Out capture, Display(), DisplayMarkdown(), and Session State.",
            Factory: CreateQuickstart),
        new StarterNotebookInfo(
            Id: "02-polars-sql",
            Title: "02. DataFrames with Glacier.Polaris & SQL 2.0",
            Description: "Build columnar Polaris DataFrames in C# and query them with CTEs, window functions, and bound parameters.",
            Factory: CreatePolarisAndSql),
        new StarterNotebookInfo(
            Id: "03-glacier-plot",
            Title: "03. Charts & Financial Plots with Glacier.Plot 2.0",
            Description: "Render vector SVG line plots, Candlestick OHLC charts, and WebP/JPEG outputs via Glacier.Graphics 2.0.",
            Factory: CreateGlacierPlot),
        new StarterNotebookInfo(
            Id: "04-zero-alloc",
            Title: "04. Performance & Zero-Allocation Profiling",
            Description: "Measure exact Stopwatch timings and thread GC allocations across Span<double> kernels.",
            Factory: CreatePerformanceProfiling),
        new StarterNotebookInfo(
            Id: "05-full-stack",
            Title: "05. Full Glacier Scientific Stack: Scrape + Polaris + Sql + Sci + Plot + Vision",
            Description: "Extract Markdown with Scrape 2.0, query with Sql 2.0, compute FFT spectra in Sci, and run Sobel edge detection in Vision 2.0.",
            Factory: CreateFullScientificStack),
        new StarterNotebookInfo(
            Id: "06-reactive-widgets",
            Title: "06. Reactive DAG & Interactive Widgets",
            Description: "Two-way Slider, Dropdown, Toggle, and TextInput controls cascading across C#, SQL, and Plot cells.",
            Factory: CreateReactiveWidgets),
        new StarterNotebookInfo(
            Id: "07-ml-onnx-pipeline",
            Title: "07. Glacier.ML 2.0 & Glacier.Onnx 2.0 Pipeline",
            Description: "Train FastGradientBoostedClassifier, inspect TreeSHAP attributions, and run zero-allocation GraphSession inference.",
            Factory: CreateMlAndOnnxPipeline)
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
            ExecutionMode = NotebookExecutionMode.ReactiveDag,
            Cells =
            [
                new NotebookCell
                {
                    Kind = CellKind.Markdown,
                    Source = "# Glacier Notebook Quickstart\n\nWelcome to **Glacier Notebook 2.0**, a pure C# .NET 10 interactive workbench.\n\n- Press `Shift+Enter` to run a cell and advance.\n- Variables declared at top level persist automatically across cells and drive reactive downstream cells."
                },
                new NotebookCell
                {
                    Kind = CellKind.CSharp,
                    Source = "var project = \"Glacier Notebook\";\nint majorVersion = 10;\ndouble[] latenciesMs = [1.4, 1.1, 0.9, 1.3];\nState.Set(\"sessionTag\", \"roslyn-v2-reactive\");\nConsole.WriteLine($\"Initialized {project} on .NET {majorVersion}\");"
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
            Title = "02. DataFrames with Glacier.Polaris & SQL 2.0",
            ExecutionMode = NotebookExecutionMode.ReactiveDag,
            Cells =
            [
                new NotebookCell
                {
                    Kind = CellKind.Markdown,
                    Source = "# Columnar Analytics with Glacier.Polaris & Glacier.Sql 2.0\n\nAny `DataFrame` variable in C# is registered automatically as a SQL table, while scalar variables bind as `@name` SQL parameters."
                },
                new NotebookCell
                {
                    Kind = CellKind.CSharp,
                    Source = "double minNotional = 15000.0;\nvar trades = new DataFrame(new ISeries[]\n{\n    new Int32Series(\"id\", new[] { 1, 2, 3, 4, 5 }),\n    new Utf8StringSeries(\"symbol\", new[] { \"BTC\", \"ETH\", \"BTC\", \"SOL\", \"ETH\" }),\n    new Float64Series(\"notional\", new[] { 42500.0, 18200.5, 61000.0, 9400.25, 22500.0 }),\n    new BooleanSeries(\"maker\", new[] { true, true, false, true, true })\n});\nDisplay(trades, title: \"Trades DataFrame\");"
                },
                new NotebookCell
                {
                    Kind = CellKind.Sql,
                    Source = "WITH filtered AS (\n    SELECT id, symbol, notional\n    FROM trades\n    WHERE notional >= @minNotional\n)\nSELECT symbol,\n       notional,\n       RANK() OVER (ORDER BY notional DESC) AS rank_order\nFROM filtered\nORDER BY notional DESC;"
                }
            ]
        };
    }

    public static NotebookDocument CreateGlacierPlot()
    {
        return new NotebookDocument
        {
            Title = "03. Charts & Financial Plots with Glacier.Plot 2.0",
            ExecutionMode = NotebookExecutionMode.ReactiveDag,
            Cells =
            [
                new NotebookCell
                {
                    Kind = CellKind.Markdown,
                    Source = "# Vector & Financial Visualization with Glacier.Plot 2.0\n\nRender inline SVG charts powered by `Glacier.Graphics.Svg.SvgGraphicsCanvas`, financial `CandlestickPlot` series, and lossless WebP or JPEG frames."
                },
                new NotebookCell
                {
                    Kind = CellKind.CSharp,
                    Source = "int n = 120;\nvar xs = new float[n];\nvar ys = new float[n];\nvar cosYs = new float[n];\nfor (int i = 0; i < n; i++)\n{\n    xs[i] = i * 0.1f;\n    ys[i] = MathF.Sin(xs[i]) * MathF.Exp(-xs[i] * 0.08f);\n    cosYs[i] = MathF.Cos(xs[i]) * 0.7f;\n}\n\nvar fig = new Figure\n{\n    Title = \"Damped Harmonic Oscillation\",\n    Theme = PlotTheme.Dark\n};\nfig.XAxis.Label = \"Time (s)\";\nfig.YAxis.Label = \"Amplitude\";\nfig.PlotLine(xs, ys, label: \"Sin Damped\", color: Colors.Cyan);\nfig.PlotLine(xs, cosYs, label: \"Cos Ref\", color: Colors.Emerald);\nDisplay(fig, title: \"Oscillation Telemetry (SVG)\");"
                },
                new NotebookCell
                {
                    Kind = CellKind.CSharp,
                    Source = "OhlcBar[] candles =\n[\n    new(1f, 100f, 106f, 98f, 104f),\n    new(2f, 104f, 108f, 101f, 102f),\n    new(3f, 102f, 110f, 101f, 109f),\n    new(4f, 109f, 114f, 107f, 112f),\n    new(5f, 112f, 115f, 108f, 110f)\n];\nvar ohlcFig = new Figure { Title = \"Glacier.Plot 2.0 Candlestick Series\", Theme = PlotTheme.Dark };\nohlcFig.XAxis.Label = \"Session\";\nohlcFig.YAxis.Label = \"Price\";\nohlcFig.PlotCandlestick(candles, label: \"OHLC\");\nDisplay(RichOutputFormatter.FormatFigure(ohlcFig, PlotOutputFormat.Webp, width: 640, height: 300), title: \"Candlestick (WebP)\");"
                }
            ]
        };
    }

    public static NotebookDocument CreatePerformanceProfiling()
    {
        return new NotebookDocument
        {
            Title = "04. Performance & Zero-Allocation Profiling",
            ExecutionMode = NotebookExecutionMode.ReactiveDag,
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
            Title = "05. Full Glacier Scientific Stack: Scrape + Polaris + Sql + Sci + Plot + Vision",
            ExecutionMode = NotebookExecutionMode.ReactiveDag,
            Cells =
            [
                new NotebookCell
                {
                    Kind = CellKind.Markdown,
                    Source = "# Full Glacier Scientific Stack (v2.0.0)\n\nExecute **Glacier.Scrape 2.0**, **Glacier.Polaris**, **Glacier.Sql 2.0**, **Glacier.Sci**, **Glacier.Plot 2.0**, and **Glacier.Vision 2.0** together inside one pure C# .NET 10 notebook."
                },
                new NotebookCell
                {
                    Kind = CellKind.CSharp,
                    Source = "var page = SampleHtmlCatalog.Pages[0];\nvar doc = CompactHtmlDocument.Parse(page.Html);\nvar extracted = ContentExtractor.ExtractMainContent(doc);\nvar mdResult = HtmlToMarkdownConverter.ConvertWithMetadata(doc);\nDisplay(mdResult, title: \"Glacier.Scrape 2.0 Markdown Extraction\");\n\nvar cards = doc.QuerySelectorAll(\"article.product-card\");\nvar skus = new List<string>();\nvar names = new List<string>();\nvar prices = new List<double>();\nvar inStock = new List<bool>();\nforeach (var card in cards)\n{\n    skus.Add(card.GetAttribute(\"data-sku\") ?? string.Empty);\n    names.Add(card.QuerySelector(\"h2.title\")?.Text ?? string.Empty);\n    string rawPrice = (card.QuerySelector(\".price\")?.Text ?? \"0\").Replace(\"$\", \"\").Trim();\n    prices.Add(double.Parse(rawPrice, System.Globalization.CultureInfo.InvariantCulture));\n    inStock.Add(card.GetAttribute(\"data-in-stock\") == \"true\");\n}\n\nvar catalog = new DataFrame(new ISeries[]\n{\n    new Utf8StringSeries(\"sku\", skus.ToArray()),\n    new Utf8StringSeries(\"product\", names.ToArray()),\n    new Float64Series(\"price\", prices.ToArray()),\n    new BooleanSeries(\"in_stock\", inStock.ToArray())\n});\nDisplay(catalog, title: \"Scraped Catalog (Glacier.Scrape + Polaris)\");"
                },
                new NotebookCell
                {
                    Kind = CellKind.Sql,
                    Source = "SELECT sku, product, price,\n       ROW_NUMBER() OVER (ORDER BY price DESC) AS price_rank\nFROM catalog\nWHERE in_stock = true AND price >= 100.0\nORDER BY price DESC;"
                },
                new NotebookCell
                {
                    Kind = CellKind.CSharp,
                    Source = "double[] priceArr = prices.ToArray();\ndouble meanPrice = DescriptiveStats.Mean(priceArr);\ndouble stdPrice = DescriptiveStats.StdDev(priceArr);\n\nint n = 128;\nvar sig = new double[n];\nvar win = new double[n];\nvar freqs = new double[SpectralAnalysis.GetBinCount(n)];\nvar psd = new double[freqs.Length];\nfor (int i = 0; i < n; i++)\n    sig[i] = Math.Sin(2.0 * Math.PI * 12.0 * i / n) + 0.5 * Math.Cos(2.0 * Math.PI * 28.0 * i / n);\nWindowFunctions.Hann(win);\nint bins = SpectralAnalysis.Periodogram(sig, sampleRateHz: 128.0, win, freqs, psd);\n\nvar xs = freqs.Take(bins).Select(f => (float)f).ToArray();\nvar ys = psd.Take(bins).Select(p => (float)p).ToArray();\nvar spectrumFig = new Figure\n{\n    Title = $\"Sci Periodogram (Mean=${meanPrice:F2}, SD=${stdPrice:F2})\",\n    Theme = PlotTheme.Dark\n};\nspectrumFig.XAxis.Label = \"Frequency (Hz)\";\nspectrumFig.YAxis.Label = \"PSD\";\nspectrumFig.PlotLine(xs, ys, label: \"Hann PSD\", color: Colors.Cyan);\nDisplay(spectrumFig, title: \"Glacier.Sci + Glacier.Plot Spectrum\");"
                },
                new NotebookCell
                {
                    Kind = CellKind.CSharp,
                    Source = "int imgW = 160, imgH = 120;\nusing (var rgb = ProceduralPatterns.CreateGeometricShapes(imgW, imgH))\nusing (var gray = new ImageBuffer<Gray8>(imgW, imgH))\nusing (var edges = new ImageBuffer<Gray8>(imgW, imgH))\n{\n    ColorConverter.Rgb24ToGray8(rgb.AsReadOnlyView(), gray.AsView());\n    EdgeDetectors.Sobel(gray.AsReadOnlyView(), edges.AsView());\n    Display(edges, title: \"Glacier.Vision 2.0 Sobel Edge Map\");\n}\n$\"StackOK:mean={meanPrice:F2}:bins={bins}:edges={imgW}x{imgH}:extracted={extracted.PlainText.Length}\""
                }
            ]
        };
    }

    public static NotebookDocument CreateReactiveWidgets()
    {
        return new NotebookDocument
        {
            Title = "06. Reactive DAG & Interactive Widgets",
            ExecutionMode = NotebookExecutionMode.ReactiveDag,
            Cells =
            [
                new NotebookCell
                {
                    Kind = CellKind.Markdown,
                    Source = "# Reactive DAG & Two-Way Interactive Widgets\n\nAdjusting `Slider`, `Dropdown`, `Toggle`, or `TextInput` automatically cascades updates to all dependent C#, SQL, and Plot cells."
                },
                new NotebookCell
                {
                    Kind = CellKind.CSharp,
                    Source = "double freqHz = Slider(\"freqHz\", min: 1, max: 12, step: 1, defaultValue: 3, label: \"Frequency (Hz)\");\nstring waveMode = Dropdown(\"waveMode\", [\"Sine\", \"Damped\"], defaultValue: \"Damped\", label: \"Waveform\");\nbool showReference = Toggle(\"showReference\", defaultValue: true, label: \"Show Reference Envelope\");\nstring chartTitle = TextInput(\"chartTitle\", defaultValue: \"Reactive Signal Response\", label: \"Chart Title\");"
                },
                new NotebookCell
                {
                    Kind = CellKind.CSharp,
                    Source = "int sampleCount = 96;\nvar xs = new float[sampleCount];\nvar ys = new float[sampleCount];\nvar env = new float[sampleCount];\nfor (int i = 0; i < sampleCount; i++)\n{\n    float t = i / 48f;\n    xs[i] = t;\n    float decay = waveMode == \"Damped\" ? MathF.Exp(-t * 0.9f) : 1.0f;\n    ys[i] = MathF.Sin(2f * MathF.PI * (float)freqHz * t) * decay;\n    env[i] = decay;\n}\n\nvar samples = new DataFrame(new ISeries[]\n{\n    new Float32Series(\"t\", xs),\n    new Float32Series(\"amplitude\", ys)\n});\n\nvar reactiveFig = new Figure { Title = $\"{chartTitle} ({freqHz:F0} Hz · {waveMode})\", Theme = PlotTheme.Dark };\nreactiveFig.XAxis.Label = \"Time (s)\";\nreactiveFig.YAxis.Label = \"Amplitude\";\nreactiveFig.PlotLine(xs, ys, label: waveMode, color: Colors.Cyan);\nif (showReference)\n{\n    reactiveFig.PlotLine(xs, env, label: \"Envelope\", color: Colors.Amber);\n}\nDisplay(reactiveFig, title: \"Reactive Signal Plot\");"
                },
                new NotebookCell
                {
                    Kind = CellKind.Sql,
                    Source = "SELECT COUNT(*) AS total_samples, MAX(amplitude) AS peak_amplitude\nFROM samples\nWHERE amplitude >= 0.0;"
                }
            ]
        };
    }

    public static NotebookDocument CreateMlAndOnnxPipeline()
    {
        return new NotebookDocument
        {
            Title = "07. Glacier.ML 2.0 & Glacier.Onnx 2.0 Pipeline",
            ExecutionMode = NotebookExecutionMode.ReactiveDag,
            Cells =
            [
                new NotebookCell
                {
                    Kind = CellKind.Markdown,
                    Source = "# Glacier.ML 2.0 & Glacier.Onnx 2.0 Pipeline\n\nTrain a histogram gradient-boosted classifier, compute exact `TreeShapExplainer` feature attributions, and run compiled `GraphSession` inference."
                },
                new NotebookCell
                {
                    Kind = CellKind.CSharp,
                    Source = "int rows = 64;\nint cols = 3;\nvar featuresData = new float[rows * cols];\nvar labels = new float[rows];\nfor (int r = 0; r < rows; r++)\n{\n    float x0 = (r % 8) / 7.0f;\n    float x1 = (r / 8) / 7.0f;\n    float x2 = ((r * 3) % 7) / 6.0f;\n    featuresData[r * cols + 0] = x0;\n    featuresData[r * cols + 1] = x1;\n    featuresData[r * cols + 2] = x2;\n    labels[r] = (x0 + x1 > 0.95f) ? 1f : 0f;\n}\n\nvar matrix = new FeatureMatrix(featuresData, rows, cols, [\"SignalA\", \"SignalB\", \"Noise\"]);\nvar gbdt = new FastGradientBoostedClassifier(nEstimators: 16, maxDepth: 3, numLeaves: 6, learningRate: 0.2, minChildSamples: 4);\ngbdt.Fit(matrix, labels);\n\nvar preds = new float[rows];\ngbdt.Predict(matrix, preds);\nint correct = 0;\nfor (int i = 0; i < rows; i++)\n{\n    if ((preds[i] >= 0.5f ? 1f : 0f) == labels[i]) correct++;\n}\n\nvar explainer = new TreeShapExplainer(gbdt);\nvar shap = new double[cols];\nexplainer.ExplainRow(featuresData.AsSpan(0, cols), shap);\n\nvar shapDf = new DataFrame(new ISeries[]\n{\n    new Utf8StringSeries(\"feature\", [\"SignalA\", \"SignalB\", \"Noise\"]),\n    new Float64Series(\"shap_row0\", shap),\n    new Float64Series(\"importance\", gbdt.FeatureImportances)\n});\nDisplay(shapDf, title: $\"Glacier.ML 2.0 TreeSHAP (TrainAcc={correct}/{rows})\");"
                },
                new NotebookCell
                {
                    Kind = CellKind.CSharp,
                    Source = "string onnxSummary;\nusing (var graph = new GlacierGraph { Name = \"linear_relu\" })\n{\n    graph.Inputs.Add(new GlacierValueInfo { Name = \"x\", DataType = GlacierDataType.Float32, Shape = [1, 3] });\n    graph.Outputs.Add(new GlacierValueInfo { Name = \"y\", DataType = GlacierDataType.Float32, Shape = [1, 2] });\n    graph.Initializers[\"w\"] = GlacierTensor.FromFloats(\"w\", [1.2f, -0.4f, 0.8f, 0.5f, 0.3f, 0.9f], 3, 2);\n\n    var mm = new GlacierNode { Name = \"matmul\", OpType = GlacierOpType.MatMul };\n    mm.Inputs.AddRange([\"x\", \"w\"]);\n    mm.Outputs.Add(\"h\");\n    var relu = new GlacierNode { Name = \"relu\", OpType = GlacierOpType.Relu };\n    relu.Inputs.Add(\"h\");\n    relu.Outputs.Add(\"y\");\n    graph.Nodes.AddRange([mm, relu]);\n\n    using (var session = GraphSession.Compile(graph))\n    {\n        var workspace = session.CreateWorkspace();\n        Span<float> input = [0.75f, 0.40f, 0.20f];\n        Span<float> output = stackalloc float[2];\n        session.Run(input, output, workspace);\n\n        Display(new Dictionary<string, object>\n        {\n            [\"Graph\"] = graph.Name,\n            [\"ExecutionNodes\"] = session.ExecutionOrder.Count,\n            [\"Logit0\"] = MathF.Round(output[0], 4),\n            [\"Logit1\"] = MathF.Round(output[1], 4)\n        }, title: \"Glacier.Onnx 2.0 Inference Output\");\n        onnxSummary = $\"ML+ONNX OK: {output[0]:F3}, {output[1]:F3}\";\n    }\n}\nonnxSummary"
                }
            ]
        };
    }
}
