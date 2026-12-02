using System.Xml.Linq;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using MvcBB.App.Middleware;
using MvcBB.App.Services;
using MvcBB.Shared.Models.Board;
using MvcBB.Shared.Models.ForumThread;

namespace MvcBB.Tests;

public class SeoTests
{
    private static readonly DateTime Stamp = new(2026, 12, 1, 12, 30, 0, DateTimeKind.Utc);

    private sealed class FakeSource : ISitemapSource
    {
        public List<BoardResponse> Boards { get; set; } = new();
        public List<ThreadResponse> Threads { get; set; } = new();
        public bool Fail { get; set; }
        public int ThreadCalls { get; private set; }

        public Task<IReadOnlyList<BoardResponse>> GetBoardsAsync(CancellationToken cancellationToken)
        {
            if (Fail) throw new HttpRequestException("down");
            return Task.FromResult<IReadOnlyList<BoardResponse>>(Boards);
        }

        public Task<ThreadListResponse> GetThreadPageAsync(int page, int pageSize, CancellationToken cancellationToken)
        {
            ThreadCalls++;
            if (Fail) throw new HttpRequestException("down");
            var items = Threads.Skip((page - 1) * pageSize).Take(pageSize).ToList();
            return Task.FromResult(new ThreadListResponse
            {
                Threads = items,
                TotalThreads = Threads.Count,
                Page = page,
                PageSize = pageSize,
                TotalPages = Math.Max(1, (int)Math.Ceiling(Threads.Count / (double)pageSize))
            });
        }
    }

    private static SeoOptions Options(Action<SeoOptions>? configure = null)
    {
        var options = new SeoOptions();
        configure?.Invoke(options);
        return options;
    }

    private static SitemapService NewService(FakeSource source, SeoOptions? options = null) =>
        new(source, new MemoryCache(new MemoryCacheOptions()), Microsoft.Extensions.Options.Options.Create(options ?? Options()));

    private static List<ThreadResponse> Threads(int count) =>
        Enumerable.Range(1, count).Select(i => new ThreadResponse { Id = i, CreatedAt = Stamp.AddDays(-i), LastPostAt = i % 2 == 0 ? Stamp : null }).ToList();

    // ---- robots.txt ----

    [Fact]
    public void Robots_AllowsTheMainSearchEngines_AndTurnsEveryoneElseAway()
    {
        var text = RobotsTxtBuilder.Build(Options(), "https://forum.example.com");

        Assert.Contains("User-agent: Googlebot\n", text);
        Assert.Contains("User-agent: Bingbot\n", text);
        Assert.Contains("User-agent: Applebot\n", text);
        Assert.Contains("User-agent: DuckDuckBot\n", text);
        Assert.Contains("User-agent: *\nDisallow: /\n", text);
        Assert.EndsWith("Sitemap: https://forum.example.com/sitemap.xml\n", text);
    }

    [Fact]
    public void Robots_DisallowsEveryAuthenticatedArea_InBothCases()
    {
        var text = RobotsTxtBuilder.Build(Options(), "https://x.test");

        foreach (var path in new[] { "/Admin", "/Account", "/Messages", "/Notifications", "/Moderation", "/Reports", "/api/", "/Threads/Reply", "/Threads/Create" })
        {
            Assert.Contains("Disallow: " + path + "\n", text);
            Assert.Contains("Disallow: " + path.ToLowerInvariant() + "\n", text);
        }
    }

    [Fact]
    public void Robots_UsesTheConfiguredBots_AndDropsUnsafeNames()
    {
        var text = RobotsTxtBuilder.Build(
            Options(o => o.AllowedBots = new List<string> { "Googlebot", "Evil\nDisallow: ", "*", "  Bingbot ", "googlebot" }),
            "https://x.test");

        Assert.Contains("User-agent: Googlebot\n", text);
        Assert.Contains("User-agent: Bingbot\n", text);
        Assert.DoesNotContain("Applebot", text);
        Assert.DoesNotContain("Evil", text);
        Assert.Equal(1, text.Split("User-agent: Googlebot").Length - 1);
        Assert.Equal(1, text.Split("User-agent: *").Length - 1);
    }

    [Fact]
    public void Robots_ExtraDisallowPaths_AreAdded()
    {
        var text = RobotsTxtBuilder.Build(Options(o => o.ExtraDisallowPaths = new List<string> { "Mods/Private", "/bad path" }), "https://x.test");

        Assert.Contains("Disallow: /Mods/Private\n", text);
        Assert.DoesNotContain("bad path", text);
    }

