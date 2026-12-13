# Architecture Specification: Glacier.Notebook
**DMC:** DMC-GLACIER-NOTEBOOK-040-001  
**Standard:** Arc42 Version 8.2

## 1. Introduction and Goals

Glacier Notebook provides a pure C# .NET 10 interactive Roslyn notebook engine and Photino.Blazor desktop IDE. It closes the Jupyter Notebook gap by compiling C# cells incrementally, querying `Glacier.Polaris` tables with `Glacier.Sql`, rendering `Glacier.Plot` figures, and exchanging `.ipynb` (v4.5) files with zero Python dependencies.

| Priority | Quality Goal | Architectural Mechanism |
| :--- | :--- | :--- |
| 1 | Clean Session Isolation | Collectible `AssemblyLoadContext` unloads compiled cells on kernel restart. |
| 2 | Multi-Cell State Continuity | `CSharpCompilation.CreateScriptCompilation` chains submissions and mirrors variables to `NotebookSessionState`. |
| 3 | Telemetry Precision | `Stopwatch` and `GC.GetAllocatedBytesForCurrentThread()` measure exact wall time and allocations. |
| 4 | Zero-Bloat Compatibility | Source-generated `System.Text.Json` handles `.glnb` and Jupyter `.ipynb` (v4.5) without reflection. |

| Role | Stakeholder | Primary Expectation |
| :--- | :--- | :--- |
| Data Engineer | Analytics User | Query `DataFrame` variables from SQL cells with zero manual registration. |
| Systems Developer | .NET Author | Write standard C# 14 / .NET 10 code with exact line and column diagnostics. |
| UI Operator | Desktop User | Use Matte Obsidian Dark/Light themes, keyboard shortcuts, and searchable Help. |

## 2. Architecture Constraints

- **Runtime and Language:** Pure C# .NET 10 with `<Nullable>enable</Nullable>`, `<AllowUnsafeBlocks>true</AllowUnsafeBlocks>`, and `<TreatWarningsAsErrors>true</TreatWarningsAsErrors>`.
- **Package Policy:** Central Package Management (`ManagePackageVersionsCentrally=true`) using only approved packages already present in root `Directory.Packages.props`.
- **Desktop Security Boundary:** Zero JS `eval`, strict 4-variable hex allowlist in `NotebookThemeService`, and HTML-encoded Markdown and table outputs.
- **Target Platforms:** Windows 11 x64, Linux Ubuntu 24.04 x64, and macOS ARM64.

## 3. Context and Scope

Glacier Notebook connects interactive users to five core Glacier suites (`Glacier.Polaris`, `Glacier.Sql`, `Glacier.Plot`, `Glacier.Graphics`, and `Glacier.DocTree`) and external Jupyter `.ipynb` tools.

```mermaid
%%{init: {'theme': 'base', 'themeVariables': {
  'background': '#0f1014',
  'primaryColor': '#181a20',
  'primaryTextColor': '#e5e7eb',
  'primaryBorderColor': '#06b6d4',
  'lineColor': '#8b93a3',
  'secondaryColor': '#131419',
  'tertiaryColor': '#1e2028',
  'fontFamily': 'Inter, Segoe UI, sans-serif'
}}}%%
flowchart TD
    User["Developer / Data Analyst"] -->|Edits and Runs Cells| App["Glacier.Notebook.App\n(Photino.Blazor Desktop IDE)"]
    App -->|Dispatches Cell Execution| Core["Glacier.Notebook.Core\n(Roslyn Kernel + Formatters)"]
    Core -->|Columnar Tables| Polaris["Glacier.Polaris"]
    Core -->|SQL Queries| Sql["Glacier.Sql"]
    Core -->|SVG / PNG Charts| Plot["Glacier.Plot + Glacier.Graphics"]
    Core -->|AST Markdown| DocTree["Glacier.DocTree"]
    Core -->|Reads / Writes .glnb and .ipynb| Storage["Local Disk Storage"]

    style User fill:#131419,stroke:#8b93a3,stroke-width:2px,color:#e5e7eb
    style App fill:#181a20,stroke:#06b6d4,stroke-width:2px,color:#e5e7eb
    style Core fill:#181a20,stroke:#06b6d4,stroke-width:2px,color:#e5e7eb
    style Polaris fill:#1e2028,stroke:#22d3ee,stroke-width:2px,color:#e5e7eb
    style Sql fill:#1e2028,stroke:#22d3ee,stroke-width:2px,color:#e5e7eb
    style Plot fill:#181a20,stroke:#f59e0b,stroke-width:2px,color:#e5e7eb
    style DocTree fill:#1e2028,stroke:#22d3ee,stroke-width:2px,color:#e5e7eb
    style Storage fill:#131419,stroke:#8b93a3,stroke-width:2px,color:#e5e7eb
```

## 4. Solution Strategy

