using System.Data;
using Dapper;
using MvcBB.Shared.Interfaces;
using MvcBB.Shared.Models.Search;
using MvcBB.Shared.Models.Post;

namespace MvcBB.API.SQL
{
    /// <summary>
    /// SQL Server-backed post repository. Reads go through usp_Post_Get* (which
    /// query dbo.vw_PostDetails, so the denormalized presentation fields -
    /// ThreadTitle, CreatedByUsername, UserRole, etc. - come back populated).
    /// usp_Post_Insert only returns the new row's Id, so Add() re-fetches the
    /// full joined row afterwards via GetById.
    /// </summary>
    public class SqlPostRepository : IPostRepository
    {
        private readonly ISqlConnectionFactory _connectionFactory;
        private readonly int _searchTimeoutSeconds;

        public SqlPostRepository(ISqlConnectionFactory connectionFactory, SearchLimits? searchLimits = null)
        {
            _connectionFactory = connectionFactory;
            _searchTimeoutSeconds = (searchLimits ?? SearchLimits.Default).TimeoutSeconds;
        }

        public IReadOnlyList<Post> GetAll()
        {
            using var connection = _connectionFactory.CreateConnection();
            var rows = connection.Query<PostRow>("dbo.usp_Post_GetAll", commandType: CommandType.StoredProcedure);
            return rows.Select(MapToPost).ToList();
        }

        public IReadOnlyList<Post> GetByThreadId(int threadId)
        {
            using var connection = _connectionFactory.CreateConnection();
            var rows = connection.Query<PostRow>("dbo.usp_Post_GetByThreadId", new { ThreadId = threadId }, commandType: CommandType.StoredProcedure);
            return rows.Select(MapToPost).ToList();
        }

        public IReadOnlyList<Post> GetThreadPage(int threadId, int skip, int take)
        {
            using var connection = _connectionFactory.CreateConnection();
            var rows = connection.Query<PostRow>(
                "dbo.usp_Post_GetThreadPage",
                new { ThreadId = threadId, Skip = Math.Max(0, skip), Take = Math.Max(1, take) },
                commandType: CommandType.StoredProcedure);
            return rows.Select(MapToPost).ToList();
        }

        public ThreadPostLocation GetThreadLocation(int threadId, int? postId = null, DateTime? unreadAfter = null, int? excludeUserId = null)
        {
            // DATETIME2, not Dapper's default DATETIME, so a post created in
            // the same 1/300 s as the saved read position isn't miscounted.
            var parameters = new DynamicParameters();
            parameters.Add("ThreadId", threadId);
            parameters.Add("PostId", postId);
            parameters.Add("UnreadAfter", unreadAfter, DbType.DateTime2);
            parameters.Add("ExcludeUserId", excludeUserId);

            using var connection = _connectionFactory.CreateConnection();
            return connection.QuerySingle<ThreadPostLocation>("dbo.usp_Post_GetThreadLocation", parameters, commandType: CommandType.StoredProcedure);
        }

        public Post? GetById(int id)
        {
            using var connection = _connectionFactory.CreateConnection();
            var row = connection.QuerySingleOrDefault<PostRow>("dbo.usp_Post_GetById", new { Id = id }, commandType: CommandType.StoredProcedure);
            return row == null ? null : MapToPost(row);
        }

        public Post Add(Post post)
        {
            using var connection = _connectionFactory.CreateConnection();
            var newId = connection.QuerySingle<int>("dbo.usp_Post_Insert", new
            {
                post.Content,
                post.ThreadId,
                CreatedByUserId = int.Parse(post.CreatedByUserId),
                post.CreatedAt,
                post.QuotedPostId,
                post.ImageUrl
            }, commandType: CommandType.StoredProcedure);

            var row = connection.QuerySingle<PostRow>("dbo.usp_Post_GetById", new { Id = newId }, commandType: CommandType.StoredProcedure);
            return MapToPost(row);
        }

        public void Update(Post post)
        {
            using var connection = _connectionFactory.CreateConnection();
            connection.Execute("dbo.usp_Post_Update", new
            {
                post.Id,
                post.Content,
                post.IsEdited,
                post.EditReason,
                post.UpdatedAt,
                UpdatedByUserId = ParseUserId(post.UpdatedByUserId),
                post.IsDeleted,
                DeletedByUserId = ParseUserId(post.DeletedByUserId),
                post.DeletedAt,
                post.DeleteReason,
                post.QuotedPostId,
                post.ImageUrl
            }, commandType: CommandType.StoredProcedure);
        }


        public bool HasPostInThread(int threadId, string userId)
        {
            using var connection = _connectionFactory.CreateConnection();
            var exists = connection.ExecuteScalar<int?>(
                "SELECT TOP 1 1 FROM dbo.Posts WHERE ThreadId = @ThreadId AND CreatedByUserId = @UserId",
                new { ThreadId = threadId, UserId = ParseUserId(userId) });
            return exists.HasValue;
        }

