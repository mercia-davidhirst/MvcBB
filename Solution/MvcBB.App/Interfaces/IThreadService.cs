using MvcBB.Shared.Models.ForumThread;
using MvcBB.Shared.Models.Poll;
using MvcBB.Shared.Models.Post;

namespace MvcBB.App.Interfaces
{
    public interface IThreadService
    {
        Task<ThreadListResponse> GetThreadsAsync(int? boardId = null, int page = 1, int? pageSize = null);
        Task<ThreadResponse> GetThreadAsync(int id);
        /// <summary>Counts one view of the thread. Never throws: a failed count must not stop the page opening.</summary>
        Task RecordThreadViewAsync(int id);
        /// <summary>Null when the thread was held for a moderator's approval instead.</summary>
        Task<ThreadResponse?> CreateThreadAsync(CreateForumThreadRequest request);
        Task UpdateThreadAsync(int id, UpdateForumThreadRequest request);
        Task DeleteThreadAsync(int id);
        Task<IEnumerable<PostResponse>> GetThreadPostsAsync(int threadId);

        /// <summary>
        /// One page of a thread's posts: the page holding postId when given,
        /// else the page holding the member's first unread post when unread
        /// is true, else the last page when last is true, else page (default 1).
        /// </summary>
        Task<ThreadPostPage> GetThreadPostPageAsync(int threadId, int? page = null, int? postId = null, bool unread = false, bool last = false);
        /// <summary>Null when the reply was held for a moderator's approval instead.</summary>
        Task<PostResponse?> CreatePostAsync(int threadId, CreatePostRequest request);
        Task<PostResponse> GetPostAsync(int id);
        Task UpdatePostAsync(int id, UpdatePostRequest request);

        /// <summary>
        /// Toggles the current user's like on a post. Returns the post's new
        /// like state and total count.
        /// </summary>
        Task<(bool Liked, int LikeCount)> ToggleLikeAsync(int postId);

        /// <summary>
        /// Casts the current user's vote on a thread's poll. Throws
        /// ServiceException (with a user-facing message) if they've already
        /// voted or the option is invalid.
        /// </summary>
        Task<PollResponse> VotePollAsync(int threadId, int pollOptionId);

        /// <summary>Subscribes the current user to a thread, or updates their notify preferences if already subscribed.</summary>
        Task SubscribeToThreadAsync(int threadId, bool notifyViaMessage, bool notifyViaEmail);

        Task UnsubscribeFromThreadAsync(int threadId);

        /// <summary>Records that the current user has read the thread up to the given post (only ever moves forward).</summary>
        Task MarkThreadReadAsync(int threadId, int postId);
    }
} 