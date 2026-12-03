/*
    Table:   dbo.Users
    Purpose: Backing store for MvcBB.Shared.Models.User.User / IUserRepository.
    Notes:
      - Username/Email lookups in IUserRepository (GetByUsername, GetByEmail,
        ExistsWithUsername, ExistsWithEmail) are case-insensitive in the app
        (StringComparison.OrdinalIgnoreCase); this relies on the database/column
        using a case-insensitive collation (SQL Server's default CI_AS collations
        already satisfy this).
      - PostCount is the number of the member's posts that are not soft-deleted.
        It is a running total kept up to date by usp_Post_Insert, usp_Post_Update
        (when a post is deleted or restored), usp_Post_Delete and
        usp_Thread_Delete, so showing it beside every post doesn't mean
        counting the member's whole post history on every page view
        (vw_PostDetails reads it). Upgrades/v1.5.1.sql adds it to an older
        database and recounts it; re-running install.ps1 recounts it again.
      - ThreadCount is the number of discussions the member started. It is a
        running total kept up to date by usp_Thread_Insert and
        usp_Thread_Delete, so the members list's sort by threads and
        usp_User_CountThreadsByUsername read it instead of counting every
        thread of every member. Upgrades/v1.5.1.sql adds it to an older
        database and recounts it; re-running install.ps1 recounts it again.
      - Role mirrors MvcBB.Shared.Models.User.UserRole: 0 = User, 1 = Moderator,
        2 = Administrator, 3 = Deleted. A Deleted row has had Username/Email/
        PasswordHash/Signature/Bio/AvatarUrl overwritten with generic
        placeholders by UsersController's Anonymize action (via the ordinary
        usp_User_Update), not by a dedicated procedure.
      - CustomTitle is an admin-only override shown instead of the user's
        computed rank (RankCalculator.GetRank) - NULL means "use the computed
        rank", which is the default for everyone. Set via
        UsersController.SetCustomTitle, never by the user themselves.
      - MustChangePassword/LockedUntil/LastLoginIp are all admin-facing account
        controls (UsersController.RequirePasswordChange/LockUser, and Login
        writing LastLoginIp) - see IUserRepository's Add/Update for how they're
        persisted.
*/

IF OBJECT_ID('dbo.Users') IS NULL
BEGIN
    CREATE TABLE dbo.Users
    (
        Id              INT IDENTITY(1,1)  NOT NULL,
        Username        NVARCHAR(50)       NOT NULL,
        PasswordHash    NVARCHAR(256)      NOT NULL,
        Email           NVARCHAR(256)      NOT NULL,
        CreatedAt       DATETIME2(3)       NOT NULL CONSTRAINT DF_Users_CreatedAt DEFAULT (SYSUTCDATETIME()),
        LastLoginAt     DATETIME2(3)       NULL,
        Role            TINYINT            NOT NULL CONSTRAINT DF_Users_Role DEFAULT (0),
        Signature       NVARCHAR(1000)     NULL,
        Bio             NVARCHAR(2000)     NULL,
        AvatarUrl       NVARCHAR(500)      NULL,
        ShowEmail       BIT                NOT NULL CONSTRAINT DF_Users_ShowEmail DEFAULT (0),
        CustomTitle     NVARCHAR(70)       NULL,
        MustChangePassword BIT             NOT NULL CONSTRAINT DF_Users_MustChangePassword DEFAULT (0),
        LockedUntil     DATETIME2(3)       NULL,
        LastLoginIp     NVARCHAR(45)       NULL,
        AutoJumpToUnread BIT               NOT NULL CONSTRAINT DF_Users_AutoJumpToUnread DEFAULT (1),
        BirthDay        TINYINT            NULL,
        BirthMonth      TINYINT            NULL,
        BirthYear       SMALLINT           NULL,
        PostCount       INT                NOT NULL CONSTRAINT DF_Users_PostCount DEFAULT (0),
        ThreadCount     INT                NOT NULL CONSTRAINT DF_Users_ThreadCount DEFAULT (0),
        CONSTRAINT PK_Users PRIMARY KEY CLUSTERED (Id),
        CONSTRAINT UQ_Users_Username UNIQUE (Username),
        CONSTRAINT UQ_Users_Email UNIQUE (Email),
        CONSTRAINT CK_Users_Role CHECK (Role IN (0, 1, 2, 3)),
        CONSTRAINT CK_Users_Birthday CHECK ((BirthDay IS NULL AND BirthMonth IS NULL AND BirthYear IS NULL)
            OR (BirthDay BETWEEN 1 AND 31 AND BirthMonth BETWEEN 1 AND 12 AND (BirthYear IS NULL OR BirthYear BETWEEN 1900 AND 9999)))
    );
END
GO

-- Schema changes for a database that already has an older version of this
-- table (a fresh install gets the up-to-date shape directly from
-- CREATE TABLE above, so these only ever run against an existing table):
-- none pending yet - add guarded ALTER TABLE statements here, e.g.:
--   IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID('dbo.Users') AND name = 'NewColumn')
--   BEGIN
--       ALTER TABLE dbo.Users ADD NewColumn ...;
--   END
--   GO
