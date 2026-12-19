using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Bunit;
using Glacier.Notebook.App.Components;
using Glacier.Notebook.App.Services;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Glacier.Notebook.Tests;

[Trait("Category", "UI")]
public sealed class UiChromeAndA11yAuditTests
{
    private static readonly string[] BrokenPlaceholders =
    [
        "TODO",
        "TBD",
        "Placeholder",
        "???"
    ];

    private static readonly string[] MojibakeMarkers =
    [
        "\u00E2\u0161\u00A1",
        "\u00F0\u0178\u201D\u0152",
        "\u00E2\u2020\u00B7",
        "\u00E2\u2020\u201C",
        "\u00E2\u2020\u2018",
        "\u00E2\u2013\u00A0",
        "\u00E2\u20AC\u00A2",
        "\u00C3\u2014",
        "\uFFFD"
    ];

    private static string FindAppProjectDir()
    {
        string baseDir = AppContext.BaseDirectory;
        string suiteRoot = Path.GetFullPath(Path.Combine(baseDir, "..", "..", "..", "..", ".."));
        return Path.Combine(suiteRoot, "src", "Glacier.Notebook.App");
    }

    [Fact]
    public void SourceChrome_ContainsZeroPlaceholdersMojibakeTailwindBlueOrEval()
    {
        string appDir = FindAppProjectDir();
        Assert.True(Directory.Exists(appDir), $"App directory not found: {appDir}");

        var uiFiles = Directory.EnumerateFiles(appDir, "*.*", SearchOption.AllDirectories)
            .Where(p =>
            {
                string ext = Path.GetExtension(p);
                if (ext is not (".razor" or ".css" or ".js" or ".html"))
                    return false;
                return !p.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase)
                    && !p.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase);
            })
            .ToList();

        Assert.NotEmpty(uiFiles);

        foreach (string file in uiFiles)
        {
            string content = File.ReadAllText(file);
            string scrubbedForPlaceholderAttr = Regex.Replace(content, @"\bplaceholder\s*=", "hint=", RegexOptions.IgnoreCase);

            foreach (string token in BrokenPlaceholders)
            {
                Assert.False(
                    Regex.IsMatch(scrubbedForPlaceholderAttr, $@"\b{Regex.Escape(token)}\b") ||
                    (token == "???" && scrubbedForPlaceholderAttr.Contains(token, StringComparison.Ordinal)),
                    $"Broken placeholder '{token}' found in {file}");
            }

            foreach (string marker in MojibakeMarkers)
            {
                Assert.False(content.Contains(marker, StringComparison.Ordinal),
                    $"UTF-8 mojibake marker '{marker}' found in {file}");
            }

            Assert.DoesNotContain("#3b82f6", content, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("#2563eb", content, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("#60a5fa", content, StringComparison.OrdinalIgnoreCase);

            if (Path.GetExtension(file) is ".js" or ".html")
            {
                Assert.False(Regex.IsMatch(content, @"\beval\s*\("), $"JS eval() found in {file}");
                Assert.DoesNotContain("innerHTML", content, StringComparison.OrdinalIgnoreCase);
                Assert.DoesNotContain("outerHTML", content, StringComparison.OrdinalIgnoreCase);
                Assert.DoesNotContain("document.write", content, StringComparison.OrdinalIgnoreCase);
            }

            if (Path.GetFileName(file).Equals("index.html", StringComparison.OrdinalIgnoreCase))
            {
                Assert.Contains("Content-Security-Policy", content, StringComparison.OrdinalIgnoreCase);
                Assert.Contains("script-src 'self'", content, StringComparison.OrdinalIgnoreCase);
                Assert.Contains("object-src 'none'", content, StringComparison.OrdinalIgnoreCase);
            }

            if (Path.GetFileName(file).Equals("notebookInterop.js", StringComparison.OrdinalIgnoreCase))
            {
                Assert.Contains("e.isTrusted", content, StringComparison.Ordinal);
            }

            if (Path.GetExtension(file) is ".razor")
            {
                foreach (string line in content.Split('\n'))
                {
                    if (line.Contains("MarkupString", StringComparison.Ordinal))
                    {
                        Assert.Contains("NotebookHtmlSanitizer.Sanitize", line, StringComparison.Ordinal);
                    }
                }
            }
        }
    }

    [Fact]
    public void RenderedDom_EnforcesLandmarksAriaLabelsTooltipsAndBrandCrest()
    {
        using var ctx = new TestContext();
        ctx.JSInterop.Mode = JSRuntimeMode.Loose;
        var workspace = new NotebookWorkspaceService();
        ctx.Services.AddSingleton(workspace);

        var cut = ctx.RenderComponent<NotebookMain>();

        // Landmarks
        var toolbar = cut.Find("header.gn-toolbar");
        Assert.Equal("toolbar", toolbar.GetAttribute("role"));
        Assert.False(string.IsNullOrWhiteSpace(toolbar.GetAttribute("aria-label")));

        var sidebar = cut.Find("aside.gn-sidebar");
        Assert.False(string.IsNullOrWhiteSpace(sidebar.GetAttribute("aria-label")));
        Assert.NotNull(cut.Find("main.gn-canvas"));

        // 3-facet GlacierBrandMark crest
        var crestPaths = cut.FindAll("svg.gn-crest path");
        Assert.Equal(3, crestPaths.Count);

        // Every toolbar button & icon button has accessible label/title
        foreach (var btn in cut.FindAll("header.gn-toolbar button, .gn-cell-actions button, .gn-sidebar-header button"))
        {
            string? ariaLabel = btn.GetAttribute("aria-label");
            string? title = btn.GetAttribute("title");
            string text = btn.TextContent.Trim();
            Assert.True(!string.IsNullOrWhiteSpace(ariaLabel) || !string.IsNullOrWhiteSpace(title),
                $"Interactive button '{btn.OuterHtml}' lacks aria-label and title.");
            if (string.IsNullOrWhiteSpace(text))
            {
                Assert.False(string.IsNullOrWhiteSpace(ariaLabel),
                    $"Icon-only button '{btn.OuterHtml}' requires explicit aria-label.");
            }
        }

        // Open HelpDrawer and verify dialog ARIA attributes + zero mojibake/placeholders
        cut.Find("[data-testid='toolbar-help-btn']").Click();
        var dialog = cut.Find("[data-testid='help-drawer']");
        Assert.Equal("dialog", dialog.GetAttribute("role"));
        Assert.Equal("true", dialog.GetAttribute("aria-modal"));
        Assert.False(string.IsNullOrWhiteSpace(dialog.GetAttribute("aria-label")));
        Assert.False(string.IsNullOrWhiteSpace(cut.Find("[data-testid='help-close-btn']").GetAttribute("aria-label")));
        Assert.False(string.IsNullOrWhiteSpace(cut.Find("[data-testid='help-search-input']").GetAttribute("aria-label")));

        foreach (string marker in MojibakeMarkers)
        {
            Assert.DoesNotContain(marker, cut.Markup, StringComparison.Ordinal);
        }
        Assert.DoesNotContain("???", cut.Markup, StringComparison.Ordinal);
    }
}
