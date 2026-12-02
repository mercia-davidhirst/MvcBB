using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Options;
using MvcBB.App.Services;

namespace MvcBB.App.Middleware;

/// <summary>
/// Answers /robots.txt, /sitemap.xml, /sitemap-pages.xml and
/// /sitemap-threads-N.xml. It sits in front of the static files, so a
/// robots.txt or sitemap.xml left in wwwroot (say from an older deployment)
/// can never shadow these. Crawlers aren't counted as visitors or logged as
/// traffic, like any static file.
/// </summary>
public partial class SeoMiddleware
{
    private static readonly TimeSpan ClientCache = TimeSpan.FromMinutes(5);

    private readonly RequestDelegate _next;
    private readonly SeoOptions _options;
    private readonly SitemapService _sitemaps;
    private readonly ILogger<SeoMiddleware> _logger;

    public SeoMiddleware(RequestDelegate next, IOptions<SeoOptions> options, SitemapService sitemaps, ILogger<SeoMiddleware> logger)
    {
        _next = next;
        _options = options.Value;
        _sitemaps = sitemaps;
        _logger = logger;
    }

    [GeneratedRegex(@"^/sitemap-threads-(\d{1,6})\.xml$", RegexOptions.IgnoreCase)]
    private static partial Regex ThreadSitemapPath();

    public async Task InvokeAsync(HttpContext context)
    {
        var request = context.Request;
        var path = request.Path.Value ?? string.Empty;
        var isRead = HttpMethods.IsGet(request.Method) || HttpMethods.IsHead(request.Method);

        if (!_options.Enabled || !isRead || !path.StartsWith("/", StringComparison.Ordinal)
            || !(path.Equals("/robots.txt", StringComparison.OrdinalIgnoreCase)
                 || path.Equals("/sitemap.xml", StringComparison.OrdinalIgnoreCase)
                 || path.Equals("/sitemap-pages.xml", StringComparison.OrdinalIgnoreCase)
                 || path.StartsWith("/sitemap-threads-", StringComparison.OrdinalIgnoreCase)))
        {
            await _next(context);
            return;
        }

        var baseUrl = BaseUrl(request);
        var cancel = context.RequestAborted;
        try
        {
            if (path.Equals("/robots.txt", StringComparison.OrdinalIgnoreCase))
            {
                await WriteText(context, RobotsTxtBuilder.Build(_options, baseUrl));
            }
            else if (path.Equals("/sitemap.xml", StringComparison.OrdinalIgnoreCase))
            {
                var files = new List<string> { "/sitemap-pages.xml" };
                var count = await _sitemaps.GetThreadSitemapCountAsync(cancel);
                files.AddRange(Enumerable.Range(1, count).Select(n => $"/sitemap-threads-{n}.xml"));
                await WriteXml(context, s => SitemapService.WriteIndexAsync(s, baseUrl, files));
            }
            else if (path.Equals("/sitemap-pages.xml", StringComparison.OrdinalIgnoreCase))
            {
                var entries = await _sitemaps.GetPageEntriesAsync(cancel);
                await WriteXml(context, s => SitemapService.WriteUrlSetAsync(s, baseUrl, entries));
            }
            else
            {
                var match = ThreadSitemapPath().Match(path);
                var entries = match.Success
                    ? await _sitemaps.GetThreadEntriesAsync(int.Parse(match.Groups[1].Value), cancel)
                    : null;
                if (entries == null)
                {
                    context.Response.StatusCode = StatusCodes.Status404NotFound;
                    return;
                }

                await WriteXml(context, s => SitemapService.WriteUrlSetAsync(s, baseUrl, entries));
            }
        }
        catch (SitemapUnavailableException ex)
        {
            _logger.LogWarning(ex, "The sitemap could not be built because the API could not be read.");
            context.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
            context.Response.Headers.RetryAfter = "300";
        }
        catch (OperationCanceledException)
        {
            // The crawler gave up; nothing to send.
        }
    }

    /// <summary>The configured public address, else this request's own scheme, host and folder - never a trailing slash.</summary>
    internal string BaseUrl(HttpRequest request)
    {
        var configured = _options.PublicBaseUrl?.Trim().TrimEnd('/');
        if (!string.IsNullOrEmpty(configured)
            && Uri.TryCreate(configured, UriKind.Absolute, out var uri)
            && uri.Scheme is "http" or "https")
        {
            return configured;
        }

        return $"{request.Scheme}://{request.Host}{request.PathBase}".TrimEnd('/');
    }

    private static void SetCaching(HttpContext context)
    {
        context.Response.Headers.CacheControl = $"public, max-age={(int)ClientCache.TotalSeconds}";
    }

    private static async Task WriteText(HttpContext context, string text)
    {
        SetCaching(context);
        context.Response.ContentType = "text/plain; charset=utf-8";
        if (HttpMethods.IsHead(context.Request.Method))
        {
            return;
        }

        await context.Response.WriteAsync(text, new UTF8Encoding(false), context.RequestAborted);
    }

    private static async Task WriteXml(HttpContext context, Func<Stream, Task> write)
    {
        SetCaching(context);
        context.Response.ContentType = "application/xml; charset=utf-8";
        if (HttpMethods.IsHead(context.Request.Method))
        {
            return;
        }

        // Written to memory first, so a failure part way never leaves half a sitemap.
        using var buffer = new MemoryStream();
        await write(buffer);
        buffer.Position = 0;
        context.Response.ContentLength = buffer.Length;
        await buffer.CopyToAsync(context.Response.Body, context.RequestAborted);
    }
}
