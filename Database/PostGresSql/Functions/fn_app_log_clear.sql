-- Matches IAppLogRepository.Clear()
-- Deletes every entry; returns how many went.

DROP FUNCTION IF EXISTS public.fn_app_log_clear();

CREATE FUNCTION public.fn_app_log_clear()
RETURNS INTEGER
LANGUAGE plpgsql
AS $$
DECLARE
    v_deleted INTEGER;
BEGIN
    DELETE FROM public.app_logs;
    GET DIAGNOSTICS v_deleted = ROW_COUNT;
    RETURN v_deleted;
END;
$$;
