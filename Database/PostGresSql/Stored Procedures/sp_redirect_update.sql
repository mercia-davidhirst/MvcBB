-- Matches IRedirectManagementService.UpdateRule(int id, RedirectRuleModel model)
-- The hit count and last hit are left alone.

DROP PROCEDURE IF EXISTS public.sp_redirect_update(integer, varchar, varchar, boolean, boolean);

CREATE PROCEDURE public.sp_redirect_update(
    p_id INTEGER,
    p_source VARCHAR(500),
    p_target VARCHAR(500),
    p_is_permanent BOOLEAN,
    p_is_enabled BOOLEAN
)
LANGUAGE plpgsql
AS $$
BEGIN
    UPDATE public.redirects
    SET source = p_source,
        target = p_target,
        is_permanent = p_is_permanent,
        is_enabled = p_is_enabled
    WHERE id = p_id;
END;
$$;
