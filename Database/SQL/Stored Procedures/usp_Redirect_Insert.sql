-- Matches IRedirectManagementService.AddRule(RedirectRuleModel model)

DROP PROCEDURE IF EXISTS dbo.usp_Redirect_Insert;
GO

CREATE PROCEDURE dbo.usp_Redirect_Insert
    @Source NVARCHAR(500),
    @Target NVARCHAR(500),
    @IsPermanent BIT = 1,
    @IsEnabled BIT = 1,
    @CreatedAt DATETIME2
AS
BEGIN
    SET NOCOUNT ON;

    INSERT INTO dbo.Redirects (Source, Target, IsPermanent, IsEnabled, CreatedAt)
    OUTPUT inserted.Id, inserted.Source, inserted.Target, inserted.IsPermanent, inserted.IsEnabled,
           inserted.HitCount, inserted.LastHitAt, inserted.CreatedAt
    VALUES (@Source, @Target, @IsPermanent, @IsEnabled, @CreatedAt);
END;
GO
