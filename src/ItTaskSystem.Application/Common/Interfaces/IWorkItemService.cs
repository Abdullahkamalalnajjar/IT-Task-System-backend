using ItTaskSystem.Application.Common.Models;
using ItTaskSystem.Application.Common.Models.Work;
using ItTaskSystem.Domain.Common.Results;
using ItTaskSystem.Domain.Work;

namespace ItTaskSystem.Application.Common.Interfaces;

public interface IWorkItemService
{
    Task<PagedResult<WorkItemDto>> ListAsync(WorkItemQuery query, CancellationToken ct = default);

    Task<Result<WorkItemDetailDto>> GetAsync(WorkItemKind kind, int id, CancellationToken ct = default);

    Task<Result<WorkItemDetailDto>> CreateAsync(WorkItemKind kind, SaveWorkItemRequest request, CancellationToken ct = default);

    Task<Result<WorkItemDetailDto>> UpdateAsync(WorkItemKind kind, int id, SaveWorkItemRequest request, CancellationToken ct = default);

    Task<Result<WorkItemDetailDto>> ChangeStatusAsync(WorkItemKind kind, int id, ChangeStatusRequest request, CancellationToken ct = default);

    Task<Result<Deleted>> DeleteAsync(WorkItemKind kind, int id, CancellationToken ct = default);
}

public interface IAvailabilityService
{
    /// <summary>Active users with their live workload. Employees only get themselves.</summary>
    Task<List<AssigneeDto>> GetAssigneesAsync(CancellationToken ct = default);

    Task<AssigneeDto?> GetAsync(string userId, CancellationToken ct = default);
}

public interface IAttachmentService
{
    Task<Result<AttachmentDto>> AddAsync(WorkItemKind kind, int workItemId, Stream content, string fileName, long length, CancellationToken ct = default);

    Task<Result<AttachmentFile>> OpenAsync(int attachmentId, CancellationToken ct = default);

    Task<Result<Deleted>> DeleteAsync(int attachmentId, CancellationToken ct = default);
}
