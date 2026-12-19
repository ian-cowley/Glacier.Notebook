using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Bunit;
using Glacier.Notebook.App.Components;
using Glacier.Notebook.App.Components.Shared;
using Glacier.Notebook.App.Services;
using Glacier.Notebook.Core.Models;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Glacier.Notebook.Tests;

[Trait("Category", "UI")]
public sealed class NotebookUiTests
{
    private static (TestContext Ctx, NotebookWorkspaceService Workspace) CreateTestContext()
    {
        var ctx = new TestContext();
        ctx.JSInterop.Mode = JSRuntimeMode.Loose;
        var workspace = new NotebookWorkspaceService();
        ctx.Services.AddSingleton(workspace);
        return (ctx, workspace);
    }

    [Fact]
    public void NotebookMain_RendersBrandMark_Starters_And_EmptyStateOnboarding()
    {
        var (ctx, workspace) = CreateTestContext();
        using var bunit = ctx;
        var cut = bunit.RenderComponent<NotebookMain>();

        Assert.NotNull(cut.Find("svg.gn-crest"));
        Assert.NotNull(cut.Find("[data-testid='starter-01-quickstart']"));
        Assert.NotNull(cut.Find("[data-testid='starter-05-full-stack']"));
        Assert.Equal("dark", cut.Find("[data-testid='notebook-shell']").GetAttribute("data-theme"));

        foreach (var cell in workspace.ActiveNotebook.Cells.ToList())
        {
            cut.Find($"[data-testid='cell-delete-btn-{cell.Id}']").Click();
        }

        Assert.NotNull(cut.Find("[data-testid='onboarding-empty-state']"));
        cut.Find("[data-testid='onboarding-add-csharp']").Click();
        Assert.Single(workspace.ActiveNotebook.Cells);

        // Also test onboarding Quickstart & Help buttons on a fresh empty notebook
        cut.Find("[data-testid='new-notebook-btn']").Click();
        Assert.NotNull(cut.Find("[data-testid='onboarding-empty-state']"));
        cut.Find("[data-testid='onboarding-open-help']").Click();
        Assert.NotNull(cut.Find("[data-testid='help-drawer']"));
        cut.Find("[data-testid='help-close-btn']").Click();
        cut.Find("[data-testid='onboarding-load-quickstart']").Click();
        Assert.NotEmpty(workspace.ActiveNotebook.Cells);
    }

    [Fact]
    public void NotebookMain_RunCell_UpdatesTelemetry_Output_And_VariableInspector()
    {
        var (ctx, workspace) = CreateTestContext();
        using var bunit = ctx;
        var cut = bunit.RenderComponent<NotebookMain>();

        var csharpCell = workspace.ActiveNotebook.Cells.First(c => c.Kind == CellKind.CSharp);
        cut.Find($"[data-testid='cell-run-btn-{csharpCell.Id}']").Click();

        cut.WaitForAssertion(() =>
        {
            var telemetry = cut.Find($"[data-testid='cell-telemetry-{csharpCell.Id}']");
            Assert.Contains("OK", telemetry.TextContent);
            Assert.Contains("ms", telemetry.TextContent);
            Assert.NotNull(cut.Find("[data-testid='var-item-project']"));
            Assert.NotNull(cut.Find("[data-testid='var-item-majorVersion']"));
        });

        // Edit title and cell source, switch kind, clear output
        cut.Find("[data-testid='notebook-title-input']").Change("Renamed NB");
        Assert.Equal("Renamed NB", workspace.ActiveNotebook.Title);

        cut.Find($"[data-testid='cell-editor-{csharpCell.Id}']").Input("int edited = 123; edited");
        Assert.Equal("int edited = 123; edited", csharpCell.Source);

        cut.Find($"[data-testid='cell-clear-btn-{csharpCell.Id}']").Click();
        Assert.Null(csharpCell.LastResult);
    }

