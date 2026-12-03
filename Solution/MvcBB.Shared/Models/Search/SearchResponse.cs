namespace MvcBB.Shared.Models.Search
{
    public class SearchResponse
    {
        public List<SearchResult> Results { get; set; } = new();
        public int TotalResults { get; set; }
        public int Page { get; set; }
        public int PageSize { get; set; }
        public int TotalPages { get; set; }

        /// <summary>True when the requested page is beyond the configured maximum search depth; Results is then empty.</summary>
        public bool PageLimited { get; set; }

        /// <summary>The last page that can be requested.</summary>
        public int MaxPage { get; set; }

        /// <summary>True when the search ran past the database timeout; Results is then empty.</summary>
        public bool TimedOut { get; set; }
    }
} 