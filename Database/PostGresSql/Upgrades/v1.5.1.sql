/*
    Upgrade: MvcBB v1.5.0 -> v1.5.1 (PostgreSQL)

    Adds users.post_count and users.thread_count, running totals of each member's
    posts (those not soft-deleted) and discussions started, so a page of a
    discussion no longer counts every author's whole post history to show
    "Posts: n" beside each post, and the members list can sort by either
    without counting. It also recounts the totals stored on discussions and
    boards (steps 5 and 6). Safe to run any
    number of times: the column is only added when it is missing, and the
    recount only changes rows whose stored total is wrong (none, once the
    procedures below keep it up to date). No posts are changed or deleted.

    install.ps1 runs this straight after Tables/ and then recreates every view,
    function and procedure, including the ones that now keep the total up to
    date (sp_post_insert, sp_post_update, sp_post_delete, sp_thread_insert,
    sp_thread_delete),
    so re-running install.ps1 is the normal way to upgrade. To run it on its
    own (you will still need those procedures and public.vw_post_details):
        psql -h <host> -U <user> -d <database> -v ON_ERROR_STOP=1 -f Upgrades/v1.5.1.sql

    Anything that adds, deletes or restores posts without going through those
    procedures (a data import, say) leaves the totals out of date. Re-running
    this script, or install.ps1, recounts them.

    1. users.post_count - the same definition as Tables/01_users.sql.
    2. Recount from posts. Skipped on a fresh install, where posts (04_) doesn't
       exist yet and there are no posts to count anyway.
    3. users.thread_count - likewise, the number of discussions a member
       started (kept up to date by sp_thread_insert and sp_thread_delete).
    4. Recount from threads.
    5. Recount of each discussion's stored totals (threads.post_count counts
       every post in the discussion, the opening post included, so a new
       discussion has 1 post and 0 replies; participant_count; last_post_at
       and last_post_by_user_id). Databases loaded by a bulk import often have
       these wrong or empty. Discussions with no posts get a post count and participant count of 0.
    6. Recount of each board's thread_count, post_count and last post.

    The posts indexes added in this release (ix_posts_created_by_user_id_created_at,
    ix_posts_thread_id_created_at_id and the pg_trgm index ix_posts_content_trgm)
    are created by Tables/04_posts.sql, and the pg_trgm extension by
    Tables/00_extensions.sql.
*/

-- 1. post_count column.
ALTER TABLE public.users ADD COLUMN IF NOT EXISTS post_count INTEGER NOT NULL DEFAULT 0;

-- 2. Recount. Only rows whose total is wrong are written, so re-running this
--    on an up-to-date database changes nothing.
DO $$
BEGIN
    IF to_regclass('public.posts') IS NOT NULL THEN
        UPDATE public.users AS u
        SET post_count = c.total
        FROM (
            SELECT u2.id, COUNT(p.id)::INTEGER AS total
            FROM public.users AS u2
            LEFT JOIN public.posts AS p ON p.created_by_user_id = u2.id AND p.is_deleted = FALSE
            GROUP BY u2.id
        ) AS c
        WHERE c.id = u.id
          AND u.post_count <> c.total;
    END IF;
END
$$;

-- 3. thread_count column.
ALTER TABLE public.users ADD COLUMN IF NOT EXISTS thread_count INTEGER NOT NULL DEFAULT 0;

-- 4. Recount each member's discussions started. Only rows whose total is
--    wrong are written. Skipped on a fresh install, where threads doesn't
--    exist yet.
DO $$
BEGIN
    IF to_regclass('public.threads') IS NOT NULL THEN
        UPDATE public.users AS u
        SET thread_count = c.total
        FROM (
            SELECT u2.id, COUNT(t.id)::INTEGER AS total
            FROM public.users AS u2
            LEFT JOIN public.threads AS t ON t.created_by_user_id = u2.id
            GROUP BY u2.id
        ) AS c
        WHERE c.id = u.id
          AND u.thread_count <> c.total;
    END IF;
END
$$;

-- 5. Recount each discussion's stored totals from its posts: threads.post_count
--    is every post in the thread, the opening post included (a new discussion
--    has 1 post and 0 replies), participant_count the number of different
--    members who posted in it, and last_post_at / last_post_by_user_id its
--    newest post. A discussion with no posts at all gets a post count and
--    participant count of 0 (its last-post time and author are left as they
--    were). Only rows that are wrong are written.
DO $$
BEGIN
    IF to_regclass('public.posts') IS NOT NULL AND to_regclass('public.threads') IS NOT NULL THEN
        UPDATE public.threads AS t
        SET post_count = c.total,
            participant_count = c.participants,
            last_post_at = c.last_at,
            last_post_by_user_id = c.last_by
        FROM (
            SELECT p.thread_id,
                   COUNT(*)::INTEGER AS total,
                   COUNT(DISTINCT p.created_by_user_id)::INTEGER AS participants,
                   MAX(p.created_at) AS last_at,
                   (ARRAY_AGG(p.created_by_user_id ORDER BY p.created_at DESC, p.id DESC))[1] AS last_by
            FROM public.posts AS p
            GROUP BY p.thread_id
        ) AS c
        WHERE c.thread_id = t.id
          AND (t.post_count <> c.total
               OR t.participant_count <> c.participants
               OR t.last_post_at IS DISTINCT FROM c.last_at
               OR t.last_post_by_user_id IS DISTINCT FROM c.last_by);

        UPDATE public.threads AS t
        SET post_count = 0,
            participant_count = 0
        WHERE NOT EXISTS (SELECT 1 FROM public.posts AS p WHERE p.thread_id = t.id)
          AND (t.post_count <> 0 OR t.participant_count <> 0);
    END IF;
END
$$;

-- 6. Recount each board's stored totals: its discussions, the posts in them
--    (the sum of its discussions' post_count), and its newest post. Boards
--    with no posts keep their last-post values. Only rows that are wrong are
--    written.
DO $$
BEGIN
    IF to_regclass('public.threads') IS NOT NULL AND to_regclass('public.boards') IS NOT NULL THEN
        UPDATE public.boards AS b
        SET thread_count = c.threads,
            post_count = c.posts
        FROM (
            SELECT b2.id,
                   COUNT(t.id)::INTEGER AS threads,
                   COALESCE(SUM(t.post_count), 0)::INTEGER AS posts
            FROM public.boards AS b2
            LEFT JOIN public.threads AS t ON t.board_id = b2.id
            GROUP BY b2.id
        ) AS c
        WHERE c.id = b.id
          AND (b.thread_count <> c.threads OR b.post_count <> c.posts);

        UPDATE public.boards AS b
        SET last_post_at = c.last_at,
            last_post_by_user_id = c.last_by
        FROM (
            SELECT DISTINCT ON (t.board_id) t.board_id, t.last_post_at AS last_at, t.last_post_by_user_id AS last_by
            FROM public.threads AS t
            WHERE t.last_post_at IS NOT NULL
            ORDER BY t.board_id, t.last_post_at DESC, t.id DESC
        ) AS c
        WHERE c.board_id = b.id
          AND (b.last_post_at IS DISTINCT FROM c.last_at
               OR b.last_post_by_user_id IS DISTINCT FROM c.last_by);
    END IF;
END
$$;