    [Fact]
    public async Task NotebookMain_AddReorderSwitchKind_And_GlobalShortcuts_Work()
    {
        var (ctx, workspace) = CreateTestContext();
        using var bunit = ctx;
        var cut = bunit.RenderComponent<NotebookMain>();

        int initialCount = workspace.ActiveNotebook.Cells.Count;
        cut.Find("[data-testid='toolbar-add-sql']").Click();
        cut.Find("[data-testid='toolbar-add-markdown']").Click();
        cut.Find("[data-testid='toolbar-add-csharp']").Click();
        Assert.Equal(initialCount + 3, workspace.ActiveNotebook.Cells.Count);

        var added = workspace.ActiveCell!;
        cut.Find($"[data-testid='cell-kind-select-{added.Id}']").Change(CellKind.Sql.ToString());
        Assert.Equal(CellKind.Sql, added.Kind);

        int idxBefore = workspace.ActiveNotebook.Cells.IndexOf(added);
        cut.Find($"[data-testid='cell-up-btn-{added.Id}']").Click();
        Assert.Equal(idxBefore - 1, workspace.ActiveNotebook.Cells.IndexOf(added));
        cut.Find($"[data-testid='cell-down-btn-{added.Id}']").Click();
        Assert.Equal(idxBefore, workspace.ActiveNotebook.Cells.IndexOf(added));

        // Add below via cell action button
        cut.Find($"[data-testid='cell-add-below-btn-{added.Id}']").Click();
        Assert.Equal(initialCount + 4, workspace.ActiveNotebook.Cells.Count);

        // Invoke global shortcuts on NotebookMain instance
        await cut.Instance.OnGlobalShortcut("toggle-help");
        Assert.True(workspace.IsHelpDrawerOpen);
        await cut.Instance.OnGlobalShortcut("escape");
        Assert.False(workspace.IsHelpDrawerOpen);

        workspace.UpdateCellSource(added.Id, "SELECT 1;");
        workspace.SelectCell(added.Id);
        await cut.Instance.OnGlobalShortcut("move-cell-up");
        await cut.Instance.OnGlobalShortcut("move-cell-down");
        await cut.Instance.OnGlobalShortcut("run-cell");
        await cut.Instance.OnGlobalShortcut("run-cell-advance");
        await cut.InvokeAsync(() => cut.Find("[data-testid='toolbar-run-cell']").ClickAsync(new()));
    }

    [Fact]
    public void NotebookMain_ThemeToggle_And_AllAccentPresets_FollowContract()
    {
        var (ctx, workspace) = CreateTestContext();
        using var bunit = ctx;
        var cut = bunit.RenderComponent<NotebookMain>();

        Assert.Equal(["cyan", "emerald", "amber", "violet", "rose"], NotebookThemeService.Presets.Select(p => p.Id));
        Assert.Equal("cyan", NotebookThemeService.NormalizePresetId(null));
        Assert.Equal("cyan", NotebookThemeService.NormalizePresetId("glacial"));
        Assert.Equal("cyan", NotebookThemeService.NormalizePresetId("ice"));
        Assert.Equal("cyan", NotebookThemeService.NormalizePresetId("glacial-cyan"));
        Assert.Equal("cyan", NotebookThemeService.NormalizePresetId("unknown-preset"));

        cut.Find("[data-testid='toolbar-theme-toggle']").Click();
        Assert.Equal("light", workspace.Theme);
        Assert.Equal("light", cut.Find("[data-testid='notebook-shell']").GetAttribute("data-theme"));

        foreach (var preset in NotebookThemeService.Presets)
        {
            cut.Find($"[data-testid='accent-swatch-{preset.Id}']").Click();
            Assert.Equal(preset.Id, workspace.AccentPresetId);
            var darkVars = NotebookThemeService.GetCssVariables(preset.Id, isLightTheme: false);
            var lightVars = NotebookThemeService.GetCssVariables(preset.Id, isLightTheme: true);
            Assert.Equal(4, darkVars.Count);
            Assert.Equal(4, lightVars.Count);
        }

        // Verify monochrome GlacierBrandMark variant renders cleanly
        var mark = ctx.RenderComponent<GlacierBrandMark>(p => p
            .Add(x => x.Monochrome, true)
            .Add(x => x.CssClass, "extra-cls")
            .Add(x => x.SizePx, 24));
        Assert.Contains("extra-cls", mark.Markup);
    }

