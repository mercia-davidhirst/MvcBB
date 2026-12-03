using MvcBB.API.InMemory;
using MvcBB.API.Services;
using MvcBB.App.Models;
using MvcBB.Shared.Models.BBCode;

namespace MvcBB.Tests;

public class SmilieAdminListTests
{
    private static (BBCodeManagementService Service, InMemorySmilieRepository Repository) Create(params (string Code, string Description)[] smilies)
    {
        var store = new InMemoryStore();
        store.Smilies.Clear();
        var repository = new InMemorySmilieRepository(store);
        var id = 1;
        foreach (var (code, description) in smilies)
        {
            repository.Add(new SmilieModel { Id = id, Code = code, Description = description, IsActive = true, SortOrder = 100 - id });
            id++;
        }

        // Only the smilie repository is used by the paging methods.
        return (new BBCodeManagementService(null!, null!, repository), repository);
    }

    [Fact]
    public void GetPage_ListsAlphabeticallyByDescriptionIgnoringCase_NotBySortOrder()
    {
        var (_, repository) = Create((":a", "zebra"), (":b", "Apple"), (":c", "mango"));

        var (items, total) = repository.GetPage(null, 0, 10);

        Assert.Equal(3, total);
        Assert.Equal(new[] { "Apple", "mango", "zebra" }, items.Select(s => s.Description));
    }

    [Fact]
    public void GetPage_TiesOnDescriptionBreakByCode()
    {
        var (_, repository) = Create((":-)", "Smile"), (":)", "Smile"));

        var (items, _) = repository.GetPage(null, 0, 10);

        Assert.Equal(new[] { ":)", ":-)" }, items.Select(s => s.Code));
    }

    [Theory]
    [InlineData("SMILE", 2)]       // description, case-insensitive
    [InlineData("smi", 2)]         // partial
    [InlineData(":-", 1)]          // code
    [InlineData("nothing", 0)]
    [InlineData("", 3)]
    [InlineData(null, 3)]
    public void GetPage_SearchesCodeAndDescription(string? search, int expected)
    {
        var (_, repository) = Create((":)", "Smile"), (":-)", "Smile"), (":(", "Sad"));

        var (items, total) = repository.GetPage(search, 0, 10);

        Assert.Equal(expected, total);
        Assert.Equal(expected, items.Count);
    }

    [Fact]
    public void GetPage_TotalCountIsAcrossAllPages()
    {
        var (_, repository) = Create(Enumerable.Range(1, 7).Select(i => ($":{i}", $"Smilie {i}")).ToArray());

        var (items, total) = repository.GetPage(null, 5, 5);

        Assert.Equal(7, total);
        Assert.Equal(2, items.Count);
    }

    [Fact]
    public void GetSmiliesPage_ReturnsPageAndTotals()
    {
        var (service, _) = Create(Enumerable.Range(1, 55).Select(i => ($":{i}", $"Smilie {i:00}")).ToArray());

        var page = service.GetSmiliesPage(null, 2, 25);

        Assert.Equal(2, page.Page);
        Assert.Equal(25, page.PageSize);
        Assert.Equal(55, page.TotalCount);
        Assert.Equal(3, page.TotalPages);
        Assert.Equal("Smilie 26", page.Smilies[0].Description);
        Assert.Equal(25, page.Smilies.Count);
    }

    [Fact]
    public void GetSmiliesPage_PageBeyondTheEndServesTheLastPage()
    {
        var (service, _) = Create(Enumerable.Range(1, 30).Select(i => ($":{i}", $"Smilie {i:00}")).ToArray());

        var page = service.GetSmiliesPage(null, 9, 25);

        Assert.Equal(2, page.Page);
        Assert.Equal(5, page.Smilies.Count);
    }

    [Fact]
    public void GetSmiliesPage_NoMatchesIsOneEmptyPage()
    {
        var (service, _) = Create((":)", "Smile"));

        var page = service.GetSmiliesPage("zzz", 1, 25);

        Assert.Empty(page.Smilies);
        Assert.Equal(0, page.TotalCount);
        Assert.Equal(1, page.TotalPages);
        Assert.Equal(1, page.Page);
    }

    [Fact]
    public void GetSmiliesPage_ClampsPageSizeAndTrimsSearch()
    {
        var (service, _) = Create(Enumerable.Range(1, 150).Select(i => ($":{i}", $"Smilie {i:000}")).ToArray());

        var page = service.GetSmiliesPage("  smilie  ", 1, 100000);

        Assert.Equal(BBCodeManagementService.MaxSmiliePageSize, page.PageSize);
        Assert.Equal(150, page.TotalCount);
    }

    [Fact]
    public void ViewModel_PagerKeepsSearchAndShowsWindowWithGaps()
    {
        var model = new AdminSmiliesViewModel { Search = "smi", Page = 10, TotalPages = 20 };

        var pages = model.GetPagerPages().ToList();

        Assert.Equal(new int?[] { 1, null, 8, 9, 10, 11, 12, null, 20 }, pages);
        Assert.True(model.IsFiltered);
        Assert.False(new AdminSmiliesViewModel { Search = "  " }.IsFiltered);
    }
}
