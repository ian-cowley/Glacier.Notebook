using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Glacier.Graphics;
using Glacier.Graphics.Raster;
using Glacier.Notebook.Core.Kernel;
using Glacier.Notebook.Core.Models;
using Glacier.Notebook.Core.Rendering;
using Glacier.Notebook.Core.Templates;
using Glacier.Plot.Core;
using Glacier.Plot.Figures;
using Glacier.Plot.Statistical.Grammar;
using Glacier.Polaris;
using Glacier.Polaris.Data;
using Xunit;

namespace Glacier.Notebook.Tests;

[Trait("Category", "Unit")]
public sealed class SqlMarkdownAndRichOutputTests : IDisposable
{
    private readonly RoslynNotebookKernel _kernel = new();

    public void Dispose() => _kernel.Dispose();

    [Fact]
    public async Task SqlCell_QueriesPolarisDataFrameFromCSharpSession_And_ResyncsSchema()
    {
        var csRes = await _kernel.ExecuteCSharpAsync("""
            var orders = new DataFrame(new ISeries[]
            {
                new Int32Series("id", new[] { 1, 2, 3 }),
                new Utf8StringSeries("ticker", new[] { "BTC", "ETH", "SOL" }),
                new Float64Series("amount", new[] { 1500.0, 4200.5, 950.0 }),
                new BooleanSeries("settled", new[] { true, true, false })
            });
            """);
        Assert.True(csRes.Success, csRes.ErrorMessage);

        var sqlRes = await _kernel.ExecuteSqlAsync("""
            -- Query settled high-value orders
            SELECT id, ticker, amount
            FROM orders
            WHERE amount >= 1000.0 AND ticker <> 'NONE''X'
            ORDER BY amount DESC;
            """);

        Assert.True(sqlRes.Success, sqlRes.ErrorMessage);
        Assert.Single(sqlRes.Outputs);
        var output = sqlRes.Outputs[0];
        Assert.Equal(NotebookMimeTypes.TextHtml, output.MimeType);
        Assert.Contains("ETH", output.Content);
        Assert.Contains("BTC", output.Content);
        Assert.DoesNotContain("SOL", output.Content);
        Assert.NotNull(output.JsonData);
        Assert.Contains("\"rowCount\":2", output.JsonData);

        // Re-run with same schema (updates buffer pool) and then changed schema (recreates table)
        var res2 = await _kernel.ExecuteSqlAsync("SELECT id FROM orders;");
        Assert.True(res2.Success, res2.ErrorMessage);

        var csRes2 = await _kernel.ExecuteCSharpAsync("""
            orders = new DataFrame(new ISeries[]
            {
                new Int64Series("id", new[] { 10L }),
                new Float32Series("score", new[] { 9.5f }),
                DatetimeSeries.FromValues("ts", new long?[] { DateTime.UtcNow.Ticks }),
                new Utf8StringSeries("note", new[] { "updated" }),
                new BooleanSeries("ok", new[] { true })
            });
            """);
        Assert.True(csRes2.Success, csRes2.ErrorMessage);
        var res3 = await _kernel.ExecuteSqlAsync("SELECT id, note FROM orders;");
        Assert.True(res3.Success, res3.ErrorMessage);
        Assert.Contains("updated", res3.Outputs[0].Content);

        // DateSeries mapping + JOIN across two session DataFrames
        var joinSetup = await _kernel.ExecuteCSharpAsync("""
            var dates = new DataFrame(new ISeries[]
            {
                new Int64Series("id", new[] { 10L }),
                new DateSeries("day", new[] { new DateTime(2026, 12, 12) })
            });
            """);
        Assert.True(joinSetup.Success, joinSetup.ErrorMessage);
        var joinSql = await _kernel.ExecuteSqlAsync("SELECT o.id, o.note, d.day FROM orders o INNER JOIN dates d ON o.id = d.id;");
        Assert.True(joinSql.Success, joinSql.ErrorMessage);
        Assert.Contains("updated", joinSql.Outputs[0].Content);
    }

