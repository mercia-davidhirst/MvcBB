/*
    Table:   dbo.Redirects
    Purpose: Backing store for MvcBB.Shared.Models.Redirect.RedirectRuleModel /
             IRedirectManagementService (the admin-managed URL redirects the
             App's redirect middleware applies).
    Notes:
      - Source is the old address (a path, optionally with a query string, and
        {name} placeholders); Target is the new address on this site, with the
        same {name} placeholders filled in. Both are validated by the API
        before they are stored (see RedirectRuleValidator).
      - IsPermanent = 1 answers with a 301, 0 with a 302. IsEnabled = 0 keeps
        the rule but stops applying it.
      - HitCount / LastHitAt are reported in batches by the App
        (usp_Redirect_AddHits); they are not edited by hand.
*/

IF OBJECT_ID('dbo.Redirects') IS NULL
BEGIN
    CREATE TABLE dbo.Redirects
    (
        Id              INT IDENTITY(1,1)  NOT NULL,
        Source          NVARCHAR(500)      NOT NULL,
        Target          NVARCHAR(500)      NOT NULL,
        IsPermanent     BIT                NOT NULL CONSTRAINT DF_Redirects_IsPermanent DEFAULT (1),
        IsEnabled       BIT                NOT NULL CONSTRAINT DF_Redirects_IsEnabled DEFAULT (1),
        HitCount        BIGINT             NOT NULL CONSTRAINT DF_Redirects_HitCount DEFAULT (0),
        LastHitAt       DATETIME2          NULL,
        CreatedAt       DATETIME2          NOT NULL CONSTRAINT DF_Redirects_CreatedAt DEFAULT (SYSUTCDATETIME()),
        CONSTRAINT PK_Redirects PRIMARY KEY CLUSTERED (Id)
    );
END
GO

-- Schema changes for a database that already has an older version of this
-- table (a fresh install gets the up-to-date shape directly from
-- CREATE TABLE above, so these only ever run against an existing table):
-- none pending yet - add guarded ALTER TABLE statements here.
