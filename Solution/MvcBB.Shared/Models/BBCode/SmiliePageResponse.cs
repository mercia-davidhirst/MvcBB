namespace MvcBB.Shared.Models.BBCode
{
    /// <summary>
    /// One page of the admin smilie list: smilies matching a search, in
    /// alphabetical order, plus the paging totals.
    /// </summary>
    public class SmiliePageResponse
    {
        public IReadOnlyList<SmilieModel> Smilies { get; set; } = Array.Empty<SmilieModel>();
        public int Page { get; set; } = 1;
        public int PageSize { get; set; }
        public int TotalCount { get; set; }
        public int TotalPages { get; set; }
    }
}
