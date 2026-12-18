using ItTaskSystem.Application.Common.Models.Work;
using ItTaskSystem.Domain.Common.Results;

namespace ItTaskSystem.Application.Common.Interfaces;

public enum LookupKind
{
    TaskType,
    AssignmentSource,
    Location,
    Area
}

public interface ILookupService
{
    Task<List<LookupDto>> GetTaskTypesAsync(bool includeInactive, CancellationToken ct = default);

    Task<List<LookupDto>> GetAssignmentSourcesAsync(bool includeInactive, CancellationToken ct = default);

    Task<List<LocationDto>> GetLocationsAsync(bool includeInactive, CancellationToken ct = default);

    /// <param name="parentId">The location id when <paramref name="kind"/> is <see cref="LookupKind.Area"/>.</param>
    Task<Result<LookupDto>> CreateAsync(LookupKind kind, SaveLookupRequest request, int? parentId = null, CancellationToken ct = default);

    Task<Result<LookupDto>> UpdateAsync(LookupKind kind, int id, SaveLookupRequest request, CancellationToken ct = default);
}

public interface ISystemSettings
{
    Task<SystemSettingsDto> GetAsync(CancellationToken ct = default);

    Task<SystemSettingsDto> UpdateAsync(SystemSettingsDto settings, CancellationToken ct = default);
}
