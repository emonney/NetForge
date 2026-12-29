using System.Security.Claims;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using NetForge.Server.Data;
using NetForge.Server.Platform.Authorization;
using NetForge.Server.Platform.Errors;
using NetForge.Server.Platform.Features;
using NetForge.Server.Platform.Filters;
using NetForge.Server.Platform.MultiTenancy;

namespace NetForge.Server.Features.Comments;

/// <summary>
/// Comments on a record, keyed by <c>(entityType, entityId)</c> — the same coordinate the audit timeline
/// uses, so a record's detail page shows discussion next to history. A thread is exactly as private as its
/// record: reading, posting, and looking up people to mention all need the permission that reading the
/// record needs (its <see cref="CommentTarget"/>), and the record must exist in the caller's tenant. Deleting
/// is allowed for the author or anyone with <c>comments.moderate</c>. <c>@mentions</c> notify the named
/// members of this tenant (by display name, username, or email local-part) with a deep link to the record;
/// somebody who can't read the record learns that they were mentioned, and nothing of what was said.
/// </summary>
public sealed partial class CommentEndpoints : IFeatureEndpoints
{
    // Letters of every alphabet: people are called José and 李娜 too. Both clients highlight by the same rule.
    [GeneratedRegex(@"@([\p{L}\p{M}\p{N}._-]+)")]
    private static partial Regex MentionPattern();

    [GeneratedRegex(@"[^\p{L}\p{M}\p{N}._-]+")]
    private static partial Regex NotInAMention();

    public void Map(IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/comments")
            .WithTags("Comments")
            .RequireAuthorization()
            .AddEndpointFilter<ValidationFilter>()
            .AddEndpointFilter<PerformanceFilter>();

        group.MapGet("/mentionable", Mentionable);
        group.MapGet("/{entityType}/{entityId}", List);
        group.MapPost("/{entityType}/{entityId}", Create).AddEndpointFilter<TransactionFilter>();
        group.MapDelete("/{id:int}", Delete).AddEndpointFilter<TransactionFilter>();
    }

    private static async Task<IResult> List(
        string entityType, string entityId, CommentTargetCatalog targets, AppDbContext db, HttpContext http,
        CancellationToken ct)
    {
        await RequireReadableAsync(entityType, entityId, targets, db, http, ct);
        var me = http.User.FindFirstValue(ClaimTypes.NameIdentifier);
        var canModerate = Can(http, CommentPermissions.Moderate);

        var comments = await db.Set<Comment>().AsNoTracking()
            .Where(c => c.EntityType == entityType && c.EntityId == entityId)
            .OrderByDescending(c => c.CreatedAt)
            .ToListAsync(ct);

        var authorIds = comments.Select(c => c.AuthorId).Distinct().ToList();
        var avatars = authorIds.Count == 0
            ? new Dictionary<string, string?>()
            : await db.Set<AppUser>().AsNoTracking()
                .Where(u => authorIds.Contains(u.Id))
                .ToDictionaryAsync(u => u.Id, u => u.AvatarUrl, ct);

        var dtos = comments
            .Select(c => c.ToDto(canModerate || c.AuthorId == me, avatars.GetValueOrDefault(c.AuthorId)))
            .ToList();
        return Results.Ok(dtos);
    }

    private static async Task<IResult> Create(
        string entityType, string entityId, CreateCommentRequest req,
        CommentTargetCatalog targets, AppDbContext db, UserManager<AppUser> users, ITenantContext tenant,
        HttpContext http, CancellationToken ct)
    {
        await RequireReadableAsync(entityType, entityId, targets, db, http, ct);
        var author = await users.GetUserAsync(http.User) ?? throw new UnauthorizedException("Sign in to comment.");
        var authorName = author.DisplayName ?? author.Email ?? author.UserName ?? "Unknown";

        var comment = new Comment
        {
            EntityType = entityType,
            EntityId = entityId,
            AuthorId = author.Id,
            AuthorName = authorName,
            Body = req.Body.Trim(),
            CreatedAt = DateTimeOffset.UtcNow,
        };
        db.Add(comment);
        await db.SaveChangesAsync(ct);


        return Results.Created($"/api/comments/{comment.Id}", comment.ToDto(canDelete: true, author.AvatarUrl));
    }

