/*
    Upgrade: MvcBB v1.4.5 -> v1.5.0 (SQL Server)

    Adds the admin-managed URL redirects (Admin > Redirects). Safe to run any
    number of times: every change is guarded, so a database that already has
    it (including a fresh v1.5.0 install, whose Tables/ scripts create the new
    shape directly) is left as it is. No existing rows are changed or deleted.

    install.ps1 runs this straight after Tables/ and then recreates every
    stored procedure, including the new usp_Redirect_* ones, so re-running
    install.ps1 is the normal way to upgrade. To run it on its own (you will
    still need the usp_Redirect_*.sql procedures):
        sqlcmd -S <server> -d <database> -E -b -I -i Upgrades/v1.5.0.sql

    1. dbo.Redirects - one row per redirect rule. The same definition as
       Tables/31_Redirects.sql. Starts empty: no redirects are seeded.
*/

SET NOCOUNT ON;
GO

-- 1. Redirects table.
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
