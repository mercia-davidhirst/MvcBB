-- Matches IUserRepository.CountThreadsByUsername(string username)
-- threads.created_by_user_id stores the author's numeric users.id, same as
-- posts (see fn_user_count_posts_by_username for the reasoning).

DROP FUNCTION IF EXISTS public.fn_user_count_threads_by_username(citext);

CREATE FUNCTION public.fn_user_count_threads_by_username(p_username CITEXT)
RETURNS INTEGER
LANGUAGE sql
STABLE
AS $$
    -- Reads the running total in users.thread_count rather than counting threads.
    SELECT COALESCE((SELECT u.thread_count FROM public.users u WHERE u.username = p_username), 0);
$$;
