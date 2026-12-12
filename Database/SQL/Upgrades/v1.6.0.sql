/*
    Upgrade: MvcBB v1.5.2 -> v1.6.0 (SQL Server)

    1. dbo.AppLogs - the warnings and errors the App reports to the API, shown on
       Admin > Logs. The same definition as Tables/32_AppLogs.sql.
    2. dbo.DisplaySettings.GuestSearchEnabled (default on) - Admin > Settings >
       "Let guests use Search": when off, visitors who are not signed in cannot use
       Search.

    Safe to run any number of times: every change is guarded, so a database that
    already has it (including a fresh v1.6.0 install, whose Tables/ scripts create
    the new shape directly) is left as it is. No existing rows are changed or
    deleted, and guests can search exactly as before until an admin turns it off.

    install.ps1 runs this straight after Tables/ and then recreates every stored
    procedure (the new usp_AppLog_* ones, and usp_DisplaySettings_Get and _Update
    which now include the new column), so re-running install.ps1 is the normal way
    to upgrade. To run it on its own (you will still need those procedures):
        sqlcmd -S <server> -d <database> -E -b -I -i Upgrades/v1.6.0.sql
*/

SET NOCOUNT ON;
GO

-- 1. AppLogs table.
IF OBJECT_ID('dbo.AppLogs') IS NULL
BEGIN
    CREATE TABLE dbo.AppLogs
    (
        Id          BIGINT IDENTITY(1,1)  NOT NULL,
        CreatedAt   DATETIME2(3)          NOT NULL CONSTRAINT DF_AppLogs_CreatedAt DEFAULT (SYSUTCDATETIME()),
        Level       VARCHAR(16)           NOT NULL,
        Source      VARCHAR(50)           NOT NULL CONSTRAINT DF_AppLogs_Source DEFAULT ('App'),
        Category    NVARCHAR(200)         NULL,
        Message     NVARCHAR(4000)        NOT NULL,
        Exception   NVARCHAR(MAX)         NULL,
        CONSTRAINT PK_AppLogs PRIMARY KEY CLUSTERED (Id)
    );

    CREATE NONCLUSTERED INDEX IX_AppLogs_CreatedAt ON dbo.AppLogs (CreatedAt DESC);
    CREATE NONCLUSTERED INDEX IX_AppLogs_Level_CreatedAt ON dbo.AppLogs (Level, CreatedAt DESC);
END
GO

-- 2. DisplaySettings.GuestSearchEnabled - on by default.
IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID('dbo.DisplaySettings') AND name = 'GuestSearchEnabled')
BEGIN
    ALTER TABLE dbo.DisplaySettings ADD GuestSearchEnabled BIT NOT NULL CONSTRAINT DF_DisplaySettings_GuestSearchEnabled DEFAULT (1);
END
GO
