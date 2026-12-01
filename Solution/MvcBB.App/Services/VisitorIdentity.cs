using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;

namespace MvcBB.App.Services
{
    /// <summary>
    /// Who made a request, as both the "Who's online" card and the admin
    /// Traffic page see it, so the two always agree: a signed-in member, a bot
    /// (by its User-Agent, see <see cref="BotDetector"/>) or otherwise a guest.
    /// </summary>
    /// <param name="Kind">Member, guest or bot.</param>
    /// <param name="Key">
    /// What makes this one visitor: the user id for a member, a hash of the IP
    /// address and user agent for a guest, the name and IP address for a bot.
    /// </param>
    /// <param name="Name">The member's username or the bot's name; null for a guest.</param>
    public sealed record VisitorIdentity(OnlineVisitorKind Kind, string Key, string? UserId, string? Name)
    {
        public static VisitorIdentity From(HttpContext context)
        {
            var userAgent = context.Request.Headers.UserAgent.ToString();
            var ip = context.Connection.RemoteIpAddress?.ToString();

            var userId = context.User.Identity?.IsAuthenticated == true
                ? context.User.FindFirst(ClaimTypes.NameIdentifier)?.Value
                : null;

            if (!string.IsNullOrEmpty(userId))
            {
                return new VisitorIdentity(OnlineVisitorKind.Member, MemberKey(userId), userId, context.User.Identity?.Name);
            }

            return BotDetector.IsBot(userAgent, out var botName)
                ? new VisitorIdentity(OnlineVisitorKind.Bot, BotKey(botName, ip), null, botName)
                : new VisitorIdentity(OnlineVisitorKind.Guest, GuestKey(GuestHash(ip, userAgent)), null, null);
        }

        public static string MemberKey(string userId) => "m:" + userId;

        public static string GuestKey(string guestHash) => "g:" + guestHash;

        public static string BotKey(string botName, string? ipAddress) => "b:" + botName + "|" + ipAddress;

        /// <summary>
        /// A short hash of a visitor's IP address and user agent, so the "Who's
        /// online" tracker never holds either one as it is and no cookie is needed.
        /// </summary>
        public static string GuestHash(string? ip, string userAgent)
        {
            var bytes = SHA256.HashData(Encoding.UTF8.GetBytes((ip ?? string.Empty) + "|" + userAgent));
            return Convert.ToHexString(bytes, 0, 12);
        }
    }
}
