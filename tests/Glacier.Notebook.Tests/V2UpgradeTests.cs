using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Bunit;
using Glacier.Graphics;
using Glacier.Graphics.Raster;
using Glacier.Notebook.App.Components;
using Glacier.Notebook.App.Services;
using Glacier.Notebook.Core.Format;
using Glacier.Notebook.Core.Kernel;
using Glacier.Notebook.Core.Language;
using Glacier.Notebook.Core.Models;
using Glacier.Notebook.Core.Reactivity;
using Glacier.Notebook.Core.Rendering;
using Glacier.Notebook.Core.Widgets;
using Glacier.Plot.Core;
using Glacier.Plot.Figures;
using Glacier.Plot.Plottables;
using Glacier.Polaris;
using Glacier.Polaris.Data;
using Glacier.Scrape.Dom;
using Glacier.Scrape.Extract;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Glacier.Notebook.Tests;

[Trait("Category", "Unit")]
public sealed class V2UpgradeTests : IDisposable
{
    private readonly RoslynNotebookKernel _kernel = new();

    public void Dispose() => _kernel.Dispose();

    [Fact]
    public async Task ReactiveDag_CascadesTopologically_And_LinearMode_StaysIsolated()
    {
        var doc = new NotebookDocument
        {
            Title = "Reactive Cascade",
            ExecutionMode = NotebookExecutionMode.ReactiveDag,
            Cells =
            [
                new NotebookCell { Id = "c1", Kind = CellKind.CSharp, Source = "int rate = 10;" },
                new NotebookCell { Id = "c2", Kind = CellKind.CSharp, Source = "int doubled = rate * 2;" },
                new NotebookCell { Id = "c3", Kind = CellKind.CSharp, Source = "var summary = new DataFrame(new ISeries[] { new Int32Series(\"val\", [doubled]) });" },
                new NotebookCell { Id = "c4", Kind = CellKind.Sql, Source = "SELECT val FROM summary WHERE val >= @rate;" }
            ]
        };

        var graph = CellDependencyAnalyzer.Analyze(doc);
        Assert.False(graph.HasCycles);
        Assert.Equal(["c1", "c2", "c3", "c4"], graph.TopologicalOrder);

        var initialResults = await _kernel.RunCellReactiveAsync(doc, "c1");
        Assert.Equal(4, initialResults.Count);
        Assert.All(initialResults, r => Assert.True(r.Success, r.ErrorMessage));
        Assert.Contains("20", doc.Cells[3].LastResult!.Outputs[0].Content);

        // Redefine c1 and cascade automatically to c2 -> c3 -> c4
        doc.Cells[0].Source = "int rate = 25;";
        var cascadeResults = await _kernel.RunCellReactiveAsync(doc, "c1");
        Assert.Equal(4, cascadeResults.Count);
        Assert.All(cascadeResults, r => Assert.True(r.Success, r.ErrorMessage));
        Assert.Contains("50", doc.Cells[3].LastResult!.Outputs[0].Content);

        // Switch to Linear mode: editing c1 only executes c1 without cascading c2..c4
        doc.ExecutionMode = NotebookExecutionMode.Linear;
        doc.Cells[0].Source = "int rate = 30;";
        var linearResults = await _kernel.RunCellReactiveAsync(doc, "c1");
        Assert.Single(linearResults);
        Assert.Contains("50", doc.Cells[3].LastResult!.Outputs[0].Content);
    }