    [Fact]
    public async Task SqlCell_CreateInsertSelect_Empty_And_ErrorPaths()
    {
        var emptyRes = await _kernel.ExecuteSqlAsync("   -- comment only\n   ");
        Assert.True(emptyRes.Success);
        Assert.Empty(emptyRes.Outputs);

        var res = await _kernel.ExecuteSqlAsync("""
            CREATE TABLE sensors (id INT, zone VARCHAR(32), reading FLOAT);
            INSERT INTO sensors VALUES (1, 'North', 22.5);
            INSERT INTO sensors VALUES (2, 'South', 31.0);
            SELECT id, zone, reading FROM sensors WHERE reading > 25.0 ORDER BY id ASC;
            """);

        Assert.True(res.Success, res.ErrorMessage);
        Assert.Single(res.Outputs);
        Assert.Contains("South", res.Outputs[0].Content);
        Assert.DoesNotContain("North", res.Outputs[0].Content);

        var badSql = await _kernel.ExecuteSqlAsync("SELECT * FROM missing_table_xyz;");
        Assert.False(badSql.Success);
        Assert.Contains(badSql.Diagnostics, d => d.Id == "SQL0001");

        using var canceled = new CancellationTokenSource();
        canceled.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => _kernel.ExecuteSqlAsync("SELECT * FROM sensors;", canceled.Token));

        using var directExecutor = new SqlCellExecutor();
        var directCancel = await directExecutor.ExecuteAsync("SELECT * FROM sensors;", 1, _kernel.Session, canceled.Token);
        Assert.False(directCancel.Success);

