# Tutorial: Getting Started with Glacier Notebook

This tutorial walks through creating, running, and exporting your first Glacier Notebook session in under 10 minutes.

## Prerequisites

- .NET 10 SDK installed on Windows, Linux, or macOS.
- Repository cloned locally.

## Step 1: Launch Glacier Notebook

1. Open a terminal at the repository root.
2. Run the desktop application:

```powershell
dotnet run --project Glacier.Notebook/src/Glacier.Notebook.App/Glacier.Notebook.App.csproj -c Release
```

The window opens with the **01. Quickstart: C# Cells & Variables** starter notebook loaded.

## Step 2: Run the Quickstart Cells

1. Click the first C# cell in the main canvas.
2. Press `Shift+Enter` to compile and execute the cell.
3. Inspect the `[1]` execution badge and millisecond telemetry pill beside the cell selector.
4. Look at the **Variable Inspector** in the left sidebar to verify `project`, `majorVersion`, `latenciesMs`, and `sessionTag`.
5. Press `Shift+Enter` on the second C# cell to display the formatted summary dictionary.

## Step 3: Add a SQL Cell

1. Click **+ SQL** in the top toolbar.
2. Open the Help Drawer by pressing `F1` or clicking **?**.
3. Search for `Polaris` in the Help search box.
4. Click **Insert Snippet into Cell** on the `Glacier.Polaris DataFrames` card.
5. Run the inserted C# cell with `Shift+Enter`.
6. Run the SQL cell below it to query the `sales` table with `SELECT`.

## Step 4: Export Your Work

1. Click **Export .glnb** to save native Glacier Notebook JSON.
2. Click **Export .ipynb** to save a Jupyter nbformat 4.5 file for external sharing.
