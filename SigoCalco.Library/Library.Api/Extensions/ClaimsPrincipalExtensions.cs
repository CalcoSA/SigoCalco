using System.Security.Claims;

namespace Library.Api.Extensions
{
    public static class ClaimsPrincipalExtensions
    {
        private static string? GetClaimValue(this ClaimsPrincipal user, string claimType)
        {
            var claims = user.Identities
                .Where(identity => identity.IsAuthenticated)
                .SelectMany(identity => identity.FindAll(claimType))
                .ToList();

            return claims.Count == 1 && !string.IsNullOrWhiteSpace(claims[0].Value) ? claims[0].Value.Trim() : null;
        }

        public static int? GetUserId(this ClaimsPrincipal user)
        {
            return int.TryParse(user.GetClaimValue("idUser"), out var id) && id > 0 ? id : null;
        }

        public static int? GetRoleId(this ClaimsPrincipal user)
        {
            return int.TryParse(user.GetClaimValue("idRole"), out var id) && id > 0 ? id : null;
        }

        public static string? GetRoleName(this ClaimsPrincipal user)
        {
            return user.GetClaimValue("nameRole");
        }

        public static string? GetUserLogin(this ClaimsPrincipal user)
        {
            return user.GetClaimValue("userLogin");
        }

        public static string? GetUserName(this ClaimsPrincipal user)
        {
            return user.GetClaimValue("userName");
        }

        public static string? GetEmail(this ClaimsPrincipal user)
        {
            return user.GetClaimValue("email");
        }

        public static string? GetSessionId(this ClaimsPrincipal user)
        {
            return user.GetClaimValue("sid");
        }

        public static ulong? GetWordpressUserId(this ClaimsPrincipal user)
        {
            return ulong.TryParse(user.GetClaimValue("wordpressUserId"), out var id) ? id : null;
        }
    }
}