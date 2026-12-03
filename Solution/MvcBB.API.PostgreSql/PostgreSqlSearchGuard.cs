using Npgsql;
using MvcBB.Shared.Models.Search;

namespace MvcBB.API.PostgreSql
{
    /// <summary>Turns a PostgreSQL command timeout or cancelled query during a search into a SearchTimeoutException.</summary>
    internal static class PostgreSqlSearchGuard
    {
        /// <summary>SQLSTATE for query_canceled (statement_timeout, or the server cancelling the query).</summary>
        private const string QueryCanceled = "57014";

        public static T Run<T>(Func<T> search)
        {
            try
            {
                return search();
            }
            catch (NpgsqlException ex) when (IsTimeout(ex))
            {
                throw new SearchTimeoutException(ex);
            }
            catch (TimeoutException ex)
            {
                throw new SearchTimeoutException(ex);
            }
        }

        internal static bool IsTimeout(NpgsqlException ex) =>
            ex.InnerException is TimeoutException
            || (ex is PostgresException pg && pg.SqlState == QueryCanceled);
    }
}