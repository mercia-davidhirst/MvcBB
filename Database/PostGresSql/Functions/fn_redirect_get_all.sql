-- Matches IRedirectManagementService.GetRules()

DROP FUNCTION IF EXISTS public.fn_redirect_get_all();

CREATE FUNCTION public.fn_redirect_get_all()
RETURNS SETOF public.redirects
LANGUAGE sql
STABLE
AS $$
    SELECT * FROM public.redirects ORDER BY id;
$$;