    [Fact]
    public async Task ReactiveDag_ResolvesOutOfOrderCells_And_DetectsCycles()
    {
        var outOfOrder = new NotebookDocument
        {
            ExecutionMode = NotebookExecutionMode.ReactiveDag,
            Cells =
            [
                new NotebookCell { Id = "consumer", Kind = CellKind.CSharp, Source = "int result = seed * 3;\nresult" },
                new NotebookCell { Id = "producer", Kind = CellKind.CSharp, Source = "int seed = 7;" }
            ]
        };

        var graph = CellDependencyAnalyzer.Analyze(outOfOrder);
        Assert.False(graph.HasCycles);
        Assert.Equal(["producer", "consumer"], graph.TopologicalOrder);

        var runRes = await _kernel.ExecuteDocumentAsync(outOfOrder);
        Assert.Equal(2, runRes.Count);
        Assert.True(runRes[1].Success, runRes[1].ErrorMessage);
        Assert.Equal("21", outOfOrder.Cells[0].LastResult!.Outputs[0].Content);

        var cyclicDoc = new NotebookDocument
        {
            ExecutionMode = NotebookExecutionMode.ReactiveDag,
            Cells =
            [
                new NotebookCell { Id = "a", Kind = CellKind.CSharp, Source = "int x = y + 1;" },
                new NotebookCell { Id = "b", Kind = CellKind.CSharp, Source = "int y = x + 1;" }
            ]
        };

        var cycleGraph = CellDependencyAnalyzer.Analyze(cyclicDoc);
        Assert.True(cycleGraph.HasCycles);
        var cycleExec = await _kernel.ExecuteDocumentAsync(cyclicDoc);
        Assert.Single(cycleExec);
        Assert.False(cycleExec[0].Success);
        Assert.Contains(cycleExec[0].Diagnostics, d => d.Id == "DAG0001");
    }

    [Fact]
    public async Task RoslynLanguageService_ProvidesCompletions_QuickInfo_And_InlineDiagnostics()
    {
        var doc = new NotebookDocument
        {
            Cells =
            [
                new NotebookCell
                {
                    Id = "cell-1",
                    Kind = CellKind.CSharp,
                    Source = "var trades = new DataFrame(new ISeries[] { new Int32Series(\"id\", [1, 2]) });\nint threshold = 42;"
                },
                new NotebookCell
                {
                    Id = "cell-2",
                    Kind = CellKind.CSharp,
                    Source = "thresh"
                },
                new NotebookCell
                {
                    Id = "cell-3",
                    Kind = CellKind.Sql,
                    Source = "SELECT FROM trades;"
                }
            ]
        };

        var lexical = await RoslynLanguageService.GetCompletionsAsync(doc, "cell-2", "thresh", 6);
        Assert.Contains(lexical, c => c.Label == "threshold" && c.Kind is NotebookCompletionKind.Field or NotebookCompletionKind.Variable);

        string dotSource = "trades.";
        var memberCompletions = await RoslynLanguageService.GetCompletionsAsync(doc, "cell-2", dotSource, dotSource.Length);
        Assert.Contains(memberCompletions, c => c.Label == "RowCount" || c.Label == "Columns");

        string quickSource = "threshold + 1";
        var quickInfo = await RoslynLanguageService.GetQuickInfoAsync(doc, "cell-2", quickSource, 3);
        Assert.NotNull(quickInfo);
        Assert.Equal("threshold", quickInfo!.SymbolName);

        var csDiagnostics = await RoslynLanguageService.GetDiagnosticsAsync(doc, "cell-2", "int bad = missingSymbol;");
        Assert.Contains(csDiagnostics, d => d.Severity == "Error" && d.Id == "CS0103");

        var sqlDiagnostics = await RoslynLanguageService.GetDiagnosticsAsync(doc, "cell-3", "SELECT FROM trades;");
        Assert.Contains(sqlDiagnostics, d => d.Severity == "Error" && d.Id == "SQL0001");
    }

