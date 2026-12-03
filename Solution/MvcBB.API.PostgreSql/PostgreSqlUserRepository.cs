using System.Data;
using Dapper;
using MvcBB.Shared.Interfaces;
using MvcBB.Shared.Models.Search;
using MvcBB.Shared.Models.User;

namespace MvcBB.API.PostgreSql
{
    /// <summary>
    /// PostgreSQL-backed user repository, calling the fn_user_*/sp_user_*
    /// functions/procedures in Database/PostGresSql. username/email are
    /// CITEXT columns; reads explicitly cast them to text so they map onto
    /// User.Username/Email without depending on Npgsql's citext plugin being
    /// registered.
    /// </summary>
    public class PostgreSqlUserRepository : IUserRepository
    {
        private const string SelectColumns =
            "id, username::text AS username, password_hash, email::text AS email, created_at, last_login_at, role, signature, bio, avatar_url, show_email, custom_title, must_change_password, locked_until, last_login_ip, auto_jump_to_unread, birth_day, birth_month, birth_year";

        private readonly IPostgreSqlConnectionFactory _connectionFactory;
        private readonly int _searchTimeoutSeconds;

        public PostgreSqlUserRepository(IPostgreSqlConnectionFactory connectionFactory, SearchLimits? searchLimits = null)
        {
            _connectionFactory = connectionFactory;
            _searchTimeoutSeconds = (searchLimits ?? SearchLimits.Default).TimeoutSeconds;
        }

        public IReadOnlyList<User> GetAll()
        {
            using var connection = _connectionFactory.CreateConnection();
            return connection.Query<User>($"SELECT {SelectColumns} FROM public.fn_user_get_all()").ToList();
        }

        public User? GetById(int id)
        {
            using var connection = _connectionFactory.CreateConnection();
            return connection.QuerySingleOrDefault<User>($"SELECT {SelectColumns} FROM public.fn_user_get_by_id(@Id)", new { Id = id });
        }

        public User? GetByUsername(string username)
        {
            using var connection = _connectionFactory.CreateConnection();
            // ::citext on every username/email argument: Npgsql sends strings as
            // text, and PostgreSQL won't cast text to citext when picking a
            // function, so without it these calls fail with "function does not exist".
            return connection.QuerySingleOrDefault<User>($"SELECT {SelectColumns} FROM public.fn_user_get_by_username(@Username::citext)", new { Username = username });
        }

        public User? GetByEmail(string email)
        {
            using var connection = _connectionFactory.CreateConnection();
            return connection.QuerySingleOrDefault<User>($"SELECT {SelectColumns} FROM public.fn_user_get_by_email(@Email::citext)", new { Email = email });
        }

        public User Add(User user)
        {
            using var connection = _connectionFactory.CreateConnection();
            var newId = connection.QuerySingle<int>(
                "CALL public.sp_user_insert(@Username, @PasswordHash, @Email, @Role, @Signature, @Bio, @AvatarUrl, @ShowEmail, @CustomTitle, @MustChangePassword, @LockedUntil, @LastLoginIp, @AutoJumpToUnread, @BirthDay, @BirthMonth, @BirthYear, NULL)",
                new
                {
                    user.Username,
                    user.PasswordHash,
                    user.Email,
                    Role = (short)user.Role,
                    user.Signature,
                    user.Bio,
                    user.AvatarUrl,
                    user.ShowEmail,
                    user.CustomTitle,
                    user.MustChangePassword,
                    user.LockedUntil,
                    user.LastLoginIp,
                    user.AutoJumpToUnread,
                    BirthDay = (short?)user.BirthDay,
                    BirthMonth = (short?)user.BirthMonth,
                    BirthYear = (short?)user.BirthYear
                });

            return connection.QuerySingle<User>($"SELECT {SelectColumns} FROM public.fn_user_get_by_id(@Id)", new { Id = newId });
        }

