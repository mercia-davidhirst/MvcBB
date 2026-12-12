using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MvcBB.Shared.Models.ForumThread;
using MvcBB.Shared.Models.Post;
using MvcBB.Shared.Models.Search;
using MvcBB.Shared.Models.User;
using MvcBB.Shared.Interfaces;

namespace MvcBB.API.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    public class SearchController : ControllerBase
    {
        // "all" has no single ranked index across threads/posts/users, so a
        // correct merged "newest first" page needs enough rows from EACH
        // type to cover everything before the end of the requested page,
        // sorted the same way, then merged and re-sliced in MergeAndPage.
        // Capped so a very deep page number can't force an unbounded amount
        // of work on any one type's search.
        private const int MaxCombinedTake = 2000;

        private readonly IForumThreadRepository _threadRepository;
        private readonly IPostRepository _postRepository;
        private readonly IUserRepository _userRepository;
        private readonly MvcBB.API.Services.IContentVisibilityService _visibility;
        private readonly SearchLimits _limits;
        private readonly MvcBB.API.Services.IDisplaySettingsService _displaySettings;

        public SearchController(
            IForumThreadRepository threadRepository,
            IPostRepository postRepository,
            IUserRepository userRepository,
            MvcBB.API.Services.IContentVisibilityService visibility,
            SearchLimits limits,
            MvcBB.API.Services.IDisplaySettingsService displaySettings)
        {
            _threadRepository = threadRepository;
            _postRepository = postRepository;
            _userRepository = userRepository;
            _visibility = visibility;
            _limits = limits;
            _displaySettings = displaySettings;
        }

        [AllowAnonymous]
        [HttpGet]
        public ActionResult<SearchResponse> Search([FromQuery] SearchRequest request)
        {
            if (!ModelState.IsValid)
            {
                return BadRequest(ModelState);
            }

            // "Let guests use Search" (Admin > Settings): when off, only signed-in members
            // may search. The App's shared service token stands in for a guest, so it
            // doesn't count as signed in here.
            var isAuthenticated = User.Identity?.IsAuthenticated == true;
            if (!(isAuthenticated && !User.IsInRole(MvcBB.API.Filters.ServiceTokenReadOnlyFilter.ServiceRole))
                && !_displaySettings.GetDisplaySettings().GuestSearchEnabled)
            {
                return StatusCode(StatusCodes.Status403Forbidden, new { message = "Search is only available to signed-in members." });
            }

            var query = request.Query.Trim();
            var page = Math.Max(1, request.Page);
            var pageSize = Math.Max(1, request.PageSize);
            var skip = (page - 1) * pageSize;

            // A crawler walking page after page of a slow search can stall the whole
            // site, so past the configured depth nothing is searched at all.
            if (page > _limits.MaxPage)
            {
                return Ok(new SearchResponse { Page = page, PageSize = pageSize, PageLimited = true, MaxPage = _limits.MaxPage });
            }

            SearchResponse response;
            try
            {
                switch (request.Type?.ToLower())
                {
                    case "threads":
                    {
                        var (items, total) = _threadRepository.Search(query, request.BoardId, isAuthenticated, skip, pageSize);
                        response = BuildResponse(MapThreads(items).ToList(), total, page, pageSize);
                        break;
                    }
                    case "posts":
                    {
                        var (items, total) = _postRepository.Search(query, request.BoardId, isAuthenticated, skip, pageSize);
                        response = BuildResponse(MapPosts(items), total, page, pageSize);
                        break;
                    }
                    case "users":
                    {
                        var (items, total) = _userRepository.Search(query, skip, pageSize);
                        response = BuildResponse(MapUsers(items).ToList(), total, page, pageSize);
                        break;
                    }
                    default:
                        response = SearchAll(query, request.BoardId, isAuthenticated, page, pageSize);
                        break;
                }
            }
            catch (SearchTimeoutException)
            {
                return Ok(new SearchResponse { Page = page, PageSize = pageSize, TimedOut = true, MaxPage = _limits.MaxPage });
            }

            return Ok(response);
        }

        /// <summary>
        /// Combines threads/posts/users search, each already filtered,
        /// sorted and limited to the data layer's best effort at "enough to
        /// cover this page" (see MaxCombinedTake) - only the final merge and
        /// page slice happens here, over at most a few thousand rows rather
        /// than every thread/post/user in the database.
        /// </summary>
        private SearchResponse SearchAll(string query, int? boardId, bool isAuthenticated, int page, int pageSize)
        {
            var combinedTake = Math.Min(page * pageSize, MaxCombinedTake);

            var (threads, threadCount) = _threadRepository.Search(query, boardId, isAuthenticated, 0, combinedTake);
            var (posts, postCount) = _postRepository.Search(query, boardId, isAuthenticated, 0, combinedTake);
            var (users, userCount) = _userRepository.Search(query, 0, combinedTake);

            var merged = new List<SearchResult>(threads.Count + posts.Count + users.Count);
            merged.AddRange(MapThreads(threads));
            merged.AddRange(MapPosts(posts));
            merged.AddRange(MapUsers(users));
            merged = merged.OrderByDescending(r => r.CreatedAt).ToList();

            var skip = (page - 1) * pageSize;
            var totalResults = threadCount + postCount + userCount;
            return BuildResponse(merged.Skip(skip).Take(pageSize).ToList(), totalResults, page, pageSize);
        }

        // TotalPages stops at the maximum search depth, so the pager never offers a page that can't be opened.
        private SearchResponse BuildResponse(List<SearchResult> results, int totalResults, int page, int pageSize) => new()
        {
            Results = results,
            TotalResults = totalResults,
            Page = page,
            PageSize = pageSize,
            TotalPages = Math.Min((int)Math.Ceiling(totalResults / (double)pageSize), _limits.MaxPage),
            MaxPage = _limits.MaxPage
        };

        // The data layer already leaves out private boards for guests; this
        // also drops results from boards an admin has deactivated.
        private IEnumerable<SearchResult> MapThreads(IReadOnlyList<ForumThread> threads) =>
            threads.Where(_visibility.CanSeeThread).Select(t => new SearchResult
            {
                Type = "thread",
                Id = t.Id,
                Title = t.Title,
                Author = t.CreatedByUsername,
                CreatedAt = t.CreatedAt,
                BoardId = t.BoardId,
                BoardName = t.BoardName
            });

        /// <summary>
        /// Posts don't carry BoardId/BoardName themselves - this batch-
        /// resolves them via each post's thread (which already has them
        /// denormalized), one query for the whole page instead of one
        /// thread+board lookup per post.
        /// </summary>
        private List<SearchResult> MapPosts(IReadOnlyList<Post> posts)
        {
            if (posts.Count == 0)
            {
                return new List<SearchResult>();
            }

            var threads = _threadRepository.GetByIds(posts.Select(p => p.ThreadId).Distinct());

            // Deleted posts, and posts in boards the caller can't see (such as
            // an inactive board), never show up in search results.
            return posts.Where(p => !p.IsDeleted && threads.TryGetValue(p.ThreadId, out var t) && _visibility.CanSeeThread(t)).Select(p =>
            {
                threads.TryGetValue(p.ThreadId, out var thread);
                return new SearchResult
                {
                    Type = "post",
                    Id = p.Id,
                    Content = p.Content,
                    Author = p.CreatedByUsername,
                    CreatedAt = p.CreatedAt,
                    ThreadId = p.ThreadId,
                    ThreadTitle = p.ThreadTitle,
                    BoardId = thread?.BoardId,
                    BoardName = thread?.BoardName
                };
            }).ToList();
        }

        private static IEnumerable<SearchResult> MapUsers(IReadOnlyList<User> users) =>
            users.Select(u => new SearchResult
            {
                Type = "user",
                Id = u.Id,
                Title = u.Username,
                Content = u.Email,
                Author = u.Username,
                CreatedAt = u.CreatedAt
            });
    }
}
