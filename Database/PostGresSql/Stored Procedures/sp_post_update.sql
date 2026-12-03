-- Matches IPostRepository.Update(Post post)

DROP PROCEDURE IF EXISTS public.sp_post_update(integer, text, boolean, varchar, integer, boolean, integer, timestamptz, varchar, integer, varchar);

CREATE PROCEDURE public.sp_post_update(
    p_id INTEGER,
    p_content TEXT,
    p_is_edited BOOLEAN,
    p_edit_reason VARCHAR(500) DEFAULT NULL,
    p_updated_by_user_id INTEGER DEFAULT NULL,
    p_is_deleted BOOLEAN DEFAULT FALSE,
    p_deleted_by_user_id INTEGER DEFAULT NULL,
    p_deleted_at TIMESTAMPTZ DEFAULT NULL,
    p_delete_reason VARCHAR(500) DEFAULT NULL,
    p_quoted_post_id INTEGER DEFAULT NULL,
    p_image_url VARCHAR(500) DEFAULT NULL
)
LANGUAGE plpgsql
AS $$
DECLARE
    v_was_deleted BOOLEAN;
    v_author_id INTEGER;
BEGIN
    -- Deleting or restoring a post moves its author's running post count
    -- (users.post_count, which excludes soft-deleted posts); an ordinary edit
    -- leaves it alone.
    SELECT is_deleted, created_by_user_id INTO v_was_deleted, v_author_id
    FROM public.posts
    WHERE id = p_id
    FOR UPDATE;

    UPDATE public.posts
    SET content = p_content,
        is_edited = p_is_edited,
        edit_reason = p_edit_reason,
        updated_at = now(),
        updated_by_user_id = p_updated_by_user_id,
        is_deleted = p_is_deleted,
        deleted_by_user_id = p_deleted_by_user_id,
        deleted_at = p_deleted_at,
        delete_reason = p_delete_reason,
        quoted_post_id = p_quoted_post_id,
        image_url = p_image_url
    WHERE id = p_id;

    IF v_author_id IS NOT NULL AND v_was_deleted <> p_is_deleted THEN
        UPDATE public.users
        SET post_count = post_count + CASE WHEN p_is_deleted THEN -1 ELSE 1 END
        WHERE id = v_author_id;
    END IF;
END;
$$;
