-- Matches IRedirectManagementService.DeleteRule(int id)

DROP PROCEDURE IF EXISTS public.sp_redirect_delete(integer);

CREATE PROCEDURE public.sp_redirect_delete(p_id INTEGER)
LANGUAGE plpgsql
AS $$
BEGIN
    DELETE FROM public.redirects WHERE id = p_id;
END;
$$;
