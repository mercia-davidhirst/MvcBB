-- Matches IRedirectManagementService.GetRule(int id)

DROP PROCEDURE IF EXISTS dbo.usp_Redirect_GetById;
GO

CREATE PROCEDURE dbo.usp_Redirect_GetById
    @Id INT
AS
BEGIN
    SET NOCOUNT ON;

    SELECT Id, Source, Target, IsPermanent, IsEnabled, HitCount, LastHitAt, CreatedAt
    FROM dbo.Redirects
    WHERE Id = @Id;
END;
GO
