using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Glacier.Notebook.Core.Models;
using Glacier.Notebook.Core.Widgets;
using Glacier.Polaris;
using Glacier.Polaris.Data;

namespace Glacier.Notebook.Core.Kernel;

/// <summary>
/// Stored entry inside <see cref="NotebookSessionState"/>.
/// </summary>
public sealed record SessionVariableEntry(string Name, Type DeclaredType, object? Value);

/// <summary>
/// Thread-safe persistent variable store shared across C# and SQL cells within a kernel session.
/// Supports both explicit <see cref="Set{T}"/>/<see cref="Get{T}"/> and automatic Roslyn script variable capture.
/// </summary>
public sealed class NotebookSessionState
{
    private readonly ConcurrentDictionary<string, SessionVariableEntry> _variables = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, NotebookWidgetDefinition> _widgets = new(StringComparer.Ordinal);

    /// <summary>
    /// Stores or overwrites a named variable in the session state.
    /// </summary>
    public void Set<T>(string name, T value)
    {
        if (string.IsNullOrWhiteSpace(name))
            throw new ArgumentException("Variable name cannot be null or whitespace.", nameof(name));

        Type type = value?.GetType() ?? typeof(T);
        _variables[name] = new SessionVariableEntry(name, type, value);
    }

    /// <summary>
    /// Stores or overwrites a named variable with an explicit declared type.
    /// </summary>
    public void Set(string name, object? value, Type? declaredType = null)
    {
        if (string.IsNullOrWhiteSpace(name))
            throw new ArgumentException("Variable name cannot be null or whitespace.", nameof(name));

        Type type = declaredType ?? value?.GetType() ?? typeof(object);
        _variables[name] = new SessionVariableEntry(name, type, value);
    }

