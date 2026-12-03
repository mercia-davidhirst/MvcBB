using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using MvcBB.API.Controllers;
using MvcBB.API.Filters;
using MvcBB.API.InMemory;
using MvcBB.API.Services;
using MvcBB.App.Middleware;
using MvcBB.App.Services;
using MvcBB.Shared.Models.Redirect;

namespace MvcBB.Tests;

public class RedirectTests
{
    private sealed class StubProblemDetailsFactory : ProblemDetailsFactory
    {
        public override ProblemDetails CreateProblemDetails(HttpContext httpContext, int? statusCode = null, string? title = null, string? type = null, string? detail = null, string? instance = null) =>
            new() { Status = statusCode ?? 500 };

        public override ValidationProblemDetails CreateValidationProblemDetails(HttpContext httpContext, Microsoft.AspNetCore.Mvc.ModelBinding.ModelStateDictionary modelStateDictionary, int? statusCode = null, string? title = null, string? type = null, string? detail = null, string? instance = null) =>
            new(modelStateDictionary) { Status = statusCode ?? 400 };
    }

    // ---- API service ----

    private static (RedirectManagementService Service, InMemoryRedirectRuleRepository Repository) NewService()
    {
        var repository = new InMemoryRedirectRuleRepository(new InMemoryStore());
        return (new RedirectManagementService(repository), repository);
    }

    private static RedirectRuleModel Rule(string source, string target, bool permanent = true, bool enabled = true) =>
        new() { Source = source, Target = target, IsPermanent = permanent, IsEnabled = enabled };

    [Fact]
    public void Service_AddsARule_StoringItNormalised()
    {
        var (service, _) = NewService();

        var result = service.AddRule(Rule("  thread.php?threadid={id} ", " Threads/Details/{id}"));

        Assert.True(result.Succeeded);
        Assert.Equal("/thread.php?threadid={id}", result.Rule!.Source);
        Assert.Equal("/Threads/Details/{id}", result.Rule.Target);
        Assert.Equal(0, result.Rule.HitCount);
        Assert.NotEqual(default, result.Rule.CreatedAt);
        Assert.Single(service.GetRules());
    }

    [Fact]
    public void Service_RefusesAnInvalidRule_AndStoresNothing()
    {
        var (service, _) = NewService();

        var result = service.AddRule(Rule("/old", "https://evil.example/x"));

        Assert.False(result.Succeeded);
        Assert.Contains(result.Errors, e => e.Field == "Target");
        Assert.Empty(service.GetRules());
    }

    [Fact]
    public void Service_RefusesALoopThroughAnExistingRule()
    {
        var (service, _) = NewService();
        Assert.True(service.AddRule(Rule("/b/{x}", "/a/{x}")).Succeeded);

        var result = service.AddRule(Rule("/a/{x}", "/b/{x}"));

        Assert.False(result.Succeeded);
        Assert.Single(service.GetRules());
    }

    [Fact]
    public void Service_UpdatesARule_AndKeepsItsHits()
    {
        var (service, repository) = NewService();
        var id = service.AddRule(Rule("/old", "/new")).Rule!.Id;
        repository.AddHits(id, 5, new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc));

        var result = service.UpdateRule(id, Rule("/old2", "/new2", permanent: false));

