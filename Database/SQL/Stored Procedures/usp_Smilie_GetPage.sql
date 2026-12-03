-- Matches ISmilieRepository.GetPage(string? search, int skip, int take) -
-- the admin Manage Smilies list. Filters by code or description
-- (case-insensitive, literal text - % _ [ in the search are not wildcards),
-- lists alphabetically by description then code, and paginates in SQL.

DROP PROCEDURE IF EXISTS dbo.usp_Smilie_GetPage;
GO

CREATE PROCEDURE dbo.usp_Smilie_GetPage
    @Search NVARCHAR(50) = NULL,
    @Skip INT,
    @Take INT
AS
BEGIN
    SET NOCOUNT ON;

    DECLARE @Pattern NVARCHAR(MAX) = NULL;
    IF @Search IS NOT NULL AND LEN(@Search) > 0
        SET @Pattern = '%' + REPLACE(REPLACE(REPLACE(LOWER(@Search), '[', '[[]'), '%', '[%]'), '_', '[_]') + '%';

    SELECT Id, Code, Description, ImagePath, IsActive, SortOrder
    FROM dbo.Smilies
    WHERE @Pattern IS NULL
       OR LOWER(Code) LIKE @Pattern
       OR LOWER(Description) LIKE @Pattern
    ORDER BY LOWER(Description), LOWER(Code), Id
    OFFSET @Skip ROWS FETCH NEXT @Take ROWS ONLY;
END;
GO
