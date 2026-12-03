using MvcBB.Shared.Models.BBCode;

namespace MvcBB.Shared.Interfaces
{
    public interface ISmilieRepository
    {
        IReadOnlyList<SmilieModel> GetAll();

        /// <summary>
        /// One page of smilies for the admin list: filtered by a case-insensitive
        /// search of code and description (null/empty = all), alphabetical by
        /// description then code. TotalCount is the number of matches across all pages.
        /// </summary>
        (IReadOnlyList<SmilieModel> Items, int TotalCount) GetPage(string? search, int skip, int take);
        SmilieModel? GetById(int id);
        SmilieModel Add(SmilieModel smilie);
        void Update(SmilieModel smilie);
        void Remove(SmilieModel smilie);
    }
}
