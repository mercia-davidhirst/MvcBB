-- Matches IPostRepository.Search's total count (the full filtered count,
-- not just the page returned) - a separate call rather than a window
-- function, same reasoning as usp_Thread_GetPageCount.
--
-- Performance: counts over the base tables rather than vw_PostDetails, whose
-- per-row COUNT(*) of the author's posts is irrelevant to a count.
--
-- Full-text: uses the same CONTAINS search as usp_Search_Posts when the
-- full-text index is ready and the search is a plain words search (see
-- dbo.ufn_Search_FullTextQuery), so the count matches the results listed;
-- otherwise LIKE '%text%'.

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
            )
            SELECT COUNT(*)
            FROM Matched
            INNER JOIN dbo.Posts AS p ON p.Id = Matched.Id
            INNER JOIN dbo.Threads AS th ON th.Id = p.ThreadId
            INNER JOIN dbo.Boards AS b ON b.Id = th.BoardId
            WHERE (@BoardId IS NULL OR b.Id = @BoardId)
              AND (@IncludePrivateBoards = 1 OR b.IsPrivate = 0);';

        EXEC sys.sp_executesql @Sql,
            N'@FullText NVARCHAR(4000), @Pattern NVARCHAR(MAX), @BoardId INT, @IncludePrivateBoards BIT',
            @FullText = @FullText, @Pattern = @Pattern, @BoardId = @BoardId,
            @IncludePrivateBoards = @IncludePrivateBoards;

        RETURN;
    END;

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