- **Chained Roslyn Script Compilation:** `RoslynNotebookKernel` compiles each C# cell via `CSharpCompilation.CreateScriptCompilation` against the previous compilation so top-level variables, records, and functions persist naturally.
- **Pooled PE Emission:** A `ConcurrentBag<MemoryStream>` pool reuses PE assembly emit buffers during repeated cell runs.
- **Automatic SQL Catalog Bridge:** `SqlCellExecutor` reads active `DataFrame` variables from `NotebookSessionState` and updates an isolated `CatalogManager` before running SQL statements.
- **Source-Generated Serialization:** `NotebookJsonContext` generates serialization metadata at compile time for `.glnb` and Jupyter `.ipynb` v4.5 payloads.

## 5. Building Block View

```mermaid
%%{init: {'theme': 'base', 'themeVariables': {
  'background': '#0f1014',
  'primaryColor': '#181a20',
  'primaryTextColor': '#e5e7eb',
  'primaryBorderColor': '#06b6d4',
  'lineColor': '#8b93a3',
  'secondaryColor': '#131419',
  'tertiaryColor': '#1e2028',
  'fontFamily': 'Inter, Segoe UI, sans-serif'
}}}%%
flowchart TD
    subgraph CoreContainer["Glacier.Notebook.Core (Level 2 Container)"]
        Kernel["RoslynNotebookKernel\n(C# Compilation Chain)"]
        Session["NotebookSessionState\n(Shared Variable Store)"]
        SqlExec["SqlCellExecutor\n(Glacier.Sql Bridge)"]
        MdRender["MarkdownCellRenderer\n(Glacier.DocTree Parser)"]
        Formatter["RichOutputFormatter\n(MIME Output Pipeline)"]
        Serializer["NotebookSerializer\n(.glnb & .ipynb v4.5)"]
    end

    Kernel -->|Mirrors Fields| Session
    Kernel -->|Formats Results| Formatter
    SqlExec -->|Reads DataFrames| Session
    SqlExec -->|Formats Tables| Formatter
    Kernel -->|Delegates SQL| SqlExec
    Kernel -->|Delegates Markdown| MdRender

    style Kernel fill:#181a20,stroke:#06b6d4,stroke-width:2px,color:#e5e7eb
    style Session fill:#1e2028,stroke:#22d3ee,stroke-width:2px,color:#e5e7eb
    style SqlExec fill:#181a20,stroke:#06b6d4,stroke-width:2px,color:#e5e7eb
    style MdRender fill:#181a20,stroke:#06b6d4,stroke-width:2px,color:#e5e7eb
    style Formatter fill:#181a20,stroke:#f59e0b,stroke-width:2px,color:#e5e7eb
    style Serializer fill:#131419,stroke:#8b93a3,stroke-width:2px,color:#e5e7eb
```

```mermaid
%%{init: {'theme': 'base', 'themeVariables': {
  'background': '#0f1014',
  'primaryColor': '#181a20',
  'primaryTextColor': '#e5e7eb',
  'primaryBorderColor': '#06b6d4',
  'lineColor': '#8b93a3',
  'secondaryColor': '#131419',
  'tertiaryColor': '#1e2028',
  'fontFamily': 'Inter, Segoe UI, sans-serif'
}}}%%
flowchart LR
    subgraph KernelInternals["RoslynNotebookKernel Internals (Level 3 Component)"]
        Parse["CSharpSyntaxTree.ParseText"]
        Compile["CSharpCompilation.CreateScriptCompilation"]
        Emit["Pooled MemoryStream Emit"]
        Load["NotebookAssemblyLoadContext\n(isCollectible: true)"]
        Reflect["Field Capture -> NotebookSessionState"]
    end

    Parse --> Compile --> Emit --> Load --> Reflect

    style Parse fill:#181a20,stroke:#06b6d4,color:#e5e7eb
    style Compile fill:#181a20,stroke:#06b6d4,color:#e5e7eb
    style Emit fill:#1e2028,stroke:#22d3ee,color:#e5e7eb
    style Load fill:#181a20,stroke:#f59e0b,color:#e5e7eb
    style Reflect fill:#1e2028,stroke:#22d3ee,color:#e5e7eb
```

## 6. Runtime View

```mermaid
%%{init: {'theme': 'base', 'themeVariables': {
  'background': '#0f1014',
  'primaryColor': '#181a20',
  'primaryTextColor': '#e5e7eb',
  'primaryBorderColor': '#06b6d4',
  'lineColor': '#8b93a3',
  'secondaryColor': '#131419',
  'tertiaryColor': '#1e2028',
  'fontFamily': 'Inter, Segoe UI, sans-serif'
}}}%%
sequenceDiagram
    participant UI as NotebookMain.razor
    participant WS as NotebookWorkspaceService
    participant K as RoslynNotebookKernel
    participant ALC as Collectible AssemblyLoadContext
    participant Fmt as RichOutputFormatter

    UI->>WS: RunCellAsync(cellId)
    WS->>K: ExecuteCellAsync(cell)
    K->>K: Parse + CreateScriptCompilation
    alt Diagnostics contain Error
        K-->>WS: CellExecutionResult(Success=false, Diagnostics)
    else Compilation succeeds
        K->>ALC: LoadFromStream(peStream)
        K->>ALC: Invoke Submission Factory(submissionArray)
        ALC-->>K: Return value + Submission instance
        K->>Fmt: Format(returnValue / Display calls)
        Fmt-->>K: NotebookOutput (HTML / SVG / PNG / Text)
        K-->>WS: CellExecutionResult(Success=true, Telemetry, Variables)
    end
    WS-->>UI: OnStateChanged -> Render outputs & Variable Inspector
```