        public IReadOnlyDictionary<int, Post> GetByIds(IEnumerable<int> ids)
        {
            var idList = ids.Distinct().ToList();
            if (idList.Count == 0)
            {
                return new Dictionary<int, Post>();
            }

            using var connection = _connectionFactory.CreateConnection();
            var rows = connection.Query<PostRow>(
                "SELECT * FROM dbo.vw_PostDetails WHERE Id IN (SELECT CAST(value AS INT) FROM OPENJSON(@Ids))",
                new { Ids = SqlListParameter.ToJson(idList) });
            return rows.Select(MapToPost).ToDictionary(p => p.Id);
        }

        public (IReadOnlyList<Post> Items, int TotalCount) Search(string query, int? boardId, bool includePrivateBoards, int skip, int take)
        {
            return SqlSearchGuard.Run(() =>
            {
                using var connection = _connectionFactory.CreateConnection();
                var totalCount = connection.ExecuteScalar<int>(
                    "dbo.usp_Search_PostsCount",
                    new { Query = query, BoardId = boardId, IncludePrivateBoards = includePrivateBoards },
                    commandType: CommandType.StoredProcedure, commandTimeout: _searchTimeoutSeconds);
                var rows = connection.Query<PostRow>(
                    "dbo.usp_Search_Posts",
                    new { Query = query, BoardId = boardId, IncludePrivateBoards = includePrivateBoards, Skip = skip, Take = take },
                    commandType: CommandType.StoredProcedure, commandTimeout: _searchTimeoutSeconds);
                return (rows.Select(MapToPost).ToList(), totalCount);
            });
        }

        public IReadOnlyList<Post> GetByUserId(int userId, int take, bool includePrivateBoards, bool includeInactiveBoards)
        {
            using var connection = _connectionFactory.CreateConnection();
            var rows = connection.Query<PostRow>(
                "dbo.usp_Post_GetByUserId",
                new { UserId = userId, Take = take, IncludePrivateBoards = includePrivateBoards, IncludeInactiveBoards = includeInactiveBoards },
                commandType: CommandType.StoredProcedure);
            return rows.Select(MapToPost).ToList();
        }

        private static int? ParseUserId(string? userId) => int.TryParse(userId, out var id) ? id : null;

        private static Post MapToPost(PostRow row) => new()
        {
            Id = row.Id,
            Content = row.Content,
            ThreadId = row.ThreadId,
            ThreadTitle = row.ThreadTitle,
            CreatedByUserId = row.CreatedByUserId.ToString(),
            CreatedByUsername = row.CreatedByUsername,
            CreatedAt = row.CreatedAt,
            IsEdited = row.IsEdited,
            EditReason = row.EditReason,
            UpdatedAt = row.UpdatedAt,
            UpdatedByUserId = row.UpdatedByUserId?.ToString(),
            UpdatedByUsername = row.UpdatedByUsername,
            IsDeleted = row.IsDeleted,
            DeletedByUserId = row.DeletedByUserId?.ToString(),
            DeletedByUsername = row.DeletedByUsername,
            DeletedAt = row.DeletedAt,
            DeleteReason = row.DeleteReason,
            QuotedPostId = row.QuotedPostId,
            ImageUrl = row.ImageUrl,
            IsImportedData = row.IsImportedData,
            UserAvatar = row.UserAvatar,
            UserSignature = row.UserSignature,
            UserPostCount = row.UserPostCount,
            UserJoinedAt = row.UserJoinedAt,
            UserRole = row.UserRole
        };

        /// <summary>
        /// Matches dbo.vw_PostDetails' actual column types (the *UserId columns
        /// are INT foreign keys to Users.Id there, not strings as on the Post
        /// model).
        /// </summary>
        private class PostRow
        {
            public int Id { get; set; }
            public string Content { get; set; } = string.Empty;
            public int ThreadId { get; set; }
            public string ThreadTitle { get; set; } = string.Empty;
            public int CreatedByUserId { get; set; }
            public string CreatedByUsername { get; set; } = string.Empty;
            public DateTime CreatedAt { get; set; }
            public bool IsEdited { get; set; }
            public string? EditReason { get; set; }
            public DateTime? UpdatedAt { get; set; }
            public int? UpdatedByUserId { get; set; }
            public string? UpdatedByUsername { get; set; }
            public bool IsDeleted { get; set; }
            public int? DeletedByUserId { get; set; }
            public string? DeletedByUsername { get; set; }
            public DateTime? DeletedAt { get; set; }
            public string? DeleteReason { get; set; }
            public int? QuotedPostId { get; set; }
            public string? ImageUrl { get; set; }
            public bool IsImportedData { get; set; }
            public string? UserAvatar { get; set; }
            public string? UserSignature { get; set; }
            public int UserPostCount { get; set; }
            public DateTime UserJoinedAt { get; set; }
            public string? UserRole { get; set; }
        }
    }
}
