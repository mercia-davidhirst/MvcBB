/*
    Table:   public.users
    Purpose: Backing store for MvcBB.Shared.Models.User.User / IUserRepository.
    Notes:
      - username/email are CITEXT so equality and the unique constraints are
        case-insensitive (see 00_extensions.sql), matching GetByUsername,
        GetByEmail, ExistsWithUsername and ExistsWithEmail in IUserRepository.
      - post_count is the number of the member's posts that are not
        soft-deleted. It is a running total kept up to date by sp_post_insert,
        sp_post_update (when a post is deleted or restored), sp_post_delete and
        sp_thread_delete, so showing it beside every post doesn't mean counting
        the member's whole post history on every page view (vw_post_details
        reads it). Upgrades/v1.5.1.sql adds it to an older database and
        recounts it; re-running install.ps1 recounts it again.
      - thread_count is the number of discussions the member started. It is a
        running total kept up to date by sp_thread_insert and sp_thread_delete,
        so the members list's sort by threads and
        fn_user_count_threads_by_username read it instead of counting every
        thread of every member. Upgrades/v1.5.1.sql adds it to an older
        database and recounts it; re-running install.ps1 recounts it again.
      - role mirrors MvcBB.Shared.Models.User.UserRole: 0 = User,
        1 = Moderator, 2 = Administrator, 3 = Deleted. A Deleted row has had
        username/email/password_hash/signature/bio/avatar_url overwritten with
        generic placeholders by UsersController's Anonymize action (via the
        ordinary sp_user_update), not by a dedicated procedure.
      - custom_title is an admin-only override shown instead of the user's
        computed rank (RankCalculator.GetRank) - NULL means "use the computed
        rank", which is the default for everyone. Set via
        UsersController.SetCustomTitle, never by the user themselves.
*/

CREATE TABLE IF NOT EXISTS public.users
(
    id              INTEGER GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    username        CITEXT          NOT NULL,
    password_hash   VARCHAR(256)    NOT NULL,
    email           CITEXT          NOT NULL,
    created_at      TIMESTAMPTZ     NOT NULL DEFAULT now(),
    last_login_at   TIMESTAMPTZ     NULL,
    role            SMALLINT        NOT NULL DEFAULT 0,
    signature       VARCHAR(1000)   NULL,
    bio             VARCHAR(2000)   NULL,
    avatar_url      VARCHAR(500)    NULL,
    show_email      BOOLEAN         NOT NULL DEFAULT FALSE,
    custom_title    VARCHAR(70)     NULL,
    must_change_password BOOLEAN    NOT NULL DEFAULT FALSE,
    locked_until    TIMESTAMPTZ     NULL,
    last_login_ip   VARCHAR(45)     NULL,
    auto_jump_to_unread BOOLEAN     NOT NULL DEFAULT TRUE,
    birth_day       SMALLINT        NULL,
    birth_month     SMALLINT        NULL,
    birth_year      SMALLINT        NULL,
    post_count      INTEGER         NOT NULL DEFAULT 0,
    thread_count    INTEGER         NOT NULL DEFAULT 0,
    CONSTRAINT uq_users_username UNIQUE (username),
    CONSTRAINT uq_users_email UNIQUE (email),
    CONSTRAINT ck_users_role CHECK (role IN (0, 1, 2, 3)),
    CONSTRAINT ck_users_birthday CHECK ((birth_day IS NULL AND birth_month IS NULL AND birth_year IS NULL)
        OR (birth_day BETWEEN 1 AND 31 AND birth_month BETWEEN 1 AND 12 AND (birth_year IS NULL OR birth_year BETWEEN 1900 AND 9999)))
);

-- Schema changes for a database that already has an older version of this
-- table (a fresh install gets the up-to-date shape directly from
-- CREATE TABLE above, so these only ever run against an existing table):
-- none pending yet - add guarded ALTER TABLE statements here, e.g.:
--   ALTER TABLE public.users ADD COLUMN IF NOT EXISTS new_column ...;
