using System.Collections.Generic;
using Glacier.Notebook.Core.Models;

namespace Glacier.Notebook.App.Services;

public sealed record HelpTourStep(
    int StepNumber,
    string Title,
    string Summary);

public sealed record ApiReferenceCard(
    string Id,
    string Title,
    string Category,
    string Description,
    CellKind TargetCellKind,
    string Snippet);

public sealed record KeyboardShortcutItem(
    string Keys,
    string Action,
    string Scope);

/// <summary>
/// Built-in searchable documentation catalog for the Glacier Notebook Help Drawer.
/// </summary>
public static class NotebookHelpCatalog
{
    public static IReadOnlyList<HelpTourStep> TourSteps { get; } =
    [
        new HelpTourStep(
            1,
            "Write & Run C# Cells with IntelliSense",
            "Author .NET 10 C# code with Ctrl+Space Roslyn completions, Hover QuickInfo tooltips, and inline diagnostics across prior cells."),
        new HelpTourStep(
            2,
            "Reactive DAG & Linear Execution Modes",
            "Switch between Reactive DAG (automatic topological cascade on variable/widget edits) and classic Linear execution from the toolbar."),
        new HelpTourStep(
            3,
            "Two-Way Widgets & Glacier.Sql 2.0",
            "Bind Slider, Dropdown, Toggle, and TextInput controls to C# variables and @parameterized SQL CTE/window queries."),
        new HelpTourStep(
            4,
            "Inspect Telemetry & Export",
            "Review [N] execution order, Stopwatch ms duration, and thread GC allocations per cell, then export to .glnb or Jupyter .ipynb.")
    ];