    [Fact]
    public async Task ReactiveWidgets_TwoWayBinding_CascadesAcrossCSharpSqlAndPlot()
    {
        var doc = new NotebookDocument
        {
            ExecutionMode = NotebookExecutionMode.ReactiveDag,
            Cells =
            [
                new NotebookCell
                {
                    Id = "w-cell",
                    Kind = CellKind.CSharp,
                    Source = """
                        double cutoff = Slider("cutoff", 0, 100, 5, 20, "Cutoff");
                        string label = Dropdown("label", ["Alpha", "Beta"], "Alpha", "Label");
                        bool active = Toggle("active", true, "Active");
                        string tag = TextInput("tag", "v2", "Tag");
                        """
                },
                new NotebookCell
                {
                    Id = "df-cell",
                    Kind = CellKind.CSharp,
                    Source = """
                        var items = new DataFrame(new ISeries[]
                        {
                            new Utf8StringSeries("name", ["A", "B", "C"]),
                            new Float64Series("score", [10.0, 50.0, 90.0])
                        });
                        double effective = active ? cutoff : 0.0;
                        $"{label}:{tag}:{effective:F0}"
                        """
                },
                new NotebookCell
                {
                    Id = "sql-cell",
                    Kind = CellKind.Sql,
                    Source = "SELECT name, score FROM items WHERE score >= @cutoff ORDER BY score DESC;"
                }
            ]
        };

        var init = await _kernel.ExecuteDocumentAsync(doc);
        Assert.Equal(3, init.Count);
        Assert.All(init, r => Assert.True(r.Success, r.ErrorMessage));
        Assert.Equal(4, _kernel.Session.GetWidgets().Count);
        Assert.Contains("B", doc.Cells[2].LastResult!.Outputs[0].Content);
        Assert.Contains("C", doc.Cells[2].LastResult!.Outputs[0].Content);

        var updated = await _kernel.UpdateWidgetValueAsync(doc, "cutoff", 80.0);
        Assert.Equal(3, updated.Count);
        Assert.All(updated, r => Assert.True(r.Success, r.ErrorMessage));
        Assert.DoesNotContain("<td>B</td>", doc.Cells[2].LastResult!.Outputs[0].Content);
        Assert.Contains("<td>C</td>", doc.Cells[2].LastResult!.Outputs[0].Content);
    }

    [Fact]
    public async Task EcosystemV2_Formats_Sql20_Scrape20_And_SampleGlnbFiles_Work()
    {
        using var fb = new LinearFramebuffer(16, 16);
        fb.AsRgbaSpan().Fill(new Rgba32(6, 182, 212, 255));
        var jpegOut = RichOutputFormatter.FormatFramebufferAsJpeg(fb, title: "JPEG");
        var webpOut = RichOutputFormatter.FormatFramebufferAsWebp(fb, title: "WebP");
        Assert.Equal(NotebookMimeTypes.ImageJpegBase64, jpegOut.MimeType);
        Assert.Equal(NotebookMimeTypes.ImageWebpBase64, webpOut.MimeType);
        Assert.Equal(NotebookMimeTypes.ImageJpegBase64, RichOutputFormatter.Format(Convert.FromBase64String(jpegOut.Content)).MimeType);
        Assert.Equal(NotebookMimeTypes.ImageWebpBase64, RichOutputFormatter.Format(Convert.FromBase64String(webpOut.Content)).MimeType);

        using var fig = new Figure { Title = "Candles", Theme = PlotTheme.Dark };
        fig.PlotCandlestick(new OhlcBar[] { new(1f, 10f, 12f, 9f, 11f), new(2f, 11f, 14f, 10f, 13f) });
        Assert.Equal(NotebookMimeTypes.ImageWebpBase64, RichOutputFormatter.FormatFigure(fig, PlotOutputFormat.Webp, width: 320, height: 200).MimeType);
        Assert.Equal(NotebookMimeTypes.ImageJpegBase64, RichOutputFormatter.FormatFigure(fig, PlotOutputFormat.Jpeg, width: 320, height: 200).MimeType);

        var htmlDoc = CompactHtmlDocument.Parse("<html><head><title>Doc</title></head><body><article><h1>Hello</h1><p>World</p></article></body></html>");
        var extracted = ContentExtractor.ExtractMainContent(htmlDoc);
        var mdResult = HtmlToMarkdownConverter.ConvertWithMetadata(htmlDoc);
        Assert.Equal(NotebookMimeTypes.TextHtml, RichOutputFormatter.Format(extracted).MimeType);
        Assert.Equal(NotebookMimeTypes.TextHtml, RichOutputFormatter.Format(mdResult).MimeType);

        // Verify .ipynb round-trip preserves JPEG, WebP, and Widget MIME outputs
        var roundTripDoc = new NotebookDocument
        {
            Title = "V2 MIME Roundtrip",
            Cells =
            [
                new NotebookCell
                {
                    Kind = CellKind.CSharp,
                    Source = "// media",
                    ExecutionCount = 1,
                    LastResult = new CellExecutionResult(
                        1, true, "", [jpegOut, webpOut], [], null, null, 1.0, 0, [])
                }
            ]
        };
        string ipynb = NotebookSerializer.ExportIpynb(roundTripDoc);
        var reimported = NotebookSerializer.ImportIpynb(ipynb);
        Assert.Equal(NotebookMimeTypes.ImageJpegBase64, reimported.Cells[0].LastResult!.Outputs[0].MimeType);
        Assert.Equal(NotebookMimeTypes.ImageWebpBase64, reimported.Cells[0].LastResult!.Outputs[1].MimeType);

        // External file query security guard
        _kernel.AllowExternalFileQueries = false;
        var blockedSql = await _kernel.ExecuteSqlAsync("SELECT * FROM 'missing.parquet';");
        Assert.False(blockedSql.Success);

        // Execute all shipped samples/*.glnb workflow files
        string suiteRoot = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", ".."));
        string samplesDir = Path.Combine(suiteRoot, "samples");
        Assert.True(Directory.Exists(samplesDir));
        string[] glnbFiles = Directory.GetFiles(samplesDir, "*.glnb");
        Assert.NotEmpty(glnbFiles);

        foreach (string file in glnbFiles)
        {
            using var sampleKernel = new RoslynNotebookKernel();
            NotebookDocument sampleDoc = NotebookSerializer.DeserializeAuto(File.ReadAllText(file), Path.GetFileName(file));
            var results = await sampleKernel.ExecuteDocumentAsync(sampleDoc);
            Assert.NotEmpty(results);
            Assert.All(results, r => Assert.True(r.Success, $"Sample '{Path.GetFileName(file)}' failed: {r.ErrorMessage}"));
        }
    }

