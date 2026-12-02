using System.Text;
using System.Text.Json;
using System.Xml;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;
using MvcBB.Shared.Models.Board;
using MvcBB.Shared.Models.ForumThread;

namespace MvcBB.App.Services
{
    /// <summary>One address in a sitemap, as a path from the site's root.</summary>
    public sealed record SitemapEntry(string Path, DateTime? LastModifiedUtc);

    /// <summary>Where the sitemaps get their boards and threads. Always as a guest, so nothing private can appear.</summary>
    public interface ISitemapSource
    {
        Task<IReadOnlyList<BoardResponse>> GetBoardsAsync(CancellationToken cancellationToken);

        /// <summary>One page (1 based, at most 100 threads) of the site-wide thread list, newest activity first.</summary>
        Task<ThreadListResponse> GetThreadPageAsync(int page, int pageSize, CancellationToken cancellationToken);
    }

    /// <summary>Reads the public boards and threads from MvcBB.API with no sign-in.</summary>
    public sealed class ApiSitemapSource : ISitemapSource
    {
        private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true };
        private readonly IHttpClientFactory _clients;

        public ApiSitemapSource(IHttpClientFactory clients) => _clients = clients;

        public async Task<IReadOnlyList<BoardResponse>> GetBoardsAsync(CancellationToken cancellationToken)
        {
            // A fresh client every time, so it never carries a member's token.
            var client = _clients.CreateClient("MvcBBApi");
            using var response = await client.GetAsync("api/boards", cancellationToken);
            response.EnsureSuccessStatusCode();
            var json = await response.Content.ReadAsStringAsync(cancellationToken);
            return JsonSerializer.Deserialize<List<BoardResponse>>(json, JsonOptions) ?? new List<BoardResponse>();
        }