    [Fact]
    public void HelpDrawer_Opens_FiltersBySearch_ShowsEmptyState_And_InsertsSnippet()
    {
        var (ctx, workspace) = CreateTestContext();
        using var bunit = ctx;
        var cut = bunit.RenderComponent<NotebookMain>();

        Assert.Empty(cut.FindAll("[data-testid='help-drawer']"));
        cut.Find("[data-testid='toolbar-help-btn']").Click();
        Assert.NotNull(cut.Find("[data-testid='help-drawer']"));

        cut.Find("[data-testid='help-search-input']").Input("no_match_zzz_123");
        Assert.NotNull(cut.Find("[data-testid='help-empty-search']"));

        cut.Find("[data-testid='help-search-input']").Input("Polaris");
        Assert.NotNull(cut.Find("[data-testid='help-api-card-polaris']"));
        Assert.Empty(cut.FindAll("[data-testid='help-api-card-plot']"));

        int beforeCells = workspace.ActiveNotebook.Cells.Count;
        cut.Find("[data-testid='insert-snippet-polaris']").Click();

        Assert.Equal(beforeCells + 1, workspace.ActiveNotebook.Cells.Count);
        Assert.Contains("new DataFrame", workspace.ActiveCell!.Source);
        Assert.Empty(cut.FindAll("[data-testid='help-drawer']"));

        // Inserting into an empty active cell of matching kind reuses that cell
        var emptyCSharp = workspace.AddCell(CellKind.CSharp, "");
        workspace.InsertSnippetIntoCell(CellKind.CSharp, "// reused");
        Assert.Equal("// reused", emptyCSharp.Source);
    }

    [Fact]
    public async Task NotebookMain_RunAll_PlotPngPlainDiagError_Restart_And_ImportExport_Work()
    {
        var (ctx, workspace) = CreateTestContext();
        using var bunit = ctx;
        var cut = bunit.RenderComponent<NotebookMain>();

        cut.Find("[data-testid='starter-03-glacier-plot']").Click();
        Assert.Contains("Glacier.Plot", workspace.ActiveNotebook.Title);

        // Select first notebook via NotebookSidebar explorer button
        string firstId = workspace.OpenNotebooks[0].Id;
        cut.Find($"[data-testid='explorer-nb-{firstId}']").Click();
        Assert.Equal(firstId, workspace.ActiveNotebook.Id);

        // Switch to Starter 02 and Run All
        cut.Find("[data-testid='starter-02-polars-sql']").Click();
        cut.Find("[data-testid='toolbar-run-all']").Click();
        cut.WaitForAssertion(() =>
        {
            Assert.False(workspace.IsExecutingAll);
            Assert.NotNull(cut.Find("[data-testid='var-item-trades']"));
            var sqlCell = workspace.ActiveNotebook.Cells.First(c => c.Kind == CellKind.Sql);
            Assert.NotNull(sqlCell.LastResult);
            Assert.True(sqlCell.LastResult!.Success);
            Assert.Contains("BTC", sqlCell.LastResult!.Outputs[0].Content);
        });

        // Test PNG framebuffer output, compile error diagnostics, and runtime exception rendering
        var pngCell = workspace.AddCell(CellKind.CSharp, "using (var fb = new LinearFramebuffer(4, 4)) { Display(fb, \"Mini\"); }");
        var errCell = workspace.AddCell(CellKind.CSharp, "int bad = missingIdent;");
        var runExCell = workspace.AddCell(CellKind.CSharp, "throw new InvalidOperationException(\"boom\");");

        cut.Find($"[data-testid='cell-run-btn-{pngCell.Id}']").Click();
        cut.Find($"[data-testid='cell-run-btn-{errCell.Id}']").Click();
        cut.Find($"[data-testid='cell-run-btn-{runExCell.Id}']").Click();

        cut.WaitForAssertion(() =>
        {
            Assert.NotNull(pngCell.LastResult);
            Assert.Contains("data:image/png;base64", cut.Find($"[data-testid='cell-output-{pngCell.Id}']").InnerHtml);
            Assert.NotNull(cut.Find($"[data-testid='cell-diagnostics-{errCell.Id}']"));
            Assert.False(runExCell.LastResult!.Success);
        });

        // Export & Import round-trip + InputFile upload
        cut.Find("[data-testid='toolbar-export-glnb']").Click();
        cut.Find("[data-testid='toolbar-export-ipynb']").Click();
        string ipynb = workspace.ExportActiveIpynb();
        var imported = workspace.ImportNotebookText(ipynb, "roundtrip.ipynb");
        Assert.Equal("roundtrip", imported.Title);

        var inputFile = cut.FindComponent<InputFile>();
        var stubFile = new StubBrowserFile("uploaded.glnb", Encoding.UTF8.GetBytes(workspace.ExportActiveGlnb()));
        await cut.InvokeAsync(() => inputFile.Instance.OnChange.InvokeAsync(new InputFileChangeEventArgs(new[] { stubFile })));

        // Interrupt and Restart Kernel
        cut.Find("[data-testid='toolbar-interrupt']").Click();
        cut.Find("[data-testid='toolbar-restart']").Click();
        cut.WaitForAssertion(() =>
        {
            Assert.Empty(workspace.Variables);
            Assert.NotNull(cut.Find("[data-testid='variable-inspector-empty']"));
        });

        // Cover RunAll failure short-circuit, missing cell id, warning/MB telemetry rendering, and Program helpers
        var failCell = workspace.AddCell(CellKind.CSharp, "int bad = nope;");
        await cut.Find("[data-testid='toolbar-run-all']").ClickAsync(new());
        Assert.True(workspace.StatusIsError);
        Assert.Null(await workspace.RunCellAsync("nonexistent-id"));

        var warnCell = workspace.AddCell(CellKind.CSharp, "void H() { int u = 1; }");
        warnCell.LastResult = new CellExecutionResult(
            99, true, "", [], [new CellDiagnostic("Warning", "CS0219", "unused", 1, 16, 1, 17)], null, null, 1.0, 2 * 1024 * 1024, []);
        var plainErrCell = workspace.AddCell(CellKind.CSharp, "throw new Exception();");
        plainErrCell.LastResult = new CellExecutionResult(
            100, false, "", [], [], "Synthetic Error", "at Line 1", 1.0, 0, []);
        workspace.SelectCell(plainErrCell.Id);

        Assert.Contains("2.00 MB", cut.Find($"[data-testid='cell-telemetry-{warnCell.Id}']").TextContent);
        Assert.Contains("Synthetic Error", cut.Find($"[data-testid='cell-output-{plainErrCell.Id}']").InnerHtml);

        var builder = Glacier.Notebook.App.Program.BuildAppBuilder(Array.Empty<string>());
        Assert.NotNull(builder);
        int flag = 0;
        var disposableSpy = new DisposableSpy();
        Glacier.Notebook.App.Program.DisposeServicesOnceCore(disposableSpy, ref flag);
        Glacier.Notebook.App.Program.DisposeServicesOnceCore(disposableSpy, ref flag);
        Assert.Equal(1, disposableSpy.DisposedCount);
        Glacier.Notebook.App.Program.WriteCrashLogSafe(Path.GetTempPath(), "glacier_nb_test.log", "test entry");

        workspace.Dispose();
    }

