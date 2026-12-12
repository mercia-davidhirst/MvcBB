using MvcBB.Shared.Models.Logging;

namespace MvcBB.App.Interfaces
{
    /// <summary>The admin side of the App log (Admin > Logs): read the entries the API holds, or clear them.</summary>
    public interface IAppLogService
    {
        Task<AppLogPage> GetPageAsync(string? level, int page, int pageSize);
        Task ClearAsync();
    }
}
