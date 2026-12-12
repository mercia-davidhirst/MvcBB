using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using MvcBB.Shared.Interfaces;

namespace MvcBB.API.SQL
{
    public static class ServiceCollectionExtensions
    {
        /// <summary>
        /// Registers SQL Server-backed implementations of all forum repositories,
        /// reading the connection string from ConnectionStrings:SqlServer.
        /// </summary>
        public static IServiceCollection AddSqlRepositories(this IServiceCollection services, IConfiguration configuration)
        {
            var connectionString = configuration.GetConnectionString("SqlServer")
                ?? throw new InvalidOperationException("ConnectionStrings:SqlServer is not configured");

            services.AddSingleton<ISqlConnectionFactory>(new SqlConnectionFactory(connectionString));

            services.AddScoped<IUserRepository, SqlUserRepository>();
            services.AddScoped<IBoardRepository, SqlBoardRepository>();
            services.AddScoped<IForumThreadRepository, SqlForumThreadRepository>();
            services.AddScoped<IPostRepository, SqlPostRepository>();
            services.AddScoped<IPostLikeRepository, SqlPostLikeRepository>();
            services.AddScoped<IPollRepository, SqlPollRepository>();
            services.AddScoped<IRankRepository, SqlRankRepository>();
            services.AddScoped<IWordFilterRepository, SqlWordFilterRepository>();
            services.AddScoped<IThreadSubscriptionRepository, SqlThreadSubscriptionRepository>();
            services.AddScoped<IThreadReadRepository, SqlThreadReadRepository>();
            services.AddScoped<IMessageRepository, SqlMessageRepository>();
            services.AddScoped<IReportRepository, SqlReportRepository>();
            services.AddScoped<IBBCodeTagRepository, SqlBBCodeTagRepository>();
            services.AddScoped<ISmilieRepository, SqlSmilieRepository>();
            services.AddScoped<IPasswordResetTokenRepository, SqlPasswordResetTokenRepository>();
            services.AddScoped<IRefreshTokenRepository, SqlRefreshTokenRepository>();
            services.AddScoped<IAppLogRepository, SqlAppLogRepository>();
            services.AddScoped<IAnnouncementRepository, SqlAnnouncementRepository>();
            services.AddScoped<IRedirectRuleRepository, SqlRedirectRuleRepository>();
            services.AddScoped<IDisplaySettingsRepository, SqlDisplaySettingsRepository>();
            services.AddScoped<IPasswordPolicyRepository, SqlPasswordPolicyRepository>();
            services.AddScoped<IModRepository, SqlModRepository>();
            services.AddScoped<IAdminEmailRepository, SqlAdminEmailRepository>();
            services.AddScoped<IEmailSendLogRepository, SqlEmailSendLogRepository>();
            services.AddScoped<INotificationRepository, SqlNotificationRepository>();
            services.AddScoped<IModerationQueueRepository, SqlModerationQueueRepository>();
            services.AddScoped<IModerationLogRepository, SqlModerationLogRepository>();
            services.AddScoped<IModerationSettingsRepository, SqlModerationSettingsRepository>();
            services.AddSingleton<IDatabaseHealthCheck, SqlDatabaseHealthCheck>();

            return services;
        }
    }
}
