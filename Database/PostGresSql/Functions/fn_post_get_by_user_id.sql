-- Matches IPostRepository.GetByUserId(int userId, int take, bool
-- includePrivateBoards, bool includeInactiveBoards) - a member's profile
-- page needs only their few most recent posts, so this filters, sorts and
-- limits entirely in SQL instead of the caller loading every post in the
-- table first (see fn_post_get_all). The threads/boards join applies the
-- same board rules as the rest of the site: guests never get posts from
-- private boards, and only administrators get posts from inactive boards.

DROP FUNCTION IF EXISTS public.fn_post_get_by_user_id(integer, integer);
DROP FUNCTION IF EXISTS public.fn_post_get_by_user_id(integer, integer, boolean, boolean);

CREATE FUNCTION public.fn_post_get_by_user_id(
    p_user_id INTEGER,
    p_take INTEGER,
    p_include_private_boards BOOLEAN,
    p_include_inactive_boards BOOLEAN
)
RETURNS SETOF public.vw_post_details
LANGUAGE sql
STABLE
AS $$
    -- Performance: the newest p_take post ids are found on the base tables
    -- (ix_posts_created_by_user_id_created_at), and vw_post_details is joined
    -- afterwards for just those rows, instead of being built for every post
    -- the member ever made before sorting.
    WITH page AS (
        SELECT p.id, p.created_at
        FROM public.posts AS p
        INNER JOIN public.threads AS th ON th.id = p.thread_id
        INNER JOIN public.boards AS b ON b.id = th.board_id
        WHERE p.created_by_user_id = p_user_id
          AND p.is_deleted = FALSE
          AND (p_include_private_boards OR NOT b.is_private)
          AND (p_include_inactive_boards OR b.is_active)
        ORDER BY p.created_at DESC, p.id DESC
        LIMIT p_take
    )
    SELECT pd.*
    FROM page
    INNER JOIN public.vw_post_details AS pd ON pd.id = page.id
    ORDER BY page.created_at DESC, page.id DESC;
$$;
