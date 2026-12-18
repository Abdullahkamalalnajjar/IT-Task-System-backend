using ItTaskSystem.Application.Common.Models;
using ItTaskSystem.Application.Common.Models.Users;
using ItTaskSystem.Domain.Common.Results;

namespace ItTaskSystem.Application.Common.Interfaces;

public interface IUserManagementService
{
    Task<PagedResult<UserDto>> ListAsync(UserQuery query, CancellationToken ct = default);

    Task<UserStatsDto> GetStatsAsync(CancellationToken ct = default);

    Task<Result<UserDto>> GetAsync(string id, CancellationToken ct = default);

    Task<Result<UserSavedDto>> CreateAsync(SaveUserRequest request, CancellationToken ct = default);

    Task<Result<UserDto>> UpdateAsync(string id, SaveUserRequest request, CancellationToken ct = default);

    Task<Result<UserDto>> SetStatusAsync(string id, bool isActive, CancellationToken ct = default);

    /// <summary>Issues a new temporary password, invalidating the old one and every session of the user.</summary>
    Task<Result<UserSavedDto>> ResendCredentialsAsync(string id, CancellationToken ct = default);

    Task<Result<Deleted>> DeleteAsync(string id, CancellationToken ct = default);
}

public interface IUserDirectory
{
    /// <summary>Names for the given ids, including inactive and deleted users so history stays readable.</summary>
    Task<Dictionary<string, UserBrief>> GetBriefsAsync(IEnumerable<string?> ids, CancellationToken ct = default);

    Task<List<string>> FindIdsByNameAsync(string search, CancellationToken ct = default);
}
