namespace ItTaskSystem.Domain.Identity;

public sealed class PasswordHistory
{
    public int Id { get; set; }

    public string UserId { get; set; } = string.Empty;

    public string PasswordHash { get; set; } = string.Empty;

    public DateTime CreatedUtc { get; set; }
}
