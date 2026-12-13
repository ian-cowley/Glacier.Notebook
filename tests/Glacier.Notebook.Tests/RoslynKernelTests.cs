using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Glacier.Notebook.Core.Kernel;
using Glacier.Notebook.Core.Models;
using Glacier.Polaris;
using Glacier.Polaris.Data;
using Xunit;

namespace Glacier.Notebook.Tests;

[Trait("Category", "Unit")]
public sealed class RoslynKernelTests : IDisposable
{
    private readonly RoslynNotebookKernel _kernel = new();

    public void Dispose() => _kernel.Dispose();

    [Fact]
    public async Task MultiCell_TopLevelVariables_And_SessionState_PersistAcrossCells()
    {
        var r1 = await _kernel.ExecuteCSharpAsync("""
            var baseVal = 21;
            string label = "Glacier";
            State.Set("factor", 2);
            Console.WriteLine($"Boot:{label}");
            """);

        Assert.True(r1.Success, r1.ErrorMessage);
        Assert.Equal(1, r1.ExecutionOrder);
        Assert.Equal("Boot:Glacier", r1.StdOut);
        Assert.Contains(r1.Variables, v => v.Name == "baseVal" && v.TypeName == "int" && v.Preview == "21");
        Assert.Contains(r1.Variables, v => v.Name == "label" && v.TypeName == "string");
        Assert.Contains(r1.Variables, v => v.Name == "factor" && v.Preview == "2");

        var r2 = await _kernel.ExecuteCSharpAsync("""
            int computed = baseVal * State.Get<int>("factor");
            Set("directKey", 99);
            Print($"Direct:{Get<int>("directKey")}");
            Display(computed, title: "Computed");
            computed + 1
            """);

        Assert.True(r2.Success, r2.ErrorMessage);
        Assert.Equal(2, r2.ExecutionOrder);
        Assert.Equal("Direct:99", r2.StdOut);
        Assert.Equal(2, r2.Outputs.Count);
        Assert.Equal("42", r2.Outputs[0].Content);
        Assert.Equal("Computed", r2.Outputs[0].Title);
        Assert.Equal("43", r2.Outputs[1].Content);
        Assert.True(r2.ElapsedMs >= 0);
    }

    [Fact]
    public async Task MultiCell_UserDefinedType_And_AsyncAwait_PersistAcrossCells()
    {
        var r1 = await _kernel.ExecuteCSharpAsync("""
            public record TradeTick(string Symbol, double Price);
            var tick = new TradeTick("BTC", 98500.5);
            await Task.Delay(5);
            """);
        Assert.True(r1.Success, r1.ErrorMessage);

        var r2 = await _kernel.ExecuteCSharpAsync("""
            Console.Write('A');
            Console.Write(new[] { 'B', 'C' }, 0, 2);
            Console.Out.Flush();
            $"{tick.Symbol}:{tick.Price:F1}"
            """);
        Assert.True(r2.Success, r2.ErrorMessage);
        Assert.Equal("ABC", r2.StdOut);
        Assert.Single(r2.Outputs);
        Assert.Equal("BTC:98500.5", r2.Outputs[0].Content);
    }

    [Fact]
    public async Task CompilerDiagnostics_ReportErrorsAndWarnings_WithExactCoordinates()
    {
        var ok = await _kernel.ExecuteCSharpAsync("int stable = 77;");
        Assert.True(ok.Success);

        var warn = await _kernel.ExecuteCSharpAsync("void Helper() { int unusedLocal = 5; }\nstable");
        Assert.True(warn.Success);
        Assert.Contains(warn.Diagnostics, d => d.Id == "CS0219" && d.Severity == "Warning");

        var bad = await _kernel.ExecuteCSharpAsync("int x = 1;\nint y = missingSymbol;");
        Assert.False(bad.Success);
        Assert.NotEmpty(bad.Diagnostics);
        var err = Assert.Single(bad.Diagnostics, d => d.Severity == "Error");
        Assert.Equal(2, err.StartLine);
        Assert.True(err.StartColumn >= 9);

        var followUp = await _kernel.ExecuteCSharpAsync("stable + 3");
        Assert.True(followUp.Success, followUp.ErrorMessage);
        Assert.Equal("80", followUp.Outputs[0].Content);
    }

    [Fact]
    public async Task RuntimeException_ReturnsCleanErrorOutput()
    {
        var res = await _kernel.ExecuteCSharpAsync("""
            int zero = 0;
            int boom = 10 / zero;
            """);

        Assert.False(res.Success);
        Assert.NotNull(res.ErrorMessage);
        Assert.Single(res.Outputs);
        Assert.Contains("DivideByZeroException", res.Outputs[0].Content);
    }

    [Fact]
    public async Task CooperativeCancellation_And_KernelInterrupt_Work()
    {
        _kernel.Interrupt(); // Safe no-op when idle

        using var cts = new CancellationTokenSource();
        var task = _kernel.ExecuteCSharpAsync("""
            await Task.Delay(5000, CancellationToken);
            42
            """, cts.Token);

        await Task.Delay(80);
        cts.Cancel();

        var res = await task;
        Assert.False(res.Success);
        Assert.Contains("cancel", res.ErrorMessage ?? string.Empty, StringComparison.OrdinalIgnoreCase);

        var task2 = _kernel.ExecuteCSharpAsync("await Task.Delay(5000, CancellationToken);");
        await Task.Delay(80);
        _kernel.Interrupt();
        var res2 = await task2;
        Assert.False(res2.Success);
    }

