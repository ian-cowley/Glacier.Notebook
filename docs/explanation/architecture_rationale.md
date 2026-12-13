# Architecture Rationale: Glacier Notebook

## Why Chained Roslyn Script Compilation

Traditional C# evaluation harnesses wrap snippets inside synthetic classes and parse line offsets manually. When syntax errors occur, those wrappers shift line numbers and break user-defined types across cells.

`RoslynNotebookKernel` instead compiles each cell directly through `CSharpCompilation.CreateScriptCompilation`. Because each cell builds on the previous compilation object:

1. Compiler diagnostics report exact 1-based line and column coordinates with zero offset translation.
2. Top-level variables, local functions, records, and classes remain directly in scope across cells.
3. Failed compilations leave the previous compilation untouched, preserving a valid session state.

## Why Collectible AssemblyLoadContext and Pooled Streams

Repeated interactive coding emits dozens of small dynamic assemblies per session. Loading those assemblies into the default context leaks memory for the lifetime of the desktop process.

Glacier Notebook loads every emitted assembly into a dedicated `NotebookAssemblyLoadContext` configured with `isCollectible: true`. When the user restarts the kernel, the engine drops references to previous submissions and calls `Unload()`, allowing the .NET garbage collector to reclaim all compiled cell assemblies. Reusing `MemoryStream` instances from a bounded pool reduces temporary buffer allocations during rapid cell iteration.

## Why Automatic SQL Catalog Sync

Data analysts frequently transform columnar data in C# using `Glacier.Polaris` and then switch to SQL for filtering, sorting, or ad-hoc inspection. Manual `CREATE TABLE` boilerplate slows that workflow down.

Before executing any SQL statement, `SqlCellExecutor` scans `NotebookSessionState.GetDataFrames()` and writes active `DataFrame` snapshots into the session `CatalogManager` buffer pool. Users query live C# `DataFrame` variables immediately by name in SQL cells.
