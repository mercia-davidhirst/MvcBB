/*
    Table:   public.app_logs
    Purpose: Backing store for MvcBB.Shared.Models.Logging.AppLogEntry /
             IAppLogRepository - the warnings and errors the App reports to the
             API, shown on Admin > Logs. Added in v1.6.0.
    Notes:
      - Only warnings and above are kept (Warning, Error, Critical).
      - Entries older than the retention period (30 days unless AppLog:RetentionDays
        says otherwise in the API's appsettings.json) are deleted daily by the API.
      - Admin > Logs > Clear log deletes every row.
*/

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

-- Schema changes for a database that already has an older version of this
-- table (a fresh install gets the up-to-date shape directly from
-- CREATE TABLE above, so these only ever run against an existing table):
-- none pending yet - add guarded ALTER TABLE statements here.
