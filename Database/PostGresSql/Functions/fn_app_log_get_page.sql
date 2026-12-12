-- Matches IAppLogRepository.GetPage(string? level, int page, int pageSize)
-- One page of entries, newest first; a NULL or empty level means every level.

DROP FUNCTION IF EXISTS public.fn_app_log_get_page(varchar, integer, integer);

CREATE FUNCTION public.fn_app_log_get_page(p_level VARCHAR(16), p_skip INTEGER, p_take INTEGER)
RETURNS SETOF public.app_logs
LANGUAGE sql
STABLE
AS $$
    SELECT *
    FROM public.app_logs
    WHERE COALESCE(p_level, '') = '' OR level = p_level
    ORDER BY created_at DESC, id DESC
    OFFSET p_skip LIMIT p_take;
$$;
