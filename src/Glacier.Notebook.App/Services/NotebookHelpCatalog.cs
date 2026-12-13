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
            "Write & Run C# Cells",
            "Author standard .NET 10 C# statements or expressions in any C# cell and press Shift+Enter to compile, execute, and advance."),
        new HelpTourStep(
            2,
            "Automatic Variable Persistence",
            "Top-level variables, classes, and DataFrames persist automatically across cells and appear live in the left Variable Inspector."),
        new HelpTourStep(
            3,
            "Query DataFrames with SQL",
            "Create a DataFrame in a C# cell, then switch to an SQL cell to query that table directly using Glacier.Sql."),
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
            Description: "Render rich DataFrames, plots, dictionaries, or primitives inline, and share typed variables via State.",
            TargetCellKind: CellKind.CSharp,
            Snippet: "State.Set(\"threshold\", 0.95);\nDisplay(new Dictionary<string, object>\n{\n    [\"Threshold\"] = State.Get<double>(\"threshold\"),\n    [\"Runtime\"] = Environment.Version.ToString()\n}, title: \"Kernel State\");"),
        new ApiReferenceCard(
            Id: "polaris",
            Title: "Glacier.Polaris DataFrames",
            Category: "Analytics",
            Description: "Construct zero-copy columnar DataFrames with typed series and inspect schema badges in rich HTML tables.",
            TargetCellKind: CellKind.CSharp,
            Snippet: "var sales = new DataFrame(new ISeries[]\n{\n    new Int32Series(\"id\", new[] { 1, 2, 3, 4 }),\n    new Utf8StringSeries(\"region\", new[] { \"EU\", \"US\", \"APAC\", \"EU\" }),\n    new Float64Series(\"revenue\", new[] { 12400.0, 18950.5, 9320.0, 15100.25 })\n});\nDisplay(sales, title: \"Regional Sales\");"),
        new ApiReferenceCard(
            Id: "plot",
            Title: "Glacier.Plot Figures",
            Category: "Visualization",
            Description: "Plot line, signal, scatter, bar, and histogram series and render crisp inline SVG charts via Display(fig).",
            TargetCellKind: CellKind.CSharp,
            Snippet: "var x = Enumerable.Range(0, 64).Select(i => i * 0.2f).ToArray();\nvar y = x.Select(t => MathF.Sin(t) + 0.25f * MathF.Cos(3f * t)).ToArray();\nvar fig = new Figure { Title = \"Signal Waveform\", Theme = PlotTheme.Dark };\nfig.XAxis.Label = \"Sample\";\nfig.YAxis.Label = \"Amplitude\";\nfig.PlotLine(x, y, label: \"Signal\", color: Colors.Cyan);\nDisplay(fig, title: \"Glacier.Plot SVG\");"),
        new ApiReferenceCard(
            Id: "sql",
            Title: "Glacier.Sql Queries",
            Category: "SQL",
            Description: "Run SQL queries directly against any DataFrame variable currently active in the notebook session.",
            TargetCellKind: CellKind.Sql,
            Snippet: "SELECT region, revenue\nFROM sales\nWHERE revenue > 10000.0\nORDER BY revenue DESC;")
    ];

    public static IReadOnlyList<KeyboardShortcutItem> Shortcuts { get; } =
    [
        new KeyboardShortcutItem("Shift + Enter", "Run active cell and advance to next cell", "Editor / Global"),
        new KeyboardShortcutItem("Ctrl + Enter", "Run active cell in place", "Editor / Global"),
        new KeyboardShortcutItem("Alt + Up", "Move active cell up one position", "Editor / Global"),
        new KeyboardShortcutItem("Alt + Down", "Move active cell down one position", "Editor / Global"),
        new KeyboardShortcutItem("F1 / Ctrl + ? / ?", "Toggle Help & API Reference Drawer", "Global"),
        new KeyboardShortcutItem("Escape", "Close Help Drawer or modal overlays", "Global")
    ];
}