    /// <summary>
    /// Retrieves a strongly typed variable from the session state.
    /// </summary>
    public T Get<T>(string name)
    {
        if (!_variables.TryGetValue(name, out var entry))
            throw new KeyNotFoundException($"Session variable '{name}' is not defined.");

        if (entry.Value is null)
        {
            if (default(T) is null)
                return default!;
            throw new InvalidCastException($"Session variable '{name}' is null and cannot be cast to {typeof(T).Name}.");
        }

        if (entry.Value is T typed)
            return typed;

        return (T)Convert.ChangeType(entry.Value, typeof(T), CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// Attempts to retrieve a strongly typed variable from the session state.
    /// </summary>
    public bool TryGet<T>(string name, out T value)
    {
        if (_variables.TryGetValue(name, out var entry))
        {
            if (entry.Value is null && default(T) is null)
            {
                value = default!;
                return true;
            }
            if (entry.Value is T typed)
            {
                value = typed;
                return true;
            }
        }

        value = default!;
        return false;
    }

    /// <summary>
    /// Retrieves the raw boxed value of a variable, or null if absent.
    /// </summary>
    public object? GetRaw(string name)
        => _variables.TryGetValue(name, out var entry) ? entry.Value : null;

    /// <summary>
    /// Attempts to retrieve the raw boxed value of a variable.
    /// </summary>
    public bool TryGetRaw(string name, out object? value)
    {
        if (_variables.TryGetValue(name, out var entry))
        {
            value = entry.Value;
            return true;
        }
        value = null;
        return false;
    }

    /// <summary>
    /// Checks whether a variable exists in the session state.
    /// </summary>
    public bool Contains(string name) => _variables.ContainsKey(name);

    /// <summary>
    /// Removes a variable from the session state.
    /// </summary>
    public bool Remove(string name) => _variables.TryRemove(name, out _);

    /// <summary>
    /// Clears all variables and registered interactive widgets in the session state.
    /// </summary>
    public void Clear()
    {
        _variables.Clear();
        _widgets.Clear();
    }

    /// <summary>
    /// Registers or refreshes a reactive widget descriptor and binds its value in session state.
    /// </summary>
    public NotebookWidgetDefinition RegisterWidget(NotebookWidgetDefinition widget)
    {
        ArgumentNullException.ThrowIfNull(widget);
        _widgets[widget.VariableName] = widget;
        return widget;
    }

    /// <summary>
    /// Returns all registered interactive widgets ordered by variable name.
    /// </summary>
    public IReadOnlyList<NotebookWidgetDefinition> GetWidgets()
        => _widgets.Values.OrderBy(static w => w.VariableName, StringComparer.OrdinalIgnoreCase).ToList();

    /// <summary>
    /// Attempts to look up a registered widget definition by variable name.
    /// </summary>
    public bool TryGetWidget(string variableName, out NotebookWidgetDefinition? widget)
        => _widgets.TryGetValue(variableName, out widget);

    /// <summary>
    /// Returns scalar session values suitable for named SQL parameter binding (<c>@name</c> / <c>$name</c>).
    /// </summary>
    public IReadOnlyDictionary<string, object?> GetScalarParameters()
    {
        var result = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
        foreach (var kvp in _variables)
        {
            object? val = kvp.Value.Value;
            if (IsBindableScalar(val))
            {
                result[kvp.Key] = val;
            }
        }
        return result;
    }

    private static bool IsBindableScalar(object? value) => value switch
    {
        null => true,
        string => true,
        bool => true,
        byte or sbyte or short or ushort or int or uint or long or ulong => true,
        float or double or decimal => true,
        DateTime or DateTimeOffset or Guid => true,
        _ => false
    };

    /// <summary>
    /// Returns all active <see cref="DataFrame"/> instances keyed by variable name for SQL integration.
    /// </summary>
    public IReadOnlyDictionary<string, DataFrame> GetDataFrames()
    {
        var result = new Dictionary<string, DataFrame>(StringComparer.OrdinalIgnoreCase);
        foreach (var kvp in _variables)
        {
            if (kvp.Value.Value is DataFrame df)
            {
                result[kvp.Key] = df;
            }
        }
        return result;
    }

    /// <summary>
    /// Captures an ordered list of UI-ready variable snapshots for the Variable Inspector.
    /// </summary>
    public IReadOnlyList<VariableSnapshot> CaptureSnapshots()
    {
        if (_variables.IsEmpty)
            return Array.Empty<VariableSnapshot>();

        var list = new List<VariableSnapshot>(_variables.Count);
        foreach (var kvp in _variables.OrderBy(static k => k.Key, StringComparer.OrdinalIgnoreCase))
        {
            var entry = kvp.Value;
            string typeName = FormatFriendlyTypeName(entry.DeclaredType);

            if (entry.Value is DataFrame df)
            {
                int rows = SafeRowCount(df);
                int cols = SafeColCount(df);
                list.Add(new VariableSnapshot(
                    entry.Name,
                    "DataFrame",
                    $"{rows:N0} rows × {cols} cols",
                    IsDataFrame: true,
                    RowCount: rows,
                    ColumnCount: cols));
                continue;
            }

            list.Add(new VariableSnapshot(
                entry.Name,
                typeName,
                FormatPreview(entry.Value)));
        }

        return list;
    }

    private static int SafeRowCount(DataFrame df)
    {
        try { return df.RowCount; }
        catch (ObjectDisposedException) { return 0; }
    }

    private static int SafeColCount(DataFrame df)
    {
        try { return df.Columns.Count; }
        catch (ObjectDisposedException) { return 0; }
    }

    internal static string FormatFriendlyTypeName(Type type)
    {
        if (type == typeof(int)) return "int";
        if (type == typeof(long)) return "long";
        if (type == typeof(float)) return "float";
        if (type == typeof(double)) return "double";
        if (type == typeof(decimal)) return "decimal";
        if (type == typeof(bool)) return "bool";
        if (type == typeof(string)) return "string";
        if (type == typeof(object)) return "object";

        if (type.IsArray)
            return $"{FormatFriendlyTypeName(type.GetElementType()!)}[]";

        if (type.IsGenericType)
        {
            string baseName = type.Name;
            int tick = baseName.IndexOf('`');
            if (tick >= 0) baseName = baseName[..tick];
            string args = string.Join(", ", type.GetGenericArguments().Select(FormatFriendlyTypeName));
            return $"{baseName}<{args}>";
        }

        return type.Name;
    }

    internal static string FormatPreview(object? value)
    {
        if (value is null) return "null";
        if (value is string s)
            return s.Length > 64 ? $"\"{s[..61]}...\"" : $"\"{s}\"";
        if (value is bool b) return b ? "true" : "false";
        if (value is IFormattable fmt && value is not Array)
            return fmt.ToString(null, CultureInfo.InvariantCulture);
        if (value is ISeries series)
            return $"{series.Name}: {FormatFriendlyTypeName(series.DataType)}[{series.Length:N0}]";
        if (value is Array arr)
            return $"{FormatFriendlyTypeName(arr.GetType().GetElementType() ?? typeof(object))}[{arr.Length:N0}]";
        if (value is System.Collections.ICollection col)
            return $"Count = {col.Count:N0}";

        string text = value.ToString() ?? string.Empty;
        return text.Length > 72 ? text[..69] + "..." : text;
    }
}
