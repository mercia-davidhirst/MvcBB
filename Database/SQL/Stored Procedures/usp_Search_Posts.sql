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
-- vw_PostDetails (which runs a per-row COUNT(*) of the author's posts) is
-- joined afterwards for just the @Take rows on the requested page, instead
-- of being evaluated for every matching post before paging.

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
