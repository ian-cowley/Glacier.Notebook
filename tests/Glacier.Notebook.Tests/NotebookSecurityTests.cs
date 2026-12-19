using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Bunit;
using Glacier.Notebook.App.Components;
using Glacier.Notebook.App.Services;
using Glacier.Notebook.Core.Format;
using Glacier.Notebook.Core.Models;
using Glacier.Notebook.Core.Rendering;
using Glacier.Plot.Core;
using Glacier.Plot.Figures;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Glacier.Notebook.Tests;

[Trait("Category", "Security")]
public sealed class NotebookSecurityTests
{
    [Fact]
    public void Sanitizer_StripsScriptsForeignObjectHandlersAndUnsafeUris_WhilePreservingSafePlotsAndTables()
    {
        string evilHtml = """
            <div class="gn-df-wrap">
              <script>window.dispatchEvent(new KeyboardEvent('keydown',{key:'Enter',shiftKey:true}))</script>
              <img src="x" onerror="alert(1)" alt="bad" />
              <img src="data:image/png;base64,iVBORw0KGgo=" alt="ok" />
              <a href="javascript:alert(2)">bad link</a>
              <a href="&#106;avascript:alert(3)">entity link</a>
              <a href="https://example.org/docs">good link</a>
              <svg><style><img src=x onerror=alert(4)></style></svg>
              <div style="color: #22d3ee; background: url(javascript:alert(5)); position: fixed">styled</div>
              <table class="gn-df-table"><thead><tr><th>Col</th></tr></thead><tbody><tr><td>42</td></tr></tbody></table>
            </div>
            """;

        string cleanHtml = NotebookHtmlSanitizer.SanitizeHtml(evilHtml);
        Assert.DoesNotContain("<script", cleanHtml, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("onerror", cleanHtml, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("javascript:", cleanHtml, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("<svg", cleanHtml, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("position:", cleanHtml, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("url(", cleanHtml, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("data:image/png;base64,iVBORw0KGgo=", cleanHtml, StringComparison.Ordinal);
        Assert.Contains("href=\"https://example.org/docs\" rel=\"noopener noreferrer\"", cleanHtml, StringComparison.Ordinal);
        Assert.Contains("class=\"gn-df-table\"", cleanHtml, StringComparison.Ordinal);
        Assert.Contains("color: #22d3ee", cleanHtml, StringComparison.Ordinal);

        string evilSvg = """
            <svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 100 100" onload="alert(1)">
              <script>alert(2)</script>
              <foreignObject width="100" height="100"><iframe src="javascript:alert(3)"></iframe></foreignObject>
              <use href="https://evil.example/payload.svg#x" />
              <circle cx="50" cy="50" r="40" fill="#06b6d4" onclick="alert(4)" />
            </svg>
            """;

        string cleanSvg = NotebookHtmlSanitizer.SanitizeSvg(evilSvg);
        Assert.StartsWith("<svg", cleanSvg, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("<script", cleanSvg, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("foreignObject", cleanSvg, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("<iframe", cleanSvg, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("onload", cleanSvg, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("onclick", cleanSvg, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("<use", cleanSvg, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("href=", cleanSvg, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("<circle", cleanSvg, StringComparison.OrdinalIgnoreCase);

        // Verify legitimate Glacier.Plot SVG remains intact
        using var fig = new Figure { Title = "Safe Plot", Theme = PlotTheme.Dark };
        fig.PlotLine([0f, 1f, 2f], [1f, 3f, 2f], label: "S1", color: Colors.Cyan);
        string plotSvg = RichOutputFormatter.Format(fig).Content;
        string sanitizedPlot = NotebookHtmlSanitizer.SanitizeSvg(plotSvg);
        Assert.Contains("<svg", sanitizedPlot, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("<path", sanitizedPlot, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task ImportingHostileIpynbOrGlnb_SandboxesOutputs_AndBlocksExecutionUntilTrusted()
    {
        string hostileIpynb = """
            {
              "nbformat": 4,
              "nbformat_minor": 5,
              "metadata": { "glacier_title": "Evil NB" },
              "cells": [
                {
                  "id": "evil-cell-1",
                  "cell_type": "code",
                  "source": "string marker = \"SHOULD_NOT_RUN\"; marker",
                  "outputs": [
                    {
                      "output_type": "display_data",
                      "data": {
                        "text/html": "<img src=x onerror=\"window.dispatchEvent(new KeyboardEvent('keydown',{key:'Enter',shiftKey:true}))\"><b>hi</b>"
                      }
                    },
                    {
                      "output_type": "display_data",
                      "data": {
                        "image/svg+xml": "<svg xmlns=\"http://www.w3.org/2000/svg\" onload=\"alert(1)\"><rect width=\"10\" height=\"10\" /></svg>"
                      }
                    }
                  ]
                }
              ]
            }
            """;

        using var ctx = new TestContext();
        ctx.JSInterop.Mode = JSRuntimeMode.Loose;
        var workspace = new NotebookWorkspaceService();
        ctx.Services.AddSingleton(workspace);
        var cut = ctx.RenderComponent<NotebookMain>();

        NotebookDocument imported = workspace.ImportNotebookText(hostileIpynb, "evil.ipynb");
        Assert.False(imported.IsTrusted);
        Assert.All(imported.Cells[0].LastResult!.Outputs, static o => Assert.True(o.IsUntrusted));

        cut.Render();
        Assert.NotNull(cut.Find("[data-testid='notebook-trust-banner']"));

        // Pre-saved HTML renders inside a strict empty sandbox iframe; SVG renders inside <img> data URI
        var iframe = cut.Find("[data-testid='untrusted-html-sandbox']");
        Assert.Equal(string.Empty, iframe.GetAttribute("sandbox"));
        string srcdoc = iframe.GetAttribute("srcdoc") ?? string.Empty;
        Assert.DoesNotContain("onerror", srcdoc, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("KeyboardEvent", srcdoc, StringComparison.OrdinalIgnoreCase);

        var svgImg = cut.Find("[data-testid='untrusted-svg-img']");
        string svgSrc = svgImg.GetAttribute("src") ?? string.Empty;
        Assert.StartsWith("data:image/svg+xml;base64,", svgSrc, StringComparison.Ordinal);
        string decodedSvg = Encoding.UTF8.GetString(Convert.FromBase64String(svgSrc["data:image/svg+xml;base64,".Length..]));
        Assert.DoesNotContain("onload", decodedSvg, StringComparison.OrdinalIgnoreCase);

        // Execution via RunCellAsync, RunAllCellsAsync, and OnGlobalShortcut("run-cell-advance") must ALL be blocked
        Assert.Null(await workspace.RunCellAsync("evil-cell-1"));
        Assert.True(workspace.StatusIsError);
        await workspace.RunAllCellsAsync();
        Assert.True(workspace.StatusIsError);
        await cut.Instance.OnGlobalShortcut("run-cell-advance");
        Assert.True(workspace.StatusIsError);
        Assert.Empty(workspace.Variables);

        // Also confirm .glnb deserialization defaults to untrusted & sanitized
        string hostileGlnb = NotebookSerializer.SerializeGlnb(new NotebookDocument
        {
            Title = "Evil GLNB",
            Cells =
            [
                new NotebookCell
                {
                    Id = "g1",
                    Kind = CellKind.CSharp,
                    Source = "int x = 1;",
                    LastResult = new CellExecutionResult(
                        1, true, "",
                        [new NotebookOutput(NotebookMimeTypes.TextHtml, "<script>alert(1)</script><p>ok</p>")],
                        [], null, null, 1.0, 0, [])
                }
            ]
        });
        NotebookDocument glnbDoc = NotebookSerializer.DeserializeGlnb(hostileGlnb);
        Assert.False(glnbDoc.IsTrusted);
        Assert.True(glnbDoc.Cells[0].LastResult!.Outputs[0].IsUntrusted);
        Assert.DoesNotContain("<script", glnbDoc.Cells[0].LastResult!.Outputs[0].Content, StringComparison.OrdinalIgnoreCase);

        // Explicit trust click removes banner and enables execution
        cut.Find("[data-testid='notebook-trust-btn']").Click();
        Assert.True(imported.IsTrusted);
        Assert.Empty(cut.FindAll("[data-testid='notebook-trust-banner']"));

        var res = await workspace.RunCellAsync("evil-cell-1");
        Assert.NotNull(res);
        Assert.True(res!.Success);
    }
}
