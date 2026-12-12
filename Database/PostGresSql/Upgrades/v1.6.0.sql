/*
    Upgrade: MvcBB v1.5.2 -> v1.6.0 (PostgreSQL)

    1. public.app_logs - the warnings and errors the App reports to the API, shown
       on Admin > Logs. The same definition as Tables/32_app_logs.sql.
    2. public.display_settings.guest_search_enabled (default on) - Admin >
       Settings > "Let guests use Search": when off, visitors who are not signed in
       cannot use Search.

    Safe to run any number of times: every change is guarded, so a database that
    already has it (including a fresh v1.6.0 install, whose Tables/ scripts create
    the new shape directly) is left as it is. No existing rows are changed or
    deleted, and guests can search exactly as before until an admin turns it off.

    install.ps1 runs this straight after Tables/ and then recreates every function
    and procedure (the new fn_app_log_* functions and sp_app_log_insert, and
    sp_display_settings_update which now takes the new column), so re-running
    install.ps1 is the normal way to upgrade. To run it on its own (you will still
    need those functions and procedures):
        psql -h <host> -U <user> -d <database> -v ON_ERROR_STOP=1 -f Upgrades/v1.6.0.sql
*/

-- 1. app_logs table.
CREATE TABLE IF NOT EXISTS public.app_logs
(
    id          BIGINT GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    created_at  TIMESTAMPTZ     NOT NULL DEFAULT now(),
    level       VARCHAR(16)     NOT NULL,
    source      VARCHAR(50)     NOT NULL DEFAULT 'App',
    category    VARCHAR(200)    NULL,
    message     VARCHAR(4000)   NOT NULL,
    exception   TEXT            NULL
);

CREATE INDEX IF NOT EXISTS ix_app_logs_created_at ON public.app_logs (created_at DESC);
CREATE INDEX IF NOT EXISTS ix_app_logs_level_created_at ON public.app_logs (level, created_at DESC);

-- 2. display_settings.guest_search_enabled - on by default.
ALTER TABLE public.display_settings ADD COLUMN IF NOT EXISTS guest_search_enabled BOOLEAN NOT NULL DEFAULT TRUE;
