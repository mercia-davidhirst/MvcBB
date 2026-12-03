-- Matches IRedirectManagementService.SetEnabled(int id, bool isEnabled)

DROP PROCEDURE IF EXISTS public.sp_redirect_set_enabled(integer, boolean);

CREATE PROCEDURE public.sp_redirect_set_enabled(p_id INTEGER, p_is_enabled BOOLEAN)
LANGUAGE plpgsql
AS $$
BEGIN
    UPDATE public.redirects SET is_enabled = p_is_enabled WHERE id = p_id;
END;
$$;
