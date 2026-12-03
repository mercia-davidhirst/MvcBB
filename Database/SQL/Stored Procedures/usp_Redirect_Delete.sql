-- Matches IRedirectManagementService.DeleteRule(int id)

DROP PROCEDURE IF EXISTS dbo.usp_Redirect_Delete;
GO

CREATE PROCEDURE dbo.usp_Redirect_Delete
    @Id INT
AS
BEGIN
    SET NOCOUNT ON;

    DELETE FROM dbo.Redirects
    WHERE Id = @Id;
END;
GO