    [Fact]
    [Trait("Category", "UI")]
    public async Task DesktopUi_ModeToggle_Widgets_And_IntelliSense_WorkInBunit()
    {
        using var ctx = new TestContext();
        ctx.JSInterop.Mode = JSRuntimeMode.Loose;
        var workspace = new NotebookWorkspaceService();
        ctx.Services.AddSingleton(workspace);

        var cut = ctx.RenderComponent<NotebookMain>();
        Assert.Equal(NotebookExecutionMode.ReactiveDag, workspace.ExecutionMode);

        cut.Find("[data-testid='toolbar-exec-mode']").Click();
        Assert.Equal(NotebookExecutionMode.Linear, workspace.ExecutionMode);
        cut.Find("[data-testid='toolbar-exec-mode']").Click();
        Assert.Equal(NotebookExecutionMode.ReactiveDag, workspace.ExecutionMode);

        cut.Find("[data-testid='starter-06-reactive-widgets']").Click();
        await cut.InvokeAsync(() => workspace.RunAllCellsAsync());

        cut.WaitForAssertion(() =>
        {
            Assert.NotNull(cut.Find("[data-testid='widget-freqHz']"));
            Assert.NotNull(cut.Find("[data-testid='widget-waveMode']"));
            Assert.NotNull(cut.Find("[data-testid='widget-showReference']"));
            Assert.NotNull(cut.Find("[data-testid='widget-chartTitle']"));
        });

        await cut.InvokeAsync(() => cut.Find("[data-testid='widget-input-freqHz']").ChangeAsync(new Microsoft.AspNetCore.Components.ChangeEventArgs { Value = "8" }));
        cut.WaitForAssertion(() =>
        {
            Assert.Contains("8 Hz", cut.Markup);
        });

        var csharpCell = workspace.ActiveNotebook.Cells.First(c => c.Kind == CellKind.CSharp);
        await cut.InvokeAsync(() => cut.Find($"[data-testid='cell-intellisense-btn-{csharpCell.Id}']").ClickAsync(new()));
        cut.WaitForAssertion(() =>
        {
            Assert.NotNull(cut.Find($"[data-testid='cell-completion-menu-{csharpCell.Id}']"));
        });

        await cut.InvokeAsync(() => cut.Find($"[data-testid='cell-editor-{csharpCell.Id}']").InputAsync(new Microsoft.AspNetCore.Components.ChangeEventArgs { Value = "int bad = undefinedSymbol;" }));
        cut.WaitForAssertion(() =>
        {
            Assert.NotNull(cut.Find($"[data-testid='cell-live-diagnostics-{csharpCell.Id}']"));
        });

        workspace.Dispose();
    }
}
