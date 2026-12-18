using Microsoft.EntityFrameworkCore;
using ItTaskSystem.Api;
using ItTaskSystem.Api.Infrastructure;
using ItTaskSystem.Application;
using ItTaskSystem.Infrastructure;
using ItTaskSystem.Infrastructure.Data;
using ItTaskSystem.Infrastructure.Data.Seed;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddApiServices(builder.Configuration);
builder.Services.AddApplication();
builder.Services.AddInfrastructure(builder.Configuration);

var app = builder.Build();

using (var scope = app.Services.CreateScope())
{
    var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    await dbContext.Database.MigrateAsync();

    var seeder = scope.ServiceProvider.GetRequiredService<AppDbContextSeeder>();
    await seeder.SeedAsync();
}

app.UseForwardedHeaders();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI(options =>
        // Swagger "Try it out" has to satisfy the CSRF header check like the web client does.
        options.UseRequestInterceptor($"(request) => {{ request.headers['{CsrfHeaderMiddleware.HeaderName}'] = 'XMLHttpRequest'; return request; }}"));
}

app.UseMiddleware<RequestLogContextMiddleware>();
app.UseExceptionHandler();
app.UseMiddleware<SecurityHeadersMiddleware>();

if (app.Configuration.GetValue("Security:HttpsRedirection", false))
{
    app.UseHsts();
    app.UseHttpsRedirection();
}

app.UseCors("ApiCors");
app.UseRateLimiter();
app.UseMiddleware<CsrfHeaderMiddleware>();
app.UseAuthentication();
app.UseAuthorization();
app.UseMiddleware<PasswordChangeGuardMiddleware>();
app.MapControllers();

app.Run();
