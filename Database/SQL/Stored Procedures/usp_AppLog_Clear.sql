-- Matches IAppLogRepository.Clear()
-- Deletes every entry; returns how many went.

DROP PROCEDURE IF EXISTS dbo.usp_AppLog_Clear;
GO

CREATE PROCEDURE dbo.usp_AppLog_Clear
AS
BEGIN
    SET NOCOUNT ON;

    DELETE FROM dbo.AppLogs;

    SELECT @@ROWCOUNT;
END;
GO
