using System;
using System.Diagnostics;
using System.Threading.Tasks;
using BenchmarkDotNet.Attributes;
using BenchmarkDotNet.Running;
using Glacier.Notebook.Core.Format;
using Glacier.Notebook.Core.Kernel;
using Glacier.Notebook.Core.Language;
using Glacier.Notebook.Core.Models;
using Glacier.Notebook.Core.Reactivity;
using Glacier.Notebook.Core.Rendering;
using Glacier.Notebook.Core.Templates;
using Glacier.Plot.Core;
using Glacier.Plot.Figures;
using Glacier.Polaris;
using Glacier.Polaris.Data;

namespace Glacier.Notebook.Benchmarks;

[MemoryDiagnoser]
public class NotebookBenchmarks
{
    private RoslynNotebookKernel _warmKernel = null!;
    private DataFrame _sampleDf = null!;
    private Figure _sampleFig = null!;
    private NotebookDocument _sampleDoc = null!;
    private string _glnbJson = string.Empty;
    private string _ipynbJson = string.Empty;
    private string _markdownSample = string.Empty;

    [GlobalSetup]
    public void Setup()
    {
        _warmKernel = new RoslynNotebookKernel();
        _warmKernel.ExecuteCSharpAsync("int seed = 100;").GetAwaiter().GetResult();

        _sampleDf = new DataFrame(new ISeries[]
        {
            new Int32Series("id", Enumerable.Range(1, 500).ToArray()),
            new Utf8StringSeries("symbol", Enumerable.Range(0, 500).Select(i => i % 2 == 0 ? "BTC" : "ETH").ToArray()),
            new Float64Series("price", Enumerable.Range(1, 500).Select(i => 50000.0 + i * 1.25).ToArray())
        });
        _warmKernel.Session.Set("benchDf", _sampleDf);

        _sampleFig = new Figure { Title = "Benchmark Signal", Theme = PlotTheme.Dark };
        var xs = Enumerable.Range(0, 200).Select(i => i * 0.1f).ToArray();
        var ys = xs.Select(x => MathF.Sin(x)).ToArray();
        _sampleFig.PlotLine(xs, ys, label: "sin(x)", color: Colors.Cyan);

        _sampleDoc = StarterNotebooks.CreatePolarisAndSql();
        _glnbJson = NotebookSerializer.SerializeGlnb(_sampleDoc);
        _ipynbJson = NotebookSerializer.ExportIpynb(_sampleDoc);
        _markdownSample = "# Heading\n\nParagraph with **bold** and `Span<T>`.\n\n- Alpha\n- Beta\n\n```csharp\nint x = 1;\n```";
    }

    [GlobalCleanup]
    public void Cleanup()
    {
        _warmKernel.Dispose();
        _sampleDf.Dispose();
        _sampleFig.Dispose();
    }

    [Benchmark]
    public async Task<bool> RoslynColdCompileAndExecute()
    {
        using var k = new RoslynNotebookKernel();
        var res = await k.ExecuteCSharpAsync("int a = 10; int b = 32; a + b");
        return res.Success;
    }

    [Benchmark]
    public async Task<bool> RoslynWarmIncrementalExecute()
    {
        var res = await _warmKernel.ExecuteCSharpAsync("seed + 1");
        return res.Success;
    }

    [Benchmark]
    public async Task<bool> SqlQueryOnSessionDataFrame()
    {
        var res = await _warmKernel.ExecuteSqlAsync("SELECT id, symbol, price FROM benchDf WHERE price > 50200.0 ORDER BY id DESC;");
        return res.Success;
    }

    [Benchmark]
    public async Task<bool> SqlCteWindowParameterized()
    {
        _warmKernel.Session.Set("minPrice", 50200.0);
        var res = await _warmKernel.ExecuteSqlAsync(
            "WITH high AS (SELECT id, symbol, price FROM benchDf WHERE price >= @minPrice) " +
            "SELECT id, symbol, price, RANK() OVER (ORDER BY price DESC) AS rk FROM high;");
        return res.Success;
    }

    [Benchmark]
    public NotebookDependencyGraph ReactiveDagAnalyze()
        => CellDependencyAnalyzer.Analyze(_sampleDoc);

    [Benchmark]
    public int RoslynCompletionsAndDiagnostics()
    {
        var cellId = _sampleDoc.Cells[1].Id;
        var items = RoslynLanguageService.GetCompletions(_sampleDoc, cellId, "trades.", 7);
        var diags = RoslynLanguageService.GetDiagnostics(_sampleDoc, cellId, _sampleDoc.Cells[1].Source);
        return items.Count + diags.Count;
    }

    [Benchmark]
    public NotebookOutput FormatDataFrameHtml()
        => RichOutputFormatter.FormatDataFrame(_sampleDf, maxRows: 50);

    [Benchmark]
    public NotebookOutput FormatFigureSvg()
        => RichOutputFormatter.FormatFigure(_sampleFig, width: 760, height: 380, preferSvg: true);

