using System;
using System.Collections.Generic;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace Glacier.Notebook.Core.Rendering;

/// <summary>
/// Zero-dependency, Native-AOT-safe allowlist sanitizer for HTML and SVG notebook cell outputs.
/// Drops executable tags, event-handler attributes, foreignObject/style/script blocks, and unsafe URIs.
/// </summary>
public static class NotebookHtmlSanitizer
{
    private static readonly HashSet<string> AllowedHtmlTags = new(StringComparer.OrdinalIgnoreCase)
    {
        "div", "span", "p", "b", "strong", "i", "em", "u", "s", "code", "pre", "blockquote",
        "ul", "ol", "li", "h1", "h2", "h3", "h4", "h5", "h6",
        "table", "thead", "tbody", "tfoot", "tr", "th", "td", "caption",
        "br", "hr", "details", "summary", "sup", "sub", "kbd", "mark", "small", "a", "img"
    };

    private static readonly HashSet<string> VoidHtmlTags = new(StringComparer.OrdinalIgnoreCase)
    {
        "br", "hr", "img"
    };

    private static readonly HashSet<string> DropWithContentHtmlTags = new(StringComparer.OrdinalIgnoreCase)
    {
        "script", "style", "iframe", "frame", "frameset", "object", "embed", "applet",
        "svg", "math", "foreignobject", "noscript", "template", "textarea", "title"
    };

    private static readonly HashSet<string> AllowedHtmlAttrs = new(StringComparer.OrdinalIgnoreCase)
    {
        "class", "title", "colspan", "rowspan", "scope", "data-lang", "data-testid",
        "aria-label", "aria-hidden", "role", "alt", "width", "height", "href", "src", "style"
    };

    private static readonly HashSet<string> AllowedSvgTags = new(StringComparer.OrdinalIgnoreCase)
    {
        "svg", "g", "path", "rect", "circle", "ellipse", "line", "polyline", "polygon",
        "text", "tspan", "defs", "lineargradient", "radialgradient", "stop",
        "clippath", "mask", "pattern", "marker", "title", "desc"
    };

    private static readonly HashSet<string> DropWithContentSvgTags = new(StringComparer.OrdinalIgnoreCase)
    {
        "script", "style", "foreignobject", "iframe", "object", "embed", "applet",
        "a", "use", "image", "animate", "animatetransform", "animatemotion", "set"
    };

    private static readonly Dictionary<string, string> SvgTagCanonicalNames = new(StringComparer.OrdinalIgnoreCase)
    {
        ["lineargradient"] = "linearGradient",
        ["radialgradient"] = "radialGradient",
        ["clippath"] = "clipPath"
    };

    private static readonly HashSet<string> AllowedSvgAttrs = new(StringComparer.OrdinalIgnoreCase)
    {
        "viewbox", "xmlns", "width", "height", "x", "y", "x1", "y1", "x2", "y2",
        "cx", "cy", "r", "rx", "ry", "d", "points",
        "fill", "fill-opacity", "fill-rule",
        "stroke", "stroke-width", "stroke-dasharray", "stroke-dashoffset",
        "stroke-linecap", "stroke-linejoin", "stroke-opacity",
        "opacity", "transform", "text-anchor", "dominant-baseline", "alignment-baseline",
        "font-family", "font-size", "font-weight", "font-style", "letter-spacing",
        "id", "offset", "stop-color", "stop-opacity", "gradientunits", "gradienttransform",
        "clip-path", "mask", "marker-start", "marker-mid", "marker-end",
        "preserveaspectratio", "class", "role", "aria-label", "aria-hidden", "style"
    };

    private static readonly Dictionary<string, string> SvgAttrCanonicalNames = new(StringComparer.OrdinalIgnoreCase)
    {
        ["viewbox"] = "viewBox",
        ["gradientunits"] = "gradientUnits",
        ["gradienttransform"] = "gradientTransform",
        ["preserveaspectratio"] = "preserveAspectRatio"
    };

