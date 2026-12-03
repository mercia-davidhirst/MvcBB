-- Matches IRedirectManagementService.RecordHits(IEnumerable<RedirectHitModel> hits)
-- (called once per rule). Adds to the hit count and moves the last hit
-- forward, never back.

DROP PROCEDURE IF EXISTS public.sp_redirect_add_hits(integer, bigint, timestamptz);

CREATE PROCEDURE public.sp_redirect_add_hits(p_id INTEGER, p_count BIGINT, p_last_hit_at TIMESTAMPTZ)
LANGUAGE plpgsql
AS $$
BEGIN
    UPDATE public.redirects
    SET hit_count = hit_count + p_count,
        last_hit_at = GREATEST(COALESCE(last_hit_at, p_last_hit_at), p_last_hit_at)
    WHERE id = p_id;
END;
$$;
