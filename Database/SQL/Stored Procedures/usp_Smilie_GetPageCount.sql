-- Total number of smilies matching the same search as usp_Smilie_GetPage.

DROP PROCEDURE IF EXISTS dbo.usp_Smilie_GetPageCount;
GO

CREATE PROCEDURE dbo.usp_Smilie_GetPageCount
    @Search NVARCHAR(50) = NULL
AS
BEGIN
    SET NOCOUNT ON;

    DECLARE @Pattern NVARCHAR(MAX) = NULL;
    IF @Search IS NOT NULL AND LEN(@Search) > 0
        SET @Pattern = '%' + REPLACE(REPLACE(REPLACE(LOWER(@Search), '[', '[[]'), '%', '[%]'), '_', '[_]') + '%';

    SELECT COUNT(*)
    FROM dbo.Smilies
    WHERE @Pattern IS NULL
       OR LOWER(Code) LIKE @Pattern
       OR LOWER(Description) LIKE @Pattern;
END;
GO