    private static async Task<IResult> Delete(int id, AppDbContext db, HttpContext http, CancellationToken ct)
    {
        var me = http.User.FindFirstValue(ClaimTypes.NameIdentifier);
        var comment = await db.Set<Comment>().FirstOrDefaultAsync(c => c.Id == id, ct)
            ?? throw new NotFoundException("Comment", id);

        if (comment.AuthorId != me && !Can(http, CommentPermissions.Moderate))
            throw new ForbiddenException("You can only delete your own comments.");

        db.Remove(comment);
        await db.SaveChangesAsync(ct);
        return Results.NoContent();
    }

    // The composer's @mention autocomplete: members of this tenant, offered only to someone who can read the
    // record being discussed — otherwise it is a people directory open to anyone who can sign up.
    private static async Task<IResult> Mentionable(
        string entityType, string entityId, string? q, CommentTargetCatalog targets, AppDbContext db,
        ITenantContext tenant, HttpContext http, CancellationToken ct)
    {
        await RequireReadableAsync(entityType, entityId, targets, db, http, ct);
        var me = http.User.FindFirstValue(ClaimTypes.NameIdentifier);
        var query = MembersOf(db, tenant.TenantId).Where(u => u.Id != me);
        if (!string.IsNullOrWhiteSpace(q))
        {
            var term = q.Trim().ToLowerInvariant(); // case-insensitive match (lower() both sides)
            query = query.Where(u =>
                (u.DisplayName != null && u.DisplayName.ToLower().Contains(term)) ||
                (u.Email != null && u.Email.ToLower().Contains(term)) ||
                (u.UserName != null && u.UserName.ToLower().Contains(term)));
        }

        var matches = await query
            .OrderBy(u => u.DisplayName ?? u.Email)
            .Take(8)
            .Select(u => new { u.Id, u.DisplayName, u.Email, u.AvatarUrl })
            .ToListAsync(ct);

        var dtos = matches
            .Select(u => new MentionableUserDto(u.Id, u.DisplayName ?? u.Email ?? "User", MentionToken(u.DisplayName, u.Email), u.AvatarUrl))
            .ToList();
        return Results.Ok(dtos);
    }


    // The single token the composer inserts after "@" (display name without spaces, else email local-part).
    private static string MentionToken(string? displayName, string? email) =>
        AsToken(displayName) is { Length: > 0 } name ? name
        : AsToken(email?.Split('@')[0]) is { Length: > 0 } address ? address
        : "user";

    private static string AsToken(string? name) => NotInAMention().Replace(name ?? "", "");

    // Every token a user could be mentioned by (lower-cased), so resolution tolerates which one was typed.
    private static IEnumerable<string> MentionTokens(string? displayName, string? email, string? userName)
    {
        if (!string.IsNullOrWhiteSpace(displayName))
            yield return AsToken(displayName).ToLowerInvariant();
        if (!string.IsNullOrWhiteSpace(email))
            yield return AsToken(email.Split('@')[0]).ToLowerInvariant();
        if (!string.IsNullOrWhiteSpace(userName))
            yield return AsToken(userName).ToLowerInvariant();
    }

    private static async Task RequireReadableAsync(
        string entityType, string entityId, CommentTargetCatalog targets, AppDbContext db, HttpContext http,
        CancellationToken ct)
    {
        var target = targets.Find(entityType) ?? throw new NotFoundException($"'{entityType}' records have no discussion.");
        if (!Can(http, target.ReadPermission))
            throw new ForbiddenException("You can't see this record, so you can't see or join its discussion.");
        // Under the tenant filter, so another tenant's record reads as missing.
        if (!await target.ExistsAsync(db, entityId, ct)) throw new NotFoundException(entityType, entityId);
    }

    // People in this tenant: anyone holding a role in it, plus anyone whose active tenant it is. Users are a
    // global table (one account, many tenants), so nothing filters them by tenant on its own.
    private static IQueryable<AppUser> MembersOf(AppDbContext db, string tenantId) =>
        db.Set<AppUser>().AsNoTracking().Where(u =>
            u.TenantId == tenantId || db.Set<TenantUserRole>().Any(r => r.UserId == u.Id && r.TenantId == tenantId));

    private static bool Can(HttpContext http, string permission) =>
        PermissionClaims.Satisfies(http.User.FindAll(PermissionClaims.ClaimType).Select(c => c.Value), permission);
}
