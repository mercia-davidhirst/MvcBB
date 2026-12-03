using Microsoft.AspNetCore.Mvc;
using MvcBB.Shared.Models.BBCode;

namespace MvcBB.App.Models
{
    /// <summary>
    /// The admin Manage Smilies list: one page of smilies plus the current
    /// search, so the pager (and the links to edit a smilie) carry it along.
    /// </summary>
    public class AdminSmiliesViewModel
    {
        public const int DefaultPageSize = 25;

        public string? Search { get; set; }
        public int Page { get; set; } = 1;
        public int PageSize { get; set; } = DefaultPageSize;
        public int TotalSmilies { get; set; }
        public int TotalPages { get; set; }
        public IEnumerable<SmilieModel> Smilies { get; set; } = Array.Empty<SmilieModel>();

        public bool IsFiltered => !string.IsNullOrWhiteSpace(Search);

        public string? GetPageUrl(int page, IUrlHelper url) =>
            url.Action("Smilies", "Admin", new { search = Search, page });

        /// <summary>
        /// Page numbers to show in the pager: the first and last page, plus a
        /// window around the current one. Null marks a gap.
        /// </summary>
        public IEnumerable<int?> GetPagerPages(int window = 2)
        {
            int? last = null;
            for (var i = 1; i <= TotalPages; i++)
            {
                if (i == 1 || i == TotalPages || Math.Abs(i - Page) <= window)
                {
                    if (last.HasValue && i - last.Value > 1)
                    {
                        yield return null;
                    }

                    yield return i;
                    last = i;
                }
            }
        }
    }
}
