/*
    Table:   public.redirects
    Purpose: Backing store for MvcBB.Shared.Models.Redirect.RedirectRuleModel /
             IRedirectManagementService (the admin-managed URL redirects the
             App's redirect middleware applies).
    Notes:
      - source is the old address (a path, optionally with a query string, and
        {name} placeholders); target is the new address on this site, with the
        same {name} placeholders filled in. Both are validated by the API
        before they are stored (see RedirectRuleValidator).
      - is_permanent = TRUE answers with a 301, FALSE with a 302. is_enabled =
        FALSE keeps the rule but stops applying it.
      - hit_count / last_hit_at are reported in batches by the App
        (sp_redirect_add_hits); they are not edited by hand.
*/

CREATE TABLE IF NOT EXISTS public.redirects
(
    id              INTEGER GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    source          VARCHAR(500)    NOT NULL,
    target          VARCHAR(500)    NOT NULL,
    is_permanent    BOOLEAN         NOT NULL DEFAULT TRUE,
    is_enabled      BOOLEAN         NOT NULL DEFAULT TRUE,
    hit_count       BIGINT          NOT NULL DEFAULT 0,
    last_hit_at     TIMESTAMPTZ     NULL,
    created_at      TIMESTAMPTZ     NOT NULL DEFAULT now()
);

-- Schema changes for a database that already has an older version of this
-- table (a fresh install gets the up-to-date shape directly from
-- CREATE TABLE above, so these only ever run against an existing table):
-- none pending yet - add guarded ALTER TABLE statements here, e.g.:
--   ALTER TABLE public.redirects ADD COLUMN IF NOT EXISTS new_column ...;