    [Fact]
    public async Task ExecutionTelemetry_MeasuresAllocationDelta()
    {
        var res = await _kernel.ExecuteCSharpAsync("""
            var arr = new byte[4096];
            arr[0] = 42;
            arr.Length
            """);

        Assert.True(res.Success, res.ErrorMessage);
        Assert.True(res.AllocatedBytes >= 4096);
    }

    [Fact]
    public async Task RestartAsync_And_ExecuteCellAsync_DispatchAllKinds()
    {
        var csCell = new NotebookCell { Kind = CellKind.CSharp, Source = "int secretVal = 999;" };
        var r1 = await _kernel.ExecuteCellAsync(csCell);
        Assert.True(r1.Success);
        Assert.Equal(1, csCell.ExecutionCount);
        Assert.True(_kernel.Session.Contains("secretVal"));

        var mdCell = new NotebookCell { Kind = CellKind.Markdown, Source = "# Notes" };
        var rMd = await _kernel.ExecuteCellAsync(mdCell);
        Assert.True(rMd.Success);

        await _kernel.RestartAsync();
        Assert.False(_kernel.Session.Contains("secretVal"));
        Assert.Equal(0, _kernel.ExecutionCounter);

        var r2 = await _kernel.ExecuteCSharpAsync("secretVal");
        Assert.False(r2.Success);
        Assert.Equal(1, r2.ExecutionOrder);
    }

    [Fact]
    public void NotebookSessionState_CoversTypedGetSetTryGetAndFormatting()
    {
        var state = new NotebookSessionState();
        Assert.Throws<ArgumentException>(() => state.Set(" ", 1));
        Assert.Throws<ArgumentException>(() => state.Set("", (object?)null));
        Assert.Throws<KeyNotFoundException>(() => state.Get<int>("missing"));

        state.Set<string?>("nullableStr", null);
        Assert.Null(state.Get<string?>("nullableStr"));
        Assert.Throws<InvalidCastException>(() => state.Get<int>("nullableStr"));
        Assert.True(state.TryGet<string?>("nullableStr", out string? sVal));
        Assert.Null(sVal);
        Assert.False(state.TryGet<int>("nullableStr", out _));
        Assert.False(state.TryGet<int>("missing", out _));

        state.Set("numStr", "42");
        Assert.Equal(42, state.Get<int>("numStr"));
        Assert.Equal("42", state.GetRaw("numStr"));
        Assert.Null(state.GetRaw("missing"));
        Assert.True(state.TryGetRaw("numStr", out object? rawVal));
        Assert.Equal("42", rawVal);
        Assert.False(state.TryGetRaw("missing", out _));

        state.Set("l", 10L);
        state.Set("f", 1.5f);
        state.Set("d", 2.5);
        state.Set("dec", 3.5m);
        state.Set("b", true);
        state.Set("bf", false);
        state.Set("obj", (object)new Dictionary<string, int> { ["a"] = 1 });
        state.Set("longStr", new string('x', 90));
        state.Set("arr", new[] { 1, 2, 3 });
        state.Set("list", new List<string> { "a", "b" });
        state.Set("series", new Int32Series("col", new[] { 1, 2 }));
        var disposedDf = new DataFrame(new ISeries[] { new Int32Series("x", new[] { 1 }) });
        disposedDf.Dispose();
        state.Set("disposedDf", disposedDf);

        var snapshots = state.CaptureSnapshots();
        Assert.Contains(snapshots, s => s.Name == "longStr" && s.Preview.EndsWith("...\""));
        Assert.Contains(snapshots, s => s.Name == "disposedDf" && s.IsDataFrame && s.RowCount == 0);
        Assert.Contains(snapshots, s => s.Name == "series" && s.Preview.Contains("col: int[2]"));
        Assert.Contains(snapshots, s => s.Name == "list" && s.TypeName == "List<string>");
        Assert.Contains(snapshots, s => s.Name == "arr" && s.TypeName == "int[]");

        Assert.True(state.Remove("arr"));
        Assert.False(state.Remove("arr"));
        state.Clear();
        Assert.Empty(state.CaptureSnapshots());

        // Cover ConsoleCaptureRouter Write/WriteLine/Encoding
        var sw = new System.IO.StringWriter();
        using (ConsoleCaptureRouter.BeginScope(sw))
        {
            Assert.NotNull(Console.Out.Encoding);
            Console.Write("hi-");
            Console.WriteLine("there");
        }
        Assert.Contains("hi-there", sw.ToString());
    }

    [Fact]
    public async Task Dispose_PreventsSubsequentExecution()
    {
        using var local = new RoslynNotebookKernel();
        local.Dispose();
        local.Dispose();
        await Assert.ThrowsAsync<ObjectDisposedException>(() => local.ExecuteCSharpAsync("1 + 1"));
        await Assert.ThrowsAsync<ObjectDisposedException>(() => local.ExecuteSqlAsync("SELECT 1"));
        Assert.Throws<ObjectDisposedException>(() => local.ExecuteMarkdown("# hi"));
        await Assert.ThrowsAsync<ObjectDisposedException>(() => local.RestartAsync());
    }
}
