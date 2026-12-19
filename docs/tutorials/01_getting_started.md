# Tutorial: Getting Started with Glacier Notebook 2.0

This tutorial walks through creating, running, and exporting your first reactive Glacier Notebook 2.0 session in under 10 minutes.

## Prerequisites

- .NET 10 SDK installed on Windows, Linux, or macOS.
- Repository cloned locally.

## Step 1: Launch Glacier Notebook

1. Open a terminal at the repository root.
2. Run the desktop application:

```powershell
dotnet run --project src/Glacier.Notebook.App/Glacier.Notebook.App.csproj -c Release
```

The window opens with the **01. Quickstart: C# Cells & Variables** starter notebook loaded in **Reactive DAG** mode.

## Step 2: Run Cells & Inspect Roslyn IntelliSense

1. Click the first C# cell in the main canvas and press `Shift+Enter` to compile, execute, and advance.
2. Inspect the `[1]` execution badge and millisecond telemetry pill beside the cell selector, plus live entries in the **Variable Inspector** sidebar.
3. Type `latenciesMs.` in a C# cell or press `Ctrl+Space` to open Roslyn IntelliSense completions over prior cells, or press `Ctrl+I` for Hover QuickInfo.

## Step 3: Explore Reactive Widgets & SQL 2.0

1. Click **06. Reactive DAG & Interactive Widgets** in the left **Starter Templates** list.
2. Click **Run All** to evaluate the widgets, `Glacier.Plot 2.0` chart, and `Glacier.Sql 2.0` query in topological order.
3. Drag the **Frequency (Hz)** slider or switch the **Waveform** dropdown—dependent C#, Plot, and SQL cells re-execute automatically.
4. Click **Reactive DAG** in the toolbar to switch to **Linear** mode when you prefer isolated single-cell runs.

## Step 4: Export Your Work

1. Click **Export .glnb** to save native Glacier Notebook `2.0` JSON.
2. Click **Export .ipynb** to save a Jupyter nbformat `4.5` file for external sharing.

## Next Steps

- Continue to [Tutorial: Glacier Notebook 2.0 Deep Dive](02_v2_deep_dive.md) for Reactive DAG cascades, Roslyn IntelliSense, interactive widgets, SQL 2.0 CTEs/windows, and Plot 2.0 SVG/WebP cells.
