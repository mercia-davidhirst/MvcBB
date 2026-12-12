-- Matches IAppLogRepository.GetPage(string? level, int page, int pageSize)
-- How many entries match; a NULL or empty level means every level.

DROP FUNCTION IF EXISTS public.fn_app_log_count(varchar);

CREATE FUNCTION public.fn_app_log_count(p_level VARCHAR(16))
RETURNS INTEGER
LANGUAGE sql
STABLE
AS $$
    SELECT COUNT(*)::INTEGER
    FROM public.app_logs
    WHERE COALESCE(p_level, '') = '' OR level = p_level;
$$;
