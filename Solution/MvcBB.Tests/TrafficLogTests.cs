using System.Net;
using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Options;
using MvcBB.App.Middleware;
using MvcBB.App.Models;
using MvcBB.App.Services;

namespace MvcBB.Tests;

public class TrafficLogTests
{
    private static readonly DateTime Now = new(2026, 12, 1, 12, 0, 0, DateTimeKind.Utc);

    private const string Chrome = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36";
    private const string Googlebot = "Mozilla/5.0 (compatible; Googlebot/2.1; +http://www.google.com/bot.html)";

    private static TrafficLog NewLog(bool enabled = true, int maxEntries = 5_000, int retentionHours = 24) =>
        new(Options.Create(new TrafficLogOptions { Enabled = enabled, MaxEntries = maxEntries, RetentionHours = retentionHours }));

    private static TrafficEntry Entry(DateTime time, OnlineVisitorKind kind = OnlineVisitorKind.Guest,
        string key = "g:a", string path = "/", int status = 200, string ip = "192.0.2.1", bool counted = true) =>
        new()
        {
            TimeUtc = time,
            Kind = kind,
            VisitorKey = key,
            Path = path,
            StatusCode = status,
            IpAddress = ip,
            UserAgent = Chrome,
            Method = "GET",
            CountedAsOnline = counted
        };

    private static DefaultHttpContext Request(string userAgent, string path = "/", string method = "GET")
    {
        var context = new DefaultHttpContext();
        context.Connection.RemoteIpAddress = IPAddress.Parse("::ffff:192.0.2.7");
        context.Request.Method = method;
        context.Request.Path = path;
        context.Request.Headers.UserAgent = userAgent;
        return context;
    }

    [Fact]
    public void Log_KeepsOnlyTheNewestEntries()
    {
        var log = NewLog(maxEntries: 100);

        for (var i = 0; i < 150; i++)
        {
            log.Add(Entry(Now.AddSeconds(i), path: "/" + i), Now.AddSeconds(i));
        }

        var entries = log.GetEntries(Now.AddSeconds(150));
        Assert.Equal(100, entries.Count);
        Assert.Equal("/149", entries[0].Path);
        Assert.Equal("/50", entries[^1].Path);
    }

    [Fact]
    public void Log_DropsEntries_OlderThanTheRetention()
    {
        var log = NewLog(retentionHours: 2);
        log.Add(Entry(Now.AddHours(-1), path: "/recent"), Now.AddHours(-1));
        // A slow request, added after newer ones.
        log.Add(Entry(Now.AddHours(-3), path: "/slow-and-old"), Now.AddHours(-1));

        Assert.Equal("/recent", Assert.Single(log.GetEntries(Now)).Path);
        Assert.Empty(log.GetEntries(Now.AddHours(2)));
    }

    [Theory]
    [InlineData(1, 1, TrafficLogOptions.MinEntries, 1)]
    [InlineData(int.MaxValue, int.MaxValue, TrafficLogOptions.MaxAllowedEntries, TrafficLogOptions.MaxRetentionHours)]
    [InlineData(-5, 0, TrafficLogOptions.MinEntries, 1)]
    public void Log_ClampsItsLimits(int maxEntries, int hours, int expectedEntries, int expectedHours)
    {
        var log = NewLog(maxEntries: maxEntries, retentionHours: hours);

        Assert.Equal(expectedEntries, log.MaxEntries);
        Assert.Equal(TimeSpan.FromHours(expectedHours), log.Retention);
    }

    [Fact]
    public void Log_WhenDisabled_KeepsNothing()
    {
        var log = NewLog(enabled: false);

        log.Add(Entry(Now), Now);

        Assert.Empty(log.GetEntries(Now));
    }

    [Theory]
    [InlineData("", "")]
    [InlineData("?page=2&sortBy=Username", "?page=2&sortBy=Username")]
    [InlineData("?token=abc123", "?token=…")]
    [InlineData("?returnUrl=%2FAccount%2FResetPassword%3Ftoken%3Dabc&page=1", "?returnUrl=…&page=1")]
    [InlineData("?q=someone%40example.com", "?q=…")]
    [InlineData("?id=abc%2Fdef", "?id=…")]
    [InlineData("?abc123secret", "?…")]
    public void Query_HidesAllButHarmlessValues(string query, string expected)
    {
        Assert.Equal(expected, TrafficRedaction.Query(query));
    }

