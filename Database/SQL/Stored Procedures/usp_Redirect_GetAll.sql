-- Matches IRedirectManagementService.GetRules()

DROP PROCEDURE IF EXISTS dbo.usp_Redirect_GetAll;
GO

CREATE PROCEDURE dbo.usp_Redirect_GetAll
AS
BEGIN
    SET NOCOUNT ON;

    SELECT Id, Source, Target, IsPermanent, IsEnabled, HitCount, LastHitAt, CreatedAt
    FROM dbo.Redirects
    ORDER BY Id;
END;
GO
