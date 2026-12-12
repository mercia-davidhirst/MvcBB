using System.Reflection;
using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using MvcBB.API.Controllers;
using MvcBB.API.InMemory;
using MvcBB.API.Services;
using MvcBB.App.Extensions;
using MvcBB.App.Interfaces;
using MvcBB.Shared.Models.Board;
using MvcBB.Shared.Models.ForumThread;
using MvcBB.Shared.Models.Post;
using MvcBB.Shared.Models.Search;
using MvcBB.Shared.Models.Settings;
using MvcBB.Shared.Interfaces;
using AppSearchController = MvcBB.App.Controllers.SearchController;
using ApiSearchController = MvcBB.API.Controllers.SearchController;

namespace MvcBB.Tests;

/// <summary>"Let guests use Search" (Admin &gt; Settings): on by default, enforced by the API and the App's Search page.</summary>
public class GuestSearchTests
{
    // ---- the setting ----

    [Fact]
    public void GuestSearch_IsOnByDefault()
    {
        Assert.True(new DisplaySettings().GuestSearchEnabled);
        Assert.True(new InMemoryStore().DisplaySettings.GuestSearchEnabled);
    }

    [Fact]
    public void TheSetting_IsSavedAndRead()
    {
        var repository = new InMemoryDisplaySettingsRepository(new InMemoryStore());
        var service = new DisplaySettingsService(repository);

        service.UpdateDisplaySettings(new DisplaySettings { GuestSearchEnabled = false });

        Assert.False(service.GetDisplaySettings().GuestSearchEnabled);
    }

    [Theory]
    [InlineData(true, true, true)]
    [InlineData(true, false, true)]
    [InlineData(false, true, true)]
    [InlineData(false, false, false)]
    public void SearchLinks_AreShownToMembersAlways_AndToGuestsOnlyWhenOn(bool signedIn, bool guestSearch, bool expected)
    {
        Assert.Equal(expected, SearchAccess.IsAvailable(signedIn, new DisplaySettings { GuestSearchEnabled = guestSearch }));
    }

    // ---- API ----

    [Fact]
    public void Api_RefusesAnAnonymousVisitor_WhenOff_WithoutSearching()
    {
        var (controller, calls) = CreateApi(guestSearch: false, principal: new ClaimsPrincipal(new ClaimsIdentity()));

        var result = controller.Search(new SearchRequest { Query = "green" });

        var status = Assert.IsType<ObjectResult>(result.Result);
        Assert.Equal(StatusCodes.Status403Forbidden, status.StatusCode);
        Assert.Equal(0, calls.Total);
    }

    [Fact]
    public void Api_RefusesTheAppsServiceToken_WhenOff_BecauseItStandsInForAGuest()
    {
        var (controller, calls) = CreateApi(guestSearch: false, principal: Authenticated("ApiClient"));

        var result = controller.Search(new SearchRequest { Query = "green" });

        Assert.Equal(StatusCodes.Status403Forbidden, Assert.IsType<ObjectResult>(result.Result).StatusCode);
        Assert.Equal(0, calls.Total);
    }

    [Theory]
    [InlineData("Member")]
    [InlineData("Moderator")]
    [InlineData("Administrator")]
    public void Api_StillSearchesForAMember_WhenOff(string role)
    {
        var (controller, calls) = CreateApi(guestSearch: false, principal: Authenticated(role));

        var result = controller.Search(new SearchRequest { Query = "green", Type = "threads" });

        Assert.IsType<OkObjectResult>(result.Result);
        Assert.Equal(1, calls.Total);
    }

    [Fact]
    public void Api_SearchesForAGuest_WhenOn()
    {
        var (controller, calls) = CreateApi(guestSearch: true, principal: new ClaimsPrincipal(new ClaimsIdentity()));

        var result = controller.Search(new SearchRequest { Query = "green", Type = "threads" });

        Assert.IsType<OkObjectResult>(result.Result);
        Assert.Equal(1, calls.Total);
    }

    // ---- App Search page ----

    [Fact]
    public async Task Page_SendsAGuestToSignIn_WhenOff_WithoutSearching()
    {
        var search = new FakeSearchService();
        var controller = CreateApp(guestSearch: false, signedIn: false, search);

        var result = await controller.Index("green");

        Assert.IsType<ChallengeResult>(result);
        Assert.Equal(0, search.Calls);
    }

    [Fact]
    public async Task Page_SendsAGuestToSignIn_WhenOff_EvenWithNoQuery()
    {
        var controller = CreateApp(guestSearch: false, signedIn: false, new FakeSearchService());

        Assert.IsType<ChallengeResult>(await controller.Index(null));
    }

    [Fact]
    public async Task Page_SearchesForAMember_WhenOff()
    {
        var search = new FakeSearchService();
        var controller = CreateApp(guestSearch: false, signedIn: true, search);

        var result = await controller.Index("green");

        Assert.IsType<ViewResult>(result);
        Assert.Equal(1, search.Calls);
    }

