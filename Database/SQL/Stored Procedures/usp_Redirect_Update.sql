-- Matches IRedirectManagementService.UpdateRule(int id, RedirectRuleModel model)
-- The hit count and last hit are left alone.

DROP PROCEDURE IF EXISTS dbo.usp_Redirect_Update;
GO

CREATE PROCEDURE dbo.usp_Redirect_Update
    @Id INT,
    @Source NVARCHAR(500),
    @Target NVARCHAR(500),
    @IsPermanent BIT,
    @IsEnabled BIT
AS
BEGIN
    SET NOCOUNT ON;

    UPDATE dbo.Redirects
    SET Source = @Source,
        Target = @Target,
        IsPermanent = @IsPermanent,
        IsEnabled = @IsEnabled
    WHERE Id = @Id;
END;
GO
