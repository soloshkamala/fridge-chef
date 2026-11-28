using System.Security.Claims;
using System.Diagnostics;
using FridgeChef.Api.Data;
using FridgeChef.Api.Data.Entities;
using FridgeChef.Api.Observability;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace FridgeChef.Api.Services;

public class CurrentUserService
{
    private readonly FridgeChefDbContext _db;
    private readonly ILogger<CurrentUserService> _logger;

    public CurrentUserService(
        FridgeChefDbContext db,
        ILogger<CurrentUserService> logger)
    {
        _db = db;
        _logger = logger;
    }

    public async Task<int?> GetUserIdAsync(ClaimsPrincipal user)
    {
        using var activity =
            AuthTelemetry.ActivitySource.StartActivity(
                "Auth.ResolveMicrosoftUser");

        activity?.SetTag("auth.method", "microsoft");

        if (user.Identity?.IsAuthenticated != true)
        {
            activity?.SetTag("auth.result", "unauthenticated");
            return null;
        }

        var oid = user.FindFirst("oid")?.Value
            ?? user.FindFirst(
                "http://schemas.microsoft.com/identity/claims/objectidentifier")?.Value;

        var tid = user.FindFirst("tid")?.Value
            ?? user.FindFirst(
                "http://schemas.microsoft.com/identity/claims/tenantid")?.Value;

        if (string.IsNullOrWhiteSpace(oid) ||
            string.IsNullOrWhiteSpace(tid))
        {
            AuthLogger.MissingClaims(_logger);

            activity?.SetTag("auth.result", "missing_claims");

            return null;
        }

        var existingUser = await _db.Users
            .AsNoTracking()
            .FirstOrDefaultAsync(x =>
                x.EntraObjectId == oid &&
                x.EntraTenantId == tid);

        if (existingUser != null)
        {
            activity?.SetTag("auth.result", "existing_user");
            activity?.SetStatus(ActivityStatusCode.Ok);

            return existingUser.Id;
        }

        using var provisioningActivity =
            AuthTelemetry.ActivitySource.StartActivity(
                "Auth.ProvisionMicrosoftUser");

        var email = user.FindFirst("preferred_username")?.Value
            ?? user.FindFirst("upn")?.Value
            ?? user.FindFirst(ClaimTypes.Upn)?.Value
            ?? user.FindFirst(ClaimTypes.Email)?.Value;

        if (string.IsNullOrWhiteSpace(email))
        {
            AuthLogger.MissingClaims(_logger);

            provisioningActivity?.SetTag(
                "auth.result", "missing_email");

            activity?.SetTag("auth.result", "missing_email");

            return null;
        }

        email = email.Trim().ToLowerInvariant();

        var emailExists = await _db.Users
            .AnyAsync(x => x.Email == email);

        if (emailExists)
        {
            AuthLogger.UserConflict(_logger);

            provisioningActivity?.SetTag(
                "auth.result", "email_conflict");

            activity?.SetTag("auth.result", "email_conflict");

            return null;
        }

        var name = user.FindFirst("name")?.Value
            ?? user.Identity?.Name
            ?? "";

        var parts = name.Split(
            ' ',
            2,
            StringSplitOptions.RemoveEmptyEntries);

        var newUser = new User
        {
            Email = email,
            FirstName = parts.Length > 0 ? parts[0] : "",
            LastName = parts.Length > 1 ? parts[1] : "",
            EntraObjectId = oid,
            EntraTenantId = tid
        };

        _db.Users.Add(newUser);

        try
        {
            await _db.SaveChangesAsync();

            AuthLogger.UserCreated(_logger);

            provisioningActivity?.SetTag(
                "auth.result", "user_created");

            provisioningActivity?.SetStatus(ActivityStatusCode.Ok);

            activity?.SetTag("auth.result", "user_created");
            activity?.SetStatus(ActivityStatusCode.Ok);

            return newUser.Id;
        }
        catch (DbUpdateException ex)
            when (ex.InnerException is PostgresException pg &&
                  pg.SqlState == PostgresErrorCodes.UniqueViolation)
        {
            _db.Entry(newUser).State = EntityState.Detached;

            var userId = await _db.Users
                .AsNoTracking()
                .Where(x =>
                    x.EntraObjectId == oid &&
                    x.EntraTenantId == tid)
                .Select(x => (int?)x.Id)
                .FirstOrDefaultAsync();

            if (userId is null)
            {
                AuthLogger.UserConflict(_logger);

                provisioningActivity?.SetTag(
                    "auth.result", "conflict");

                activity?.SetTag("auth.result", "conflict");
            }
            else
            {
                provisioningActivity?.SetTag(
                    "auth.result", "concurrent_creation");

                provisioningActivity?.SetStatus(ActivityStatusCode.Ok);

                activity?.SetTag(
                    "auth.result", "existing_user");

                activity?.SetStatus(ActivityStatusCode.Ok);
            }

            return userId;
        }
    }
}