    public static IReadOnlyList<ApiReferenceCard> ApiCards { get; } =
    [
        new ApiReferenceCard(
            Id: "display",
            Title: "Display(...) & Session State",
            Category: "Kernel",
            Description: "Render rich DataFrames, plots, Markdown, or primitives inline, and share typed variables via State.",
            TargetCellKind: CellKind.CSharp,
            Snippet: "State.Set(\"threshold\", 0.95);\nDisplay(new Dictionary<string, object>\n{\n    [\"Threshold\"] = State.Get<double>(\"threshold\"),\n    [\"Runtime\"] = Environment.Version.ToString()\n}, title: \"Kernel State\");"),
        new ApiReferenceCard(
            Id: "widgets",
            Title: "Reactive UI Widgets (Slider / Dropdown / Toggle)",
            Category: "Reactivity",
            Description: "Bind interactive UI controls to C# variables and @parameters that automatically cascade downstream cells.",
            TargetCellKind: CellKind.CSharp,
            Snippet: "double cutoff = Slider(\"cutoff\", min: 0, max: 100, step: 5, defaultValue: 25, label: \"Cutoff\");\nstring mode = Dropdown(\"mode\", [\"Fast\", \"Accurate\"], defaultValue: \"Fast\", label: \"Mode\");\nbool enabled = Toggle(\"enabled\", defaultValue: true, label: \"Active\");\nConsole.WriteLine($\"cutoff={cutoff}, mode={mode}, enabled={enabled}\");"),
        new ApiReferenceCard(
            Id: "polaris",
            Title: "Glacier.Polaris DataFrames",
            Category: "Analytics",
            Description: "Construct zero-copy columnar DataFrames with typed series and inspect schema badges in rich HTML tables.",
            TargetCellKind: CellKind.CSharp,
            Snippet: "var sales = new DataFrame(new ISeries[]\n{\n    new Int32Series(\"id\", new[] { 1, 2, 3, 4 }),\n    new Utf8StringSeries(\"region\", new[] { \"EU\", \"US\", \"APAC\", \"EU\" }),\n    new Float64Series(\"revenue\", new[] { 12400.0, 18950.5, 9320.0, 15100.25 })\n});\nDisplay(sales, title: \"Regional Sales\");"),
        new ApiReferenceCard(
            Id: "plot",
            Title: "Glacier.Plot 2.0 Figures",
            Category: "Visualization",
            Description: "Plot line, candlestick, contour, and 3D surface charts and render inline SVG, PNG, JPEG, or WebP outputs.",
            TargetCellKind: CellKind.CSharp,
            Snippet: "var x = Enumerable.Range(0, 64).Select(i => i * 0.2f).ToArray();\nvar y = x.Select(t => MathF.Sin(t) + 0.25f * MathF.Cos(3f * t)).ToArray();\nvar fig = new Figure { Title = \"Signal Waveform\", Theme = PlotTheme.Dark };\nfig.XAxis.Label = \"Sample\";\nfig.YAxis.Label = \"Amplitude\";\nfig.PlotLine(x, y, label: \"Signal\", color: Colors.Cyan);\nDisplay(fig, title: \"Glacier.Plot SVG\");"),
        new ApiReferenceCard(
            Id: "sql",
            Title: "Glacier.Sql 2.0 CTEs & Window Queries",
            Category: "SQL",
            Description: "Run CTEs, window functions, set operations, and @parameterized queries against session DataFrames.",
            TargetCellKind: CellKind.Sql,
            Snippet: "WITH ranked AS (\n    SELECT region, revenue,\n           RANK() OVER (ORDER BY revenue DESC) AS rev_rank\n    FROM sales\n)\nSELECT region, revenue, rev_rank\nFROM ranked\nWHERE revenue > 10000.0;"),
        new ApiReferenceCard(
            Id: "scrape",
            Title: "Glacier.Scrape 2.0 Readability & Markdown",
            Category: "Ingestion",
            Description: "Extract primary content and clean GFM Markdown from HTML5 documents using ContentExtractor and HtmlToMarkdownConverter.",
            TargetCellKind: CellKind.CSharp,
            Snippet: "var doc = CompactHtmlDocument.Parse(\"<html><body><article><h1>Glacier 2.0</h1><p>Fast pure C# notebook ingestion.</p></article></body></html>\");\nvar md = HtmlToMarkdownConverter.ConvertWithMetadata(doc);\nDisplay(md, title: \"Extracted Markdown\");"),
        new ApiReferenceCard(
            Id: "ml",
            Title: "Glacier.ML 2.0 & Glacier.Onnx 2.0",
            Category: "Machine Learning",
            Description: "Train FastGradientBoostedClassifier models, compute TreeSHAP attributions, and run GraphSession inference.",
            TargetCellKind: CellKind.CSharp,
            Snippet: "var matrix = new FeatureMatrix(new float[] { 0.1f, 0.2f, 0.9f, 0.8f, 0.2f, 0.8f, 0.8f, 0.1f }, 4, 2, [\"f0\", \"f1\"]);\nvar model = new FastGradientBoostedClassifier(nEstimators: 8, maxDepth: 2, numLeaves: 4, minChildSamples: 1);\nmodel.Fit(matrix, new float[] { 0f, 1f, 0f, 1f });\nDisplay(model.FeatureImportances, title: \"Feature Importances\");")
    ];

    public static IReadOnlyList<KeyboardShortcutItem> Shortcuts { get; } =
    [
        new KeyboardShortcutItem("Shift + Enter", "Run active cell (cascades in Reactive DAG) and advance", "Editor / Global"),
        new KeyboardShortcutItem("Ctrl + Enter", "Run active cell in place", "Editor / Global"),
        new KeyboardShortcutItem("Ctrl + Space", "Open Roslyn IntelliSense completion popup", "C# / SQL Editor"),
        new KeyboardShortcutItem("Alt + Up / Down", "Move active cell up or down", "Editor / Global"),
        new KeyboardShortcutItem("F1 / Ctrl + ? / ?", "Toggle Help & API Reference Drawer", "Global"),
        new KeyboardShortcutItem("Escape", "Close completion popup, QuickInfo, or Help Drawer", "Global")
    ];
}