    private static readonly Regex SafeDataImageRegex = new(
        @"^data:image/(?:png|jpeg|webp);base64,[A-Za-z0-9+/=\s]+$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex SafeLocalUrlFragmentRegex = new(
        @"^url\(\s*#[A-Za-z0-9_.:-]+\s*\)$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>
    /// Sanitizes HTML output using a strict element, attribute, URI, and CSS declaration allowlist.
    /// </summary>
    public static string SanitizeHtml(string? html)
    {
        if (string.IsNullOrEmpty(html))
        {
            return string.Empty;
        }

        return SanitizeMarkup(html, isSvg: false);
    }

    /// <summary>
    /// Sanitizes SVG output to allow only static vector geometry and safe presentation attributes.
    /// </summary>
    public static string SanitizeSvg(string? svg)
    {
        if (string.IsNullOrEmpty(svg))
        {
            return string.Empty;
        }

        string sanitized = SanitizeMarkup(svg, isSvg: true).Trim();
        if (!sanitized.StartsWith("<svg", StringComparison.OrdinalIgnoreCase))
        {
            return string.Empty;
        }

        return sanitized;
    }

    /// <summary>
    /// Sanitizes SVG markup and encodes it as UTF-8 Base64 suitable for an <c>&lt;img src="data:image/svg+xml;base64,..."&gt;</c> tag.
    /// </summary>
    public static string ToSanitizedSvgBase64(string? svg)
    {
        string sanitized = SanitizeSvg(svg);
        if (string.IsNullOrEmpty(sanitized))
        {
            return string.Empty;
        }

        return Convert.ToBase64String(Encoding.UTF8.GetBytes(sanitized));
    }

    private static string SanitizeMarkup(string input, bool isSvg)
    {
        var allowedTags = isSvg ? AllowedSvgTags : AllowedHtmlTags;
        var dropWithContent = isSvg ? DropWithContentSvgTags : DropWithContentHtmlTags;
        var allowedAttrs = isSvg ? AllowedSvgAttrs : AllowedHtmlAttrs;

        var sb = new StringBuilder(input.Length);
        var openStack = new Stack<string>();
        string? skipUntilCloseTag = null;
        int skipDepth = 0;

        int i = 0;
        int n = input.Length;

        while (i < n)
        {
            int lt = input.IndexOf('<', i);
            if (lt < 0)
            {
                if (skipUntilCloseTag is null)
                {
                    AppendEncodedText(sb, input.AsSpan(i));
                }
                break;
            }

            if (lt > i && skipUntilCloseTag is null)
            {
                AppendEncodedText(sb, input.AsSpan(i, lt - i));
            }

            // Strip HTML/XML comments and processing instructions / DOCTYPE / CDATA entirely.
            if (lt + 1 < n && (input[lt + 1] == '!' || input[lt + 1] == '?'))
            {
                if (lt + 3 < n && input[lt + 1] == '!' && input[lt + 2] == '-' && input[lt + 3] == '-')
                {
                    int endComment = input.IndexOf("-->", lt + 4, StringComparison.Ordinal);
                    i = endComment >= 0 ? endComment + 3 : n;
                }
                else
                {
                    int endDecl = input.IndexOf('>', lt + 2);
                    i = endDecl >= 0 ? endDecl + 1 : n;
                }
                continue;
            }

            // Parse tag token respecting quoted attribute values.
            int gt = FindTagEnd(input, lt + 1);
            if (gt < 0)
            {
                // Truncated/malformed trailing markup: drop to avoid tag-smuggling/mXSS.
                break;
            }

            int pos = lt + 1;
            while (pos < gt && char.IsWhiteSpace(input[pos])) pos++;

            bool isClosing = false;
            if (pos < gt && input[pos] == '/')
            {
                isClosing = true;
                pos++;
                while (pos < gt && char.IsWhiteSpace(input[pos])) pos++;
            }

            int nameStart = pos;
            while (pos < gt && (char.IsLetterOrDigit(input[pos]) || input[pos] is '-' or '_' or ':'))
            {
                pos++;
            }

            if (pos == nameStart)
            {
                // Not a valid tag name; treat '<' as escaped literal text if not skipping.
                if (skipUntilCloseTag is null)
                {
                    sb.Append("&lt;");
                }
                i = lt + 1;
                continue;
            }

            string rawTagName = input[nameStart..pos];
            string lowerTag = rawTagName.ToLowerInvariant();

            if (skipUntilCloseTag is not null)
            {
                if (string.Equals(lowerTag, skipUntilCloseTag, StringComparison.OrdinalIgnoreCase))
                {
                    if (isClosing)
                    {
                        skipDepth--;
                        if (skipDepth <= 0)
                        {
                            skipUntilCloseTag = null;
                            skipDepth = 0;
                        }
                    }
                    else if (!IsSelfClosing(input, pos, gt))
                    {
                        skipDepth++;
                    }
                }
                i = gt + 1;
                continue;
            }

            if (isClosing)
            {
                if (allowedTags.Contains(lowerTag) && openStack.Contains(lowerTag))
                {
                    while (openStack.Count > 0)
                    {
                        string top = openStack.Pop();
                        string emitName = FormatTagName(top, isSvg);
                        sb.Append("</").Append(emitName).Append('>');
                        if (string.Equals(top, lowerTag, StringComparison.Ordinal))
                        {
                            break;
                        }
                    }
                }
                i = gt + 1;
                continue;
            }

            bool selfClosing = IsSelfClosing(input, pos, gt);

            if (!allowedTags.Contains(lowerTag))
            {
                if (!selfClosing && dropWithContent.Contains(lowerTag))
                {
                    skipUntilCloseTag = lowerTag;
                    skipDepth = 1;
                }
                i = gt + 1;
                continue;
            }

            string canonicalTag = FormatTagName(lowerTag, isSvg);
            sb.Append('<').Append(canonicalTag);

            bool hasAnchorHref = false;
            var attrsEnd = selfClosing ? FindSlashBeforeGt(input, pos, gt) : gt;
            EmitSanitizedAttributes(sb, input, pos, attrsEnd, lowerTag, isSvg, allowedAttrs, ref hasAnchorHref);

            if (!isSvg && lowerTag == "a" && hasAnchorHref)
            {
                sb.Append(" rel=\"noopener noreferrer\"");
            }

            if (selfClosing || (!isSvg && VoidHtmlTags.Contains(lowerTag)))
            {
                sb.Append(isSvg ? " />" : ">");
            }
            else
            {
                sb.Append('>');
                openStack.Push(lowerTag);
            }

            i = gt + 1;
        }

        while (openStack.Count > 0)
        {
            string top = openStack.Pop();
            sb.Append("</").Append(FormatTagName(top, isSvg)).Append('>');
        }

        return sb.ToString();
    }

    private static void EmitSanitizedAttributes(
        StringBuilder sb,
        string input,
        int start,
        int end,
        string tagName,
        bool isSvg,
        HashSet<string> allowedAttrs,
        ref bool hasAnchorHref)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        int pos = start;

        while (pos < end)
        {
            while (pos < end && char.IsWhiteSpace(input[pos])) pos++;
            if (pos >= end) break;

            int attrStart = pos;
            while (pos < end && !char.IsWhiteSpace(input[pos]) && input[pos] != '=' && input[pos] != '/' && input[pos] != '>')
            {
                pos++;
            }

            if (pos == attrStart)
            {
                pos++;
                continue;
            }

            string rawAttrName = input[attrStart..pos];
            string lowerAttr = rawAttrName.ToLowerInvariant();

            while (pos < end && char.IsWhiteSpace(input[pos])) pos++;

            string rawAttrValue = string.Empty;
            if (pos < end && input[pos] == '=')
            {
                pos++;
                while (pos < end && char.IsWhiteSpace(input[pos])) pos++;
                if (pos < end && (input[pos] == '"' || input[pos] == '\''))
                {
                    char quote = input[pos++];
                    int valStart = pos;
                    while (pos < end && input[pos] != quote) pos++;
                    rawAttrValue = input[valStart..pos];
                    if (pos < end) pos++;
                }
                else
                {
                    int valStart = pos;
                    while (pos < end && !char.IsWhiteSpace(input[pos]) && input[pos] != '>') pos++;
                    rawAttrValue = input[valStart..pos];
                }
            }

            if (lowerAttr.StartsWith("on", StringComparison.Ordinal) ||
                lowerAttr is "href" or "xlink:href" && isSvg ||
                lowerAttr == "srcdoc" ||
                lowerAttr == "formaction" ||
                !allowedAttrs.Contains(lowerAttr) ||
                !seen.Add(lowerAttr))
            {
                continue;
            }

            string decodedValue = WebUtility.HtmlDecode(rawAttrValue);

            if (lowerAttr == "href")
            {
                if (isSvg || tagName != "a" || !IsSafeAnchorHref(decodedValue))
                {
                    continue;
                }
                hasAnchorHref = true;
            }
            else if (lowerAttr == "src")
            {
                if (isSvg || tagName != "img" || !IsSafeImageDataUri(decodedValue))
                {
                    continue;
                }
            }
            else if (lowerAttr == "style")
            {
                string safeStyle = SanitizeInlineStyle(decodedValue, isSvg);
                if (string.IsNullOrEmpty(safeStyle))
                {
                    continue;
                }
                decodedValue = safeStyle;
            }
            else if (lowerAttr is "clip-path" or "mask" or "marker-start" or "marker-mid" or "marker-end")
            {
                string trimmedRef = decodedValue.Trim();
                if (!SafeLocalUrlFragmentRegex.IsMatch(trimmedRef))
                {
                    continue;
                }
                decodedValue = trimmedRef;
            }
            else if (lowerAttr == "fill" || lowerAttr == "stroke")
            {
                string trimmedPaint = decodedValue.Trim();
                if (trimmedPaint.StartsWith("url(", StringComparison.OrdinalIgnoreCase) &&
                    !SafeLocalUrlFragmentRegex.IsMatch(trimmedPaint))
                {
                    continue;
                }
            }
            else if (lowerAttr == "xmlns")
            {
                if (!isSvg || tagName != "svg" || !string.Equals(decodedValue.Trim(), "http://www.w3.org/2000/svg", StringComparison.Ordinal))
                {
                    continue;
                }
            }

            string canonicalAttr = isSvg && SvgAttrCanonicalNames.TryGetValue(lowerAttr, out var mapped)
                ? mapped
                : lowerAttr;

            sb.Append(' ').Append(canonicalAttr).Append("=\"");
            AppendEncodedAttrValue(sb, decodedValue);
            sb.Append('"');
        }
    }