    [Benchmark]
    public NotebookOutput FormatFigureWebp()
        => RichOutputFormatter.FormatFigure(_sampleFig, PlotOutputFormat.Webp, width: 640, height: 360);

    [Benchmark]
    public string RenderMarkdownDocTree()
        => MarkdownCellRenderer.RenderHtml(_markdownSample);

    [Benchmark]
    public string SerializeGlnb()
        => NotebookSerializer.SerializeGlnb(_sampleDoc);

    [Benchmark]
    public NotebookDocument DeserializeGlnb()
        => NotebookSerializer.DeserializeGlnb(_glnbJson);

    [Benchmark]
    public string ExportIpynb()
        => NotebookSerializer.ExportIpynb(_sampleDoc);

    [Benchmark]
    public NotebookDocument ImportIpynb()
        => NotebookSerializer.ImportIpynb(_ipynbJson);
}

public static class Program
{
    public static async Task Main(string[] args)
    {
        if (args.Length > 0 && string.Equals(args[0], "--quick", StringComparison.OrdinalIgnoreCase))
        {
            await RunQuickTelemetryAsync();
            return;
        }

        BenchmarkRunner.Run<NotebookBenchmarks>(args: args);
    }

    private static async Task RunQuickTelemetryAsync()
    {
        var b = new NotebookBenchmarks();
        b.Setup();
        try
        {
            // Warmup JIT
            await b.RoslynColdCompileAndExecute();
            await b.RoslynWarmIncrementalExecute();
            await b.SqlQueryOnSessionDataFrame();
            await b.SqlCteWindowParameterized();
            b.ReactiveDagAnalyze();
            b.RoslynCompletionsAndDiagnostics();
            b.FormatDataFrameHtml();
            b.FormatFigureSvg();
            b.FormatFigureWebp();
            b.RenderMarkdownDocTree();
            b.SerializeGlnb();
            b.DeserializeGlnb();
            b.ExportIpynb();
            b.ImportIpynb();

            MeasureAsync("RoslynColdCompileAndExecute", 5, b.RoslynColdCompileAndExecute);
            MeasureAsync("RoslynWarmIncrementalExecute", 25, b.RoslynWarmIncrementalExecute);
            MeasureAsync("SqlQueryOnSessionDataFrame (500 rows)", 20, b.SqlQueryOnSessionDataFrame);
            MeasureAsync("SqlCteWindowParameterized (500 rows)", 20, b.SqlCteWindowParameterized);
            MeasureSync("ReactiveDagAnalyze (3 cells)", 200, () => b.ReactiveDagAnalyze());
            MeasureSync("RoslynCompletionsAndDiagnostics", 20, () => b.RoslynCompletionsAndDiagnostics());
            MeasureSync("FormatDataFrameHtml (500 rows, top 50)", 200, () => b.FormatDataFrameHtml());
            MeasureSync("FormatFigureSvg (760x380, 200 pts)", 200, () => b.FormatFigureSvg());
            MeasureSync("FormatFigureWebp (640x360, 200 pts)", 20, () => b.FormatFigureWebp());
            MeasureSync("RenderMarkdownDocTree", 1000, () => b.RenderMarkdownDocTree());
            MeasureSync("SerializeGlnb", 1000, () => b.SerializeGlnb());
            MeasureSync("DeserializeGlnb", 1000, () => b.DeserializeGlnb());
            MeasureSync("ExportIpynb (v4.5)", 1000, () => b.ExportIpynb());
            MeasureSync("ImportIpynb (v4.5)", 1000, () => b.ImportIpynb());
        }
        finally
        {
            b.Cleanup();
        }
        await Task.CompletedTask;
    }

    private static void MeasureAsync(string name, int iterations, Func<Task<bool>> action)
    {
        var sw = Stopwatch.StartNew();
        long allocBefore = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < iterations; i++)
        {
            if (!action().GetAwaiter().GetResult())
                throw new InvalidOperationException($"Benchmark {name} returned false.");
        }
        long alloc = Math.Max(0, GC.GetAllocatedBytesForCurrentThread() - allocBefore);
        sw.Stop();
        Console.WriteLine($"{name,-42} | {sw.Elapsed.TotalMilliseconds / iterations,9:F3} ms/op | {alloc / iterations,10:N0} B/op ({iterations} iters)");
    }

    private static void MeasureSync<T>(string name, int iterations, Func<T> action)
    {
        var sw = Stopwatch.StartNew();
        long allocBefore = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < iterations; i++)
        {
            _ = action();
        }
        long alloc = Math.Max(0, GC.GetAllocatedBytesForCurrentThread() - allocBefore);
        sw.Stop();
        Console.WriteLine($"{name,-42} | {sw.Elapsed.TotalMilliseconds / iterations,9:F3} ms/op | {alloc / iterations,10:N0} B/op ({iterations} iters)");
    }
}
