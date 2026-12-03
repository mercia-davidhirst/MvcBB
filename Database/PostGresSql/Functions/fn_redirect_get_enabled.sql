-- Matches IRedirectManagementService.GetActiveRules()

DROP FUNCTION IF EXISTS public.fn_redirect_get_enabled();

CREATE FUNCTION public.fn_redirect_get_enabled()
RETURNS SETOF public.redirects
LANGUAGE sql
STABLE
AS $$
    SELECT * FROM public.redirects WHERE is_enabled ORDER BY id;
$$;
