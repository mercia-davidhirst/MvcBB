using Dapper;
using MvcBB.Shared.Interfaces;
using MvcBB.Shared.Models.Redirect;

namespace MvcBB.API.PostgreSql
{
    public class PostgreSqlRedirectRuleRepository : IRedirectRuleRepository
    {
        private readonly IPostgreSqlConnectionFactory _connectionFactory;

        public PostgreSqlRedirectRuleRepository(IPostgreSqlConnectionFactory connectionFactory)
        {
            _connectionFactory = connectionFactory;
        }

        public IReadOnlyList<RedirectRuleModel> GetAll()
        {
            using var connection = _connectionFactory.CreateConnection();
            return connection.Query<RedirectRuleModel>("SELECT * FROM public.fn_redirect_get_all()").ToList();
        }

        public IReadOnlyList<RedirectRuleModel> GetEnabled()
        {
            using var connection = _connectionFactory.CreateConnection();
            return connection.Query<RedirectRuleModel>("SELECT * FROM public.fn_redirect_get_enabled()").ToList();
        }

        public RedirectRuleModel? GetById(int id)
        {
            using var connection = _connectionFactory.CreateConnection();
            return connection.QuerySingleOrDefault<RedirectRuleModel>("SELECT * FROM public.fn_redirect_get_by_id(@Id)", new { Id = id });
        }

        public RedirectRuleModel Add(RedirectRuleModel rule)
        {
            using var connection = _connectionFactory.CreateConnection();
            var newId = connection.QuerySingle<int>(
                "CALL public.sp_redirect_insert(@Source, @Target, @IsPermanent, @IsEnabled, @CreatedAt, NULL)",
                new
                {
                    rule.Source,
                    rule.Target,
                    rule.IsPermanent,
                    rule.IsEnabled,
                    rule.CreatedAt
                });

            return connection.QuerySingle<RedirectRuleModel>("SELECT * FROM public.fn_redirect_get_by_id(@Id)", new { Id = newId });
        }

        public void Update(RedirectRuleModel rule)
        {
            using var connection = _connectionFactory.CreateConnection();
            connection.Execute(
                "CALL public.sp_redirect_update(@Id, @Source, @Target, @IsPermanent, @IsEnabled)",
                new
                {
                    rule.Id,
                    rule.Source,
                    rule.Target,
                    rule.IsPermanent,
                    rule.IsEnabled
                });
        }

        public void Remove(int id)
        {
            using var connection = _connectionFactory.CreateConnection();
            connection.Execute("CALL public.sp_redirect_delete(@Id)", new { Id = id });
        }

        public void SetEnabled(int id, bool isEnabled)
        {
            using var connection = _connectionFactory.CreateConnection();
            connection.Execute("CALL public.sp_redirect_set_enabled(@Id, @IsEnabled)", new { Id = id, IsEnabled = isEnabled });
        }

        public void AddHits(int id, long count, DateTime lastHitAt)
        {
            using var connection = _connectionFactory.CreateConnection();
            connection.Execute("CALL public.sp_redirect_add_hits(@Id, @Count, @LastHitAt)", new { Id = id, Count = count, LastHitAt = lastHitAt });
        }
    }
}