    [Fact]
    public async Task NotebookMain_ReactiveDagToggle_Pills_StaleFlag_And_DownstreamCascade_Work()
    {
        var (ctx, workspace) = CreateTestContext();
        using var bunit = ctx;
        var cut = bunit.RenderComponent<NotebookMain>();

        workspace.CreateEmptyNotebook("DAG Test");
        var producer = workspace.AddCell(CellKind.CSharp, "int factor = 2;");
        var mid = workspace.AddCell(CellKind.CSharp, "int doubled = factor * 5;\nvar df = new DataFrame(new ISeries[] { new Int32Series(\"v\", [doubled]) });");
        var sql = workspace.AddCell(CellKind.Sql, "SELECT v FROM df;");

        var modeBtn = cut.Find("[data-testid='toolbar-exec-mode']");
        Assert.Equal("Reactive DAG", modeBtn.TextContent.Trim());
        Assert.False(string.IsNullOrWhiteSpace(modeBtn.GetAttribute("aria-label")));

        // Verify dependency edge pills
        Assert.Contains("Out", cut.Find($"[data-testid='cell-dag-pill-{producer.Id}']").TextContent);
        Assert.Contains("In", cut.Find($"[data-testid='cell-dag-pill-{sql.Id}']").TextContent);

        // Run producer in Reactive DAG mode -> cascades through mid and sql
        await cut.InvokeAsync(() => cut.Find($"[data-testid='cell-run-btn-{producer.Id}']").ClickAsync(new MouseEventArgs()));
        cut.WaitForAssertion(() =>
        {
            Assert.NotNull(sql.LastResult);
            Assert.True(sql.LastResult!.Success);
            Assert.Contains("10", cut.Find($"[data-testid='cell-output-{sql.Id}']").InnerHtml);
        });

        // Update producer and re-run -> downstream automatically updates to 35
        cut.Find($"[data-testid='cell-editor-{producer.Id}']").Input("int factor = 7;");
        await cut.InvokeAsync(() => cut.Find($"[data-testid='cell-run-btn-{producer.Id}']").ClickAsync(new MouseEventArgs()));
        cut.WaitForAssertion(() =>
        {
            Assert.Contains("35", cut.Find($"[data-testid='cell-output-{sql.Id}']").InnerHtml);
        });

        // Verify Stale badge rendering when IsStale is set
        sql.IsStale = true;
        cut.Render();
        Assert.Equal("Stale", cut.Find($"[data-testid='cell-stale-pill-{sql.Id}']").TextContent.Trim());
        sql.IsStale = false;

        // Toggle to Linear mode -> editing and running producer does NOT cascade to sql
        cut.Find("[data-testid='toolbar-exec-mode']").Click();
        Assert.Equal(NotebookExecutionMode.Linear, workspace.ExecutionMode);
        Assert.Equal("Linear", cut.Find("[data-testid='toolbar-exec-mode']").TextContent.Trim());

        cut.Find($"[data-testid='cell-editor-{producer.Id}']").Input("int factor = 99;");
        await cut.InvokeAsync(() => cut.Find($"[data-testid='cell-run-btn-{producer.Id}']").ClickAsync(new MouseEventArgs()));
        Assert.Contains("35", cut.Find($"[data-testid='cell-output-{sql.Id}']").InnerHtml);

        // Toggle back to Reactive DAG and verify Cycle pill rendering
        cut.Find("[data-testid='toolbar-exec-mode']").Click();
        Assert.Equal(NotebookExecutionMode.ReactiveDag, workspace.ExecutionMode);
        var cycA = workspace.AddCell(CellKind.CSharp, "int cycX = cycY + 1;");
        var cycB = workspace.AddCell(CellKind.CSharp, "int cycY = cycX + 1;");
        cut.Render();
        Assert.Equal("Cycle", cut.Find($"[data-testid='cell-dag-pill-{cycA.Id}']").TextContent.Trim());
        Assert.Equal("Cycle", cut.Find($"[data-testid='cell-dag-pill-{cycB.Id}']").TextContent.Trim());

        workspace.Dispose();
    }

