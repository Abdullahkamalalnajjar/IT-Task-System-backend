using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using ItTaskSystem.Domain.Identity;
using ItTaskSystem.Domain.Lookups;
using ItTaskSystem.Infrastructure.Identity;

namespace ItTaskSystem.Infrastructure.Data.Seed;

public sealed class AppDbContextSeeder(
    AppDbContext context,
    UserManager<AppUser> userManager,
    RoleManager<IdentityRole> roleManager,
    IOptions<SeedDataOptions> options,
    ILogger<AppDbContextSeeder> logger)
{
    private readonly SeedDataOptions _options = options.Value;

    public async Task SeedAsync(CancellationToken cancellationToken = default)
    {
        foreach (var role in Enum.GetNames<Role>())
        {
            if (!await roleManager.RoleExistsAsync(role))
            {
                await roleManager.CreateAsync(new IdentityRole(role));
            }
        }

        await SeedLookupsAsync(cancellationToken);

        if (_options.Enabled)
        {
            await SeedAdministratorAsync(cancellationToken);
        }
    }

    private async Task SeedLookupsAsync(CancellationToken cancellationToken)
    {
        if (!await context.TaskTypes.AnyAsync(cancellationToken))
        {
            (string Name, string NameAr)[] types =
            [
                ("Network", "الشبكات"),
                ("Help Desk", "الدعم الفني"),
                ("Data Entry", "إدخال البيانات"),
                ("Hardware", "الأجهزة"),
                ("Software", "البرمجيات"),
                ("Survey & Inspection", "المعاينة والفحص"),
                ("Maintenance", "الصيانة"),
                ("CCTV Installation", "تركيب كاميرات المراقبة")
            ];

            context.TaskTypes.AddRange(types.Select((type, index) => new TaskType
            {
                Name = type.Name,
                NameAr = type.NameAr,
                SortOrder = index + 1
            }));
        }

        if (!await context.AssignmentSources.AnyAsync(cancellationToken))
        {
            (string Name, string NameAr)[] sources =
            [
                ("Mahmoud Safwat", "محمود صفوت"),
                ("Youssef", "يوسف"),
                ("Via an open ticket", "من خلال Ticket مفتوحة"),
                ("User via personal phone", "User عن طريق الهاتف الشخصي"),
                ("User via IP Phone", "User عن طريق IP Phone"),
                ("Request from another user during a task", "طلب من User آخر أثناء تنفيذ مهمة لدى User")
            ];

            context.AssignmentSources.AddRange(sources.Select((source, index) => new AssignmentSource
            {
                Name = source.Name,
                NameAr = source.NameAr,
                SortOrder = index + 1
            }));
        }

        if (!await context.Locations.AnyAsync(cancellationToken))
        {
            (string Name, string NameAr)[] mainOfficeAreas =
            [
                ("B1", "B1"), ("B2", "B2"), ("B3", "B3"), ("B4", "B4"), ("B5", "B5"),
                ("Show Room", "صالة العرض"),
                ("Meeting Room", "غرفة الاجتماعات"),
                ("VIP", "VIP")
            ];

            (string Name, string NameAr)[] locations =
            [
                ("Main Office", "المكتب الرئيسي"),
                ("ST 17", "ST 17"),
                ("ST 17_B8", "ST 17_B8"),
                ("ST 16", "ST 16"),
                ("ST 15", "ST 15"),
                ("ST 14", "ST 14"),
                ("ST 13", "ST 13"),
                ("Abo Rawash", "أبو رواش"),
                ("NSF", "NSF"),
                ("ACC", "ACC")
            ];

            context.Locations.AddRange(locations.Select((location, index) => new Location
            {
                Name = location.Name,
                NameAr = location.NameAr,
                SortOrder = index + 1,
                Areas = index == 0
                    ? mainOfficeAreas.Select((area, areaIndex) => new LocationArea
                    {
                        Name = area.Name,
                        NameAr = area.NameAr,
                        SortOrder = areaIndex + 1
                    }).ToList()
                    : []
            }));
        }

        await context.SaveChangesAsync(cancellationToken);
    }

    private async Task SeedAdministratorAsync(CancellationToken cancellationToken)
    {
        if (await userManager.Users.AnyAsync(cancellationToken))
        {
            return;
        }

        if (string.IsNullOrWhiteSpace(_options.AdminEmail) || string.IsNullOrWhiteSpace(_options.AdminPassword))
        {
            logger.LogWarning(
                "No users exist and SeedData:AdminEmail / SeedData:AdminPassword are not configured, so nobody can sign in. " +
                "Set them through user secrets or environment variables and restart.");
            return;
        }

        var admin = new AppUser
        {
            UserName = _options.AdminUserName,
            Email = _options.AdminEmail,
            FullName = _options.AdminFullName,
            EmailConfirmed = true,
            IsActive = true,
            MustChangePassword = true,
            CreatedUtc = DateTime.UtcNow
        };

        var createResult = await userManager.CreateAsync(admin, _options.AdminPassword);
        if (!createResult.Succeeded)
        {
            logger.LogError(
                "Could not create the first administrator: {Errors}",
                string.Join("; ", createResult.Errors.Select(error => error.Description)));
            return;
        }

        await userManager.AddToRoleAsync(admin, nameof(Role.Administrator));
        logger.LogInformation("Created the first administrator account '{UserName}'.", admin.UserName);
    }
}
