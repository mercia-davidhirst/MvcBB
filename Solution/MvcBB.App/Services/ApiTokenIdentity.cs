using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;

namespace MvcBB.App.Services
{
    /// <summary>
    /// Who an API token says its holder is: user id, username and role.
    ///
    /// The API vouches for the token, not for the claims stored beside it in
    /// the sign-in cookie, yet the App's own authorization (admin pages, and
    /// anything a mod does) goes by those claims. So the two have to agree, or
    /// someone able to write cookies could pair their own genuine token with
    /// another member's name or a higher role.
    ///
    /// Only reads the token: its signature is the API's to check.
    /// </summary>
    public sealed record ApiTokenIdentity(string UserId, string Username, string Role)
    {
        /// <summary>Null if the token can't be read or doesn't name all three.</summary>
        public static ApiTokenIdentity? Read(string token)
        {
            var handler = new JwtSecurityTokenHandler();
            if (!handler.CanReadToken(token))
            {
                return null;
            }

            JwtSecurityToken jwt;
            try
            {
                jwt = handler.ReadJwtToken(token);
            }
            catch (ArgumentException)
            {
                return null;
            }

            // The short names the API's claim types are written under.
            var userId = Single(jwt.Claims, JwtRegisteredClaimNames.NameId);
            var username = Single(jwt.Claims, JwtRegisteredClaimNames.UniqueName);
            var role = Single(jwt.Claims, "role");
            return userId == null || username == null || role == null
                ? null
                : new ApiTokenIdentity(userId, username, role);
        }

        /// <summary>
        /// True if the principal claims to be exactly this user, in this role:
        /// one identity, reading names and roles from the usual claims, with one
        /// of each and no other values.
        /// </summary>
        public bool Matches(ClaimsPrincipal principal) =>
            principal.Identities.Take(2).Count() == 1
            && principal.Identities.First() is { NameClaimType: ClaimTypes.Name, RoleClaimType: ClaimTypes.Role }
            && Single(principal.Claims, ClaimTypes.NameIdentifier) == UserId
            && Single(principal.Claims, ClaimTypes.Name) == Username
            && Single(principal.Claims, ClaimTypes.Role) == Role;

        // Claim types are matched ignoring case, as ClaimsPrincipal does.
        private static string? Single(IEnumerable<Claim> claims, string type)
        {
            var matches = claims.Where(c => string.Equals(c.Type, type, StringComparison.OrdinalIgnoreCase)).Take(2).ToList();
            return matches.Count == 1 ? matches[0].Value : null;
        }
    }
}
