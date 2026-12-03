-- Matches IRedirectManagementService.RecordHits(IEnumerable<RedirectHitModel> hits)
-- (called once per rule). Adds to the hit count and moves the last hit
-- forward, never back.

DROP PROCEDURE IF EXISTS dbo.usp_Redirect_AddHits;
GO

CREATE PROCEDURE dbo.usp_Redirect_AddHits
    @Id INT,
    @Count BIGINT,
    @LastHitAt DATETIME2
AS
BEGIN
    SET NOCOUNT ON;

    UPDATE dbo.Redirects
    SET HitCount = HitCount + @Count,
        LastHitAt = CASE WHEN LastHitAt IS NULL OR LastHitAt < @LastHitAt THEN @LastHitAt ELSE LastHitAt END
    WHERE Id = @Id;
END;
GO
