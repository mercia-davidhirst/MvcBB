-- Matches IPostRepository.Search(string query, int? boardId, bool
-- includePrivateBoards, int skip, int take) - filters by content/author
-- username, an optional board (via each post's thread) and board
-- visibility, then paginates entirely in SQL. The Threads/Boards/Users joins
-- exist only to filter; the returned columns match vw_PostDetails exactly,
-- same shape as the other usp_Post_Get* procedures - board id/name for
-- display come from a small batched IForumThreadRepository.GetByIds call
-- afterwards, since ForumThread already carries them denormalized.
--
-- Performance: filtering and OFFSET/FETCH run against the base tables only.
-- vw_PostDetails is joined afterwards for just the @Take rows on the requested page, instead
-- of being evaluated for every matching post before paging.
--
-- Full-text: when the full-text index on dbo.Posts exists and is ready, the
-- search is a plain words search (see dbo.ufn_Search_FullTextQuery) and it matches
-- at most 10,000 posts (probed first, below), the post
-- text is searched with CONTAINS (whole words and word beginnings) instead of
-- LIKE '%text%'. That statement is dynamic SQL because CONTAINS can't be
-- compiled on a database without the index, and posts by a member whose
-- username matches are added separately. Otherwise the LIKE search below runs.

DROP PROCEDURE IF EXISTS dbo.usp_Search_Posts;
GO

CREATE PROCEDURE dbo.usp_Search_Posts
    @Query NVARCHAR(100),
    @BoardId INT = NULL,
    @IncludePrivateBoards BIT,
    @Skip INT,
    @Take INT
AS
BEGIN
    SET NOCOUNT ON;

    DECLARE @Pattern NVARCHAR(MAX) = '%' + REPLACE(REPLACE(REPLACE(LOWER(@Query), '[', '[[]'), '%', '[%]'), '_', '[_]') + '%';
    DECLARE @FullText NVARCHAR(4000) = dbo.ufn_Search_FullTextQuery(@Query);

    -- A word most posts contain ('the') matches so many posts that building the
    -- page from the full-text matches is slower than the LIKE scan, so full-text
    -- is only used when a quick probe finds no more than 10,000 matching posts.
    IF @FullText IS NOT NULL
    BEGIN
        DECLARE @Matches INT;
        EXEC sys.sp_executesql
            N'SELECT @Matches = COUNT(*) FROM (SELECT TOP (10001) p.Id FROM dbo.Posts AS p WHERE CONTAINS(p.Content, @FullText)) AS probe;',
            N'@FullText NVARCHAR(4000), @Matches INT OUTPUT',
            @FullText = @FullText, @Matches = @Matches OUTPUT;

        IF @Matches > 10000
            SET @FullText = NULL;
    END;

    IF @FullText IS NOT NULL
    BEGIN
        DECLARE @Sql NVARCHAR(MAX) = N'
            WITH Matched AS
            (
                SELECT p.Id
                FROM dbo.Posts AS p
                WHERE CONTAINS(p.Content, @FullText)
                UNION ALL
                SELECT p.Id
                FROM dbo.Posts AS p
                INNER JOIN dbo.Users AS creator ON creator.Id = p.CreatedByUserId
                WHERE LOWER(creator.Username) LIKE @Pattern
                  AND NOT CONTAINS(p.Content, @FullText)
            ),
            PageIds AS
            (
                SELECT p.Id, p.CreatedAt
                FROM Matched
                INNER JOIN dbo.Posts AS p ON p.Id = Matched.Id
                INNER JOIN dbo.Threads AS th ON th.Id = p.ThreadId
                INNER JOIN dbo.Boards AS b ON b.Id = th.BoardId
                WHERE (@BoardId IS NULL OR b.Id = @BoardId)
                  AND (@IncludePrivateBoards = 1 OR b.IsPrivate = 0)
                ORDER BY p.CreatedAt DESC, p.Id DESC
                OFFSET @Skip ROWS FETCH NEXT @Take ROWS ONLY
            )
            SELECT pd.Id, pd.Content, pd.ThreadId, pd.ThreadTitle, pd.CreatedByUserId, pd.CreatedByUsername,
                   pd.CreatedAt, pd.IsEdited, pd.EditReason, pd.UpdatedAt, pd.UpdatedByUserId, pd.UpdatedByUsername,
                   pd.IsDeleted, pd.DeletedByUserId, pd.DeletedByUsername, pd.DeletedAt, pd.DeleteReason,
                   pd.QuotedPostId, pd.ImageUrl, pd.IsImportedData, pd.UserAvatar, pd.UserSignature, pd.UserPostCount, pd.UserJoinedAt, pd.UserRole
            FROM PageIds
            INNER JOIN dbo.vw_PostDetails AS pd ON pd.Id = PageIds.Id
            ORDER BY PageIds.CreatedAt DESC, PageIds.Id DESC;';

        EXEC sys.sp_executesql @Sql,
            N'@FullText NVARCHAR(4000), @Pattern NVARCHAR(MAX), @BoardId INT, @IncludePrivateBoards BIT, @Skip INT, @Take INT',
            @FullText = @FullText, @Pattern = @Pattern, @BoardId = @BoardId,
            @IncludePrivateBoards = @IncludePrivateBoards, @Skip = @Skip, @Take = @Take;

        RETURN;
    END;

    WITH PageIds AS
    (
        SELECT p.Id, p.CreatedAt
        FROM dbo.Posts AS p
        INNER JOIN dbo.Threads AS th ON th.Id = p.ThreadId
        INNER JOIN dbo.Boards AS b ON b.Id = th.BoardId
        INNER JOIN dbo.Users AS creator ON creator.Id = p.CreatedByUserId
        WHERE (LOWER(p.Content) LIKE @Pattern OR LOWER(creator.Username) LIKE @Pattern)
          AND (@BoardId IS NULL OR b.Id = @BoardId)
          AND (@IncludePrivateBoards = 1 OR b.IsPrivate = 0)
        ORDER BY p.CreatedAt DESC, p.Id DESC
        OFFSET @Skip ROWS FETCH NEXT @Take ROWS ONLY
    )
    SELECT pd.Id, pd.Content, pd.ThreadId, pd.ThreadTitle, pd.CreatedByUserId, pd.CreatedByUsername,
           pd.CreatedAt, pd.IsEdited, pd.EditReason, pd.UpdatedAt, pd.UpdatedByUserId, pd.UpdatedByUsername,
           pd.IsDeleted, pd.DeletedByUserId, pd.DeletedByUsername, pd.DeletedAt, pd.DeleteReason,
           pd.QuotedPostId, pd.ImageUrl, pd.IsImportedData, pd.UserAvatar, pd.UserSignature, pd.UserPostCount, pd.UserJoinedAt, pd.UserRole
    FROM PageIds
    INNER JOIN dbo.vw_PostDetails AS pd ON pd.Id = PageIds.Id
    ORDER BY PageIds.CreatedAt DESC, PageIds.Id DESC;
END;
GO
