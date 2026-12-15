using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Glacier.Graphics.Codecs.Jpeg;
using Glacier.Graphics.Codecs.Png;
using Glacier.Graphics.Codecs.Webp;
using Glacier.Graphics.Raster;
using Glacier.Notebook.Core.Kernel;
using Glacier.Notebook.Core.Models;
using Glacier.Notebook.Core.Widgets;
using Glacier.Plot.Figures;
using Glacier.Plot.Rendering;
using Glacier.Plot.Statistical.Grammar;
using Glacier.Polaris;
using Glacier.Polaris.Data;
using Glacier.Scrape.Extract;
using Glacier.Vision.Core;
using Glacier.Vision.Io;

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
/// Target image serialization format when rendering <see cref="Figure"/> or <see cref="LinearFramebuffer"/> outputs.
/// </summary>
public enum PlotOutputFormat
{
    Svg,
    Png,
    Jpeg,
    Webp
}

/// <summary>
/// Converts .NET objects, Glacier.Polaris DataFrames, Glacier.Plot figures/charts,
/// Glacier.Graphics framebuffers, Glacier.Scrape extracted content, Glacier.Vision images,
/// reactive widgets, diagnostics, and exceptions into MIME-typed notebook outputs.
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

        if (value is NotebookWidgetDefinition widget)
            return FormatWidget(widget);

        if (value is ExtractedContent extracted)
            return FormatExtractedContent(extracted, title);

        if (value is MarkdownDocumentResult mdResult)
            return FormatMarkdownDocument(mdResult, title);

        if (value is ImageBuffer<Rgb24> rgbImage)
            return FormatVisionImage(rgbImage, title);

        if (value is ImageBuffer<Gray8> grayImage)
            return FormatVisionImage(grayImage, title);

        if (value is LinearFramebuffer fb)
            return FormatFramebuffer(fb, title);

        if (value is byte[] bytes)
        {
            if (IsPngHeader(bytes))
            {
                return new NotebookOutput(
                    NotebookMimeTypes.ImagePngBase64,
                    Convert.ToBase64String(bytes),
                    PlainText: $"[PNG Image: {bytes.Length:N0} bytes]",
                    Title: title);
            }
            if (IsJpegHeader(bytes))
            {
                return new NotebookOutput(
                    NotebookMimeTypes.ImageJpegBase64,
                    Convert.ToBase64String(bytes),
                    PlainText: $"[JPEG Image: {bytes.Length:N0} bytes]",
                    Title: title);
            }
            if (IsWebpHeader(bytes))
            {
                return new NotebookOutput(
                    NotebookMimeTypes.ImageWebpBase64,
                    Convert.ToBase64String(bytes),
                    PlainText: $"[WebP Image: {bytes.Length:N0} bytes]",
                    Title: title);
            }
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
    /// Renders a <see cref="Figure"/> in the requested <see cref="PlotOutputFormat"/> (SVG, PNG, JPEG, or WebP).
    /// </summary>
    public static NotebookOutput FormatFigure(
        Figure figure,
        PlotOutputFormat format,
        string? title = null,
        int width = DefaultPlotWidth,
        int height = DefaultPlotHeight,
        int jpegQuality = 90)
    {
        ArgumentNullException.ThrowIfNull(figure);
        int w = Math.Clamp(width, 200, 2400);
        int h = Math.Clamp(height, 150, 1600);

        return format switch
        {
            PlotOutputFormat.Svg => FormatFigure(figure, title, w, h, preferSvg: true),
            PlotOutputFormat.Png => FormatFigure(figure, title, w, h, preferSvg: false),
            PlotOutputFormat.Jpeg => new NotebookOutput(
                NotebookMimeTypes.ImageJpegBase64,
                Convert.ToBase64String(figure.RenderGlacierJpeg(w, h, Math.Clamp(jpegQuality, 1, 100))),
                PlainText: $"[Glacier.Plot Figure ({w}×{h} JPEG)]",
                Title: title ?? figure.Title),
            PlotOutputFormat.Webp => new NotebookOutput(
                NotebookMimeTypes.ImageWebpBase64,
                Convert.ToBase64String(figure.RenderGlacierWebp(w, h)),
                PlainText: $"[Glacier.Plot Figure ({w}×{h} WebP)]",
                Title: title ?? figure.Title),
            _ => FormatFigure(figure, title, w, h, preferSvg: true)
        };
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
    /// Encodes a <see cref="LinearFramebuffer"/> to a Base64 JPEG notebook output via <c>Glacier.Graphics 2.0.0</c>.
    /// </summary>
    public static NotebookOutput FormatFramebufferAsJpeg(LinearFramebuffer framebuffer, string? title = null, int quality = 90)
    {
        ArgumentNullException.ThrowIfNull(framebuffer);
        byte[] jpeg = Glacier.Graphics.Codecs.Jpeg.JpegEncoder.Encode(
            framebuffer,
            new Glacier.Graphics.Codecs.Jpeg.JpegEncodeOptions { Quality = Math.Clamp(quality, 1, 100) });
        return new NotebookOutput(
            NotebookMimeTypes.ImageJpegBase64,
            Convert.ToBase64String(jpeg),
            PlainText: $"[Glacier.Graphics Framebuffer ({framebuffer.Width}×{framebuffer.Height} JPEG, {jpeg.Length:N0} bytes)]",
            Title: title);
    }

    /// <summary>
    /// Encodes a <see cref="LinearFramebuffer"/> to a lossless Base64 WebP notebook output via <c>Glacier.Graphics 2.0.0</c>.
    /// </summary>
    public static NotebookOutput FormatFramebufferAsWebp(LinearFramebuffer framebuffer, string? title = null)
    {
        ArgumentNullException.ThrowIfNull(framebuffer);
        byte[] webp = WebpEncoder.EncodeLossless(framebuffer);
        return new NotebookOutput(
            NotebookMimeTypes.ImageWebpBase64,
            Convert.ToBase64String(webp),
            PlainText: $"[Glacier.Graphics Framebuffer ({framebuffer.Width}×{framebuffer.Height} WebP, {webp.Length:N0} bytes)]",
            Title: title);
    }

    /// <summary>
    /// Formats a reactive widget descriptor for UI rendering via <c>application/vnd.glacier.widget+json</c>.
    /// </summary>
    public static NotebookOutput FormatWidget(NotebookWidgetDefinition widget)
    {
        ArgumentNullException.ThrowIfNull(widget);
        string json = JsonSerializer.Serialize(widget, NotebookWidgetJsonContext.Default.NotebookWidgetDefinition);
        string preview = widget.Kind switch
        {
            NotebookWidgetKind.Slider => $"{widget.Label} = {widget.NumericValue?.ToString("G6", CultureInfo.InvariantCulture)}",
            NotebookWidgetKind.Toggle => $"{widget.Label} = {widget.BoolValue}",
            _ => $"{widget.Label} = {widget.StringValue}"
        };
        return new NotebookOutput(
            NotebookMimeTypes.GlacierWidgetJson,
            json,
            PlainText: preview,
            Title: widget.Label,
            JsonData: json);
    }

    /// <summary>
    /// Formats a <see cref="Glacier.Scrape.Extract.ExtractedContent"/> payload from <c>Glacier.Scrape 2.0.0</c>.
    /// </summary>
    public static NotebookOutput FormatExtractedContent(ExtractedContent content, string? title = null)
    {
        ArgumentNullException.ThrowIfNull(content);
        string resolvedTitle = title ?? (string.IsNullOrWhiteSpace(content.Title) ? "Extracted Content" : content.Title);
        string body = string.IsNullOrWhiteSpace(content.PlainText) ? content.CleanHtml : content.PlainText;
        string html = $"<div class=\"gn-md\"><h3>{Encode(resolvedTitle)}</h3><p>{Encode(body)}</p></div>";
        return new NotebookOutput(
            NotebookMimeTypes.TextHtml,
            html,
            PlainText: body,
            Title: resolvedTitle);
    }

    /// <summary>
    /// Formats a <see cref="Glacier.Scrape.Extract.MarkdownDocumentResult"/> payload from <c>Glacier.Scrape 2.0.0</c>.
    /// </summary>
    public static NotebookOutput FormatMarkdownDocument(MarkdownDocumentResult document, string? title = null)
    {
        ArgumentNullException.ThrowIfNull(document);
        string resolvedTitle = title ?? (string.IsNullOrWhiteSpace(document.Metadata?.Title) ? "Markdown Document" : document.Metadata.Title);
        string html = MarkdownCellRenderer.RenderHtml(document.Markdown ?? string.Empty);
        return new NotebookOutput(
            NotebookMimeTypes.TextHtml,
            html,
            PlainText: document.Markdown ?? string.Empty,
            Title: resolvedTitle);
    }

    /// <summary>
    /// Encodes a <see cref="ImageBuffer{Rgb24}"/> from <c>Glacier.Vision 2.0.0</c> as a Base64 PNG output.
    /// </summary>
    public static NotebookOutput FormatVisionImage(ImageBuffer<Rgb24> image, string? title = null)
    {
        ArgumentNullException.ThrowIfNull(image);
        byte[] png = ImageCodecBridge.EncodePng(image.AsReadOnlyView());
        return new NotebookOutput(
            NotebookMimeTypes.ImagePngBase64,
            Convert.ToBase64String(png),
            PlainText: $"[Glacier.Vision RGB24 ({image.Width}×{image.Height} PNG, {png.Length:N0} bytes)]",
            Title: title);
    }

    /// <summary>
    /// Encodes a <see cref="ImageBuffer{Gray8}"/> from <c>Glacier.Vision 2.0.0</c> as a Base64 PNG output.
    /// </summary>
    public static NotebookOutput FormatVisionImage(ImageBuffer<Gray8> image, string? title = null)
    {
        ArgumentNullException.ThrowIfNull(image);
        byte[] png = ImageCodecBridge.EncodePng(image.AsReadOnlyView());
        return new NotebookOutput(
            NotebookMimeTypes.ImagePngBase64,
            Convert.ToBase64String(png),
            PlainText: $"[Glacier.Vision Gray8 ({image.Width}×{image.Height} PNG, {png.Length:N0} bytes)]",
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

    private static bool IsJpegHeader(byte[] bytes)
        => bytes.Length >= 3
        && bytes[0] == 0xFF && bytes[1] == 0xD8 && bytes[2] == 0xFF;

    private static bool IsWebpHeader(byte[] bytes)
        => bytes.Length >= 12
        && bytes[0] == 'R' && bytes[1] == 'I' && bytes[2] == 'F' && bytes[3] == 'F'
        && bytes[8] == 'W' && bytes[9] == 'E' && bytes[10] == 'B' && bytes[11] == 'P';

    private static string Encode(string value) => WebUtility.HtmlEncode(value);
}