        public void Update(User user)
        {
            using var connection = _connectionFactory.CreateConnection();
            connection.Execute(
                "CALL public.sp_user_update(@Id, @Username, @PasswordHash, @Email, @LastLoginAt, @Role, @Signature, @Bio, @AvatarUrl, @ShowEmail, @CustomTitle, @MustChangePassword, @LockedUntil, @LastLoginIp, @AutoJumpToUnread, @BirthDay, @BirthMonth, @BirthYear)",
                new
                {
                    user.Id,
                    user.Username,
                    user.PasswordHash,
                    user.Email,
                    user.LastLoginAt,
                    Role = (short)user.Role,
                    user.Signature,
                    user.Bio,
                    user.AvatarUrl,
                    user.ShowEmail,
                    user.CustomTitle,
                    user.MustChangePassword,
                    user.LockedUntil,
                    user.LastLoginIp,
                    user.AutoJumpToUnread,
                    BirthDay = (short?)user.BirthDay,
                    BirthMonth = (short?)user.BirthMonth,
                    BirthYear = (short?)user.BirthYear
                });
        }

        public bool ExistsWithUsername(string username, int? excludeUserId = null)
        {
            using var connection = _connectionFactory.CreateConnection();
            return connection.QuerySingle<bool>("SELECT public.fn_user_exists_with_username(@Username::citext, @ExcludeUserId)", new { Username = username, ExcludeUserId = excludeUserId });
        }

        public bool ExistsWithEmail(string email, int? excludeUserId = null)
        {
            using var connection = _connectionFactory.CreateConnection();
            return connection.QuerySingle<bool>("SELECT public.fn_user_exists_with_email(@Email::citext, @ExcludeUserId)", new { Email = email, ExcludeUserId = excludeUserId });
        }

        public int CountPostsByUsername(string username)
        {
            using var connection = _connectionFactory.CreateConnection();
            return connection.QuerySingle<int>("SELECT public.fn_user_count_posts_by_username(@Username::citext)", new { Username = username });
        }

        public int CountThreadsByUsername(string username)
        {
            using var connection = _connectionFactory.CreateConnection();
            return connection.QuerySingle<int>("SELECT public.fn_user_count_threads_by_username(@Username::citext)", new { Username = username });
        }

        public IReadOnlyDictionary<int, User> GetByIds(IEnumerable<int> ids)
        {
            var idList = ids.Distinct().ToArray();
            if (idList.Length == 0)
            {
                return new Dictionary<int, User>();
            }

            // A variable-length IN-list doesn't fit a stored function's fixed
            // parameters - this batch method goes straight against the table.
            using var connection = _connectionFactory.CreateConnection();
            var users = connection.Query<User>($"SELECT {SelectColumns} FROM public.users WHERE id = ANY(@Ids)", new { Ids = idList });
            return users.ToDictionary(u => u.Id);
        }

        public IReadOnlyDictionary<int, string> GetUsernamesByIds(IEnumerable<int> ids)
        {
            var idList = ids.Distinct().ToArray();
            if (idList.Length == 0)
            {
                return new Dictionary<int, string>();
            }

            using var connection = _connectionFactory.CreateConnection();
            var rows = connection.Query<UsernameRow>(
                "SELECT id, username::text AS username FROM public.users WHERE id = ANY(@Ids)",
                new { Ids = idList });
            return rows.ToDictionary(r => r.Id, r => r.Username);
        }

        private class UsernameRow
        {
            public int Id { get; set; }
            public string Username { get; set; } = string.Empty;
        }

        public IReadOnlyDictionary<string, int> GetIdsByUsernames(IEnumerable<string> usernames)
        {
            var nameList = usernames.Where(n => !string.IsNullOrWhiteSpace(n)).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
            if (nameList.Length == 0)
            {
                return new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            }

            // username is citext, so comparing it with citext values matches
            // case-insensitively, the same as the unique index.
            using var connection = _connectionFactory.CreateConnection();
            var rows = connection.Query<UsernameRow>(
                "SELECT id, username::text AS username FROM public.users WHERE username = ANY(@Usernames::citext[])",
                new { Usernames = nameList });
            var result = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            foreach (var row in rows)
            {
                result[row.Username] = row.Id;
            }
            return result;
        }

