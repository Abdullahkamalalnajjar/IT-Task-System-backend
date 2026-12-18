namespace ItTaskSystem.Infrastructure.Identity;

public static class AuthConstants
{
    /// <summary>Name of the HttpOnly cookie that carries the access token.</summary>
    public const string AccessTokenCookie = "its_access";

    /// <summary>HttpContext item set by authentication when the signed-in user still has a temporary password.</summary>
    public const string MustChangePasswordItem = "MustChangePassword";
}
