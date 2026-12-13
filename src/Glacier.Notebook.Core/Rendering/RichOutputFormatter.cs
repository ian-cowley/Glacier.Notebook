using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Glacier.Graphics.Codecs.Png;
using Glacier.Graphics.Raster;
using Glacier.Notebook.Core.Models;
using Glacier.Plot.Figures;
using Glacier.Plot.Rendering;
using Glacier.Plot.Statistical.Grammar;
using Glacier.Polaris;
using Glacier.Polaris.Data;

namespace Glacier.Notebook.Core.Rendering;

internal sealed record DataFrameJsonSummary(
    string? Title,
    int RowCount,
    int ColumnCount,
    IReadOnlyList<DataFrameColumnSchemaDto> Schema,
    IReadOnlyList<IReadOnlyList<string?>> Rows);

internal sealed record DataFrameColumnSchemaDto(string Name, string DataType);

[JsonSourceGenerationOptions(WriteIndented = false, PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(DataFrameJsonSummary))]
internal partial class RichOutputJsonContext : JsonSerializerContext
{
}

/// <summary>
/// Converts .NET objects, Glacier.Polaris DataFrames, Glacier.Plot figures/charts,
/// Glacier.Graphics framebuffers, diagnostics, and exceptions into MIME-typed notebook outputs.
/// </summary>
public static class RichOutputFormatter
{
    public const int DefaultMaxTableRows = 100;
    public const int DefaultPlotWidth = 760;
    public const int DefaultPlotHeight = 380;

    /// <summary>
    /// Formats an arbitrary runtime value into a rich <see cref="NotebookOutput"/>.
    /// </summary>
    public static NotebookOutput Format(
        object? value,
        string? title = null,
        int maxTableRows = DefaultMaxTableRows,
        int plotWidth = DefaultPlotWidth,
        int plotHeight = DefaultPlotHeight,
        bool preferSvgPlots = true)
    {
        if (value is null)
        {
            return new NotebookOutput(
                NotebookMimeTypes.TextPlain,
                "null",
                PlainText: "null",
                Title: title);
        }

        if (value is NotebookOutput direct)
            return direct;

        if (value is DataFrame df)
            return FormatDataFrame(df, title, maxTableRows);

        if (value is ISeries series)
            return FormatSeries(series, title, maxTableRows);

        if (value is Figure fig)
            return FormatFigure(fig, title, plotWidth, plotHeight, preferSvgPlots);

        if (value is Chart chart)
            return FormatFigure(chart.UnderlyingFigure, title, plotWidth, plotHeight, preferSvgPlots);

        if (value is LinearFramebuffer fb)
            return FormatFramebuffer(fb, title);

        if (value is byte[] bytes && IsPngHeader(bytes))
        {
            string b64 = Convert.ToBase64String(bytes);
            return new NotebookOutput(
                NotebookMimeTypes.ImagePngBase64,
                b64,
                PlainText: $"[PNG Image: {bytes.Length:N0} bytes]",
                Title: title);
        }

        if (value is Exception ex)
            return FormatException(ex, title);

        if (value is string text)
        {
            return new NotebookOutput(
                NotebookMimeTypes.TextPlain,
                text,
                PlainText: text,
                Title: title);
        }

        if (value is IDictionary dict)
            return FormatDictionary(dict, title, maxTableRows);

        if (value is IEnumerable enumerable)
            return FormatEnumerable(enumerable, title, maxTableRows);

        string str = value is IFormattable formattable
            ? formattable.ToString(null, CultureInfo.InvariantCulture)
            : value.ToString() ?? string.Empty;

        return new NotebookOutput(
            NotebookMimeTypes.TextPlain,
            str,
            PlainText: str,
            Title: title);
    }