        public IReadOnlyDictionary<string, int> GetPostCountsByUsernames(IEnumerable<string> usernames)
        {
            var nameList = usernames.Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
            if (nameList.Length == 0)
            {
                return new Dictionary<string, int>();
            }

            using var connection = _connectionFactory.CreateConnection();
            var rows = connection.Query<UsernameCountRow>(
                @"SELECT u.username::text AS username, COUNT(p.id) AS count
                  FROM public.users u
                  LEFT JOIN public.posts p ON p.created_by_user_id = u.id AND p.is_deleted = FALSE
                  WHERE u.username = ANY(@Usernames)
                  GROUP BY u.username",
                new { Usernames = nameList });
            return rows.ToDictionary(r => r.Username, r => r.Count, StringComparer.OrdinalIgnoreCase);
        }

        public IReadOnlyDictionary<string, int> GetThreadCountsByUsernames(IEnumerable<string> usernames)
        {
            var nameList = usernames.Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
            if (nameList.Length == 0)
            {
                return new Dictionary<string, int>();
            }

            using var connection = _connectionFactory.CreateConnection();
            var rows = connection.Query<UsernameCountRow>(
                @"SELECT u.username::text AS username, COUNT(t.id) AS count
                  FROM public.users u
                  LEFT JOIN public.threads t ON t.created_by_user_id = u.id
                  WHERE u.username = ANY(@Usernames)
                  GROUP BY u.username",
                new { Usernames = nameList });
            return rows.ToDictionary(r => r.Username, r => r.Count, StringComparer.OrdinalIgnoreCase);
        }

        private class UsernameCountRow
        {
            public string Username { get; set; } = string.Empty;
            public int Count { get; set; }
        }

        public (IReadOnlyList<User> Items, int TotalCount) Search(string query, int skip, int take)
        {
            return PostgreSqlSearchGuard.Run(() =>
            {
                using var connection = _connectionFactory.CreateConnection();
                var totalCount = connection.ExecuteScalar<long>(
                    "SELECT public.fn_search_users_count(@Query)",
                    new { Query = query }, commandTimeout: _searchTimeoutSeconds);
                var rows = connection.Query<User>(
                    $"SELECT {SelectColumns} FROM public.fn_search_users(@Query, @Skip, @Take)",
                    new { Query = query, Skip = skip, Take = take }, commandTimeout: _searchTimeoutSeconds);
                return (rows.ToList(), (int)totalCount);
            });
        }

        public (IReadOnlyList<User> Items, int TotalCount) GetMembersPage(UserRole? role, string? search, string? sortBy, bool sortDescending, int skip, int take, bool searchEmail = false)
        {
            using var connection = _connectionFactory.CreateConnection();
            var totalCount = connection.ExecuteScalar<long>(
                "SELECT public.fn_user_get_members_page_count(@Role, @Search, @SearchEmail)",
                new { Role = (short?)role, Search = search, SearchEmail = searchEmail });
            var rows = connection.Query<User>(
                $"SELECT {SelectColumns} FROM public.fn_user_get_members_page(@Role, @Search, @SearchEmail, @SortBy, @SortDescending, @Skip, @Take)",
                new { Role = (short?)role, Search = search, SearchEmail = searchEmail, SortBy = sortBy, SortDescending = sortDescending, Skip = skip, Take = take });
            return (rows.ToList(), (int)totalCount);
        }

        public (int TotalMembers, int ActiveMembers) GetStats(DateTime activeSince)
        {
            using var connection = _connectionFactory.CreateConnection();
            var row = connection.QuerySingle<StatsRow>(
                "SELECT * FROM public.fn_user_get_stats(@ActiveSince)",
                new { ActiveSince = activeSince });
            return ((int)row.TotalMembers, (int)row.ActiveMembers);
        }

        private class StatsRow
        {
            public long TotalMembers { get; set; }
            public long ActiveMembers { get; set; }
        }
    }
}
