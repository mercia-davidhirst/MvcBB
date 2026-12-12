using System.Reflection;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using MvcBB.API.Controllers;
using MvcBB.API.InMemory;
using MvcBB.API.Services;
using MvcBB.App.Services;
using MvcBB.Shared.Interfaces;
using MvcBB.Shared.Models.Board;
using MvcBB.Shared.Models.ForumThread;
using MvcBB.Shared.Models.Post;
using MvcBB.Shared.Models.Search;

namespace MvcBB.Tests;

public class SearchHardeningTests
{
    // ---- limits ----

    [Fact]
    public void Limits_DefaultToFiftyPagesAndTenSeconds()
    {
        Assert.Equal(50, SearchLimits.Default.MaxPage);
        Assert.Equal(10, SearchLimits.Default.TimeoutSeconds);
        var parsed = SearchLimits.From(null, "");
        Assert.Equal(50, parsed.MaxPage);
        Assert.Equal(10, parsed.TimeoutSeconds);
    }

    [Theory]
    [InlineData("5", "30", 5, 30)]
    [InlineData("0", "0", 1, 1)]
    [InlineData("-3", "-3", 1, 1)]
    [InlineData("999999", "999999", 10000, 600)]
    [InlineData("many", "soon", 50, 10)]
    public void Limits_AreClampedAndBadValuesFallBack(string maxPage, string timeout, int expectedPage, int expectedTimeout)
    {
        var limits = SearchLimits.From(maxPage, timeout);
        Assert.Equal(expectedPage, limits.MaxPage);
        Assert.Equal(expectedTimeout, limits.TimeoutSeconds);
    }

    // ---- API controller ----

    [Fact]
    public void PageBeyondTheMaximum_ReturnsAFriendlyEmptyResponse_WithoutTouchingTheDatabase()
    {
        var (controller, calls) = Create(SearchLimits.From("5", null), throwTimeout: false);

        var response = Search(controller, page: 6, type: "posts");

        Assert.True(response.PageLimited);
        Assert.Equal(5, response.MaxPage);
        Assert.Empty(response.Results);
        Assert.False(response.TimedOut);
        Assert.Equal(0, calls.Count);
    }

    [Fact]
    public void PageAtTheMaximum_IsStillSearched()
    {
        var (controller, calls) = Create(SearchLimits.From("5", null), throwTimeout: false);

        var response = Search(controller, page: 5, type: "users");

        Assert.False(response.PageLimited);
        Assert.False(response.TimedOut);
        Assert.Equal(1, calls.Count);
    }

    [Theory]
    [InlineData("threads")]
    [InlineData("posts")]
    [InlineData("users")]
    [InlineData("all")]
    public void ASearchThatTimesOut_ReturnsAFriendlyResponse_NotAnError(string type)
    {
        var (controller, _) = Create(SearchLimits.Default, throwTimeout: true);

        var response = Search(controller, page: 1, type: type);

        Assert.True(response.TimedOut);
        Assert.Empty(response.Results);
        Assert.False(response.PageLimited);
    }

    [Fact]
    public void ThePager_NeverOffersMorePagesThanTheMaximum()
    {
        var (controller, _) = Create(SearchLimits.From("3", null), throwTimeout: false, userTotal: 500);

        var response = Search(controller, page: 1, type: "users");

        Assert.Equal(500, response.TotalResults);
        Assert.Equal(3, response.TotalPages);
    }

    // ---- noindex / robots.txt ----

    [Theory]
    [InlineData("/Search")]
    [InlineData("/search")]
    [InlineData("/Search/Index")]
    public void SearchPages_AreMarkedNoIndex(string path)
    {
        var paths = SeoPaths.All(new SeoOptions());

        Assert.True(SeoPaths.IsPrivate(new PathString(path), paths));
    }

    [Fact]
    public void RobotsTxt_DisallowsSearch()
    {
        var text = RobotsTxtBuilder.Build(new SeoOptions(), "https://forum.example.com");

        Assert.Contains("Disallow: /Search\n", text);
        Assert.Contains("Disallow: /search\n", text);
    }

    // ---- helpers ----

    private static SearchResponse Search(SearchController controller, int page, string type)
    {
        var result = controller.Search(new SearchRequest { Query = "green", Type = type, Page = page });
        var ok = Assert.IsType<OkObjectResult>(result.Result);
        return Assert.IsType<SearchResponse>(ok.Value);
    }

    private static (SearchController Controller, CallCounter Calls) Create(SearchLimits limits, bool throwTimeout, int userTotal = 0)
    {
        var calls = new CallCounter();
        var threads = RepositoryProxy<IForumThreadRepository>.Create(calls, throwTimeout, 0);
        var posts = RepositoryProxy<IPostRepository>.Create(calls, throwTimeout, 0);
        var users = RepositoryProxy<IUserRepository>.Create(calls, throwTimeout, userTotal);
        var controller = new SearchController(threads, posts, users, new AllowAll(), limits, new DisplaySettingsService(new InMemoryDisplaySettingsRepository(new InMemoryStore())))
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() }
        };
        return (controller, calls);
    }

    private sealed class CallCounter
    {
        public int Count;
    }

    /// <summary>A repository whose Search either counts the call and returns nothing, or times out; nothing else is expected to be called.</summary>
    private class RepositoryProxy<T> : DispatchProxy where T : class
    {
        private CallCounter _calls = new();
        private bool _throwTimeout;
        private int _total;

        public static T Create(CallCounter calls, bool throwTimeout, int total)
        {
            var proxy = Create<T, RepositoryProxy<T>>();
            var self = (RepositoryProxy<T>)(object)proxy;
            self._calls = calls;
            self._throwTimeout = throwTimeout;
            self._total = total;
            return proxy;
        }

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
        {
            if (targetMethod?.Name != "Search")
            {
                throw new NotSupportedException(targetMethod?.Name);
            }

            _calls.Count++;
            if (_throwTimeout)
            {
                throw new SearchTimeoutException();
            }

            var tuple = targetMethod.ReturnType;
            var itemType = tuple.GetGenericArguments()[0];
            var empty = Activator.CreateInstance(typeof(List<>).MakeGenericType(itemType.GetGenericArguments()[0]));
            return Activator.CreateInstance(tuple, empty, _total);
        }
    }

    private sealed class AllowAll : IContentVisibilityService
    {
        public bool IsStaff => true;
        public bool CanSeeBoard(Board? board) => true;
        public bool CanSeeBoard(int boardId) => true;
        public bool CanSeeThread(ForumThread? thread) => true;
        public bool CanSeeThread(int threadId) => true;
        public bool CanSeePostContent(Post post) => true;
    }
}