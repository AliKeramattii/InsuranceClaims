using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Playwright;

// Private single-use process. The only input is ReportFile.Html via stdin, never a URL or path.
try
{
    Console.InputEncoding = new UTF8Encoding(false, true);
    char[] buffer = new char[2097153];
    int length = await Console.In.ReadBlockAsync(buffer);
    if (length == buffer.Length) return 2;
    string html = new(buffer, 0, length);
    if (!html.StartsWith("<!doctype html><html lang=\"fa\" dir=\"rtl\">", StringComparison.Ordinal)
        || !html.Contains("default-src 'none';style-src 'unsafe-inline';font-src data:", StringComparison.Ordinal)
        || !html.EndsWith("</tbody></table></body></html>", StringComparison.Ordinal)
        || Regex.IsMatch(html, @"(?:url\s*\(|@import|file:|https?:|<(?!/?(?:html|meta|style|body|h2|table|thead|tbody|tr|td|th|bdi)\b|!doctype ))",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1))) return 2;

    using var resource = Assembly.GetExecutingAssembly().GetManifestResourceStream("Vazirmatn")!;
    using var font = new MemoryStream();
    await resource.CopyToAsync(font);
    string face = "@font-face{font-family:Vazirmatn;src:url(data:font/woff2;base64," + Convert.ToBase64String(font.ToArray()) + ")}";
    using var playwright = await Playwright.CreateAsync();
    await using var browser = await playwright.Chromium.LaunchAsync(new()
    {
        Headless = true, ChromiumSandbox = true, Timeout = 10000,
    });
    await using var context = await browser.NewContextAsync(new()
    {
        Offline = true, JavaScriptEnabled = false, ServiceWorkers = ServiceWorkerPolicy.Block, AcceptDownloads = false,
    });
    bool blocked = false;
    await context.RouteAsync("**/*", async route => { blocked = true; await route.AbortAsync(); });
    var page = await context.NewPageAsync();
    await page.SetContentAsync(html.Replace("<style>", "<style>" + face), new() { Timeout = 10000 });
    if (!await page.EvaluateAsync<bool>("async () => (await document.fonts.load('12px Vazirmatn')).length > 0")) return 3;
    byte[] pdf = await page.PdfAsync(new() { PreferCSSPageSize = true, PrintBackground = true, Tagged = true });
    if (blocked || pdf.Length > 16777216 || !pdf.AsSpan().StartsWith("%PDF-"u8)) return 4;
    await Console.OpenStandardOutput().WriteAsync(pdf);
    return 0;
}
catch { return 5; }
