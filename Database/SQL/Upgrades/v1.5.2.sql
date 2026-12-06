/*
    Upgrade: MvcBB v1.5.1 -> v1.5.2 (SQL Server)

    Adds dbo.DisplaySettings.BehindCloudflare (default off), set on Admin >
    Settings: when on, the site reads each visitor's IP address from the
    CF-Connecting-IP header instead of the connection's address. Safe to run
    any number of times: the column is only added when it is missing, so a
    fresh v1.5.2 install (whose Tables/ script creates it) is left as it is.
    No existing rows are changed or deleted.

    install.ps1 runs this straight after Tables/ and then recreates every
    stored procedure (usp_DisplaySettings_Get and _Update now include the new
    column), so re-running install.ps1 is the normal way to upgrade. To run it
    on its own (you will still need those two procedures):
        sqlcmd -S <server> -d <database> -E -b -I -i Upgrades/v1.5.2.sql
*/

SET NOCOUNT ON;
GO

IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID('dbo.DisplaySettings') AND name = 'BehindCloudflare')
BEGIN
    ALTER TABLE dbo.DisplaySettings ADD BehindCloudflare BIT NOT NULL CONSTRAINT DF_DisplaySettings_BehindCloudflare DEFAULT (0);
END
GO
