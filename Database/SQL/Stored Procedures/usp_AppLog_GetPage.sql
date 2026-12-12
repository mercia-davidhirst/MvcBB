-- Matches IAppLogRepository.GetPage(string? level, int page, int pageSize)
-- First result set: the total number of matching entries. Second: the page,
-- newest first. @Level NULL or empty means every level.

DROP PROCEDURE IF EXISTS dbo.usp_AppLog_GetPage;
GO

CREATE PROCEDURE dbo.usp_AppLog_GetPage
    @Level VARCHAR(16) = NULL,
    @Skip INT = 0,
    @Take INT = 50
AS
BEGIN
    SET NOCOUNT ON;

    IF @Level = '' SET @Level = NULL;

    SELECT COUNT(*) AS Total
    FROM dbo.AppLogs
    WHERE @Level IS NULL OR Level = @Level;

    SELECT Id, CreatedAt, Level, Source, Category, Message, Exception
    FROM dbo.AppLogs
    WHERE @Level IS NULL OR Level = @Level
    ORDER BY CreatedAt DESC, Id DESC
    OFFSET @Skip ROWS FETCH NEXT @Take ROWS ONLY;
END;
GO
