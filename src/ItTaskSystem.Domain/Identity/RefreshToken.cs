using ItTaskSystem.Domain.Common;

namespace ItTaskSystem.Domain.Identity;

/// <summary>
/// One row per signed-in session. The row id is the session id carried in the access token.
/// Only SHA-256 hashes of refresh tokens are stored.
/// </summary>
public sealed class RefreshToken : AuditableEntity
{
    public Guid Id { get; set; }

    public string Token { get; set; } = string.Empty;

    /// <summary>Hash of the token replaced by the last rotation; accepted briefly so parallel tabs do not sign each other out.</summary>
    public string? PreviousToken { get; set; }

    public DateTimeOffset? RotatedAtUtc { get; set; }

    public string UserId { get; set; } = string.Empty;

    public DateTimeOffset ExpiresOnUtc { get; set; }
}
