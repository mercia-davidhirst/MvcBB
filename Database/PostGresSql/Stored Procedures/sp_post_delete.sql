-- Matches IPostRepository.Remove(Post post)

DROP PROCEDURE IF EXISTS public.sp_post_delete(integer);

CREATE PROCEDURE public.sp_post_delete(p_id INTEGER)
LANGUAGE plpgsql
AS $$
BEGIN
    -- Removing a post that still counts takes one off its author's running
    -- post count (users.post_count); a soft-deleted post was already taken off.
    UPDATE public.users
    SET post_count = post_count - 1
    WHERE id = (SELECT created_by_user_id FROM public.posts WHERE id = p_id AND NOT is_deleted);

    DELETE FROM public.posts WHERE id = p_id;
END;
$$;
