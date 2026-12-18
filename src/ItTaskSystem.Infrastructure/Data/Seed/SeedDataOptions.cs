namespace ItTaskSystem.Infrastructure.Data.Seed;

public sealed class SeedDataOptions
{
    public const string SectionName = "SeedData";

    public bool Enabled { get; set; } = true;

    /// <summary>
    /// First administrator, created only while no user exists. Supply the password through user secrets or
    /// environment variables, never appsettings.json. The account must change it at first sign-in.
    /// </summary>
    public string AdminEmail { get; set; } = string.Empty;

    public string AdminUserName { get; set; } = "admin";

    public string AdminFullName { get; set; } = "System Administrator";

    public string AdminPassword { get; set; } = string.Empty;
}
