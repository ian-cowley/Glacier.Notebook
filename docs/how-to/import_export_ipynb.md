# How-To: Import and Export Jupyter `.ipynb` and Native `.glnb` Notebooks

Use this guide when you need to save Glacier notebooks natively or exchange files with Jupyter tools.

## Prerequisites

- A `NotebookDocument` instance or an open notebook in the desktop IDE.

## Export a Notebook

1. Call `NotebookSerializer.SerializeGlnb(document)` to preserve full Glacier execution telemetry (`ElapsedMs`, `AllocatedBytes`, `Diagnostics`).
2. Call `NotebookSerializer.ExportIpynb(document)` to generate standard Jupyter nbformat 4.5 JSON.
3. In the desktop UI, click **Export .glnb** or **Export .ipynb** on the top toolbar.

## Import a Notebook

1. Call `NotebookSerializer.DeserializeAuto(json, fileName)` to detect `.ipynb` or `.glnb` format automatically.
2. In the desktop UI, click **Import** and select any `.ipynb` or `.glnb` file.

> [!NOTE]
> SQL cells exported to `.ipynb` include a `%%sql` magic header and `glacier_cell_kind` metadata so re-importing restores `CellKind.Sql` accurately.
