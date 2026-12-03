-- Matches IRedirectManagementService.AddRule(RedirectRuleModel model)
-- No parameter defaults: PostgreSQL won't accept OUT p_id after parameters
-- with defaults, so callers pass every argument (NULL for p_id).

DROP PROCEDURE IF EXISTS public.sp_redirect_insert(varchar, varchar, boolean, boolean, timestamptz);

CREATE PROCEDURE public.sp_redirect_insert(
    p_source VARCHAR(500),
    p_target VARCHAR(500),
    p_is_permanent BOOLEAN,
    p_is_enabled BOOLEAN,
    p_created_at TIMESTAMPTZ,
    OUT p_id INTEGER
)
LANGUAGE plpgsql
AS $$
BEGIN
    INSERT INTO public.redirects (source, target, is_permanent, is_enabled, created_at)
    VALUES (p_source, p_target, p_is_permanent, p_is_enabled, p_created_at)
    RETURNING id INTO p_id;
END;
$$;
