using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Threading.Tasks;
using Microsoft.Playwright;
using Xunit;

namespace Glacier.Notebook.Tests;

[Trait("Category", "E2E")]
public sealed class NotebookWebViewE2ETests
{
    private static readonly string DefaultScreenshotDir =
        Path.Combine(Path.GetTempPath(), "glacier-notebook-e2e");

    private static int GetFreeTcpPort()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        return ((IPEndPoint)listener.LocalEndpoint).Port;
    }

    private static string? FindBuiltAppExe()
    {
        string baseDir = AppContext.BaseDirectory;
        string suiteRoot = Path.GetFullPath(Path.Combine(baseDir, "..", "..", "..", "..", ".."));
        string releaseExe = Path.Combine(suiteRoot, "src", "Glacier.Notebook.App", "bin", "Release", "net10.0", "Glacier.Notebook.App.exe");
        if (File.Exists(releaseExe)) return releaseExe;
        string debugExe = Path.Combine(suiteRoot, "src", "Glacier.Notebook.App", "bin", "Debug", "net10.0", "Glacier.Notebook.App.exe");
        return File.Exists(debugExe) ? debugExe : null;
    }

    private static string ResolveScreenshotDir()
    {
        string? overrideDir = Environment.GetEnvironmentVariable("GLACIER_E2E_SCREENSHOT_DIR");
        string dir = !string.IsNullOrWhiteSpace(overrideDir) ? overrideDir : DefaultScreenshotDir;
        Directory.CreateDirectory(dir);
        return dir;
    }

    private static async Task WaitForCdpReadyAsync(int cdpPort, int maxAttempts = 60, int delayMs = 250)
    {
        using var handler = new HttpClientHandler { UseProxy = false };
        using var probe = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(2) };

        for (int i = 0; i < maxAttempts; i++)
        {
            try
            {
                using var resp = await probe.GetAsync($"http://localhost:{cdpPort}/json/version");
                if (resp.IsSuccessStatusCode) return;
            }
            catch
            {
            }

            await Task.Delay(delayMs);
        }

        throw new TimeoutException($"WebView2 CDP endpoint http://localhost:{cdpPort}/json/version did not become ready within {maxAttempts * delayMs} ms.");
    }

    private static async Task<string?> CheckHorizontalOverflowOrClippedToolbarAsync(
        IPage page,
        ICDPSession? cdp = null,
        int? targetWidth = null,
        int? targetHeight = null)
    {
        if (targetWidth.HasValue && targetHeight.HasValue)
        {
            await page.SetViewportSizeAsync(targetWidth.Value, targetHeight.Value);
            await page.WaitForTimeoutAsync(200);
        }

        string? result = await page.EvaluateAsync<string?>(@"() => {
            const docEl = document.documentElement;
            if (docEl.scrollWidth > window.innerWidth + 1) {
                return `Horizontal overflow at ${window.innerWidth}x${window.innerHeight}: scrollWidth=${docEl.scrollWidth} > innerWidth=${window.innerWidth}`;
            }

            const toolbar = document.querySelector('.gn-toolbar');
            if (toolbar) {
                const tRect = toolbar.getBoundingClientRect();
                if (tRect.right > window.innerWidth + 1) {
                    return `Toolbar overflows viewport at ${window.innerWidth}x${window.innerHeight}: right=${tRect.right} > innerWidth=${window.innerWidth}`;
                }
                const controls = toolbar.querySelectorAll('button, input, label');
                for (const el of controls) {
                    const style = window.getComputedStyle(el);
                    if (style.display === 'none' || style.visibility === 'hidden') continue;
                    const r = el.getBoundingClientRect();
                    if (r.width === 0 && r.height === 0) continue;
                    if (r.right > tRect.right + 1 || r.left < tRect.left - 1) {
                        return `Toolbar control clipped at ${window.innerWidth}x${window.innerHeight}: '${el.getAttribute('data-testid') || el.tagName}' rect=[${r.left.toFixed(1)}, ${r.right.toFixed(1)}] outside toolbar=[${tRect.left.toFixed(1)}, ${tRect.right.toFixed(1)}]`;
                    }
                }
            }

            return null;
        }");

        if (targetWidth.HasValue && targetHeight.HasValue && cdp != null)
        {
            await cdp.SendAsync("Emulation.clearDeviceMetricsOverride");
            await page.WaitForTimeoutAsync(150);
        }

        return result;
    }

    [Fact]
    public async Task DesktopApp_Playwright_WebView2_RunsNotebooksThemesAndHelpDrawer()
    {
        if (Environment.GetEnvironmentVariable("GLACIER_RUN_E2E") != "1")
        {
            return;
        }

        string? exePath = FindBuiltAppExe();
        Assert.False(string.IsNullOrEmpty(exePath), "Glacier.Notebook.App.exe not found. Build Release or Debug first.");

        int cdpPort = GetFreeTcpPort();
        string userDataDir = Path.Combine(Path.GetTempPath(), "glacier_nb_wv2_e2e_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(userDataDir);

        string? prevNoProxy = Environment.GetEnvironmentVariable("NO_PROXY");
        string? prevLowerNoProxy = Environment.GetEnvironmentVariable("no_proxy");
        Environment.SetEnvironmentVariable("NO_PROXY", "localhost,127.0.0.1");
        Environment.SetEnvironmentVariable("no_proxy", "localhost,127.0.0.1");

        var psi = new ProcessStartInfo
        {
            FileName = exePath!,
            WorkingDirectory = Path.GetDirectoryName(exePath)!,
            UseShellExecute = false
        };
        psi.Environment["WEBVIEW2_ADDITIONAL_BROWSER_ARGUMENTS"] = $"--remote-debugging-port={cdpPort}";
        psi.Environment["WEBVIEW2_USER_DATA_FOLDER"] = userDataDir;
        psi.Environment["NO_PROXY"] = "localhost,127.0.0.1";
        psi.Environment["no_proxy"] = "localhost,127.0.0.1";

        using var proc = Process.Start(psi);
        Assert.NotNull(proc);

        var consoleErrors = new List<string>();
        var pageErrors = new List<string>();

        try
        {
            await WaitForCdpReadyAsync(cdpPort);

            using var playwright = await Playwright.CreateAsync();
            await using var browser = await playwright.Chromium.ConnectOverCDPAsync($"http://localhost:{cdpPort}");
            var page = browser.Contexts[0].Pages[0];
            page.Console += (_, msg) =>
            {
                if (string.Equals(msg.Type, "error", StringComparison.OrdinalIgnoreCase))
                    consoleErrors.Add(msg.Text);
            };
            page.PageError += (_, err) => pageErrors.Add(err);

            await using var cdp = await page.Context.NewCDPSessionAsync(page);
            await page.WaitForSelectorAsync("[data-testid='notebook-shell']");

            var layoutIssues = new List<string>();
            if (await CheckHorizontalOverflowOrClippedToolbarAsync(page) is { } issueNative)
                layoutIssues.Add(issueNative);
            if (await CheckHorizontalOverflowOrClippedToolbarAsync(page, cdp, 1280, 800) is { } issue1280)
                layoutIssues.Add(issue1280);
            if (await CheckHorizontalOverflowOrClippedToolbarAsync(page, cdp, 1480, 940) is { } issue1480)
                layoutIssues.Add(issue1480);

            // Verify Matte Obsidian #0f1014 background in Dark mode
            string darkBg = await page.EvaluateAsync<string>("() => getComputedStyle(document.body).backgroundColor");
            Assert.Equal("rgb(15, 16, 20)", darkBg);

            string screenshotDir = ResolveScreenshotDir();

            // 1. Verify Reactive DAG toggle (Reactive DAG -> Linear -> Reactive DAG)
            await Assertions.Expect(page.Locator("[data-testid='toolbar-exec-mode']")).ToHaveTextAsync("Reactive DAG");
            await page.ClickAsync("[data-testid='toolbar-exec-mode']");
            await Assertions.Expect(page.Locator("[data-testid='toolbar-exec-mode']")).ToHaveTextAsync("Linear");
            await page.ClickAsync("[data-testid='toolbar-exec-mode']");
            await Assertions.Expect(page.Locator("[data-testid='toolbar-exec-mode']")).ToHaveTextAsync("Reactive DAG");

            // 2. Load Starter 02 (Polaris + SQL 2.0 CTE/Window), click Run All, verify DataFrame/SQL HTML + Variable Inspector
            await page.ClickAsync("[data-testid='starter-02-polars-sql']");
            await page.ClickAsync("[data-testid='toolbar-run-all']");
            await page.WaitForSelectorAsync("[data-testid='var-item-trades']", new() { Timeout = 30000 });
            await page.WaitForSelectorAsync(".gn-df-table", new() { Timeout = 30000 });
            string tableText = await page.Locator(".gn-df-table").Last.InnerTextAsync();
            Assert.Contains("BTC", tableText);
            Assert.Contains("rank_order", tableText);

            await page.ScreenshotAsync(new PageScreenshotOptions
            {
                Path = Path.Combine(screenshotDir, "e2e_notebook_polars_sql_dark.png")
            });

            // 3. Load Starter 03 (Glacier.Plot 2.0), Run All, verify inline SVG + WebP MIME cell, toggle Light theme & accent swatch
            await page.ClickAsync("[data-testid='starter-03-glacier-plot']");
            await page.ClickAsync("[data-testid='toolbar-run-all']");
            await page.WaitForSelectorAsync(".gn-svg-wrap svg", new() { Timeout = 30000 });
            await page.WaitForSelectorAsync("img.gn-png-img[src^='data:image/webp;base64']", new() { Timeout = 30000 });
            await page.Locator(".gn-svg-wrap svg").ScrollIntoViewIfNeededAsync();

            await page.ClickAsync("[data-testid='toolbar-theme-toggle']");
            await Assertions.Expect(page.Locator("[data-testid='notebook-shell']")).ToHaveAttributeAsync("data-theme", "light");
            await page.ClickAsync("[data-testid='accent-swatch-emerald']");
            await page.ClickAsync("[data-testid='accent-swatch-cyan']");

            await page.ScreenshotAsync(new PageScreenshotOptions
            {
                Path = Path.Combine(screenshotDir, "e2e_notebook_plot_light.png")
            });
            await page.ClickAsync("[data-testid='toolbar-theme-toggle']");
            await Assertions.Expect(page.Locator("[data-testid='notebook-shell']")).ToHaveAttributeAsync("data-theme", "dark");

            // 4. Load Starter 06 (Reactive DAG & Interactive Widgets), Run All, interact with Slider, Dropdown, Toggle, TextInput
            await page.ClickAsync("[data-testid='starter-06-reactive-widgets']");
            await page.ClickAsync("[data-testid='toolbar-run-all']");
            await page.WaitForSelectorAsync("[data-testid='widget-freqHz']", new() { Timeout = 30000 });
            await page.WaitForSelectorAsync("[data-testid='widget-waveMode']", new() { Timeout = 30000 });
            await page.WaitForSelectorAsync("[data-testid='widget-showReference']", new() { Timeout = 30000 });
            await page.WaitForSelectorAsync("[data-testid='widget-chartTitle']", new() { Timeout = 30000 });

            await page.SelectOptionAsync("[data-testid='widget-input-waveMode']", "Sine");
            await page.WaitForTimeoutAsync(200);
            await page.FillAsync("[data-testid='widget-input-chartTitle']", "E2E Reactive Sweep");
            await page.Locator("[data-testid='widget-input-chartTitle']").DispatchEventAsync("change");
            await page.WaitForTimeoutAsync(250);
            await Assertions.Expect(page.Locator("[data-testid='notebook-canvas']")).ToContainTextAsync("E2E Reactive Sweep");

            // 5. Roslyn live diagnostics & IntelliSense completion menu + Escape dismissal
            await page.ClickAsync("[data-testid='toolbar-add-csharp']");
            var lastEditor = page.Locator("textarea.gn-cell-editor").Last;
            await lastEditor.FillAsync("int brokenDiag = unknownIdentifier;");
            await page.WaitForSelectorAsync("[data-testid^='cell-live-diagnostics-']", new() { Timeout = 15000 });
            await lastEditor.FillAsync("Cons");
            await page.Locator("[data-testid^='cell-intellisense-btn-']").Last.ClickAsync();
            await page.WaitForSelectorAsync("[data-testid^='cell-completion-menu-']", new() { Timeout = 15000 });
            await lastEditor.PressAsync("Escape");
            await Assertions.Expect(page.Locator("[data-testid^='cell-completion-menu-']")).ToHaveCountAsync(0);

            // Verify 110% CSS zoom containment without overflow or clipping
            await page.EvaluateAsync("() => window.glacierNotebook.setZoom(110)");
            await page.WaitForTimeoutAsync(150);
            bool zoomContained = await page.EvaluateAsync<bool>(@"() => {
                const shell = document.querySelector('.gn-shell');
                const bar = document.querySelector('.gn-statusbar');
                if (!shell || !bar) return false;
                const sr = shell.getBoundingClientRect();
                const br = bar.getBoundingClientRect();
                return document.documentElement.scrollWidth <= window.innerWidth + 1
                    && sr.right <= window.innerWidth + 1
                    && sr.bottom <= window.innerHeight + 1
                    && br.bottom <= window.innerHeight + 1;
            }");
            Assert.True(zoomContained, "110% CSS zoom caused .gn-shell or .gn-statusbar to overflow viewport.");
            await page.EvaluateAsync("() => window.glacierNotebook.setZoom(100)");
            await page.WaitForTimeoutAsync(100);

            // 6. Open Help Drawer, verify Escape key dismissal, re-open, search Polaris, capture screenshot, insert snippet
            await page.ClickAsync("[data-testid='toolbar-help-btn']");
            await page.WaitForSelectorAsync("[data-testid='help-drawer']");
            await page.Keyboard.PressAsync("Escape");
            await Assertions.Expect(page.Locator("[data-testid='help-drawer']")).ToHaveCountAsync(0);

            await page.ClickAsync("[data-testid='toolbar-help-btn']");
            await page.WaitForSelectorAsync("[data-testid='help-drawer']");
            await page.FillAsync("[data-testid='help-search-input']", "Polaris");
            await page.WaitForSelectorAsync("[data-testid='help-api-card-polaris']");

            await page.ScreenshotAsync(new PageScreenshotOptions
            {
                Path = Path.Combine(screenshotDir, "e2e_notebook_help_drawer.png")
            });

            int cellsBefore = await page.Locator("article.gn-cell").CountAsync();
            await page.ClickAsync("[data-testid='insert-snippet-polaris']");
            await Assertions.Expect(page.Locator("[data-testid='help-drawer']")).ToHaveCountAsync(0);
            int cellsAfter = await page.Locator("article.gn-cell").CountAsync();
            Assert.Equal(cellsBefore + 1, cellsAfter);

            Assert.Empty(consoleErrors);
            Assert.Empty(pageErrors);
            Assert.True(layoutIssues.Count == 0, string.Join(Environment.NewLine, layoutIssues));
        }
        finally
        {
            Environment.SetEnvironmentVariable("NO_PROXY", prevNoProxy);
            Environment.SetEnvironmentVariable("no_proxy", prevLowerNoProxy);
            try
            {
                if (!proc!.HasExited) proc.Kill(entireProcessTree: true);
            }
            catch
            {
            }
            try
            {
                if (Directory.Exists(userDataDir)) Directory.Delete(userDataDir, recursive: true);
            }
            catch
            {
            }
        }
    }
}
