/*
    Table:   dbo.DisplaySettings
    Purpose: Backing store for MvcBB.Shared.Models.Settings.DisplaySettings /
             IDisplaySettingsRepository. A single configuration row (Id is
             always 1, enforced by the CHECK constraint) - there's exactly
             one row, seeded once by Seed Data/17_DisplaySettings.sql, and
             only ever UPDATEd (see usp_DisplaySettings_Update), never
             inserted or deleted at runtime.
*/

IF OBJECT_ID('dbo.DisplaySettings') IS NULL
BEGIN
    CREATE TABLE dbo.DisplaySettings
    (
        Id                  INT            NOT NULL CONSTRAINT CK_DisplaySettings_SingletonId CHECK (Id = 1),
        ThreadsPerPage      INT            NOT NULL,
        SiteTitle           NVARCHAR(100)  NOT NULL,
        WelcomeMessage      NVARCHAR(500)  NOT NULL,
        SiteName            NVARCHAR(50)   NOT NULL,
        LogoPath            NVARCHAR(500)  NULL,
        FooterDisclaimer    NVARCHAR(500)  NULL,
        RegistrationEnabled BIT            NOT NULL,
        DateFormat          NVARCHAR(20)   NOT NULL CONSTRAINT DF_DisplaySettings_DateFormat DEFAULT ('dd/MM/yyyy'),
        TimeFormat          NVARCHAR(20)   NOT NULL CONSTRAINT DF_DisplaySettings_TimeFormat DEFAULT ('HH:mm'),
        -- Forum display time zone (IANA id, e.g. 'Europe/London'); blank =
        -- the web server's local time zone. Added in v1.1.0.
        TimeZoneId          NVARCHAR(100)  NOT NULL CONSTRAINT DF_DisplaySettings_TimeZoneId DEFAULT (N''),
        -- Host sending limits (Admin > Settings); 0 = use the API's
        -- AdminEmail:MaxPerHour / MaxPerDay. Added in v1.3.0.
        MaxEmailsPerHour    INT            NOT NULL CONSTRAINT DF_DisplaySettings_MaxEmailsPerHour DEFAULT (0),
        MaxEmailsPerDay     INT            NOT NULL CONSTRAINT DF_DisplaySettings_MaxEmailsPerDay DEFAULT (0),
        -- Posts shown per page of a discussion. Added in v1.4.0.
        PostsPerPage        INT            NOT NULL CONSTRAINT DF_DisplaySettings_PostsPerPage DEFAULT (20),
        -- Home page "Who's online" card and how many minutes count as
        -- online. Added in v1.4.1.
        ShowWhosOnline      BIT            NOT NULL CONSTRAINT DF_DisplaySettings_ShowWhosOnline DEFAULT (1),
        OnlineWindowMinutes INT            NOT NULL CONSTRAINT DF_DisplaySettings_OnlineWindowMinutes DEFAULT (15),
        -- Whether the site is behind Cloudflare's proxy (visitor IPs are read
        -- from CF-Connecting-IP). Added in v1.5.2.
        BehindCloudflare    BIT            NOT NULL CONSTRAINT DF_DisplaySettings_BehindCloudflare DEFAULT (0),
        -- Whether visitors who are not signed in may use Search (on by default).
        -- Added in v1.6.0.
        GuestSearchEnabled  BIT            NOT NULL CONSTRAINT DF_DisplaySettings_GuestSearchEnabled DEFAULT (1),
        CONSTRAINT PK_DisplaySettings PRIMARY KEY CLUSTERED (Id)
    );
END
GO

-- Schema changes for a database that already has an older version of this
-- table (a fresh install gets the up-to-date shape directly from
-- CREATE TABLE above, so these only ever run against an existing table):
IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID('dbo.DisplaySettings') AND name = 'DateFormat')
BEGIN
    ALTER TABLE dbo.DisplaySettings ADD DateFormat NVARCHAR(20) NOT NULL CONSTRAINT DF_DisplaySettings_DateFormat DEFAULT ('dd/MM/yyyy');
END
GO

IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID('dbo.DisplaySettings') AND name = 'TimeFormat')
BEGIN
    ALTER TABLE dbo.DisplaySettings ADD TimeFormat NVARCHAR(20) NOT NULL CONSTRAINT DF_DisplaySettings_TimeFormat DEFAULT ('HH:mm');
END
GO

-- v1.1.0 (TimeZoneId) and v1.3.0 (MaxEmailsPerHour/MaxEmailsPerDay) are
-- applied by Upgrades/v1.1.0.sql and v1.3.0.sql, which install.ps1 runs
-- straight after Tables/.
