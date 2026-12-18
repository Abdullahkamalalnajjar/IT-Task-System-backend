using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using ItTaskSystem.Application.Common.Interfaces;
using ItTaskSystem.Application.Common.Models.Work;
using ItTaskSystem.Domain.Common.Results;
using ItTaskSystem.Domain.Work;
using ItTaskSystem.Infrastructure.Common;
using ItTaskSystem.Infrastructure.Data;

namespace ItTaskSystem.Infrastructure.Services;

public sealed class AttachmentService(
    AppDbContext context,
    WorkItemQueries queries,
    IUser currentUser,
    IAuditService audit,
    IHostEnvironment environment,
    IOptions<AppOptions> options) : IAttachmentService
{
    public const long MaxSizeBytes = 10 * 1024 * 1024;

    private const int MaxFilesPerItem = 20;

    // Extension -> (content type served back, accepted leading bytes). The stored content type comes
    // from this table, never from the browser.
    private static readonly Dictionary<string, (string ContentType, byte[][] Signatures)> Allowed = new(StringComparer.OrdinalIgnoreCase)
    {
        [".png"] = ("image/png", [[0x89, 0x50, 0x4E, 0x47]]),
        [".jpg"] = ("image/jpeg", [[0xFF, 0xD8, 0xFF]]),
        [".jpeg"] = ("image/jpeg", [[0xFF, 0xD8, 0xFF]]),
        [".gif"] = ("image/gif", [[0x47, 0x49, 0x46, 0x38]]),
        [".webp"] = ("image/webp", [[0x52, 0x49, 0x46, 0x46]]),
        [".pdf"] = ("application/pdf", [[0x25, 0x50, 0x44, 0x46]]),
        [".docx"] = ("application/vnd.openxmlformats-officedocument.wordprocessingml.document", [[0x50, 0x4B, 0x03, 0x04]]),
        [".xlsx"] = ("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", [[0x50, 0x4B, 0x03, 0x04]]),
        [".txt"] = ("text/plain", []),
        [".csv"] = ("text/csv", [])
    };

    private static readonly Error NotFound = Error.NotFound("Attachment_Not_Found", "The attachment was not found.");

    public async Task<Result<AttachmentDto>> AddAsync(WorkItemKind kind, int workItemId, Stream content, string fileName, long length, CancellationToken ct = default)
    {
        if (!await queries.Visible(kind).AnyAsync(item => item.Id == workItemId, ct))
        {
            return Error.NotFound("WorkItem_Not_Found", "The task or ticket was not found.");
        }

        var safeName = Path.GetFileName(fileName).Trim();
        var extension = Path.GetExtension(safeName);

        if (safeName.Length is 0 or > 255 || !Allowed.TryGetValue(extension, out var type))
        {
            return Error.Validation("Attachment_Type_Not_Allowed", $"Allowed file types: {string.Join(", ", Allowed.Keys)}.");
        }

        if (length is <= 0 or > MaxSizeBytes)
        {
            return Error.Validation("Attachment_Too_Large", $"Files must be between 1 byte and {MaxSizeBytes / (1024 * 1024)} MB.");
        }

        if (await context.Attachments.CountAsync(file => file.WorkItemId == workItemId, ct) >= MaxFilesPerItem)
        {
            return Error.Conflict("Attachment_Limit_Reached", $"An item can have at most {MaxFilesPerItem} attachments.");
        }

        var header = new byte[512];
        var read = await content.ReadAtLeastAsync(header, header.Length, throwOnEndOfStream: false, ct);
        if (!MatchesType(header.AsSpan(0, read), type.Signatures))
        {
            return Error.Validation("Attachment_Content_Mismatch", "The file content does not match its extension.");
        }

        Directory.CreateDirectory(Root);
        var storedName = $"{Guid.NewGuid():N}{extension.ToLowerInvariant()}";
        var path = Path.Combine(Root, storedName);
        long written = read;

        try
        {
            await using var target = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            await target.WriteAsync(header.AsMemory(0, read), ct);

            var buffer = new byte[81920];
            int count;
            while ((count = await content.ReadAsync(buffer, ct)) > 0)
            {
                written += count;
                if (written > MaxSizeBytes)
                {
                    throw new InvalidDataException("Upload exceeds the size limit.");
                }

                await target.WriteAsync(buffer.AsMemory(0, count), ct);
            }
        }
        catch (InvalidDataException)
        {
            File.Delete(path);
            return Error.Validation("Attachment_Too_Large", $"Files must be at most {MaxSizeBytes / (1024 * 1024)} MB.");
        }
        catch
        {
            File.Delete(path);
            throw;
        }

        var attachment = new Attachment
        {
            WorkItemId = workItemId,
            FileName = safeName,
            ContentType = type.ContentType,
            SizeBytes = written,
            StoredName = storedName,
            UploadedById = currentUser.Id,
            CreatedUtc = DateTime.UtcNow
        };

        context.Attachments.Add(attachment);
        audit.Add("Attachment.Added", kind.ToString(), workItemId.ToString(), safeName);
        await context.SaveChangesAsync(ct);

        return new AttachmentDto(attachment.Id, attachment.FileName, attachment.ContentType, attachment.SizeBytes, currentUser.UserName, attachment.CreatedUtc);
    }

    public async Task<Result<AttachmentFile>> OpenAsync(int attachmentId, CancellationToken ct = default)
    {
        var attachment = await FindVisibleAsync(attachmentId, ct);
        if (attachment is null)
        {
            return NotFound;
        }

        var path = Path.Combine(Root, attachment.StoredName);
        if (!File.Exists(path))
        {
            return NotFound;
        }

        return new AttachmentFile(
            new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, useAsync: true),
            attachment.FileName,
            attachment.ContentType);
    }

    public async Task<Result<Deleted>> DeleteAsync(int attachmentId, CancellationToken ct = default)
    {
        var attachment = await FindVisibleAsync(attachmentId, ct);
        if (attachment is null)
        {
            return NotFound;
        }

        if (!currentUser.IsManager && attachment.UploadedById != currentUser.Id)
        {
            return Error.Forbidden("Attachment_Delete_Not_Allowed", "You can only remove files you uploaded.");
        }

        context.Attachments.Remove(attachment);
        audit.Add("Attachment.Removed", "WorkItem", attachment.WorkItemId.ToString(), attachment.FileName);
        await context.SaveChangesAsync(ct);

        var path = Path.Combine(Root, attachment.StoredName);
        if (File.Exists(path))
        {
            File.Delete(path);
        }

        return Result.Deleted;
    }

    private string Root => Path.IsPathRooted(options.Value.UploadsPath)
        ? options.Value.UploadsPath
        : Path.Combine(environment.ContentRootPath, options.Value.UploadsPath);

    /// <summary>An attachment is reachable only through a work item the caller is allowed to see.</summary>
    private async Task<Attachment?> FindVisibleAsync(int attachmentId, CancellationToken ct)
    {
        var attachment = await context.Attachments.FirstOrDefaultAsync(file => file.Id == attachmentId, ct);
        if (attachment is null || !await queries.Visible().AnyAsync(item => item.Id == attachment.WorkItemId, ct))
        {
            return null;
        }

        return attachment;
    }

    private static bool MatchesType(ReadOnlySpan<byte> header, byte[][] signatures)
    {
        if (signatures.Length == 0)
        {
            // Plain-text types have no signature; refuse anything that looks binary.
            return !header.Contains((byte)0);
        }

        foreach (var signature in signatures)
        {
            if (header.StartsWith(signature))
            {
                return true;
            }
        }

        return false;
    }
}