    private static bool IsSafeAnchorHref(string value)
    {
        string cleaned = StripAsciiControlsAndWhitespace(value);
        if (cleaned.Length == 0)
        {
            return false;
        }
        if (cleaned.StartsWith('#'))
        {
            return true;
        }
        return Uri.TryCreate(cleaned, UriKind.Absolute, out Uri? uri) &&
               (string.Equals(uri.Scheme, Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase));
    }

    private static bool IsSafeImageDataUri(string value)
    {
        string trimmed = value.Trim();
        return SafeDataImageRegex.IsMatch(trimmed);
    }

    private static string SanitizeInlineStyle(string style, bool isSvg)
    {
        string[] declarations = style.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var kept = new List<string>(declarations.Length);

        foreach (string decl in declarations)
        {
            int colon = decl.IndexOf(':');
            if (colon <= 0 || colon >= decl.Length - 1)
            {
                continue;
            }

            string prop = decl[..colon].Trim().ToLowerInvariant();
            string val = decl[(colon + 1)..].Trim();
            string valLower = StripAsciiControlsAndWhitespace(val).ToLowerInvariant();

            if (valLower.Contains("expression(", StringComparison.Ordinal) ||
                valLower.Contains("javascript:", StringComparison.Ordinal) ||
                valLower.Contains("vbscript:", StringComparison.Ordinal) ||
                valLower.Contains("@import", StringComparison.Ordinal) ||
                valLower.Contains("-moz-binding", StringComparison.Ordinal) ||
                prop is "behavior" or "-moz-binding" or "position" or "z-index")
            {
                continue;
            }

            if (valLower.Contains("url(", StringComparison.Ordinal))
            {
                if (!isSvg || !SafeLocalUrlFragmentRegex.IsMatch(val))
                {
                    continue;
                }
            }

            if (prop.Length == 0 || !IsSafeCssPropName(prop))
            {
                continue;
            }

            kept.Add($"{prop}: {val}");
        }

        return string.Join("; ", kept);
    }

