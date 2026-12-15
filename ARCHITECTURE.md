# Architecture Specification: Glacier.Notebook
**DMC:** DMC-GLACIER-NOTEBOOK-040-001  
**Standard:** Arc42 Version 8.2

## 1. Introduction and Goals

Glacier Notebook 2.0 provides a pure C# .NET 10 interactive Roslyn notebook engine and Photino.Blazor desktop IDE. It compiles C# cells incrementally, schedules reactive dependency DAG cascades across C# and `Glacier.Sql 2.0` cells, surfaces Roslyn completions/QuickInfo/diagnostics, binds two-way interactive UI widgets, and integrates `Glacier.Polaris`, `Glacier.Plot 2.0`, `Glacier.Graphics 2.0`, `Glacier.DocTree`, `Glacier.Scrape 2.0`, `Glacier.Vision 2.0`, `Glacier.ML 2.0`, and `Glacier.Onnx 2.0` with `.ipynb` (v4.5) interoperability.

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

- **Runtime and Language:** Pure C# .NET 10 with `<Nullable>enable</Nullable>`, `<AllowUnsafeBlocks>true</AllowUnsafeBlocks>`, `<TreatWarningsAsErrors>true</TreatWarningsAsErrors>`, and `<EnableTrimAnalyzer>true</EnableTrimAnalyzer>` + `<EnableAotAnalyzer>true</EnableAotAnalyzer>` on `Glacier.Notebook.Core` (with Roslyn dynamic script emit/load/capture cleanly scoped to the `RoslynNotebookKernel` boundary).
- **Package Policy:** Central Package Management (`ManagePackageVersionsCentrally=true`) using only approved packages already present in root `Directory.Packages.props`.
- **Desktop Security Boundary:** Zero JS `eval`, strict 4-variable hex allowlist in `NotebookThemeService`, and HTML-encoded Markdown and table outputs.
- **Target Platforms:** Windows 11 x64, Linux Ubuntu 24.04 x64, and macOS ARM64.

## 3. Context and Scope

Glacier Notebook 2.0 connects interactive users to the Glacier v2.0.0 ecosystem (`Glacier.Polaris`, `Glacier.Sql 2.0`, `Glacier.Plot 2.0`, `Glacier.Graphics 2.0`, `Glacier.DocTree`, `Glacier.Scrape 2.0`, `Glacier.Vision 2.0`, `Glacier.ML 2.0`, `Glacier.Onnx 2.0`) and external Jupyter `.ipynb` tools.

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
- **Reactive DAG Scheduler (`CellDependencyAnalyzer`):** Extracts C# symbol definitions/mutations/references and SQL `FROM`/`JOIN`/`@param` references into a directed acyclic graph with Kahn topological sorting, `DAG0001` cycle detection, automatic downstream cascade, and opt-in `Linear` execution mode.
- **Roslyn IntelliSense (`RoslynLanguageService`):** Speculatively compiles cumulative prior/upstream cells using `Microsoft.CodeAnalysis.CSharp` to return lexical/dot completions, Hover QuickInfo tooltips, and inline C#/SQL diagnostics without emitting IL.
- **Two-Way Reactive Widgets (`NotebookWidgetModels`):** `Slider`, `Dropdown`, `Toggle`, and `TextInput` helpers bind directly to `NotebookSessionState`, emit `application/vnd.glacier.widget+json`, and trigger topological cascades when adjusted in the UI.
- **Pooled PE Emission & Collectible Unload:** A `ConcurrentBag<MemoryStream>` pool reuses PE assembly emit buffers during repeated cell runs inside a collectible `NotebookAssemblyLoadContext`.
- **Automatic SQL 2.0 Catalog & Parameter Bridge:** `SqlCellExecutor` syncs active `DataFrame` variables and scalar parameters (`@name`/`$name`) into `Glacier.Sql 2.0` (`CTEs`, window functions, external file query guards) before executing SQL statements.
- **Source-Generated Serialization:** `NotebookJsonContext` and `NotebookWidgetJsonContext` generate serialization metadata at compile time for `.glnb` (`1.0`/`2.0`) and Jupyter `.ipynb` v4.5 payloads (including JPEG, WebP, SVG, PNG, HTML, and widget MIME types).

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

- **ADR-004: Pure `Microsoft.CodeAnalysis.CSharp` Language Service.** Using speculative `CSharpCompilation.CreateScriptCompilation` + `SemanticModel` directly avoids external Roslyn Workspace dependencies while delivering completions, QuickInfo, and inline diagnostics across prior and upstream cells.
- **ADR-005: Deterministic Topological Cascade with Opt-In Linear Mode.** `CellDependencyAnalyzer` uses Kahn topological ordering with document-order tie-breaking so reactive updates remain deterministic and cycle-checked (`DAG0001`), while preserving `NotebookExecutionMode.Linear` for sequential workflows.

## 10. Quality Requirements

| Quality Metric | Verification Target | Automated Verification |
| :--- | :--- | :--- |
| Multi-cell variable continuity | C# variables and records persist across cells | `RoslynKernelTests` |
| Reactive DAG & cycle safety | Topological cascades, out-of-order resolution, `DAG0001` cycles | `V2UpgradeTests` |
| Roslyn IntelliSense & SQL diagnostics | Completions, QuickInfo, and inline `CS*`/`SQL0001` diagnostics | `V2UpgradeTests` |
| Two-way reactive widgets | `Slider`/`Dropdown`/`Toggle`/`TextInput` state binding & cascade | `V2UpgradeTests` |
| Ecosystem v2.0.0 & `.glnb` fidelity | `Sql 2.0`, `Plot 2.0`, `Graphics 2.0`, `Scrape 2.0`, `Vision 2.0`, `ML 2.0`, `Onnx 2.0` | `SqlMarkdownAndRichOutputTests`, `V2UpgradeTests` |
| Jupyter `.ipynb` fidelity | Round-trip nbformat 4.5 import and export | `NotebookSerializerTests`, `V2UpgradeTests` |
| Desktop UI & Help integrity | Cell editing, widgets, IntelliSense, themes, Help Drawer | `NotebookUiTests`, `V2UpgradeTests` (`bunit`) |

## 11. Risks and Technical Debt

- **Long-Running Synchronous Loops:** Cooperative `CancellationToken` checks interrupt `await` points and explicit loops; infinite tight loops without token checks cannot be pre-empted safely in .NET Core.
- **Cross-Thread Async Allocation Counters:** `GC.GetAllocatedBytesForCurrentThread()` measures exact thread allocations when execution stays on the initiating thread and clamps to zero if an `await` resumes on a different thread pool thread.

## 12. Glossary

- **Cell Submission:** An individual C# cell compiled into a `Submission#N` class linked to prior submissions.
- **Collectible `AssemblyLoadContext`:** A .NET assembly loader configured with `isCollectible: true` so unloaded assemblies become eligible for garbage collection.
- **nbformat 4.5:** The standard JSON schema used by Jupyter `.ipynb` notebooks.
- **`.glnb`:** Native Glacier Notebook JSON format storing cells, outputs, and execution telemetry.
