using System.Security.Claims;
using System.Text;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;
using ItTaskSystem.Application.Common.Interfaces;
using ItTaskSystem.Application.Common.Security;
using ItTaskSystem.Domain.Common.Results;
using ItTaskSystem.Infrastructure.Common;
using ItTaskSystem.Infrastructure.Data;
using ItTaskSystem.Infrastructure.Data.Interceptors;
using ItTaskSystem.Infrastructure.Data.Seed;
using ItTaskSystem.Infrastructure.Identity;
using ItTaskSystem.Infrastructure.Notifications;
using ItTaskSystem.Infrastructure.Services;

namespace ItTaskSystem.Infrastructure;

public static class DependencyInjection
{
    private const string SessionEndedErrorCode = "Session_Ended";
    private const string ForceLogoutHeaderName = "X-Force-Logout";

    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddScoped<AuditableEntityInterceptor>();
        services.AddScoped<IdentityClaimsFactory>();
        services.AddScoped<AppDbContextSeeder>();
        services.Configure<SeedDataOptions>(configuration.GetSection(SeedDataOptions.SectionName));
        services.Configure<SmtpOptions>(configuration.GetSection(SmtpOptions.SectionName));
        services.Configure<AppOptions>(configuration.GetSection(AppOptions.SectionName));

