using Microsoft.AspNetCore.DataProtection;
using System.Net;
using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using Asp.Versioning;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Mvc;
using Microsoft.OpenApi.Models;
using ItTaskSystem.Api.Controllers;
using ItTaskSystem.Api.Infrastructure;
using ItTaskSystem.Api.Services;
using ItTaskSystem.Application.Common.Interfaces;
using ItTaskSystem.Domain.Common.Results;

namespace ItTaskSystem.Api;

public static class DependencyInjection
{
    public static IServiceCollection AddApiServices(this IServiceCollection services, IConfiguration configuration)
    {
        services
            .AddControllers()
            .AddJsonOptions(options => options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter()))
            .ConfigureApiBehaviorOptions(options =>
            {
                // Model validation failures use the same envelope as every other error.
                options.InvalidModelStateResponseFactory = context =>
                {
                    var errors = context.ModelState
                        .Where(entry => entry.Value is { Errors.Count: > 0 })
                        .SelectMany(entry => entry.Value!.Errors.Select(error => Error.Validation(
                            string.IsNullOrEmpty(entry.Key) ? "Validation" : entry.Key,
                            string.IsNullOrEmpty(error.ErrorMessage) ? "The value is invalid." : error.ErrorMessage)))
                        .ToList();

                    Result<object?> response = errors;
                    return new BadRequestObjectResult(response);
                };
            });

        services.AddHttpContextAccessor();
        services.AddScoped<IUser, CurrentUser>();
        services.AddSingleton<AuthCookies>();
        services.Configure<AuthCookieOptions>(configuration.GetSection(AuthCookieOptions.SectionName));
        services.AddProblemDetails();
        services.AddExceptionHandler<GlobalExceptionHandler>();
        services.AddApiVersioning(options =>
        {
            options.DefaultApiVersion = new ApiVersion(1, 0);
            options.AssumeDefaultVersionWhenUnspecified = true;
            options.ReportApiVersions = true;
        });

        // The web client reaches the API through its own server, so the real client address arrives in
        // X-Forwarded-For. Only loopback is trusted unless more proxies are listed.
        // Password-reset links are protected with these keys. On hosts without a user profile (shared IIS,
        // containers) they must be kept on disk, or every restart invalidates the links already sent.
        if (configuration["DataProtection:KeysPath"] is { Length: > 0 } keysPath)
        {
            var keysDirectory = Path.IsPathRooted(keysPath) ? keysPath : Path.Combine(AppContext.BaseDirectory, keysPath);
            services.AddDataProtection()
                .SetApplicationName("ItTaskSystem")
                .PersistKeysToFileSystem(new DirectoryInfo(keysDirectory));
        }

        services.Configure<ForwardedHeadersOptions>(options =>
        {
            options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
            foreach (var proxy in configuration.GetSection("ForwardedHeaders:KnownProxies").Get<string[]>() ?? [])
            {
                if (IPAddress.TryParse(proxy, out var address))
                {
                    options.KnownProxies.Add(address);
                }
            }
        });

        services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.OnRejected = async (context, cancellationToken) =>
            {
                Result<object?> response = Error.Failure("Too_Many_Requests", "Too many attempts. Wait a minute and try again.");
                await context.HttpContext.Response.WriteAsJsonAsync(response, cancellationToken);
            };

            // Sign-in and password endpoints: a small budget per client address.
            options.AddPolicy(AuthController.RateLimitPolicy, httpContext =>
                RateLimitPartition.GetFixedWindowLimiter(
                    httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                    _ => new FixedWindowRateLimiterOptions
                    {
                        PermitLimit = configuration.GetValue("RateLimiting:AuthPermitsPerMinute", 20),
                        Window = TimeSpan.FromMinutes(1),
                        QueueLimit = 0
                    }));
        });

        var allowedOrigins = configuration
            .GetSection("Cors:AllowedOrigins")
            .Get<string[]>()
            ?? [];

        services.AddCors(options =>
        {
            options.AddPolicy("ApiCors", policy =>
            {
                policy
                    .SetIsOriginAllowed(origin =>
                    {
                        if (!Uri.TryCreate(origin, UriKind.Absolute, out var uri))
                        {
                            return false;
                        }

                        return uri.Host.Equals("localhost", StringComparison.OrdinalIgnoreCase)
                               || uri.Host.Equals("127.0.0.1", StringComparison.OrdinalIgnoreCase)
                               || allowedOrigins.Contains(origin, StringComparer.OrdinalIgnoreCase);
                    })
                    .AllowAnyHeader()
                    .AllowAnyMethod()
                    .AllowCredentials();
            });
        });

        services.AddEndpointsApiExplorer();
        services.AddSwaggerGen(options =>
        {
            options.SwaggerDoc("v1", new OpenApiInfo
            {
                Title = "IT Task System API",
                Version = "v1"
            });

            options.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
            {
                Name = "Authorization",
                Type = SecuritySchemeType.Http,
                Scheme = "bearer",
                BearerFormat = "JWT",
                In = ParameterLocation.Header,
                Description = "Enter a valid JWT access token."
            });

            options.AddSecurityRequirement(new OpenApiSecurityRequirement
            {
                {
                    new OpenApiSecurityScheme
                    {
                        Reference = new OpenApiReference
                        {
                            Type = ReferenceType.SecurityScheme,
                            Id = "Bearer"
                        }
                    },
                    []
                }
            });
        });

        return services;
    }
}