    [Theory]
    [InlineData("/Admin", true)]
    [InlineData("/admin/users", true)]
    [InlineData("/AdminEmails/Index", true)]
    [InlineData("/Account/Login", true)]
    [InlineData("/api/bbcode/preview", true)]
    [InlineData("/Threads/Reply/5", true)]
    [InlineData("/Threads/Details/5", false)]
    [InlineData("/Threads/Editorial", false)]
    [InlineData("/Boards/Details/2", false)]
    [InlineData("/", false)]
    [InlineData("/sitemap.xml", false)]
    public void PrivatePaths_AreRecognised(string path, bool expected)
    {
        Assert.Equal(expected, SeoPaths.IsPrivate(new PathString(path), SeoPaths.All(Options())));
    }

    // ---- sitemaps ----

    [Fact]
    public async Task Pages_ListOnlyActivePublicBoards()
    {
        var source = new FakeSource
        {
            Boards =
            {
                new BoardResponse { Id = 1, IsActive = true, CreatedAt = Stamp },
                new BoardResponse { Id = 2, IsActive = true, IsPrivate = true, CreatedAt = Stamp },
                new BoardResponse { Id = 3, IsActive = false, CreatedAt = Stamp },
                new BoardResponse { Id = 4, IsActive = true, CreatedAt = Stamp, LastPostAt = Stamp.AddHours(1) }
            }
        };

        var entries = await NewService(source).GetPageEntriesAsync(default);

        var paths = entries.Select(e => e.Path).ToList();
        Assert.Contains("/Boards/Details/1", paths);
        Assert.Contains("/Boards/Details/4", paths);
        Assert.DoesNotContain("/Boards/Details/2", paths);
        Assert.DoesNotContain("/Boards/Details/3", paths);
        Assert.Equal(Stamp.AddHours(1), entries.Single(e => e.Path == "/Boards/Details/4").LastModifiedUtc);
    }

    [Fact]
    public async Task Threads_AreSplitAcrossFiles_AndUseLastActivityAsLastmod()
    {
        var source = new FakeSource { Threads = Threads(250) };
        var service = NewService(source, Options(o => o.SitemapPageSize = 100));

        Assert.Equal(3, await service.GetThreadSitemapCountAsync(default));

        var first = await service.GetThreadEntriesAsync(1, default);
        var last = await service.GetThreadEntriesAsync(3, default);
        Assert.Equal(100, first!.Count);
        Assert.Equal(50, last!.Count);
        Assert.Equal("/Threads/Details/1", first[0].Path);
        Assert.Equal(Stamp.AddDays(-1), first[0].LastModifiedUtc);   // never replied: created
        Assert.Equal(Stamp, first[1].LastModifiedUtc);               // last post
        Assert.Null(await service.GetThreadEntriesAsync(4, default));
        Assert.Null(await service.GetThreadEntriesAsync(0, default));
    }

    [Fact]
    public async Task Threads_RepeatedThreadsAreListedOnce()
    {
        var threads = Threads(3);
        threads.Add(new ThreadResponse { Id = 2, CreatedAt = Stamp });
        var entries = await NewService(new FakeSource { Threads = threads }).GetThreadEntriesAsync(1, default);

        Assert.Equal(3, entries!.Count);
    }

    [Fact]
    public async Task Sitemaps_AreCached()
    {
        var source = new FakeSource { Threads = Threads(10) };
        var service = NewService(source);

        await service.GetThreadEntriesAsync(1, default);
        var calls = source.ThreadCalls;
        await service.GetThreadEntriesAsync(1, default);
        await service.GetThreadSitemapCountAsync(default);

        Assert.Equal(calls, source.ThreadCalls);
    }

    [Fact]
    public async Task Sitemaps_ReportUnavailable_WhenTheApiFails()
    {
        var service = NewService(new FakeSource { Fail = true });

        await Assert.ThrowsAsync<SitemapUnavailableException>(() => service.GetPageEntriesAsync(default));
        // Backs off briefly instead of hammering the API again.
        await Assert.ThrowsAsync<SitemapUnavailableException>(() => service.GetThreadSitemapCountAsync(default));
    }

    [Fact]
    public async Task UrlSet_IsValidXml_WithEscapedAddressesAndW3CDates()
    {
        using var stream = new MemoryStream();
        await SitemapService.WriteUrlSetAsync(stream, "https://x.test",
            new[] { new SitemapEntry("/a?b=1&c=2", Stamp), new SitemapEntry("/Team", null) });

        var doc = XDocument.Parse(System.Text.Encoding.UTF8.GetString(stream.ToArray()));
        XNamespace ns = "http://www.sitemaps.org/schemas/sitemap/0.9";
        var urls = doc.Root!.Elements(ns + "url").ToList();
        Assert.Equal("https://x.test/a?b=1&c=2", urls[0].Element(ns + "loc")!.Value);
        Assert.Equal("2026-12-01T12:30:00Z", urls[0].Element(ns + "lastmod")!.Value);
        Assert.Null(urls[1].Element(ns + "lastmod"));
    }

