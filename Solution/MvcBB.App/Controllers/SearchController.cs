using Microsoft.AspNetCore.Mvc;
using MvcBB.App.Models;
using MvcBB.App.Interfaces;
using MvcBB.Shared.Models.Search;

namespace MvcBB.App.Controllers
{
    public class SearchController : Controller
    {
        private readonly ISearchService _searchService;
        private readonly IBoardService _boardService;
        private readonly ISettingsService _settingsService;

        public SearchController(ISearchService searchService, IBoardService boardService, ISettingsService settingsService)
        {
            _searchService = searchService;
            _boardService = boardService;
            _settingsService = settingsService;
        }

        public async Task<IActionResult> Index(string q, string type = null, int? boardId = null, int page = 1)
        {
            const int PageSize = 20;

            // "Let guests use Search" (Admin > Settings). Checked first, so a guest gets
            // nothing back from any search URL when it is off (the API refuses them too).
            if (User.Identity?.IsAuthenticated != true && !await GuestsMaySearchAsync())
            {
                // Same as a page that needs an account: off to sign in, then back here.
                return Challenge();
            }

            if (string.IsNullOrWhiteSpace(q))
            {
                return View(new SearchViewModel
                {
                    Query = q,
                    Type = type,
                    BoardId = boardId,
                    Page = page,
                    PageSize = PageSize
                });
            }

            try
            {
                var searchResponse = await _searchService.SearchAsync(q, type, boardId, page, PageSize);
                var boards = await _boardService.GetBoardsAsync();

                var viewModel = new SearchViewModel
                {
                    Query = q,
                    Type = type,
                    BoardId = boardId,
                    Page = searchResponse.Page,
                    PageSize = searchResponse.PageSize,
                    TotalResults = searchResponse.TotalResults,
                    TotalPages = searchResponse.TotalPages,
                    PageLimited = searchResponse.PageLimited,
                    MaxPage = searchResponse.MaxPage,
                    TimedOut = searchResponse.TimedOut,
                    Results = searchResponse.Results,
                    Boards = boards
                };

                return View(viewModel);
            }
            catch (Exception)
            {
                // Log the error
                ModelState.AddModelError("", "An error occurred while searching. Please try again.");
                return View(new SearchViewModel
                {
                    Query = q,
                    Type = type,
                    BoardId = boardId,
                    Page = page,
                    PageSize = PageSize
                });
            }
        }

        private async Task<bool> GuestsMaySearchAsync()
        {
            try
            {
                return (await _settingsService.GetDisplaySettingsAsync()).GuestSearchEnabled;
            }
            catch
            {
                // Can't tell - the API makes the same check and has the final say.
                return true;
            }
        }

    }
} 