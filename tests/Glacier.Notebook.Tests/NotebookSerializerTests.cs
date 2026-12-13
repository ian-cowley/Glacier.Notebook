using System;
using System.IO;
using Glacier.Notebook.Core.Format;
using Glacier.Notebook.Core.Models;
using Xunit;

namespace Glacier.Notebook.Tests;

[Trait("Category", "Unit")]
public sealed class NotebookSerializerTests
{
    [Fact]
    public void Glnb_RoundTrip_PreservesCellsOutputsAndTelemetry()
    {
        var doc = new NotebookDocument
        {
            Title = "Telemetry Test",
            Cells =
            [
                new NotebookCell
                {
                    Id = "cell-md-1",
                    Kind = CellKind.Markdown,
                    Source = "# Overview"
                },
                new NotebookCell
                {
                    Id = "cell-cs-2",
                    Kind = CellKind.CSharp,
                    Source = "int x = 10;\nx * 2",
                    ExecutionCount = 1,
                    LastResult = new CellExecutionResult(
                        ExecutionOrder: 1,
                        Success: true,
                        StdOut: "hello",
                        Outputs: [new NotebookOutput(NotebookMimeTypes.TextPlain, "20", "20")],
                        Diagnostics: [],
                        ErrorMessage: null,
                        StackTrace: null,
                        ElapsedMs: 1.75,
                        AllocatedBytes: 1024,
                        Variables: [])
                },
                new NotebookCell
                {
                    Id = "cell-sql-3",
                    Kind = CellKind.Sql,
                    Source = "SELECT * FROM items;"
                }
            ]
        };

        string json = NotebookSerializer.SerializeGlnb(doc);
        NotebookDocument restored = NotebookSerializer.DeserializeAuto(json, "test.glnb");

        Assert.Equal("Telemetry Test", restored.Title);
        Assert.Equal(3, restored.Cells.Count);
        Assert.Equal(CellKind.Markdown, restored.Cells[0].Kind);
        Assert.Equal(CellKind.CSharp, restored.Cells[1].Kind);
        Assert.Equal(1, restored.Cells[1].ExecutionCount);
        Assert.NotNull(restored.Cells[1].LastResult);
        Assert.Equal(1.75, restored.Cells[1].LastResult!.ElapsedMs);
        Assert.Equal(1024, restored.Cells[1].LastResult!.AllocatedBytes);
        Assert.Equal("20", restored.Cells[1].LastResult!.Outputs[0].Content);
        Assert.Equal(CellKind.Sql, restored.Cells[2].Kind);
    }

    [Fact]
    public void Ipynb_ExportAndImport_RoundTripsAllOutputMimesAndErrors()
    {
        var doc = new NotebookDocument
        {
            Title = "Jupyter Bridge",
            Cells =
            [
                new NotebookCell { Kind = CellKind.Markdown, Source = "## Header" },
                new NotebookCell
                {
                    Kind = CellKind.CSharp,
                    Source = "Console.WriteLine(\"hi\");",
                    ExecutionCount = 1,
                    LastResult = new CellExecutionResult(
                        1, true, "hi",
                        [
                            new NotebookOutput(NotebookMimeTypes.TextHtml, "<b>42</b>", "42", JsonData: "{\"ok\":true}"),
                            new NotebookOutput(NotebookMimeTypes.ImageSvg, "<svg></svg>", "[svg]"),
                            new NotebookOutput(NotebookMimeTypes.ImagePngBase64, "iVBORw0KGgo=", "[png]"),
                            new NotebookOutput(NotebookMimeTypes.TextPlain, "plain", "plain")
                        ],
                        [], null, null, 2.5, 512, [])
                },
                new NotebookCell
                {
                    Kind = CellKind.CSharp,
                    Source = "throw new Exception(\"boom\");",
                    ExecutionCount = 2,
                    LastResult = new CellExecutionResult(
                        2, false, "", [], [], "boom", "at Cell2", 0.5, 0, [])
                },
                new NotebookCell
                {
                    Kind = CellKind.Sql,
                    Source = "SELECT 1 AS ok;"
                }
            ]
        };

        string ipynbJson = NotebookSerializer.ExportIpynb(doc);
        Assert.Contains("\"nbformat\": 4", ipynbJson);
        Assert.Contains("\"nbformat_minor\": 5", ipynbJson);
        Assert.Contains("%%sql", ipynbJson);

        NotebookDocument imported = NotebookSerializer.DeserializeAuto(ipynbJson, "sample.ipynb");
        Assert.Equal(4, imported.Cells.Count);
        Assert.Equal(CellKind.Markdown, imported.Cells[0].Kind);
        Assert.Equal(CellKind.CSharp, imported.Cells[1].Kind);
        Assert.Equal("hi", imported.Cells[1].LastResult!.StdOut);
        Assert.Equal(4, imported.Cells[1].LastResult!.Outputs.Count);
        Assert.Equal(NotebookMimeTypes.TextHtml, imported.Cells[1].LastResult!.Outputs[0].MimeType);
        Assert.Equal(NotebookMimeTypes.ImageSvg, imported.Cells[1].LastResult!.Outputs[1].MimeType);
        Assert.Equal(NotebookMimeTypes.ImagePngBase64, imported.Cells[1].LastResult!.Outputs[2].MimeType);
        Assert.Equal(NotebookMimeTypes.TextPlain, imported.Cells[1].LastResult!.Outputs[3].MimeType);
        Assert.False(imported.Cells[2].LastResult!.Success);
        Assert.Equal("boom", imported.Cells[2].LastResult!.ErrorMessage);
        Assert.Equal(CellKind.Sql, imported.Cells[3].Kind);
        Assert.Equal("SELECT 1 AS ok;", imported.Cells[3].Source);
    }

    [Fact]
    public void Ipynb_ImportsSingleStringSource_RawCell_HashBangSql_And_RejectsEmpty()
    {
        Assert.Throws<ArgumentException>(() => NotebookSerializer.DeserializeGlnb("  "));
        Assert.Throws<ArgumentException>(() => NotebookSerializer.ImportIpynb("  "));
        Assert.Throws<InvalidDataException>(() => NotebookSerializer.DeserializeGlnb("null"));
        Assert.Throws<InvalidDataException>(() => NotebookSerializer.ImportIpynb("null"));

        string externalIpynb = """
            {
              "nbformat": 4,
              "nbformat_minor": 5,
              "metadata": {},
              "cells": [
                { "cell_type": "raw", "source": "raw block" },
                { "cell_type": "code", "source": "#!sql\nSELECT 42;", "outputs": [] },
                { "cell_type": "code", "source": "", "outputs": [] }
              ]
            }
            """;

        NotebookDocument parsed = NotebookSerializer.DeserializeAuto(externalIpynb);
        Assert.Equal("Imported Jupyter Notebook", parsed.Title);
        Assert.Equal(3, parsed.Cells.Count);
        Assert.Equal(CellKind.Markdown, parsed.Cells[0].Kind);
        Assert.Equal(CellKind.Sql, parsed.Cells[1].Kind);
        Assert.Equal("SELECT 42;", parsed.Cells[1].Source);
        Assert.Equal(CellKind.CSharp, parsed.Cells[2].Kind);
    }
}