    [Theory]
    [InlineData(null, "")]
    [InlineData("https://www.google.com/", "https://www.google.com/")]
    [InlineData("https://user:pw@forum.example/Account/ResetPassword?token=abc#x", "https://forum.example/Account/ResetPassword?token=…")]
    [InlineData("not an address", "(unreadable)")]
    public void Referrer_LosesSecrets(string? referrer, string expected)
    {
        Assert.Equal(expected, TrafficRedaction.Referrer(referrer));
    }

    [Fact]
    public void Clean_CapsLength_AndRemovesControlCharacters()
    {
        Assert.Equal("a b", TrafficRedaction.Clean("a\r" + "b", 10));
        Assert.Equal("abc" + TrafficRedaction.Hidden, TrafficRedaction.Clean("abcdef", 3));
    }

    [Fact]
    public async Task Middleware_LogsTheRequest_AndTheResponseStatus()
    {
        var log = NewLog();
        var context = Request(Googlebot, "/Threads/Details/5");
        context.Request.QueryString = new QueryString("?page=2&token=secret");
        context.Request.Headers.Referer = "https://example.com/list";
        var middleware = new TrafficLogMiddleware(c =>
        {
            c.Response.StatusCode = StatusCodes.Status404NotFound;
            return Task.CompletedTask;
        }, log);

        await middleware.InvokeAsync(context);

        var entry = Assert.Single(log.GetEntries(DateTime.UtcNow));
        Assert.Equal(OnlineVisitorKind.Bot, entry.Kind);
        Assert.Equal("Google", entry.Name);
        Assert.Equal("192.0.2.7", entry.IpAddress);
        Assert.Equal("GET", entry.Method);
        Assert.Equal("/Threads/Details/5", entry.Path);
        Assert.Equal("?page=2&token=…", entry.Query);
        Assert.Equal("https://example.com/list", entry.Referrer);
        Assert.Equal(404, entry.StatusCode);
        Assert.False(entry.CountedAsOnline);
    }

    [Fact]
    public async Task Middleware_LogsAnUnhandledException_AsA500_AndRethrows()
    {
        var log = NewLog();
        var middleware = new TrafficLogMiddleware(_ => throw new InvalidOperationException(), log);

        await Assert.ThrowsAsync<InvalidOperationException>(() => middleware.InvokeAsync(Request(Chrome)));

        Assert.Equal(500, Assert.Single(log.GetEntries(DateTime.UtcNow)).StatusCode);
    }

    [Fact]
    public async Task Middleware_AgreesWithWhosOnline_AboutTheVisitor()
    {
        var log = NewLog();
        var tracker = new OnlineVisitorTracker();
        var online = new OnlineVisitorMiddleware(_ => Task.CompletedTask, tracker);
        var middleware = new TrafficLogMiddleware(online.InvokeAsync, log);

        var member = Request(Chrome);
        member.User = new ClaimsPrincipal(new ClaimsIdentity(new[]
        {
            new Claim(ClaimTypes.NameIdentifier, "7"),
            new Claim(ClaimTypes.Name, "Alex")
        }, "test"));

        await middleware.InvokeAsync(member);
        await middleware.InvokeAsync(Request(Chrome));
        await middleware.InvokeAsync(Request(Googlebot, method: "HEAD"));

        var entries = log.GetEntries(DateTime.UtcNow);
        var logged = Assert.Single(entries, e => e.Kind == OnlineVisitorKind.Member);
        Assert.Equal("Alex", logged.Name);
        Assert.Equal("7", logged.UserId);
        Assert.True(logged.CountedAsOnline);
        Assert.True(Assert.Single(entries, e => e.Kind == OnlineVisitorKind.Guest).CountedAsOnline);
        // HEAD requests don't count as someone online, but are still listed.
        Assert.False(Assert.Single(entries, e => e.Kind == OnlineVisitorKind.Bot).CountedAsOnline);

        var snapshot = tracker.GetSnapshot(15, DateTime.UtcNow);
        Assert.Equal(1, snapshot.Members);
        Assert.Equal(1, snapshot.Guests);
        Assert.Equal(0, snapshot.Bots);
    }

