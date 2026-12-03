-- Matches IPostRepository.Update(Post post)

DROP PROCEDURE IF EXISTS dbo.usp_Post_Update;
GO

CREATE PROCEDURE dbo.usp_Post_Update
    @Id INT,
    @Content NVARCHAR(MAX),
    @IsEdited BIT,
    @EditReason NVARCHAR(500) = NULL,
    @UpdatedAt DATETIME2(3) = NULL,
    @UpdatedByUserId INT = NULL,
    @IsDeleted BIT,
    @DeletedByUserId INT = NULL,
    @DeletedAt DATETIME2(3) = NULL,
    @DeleteReason NVARCHAR(500) = NULL,
    @QuotedPostId INT = NULL,
    @ImageUrl NVARCHAR(500) = NULL
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    BEGIN TRANSACTION;

    -- Deleting or restoring a post moves its author's running post count
    -- (Users.PostCount, which excludes soft-deleted posts); an ordinary edit
    -- leaves it alone.
    DECLARE @WasDeleted BIT, @AuthorId INT;
    SELECT @WasDeleted = IsDeleted, @AuthorId = CreatedByUserId
    FROM dbo.Posts WITH (UPDLOCK, ROWLOCK)
    WHERE Id = @Id;

    UPDATE dbo.Posts
    SET Content = @Content,
        IsEdited = @IsEdited,
        EditReason = @EditReason,
        UpdatedAt = @UpdatedAt,
        UpdatedByUserId = @UpdatedByUserId,
        IsDeleted = @IsDeleted,
        DeletedByUserId = @DeletedByUserId,
        DeletedAt = @DeletedAt,
        DeleteReason = @DeleteReason,
        QuotedPostId = @QuotedPostId,
        ImageUrl = @ImageUrl
    WHERE Id = @Id;

    IF @AuthorId IS NOT NULL AND @WasDeleted <> @IsDeleted
    BEGIN
        UPDATE dbo.Users
        SET PostCount = PostCount + CASE WHEN @IsDeleted = 1 THEN -1 ELSE 1 END
        WHERE Id = @AuthorId;
    END

    COMMIT TRANSACTION;
END;
GO
