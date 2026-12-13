# How-To: Run Glacier.Polaris DataFrames and Glacier.Sql Together

Use this guide when you want to combine C# columnar transformations with declarative SQL queries in the same notebook session.

## Prerequisites

- An active `RoslynNotebookKernel` session or open notebook window.

## Steps

1. Create a C# cell that assigns a `DataFrame` to a top-level variable.

```csharp
var trades = new DataFrame(new ISeries[]
{
    new Int32Series("id", new[] { 1, 2, 3 }),
    new Utf8StringSeries("symbol", new[] { "BTC", "ETH", "SOL" }),
    new Float64Series("notional", new[] { 42500.0, 18200.5, 9400.25 })
});
Display(trades, title: "Input Trades");
```

2. Run the C# cell so `trades` enters `NotebookSessionState`.
3. Add a SQL cell via **+ SQL** or `ExecuteSqlAsync`.
4. Query the registered table by its exact C# variable name.

```sql
SELECT id, symbol, notional
FROM trades
WHERE notional >= 15000
ORDER BY notional DESC;
```

5. Run the SQL cell to view the filtered HTML result table and row count badge.

> [!NOTE]
> Whenever you overwrite a `DataFrame` variable in a C# cell, the SQL executor refreshes the table snapshot before the next SQL query runs.
