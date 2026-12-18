using Microsoft.EntityFrameworkCore;
using ItTaskSystem.Application.Common.Interfaces;
using ItTaskSystem.Application.Common.Models.Work;
using ItTaskSystem.Domain.Common.Results;
using ItTaskSystem.Domain.Lookups;
using ItTaskSystem.Infrastructure.Data;

namespace ItTaskSystem.Infrastructure.Services;

/// <summary>
/// Lookup values are never deleted, only deactivated, so existing tasks keep their type and location.
/// </summary>
public sealed class LookupService(AppDbContext context, IAuditService audit) : ILookupService
{
    public Task<List<LookupDto>> GetTaskTypesAsync(bool includeInactive, CancellationToken ct = default) =>
        ListAsync(context.TaskTypes, includeInactive, ct);

    public Task<List<LookupDto>> GetAssignmentSourcesAsync(bool includeInactive, CancellationToken ct = default) =>
        ListAsync(context.AssignmentSources, includeInactive, ct);

    public async Task<List<LocationDto>> GetLocationsAsync(bool includeInactive, CancellationToken ct = default)
    {
        var locations = await context.Locations
            .AsNoTracking()
            .Include(location => location.Areas)
            .Where(location => includeInactive || location.IsActive)
            .OrderBy(location => location.SortOrder)
            .ThenBy(location => location.Name)
            .ToListAsync(ct);

        return locations
            .Select(location => new LocationDto(
                location.Id,
                location.Name,
                location.NameAr,
                location.IsActive,
                location.SortOrder,
                location.Areas
                    .Where(area => includeInactive || area.IsActive)
                    .OrderBy(area => area.SortOrder)
                    .ThenBy(area => area.Name)
                    .Select(ToDto)
                    .ToList()))
            .ToList();
    }

    public async Task<Result<LookupDto>> CreateAsync(LookupKind kind, SaveLookupRequest request, int? parentId = null, CancellationToken ct = default)
    {
        LookupEntity entity;

        switch (kind)
        {
            case LookupKind.TaskType:
                entity = context.TaskTypes.Add(new TaskType()).Entity;
                break;
            case LookupKind.AssignmentSource:
                entity = context.AssignmentSources.Add(new AssignmentSource()).Entity;
                break;
            case LookupKind.Location:
                entity = context.Locations.Add(new Location()).Entity;
                break;
            default:
                if (parentId is null || !await context.Locations.AnyAsync(location => location.Id == parentId, ct))
                {
                    return Error.NotFound("Location_Not_Found", "The location was not found.");
                }

                entity = context.LocationAreas.Add(new LocationArea { LocationId = parentId.Value }).Entity;
                break;
        }

        Apply(entity, request);

        if (await NameExistsAsync(kind, entity, ct))
        {
            return Duplicate();
        }

        audit.Add("Lookup.Created", kind.ToString(), null, entity.Name);
        await context.SaveChangesAsync(ct);

        return ToDto(entity);
    }

    public async Task<Result<LookupDto>> UpdateAsync(LookupKind kind, int id, SaveLookupRequest request, CancellationToken ct = default)
    {
        LookupEntity? entity = kind switch
        {
            LookupKind.TaskType => await context.TaskTypes.FirstOrDefaultAsync(type => type.Id == id, ct),
            LookupKind.AssignmentSource => await context.AssignmentSources.FirstOrDefaultAsync(source => source.Id == id, ct),
            LookupKind.Location => await context.Locations.FirstOrDefaultAsync(location => location.Id == id, ct),
            _ => await context.LocationAreas.FirstOrDefaultAsync(area => area.Id == id, ct)
        };

        if (entity is null)
        {
            return Error.NotFound("Lookup_Not_Found", "The item was not found.");
        }

        var before = $"{entity.Name} ({(entity.IsActive ? "active" : "inactive")})";
        Apply(entity, request);

        if (await NameExistsAsync(kind, entity, ct))
        {
            return Duplicate();
        }

        audit.Add("Lookup.Updated", kind.ToString(), id.ToString(), $"{before} -> {entity.Name} ({(entity.IsActive ? "active" : "inactive")})");
        await context.SaveChangesAsync(ct);

        return ToDto(entity);
    }

    private Task<bool> NameExistsAsync(LookupKind kind, LookupEntity entity, CancellationToken ct) => kind switch
    {
        LookupKind.TaskType => context.TaskTypes.AnyAsync(other => other.Name == entity.Name && other.Id != entity.Id, ct),
        LookupKind.AssignmentSource => context.AssignmentSources.AnyAsync(other => other.Name == entity.Name && other.Id != entity.Id, ct),
        LookupKind.Location => context.Locations.AnyAsync(other => other.Name == entity.Name && other.Id != entity.Id, ct),
        _ => context.LocationAreas.AnyAsync(
            other => other.Name == entity.Name && other.Id != entity.Id && other.LocationId == ((LocationArea)entity).LocationId, ct)
    };

    private static async Task<List<LookupDto>> ListAsync<T>(IQueryable<T> source, bool includeInactive, CancellationToken ct)
        where T : LookupEntity
    {
        var rows = await source
            .AsNoTracking()
            .Where(entity => includeInactive || entity.IsActive)
            .OrderBy(entity => entity.SortOrder)
            .ThenBy(entity => entity.Name)
            .ToListAsync(ct);

        return rows.Select(ToDto).ToList();
    }

    private static void Apply(LookupEntity entity, SaveLookupRequest request)
    {
        entity.Name = request.Name.Trim();
        entity.NameAr = string.IsNullOrWhiteSpace(request.NameAr) ? null : request.NameAr.Trim();
        entity.IsActive = request.IsActive;
        entity.SortOrder = request.SortOrder;
    }

    private static Error Duplicate() => Error.Conflict("Lookup_Name_Exists", "An item with this name already exists.");

    private static LookupDto ToDto(LookupEntity entity) => new(entity.Id, entity.Name, entity.NameAr, entity.IsActive, entity.SortOrder);
}