        var connectionString = configuration.GetConnectionString("DefaultConnection");
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new InvalidOperationException(
                "ConnectionStrings:DefaultConnection is missing. Set it with user secrets or the ConnectionStrings__DefaultConnection environment variable.");
        }

        services.AddDbContext<AppDbContext>((serviceProvider, options) =>
            options
                .UseSqlServer(connectionString)
                .AddInterceptors(serviceProvider.GetRequiredService<AuditableEntityInterceptor>()));

        services
            .AddIdentityCore<AppUser>(options =>
            {
                options.User.RequireUniqueEmail = true;
                options.SignIn.RequireConfirmedEmail = false;

                // Keep in step with PasswordPolicy, which produces the detailed per-rule messages.
                options.Password.RequiredLength = PasswordPolicy.MinimumLength;
                options.Password.RequireDigit = true;
                options.Password.RequireLowercase = true;
                options.Password.RequireUppercase = true;
                options.Password.RequireNonAlphanumeric = true;

                options.Lockout.AllowedForNewUsers = true;
                options.Lockout.MaxFailedAccessAttempts = 5;
                options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
            })
            .AddRoles<IdentityRole>()
            .AddEntityFrameworkStores<AppDbContext>()
            .AddSignInManager()
            .AddDefaultTokenProviders();

        // Password-reset links stop working after an hour.
        services.Configure<DataProtectionTokenProviderOptions>(options => options.TokenLifespan = TimeSpan.FromHours(1));

        var jwtSettings = configuration.GetSection("JwtSettings");
        var secret = jwtSettings["Secret"];
        if (string.IsNullOrWhiteSpace(secret) || Encoding.UTF8.GetByteCount(secret) < 32)
        {
            throw new InvalidOperationException(
                "JwtSettings:Secret must be a random value of at least 32 bytes. Set it with user secrets or the JwtSettings__Secret environment variable.");
        }

        var issuer = jwtSettings["Issuer"] ?? throw new InvalidOperationException("JwtSettings:Issuer is missing.");
        var audience = jwtSettings["Audience"] ?? throw new InvalidOperationException("JwtSettings:Audience is missing.");
        var signingKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(secret));

        services
            .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
            .AddJwtBearer(options =>
            {
                options.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidateIssuerSigningKey = true,
                    IssuerSigningKey = signingKey,
                    ValidateIssuer = true,
                    ValidIssuer = issuer,
                    ValidateAudience = true,
                    ValidAudience = audience,
                    ValidateLifetime = true,
                    ClockSkew = TimeSpan.Zero
                };

                options.Events = new JwtBearerEvents
                {
                    OnMessageReceived = context =>
                    {
                        // Browsers send the token in an HttpOnly cookie; an Authorization header still wins.
                        if (string.IsNullOrEmpty(context.Request.Headers.Authorization) &&
                            context.Request.Cookies.TryGetValue(AuthConstants.AccessTokenCookie, out var cookieToken))
                        {
                            context.Token = cookieToken;
                        }

                        return Task.CompletedTask;
                    },
                    OnTokenValidated = async context =>
                    {
                        // A valid signature is not enough: the account must still be active and the session
                        // must still exist, so sign-out, deactivation and credential resets apply immediately.
                        var userId = context.Principal?.FindFirstValue(ClaimTypes.NameIdentifier);
                        if (string.IsNullOrWhiteSpace(userId) ||
                            !Guid.TryParse(context.Principal?.FindFirstValue(TokenProvider.SessionIdClaimType), out var sessionId))
                        {
                            context.Fail("The access token does not identify a user session.");
                            return;
                        }

                        var database = context.HttpContext.RequestServices.GetRequiredService<AppDbContext>();
                        var state = await database.Users
                            .AsNoTracking()
                            .Where(user => user.Id == userId)
                            .Select(user => new
                            {
                                Usable = !user.IsDeleted && user.IsActive,
                                user.MustChangePassword,
                                SessionAlive = database.RefreshTokens.Any(token =>
                                    token.Id == sessionId && token.UserId == userId && token.ExpiresOnUtc > DateTimeOffset.UtcNow)
                            })
                            .FirstOrDefaultAsync(context.HttpContext.RequestAborted);

                        if (state is null || !state.Usable || !state.SessionAlive)
                        {
                            context.HttpContext.Items[SessionEndedErrorCode] = true;
                            context.Fail("The session is no longer active.");
                            return;
                        }

                        context.HttpContext.Items[AuthConstants.MustChangePasswordItem] = state.MustChangePassword;
                    },
                    OnChallenge = async context =>
                    {
                        context.HandleResponse();
                        context.Response.StatusCode = StatusCodes.Status401Unauthorized;

                        if (context.HttpContext.Items.ContainsKey(SessionEndedErrorCode))
                        {
                            context.Response.Headers[ForceLogoutHeaderName] = "true";
                        }

                        Result<object?> response = context.HttpContext.Items.ContainsKey(SessionEndedErrorCode)
                            ? Error.Unauthorized(SessionEndedErrorCode, "Your session has ended. Sign in again.")
                            : Error.Unauthorized("Unauthorized", "Sign in to continue.");
                        await context.Response.WriteAsJsonAsync(response);
                    },
                    OnForbidden = async context =>
                    {
                        context.Response.StatusCode = StatusCodes.Status403Forbidden;
                        Result<object?> response = Error.Forbidden("Forbidden", "You do not have permission to do this.");
                        await context.Response.WriteAsJsonAsync(response);
                    }
                };
            });

        services.AddAuthorization(options =>
        {
            // Every permission is its own policy, named after the permission.
            foreach (var permission in Permissions.All)
            {
                options.AddPolicy(permission, policy =>
                    policy.RequireAuthenticatedUser().RequireClaim(PermissionClaimTypes.Permission, permission));
            }
        });

        services.AddSingleton<IBusinessClock, BusinessClock>();

        services.AddScoped<IApplicationDbContext>(provider => provider.GetRequiredService<AppDbContext>());
        services.AddScoped<IdentityService>();
        services.AddScoped<IIdentityService>(provider => provider.GetRequiredService<IdentityService>());
        services.AddScoped<INotificationService, SmtpNotificationService>();
        services.AddScoped<ITokenProvider, TokenProvider>();
        services.AddScoped<PasswordPolicy>();
        services.AddScoped<IAuthService, AuthService>();
        services.AddScoped<UserManagementService>();
        services.AddScoped<IUserManagementService>(provider => provider.GetRequiredService<UserManagementService>());
        services.AddScoped<IUserDirectory>(provider => provider.GetRequiredService<UserManagementService>());

        services.AddScoped<ISystemSettings, SystemSettingsService>();
        services.AddScoped<IAuditService, AuditService>();
        services.AddScoped<INotificationCenter, NotificationCenter>();
        services.AddScoped<IAvailabilityService, AvailabilityService>();
        services.AddScoped<WorkItemQueries>();
        services.AddScoped<IWorkItemService, WorkItemService>();
        services.AddScoped<IAttachmentService, AttachmentService>();
        services.AddScoped<ILookupService, LookupService>();
        services.AddScoped<DashboardService>();
        services.AddScoped<IDashboardService>(provider => provider.GetRequiredService<DashboardService>());
        services.AddScoped<IEmployeeService>(provider => provider.GetRequiredService<DashboardService>());
        services.AddScoped<IReportService, ReportService>();
        services.AddHostedService<DueReminderWorker>();

        return services;
    }
}
