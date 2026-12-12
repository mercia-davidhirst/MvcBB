-- Matches IAppLogRepository.Prune(DateTime olderThan)
-- Deletes entries older than the cutoff; returns how many went.

DROP FUNCTION IF EXISTS public.fn_app_log_prune(timestamptz);

CREATE FUNCTION public.fn_app_log_prune(p_older_than TIMESTAMPTZ)
RETURNS INTEGER
LANGUAGE plpgsql
AS $$
DECLARE
    v_deleted INTEGER;
BEGIN
    DELETE FROM public.app_logs
    WHERE created_at < p_older_than;
    GET DIAGNOSTICS v_deleted = ROW_COUNT;
    RETURN v_deleted;
END;
$$;
