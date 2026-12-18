using ItTaskSystem.Application.Common.Models.Identity;
using ItTaskSystem.Domain.Common.Results;

namespace ItTaskSystem.Application.Common.Interfaces;

public interface IAuthService
{
    Task<Result<AuthSession>> LoginAsync(LoginRequest request, CancellationToken ct = default);

    Task<Result<CurrentUserDto>> GetCurrentAsync(CancellationToken ct = default);

    /// <summary>Ends one session. Safe to call for a session that no longer exists.</summary>
    Task LogoutAsync(Guid sessionId, CancellationToken ct = default);

    /// <summary>Always succeeds so the response does not reveal whether the email is registered.</summary>
    Task ForgotPasswordAsync(string email, CancellationToken ct = default);

    Task<Result<Success>> ResetPasswordAsync(ResetPasswordRequest request, CancellationToken ct = default);

    Task<Result<Success>> ChangePasswordAsync(ChangePasswordRequest request, CancellationToken ct = default);

    Task<Result<CurrentUserDto>> UpdatePreferencesAsync(PreferencesRequest request, CancellationToken ct = default);
}
