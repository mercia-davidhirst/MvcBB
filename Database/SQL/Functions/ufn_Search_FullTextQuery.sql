/*
    Function: dbo.ufn_Search_FullTextQuery
    Purpose:  Decides how usp_Search_Posts / usp_Search_PostsCount look for
              text inside posts. Returns a CONTAINS search string when the
              full-text index on dbo.Posts (Tables/04_Posts.sql) exists and
              has finished its first build, and the search is a plain words
              search; returns NULL otherwise, in which case the caller falls
              back to LIKE '%text%'.

              Full-text matches whole words and word beginnings, not text in the
              middle of a word, so it is only used when it can stand in for the
              LIKE search: at least three characters, made only of letters,
              digits and spaces. Each word becomes a prefix term and the words
              must appear together, e.g. 'red car' -> '"red* car*"'. Anything
              else (symbols, accented letters, very short text) uses LIKE.
*/

DROP FUNCTION IF EXISTS dbo.ufn_Search_FullTextQuery;
GO

CREATE FUNCTION dbo.ufn_Search_FullTextQuery (@Query NVARCHAR(100))
RETURNS NVARCHAR(4000)
AS
BEGIN
    DECLARE @Result NVARCHAR(4000) = NULL;

    -- No index yet, or its first population has not finished (results would be
    -- incomplete): use LIKE.
    IF NOT EXISTS (
        SELECT 1 FROM sys.fulltext_indexes
        WHERE object_id = OBJECT_ID(N'dbo.Posts') AND is_enabled = 1 AND crawl_end_date IS NOT NULL)
        RETURN NULL;

    DECLARE @Clean NVARCHAR(100) = LTRIM(RTRIM(ISNULL(@Query, N'')));

    IF LEN(@Clean) < 3 OR @Clean LIKE N'%[^A-Za-z0-9 ]%'
        RETURN NULL;

    -- Collapse runs of spaces to one, then make every word a prefix term.
    SET @Clean = REPLACE(REPLACE(REPLACE(@Clean, N' ', N'<>'), N'><', N''), N'<>', N' ');
    SET @Result = N'"' + REPLACE(@Clean, N' ', N'* ') + N'*"';

    RETURN @Result;
END;
GO
