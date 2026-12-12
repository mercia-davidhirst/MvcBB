/*
    Table:   dbo.AppLogs
    Purpose: Backing store for MvcBB.Shared.Models.Logging.AppLogEntry /
             IAppLogRepository - the warnings and errors the App reports to the
             API, shown on Admin > Logs. Added in v1.6.0.
    Notes:
      - Only warnings and above are kept (Warning, Error, Critical).
      - Entries older than the retention period (30 days unless AppLog:RetentionDays
        says otherwise in the API's appsettings.json) are deleted daily by the API.
      - Admin > Logs > Clear log deletes every row.
*/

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

-- Schema changes for a database that already has an older version of this
-- table (a fresh install gets the up-to-date shape directly from
-- CREATE TABLE above, so these only ever run against an existing table):
-- none pending yet - add guarded ALTER TABLE statements here.
