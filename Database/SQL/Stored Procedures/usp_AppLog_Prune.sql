-- Matches IAppLogRepository.Prune(DateTime olderThan)
-- Deletes entries older than the cutoff; returns how many went.

DROP PROCEDURE IF EXISTS dbo.usp_AppLog_Prune;
GO

CREATE PROCEDURE dbo.usp_AppLog_Prune
    @OlderThan DATETIME2(3)
AS
BEGIN
    SET NOCOUNT ON;

    DELETE FROM dbo.AppLogs
    WHERE CreatedAt < @OlderThan;

    SELECT @@ROWCOUNT;
END;
GO
