-- Matches IAppLogRepository.Add(AppLogEntry entry)

DROP PROCEDURE IF EXISTS public.sp_app_log_insert(timestamptz, varchar, varchar, varchar, varchar, text);

CREATE PROCEDURE public.sp_app_log_insert(
    p_created_at TIMESTAMPTZ,
    p_level VARCHAR(16),
    p_source VARCHAR(50),
    p_category VARCHAR(200),
    p_message VARCHAR(4000),
    p_exception TEXT
)
LANGUAGE sql
AS $$
    INSERT INTO public.app_logs (created_at, level, source, category, message, exception)
    VALUES (COALESCE(p_created_at, now()), p_level, COALESCE(p_source, 'App'), p_category, p_message, p_exception);
$$;
