-- Matches IPostRepository.Remove(Post post)

DROP PROCEDURE IF EXISTS dbo.usp_Post_Delete;
GO

CREATE PROCEDURE dbo.usp_Post_Delete
    @Id INT
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    BEGIN TRANSACTION;

    -- Removing a post that still counts takes one off its author's running
    -- post count (Users.PostCount); a soft-deleted post was already taken off.
    UPDATE u
    SET u.PostCount = u.PostCount - 1
    FROM dbo.Users AS u
    INNER JOIN dbo.Posts AS p ON p.CreatedByUserId = u.Id
    WHERE p.Id = @Id
      AND p.IsDeleted = 0;

    DELETE FROM dbo.Posts
    WHERE Id = @Id;

    COMMIT TRANSACTION;
END;
GO