        Assert.True(result!.Succeeded);
        var saved = service.GetRule(id)!;
        Assert.Equal("/old2", saved.Source);
        Assert.False(saved.IsPermanent);
        Assert.Equal(5, saved.HitCount);
    }

    [Fact]
    public void Service_AllowsARuleToKeepItsOwnSource_WhenEdited()
    {
        var (service, _) = NewService();
        var id = service.AddRule(Rule("/old", "/new")).Rule!.Id;

        Assert.True(service.UpdateRule(id, Rule("/old", "/newer"))!.Succeeded);
    }

    [Fact]
    public void Service_UpdateOfAMissingRule_ReturnsNull()
    {
        var (service, _) = NewService();

        Assert.Null(service.UpdateRule(99, Rule("/a", "/b")));
        Assert.Null(service.SetEnabled(99, true));
        Assert.False(service.DeleteRule(99));
    }

    [Fact]
    public void Service_TogglesARule_AndActiveRulesOnlyHoldTheEnabledOnes()
    {
        var (service, _) = NewService();
        var id = service.AddRule(Rule("/old", "/new")).Rule!.Id;
        service.AddRule(Rule("/other", "/elsewhere"));

        service.SetEnabled(id, false);
        Assert.Equal(new[] { "/other" }, service.GetActiveRules().Select(r => r.Source));

        service.SetEnabled(id, true);
        Assert.Equal(2, service.GetActiveRules().Count);
    }

    [Fact]
    public void Service_ActiveRules_LeaveOutTheHitFigures()
    {
        var (service, repository) = NewService();
        var id = service.AddRule(Rule("/old", "/new")).Rule!.Id;
        repository.AddHits(id, 7, DateTime.UtcNow);

        var active = Assert.Single(service.GetActiveRules());

        Assert.Equal(0, active.HitCount);
        Assert.Null(active.LastHitAt);
    }

    [Fact]
    public void Service_EnablingARule_ChecksForLoopsAgain()
    {
        var (service, repository) = NewService();
        // Stored directly: a disabled rule, then the rule that would loop with it.
        var offId = repository.Add(new RedirectRuleModel { Source = "/b/{x}", Target = "/a/{x}", IsEnabled = false, CreatedAt = DateTime.UtcNow }).Id;
        Assert.True(service.AddRule(Rule("/a/{x}", "/b/{x}")).Succeeded);

        var result = service.SetEnabled(offId, true);

        Assert.False(result!.Succeeded);
        Assert.False(service.GetRule(offId)!.IsEnabled);
    }

    [Fact]
    public void Service_Delete_RemovesTheRule()
    {
        var (service, _) = NewService();
        var id = service.AddRule(Rule("/old", "/new")).Rule!.Id;

        Assert.True(service.DeleteRule(id));
        Assert.Null(service.GetRule(id));
    }

    [Fact]
    public void Service_RecordsHits_AddingUp_AndNeverMovingTheLastHitBack_OrIntoTheFuture()
    {
        var (service, _) = NewService();
        var id = service.AddRule(Rule("/old", "/new")).Rule!.Id;
        var early = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        var late = new DateTime(2026, 2, 1, 0, 0, 0, DateTimeKind.Utc);

        service.RecordHits(new[] { new RedirectHitModel { Id = id, Count = 3, LastHitAt = late } });
        service.RecordHits(new[]
        {
            new RedirectHitModel { Id = id, Count = 2, LastHitAt = early },
            new RedirectHitModel { Id = 12345, Count = 9, LastHitAt = late },     // no such rule
            new RedirectHitModel { Id = id, Count = 0, LastHitAt = late },        // nothing to add
            new RedirectHitModel { Id = id, Count = -4, LastHitAt = late }
        });

        var rule = service.GetRule(id)!;
        Assert.Equal(5, rule.HitCount);
        Assert.Equal(late, rule.LastHitAt);

        service.RecordHits(new[] { new RedirectHitModel { Id = id, Count = long.MaxValue / 2, LastHitAt = DateTime.UtcNow.AddYears(5) } });
        rule = service.GetRule(id)!;
        Assert.Equal(5 + RedirectManagementService.MaxHitsPerReport, rule.HitCount);
        Assert.True(rule.LastHitAt <= DateTime.UtcNow);
    }

    // ---- API controller ----

    [Fact]
    public void Controller_ReturnsTheValidationMessages_AsABadRequest()
    {
        var (service, _) = NewService();
        var controller = new RedirectsController(service) { ProblemDetailsFactory = new StubProblemDetailsFactory() };

        var result = controller.CreateRule(Rule("/old", "//evil.example"));

        // A ValidationProblemDetails body, the shape the App reads its messages from.
        var bad = Assert.IsAssignableFrom<ObjectResult>(result.Result);
        var problem = Assert.IsType<ValidationProblemDetails>(bad.Value);
        Assert.Equal(400, problem.Status);
        Assert.Contains("Target", problem.Errors.Keys);
    }

    [Fact]
    public void Controller_RefusesTooManyHitsInOneReport()
    {
        var (service, _) = NewService();
        var controller = new RedirectsController(service);
        var hits = Enumerable.Range(1, 1001).Select(i => new RedirectHitModel { Id = i, Count = 1, LastHitAt = DateTime.UtcNow }).ToList();

        Assert.IsType<BadRequestObjectResult>(controller.RecordHits(hits));
    }

    [Theory]
    [InlineData("RecordHits", "Administrator")]
    public void HitsEndpoint_IsOnlyForTheServiceRole(string method, string deniedRole)
    {
        var action = typeof(RedirectsController).GetMethod(method)!;
        var authorize = Assert.Single(action.GetCustomAttributes(typeof(AuthorizeAttribute), true).Cast<AuthorizeAttribute>());

        Assert.Equal(ServiceTokenReadOnlyFilter.ServiceRole, authorize.Roles);
        Assert.NotEqual(deniedRole, authorize.Roles);
        Assert.Single(action.GetCustomAttributes(typeof(AllowServiceTokenWriteAttribute), true));
    }

    private static AuthorizationFilterContext FilterContext(string method, params object[] metadata)
    {
        var http = new DefaultHttpContext();
        http.Request.Method = method;
        http.User = new ClaimsPrincipal(new ClaimsIdentity(new[] { new Claim(ClaimTypes.Role, ServiceTokenReadOnlyFilter.ServiceRole) }, "test"));
        var action = new ActionDescriptor { EndpointMetadata = metadata.ToList() };
        return new AuthorizationFilterContext(new ActionContext(http, new RouteData(), action), new List<IFilterMetadata>());
    }

    [Fact]
    public void ServiceToken_StillCannotWrite_ExceptWhereAllowed()
    {
        var filter = new ServiceTokenReadOnlyFilter();

        var refused = FilterContext("POST");
        filter.OnAuthorization(refused);
        Assert.Equal(403, Assert.IsType<ObjectResult>(refused.Result).StatusCode);

        var allowed = FilterContext("POST", new AllowServiceTokenWriteAttribute());
        filter.OnAuthorization(allowed);
        Assert.Null(allowed.Result);

        var read = FilterContext("GET");
        filter.OnAuthorization(read);
        Assert.Null(read.Result);
    }

    // ---- App: cache ----

    private sealed class FakeSource : IRedirectRuleSource
    {
        public List<RedirectRuleModel> Rules { get; set; } = new();
        public bool Fail { get; set; }
        public int Calls { get; private set; }

        public Task<IReadOnlyList<RedirectRuleModel>> GetEnabledAsync(CancellationToken cancellationToken)
        {
            Calls++;
            if (Fail) throw new HttpRequestException("down");
            return Task.FromResult<IReadOnlyList<RedirectRuleModel>>(Rules.ToList());
        }
    }

    private sealed class FakeClock : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = new(2026, 12, 2, 12, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private static RedirectRuleModel Stored(int id, string source, string target, bool permanent = true) =>
        new() { Id = id, Source = source, Target = target, IsPermanent = permanent, IsEnabled = true };

    private static RedirectRuleCache NewCache(FakeSource source, FakeClock? clock = null, RedirectOptions? options = null) =>
        new(source, Microsoft.Extensions.Options.Options.Create(options ?? new RedirectOptions()), clock ?? new FakeClock(), NullLogger<RedirectRuleCache>.Instance);

    [Fact]
    public async Task Cache_LoadsOnce_UntilItExpires()
    {
        var source = new FakeSource { Rules = { Stored(1, "/old", "/new") } };
        var clock = new FakeClock();
        var cache = NewCache(source, clock);

        await cache.GetMatcherAsync(default);
        await cache.GetMatcherAsync(default);
        Assert.Equal(1, source.Calls);

        clock.Now += TimeSpan.FromMinutes(6);
        await cache.GetMatcherAsync(default);
        Assert.Equal(2, source.Calls);
    }

    [Fact]
    public async Task Cache_IsRefreshedStraightAway_AfterInvalidate()
    {
        var source = new FakeSource { Rules = { Stored(1, "/old", "/new") } };
        var cache = NewCache(source);
        Assert.NotNull((await cache.GetMatcherAsync(default)).Match("/old", null));

        source.Rules = new List<RedirectRuleModel> { Stored(2, "/other", "/elsewhere") };
        cache.Invalidate();

        var matcher = await cache.GetMatcherAsync(default);
        Assert.Null(matcher.Match("/old", null));
        Assert.NotNull(matcher.Match("/other", null));
    }

    [Fact]
    public async Task Cache_KeepsTheOldRules_WhenTheApiIsDown_AndRetriesAfterAMinute()
    {
        var source = new FakeSource { Rules = { Stored(1, "/old", "/new") } };
        var clock = new FakeClock();
        var cache = NewCache(source, clock);
        await cache.GetMatcherAsync(default);

        cache.Invalidate();
        source.Fail = true;
        var matcher = await cache.GetMatcherAsync(default);
        Assert.NotNull(matcher.Match("/old", null));
        var calls = source.Calls;

        await cache.GetMatcherAsync(default);
        Assert.Equal(calls, source.Calls);        // backing off

        clock.Now += TimeSpan.FromSeconds(61);
        source.Fail = false;
        source.Rules = new List<RedirectRuleModel>();
        Assert.Null((await cache.GetMatcherAsync(default)).Match("/old", null));
    }

    [Fact]
    public async Task Cache_WithNothingLoadedAndTheApiDown_ServesNoRedirects_WithoutThrowing()
    {
        var cache = NewCache(new FakeSource { Fail = true });

        var matcher = await cache.GetMatcherAsync(default);

        Assert.Equal(0, matcher.Count);
    }

    // ---- App: middleware ----

    private sealed class Pipeline
    {
        public FakeSource Source { get; } = new();
        public RedirectRuleCache Cache { get; }
        public RedirectHitCounter Hits { get; }
        public RedirectMiddleware Middleware { get; }
        public bool ReachedNext { get; private set; }

        public Pipeline(RedirectOptions? options = null)
        {
            var wrapped = Microsoft.Extensions.Options.Options.Create(options ?? new RedirectOptions());
            Cache = new RedirectRuleCache(Source, wrapped, TimeProvider.System, NullLogger<RedirectRuleCache>.Instance);
            Hits = new RedirectHitCounter(wrapped);
            Middleware = new RedirectMiddleware(_ => { ReachedNext = true; return Task.CompletedTask; }, Cache, Hits, wrapped, NullLogger<RedirectMiddleware>.Instance);
        }

        public async Task<HttpContext> Send(string path, string query = "", string method = "GET", string pathBase = "")
        {
            ReachedNext = false;
            var context = new DefaultHttpContext();
            context.Request.Method = method;
            context.Request.PathBase = pathBase;
            context.Request.Path = path;
            context.Request.QueryString = new QueryString(query);
            await Middleware.InvokeAsync(context);
            return context;
        }
    }

    [Fact]
    public async Task Middleware_Redirects301_ByDefault_AndDoesNotCallTheRestOfThePipeline()
    {
        var pipeline = new Pipeline();
        pipeline.Source.Rules.Add(Stored(1, "/thread.php?threadid={threadId}", "Threads/Details/{threadId}"));

        var context = await pipeline.Send("/thread.php", "?threadid=1234");

        Assert.Equal(301, context.Response.StatusCode);
        Assert.Equal("/Threads/Details/1234", context.Response.Headers.Location.ToString());
        Assert.False(pipeline.ReachedNext);
    }

    [Fact]
    public async Task Middleware_Redirects302_WhenTheRuleIsTemporary()
    {
        var pipeline = new Pipeline();
        pipeline.Source.Rules.Add(Stored(1, "/old", "/new", permanent: false));

        var context = await pipeline.Send("/OLD");

        Assert.Equal(302, context.Response.StatusCode);
        Assert.Equal("/new", context.Response.Headers.Location.ToString());
    }

    [Fact]
    public async Task Middleware_KeepsThePathBase()
    {
        var pipeline = new Pipeline();
        pipeline.Source.Rules.Add(Stored(1, "/old", "/new"));

        var context = await pipeline.Send("/old", pathBase: "/forum");

        Assert.Equal("/forum/new", context.Response.Headers.Location.ToString());
    }

    [Fact]
    public async Task Middleware_RedirectsHeadRequests_ButLeavesPostsAlone()
    {
        var pipeline = new Pipeline();
        pipeline.Source.Rules.Add(Stored(1, "/old", "/new"));

        Assert.Equal(301, (await pipeline.Send("/old", method: "HEAD")).Response.StatusCode);

        var post = await pipeline.Send("/old", method: "POST");
        Assert.True(pipeline.ReachedNext);
        Assert.Equal(200, post.Response.StatusCode);
    }

    [Fact]
    public async Task Middleware_PassesOnWhatNoRuleMatches()
    {
        var pipeline = new Pipeline();
        pipeline.Source.Rules.Add(Stored(1, "/old", "/new"));

        var context = await pipeline.Send("/Boards");

        Assert.True(pipeline.ReachedNext);
        Assert.False(context.Response.Headers.ContainsKey("Location"));
    }

    [Theory]
    [InlineData("/Admin/Dashboard")]
    [InlineData("/Redirects")]
    [InlineData("/Account/Login")]
    public async Task Middleware_NeverRedirectsTheAdminOrSignInPages_EvenForACatchAllRule(string path)
    {
        var pipeline = new Pipeline();
        pipeline.Source.Rules.Add(Stored(1, "/{a}/{b}", "/Boards"));
        pipeline.Source.Rules.Add(Stored(2, "/{a}", "/Boards"));

        var context = await pipeline.Send(path);

        Assert.True(pipeline.ReachedNext);
        Assert.Equal(200, context.Response.StatusCode);
    }

    [Fact]
    public async Task Middleware_DoesNothing_WhenTurnedOff()
    {
        var pipeline = new Pipeline(new RedirectOptions { Enabled = false });
        pipeline.Source.Rules.Add(Stored(1, "/old", "/new"));

        await pipeline.Send("/old");

        Assert.True(pipeline.ReachedNext);
        Assert.Equal(0, pipeline.Source.Calls);
    }

    [Fact]
    public async Task Middleware_CarriesOn_WhenTheApiIsDown()
    {
        var pipeline = new Pipeline();
        pipeline.Source.Fail = true;

        var context = await pipeline.Send("/old");

        Assert.True(pipeline.ReachedNext);
        Assert.Equal(200, context.Response.StatusCode);
    }

    [Fact]
    public async Task Middleware_SeesANewRule_AsSoonAsTheCacheIsInvalidated()
    {
        var pipeline = new Pipeline();
        Assert.True((await pipeline.Send("/old")).Response.StatusCode == 200);

        pipeline.Source.Rules.Add(Stored(1, "/old", "/new"));
        pipeline.Cache.Invalidate();

        Assert.Equal(301, (await pipeline.Send("/old")).Response.StatusCode);
    }

    [Fact]
    public async Task Middleware_DoesNotRedirectARequestToItself()
    {
        var pipeline = new Pipeline();
        // Not something the API would accept, but the middleware must still never loop on it.
        pipeline.Source.Rules.Add(Stored(1, "/same", "/same"));

        var context = await pipeline.Send("/same");

        Assert.True(pipeline.ReachedNext);
        Assert.Equal(200, context.Response.StatusCode);
    }

    [Fact]
    public async Task Middleware_CountsHits_PerRule()
    {
        var pipeline = new Pipeline();
        pipeline.Source.Rules.Add(Stored(1, "/old", "/new"));
        pipeline.Source.Rules.Add(Stored(2, "/older", "/newer"));

        await pipeline.Send("/old");
        await pipeline.Send("/old");
        await pipeline.Send("/older");
        await pipeline.Send("/unknown");

        var hits = pipeline.Hits.Drain().ToDictionary(h => h.Id);
        Assert.Equal(2, hits[1].Count);
        Assert.Equal(1, hits[2].Count);
        Assert.Equal(2, hits.Count);
        Assert.Empty(pipeline.Hits.Drain());
    }

    [Fact]
    public async Task Middleware_CountsNothing_WhenHitCountingIsOff()
    {
        var pipeline = new Pipeline(new RedirectOptions { RecordHits = false });
        pipeline.Source.Rules.Add(Stored(1, "/old", "/new"));

        var context = await pipeline.Send("/old");

        Assert.Equal(301, context.Response.StatusCode);
        Assert.Empty(pipeline.Hits.Drain());
    }

    [Fact]
    public void HitCounter_RestoresHitsThatCouldNotBeReported_AheadOfNewOnes()
    {
        var counter = new RedirectHitCounter(Microsoft.Extensions.Options.Options.Create(new RedirectOptions()));
        var first = new DateTime(2026, 12, 2, 10, 0, 0, DateTimeKind.Utc);
        var second = first.AddMinutes(5);
        counter.Record(1, first);
        counter.Record(1, first);
        var drained = counter.Drain();

        counter.Record(1, second);
        counter.Restore(drained);

        var hit = Assert.Single(counter.Drain());
        Assert.Equal(3, hit.Count);
        Assert.Equal(second, hit.LastHitAt);
    }
}