    /// <summary>
    /// Formats a <see cref="DataFrame"/> into a rich HTML table with schema badges, row counts,
    /// JSON schema payload, and plain-text preview.
    /// </summary>
    public static NotebookOutput FormatDataFrame(DataFrame df, string? title = null, int maxRows = DefaultMaxTableRows)
    {
        ArgumentNullException.ThrowIfNull(df);
        int boundedMaxRows = Math.Max(1, maxRows);
        int totalRows = df.RowCount;
        int colCount = df.Columns.Count;
        int displayRows = Math.Min(totalRows, boundedMaxRows);

        var sb = new StringBuilder(1024);
        sb.Append("<div class=\"gn-df-wrap\">");
        sb.Append("<div class=\"gn-df-header\">");
        if (!string.IsNullOrWhiteSpace(title))
        {
            sb.Append("<span class=\"gn-df-title\">").Append(Encode(title)).Append("</span>");
        }
        sb.Append("<span class=\"gn-df-shape\">")
          .Append(totalRows.ToString("N0", CultureInfo.InvariantCulture))
          .Append(" rows × ")
          .Append(colCount.ToString("N0", CultureInfo.InvariantCulture))
          .Append(" cols</span>");
        sb.Append("</div>");

        if (colCount == 0)
        {
            sb.Append("<div class=\"gn-df-empty\">Empty DataFrame (0 columns)</div></div>");
            string emptyPlain = "(0 rows × 0 cols)";
            return new NotebookOutput(NotebookMimeTypes.TextHtml, sb.ToString(), PlainText: emptyPlain, Title: title);
        }

        sb.Append("<div class=\"gn-df-scroll\"><table class=\"gn-df-table\"><thead><tr><th class=\"gn-df-idx\">#</th>");
        var schemaDtos = new List<DataFrameColumnSchemaDto>(colCount);
        foreach (var col in df.Columns)
        {
            string dtype = FormatSeriesTypeBadge(col);
            schemaDtos.Add(new DataFrameColumnSchemaDto(col.Name, dtype));
            sb.Append("<th><div class=\"gn-df-col\"><span>")
              .Append(Encode(col.Name))
              .Append("</span><span class=\"gn-df-dtype\">")
              .Append(Encode(dtype))
              .Append("</span></div></th>");
        }
        sb.Append("</tr></thead><tbody>");

        var jsonRows = new List<IReadOnlyList<string?>>(displayRows);
        var plainSb = new StringBuilder(512);
        plainSb.AppendLine(string.Join(" | ", schemaDtos.ConvertAll(static s => $"{s.Name} ({s.DataType})")));

        for (int r = 0; r < displayRows; r++)
        {
            sb.Append("<tr><td class=\"gn-df-idx\">").Append(r.ToString(CultureInfo.InvariantCulture)).Append("</td>");
            var rowValues = new string?[colCount];
            for (int c = 0; c < colCount; c++)
            {
                var col = df.Columns[c];
                bool isNull = col.ValidityMask.IsNull(r);
                object? raw = isNull ? null : col.Get(r);
                if (raw is null)
                {
                    rowValues[c] = null;
                    sb.Append("<td><span class=\"gn-null\">null</span></td>");
                }
                else
                {
                    string formatted = FormatCellScalar(raw);
                    rowValues[c] = formatted;
                    bool isNumeric = raw is int or long or float or double or decimal or short or byte or sbyte or uint or ulong or ushort;
                    sb.Append(isNumeric ? "<td class=\"gn-num\">" : "<td>")
                      .Append(Encode(formatted))
                      .Append("</td>");
                }
            }
            sb.Append("</tr>");
            jsonRows.Add(rowValues);
            if (r < 20)
            {
                plainSb.AppendLine(string.Join(" | ", Array.ConvertAll(rowValues, static v => v ?? "null")));
            }
        }

        sb.Append("</tbody></table></div>");
        if (totalRows > displayRows)
        {
            sb.Append("<div class=\"gn-df-footer\">Showing first ")
              .Append(displayRows.ToString("N0", CultureInfo.InvariantCulture))
              .Append(" of ")
              .Append(totalRows.ToString("N0", CultureInfo.InvariantCulture))
              .Append(" rows</div>");
        }
        sb.Append("</div>");

        var summaryDto = new DataFrameJsonSummary(title, totalRows, colCount, schemaDtos, jsonRows);
        string jsonPayload = JsonSerializer.Serialize(summaryDto, RichOutputJsonContext.Default.DataFrameJsonSummary);

        var meta = new Dictionary<string, string>
        {
            ["rows"] = totalRows.ToString(CultureInfo.InvariantCulture),
            ["cols"] = colCount.ToString(CultureInfo.InvariantCulture)
        };

        return new NotebookOutput(
            NotebookMimeTypes.TextHtml,
            sb.ToString(),
            PlainText: plainSb.ToString().TrimEnd(),
            Title: title,
            JsonData: jsonPayload,
            Metadata: meta);
    }

