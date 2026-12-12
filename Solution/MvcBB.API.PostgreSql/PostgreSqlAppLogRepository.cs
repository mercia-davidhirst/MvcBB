using Dapper;
using MvcBB.Shared.Interfaces;
using MvcBB.Shared.Models.Logging;

namespace MvcBB.API.PostgreSql
{
    /// <summary>
    /// PostgreSQL-backed App log repository, calling the fn_app_log_*/
    /// sp_app_log_* functions and procedures in Database/PostGresSql. Column
    /// names map through Dapper.DefaultTypeMap.MatchNamesWithUnderscores.
    /// </summary>
    public class PostgreSqlAppLogRepository : IAppLogRepository
    {
        private readonly IPostgreSqlConnectionFactory _connectionFactory;

        public PostgreSqlAppLogRepository(IPostgreSqlConnectionFactory connectionFactory)
        {
            _connectionFactory = connectionFactory;
        }

        private static DateTime Utc(DateTime value) => DateTime.SpecifyKind(value, DateTimeKind.Utc);

        public void Add(AppLogEntry entry)
        {
            using var connection = _connectionFactory.CreateConnection();
            connection.Execute(
                "CALL public.sp_app_log_insert(@CreatedAt, @Level, @Source, @Category, @Message, @Exception)",
                new
                {
                    CreatedAt = Utc(entry.CreatedAt),
                    entry.Level,
                    entry.Source,
                    entry.Category,
                    entry.Message,
                    entry.Exception
                });
        }

        public AppLogPage GetPage(string? level, int page, int pageSize)
        {
            page = Math.Max(1, page);
            pageSize = Math.Max(1, pageSize);

            using var connection = _connectionFactory.CreateConnection();
            var total = connection.QuerySingle<int>("SELECT public.fn_app_log_count(@Level)", new { Level = level });
            var items = connection.Query<AppLogEntry>(
                "SELECT * FROM public.fn_app_log_get_page(@Level, @Skip, @Take)",
                new { Level = level, Skip = (page - 1) * pageSize, Take = pageSize }).ToList();

            return new AppLogPage { Items = items, Total = total, Page = page, PageSize = pageSize };
        }

        public int Clear()
        {
            using var connection = _connectionFactory.CreateConnection();
            return connection.QuerySingle<int>("SELECT public.fn_app_log_clear()");
        }

        public int Prune(DateTime olderThan)
        {
            using var connection = _connectionFactory.CreateConnection();
            return connection.QuerySingle<int>("SELECT public.fn_app_log_prune(@OlderThan)", new { OlderThan = Utc(olderThan) });
        }
    }
}