    [Fact]
    public async Task NotebookMain_InteractiveWidgets_SliderDropdownToggleTextInput_CascadeUiAndSql()
    {
        var (ctx, workspace) = CreateTestContext();
        using var bunit = ctx;
        var cut = bunit.RenderComponent<NotebookMain>();

        cut.Find("[data-testid='starter-06-reactive-widgets']").Click();
        await cut.InvokeAsync(() => cut.Find("[data-testid='toolbar-run-all']").ClickAsync(new MouseEventArgs()));

        cut.WaitForAssertion(() =>
        {
            Assert.False(workspace.IsExecutingAll);
            Assert.NotNull(cut.Find("[data-testid='widget-freqHz']"));
            Assert.NotNull(cut.Find("[data-testid='widget-waveMode']"));
            Assert.NotNull(cut.Find("[data-testid='widget-showReference']"));
            Assert.NotNull(cut.Find("[data-testid='widget-chartTitle']"));
        });

        // Verify widget ARIA labels & switch role
        Assert.Equal("switch", cut.Find("[data-testid='widget-input-showReference']").GetAttribute("role"));
        Assert.False(string.IsNullOrWhiteSpace(cut.Find("[data-testid='widget-input-freqHz']").GetAttribute("aria-label")));
        Assert.False(string.IsNullOrWhiteSpace(cut.Find("[data-testid='widget-input-waveMode']").GetAttribute("aria-label")));
        Assert.False(string.IsNullOrWhiteSpace(cut.Find("[data-testid='widget-input-chartTitle']").GetAttribute("aria-label")));

        // Exercise Slider, Dropdown, Toggle, and TextInput two-way reactive cascades
        await cut.InvokeAsync(() => cut.Find("[data-testid='widget-input-freqHz']").ChangeAsync(new Microsoft.AspNetCore.Components.ChangeEventArgs { Value = "8" }));
        cut.WaitForAssertion(() =>
        {
            Assert.Equal("8", cut.Find("[data-testid='widget-value-freqHz']").TextContent.Trim());
            Assert.Contains("8 Hz", cut.Markup);
        });

        await cut.InvokeAsync(() => cut.Find("[data-testid='widget-input-waveMode']").ChangeAsync(new Microsoft.AspNetCore.Components.ChangeEventArgs { Value = "Sine" }));
        cut.WaitForAssertion(() => Assert.Contains("8 Hz · Sine", cut.Markup));

        await cut.InvokeAsync(() => cut.Find("[data-testid='widget-input-showReference']").ChangeAsync(new Microsoft.AspNetCore.Components.ChangeEventArgs { Value = false }));
        cut.WaitForAssertion(() => Assert.Equal("Disabled", cut.Find("[data-testid='widget-value-showReference']").TextContent.Trim()));

        await cut.InvokeAsync(() => cut.Find("[data-testid='widget-input-chartTitle']").ChangeAsync(new Microsoft.AspNetCore.Components.ChangeEventArgs { Value = "Harmonic Sweep" }));
        cut.WaitForAssertion(() => Assert.Contains("Harmonic Sweep", cut.Markup));

        workspace.Dispose();
    }