    /// <summary>
    /// Formats a single Polaris <see cref="ISeries"/> as a single-column preview table.
    /// </summary>
    public static NotebookOutput FormatSeries(ISeries series, string? title = null, int maxRows = DefaultMaxTableRows)
    {
        ArgumentNullException.ThrowIfNull(series);
        using var wrapper = new DataFrame(new[] { series.Clone() });
        return FormatDataFrame(wrapper, title ?? series.Name, maxRows);
    }

    /// <summary>
    /// Renders a <see cref="Figure"/> to inline SVG (default) or Base64 PNG.
    /// </summary>
    public static NotebookOutput FormatFigure(
        Figure figure,
        string? title = null,
        int width = DefaultPlotWidth,
        int height = DefaultPlotHeight,
        bool preferSvg = true)
    {
        ArgumentNullException.ThrowIfNull(figure);
        int w = Math.Clamp(width, 200, 2400);
        int h = Math.Clamp(height, 150, 1600);

        if (preferSvg)
        {
            using var svg = new SvgGraphicsCanvas(w, h);
            figure.Render(svg, w, h);
            string svgMarkup = svg.ToString();
            return new NotebookOutput(
                NotebookMimeTypes.ImageSvg,
                svgMarkup,
                PlainText: $"[Glacier.Plot Figure ({w}×{h} SVG): {figure.Title ?? title ?? "Chart"}]",
                Title: title ?? figure.Title);
        }

        byte[] png = figure.RenderGlacierPng(w, h);
        return new NotebookOutput(
            NotebookMimeTypes.ImagePngBase64,
            Convert.ToBase64String(png),
            PlainText: $"[Glacier.Plot Figure ({w}×{h} PNG, {png.Length:N0} bytes)]",
            Title: title ?? figure.Title);
    }

    /// <summary>
    /// Encodes a <see cref="LinearFramebuffer"/> to a Base64 PNG notebook output.
    /// </summary>
    public static NotebookOutput FormatFramebuffer(LinearFramebuffer framebuffer, string? title = null)
    {
        ArgumentNullException.ThrowIfNull(framebuffer);
        byte[] png = PngEncoder.Encode(framebuffer);
        return new NotebookOutput(
            NotebookMimeTypes.ImagePngBase64,
            Convert.ToBase64String(png),
            PlainText: $"[Glacier.Graphics Framebuffer ({framebuffer.Width}×{framebuffer.Height} PNG, {png.Length:N0} bytes)]",
            Title: title);
    }

    /// <summary>
    /// Formats a runtime exception cleanly for display inside a cell output card.
    /// </summary>
    public static NotebookOutput FormatException(Exception exception, string? title = null)
    {
        ArgumentNullException.ThrowIfNull(exception);
        var sb = new StringBuilder(512);
        sb.Append("<div class=\"gn-err-card\"><div class=\"gn-err-title\">")
          .Append(Encode(exception.GetType().Name))
          .Append(": ")
          .Append(Encode(exception.Message))
          .Append("</div>");
        if (!string.IsNullOrWhiteSpace(exception.StackTrace))
        {
            sb.Append("<pre class=\"gn-err-stack\">")
              .Append(Encode(exception.StackTrace))
              .Append("</pre>");
        }
        sb.Append("</div>");

        return new NotebookOutput(
            NotebookMimeTypes.TextHtml,
            sb.ToString(),
            PlainText: exception.ToString(),
            Title: title ?? exception.GetType().Name);
    }