    [Fact]
    public void Report_RollsUpVisitors_AndCountsStatuses()
    {
        var log = NewLog();
        log.Add(Entry(Now.AddMinutes(-30), key: "g:a", status: 404, path: "/wp-login.php"), Now);
        log.Add(Entry(Now.AddMinutes(-1), key: "g:a"), Now);
        log.Add(Entry(Now.AddMinutes(-40), key: "g:b", ip: "192.0.2.2"), Now);
        log.Add(Entry(Now.AddMinutes(-2), OnlineVisitorKind.Bot, "b:Google|x", counted: false), Now);

        var tracker = new OnlineVisitorTracker();
        tracker.RecordGuest("a", Now.AddMinutes(-1));

        var report = TrafficReport.Build(log, tracker,
            new TrafficFilter { View = TrafficFilter.VisitorsView, Sort = "requests" }, 15, Now);

        Assert.Equal(4, report.Requests);
        Assert.Equal(2, report.Guests);
        Assert.Equal(1, report.Bots);
        Assert.Equal(1, report.SingleRequestGuests);
        Assert.Equal(3, report.StatusClasses[2]);
        Assert.Equal(1, report.StatusClasses[4]);
        Assert.Empty(report.PageRequests);

        var busiest = report.PageVisitors[0];
        Assert.Equal(2, busiest.Requests);
        Assert.Equal(1, busiest.Errors);
        Assert.Equal(Now.AddMinutes(-30), busiest.FirstSeenUtc);
        Assert.Equal(Now.AddMinutes(-1), busiest.LastSeenUtc);
        Assert.True(busiest.Online);
        Assert.False(report.PageVisitors.Single(v => v.Latest.Kind == OnlineVisitorKind.Bot).Online);
    }

    [Fact]
    public void Report_FiltersAndPages()
    {
        var log = NewLog();
        for (var i = 0; i < 120; i++)
        {
            log.Add(Entry(Now.AddSeconds(-i), path: "/Boards"), Now);
        }
        log.Add(Entry(Now.AddMinutes(-30), OnlineVisitorKind.Bot, "b:x", "/robots.txt", 404, "198.51.100.1"), Now);

        TrafficViewModel Build(TrafficFilter filter) =>
            TrafficReport.Build(log, new OnlineVisitorTracker(), filter, 15, Now);

        var last = Build(new TrafficFilter { Page = 99 });
        Assert.Equal(3, last.Page);
        Assert.Equal(3, last.TotalPages);
        Assert.Equal(21, last.PageRequests.Count);

        Assert.Equal(1, Build(new TrafficFilter { Kind = OnlineVisitorKind.Bot }).Requests);
        Assert.Equal(1, Build(new TrafficFilter { Status = 4 }).Requests);
        Assert.Equal(1, Build(new TrafficFilter { Search = " ROBOTS " }).Requests);
        Assert.Equal(1, Build(new TrafficFilter { Search = "198.51.100" }).Requests);
        Assert.Equal(1, Build(new TrafficFilter { Visitor = "b:x" }).Requests);
        Assert.Equal(120, Build(new TrafficFilter { Minutes = 15 }).Requests);
        Assert.Equal(121, Build(new TrafficFilter { Minutes = int.MaxValue }).HeldRequests);
    }

    [Fact]
    public void FilterLinks_KeepTheFilter_AndGoBackToPageOne()
    {
        var filter = new TrafficFilter { Kind = OnlineVisitorKind.Guest, Search = "x", Page = 4 };

        var values = filter.RouteValues(("status", 4), ("search", null));

        Assert.Equal(new[] { "kind", "status" }, values.Keys.OrderBy(k => k));
        Assert.Equal("Guest", values["kind"]);
    }
}
