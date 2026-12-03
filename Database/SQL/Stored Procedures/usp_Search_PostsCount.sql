-- Matches IPostRepository.Search's total count (the full filtered count,
-- not just the page returned) - a separate call rather than a window
-- function, same reasoning as usp_Thread_GetPageCount.
--
-- Performance: counts over the base tables rather than vw_PostDetails, whose
-- per-row COUNT(*) of the author's posts is irrelevant to a count.

DROP PROCEDURE IF EXISTS dbo.usp_Search_PostsCount;
GO

CREATE PROCEDURE dbo.usp_Search_PostsCount
    @Query NVARCHAR(100),
    @BoardId INT = NULL,
    @IncludePrivateBoards BIT
AS
BEGIN
    SET NOCOUNT ON;

    DECLARE @Pattern NVARCHAR(MAX) = '%' + REPLACE(REPLACE(REPLACE(LOWER(@Query), '[', '[[]'), '%', '[%]'), '_', '[_]') + '%';

    SELECT COUNT(*)
    FROM dbo.Posts AS p
    INNER JOIN dbo.Threads AS th ON th.Id = p.ThreadId
    INNER JOIN dbo.Boards AS b ON b.Id = th.BoardId
    INNER JOIN dbo.Users AS creator ON creator.Id = p.CreatedByUserId
    WHERE (LOWER(p.Content) LIKE @Pattern OR LOWER(creator.Username) LIKE @Pattern)
      AND (@BoardId IS NULL OR b.Id = @BoardId)
      AND (@IncludePrivateBoards = 1 OR b.IsPrivate = 0);
END;
GO