    [Fact]
    public async Task NotebookMain_RoslynIntelliSense_QuickInfo_LiveDiagnostics_And_Escape_Work()
    {
        var (ctx, workspace) = CreateTestContext();
        using var bunit = ctx;
        var cut = bunit.RenderComponent<NotebookMain>();

        workspace.CreateEmptyNotebook("IntelliSense Test");
        var seedCell = workspace.AddCell(CellKind.CSharp, "int alphaThreshold = 42;");
        await cut.InvokeAsync(() => cut.Find($"[data-testid='cell-run-btn-{seedCell.Id}']").ClickAsync(new MouseEventArgs()));

        var editCell = workspace.AddCell(CellKind.CSharp, "alpha");
        var editor = cut.Find($"[data-testid='cell-editor-{editCell.Id}']");

        // Trigger completions via toolbar button -> verify listbox ARIA + items + Escape dismissal
        await cut.InvokeAsync(() => cut.Find($"[data-testid='cell-intellisense-btn-{editCell.Id}']").ClickAsync(new MouseEventArgs()));
        cut.WaitForAssertion(() =>
        {
            var menu = cut.Find($"[data-testid='cell-completion-menu-{editCell.Id}']");
            Assert.Equal("listbox", menu.GetAttribute("role"));
            Assert.False(string.IsNullOrWhiteSpace(menu.GetAttribute("aria-label")));
            Assert.Contains("alphaThreshold", menu.TextContent);
        });

        await cut.InvokeAsync(() => editor.KeyDownAsync(new KeyboardEventArgs { Key = "ArrowDown" }));
        await cut.InvokeAsync(() => editor.KeyDownAsync(new KeyboardEventArgs { Key = "Escape" }));
        Assert.Empty(cut.FindAll($"[data-testid='cell-completion-menu-{editCell.Id}']"));

        // Re-open and click completion item
        await cut.InvokeAsync(() => editor.KeyDownAsync(new KeyboardEventArgs { CtrlKey = true, Code = "Space", Key = " " }));
        var firstItem = cut.Find($"[data-testid='completion-item-{editCell.Id}-0']");
        await cut.InvokeAsync(() => firstItem.ClickAsync(new MouseEventArgs()));
        Assert.Empty(cut.FindAll($"[data-testid='cell-completion-menu-{editCell.Id}']"));
        Assert.NotEmpty(editCell.Source);

        // Trigger QuickInfo (Ctrl+I) and dismiss with Escape
        editor.Input("alphaThreshold + 1");
        await cut.InvokeAsync(() => editor.KeyDownAsync(new KeyboardEventArgs { CtrlKey = true, Key = "i" }));
        cut.WaitForAssertion(() =>
        {
            var quickInfo = cut.Find($"[data-testid='cell-quickinfo-{editCell.Id}']");
            Assert.Equal("status", quickInfo.GetAttribute("role"));
            Assert.Contains("alphaThreshold", quickInfo.TextContent);
        });
        await cut.InvokeAsync(() => editor.KeyDownAsync(new KeyboardEventArgs { Key = "Escape" }));
        Assert.Empty(cut.FindAll($"[data-testid='cell-quickinfo-{editCell.Id}']"));

        // Live inline diagnostics for C# error and clearing when fixed
        await cut.InvokeAsync(() => editor.InputAsync(new Microsoft.AspNetCore.Components.ChangeEventArgs { Value = "int broken = missingIdent;" }));
        cut.WaitForAssertion(() =>
        {
            var diagBar = cut.Find($"[data-testid='cell-live-diagnostics-{editCell.Id}']");
            Assert.Contains("CS0103", diagBar.TextContent);
        });
        await cut.InvokeAsync(() => editor.InputAsync(new Microsoft.AspNetCore.Components.ChangeEventArgs { Value = "int fixedVar = 1;" }));
        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll($"[data-testid='cell-live-diagnostics-{editCell.Id}']")));

        // Live inline diagnostics for SQL 2.0 syntax error
        var sqlCell = workspace.AddCell(CellKind.Sql, string.Empty);
        await cut.InvokeAsync(() => cut.Find($"[data-testid='cell-editor-{sqlCell.Id}']").InputAsync(new Microsoft.AspNetCore.Components.ChangeEventArgs { Value = "SELECT FROM trades;" }));
        cut.WaitForAssertion(() =>
        {
            var sqlDiag = cut.Find($"[data-testid='cell-live-diagnostics-{sqlCell.Id}']");
            Assert.Contains("SQL0001", sqlDiag.TextContent);
        });

        workspace.Dispose();
    }

    [Fact]
    public async Task NotebookMain_Sql20CteWindow_And_SvgPlot20WebpJpegMimeCells_Render()
    {
        var (ctx, workspace) = CreateTestContext();
        using var bunit = ctx;
        var cut = bunit.RenderComponent<NotebookMain>();

        // 1. SQL 2.0 CTE + Window function rendering
        cut.Find("[data-testid='starter-02-polars-sql']").Click();
        await cut.InvokeAsync(() => cut.Find("[data-testid='toolbar-run-all']").ClickAsync(new MouseEventArgs()));
        cut.WaitForAssertion(() =>
        {
            Assert.False(workspace.IsExecutingAll);
            var sqlCell = workspace.ActiveNotebook.Cells.First(c => c.Kind == CellKind.Sql);
            string html = cut.Find($"[data-testid='cell-output-{sqlCell.Id}']").InnerHtml;
            Assert.Contains("rank_order", html);
            Assert.Contains("BTC", html);
        });

        // 2. Plot 2.0 SVG + WebP + JPEG MIME cell rendering
        cut.Find("[data-testid='starter-03-glacier-plot']").Click();
        var jpegCell = workspace.AddCell(
            CellKind.CSharp,
            "var jFig = new Figure { Title = \"JPEG Plot\", Theme = PlotTheme.Dark }; jFig.PlotLine(new float[] { 0f, 1f }, new float[] { 1f, 2f }); Display(RichOutputFormatter.FormatFigure(jFig, PlotOutputFormat.Jpeg, width: 320, height: 180), \"JPEG Frame\");",
            afterCellId: workspace.ActiveNotebook.Cells[^1].Id);
        await cut.InvokeAsync(() => cut.Find("[data-testid='toolbar-run-all']").ClickAsync(new MouseEventArgs()));

        cut.WaitForAssertion(() =>
        {
            Assert.False(workspace.IsExecutingAll);
            Assert.False(workspace.StatusIsError, workspace.StatusMessage);
            Assert.NotNull(cut.Find(".gn-svg-wrap svg"));
            Assert.NotNull(cut.Find("img.gn-png-img[src^='data:image/webp;base64']"));
            Assert.NotNull(cut.Find($"[data-testid='cell-output-{jpegCell.Id}'] img.gn-png-img[src^='data:image/jpeg;base64']"));
        });

        workspace.Dispose();
    }

    private sealed class DisposableSpy : IDisposable, IServiceProvider
    {
        public int DisposedCount { get; private set; }
        public void Dispose() => DisposedCount++;
        public object? GetService(Type serviceType) => null;
    }

    private sealed class StubBrowserFile(string name, byte[] bytes) : IBrowserFile
    {
        public string Name => name;
        public DateTimeOffset LastModified => DateTimeOffset.UtcNow;
        public long Size => bytes.Length;
        public string ContentType => "application/json";
        public Stream OpenReadStream(long maxAllowedSize = 512000, CancellationToken cancellationToken = default)
            => new MemoryStream(bytes);
    }
}