    [Fact]
    public async Task Page_SearchesForAGuest_WhenOn()
    {
        var search = new FakeSearchService();
        var controller = CreateApp(guestSearch: true, signedIn: false, search);

        var result = await controller.Index("green");

        Assert.IsType<ViewResult>(result);
        Assert.Equal(1, search.Calls);
    }

    [Fact]
    public async Task Page_LeavesItToTheApi_WhenTheSettingCantBeRead()
    {
        var search = new FakeSearchService();
        var controller = new AppSearchController(search, new FakeBoardService(), new FakeSettingsService(null))
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() }
        };

        Assert.IsType<ViewResult>(await controller.Index("green"));
    }

    // ---- helpers ----

    private static ClaimsPrincipal Authenticated(string role) =>
        new(new ClaimsIdentity(new[] { new Claim(ClaimTypes.NameIdentifier, "7"), new Claim(ClaimTypes.Role, role) }, "test"));

    private static (ApiSearchController Controller, Counter Calls) CreateApi(bool guestSearch, ClaimsPrincipal principal)
    {
        var settings = new DisplaySettingsService(new InMemoryDisplaySettingsRepository(new InMemoryStore()));
        settings.UpdateDisplaySettings(new DisplaySettings { GuestSearchEnabled = guestSearch });

        var calls = new Counter();
        var controller = new ApiSearchController(
            SearchOnly<IForumThreadRepository>.Create(calls), SearchOnly<IPostRepository>.Create(calls), SearchOnly<IUserRepository>.Create(calls),
            new AllowAll(), SearchLimits.Default, settings)
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext { User = principal } }
        };
        return (controller, calls);
    }

    private static AppSearchController CreateApp(bool guestSearch, bool signedIn, ISearchService search)
    {
        var http = new DefaultHttpContext();
        if (signedIn)
        {
            http.User = Authenticated("Member");
        }

        return new AppSearchController(search, new FakeBoardService(), new FakeSettingsService(new DisplaySettings { GuestSearchEnabled = guestSearch }))
        {
            ControllerContext = new ControllerContext { HttpContext = http }
        };
    }

    private sealed class Counter
    {
        public int Total;
    }

    /// <summary>A repository whose Search counts the call and finds nothing; anything else called is a failure of the test.</summary>
    private class SearchOnly<T> : DispatchProxy where T : class
    {
        private Counter _calls = new();

        public static T Create(Counter calls)
        {
            var proxy = Create<T, SearchOnly<T>>();
            ((SearchOnly<T>)(object)proxy)._calls = calls;
            return proxy;
        }

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
        {
            if (targetMethod?.Name != "Search")
            {
                throw new NotSupportedException(targetMethod?.Name);
            }

            _calls.Total++;
            var tuple = targetMethod.ReturnType;
            var items = Activator.CreateInstance(typeof(List<>).MakeGenericType(tuple.GetGenericArguments()[0].GetGenericArguments()[0]));
            return Activator.CreateInstance(tuple, items, 0);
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

    private sealed class FakeSearchService : ISearchService
    {
        public int Calls;

        public Task<SearchResponse> SearchAsync(string query, string? type = null, int? boardId = null, int page = 1, int pageSize = 20)
        {
            Calls++;
            return Task.FromResult(new SearchResponse { Page = page, PageSize = pageSize });
        }
    }

    private sealed class FakeBoardService : IBoardService
    {
        public Task<IEnumerable<BoardResponse>> GetBoardsAsync() => Task.FromResult<IEnumerable<BoardResponse>>(Array.Empty<BoardResponse>());
        public Task<BoardResponse> GetBoardAsync(int id) => throw new NotSupportedException();
        public Task<BoardResponse> CreateBoardAsync(CreateBoardRequest request) => throw new NotSupportedException();
        public Task UpdateBoardAsync(int id, UpdateBoardRequest request) => throw new NotSupportedException();
        public Task DeleteBoardAsync(int id) => throw new NotSupportedException();
    }

    /// <summary>Returns the settings it was given; null means the API couldn't be reached.</summary>
    private sealed class FakeSettingsService : ISettingsService
    {
        private readonly DisplaySettings? _settings;
        public FakeSettingsService(DisplaySettings? settings) => _settings = settings;

        public Task<DisplaySettings> GetDisplaySettingsAsync() =>
            _settings == null ? throw new HttpRequestException("API unreachable") : Task.FromResult(_settings);

        public Task UpdateDisplaySettingsAsync(DisplaySettings settings) => throw new NotSupportedException();
        public Task<PasswordPolicy> GetPasswordPolicyAsync() => throw new NotSupportedException();
        public Task UpdatePasswordPolicyAsync(PasswordPolicy policy) => throw new NotSupportedException();
    }
}