    private static bool IsSafeCssPropName(string prop)
    {
        foreach (char c in prop)
        {
            if (!(char.IsAsciiLetterOrDigit(c) || c == '-'))
            {
                return false;
            }
        }
        return true;
    }

    private static string StripAsciiControlsAndWhitespace(string value)
    {
        var sb = new StringBuilder(value.Length);
        foreach (char c in value)
        {
            if (c > 0x20 && c != 0x7F)
            {
                sb.Append(c);
            }
        }
        return sb.ToString();
    }

    private static string FormatTagName(string lowerTag, bool isSvg)
    {
        if (isSvg && SvgTagCanonicalNames.TryGetValue(lowerTag, out string? mapped))
        {
            return mapped;
        }
        return lowerTag;
    }

    private static int FindTagEnd(string input, int start)
    {
        char quote = '\0';
        for (int i = start; i < input.Length; i++)
        {
            char c = input[i];
            if (quote != '\0')
            {
                if (c == quote) quote = '\0';
            }
            else if (c == '"' || c == '\'')
            {
                quote = c;
            }
            else if (c == '>')
            {
                return i;
            }
        }
        return -1;
    }

    private static bool IsSelfClosing(string input, int pos, int gt)
    {
        int j = gt - 1;
        while (j >= pos && char.IsWhiteSpace(input[j])) j--;
        return j >= pos && input[j] == '/';
    }

    private static int FindSlashBeforeGt(string input, int pos, int gt)
    {
        int j = gt - 1;
        while (j >= pos && char.IsWhiteSpace(input[j])) j--;
        return (j >= pos && input[j] == '/') ? j : gt;
    }

    private static void AppendEncodedText(StringBuilder sb, ReadOnlySpan<char> text)
    {
        // Decode existing safe entities once, then re-encode so text nodes cannot carry raw HTML tags.
        string decoded = WebUtility.HtmlDecode(text.ToString());
        foreach (char c in decoded)
        {
            switch (c)
            {
                case '&': sb.Append("&amp;"); break;
                case '<': sb.Append("&lt;"); break;
                case '>': sb.Append("&gt;"); break;
                default: sb.Append(c); break;
            }
        }
    }

    private static void AppendEncodedAttrValue(StringBuilder sb, string value)
    {
        foreach (char c in value)
        {
            switch (c)
            {
                case '&': sb.Append("&amp;"); break;
                case '<': sb.Append("&lt;"); break;
                case '>': sb.Append("&gt;"); break;
                case '"': sb.Append("&quot;"); break;
                case '\'': sb.Append("&#39;"); break;
                default: sb.Append(c); break;
            }
        }
    }
}
