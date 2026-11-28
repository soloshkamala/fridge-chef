
using System.Security.Claims;
using System.Diagnostics;
using FridgeChef.Api.Observability;
using FridgeChef.Api.Data;
using FridgeChef.Api.Data.Entities;
using FridgeChef.Api.Services;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace FridgeChef.Api.Features.Profiles;

public static class GetMyProfile
{
    public static RouteHandlerBuilder MapGetMyProfile(
        this RouteGroupBuilder group)
    {
        return group.MapGet("/me", async (
            ClaimsPrincipal user,
            FridgeChefDbContext db,
            CurrentUserService currentUser, ILoggerFactory loggerFactory) =>
        {
            var logger = loggerFactory.CreateLogger("FridgeChef.Auth.Profile");

            using var activity =
                AuthTelemetry.ActivitySource.StartActivity("Auth.GetMyProfile");

            activity?.SetTag("auth.method", "microsoft");

            var oid = user.FindFirst("oid")?.Value
                ?? user.FindFirst(
                    "http://schemas.microsoft.com/identity/claims/objectidentifier")?.Value;

            var tid = user.FindFirst("tid")?.Value
                ?? user.FindFirst(
                    "http://schemas.microsoft.com/identity/claims/tenantid")?.Value;

            if (string.IsNullOrWhiteSpace(oid) ||
                string.IsNullOrWhiteSpace(tid))
            {
                AuthLogger.MissingClaims(logger);
                activity?.SetTag("auth.result", "identity_unavailable");
                return Results.Unauthorized();
            }

            var email = user.FindFirst("preferred_username")?.Value
                ?? user.FindFirst("upn")?.Value
                ?? user.FindFirst(ClaimTypes.Upn)?.Value
                ?? user.FindFirst(ClaimTypes.Email)?.Value;

            if (string.IsNullOrWhiteSpace(email))
            {
                return Results.Problem(
                    "Microsoft account email is missing.",
                    statusCode: 400);
            }

            email = email.Trim().ToLowerInvariant();

            var name = user.FindFirst("name")?.Value
                ?? user.Identity?.Name
                ?? "";

            var dbUser = await db.Users.FirstOrDefaultAsync(
                x => x.EntraObjectId == oid &&
                     x.EntraTenantId == tid);

            if (dbUser is null)
            {
                var emailExists = await db.Users.AnyAsync(
                    x => x.Email == email);

                if (emailExists)
                {
                    AuthLogger.UserConflict(logger);
                    activity?.SetTag("auth.result", "email_conflict");

                    return Results.Conflict(
                        "An account with this email already exists.");
                }

                var parts = name.Split(
                    ' ',
                    2,
                    StringSplitOptions.RemoveEmptyEntries);

                dbUser = new User
                {
                    Email = email,
                    FirstName = parts.Length > 0 ? parts[0] : "",
                    LastName = parts.Length > 1 ? parts[1] : "",
                    EntraObjectId = oid,
                    EntraTenantId = tid
                };

                db.Users.Add(dbUser);

                try
                {
                    await db.SaveChangesAsync();

                    AuthLogger.UserCreated(logger);

                    activity?.SetTag("auth.provisioned", true);
                }
                catch (DbUpdateException ex)
                    when (ex.InnerException is PostgresException pg &&
                          pg.SqlState == PostgresErrorCodes.UniqueViolation)
                {
                    db.Entry(dbUser).State = EntityState.Detached;

                    dbUser = await db.Users.FirstOrDefaultAsync(
                        x => x.EntraObjectId == oid &&
                             x.EntraTenantId == tid);

                    if (dbUser is null)
                    {
                        AuthLogger.UserConflict(logger);
                        activity?.SetTag("auth.result", "email_conflict");

                        return Results.Conflict(
                            "An account with this email already exists.");
                    }
                }
            }

            var currentUserId =
                await currentUser.GetUserIdAsync(user);

            if (currentUserId is null)
            {
                AuthLogger.MissingClaims(logger);
                activity?.SetTag("auth.result", "identity_unavailable");
                return Results.Unauthorized();
            }

            var profile = await db.UserProfiles
                .AsNoTracking()
                .Where(p => p.UserId == currentUserId.Value)
                .Select(p => new ProfileDto(
                    p.Id,
                    (p.User.FirstName + " " + p.User.LastName).Trim(),
                    p.User.Email,
                    db.UserDiets
                        .Where(ud => ud.UserId == p.UserId)
                        .Select(ud => ud.Diet.Name)
                        .ToList(),
                    string.Join(", ",
                        db.UserFavoriteProducts
                            .Where(ufp => ufp.UserId == p.UserId)
                            .OrderBy(ufp => ufp.ProductId)
                            .Select(ufp => ufp.Product.Name)
                            .ToList())
                ))
                .FirstOrDefaultAsync();

            activity?.SetTag("auth.result", "success");
            activity?.SetStatus(ActivityStatusCode.Ok);

            return Results.Content(
     profile is null
         ? "null"
         : System.Text.Json.JsonSerializer.Serialize(profile),
     "application/json",
     System.Text.Encoding.UTF8,
     StatusCodes.Status200OK);
        })
        .RequireAuthorization("ApiRead");
    }
}


