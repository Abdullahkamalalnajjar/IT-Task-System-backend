namespace ItTaskSystem.Application.Common.Interfaces;

public interface IUser
{
    string? Id { get; }

    string? UserName { get; }

    /// <summary>Administrator or Manager: may act on every record, not only their own.</summary>
    bool IsManager { get; }

    Guid? SessionId { get; }

    string? IpAddress { get; }
}