    // ---- middleware ----

    private static async Task<DefaultHttpContext> Call(SeoMiddleware middleware, string path, string method = "GET", string host = "forum.test")
    {
        var context = new DefaultHttpContext();
        context.Request.Method = method;
        context.Request.Path = path;
        context.Request.Scheme = "https";
        context.Request.Host = new HostString(host);
        context.Response.Body = new MemoryStream();
        await middleware.InvokeAsync(context);
        context.Response.Body.Position = 0;
        return context;
    }

    private static SeoMiddleware NewMiddleware(FakeSource source, SeoOptions? options = null, RequestDelegate? next = null)
    {
        options ??= Options();
        return new SeoMiddleware(
            next ?? (c => { c.Response.StatusCode = 418; return Task.CompletedTask; }),
            Microsoft.Extensions.Options.Options.Create(options),
            NewService(source, options),
            NullLogger<SeoMiddleware>.Instance);
    }

    private static string Body(HttpContext context) => new StreamReader(context.Response.Body).ReadToEnd();

    [Fact]
    public async Task Middleware_ServesRobots_WithTheRequestsOwnAddress()
    {
        var context = await Call(NewMiddleware(new FakeSource()), "/robots.txt");

        Assert.Equal(200, context.Response.StatusCode);
        Assert.StartsWith("text/plain", context.Response.ContentType);
        Assert.Contains("Sitemap: https://forum.test/sitemap.xml", Body(context));
    }

    [Fact]
    public async Task Middleware_PrefersTheConfiguredPublicAddress()
    {
        var options = Options(o => o.PublicBaseUrl = "https://www.example.org/forum/");
        var context = await Call(NewMiddleware(new FakeSource(), options), "/robots.txt", host: "evil.test");

        Assert.Contains("Sitemap: https://www.example.org/forum/sitemap.xml", Body(context));
    }

    [Fact]
    public async Task Middleware_ServesTheIndex_ListingEachThreadSitemap()
    {
        var source = new FakeSource { Threads = Threads(150) };
        var context = await Call(NewMiddleware(source, Options(o => o.SitemapPageSize = 100)), "/sitemap.xml");

        var body = Body(context);
        Assert.StartsWith("application/xml", context.Response.ContentType);
        Assert.Contains("<loc>https://forum.test/sitemap-pages.xml</loc>", body);
        Assert.Contains("<loc>https://forum.test/sitemap-threads-1.xml</loc>", body);
        Assert.Contains("<loc>https://forum.test/sitemap-threads-2.xml</loc>", body);
        Assert.DoesNotContain("sitemap-threads-3", body);
    }

    [Fact]
    public async Task Middleware_ServesAThreadSitemap_AndNotFoundBeyondTheLast()
    {
        var middleware = NewMiddleware(new FakeSource { Threads = Threads(5) });

        var found = await Call(middleware, "/sitemap-threads-1.xml");
        Assert.Contains("https://forum.test/Threads/Details/5", Body(found));

        Assert.Equal(404, (await Call(middleware, "/sitemap-threads-2.xml")).Response.StatusCode);
        Assert.Equal(404, (await Call(middleware, "/sitemap-threads-abc.xml")).Response.StatusCode);
    }

    [Fact]
    public async Task Middleware_Answers503_WhenTheApiIsDown()
    {
        var context = await Call(NewMiddleware(new FakeSource { Fail = true }), "/sitemap-pages.xml");

        Assert.Equal(503, context.Response.StatusCode);
        Assert.Equal("300", context.Response.Headers.RetryAfter.ToString());
    }

    [Fact]
    public async Task Middleware_IgnoresOtherPaths_PostRequests_AndWhenDisabled()
    {
        var middleware = NewMiddleware(new FakeSource());
        Assert.Equal(418, (await Call(middleware, "/Boards")).Response.StatusCode);
        Assert.Equal(418, (await Call(middleware, "/robots.txt", method: "POST")).Response.StatusCode);

        var disabled = NewMiddleware(new FakeSource(), Options(o => o.Enabled = false));
        Assert.Equal(418, (await Call(disabled, "/robots.txt")).Response.StatusCode);
    }

    [Fact]
    public async Task Middleware_HeadRequests_GetHeadersOnly()
    {
        var context = await Call(NewMiddleware(new FakeSource()), "/robots.txt", "HEAD");

        Assert.Equal(200, context.Response.StatusCode);
        Assert.Equal(string.Empty, Body(context));
    }
}
