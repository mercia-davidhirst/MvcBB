/*
    Upgrade: MvcBB v1.5.0 -> v1.5.1 (SQL Server)

    Adds Users.PostCount and Users.ThreadCount, running totals of each member's
    posts (those not soft-deleted) and discussions started, so a page of a
    discussion no longer counts every author's whole post history to show
    "Posts: n" beside each post, and the members list can sort by either
    without counting. It also recounts the totals stored on discussions and
    boards (steps 5 and 6). Safe to run any number of times: the column is only added when it is missing, and the
    recount only changes rows whose stored total is wrong (none, once the
    procedures below keep it up to date). No posts are changed or deleted.

    install.ps1 runs this straight after Tables/ and then recreates every view
    and stored procedure, including the ones that now keep the total up to
    date (usp_Post_Insert, usp_Post_Update, usp_Post_Delete, usp_Thread_Insert,
    usp_Thread_Delete),
    so re-running install.ps1 is the normal way to upgrade. To run it on its own
    (you will still need those procedures and dbo.vw_PostDetails):
        sqlcmd -S <server> -d <database> -E -b -I -i Upgrades/v1.5.1.sql

    Anything that adds, deletes or restores posts without going through those
    procedures (a data import, say) leaves the totals out of date. Re-running
    this script, or install.ps1, recounts them.

    1. dbo.Users.PostCount - the same definition as Tables/01_Users.sql.
    2. Recount from dbo.Posts.
    3. dbo.Users.ThreadCount - likewise, the number of discussions a member
       started (kept up to date by usp_Thread_Insert and usp_Thread_Delete).
    4. Recount from dbo.Threads.
    5. Recount of each discussion's stored totals (Threads.PostCount counts
       every post in the discussion, the opening post included, so a new
       discussion has 1 post and 0 replies; ParticipantCount; LastPostAt and
       LastPostByUserId). Databases loaded by a bulk import often have
       these wrong or empty. Discussions with no posts get a post count and participant count of 0.
    6. Recount of each board's ThreadCount, PostCount and last post.

    The Posts indexes added in this release (IX_Posts_CreatedByUserId_CreatedAt)
    are created by Tables/04_Posts.sql.
*/

SET NOCOUNT ON;
GO

-- 1. PostCount column.
IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID('dbo.Users') AND name = 'PostCount')
BEGIN
    ALTER TABLE dbo.Users ADD PostCount INT NOT NULL CONSTRAINT DF_Users_PostCount DEFAULT (0);
END
GO

-- 2. Recount. Run via EXEC() so the reference to the column added above is
--    resolved at execution time, not batch-parse time. Only rows whose total
--    is wrong are written, so re-running this on an up-to-date database
--    changes nothing.
EXEC(N'
    UPDATE u
    SET u.PostCount = c.Total
    FROM dbo.Users AS u
    CROSS APPLY (
        SELECT COUNT(*) AS Total
        FROM dbo.Posts AS p
        WHERE p.CreatedByUserId = u.Id
          AND p.IsDeleted = 0
    ) AS c
    WHERE u.PostCount <> c.Total;
');
GO

-- 3. ThreadCount column.
IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID('dbo.Users') AND name = 'ThreadCount')
BEGIN
    ALTER TABLE dbo.Users ADD ThreadCount INT NOT NULL CONSTRAINT DF_Users_ThreadCount DEFAULT (0);
END
GO

-- 4. Recount each member's discussions started. Run via EXEC() for the same
--    reason as step 2. Only rows whose total is wrong are written.
EXEC(N'
    UPDATE u
    SET u.ThreadCount = c.Total
    FROM dbo.Users AS u
    CROSS APPLY (
        SELECT COUNT(*) AS Total
        FROM dbo.Threads AS t
        WHERE t.CreatedByUserId = u.Id
    ) AS c
    WHERE u.ThreadCount <> c.Total;
');
GO

-- 5. Recount each discussion's stored totals from its posts: Threads.PostCount
--    is every post in the thread, the opening post included (a new discussion
--    has 1 post and 0 replies), ParticipantCount the number of different
--    members who posted in it, and LastPostAt / LastPostByUserId its newest
--    post. A discussion with no posts at all gets a post count and participant
--    count of 0 (its last-post time and author are left as they were). Only rows
--    that are wrong are written.
UPDATE t
SET t.PostCount = c.Total,
    t.ParticipantCount = c.Participants,
    t.LastPostAt = c.LastAt,
    t.LastPostByUserId = c.LastBy
FROM dbo.Threads AS t
CROSS APPLY (
    SELECT COUNT(*) AS Total,
           COUNT(DISTINCT p.CreatedByUserId) AS Participants,
           MAX(p.CreatedAt) AS LastAt,
           (SELECT TOP (1) q.CreatedByUserId FROM dbo.Posts AS q
            WHERE q.ThreadId = t.Id ORDER BY q.CreatedAt DESC, q.Id DESC) AS LastBy
    FROM dbo.Posts AS p
    WHERE p.ThreadId = t.Id
) AS c
WHERE c.Total > 0
  AND (t.PostCount <> c.Total
       OR t.ParticipantCount <> c.Participants
       OR t.LastPostAt IS NULL OR t.LastPostAt <> c.LastAt
       OR t.LastPostByUserId IS NULL OR t.LastPostByUserId <> c.LastBy);
GO

UPDATE t
SET t.PostCount = 0,
    t.ParticipantCount = 0
FROM dbo.Threads AS t
WHERE NOT EXISTS (SELECT 1 FROM dbo.Posts AS p WHERE p.ThreadId = t.Id)
  AND (t.PostCount <> 0 OR t.ParticipantCount <> 0);
GO

-- 6. Recount each board's stored totals: its discussions, the posts in them
--    (the sum of its discussions' PostCount), and its newest post. Boards with
--    no posts keep their last-post values. Only rows that are wrong are written.
UPDATE b
SET b.ThreadCount = c.Threads,
    b.PostCount = c.Posts
FROM dbo.Boards AS b
CROSS APPLY (
    SELECT COUNT(*) AS Threads, ISNULL(SUM(t.PostCount), 0) AS Posts
    FROM dbo.Threads AS t
    WHERE t.BoardId = b.Id
) AS c
WHERE b.ThreadCount <> c.Threads OR b.PostCount <> c.Posts;

UPDATE b
SET b.LastPostAt = c.LastAt,
    b.LastPostByUserId = c.LastBy
FROM dbo.Boards AS b
CROSS APPLY (
    SELECT TOP (1) t.LastPostAt AS LastAt, t.LastPostByUserId AS LastBy
    FROM dbo.Threads AS t
    WHERE t.BoardId = b.Id AND t.LastPostAt IS NOT NULL
    ORDER BY t.LastPostAt DESC, t.Id DESC
) AS c
WHERE b.LastPostAt IS NULL OR b.LastPostAt <> c.LastAt
   OR b.LastPostByUserId IS NULL OR b.LastPostByUserId <> c.LastBy;
GO
