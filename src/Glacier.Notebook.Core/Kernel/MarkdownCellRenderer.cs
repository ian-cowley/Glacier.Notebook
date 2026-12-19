using System;
using System.Diagnostics;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using Glacier.DocTree.Core;
using Glacier.DocTree.Parser;
using Glacier.Notebook.Core.Models;

namespace Glacier.Notebook.Core.Kernel;

/// <summary>
/// Renders notebook Markdown cells to sanitized HTML using <see cref="SpanMarkdownParser"/>
/// from Glacier.DocTree.
/// </summary>
public static partial class MarkdownCellRenderer
{
    [GeneratedRegex(@"`([^`]+)`")]
    private static partial Regex InlineCodeRegex();

    [GeneratedRegex(@"\*\*([^*]+)\*\*")]
    private static partial Regex BoldRegex();

    [GeneratedRegex(@"(?<!\*)\*([^*]+)\*(?!\*)")]
    private static partial Regex ItalicRegex();

    [GeneratedRegex(@"\[([^\]]+)\]\((https?://[^\s\)]+)\)")]
    private static partial Regex SafeLinkRegex();

    /// <summary>
    /// Parses Markdown via <see cref="SpanMarkdownParser"/> and renders HTML wrapped in a <see cref="CellExecutionResult"/>.
    /// </summary>
    public static CellExecutionResult Execute(string markdown, int executionOrder, NotebookSessionState session)
    {
        var sw = Stopwatch.StartNew();
        long allocBefore = GC.GetAllocatedBytesForCurrentThread();

        string html = RenderHtml(markdown ?? string.Empty);

        long allocBytes = Math.Max(0, GC.GetAllocatedBytesForCurrentThread() - allocBefore);
        sw.Stop();

        var output = new NotebookOutput(
            NotebookMimeTypes.TextHtml,
            html,
            PlainText: markdown ?? string.Empty);

        return new CellExecutionResult(
            ExecutionOrder: executionOrder,
            Success: true,
            StdOut: string.Empty,
            Outputs: new[] { output },
            Diagnostics: Array.Empty<CellDiagnostic>(),
            ErrorMessage: null,
            StackTrace: null,
            ElapsedMs: sw.Elapsed.TotalMilliseconds,
            AllocatedBytes: allocBytes,
            Variables: session.CaptureSnapshots());
    }

    /// <summary>
    /// Parses Markdown text into a Glacier.DocTree AST and serializes safe HTML.
    /// </summary>
    public static string RenderHtml(string markdown)
    {
        if (string.IsNullOrWhiteSpace(markdown))
            return "<div class=\"gn-md-empty\">Empty Markdown cell</div>";

        DocNode root = SpanMarkdownParser.Parse(markdown.AsSpan());
        var sb = new StringBuilder(markdown.Length * 2);
        sb.Append("<div class=\"gn-md\">");
        RenderChildren(root, sb);
        sb.Append("</div>");
        return sb.ToString();
    }

    private static void RenderChildren(DocNode node, StringBuilder sb)
    {
        foreach (var child in node.Children)
        {
            RenderNode(child, sb);
        }
    }

    private static void RenderNode(DocNode node, StringBuilder sb)
    {
        switch (node.Type)
        {
            case NodeType.Header1:
            case NodeType.Header2:
            case NodeType.Header3:
            case NodeType.Header4:
            case NodeType.Header5:
            case NodeType.Header6:
                int level = (int)node.Type;
                sb.Append($"<h{level}>")
                  .Append(RenderInline(node.Content))
                  .Append($"</h{level}>");
                RenderChildren(node, sb);
                break;

            case NodeType.CodeBlock:
                RenderCodeBlock(node.Content, sb);
                break;

            case NodeType.List:
                RenderList(node.Content, sb);
                break;

            case NodeType.Paragraph:
                sb.Append("<p>").Append(RenderInline(node.Content)).Append("</p>");
                break;

            default:
                RenderChildren(node, sb);
                break;
        }
    }

    private static void RenderCodeBlock(string raw, StringBuilder sb)
    {
        string[] lines = raw.Replace("\r\n", "\n").Split('\n');
        int start = 0;
        int end = lines.Length;
        string lang = string.Empty;

        if (lines.Length > 0 && lines[0].TrimStart().StartsWith("```", StringComparison.Ordinal))
        {
            lang = lines[0].TrimStart()[3..].Trim();
            start = 1;
        }
        if (end > start && lines[end - 1].TrimStart().StartsWith("```", StringComparison.Ordinal))
        {
            end--;
        }

        string body = string.Join('\n', lines, start, Math.Max(0, end - start));
        string langBadge = string.IsNullOrWhiteSpace(lang)
            ? string.Empty
            : $" data-lang=\"{WebUtility.HtmlEncode(lang)}\"";
        sb.Append($"<pre class=\"gn-md-code\"{langBadge}><code>")
          .Append(WebUtility.HtmlEncode(body))
          .Append("</code></pre>");
    }

    private static void RenderList(string raw, StringBuilder sb)
    {
        string[] lines = raw.Replace("\r\n", "\n").Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (lines.Length == 0) return;

        bool ordered = lines[0].Length > 0 && char.IsDigit(lines[0][0]);
        string tag = ordered ? "ol" : "ul";
        sb.Append('<').Append(tag).Append('>');

        foreach (string line in lines)
        {
            string trimmed = line.TrimStart();
            if (trimmed.Length == 0) continue;
            string itemText;
            if (ordered)
            {
                int dot = trimmed.IndexOf('.');
                itemText = dot >= 0 && dot + 1 < trimmed.Length ? trimmed[(dot + 1)..].TrimStart() : trimmed;
            }
            else
            {
                itemText = trimmed.Length >= 2 ? trimmed[2..].TrimStart() : trimmed;
            }
            sb.Append("<li>").Append(RenderInline(itemText)).Append("</li>");
        }

        sb.Append("</").Append(tag).Append('>');
    }

    private static string RenderInline(string text)
    {
        string encoded = WebUtility.HtmlEncode(text);
        encoded = InlineCodeRegex().Replace(encoded, "<code>$1</code>");
        encoded = BoldRegex().Replace(encoded, "<strong>$1</strong>");
        encoded = ItalicRegex().Replace(encoded, "<em>$1</em>");
        encoded = SafeLinkRegex().Replace(encoded, "<a href=\"$2\" target=\"_blank\" rel=\"noopener noreferrer\">$1</a>");
        return encoded;
    }
}