        // Cover SqlCellExecutor catch(Exception) when a disposed DataFrame is in session
        var disposedState = new NotebookSessionState();
        var badDf = new DataFrame(new ISeries[] { new Int32Series("x", new[] { 1 }) });
        badDf.Dispose();
        disposedState.Set("broken", badDf);
        var errRes = await directExecutor.ExecuteAsync("SELECT * FROM broken;", 2, disposedState);
        Assert.False(errRes.Success);
        Assert.NotNull(errRes.ErrorMessage);
    }

    [Fact]
    public void MarkdownCellRenderer_ParsesAllBlockAndInlineConstructs_And_EscapesHtml()
    {
        var empty = _kernel.ExecuteMarkdown("   ");
        Assert.True(empty.Success);
        Assert.Contains("Empty Markdown cell", empty.Outputs[0].Content);

        var res = _kernel.ExecuteMarkdown("""
            # Heading 1
            ## Heading 2
            ### Heading 3
            #### Heading 4
            ##### Heading 5
            ###### Heading 6
            
            Supports **bold**, *italic*, `Span<T>`, and [Glacier](https://glaciersoftware.dev).
            
            - Item A
            - Item B
            
            1. Step One
            2. Step Two
            
            ```csharp
            int x = 1;
            ```
            
            ```
            plain block
            ```
            
            <script>alert('xss')</script>
            """);

        Assert.True(res.Success);
        Assert.Single(res.Outputs);
        string html = res.Outputs[0].Content;
        Assert.Contains("<h1>Heading 1</h1>", html);
        Assert.Contains("<h2>Heading 2</h2>", html);
        Assert.Contains("<h3>Heading 3</h3>", html);
        Assert.Contains("<h4>Heading 4</h4>", html);
        Assert.Contains("<h5>Heading 5</h5>", html);
        Assert.Contains("<h6>Heading 6</h6>", html);
        Assert.Contains("<strong>bold</strong>", html);
        Assert.Contains("<em>italic</em>", html);
        Assert.Contains("<code>Span&lt;T&gt;</code>", html);
        Assert.Contains("https://glaciersoftware.dev", html);
        Assert.Contains("<ul><li>Item A</li><li>Item B</li></ul>", html);
        Assert.Contains("<ol><li>Step One</li><li>Step Two</li></ol>", html);
        Assert.Contains("data-lang=\"csharp\"", html);
        Assert.Contains("plain block", html);
        Assert.DoesNotContain("<script>", html);
        Assert.Contains("&lt;script&gt;", html);
    }

    [Fact]
    public void RichOutputFormatter_CoversAllDataTypes_Plots_Framebuffers_And_Errors()
    {
        Assert.Equal("null", RichOutputFormatter.Format(null).Content);
        var direct = new NotebookOutput(NotebookMimeTypes.TextPlain, "ok");
        Assert.Same(direct, RichOutputFormatter.Format(direct));
        Assert.Equal("hello", RichOutputFormatter.Format("hello").Content);
        Assert.Equal("42.5", RichOutputFormatter.Format(42.5m).Content);
        Assert.Contains("2026", RichOutputFormatter.Format(new DateTime(2026, 1, 2, 3, 4, 5)).Content);

        using var emptyDf = new DataFrame();
        var emptyDfOut = RichOutputFormatter.FormatDataFrame(emptyDf);
        Assert.Contains("Empty DataFrame", emptyDfOut.Content);

        using var df = new DataFrame(new ISeries[]
        {
            Int32Series.FromValues("i32", new int?[] { 1, 2, null, 4 }),
            new Int64Series("i64", new[] { 10L, 20L, 30L, 40L }),
            new Float32Series("f32", new[] { 1.1f, 2.2f, 3.3f, 4.4f }),
            new Float64Series("f64", new[] { 1.5, 2.5, 3.5, 4.5 }),
            new BooleanSeries("flag", new[] { true, false, true, false }),
            Utf8StringSeries.FromStrings("name", new[] { "A", "B", "C", "D" })
        });

        NotebookOutput dfOut = RichOutputFormatter.FormatDataFrame(df, title: "TestTable", maxRows: 2);
        Assert.Contains("TestTable", dfOut.Content);
        Assert.Contains("4 rows × 6 cols", dfOut.Content);
        Assert.Contains("Showing first 2 of 4 rows", dfOut.Content);

        NotebookOutput seriesOut = RichOutputFormatter.Format(df.GetColumn("i32"), title: "SingleSeries");
        Assert.Contains("SingleSeries", seriesOut.Content);

        using var fig = new Figure { Title = "Unit Plot", Theme = PlotTheme.Dark };
        fig.PlotLine(new[] { 0f, 1f, 2f }, new[] { 1f, 3f, 2f }, label: "Series1", color: Colors.Cyan);
        Assert.Equal(NotebookMimeTypes.ImageSvg, RichOutputFormatter.Format(fig).MimeType);
        Assert.StartsWith("iVBORw0KGgo", RichOutputFormatter.FormatFigure(fig, width: 320, height: 180, preferSvg: false).Content);

        var chart = Chart.FromDataFrame(df).Encode("i32", "f32").WithTitle("Chart Test").GeomScatter();
        Assert.Equal(NotebookMimeTypes.ImageSvg, RichOutputFormatter.Format(chart).MimeType);

        using var fb = new LinearFramebuffer(16, 16);
        fb.AsRgbaSpan().Fill(new Rgba32(6, 182, 212, 255));
        NotebookOutput fbOut = RichOutputFormatter.Format(fb, title: "Cyan Tile");
        Assert.Equal(NotebookMimeTypes.ImagePngBase64, fbOut.MimeType);
        byte[] pngBytes = Convert.FromBase64String(fbOut.Content);
        Assert.Equal(NotebookMimeTypes.ImagePngBase64, RichOutputFormatter.Format(pngBytes, title: "RawPng").MimeType);

        var dictBig = new Dictionary<string, object?> { ["k1"] = 1, ["k2"] = null, ["k3"] = 3 };
        var dictOut = RichOutputFormatter.Format(dictBig, title: "Dict", maxTableRows: 2);
        Assert.Contains("k1", dictOut.Content);
        Assert.Contains("null", dictOut.Content);
        Assert.DoesNotContain("k3", dictOut.Content);

        var seqOut = RichOutputFormatter.Format(Enumerable.Range(0, 1200).ToArray(), title: "Arr", maxTableRows: 5);
        Assert.Contains("Sequence", seqOut.Content);
        Assert.Contains("5 shown", seqOut.Content);

        var exOut = RichOutputFormatter.Format(new InvalidOperationException("bad state"));
        Assert.Contains("InvalidOperationException: bad state", exOut.Content);
    }

    [Fact]
    public async Task StarterNotebooks_AllSeven_ExecuteCleanly_And_UnknownIdFallsBack()
    {
        Assert.Equal(7, StarterNotebooks.All.Count);
        var fallback = StarterNotebooks.CreateById("does-not-exist");
        Assert.Contains("Quickstart", fallback.Title);

        foreach (StarterNotebookInfo info in StarterNotebooks.All)
        {
            using var kernel = new RoslynNotebookKernel();
            NotebookDocument doc = StarterNotebooks.CreateById(info.Id);
            Assert.NotEmpty(doc.Cells);

            foreach (NotebookCell cell in doc.Cells)
            {
                CellExecutionResult res = await kernel.ExecuteCellAsync(cell);
                Assert.True(res.Success, $"Starter '{info.Id}' failed on {cell.Kind} cell: {res.ErrorMessage}");
            }
        }
    }
}
