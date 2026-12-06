/*
    Upgrade: MvcBB v1.5.1 -> v1.5.2 (PostgreSQL)

    Adds display_settings.behind_cloudflare (default off), set on Admin >
    Settings: when on, the site reads each visitor's IP address from the
    CF-Connecting-IP header instead of the connection's address. Safe to run
    any number of times: the column is only added when it is missing, so a
    fresh v1.5.2 install (whose Tables/ script creates it) is left as it is.
    No existing rows are changed or deleted.

    install.ps1 runs this straight after Tables/ and then recreates every
    function and procedure (sp_display_settings_update now takes the new
    column), so re-running install.ps1 is the normal way to upgrade. To run it
    on its own (you will still need that procedure):
        psql -h <host> -U <user> -d <database> -v ON_ERROR_STOP=1 -f Upgrades/v1.5.2.sql
*/

ALTER TABLE public.display_settings ADD COLUMN IF NOT EXISTS behind_cloudflare BOOLEAN NOT NULL DEFAULT FALSE;