> **Visual Metaphor:** `NotebookAssemblyLoadContext` operates like a disposable workbench tray. Each cell compiles onto the tray in sequence, and clicking **Restart Kernel** slides out the entire tray at once so GC reclaims every compiled cell assembly.
>
> **Scientific Citations:**
> 1. Syme, D., et al. (2011). *The F# Asynchronous Programming Model & Interactive Execution.* Practical Aspects of Declarative Languages (PADL 2011).
> 2. Microsoft .NET Runtime Architecture (2024). *Collectible Assemblies and `AssemblyLoadContext` Unloadability.*

## 7. Deployment View

- **Desktop Host:** `Glacier.Notebook.App` compiles as a `WinExe` Photino WebView2 application using WebView2 on Windows, WebKitGTK on Linux, and WKWebView on macOS.
- **Engine Library:** `Glacier.Notebook.Core` ships as a standalone class library for headless execution, automated notebook testing, and server embedding.

## 8. Cross-Cutting Concepts

- **Thread-Safe Serialization Gate:** `SemaphoreSlim(1, 1)` serializes cell runs inside each kernel so `Console.Out` redirection and submission ordering stay deterministic.
- **Level 4 Data Contract Layout:**

```mermaid
%%{init: {'theme': 'base', 'themeVariables': {
  'background': '#0f1014',
  'primaryColor': '#181a20',
  'primaryTextColor': '#e5e7eb',
  'primaryBorderColor': '#06b6d4',
  'lineColor': '#8b93a3',
  'secondaryColor': '#131419',
  'tertiaryColor': '#1e2028',
  'fontFamily': 'Inter, Segoe UI, sans-serif'
}}}%%
classDiagram
    direction TB
    class CellExecutionResult {
        +int ExecutionOrder
        +bool Success
        +string StdOut
        +IReadOnlyList~NotebookOutput~ Outputs
        +IReadOnlyList~CellDiagnostic~ Diagnostics
        +double ElapsedMs
        +long AllocatedBytes
        +IReadOnlyList~VariableSnapshot~ Variables
    }
```

- **Strict WebView2 Theme Contract:** `NotebookThemeService` emits strictly four hex-validated CSS variables (`--accent-primary`, `--accent-hover`, `--accent-text`, `--accent-subtle`) matching `Glacier.Studio`.

## 9. Architecture Decisions (ADRs)

- **ADR-001: Use `CSharpCompilation.CreateScriptCompilation` over `Microsoft.CodeAnalysis.CSharp.Scripting`.** Central Package Management limits external NuGet packages to `Microsoft.CodeAnalysis.CSharp`. Direct Roslyn script compilation provides full control over `MemoryStream` pooling, `AssemblyLoadContext` unloading, and exact diagnostics.
- **ADR-002: Mirror Submission Fields into `NotebookSessionState`.** Reflecting emitted submission fields exposes top-level C# variables to both the live Variable Inspector and `SqlCellExecutor` without forcing users into manual `State.Set` calls.
- **ADR-003: Prefer Inline SVG for `Glacier.Plot` Outputs.** Rendering figures via `SvgGraphicsCanvas` produces crisp resolution-independent charts while keeping `RenderGlacierPng` available for raster framebuffers.

## 10. Quality Requirements

| Quality Metric | Verification Target | Automated Verification |
| :--- | :--- | :--- |
| Multi-cell variable continuity | C# variables and records persist across cells | `RoslynKernelTests` |
| Diagnostic accuracy | Exact 1-based line and column positions | `RoslynKernelTests` |
| Polaris + SQL interoperability | C# `DataFrame` queried directly by SQL | `SqlMarkdownAndRichOutputTests` |
| Jupyter `.ipynb` fidelity | Round-trip nbformat 4.5 import and export | `NotebookSerializerTests` |
| Desktop UI & Help integrity | Cell editing, themes, Variable Inspector, Help Drawer | `NotebookUiTests` (`bunit`) |

## 11. Risks and Technical Debt

- **Long-Running Synchronous Loops:** Cooperative `CancellationToken` checks interrupt `await` points and explicit loops; infinite tight loops without token checks cannot be pre-empted safely in .NET Core.
- **Cross-Thread Async Allocation Counters:** `GC.GetAllocatedBytesForCurrentThread()` measures exact thread allocations when execution stays on the initiating thread and clamps to zero if an `await` resumes on a different thread pool thread.

## 12. Glossary

- **Cell Submission:** An individual C# cell compiled into a `Submission#N` class linked to prior submissions.
- **Collectible `AssemblyLoadContext`:** A .NET assembly loader configured with `isCollectible: true` so unloaded assemblies become eligible for garbage collection.
- **nbformat 4.5:** The standard JSON schema used by Jupyter `.ipynb` notebooks.
- **`.glnb`:** Native Glacier Notebook JSON format storing cells, outputs, and execution telemetry.
