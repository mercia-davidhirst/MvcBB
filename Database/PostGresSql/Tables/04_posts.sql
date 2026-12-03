/*
    Table:   public.posts
    Purpose: Backing store for MvcBB.Shared.Models.Post.Post / IPostRepository.
    Notes:
      - content is TEXT (Postgres has no practical length cap on varchar
        anyway); the model's 10000-character limit is enforced with a CHECK
        constraint instead.
      - thread_title, created_by_username, updated_by_username,
        deleted_by_username, user_avatar, user_signature, user_post_count,
        user_joined_at and user_role on the Post model are all join/aggregate
        -derived presentation fields, not stored columns here - see
        public.vw_post_details, which reconstructs them.
      - quoted_post_id is a self-reference; ON DELETE/UPDATE is left as the
        default (NO ACTION) to avoid multiple cascade paths back into
        public.posts.
      - image_url is an optional relative path (e.g. "/images/posts/{guid}.png")
        to an attached image, matching users.avatar_url's sizing convention.
*/

CREATE TABLE IF NOT EXISTS public.posts
(
    id                      INTEGER GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    content                 TEXT            NOT NULL,
    thread_id               INTEGER         NOT NULL REFERENCES public.threads (id),
    created_by_user_id      INTEGER         NOT NULL REFERENCES public.users (id),
    created_at              TIMESTAMPTZ     NOT NULL DEFAULT now(),
    is_edited               BOOLEAN         NOT NULL DEFAULT FALSE,
    edit_reason             VARCHAR(500)    NULL,
    updated_at               TIMESTAMPTZ    NULL,
    updated_by_user_id      INTEGER         NULL REFERENCES public.users (id),
    is_deleted               BOOLEAN        NOT NULL DEFAULT FALSE,
    deleted_by_user_id      INTEGER         NULL REFERENCES public.users (id),
    deleted_at               TIMESTAMPTZ    NULL,
    delete_reason           VARCHAR(500)    NULL,
    quoted_post_id          INTEGER         NULL REFERENCES public.posts (id),
    image_url               VARCHAR(500)    NULL,
    like_count              INTEGER         NOT NULL DEFAULT 0,
    is_imported_data        BOOLEAN         NOT NULL DEFAULT FALSE,
    CONSTRAINT ck_posts_content_length CHECK (char_length(content) <= 10000)
);

-- (thread_id, created_at, id) is the order a discussion is read in
-- (fn_post_get_thread_page, fn_post_get_thread_location), so a page deep into
-- a very long discussion is found without sorting the whole thread. It
-- replaces the older (thread_id, created_at) index, which it fully covers.
CREATE INDEX IF NOT EXISTS ix_posts_thread_id_created_at_id ON public.posts (thread_id, created_at, id);
DROP INDEX IF EXISTS public.ix_posts_thread_id_created_at;
CREATE INDEX IF NOT EXISTS ix_posts_created_by_user_id ON public.posts (created_by_user_id) INCLUDE (is_deleted);
-- Supports fn_post_get_by_user_id (a member's most recent posts for their
-- profile page): the newest rows are read straight off this index instead of
-- every post the member ever made.
CREATE INDEX IF NOT EXISTS ix_posts_created_by_user_id_created_at ON public.posts (created_by_user_id, created_at DESC) INCLUDE (is_deleted, thread_id);
-- Supports fn_search_posts / fn_search_posts_count: lets a search for
-- text inside posts (ILIKE '%text%') find the matching posts without reading
-- every post. Uses the pg_trgm extension (00_extensions.sql). Searches under
-- three characters, or for text that most posts contain, still scan.
CREATE INDEX IF NOT EXISTS ix_posts_content_trgm ON public.posts USING gin (content gin_trgm_ops);
-- Supports IPostRepository.HasPostInThread, used to decide whether a new
-- post makes its author a new distinct participant on the thread.
CREATE INDEX IF NOT EXISTS ix_posts_thread_id_created_by_user_id ON public.posts (thread_id, created_by_user_id);

-- Schema changes for a database that already has an older version of this
-- table (a fresh install gets the up-to-date shape directly from
-- CREATE TABLE above, so these only ever run against an existing table):
ALTER TABLE public.posts ADD COLUMN IF NOT EXISTS like_count INTEGER NOT NULL DEFAULT 0;
ALTER TABLE public.posts ADD COLUMN IF NOT EXISTS is_imported_data BOOLEAN NOT NULL DEFAULT FALSE;

-- One-time backfill from the data this column replaces - matches what
-- fn_post_like_get_count used to compute with COUNT(*) on every read. Cheap
-- to run again on an already-backfilled database (every row already matches).
-- Skipped on a fresh install, where post_likes (16_) doesn't exist yet and
-- there are no posts to backfill anyway.
DO $$
BEGIN
    IF to_regclass('public.post_likes') IS NOT NULL THEN
        UPDATE public.posts AS p
        SET like_count = (SELECT COUNT(*) FROM public.post_likes AS pl WHERE pl.post_id = p.id);
    END IF;
END
$$;
