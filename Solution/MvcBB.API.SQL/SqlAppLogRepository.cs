using System.Data;
using Dapper;
using MvcBB.Shared.Interfaces;
using MvcBB.Shared.Models.Logging;

namespace MvcBB.API.SQL
{
    /// <summary>
    /// SQL Server-backed App log repository, calling the usp_AppLog_* stored
    /// procedures in Database/SQL/Stored Procedures.
    /// </summary>
    public class SqlAppLogRepository : IAppLogRepository
    {
        private readonly ISqlConnectionFactory _connectionFactory;

        public SqlAppLogRepository(ISqlConnectionFactory connectionFactory)
        {
            _connectionFactory = connectionFactory;
        }

        public void Add(AppLogEntry entry)
        {
            var parameters = new DynamicParameters();
            parameters.Add("CreatedAt", entry.CreatedAt, DbType.DateTime2);
            parameters.Add("Level", entry.Level);
            parameters.Add("Source", entry.Source);
            parameters.Add("Category", entry.Category);
            parameters.Add("Message", entry.Message);
            parameters.Add("Exception", entry.Exception);

            using var connection = _connectionFactory.CreateConnection();
            connection.Execute("dbo.usp_AppLog_Insert", parameters, commandType: CommandType.StoredProcedure);
        }

        public AppLogPage GetPage(string? level, int page, int pageSize)
        {
            page = Math.Max(1, page);
            pageSize = Math.Max(1, pageSize);

            using var connection = _connectionFactory.CreateConnection();
            using var grid = connection.QueryMultiple(
                "dbo.usp_AppLog_GetPage",
                new { Level = level, Skip = (page - 1) * pageSize, Take = pageSize },
                commandType: CommandType.StoredProcedure);

            var total = grid.ReadSingle<int>();
            var items = grid.Read<AppLogEntry>().ToList();
            foreach (var item in items)
            {
                // The column holds UTC but comes back without a kind.
                item.CreatedAt = DateTime.SpecifyKind(item.CreatedAt, DateTimeKind.Utc);
            }

            return new AppLogPage { Items = items, Total = total, Page = page, PageSize = pageSize };
        }

        public int Clear()
        {
            using var connection = _connectionFactory.CreateConnection();
            return connection.QuerySingle<int>("dbo.usp_AppLog_Clear", commandType: CommandType.StoredProcedure);
        }

        public int Prune(DateTime olderThan)
        {
            var parameters = new DynamicParameters();
            parameters.Add("OlderThan", olderThan, DbType.DateTime2);

            using var connection = _connectionFactory.CreateConnection();
            return connection.QuerySingle<int>("dbo.usp_AppLog_Prune", parameters, commandType: CommandType.StoredProcedure);
        }
    }
}
