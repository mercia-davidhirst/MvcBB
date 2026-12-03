using Microsoft.Data.SqlClient;
using MvcBB.Shared.Models.Search;

namespace MvcBB.API.SQL
{
    /// <summary>Turns a SQL Server command timeout during a search into a SearchTimeoutException.</summary>
    internal static class SqlSearchGuard
    {
        /// <summary>SqlException.Number for a command timeout.</summary>
        private const int TimeoutErrorNumber = -2;

        public static T Run<T>(Func<T> search)
        {
            try
            {
                return search();
            }
            catch (SqlException ex) when (ex.Number == TimeoutErrorNumber)
            {
                throw new SearchTimeoutException(ex);
            }
        }
    }
}