using System.Data;
using Dapper;
using MvcBB.Shared.Interfaces;
using MvcBB.Shared.Models.Redirect;

namespace MvcBB.API.SQL
{
    public class SqlRedirectRuleRepository : IRedirectRuleRepository
    {
        private readonly ISqlConnectionFactory _connectionFactory;

        public SqlRedirectRuleRepository(ISqlConnectionFactory connectionFactory)
        {
            _connectionFactory = connectionFactory;
        }

        public IReadOnlyList<RedirectRuleModel> GetAll()
        {
            using var connection = _connectionFactory.CreateConnection();
            return connection.Query<RedirectRuleModel>("dbo.usp_Redirect_GetAll", commandType: CommandType.StoredProcedure).ToList();
        }

        public IReadOnlyList<RedirectRuleModel> GetEnabled()
        {
            using var connection = _connectionFactory.CreateConnection();
            return connection.Query<RedirectRuleModel>("dbo.usp_Redirect_GetEnabled", commandType: CommandType.StoredProcedure).ToList();
        }

        public RedirectRuleModel? GetById(int id)
        {
            using var connection = _connectionFactory.CreateConnection();
            return connection.QuerySingleOrDefault<RedirectRuleModel>("dbo.usp_Redirect_GetById", new { Id = id }, commandType: CommandType.StoredProcedure);
        }

        public RedirectRuleModel Add(RedirectRuleModel rule)
        {
            using var connection = _connectionFactory.CreateConnection();
            return connection.QuerySingle<RedirectRuleModel>("dbo.usp_Redirect_Insert", new
            {
                rule.Source,
                rule.Target,
                rule.IsPermanent,
                rule.IsEnabled,
                rule.CreatedAt
            }, commandType: CommandType.StoredProcedure);
        }

        public void Update(RedirectRuleModel rule)
        {
            using var connection = _connectionFactory.CreateConnection();
            connection.Execute("dbo.usp_Redirect_Update", new
            {
                rule.Id,
                rule.Source,
                rule.Target,
                rule.IsPermanent,
                rule.IsEnabled
            }, commandType: CommandType.StoredProcedure);
        }

        public void Remove(int id)
        {
            using var connection = _connectionFactory.CreateConnection();
            connection.Execute("dbo.usp_Redirect_Delete", new { Id = id }, commandType: CommandType.StoredProcedure);
        }

        public void SetEnabled(int id, bool isEnabled)
        {
            using var connection = _connectionFactory.CreateConnection();
            connection.Execute("dbo.usp_Redirect_SetEnabled", new { Id = id, IsEnabled = isEnabled }, commandType: CommandType.StoredProcedure);
        }

        public void AddHits(int id, long count, DateTime lastHitAt)
        {
            using var connection = _connectionFactory.CreateConnection();
            connection.Execute("dbo.usp_Redirect_AddHits", new { Id = id, Count = count, LastHitAt = lastHitAt }, commandType: CommandType.StoredProcedure);
        }
    }
}
