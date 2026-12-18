using ItTaskSystem.Domain.Identity;

namespace ItTaskSystem.Application.Common.Security;

/// <summary>
/// Permission values double as authorization policy names: [Authorize(Policy = Permissions.UsersManage)].
/// Anything every signed-in user may do (own tasks, own profile, own reports) needs no permission and is
/// scoped inside the services instead.
/// </summary>
public static class Permissions
{
    public const string UsersManage = "users:manage";
    public const string WorkItemsManage = "workitems:manage";
    public const string EmployeesReadAll = "employees:read-all";
    public const string ReportsReadAll = "reports:read-all";
    public const string SettingsManage = "settings:manage";
    public const string AuditReadAll = "audit:read-all";

    public static readonly IReadOnlyCollection<string> All =
    [
        UsersManage,
        WorkItemsManage,
        EmployeesReadAll,
        ReportsReadAll,
        SettingsManage,
        AuditReadAll
    ];

    public static IReadOnlyCollection<string> GetForRole(string role)
    {
        if (string.Equals(role, nameof(Role.Administrator), StringComparison.OrdinalIgnoreCase) ||
            string.Equals(role, nameof(Role.Manager), StringComparison.OrdinalIgnoreCase))
        {
            return All;
        }

        return [];
    }
}
