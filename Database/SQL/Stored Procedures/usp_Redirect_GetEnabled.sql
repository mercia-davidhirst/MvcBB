-- Matches IRedirectManagementService.GetActiveRules()

DROP PROCEDURE IF EXISTS dbo.usp_Redirect_GetEnabled;
GO

CREATE PROCEDURE dbo.usp_Redirect_GetEnabled
AS
BEGIN
    SET NOCOUNT ON;

    SELECT Id, Source, Target, IsPermanent, IsEnabled, HitCount, LastHitAt, CreatedAt
    FROM dbo.Redirects
    WHERE IsEnabled = 1
    ORDER BY Id;
END;
GO
