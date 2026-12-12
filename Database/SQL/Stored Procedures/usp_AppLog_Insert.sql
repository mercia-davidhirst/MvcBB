-- Matches IAppLogRepository.Add(AppLogEntry entry)

DROP PROCEDURE IF EXISTS dbo.usp_AppLog_Insert;
GO

CREATE PROCEDURE dbo.usp_AppLog_Insert
    @CreatedAt DATETIME2(3) = NULL,
    @Level VARCHAR(16),
    @Source VARCHAR(50) = 'App',
    @Category NVARCHAR(200) = NULL,
    @Message NVARCHAR(4000),
    @Exception NVARCHAR(MAX) = NULL
AS
BEGIN
    SET NOCOUNT ON;

    INSERT INTO dbo.AppLogs (CreatedAt, Level, Source, Category, Message, Exception)
    VALUES (ISNULL(@CreatedAt, SYSUTCDATETIME()), @Level, ISNULL(@Source, 'App'), @Category, @Message, @Exception);
END;
GO
