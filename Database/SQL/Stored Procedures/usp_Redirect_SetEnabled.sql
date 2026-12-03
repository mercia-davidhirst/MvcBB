-- Matches IRedirectManagementService.SetEnabled(int id, bool isEnabled)

DROP PROCEDURE IF EXISTS dbo.usp_Redirect_SetEnabled;
GO

CREATE PROCEDURE dbo.usp_Redirect_SetEnabled
    @Id INT,
    @IsEnabled BIT
AS
BEGIN
    SET NOCOUNT ON;

    UPDATE dbo.Redirects
    SET IsEnabled = @IsEnabled
    WHERE Id = @Id;
END;
GO