        public async Task<ThreadListResponse> GetThreadPageAsync(int page, int pageSize, CancellationToken cancellationToken)
        {
            var client = _clients.CreateClient("MvcBBApi");
            using var response = await client.GetAsync($"api/threads?page={page}&pageSize={pageSize}", cancellationToken);
            response.EnsureSuccessStatusCode();
            var json = await response.Content.ReadAsStringAsync(cancellationToken);
            return JsonSerializer.Deserialize<ThreadListResponse>(json, JsonOptions) ?? new ThreadListResponse();
        }
    }

    /// <summary>
    /// Builds sitemap.xml (an index), sitemap-pages.xml (home, board list,
    /// team and every visible board) and sitemap-threads-N.xml (the threads,
    /// SitemapPageSize to a file). Only what a guest can open is listed: the
    /// lists come from the API without a sign-in, and private or inactive
    /// boards are dropped again here. The lists are cached by path, not by
    /// host, so a forged Host header can't poison them.
    /// </summary>
    public sealed class SitemapService
    {
        private const int ApiPageSize = 100;
        private static readonly TimeSpan FailureBackoff = TimeSpan.FromMinutes(1);

        private readonly ISitemapSource _source;
        private readonly IMemoryCache _cache;
        private readonly SeoOptions _options;
        private readonly SemaphoreSlim _building = new(1, 1);
        private DateTime _failedUntilUtc = DateTime.MinValue;

        public SitemapService(ISitemapSource source, IMemoryCache cache, IOptions<SeoOptions> options)
        {
            _source = source;
            _cache = cache;
            _options = options.Value;
        }

        /// <summary>How many thread sitemaps there are.</summary>
        public async Task<int> GetThreadSitemapCountAsync(CancellationToken cancellationToken)
        {
            var total = await GetCachedAsync("seo:threadTotal", async () =>
            {
                var page = await _source.GetThreadPageAsync(1, 1, cancellationToken);
                return page.TotalThreads;
            }, cancellationToken);
            return (total + _options.EffectivePageSize - 1) / _options.EffectivePageSize;
        }

        public Task<IReadOnlyList<SitemapEntry>> GetPageEntriesAsync(CancellationToken cancellationToken) =>
            GetCachedAsync<IReadOnlyList<SitemapEntry>>("seo:pages", async () =>
            {
                var boards = (await _source.GetBoardsAsync(cancellationToken))
                    .Where(b => b.IsActive && !b.IsPrivate)
                    .OrderBy(b => b.SortOrder).ThenBy(b => b.Id)
                    .ToList();

                var entries = new List<SitemapEntry>
                {
                    new("/", boards.Select(LastModified).Max()),
                    new("/Boards", boards.Select(LastModified).Max()),
                    new("/Team", null)
                };
                entries.AddRange(boards.Select(b => new SitemapEntry($"/Boards/Details/{b.Id}", LastModified(b))));
                return entries;
            }, cancellationToken);

        /// <summary>Entries of thread sitemap number n (1 based); empty when there's no such file.</summary>
        public async Task<IReadOnlyList<SitemapEntry>?> GetThreadEntriesAsync(int n, CancellationToken cancellationToken)
        {
            if (n < 1 || n > await GetThreadSitemapCountAsync(cancellationToken))
            {
                return null;
            }

            return await GetCachedAsync<IReadOnlyList<SitemapEntry>>($"seo:threads:{n}", async () =>
            {
                var pagesPerFile = _options.EffectivePageSize / ApiPageSize;
                var firstPage = (n - 1) * pagesPerFile + 1;
                var ids = new HashSet<int>();
                var entries = new List<SitemapEntry>();

                for (var page = firstPage; page < firstPage + pagesPerFile; page++)
                {
                    var result = await _source.GetThreadPageAsync(page, ApiPageSize, cancellationToken);
                    foreach (var thread in result.Threads)
                    {
                        // New posts reorder the list between calls, so a thread can turn up twice.
                        if (ids.Add(thread.Id))
                        {
                            entries.Add(new SitemapEntry($"/Threads/Details/{thread.Id}",
                                thread.LastPostAt ?? thread.UpdatedAt ?? thread.CreatedAt));
                        }
                    }

                    if (page >= result.TotalPages || result.Threads.Count == 0)
                    {
                        break;
                    }
                }

                return entries;
            }, cancellationToken);
        }

        private static DateTime? LastModified(BoardResponse board) =>
            board.LastPostAt ?? board.UpdatedAt ?? board.CreatedAt;

        /// <summary>Runs the loader once at a time and reuses its result; never caches a failure.</summary>
        private async Task<T> GetCachedAsync<T>(string key, Func<Task<T>> load, CancellationToken cancellationToken)
        {
            if (_cache.TryGetValue(key, out T? cached) && cached != null)
            {
                return cached;
            }

            await _building.WaitAsync(cancellationToken);
            try
            {
                if (_cache.TryGetValue(key, out cached) && cached != null)
                {
                    return cached;
                }

                if (DateTime.UtcNow < _failedUntilUtc)
                {
                    throw new SitemapUnavailableException();
                }

                try
                {
                    var value = await load();
                    _cache.Set(key, value, _options.EffectiveCacheDuration);
                    return value;
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    _failedUntilUtc = DateTime.UtcNow + FailureBackoff;
                    throw new SitemapUnavailableException(ex);
                }
            }
            finally
            {
                _building.Release();
            }
        }

        // ---- XML ----

        private const string Namespace = "http://www.sitemaps.org/schemas/sitemap/0.9";

        public static async Task WriteUrlSetAsync(Stream output, string baseUrl, IEnumerable<SitemapEntry> entries)
        {
            await using var writer = Create(output);
            await writer.WriteStartDocumentAsync();
            await writer.WriteStartElementAsync(null, "urlset", Namespace);
            foreach (var entry in entries)
            {
                await writer.WriteStartElementAsync(null, "url", null);
                await writer.WriteElementStringAsync(null, "loc", null, baseUrl + entry.Path);
                if (entry.LastModifiedUtc is { } modified)
                {
                    await writer.WriteElementStringAsync(null, "lastmod", null, FormatDate(modified));
                }

                await writer.WriteEndElementAsync();
            }

            await writer.WriteEndElementAsync();
            await writer.WriteEndDocumentAsync();
        }

        public static async Task WriteIndexAsync(Stream output, string baseUrl, IEnumerable<string> sitemapPaths)
        {
            await using var writer = Create(output);
            await writer.WriteStartDocumentAsync();
            await writer.WriteStartElementAsync(null, "sitemapindex", Namespace);
            foreach (var path in sitemapPaths)
            {
                await writer.WriteStartElementAsync(null, "sitemap", null);
                await writer.WriteElementStringAsync(null, "loc", null, baseUrl + path);
                await writer.WriteEndElementAsync();
            }

            await writer.WriteEndElementAsync();
            await writer.WriteEndDocumentAsync();
        }

        private static XmlWriter Create(Stream output) => XmlWriter.Create(output, new XmlWriterSettings
        {
            Async = true,
            Encoding = new UTF8Encoding(false),
            Indent = true,
            CloseOutput = false
        });

        /// <summary>W3C date and time in UTC, as sitemaps want it.</summary>
        public static string FormatDate(DateTime value)
        {
            var utc = value.Kind == DateTimeKind.Local ? value.ToUniversalTime() : DateTime.SpecifyKind(value, DateTimeKind.Utc);
            return utc.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", System.Globalization.CultureInfo.InvariantCulture);
        }
    }

    /// <summary>The API couldn't be read for a sitemap; try again shortly.</summary>
    public sealed class SitemapUnavailableException : Exception
    {
        public SitemapUnavailableException() : base("The sitemap data is temporarily unavailable.") { }
        public SitemapUnavailableException(Exception inner) : base("The sitemap data is temporarily unavailable.", inner) { }
    }
}
