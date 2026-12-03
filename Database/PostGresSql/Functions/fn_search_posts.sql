-- Matches IPostRepository.Search(string query, int? boardId, bool
-- includePrivateBoards, int skip, int take) - filters by content/author
-- username, an optional board (via each post's thread) and board
-- visibility, then paginates entirely in SQL. The threads/boards joins
-- exist only to filter; the returned columns match vw_post_details
-- exactly, same shape as the other fn_post_get_* functions - board id/name
-- for display come from a small batched IForumThreadRepository.GetByIds
-- call afterwards, since ForumThread already carries them denormalized.
--
-- Performance: filtering and OFFSET/LIMIT run against the base tables only.
-- vw_post_details is joined afterwards for just the p_take rows on the requested page, instead
-- of being evaluated for every matching post before paging. The posts that
-- match by content (found through the pg_trgm index ix_posts_content_trgm
-- where the text is selective enough to use it) and the posts written by a
-- matching username are found separately and combined, because a single
-- OR across posts and users cannot use that index.

DROP FUNCTION IF EXISTS public.fn_search_posts(text, integer, boolean, integer, integer);

CREATE FUNCTION public.fn_search_posts(
    p_query TEXT,
    p_board_id INTEGER,
    p_include_private_boards BOOLEAN,
    p_skip INTEGER,
    p_take INTEGER
)
RETURNS SETOF public.vw_post_details
LANGUAGE sql
STABLE
AS $$
    WITH matched AS (
        SELECT p.id
        FROM public.posts AS p
        WHERE p.content ILIKE '%' || REPLACE(REPLACE(REPLACE(p_query, '\', '\\'), '%', '\%'), '_', '\_') || '%' ESCAPE '\'
        UNION ALL
        SELECT p.id
        FROM public.posts AS p
        INNER JOIN public.users AS creator ON creator.id = p.created_by_user_id
        WHERE creator.username ILIKE '%' || REPLACE(REPLACE(REPLACE(p_query, '\', '\\'), '%', '\%'), '_', '\_') || '%' ESCAPE '\'
          AND NOT (p.content ILIKE '%' || REPLACE(REPLACE(REPLACE(p_query, '\', '\\'), '%', '\%'), '_', '\_') || '%' ESCAPE '\')
    ),
    page AS (
        SELECT p.id, p.created_at
        FROM matched
        INNER JOIN public.posts AS p ON p.id = matched.id
        INNER JOIN public.threads AS th ON th.id = p.thread_id
        INNER JOIN public.boards AS b ON b.id = th.board_id
        WHERE (p_board_id IS NULL OR b.id = p_board_id)
          AND (p_include_private_boards OR NOT b.is_private)
        ORDER BY p.created_at DESC, p.id DESC
        OFFSET p_skip
        LIMIT p_take
    )
    SELECT pd.*
    FROM page
    INNER JOIN public.vw_post_details AS pd ON pd.id = page.id
    ORDER BY page.created_at DESC, page.id DESC;
$$;
