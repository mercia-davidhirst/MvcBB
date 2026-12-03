/*
    Upgrade: MvcBB v1.4.5 -> v1.5.0 (PostgreSQL)

    Adds the admin-managed URL redirects (Admin > Redirects). Safe to run any
    number of times: every change is guarded, so a database that already has
    it (including a fresh v1.5.0 install, whose Tables/ scripts create the new
    shape directly) is left as it is. No existing rows are changed or deleted.

    install.ps1 runs this straight after Tables/ and then recreates every
    function and procedure, including the new fn_redirect_* and sp_redirect_*
    ones, so re-running install.ps1 is the normal way to upgrade. To run it on
    its own (you will still need those functions and procedures):
        psql -h <host> -U <user> -d <database> -v ON_ERROR_STOP=1 -f Upgrades/v1.5.0.sql

    1. redirects - one row per redirect rule. The same definition as
       Tables/31_redirects.sql. Starts empty: no redirects are seeded.
*/

-- 1. redirects table.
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