    private static NotebookOutput FormatDictionary(IDictionary dict, string? title, int maxRows)
    {
        int count = dict.Count;
        int shown = 0;
        var sb = new StringBuilder(512);
        var plain = new StringBuilder(256);

        sb.Append("<div class=\"gn-df-wrap\"><div class=\"gn-df-header\">");
        if (!string.IsNullOrWhiteSpace(title))
            sb.Append("<span class=\"gn-df-title\">").Append(Encode(title)).Append("</span>");
        sb.Append("<span class=\"gn-df-shape\">Dictionary · ").Append(count.ToString("N0", CultureInfo.InvariantCulture)).Append(" entries</span></div>");
        sb.Append("<div class=\"gn-df-scroll\"><table class=\"gn-df-table\"><thead><tr><th>Key</th><th>Value</th></tr></thead><tbody>");

        foreach (DictionaryEntry entry in dict)
        {
            if (shown >= maxRows) break;
            string k = FormatCellScalar(entry.Key);
            string v = entry.Value is null ? "null" : FormatCellScalar(entry.Value);
            sb.Append("<tr><td>").Append(Encode(k)).Append("</td><td>");
            if (entry.Value is null)
                sb.Append("<span class=\"gn-null\">null</span>");
            else
                sb.Append(Encode(v));
            sb.Append("</td></tr>");
            plain.AppendLine($"{k}: {v}");
            shown++;
        }

        sb.Append("</tbody></table></div></div>");
        return new NotebookOutput(NotebookMimeTypes.TextHtml, sb.ToString(), PlainText: plain.ToString().TrimEnd(), Title: title);
    }

    private static NotebookOutput FormatEnumerable(IEnumerable enumerable, string? title, int maxRows)
    {
        var items = new List<string>();
        int total = 0;
        foreach (object? item in enumerable)
        {
            if (total < maxRows)
            {
                items.Add(item is null ? "null" : FormatCellScalar(item));
            }
            total++;
            if (total >= maxRows + 1000) break;
        }

        var sb = new StringBuilder(512);
        sb.Append("<div class=\"gn-df-wrap\"><div class=\"gn-df-header\">");
        if (!string.IsNullOrWhiteSpace(title))
            sb.Append("<span class=\"gn-df-title\">").Append(Encode(title)).Append("</span>");
        sb.Append("<span class=\"gn-df-shape\">Sequence · ").Append(items.Count.ToString("N0", CultureInfo.InvariantCulture)).Append(" shown</span></div>");
        sb.Append("<div class=\"gn-df-scroll\"><table class=\"gn-df-table\"><thead><tr><th class=\"gn-df-idx\">#</th><th>Value</th></tr></thead><tbody>");
        for (int i = 0; i < items.Count; i++)
        {
            sb.Append("<tr><td class=\"gn-df-idx\">").Append(i.ToString(CultureInfo.InvariantCulture)).Append("</td><td>");
            if (items[i] == "null")
                sb.Append("<span class=\"gn-null\">null</span>");
            else
                sb.Append(Encode(items[i]));
            sb.Append("</td></tr>");
        }
        sb.Append("</tbody></table></div></div>");

        return new NotebookOutput(
            NotebookMimeTypes.TextHtml,
            sb.ToString(),
            PlainText: string.Join(", ", items),
            Title: title);
    }

    private static string FormatSeriesTypeBadge(ISeries series)
    {
        Type t = series.DataType;
        if (t == typeof(int)) return "i32";
        if (t == typeof(long)) return "i64";
        if (t == typeof(float)) return "f32";
        if (t == typeof(double)) return "f64";
        if (t == typeof(decimal)) return "dec";
        if (t == typeof(bool)) return "bool";
        if (t == typeof(string)) return "utf8";
        if (t == typeof(DateTime)) return "dt";
        return t.Name.ToLowerInvariant();
    }

    private static string FormatCellScalar(object value)
    {
        if (value is DateTime dt)
            return dt.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
        if (value is double d)
            return d.ToString("G8", CultureInfo.InvariantCulture);
        if (value is float f)
            return f.ToString("G6", CultureInfo.InvariantCulture);
        if (value is IFormattable fmt)
            return fmt.ToString(null, CultureInfo.InvariantCulture);
        return value.ToString() ?? string.Empty;
    }

    private static bool IsPngHeader(byte[] bytes)
        => bytes.Length >= 8
        && bytes[0] == 0x89 && bytes[1] == 0x50 && bytes[2] == 0x4E && bytes[3] == 0x47
        && bytes[4] == 0x0D && bytes[5] == 0x0A && bytes[6] == 0x1A && bytes[7] == 0x0A;

    private static string Encode(string value) => WebUtility.HtmlEncode(value);
}
