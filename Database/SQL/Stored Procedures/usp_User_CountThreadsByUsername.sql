-- Matches IUserRepository.CountThreadsByUsername(string username)
-- Threads.CreatedByUserId stores the author's numeric Users.Id, same as posts
-- (see usp_User_CountPostsByUsername for the reasoning).

DROP PROCEDURE IF EXISTS dbo.usp_User_CountThreadsByUsername;
GO

CREATE PROCEDURE dbo.usp_User_CountThreadsByUsername
    @Username NVARCHAR(50)
AS
BEGIN
    SET NOCOUNT ON;

    -- Reads the running total in Users.ThreadCount rather than counting threads.
    SELECT ISNULL((SELECT ThreadCount FROM dbo.Users WHERE Username = @Username), 0) AS ThreadCount;
END;
GO
