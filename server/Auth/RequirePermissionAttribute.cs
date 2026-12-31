using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace SoftForTorg.Server.Auth;

/// <summary>
/// Перевіряє claim "perm" у JWT. Достатньо будь-якого з перелічених permissions (OR).
/// Кілька атрибутів на методі — кожен перевіряється окремо (AND між атрибутами).
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, AllowMultiple = true)]
public sealed class RequirePermissionAttribute : Attribute, IAuthorizationFilter
{
    public string[] Allowed { get; }

    public RequirePermissionAttribute(params string[] permissions)
    {
        Allowed = permissions is { Length: > 0 }
            ? permissions
            : throw new ArgumentException("At least one permission required", nameof(permissions));
    }

    public void OnAuthorization(AuthorizationFilterContext context)
    {
        var user = context.HttpContext.User;
        if (user.Identity?.IsAuthenticated != true)
        {
            context.Result = new UnauthorizedResult();
            return;
        }

        // Owner / admin roles always pass (role claim from JWT).
        var role = user.FindFirst(System.Security.Claims.ClaimTypes.Role)?.Value
                   ?? user.FindFirst("role")?.Value;
        if (string.Equals(role, SoftForTorg.Shared.Roles.Owner, StringComparison.OrdinalIgnoreCase)
            || string.Equals(role, SoftForTorg.Shared.Roles.Admin, StringComparison.OrdinalIgnoreCase))
            return;

        var perms = user.FindAll("perm").Select(c => c.Value).ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (perms.Count == 0 || !Allowed.Any(p => perms.Contains(p)))
        {
            context.Result = new ObjectResult(new { message = $"Немає права: {string.Join(" | ", Allowed)}" })
            {
                StatusCode = StatusCodes.Status403Forbidden
            };
        }
    }
}

public static class UserClaimsExtensions
{
    public static bool IsOwnerOrAdmin(this System.Security.Claims.ClaimsPrincipal user)
    {
        var role = user.FindFirst(System.Security.Claims.ClaimTypes.Role)?.Value
                   ?? user.FindFirst("role")?.Value;
        return string.Equals(role, SoftForTorg.Shared.Roles.Owner, StringComparison.OrdinalIgnoreCase)
               || string.Equals(role, SoftForTorg.Shared.Roles.Admin, StringComparison.OrdinalIgnoreCase);
    }

    public static bool HasPermission(this System.Security.Claims.ClaimsPrincipal user, string permission)
    {
        if (user.IsOwnerOrAdmin()) return true;
        return user.FindAll("perm").Any(c => string.Equals(c.Value, permission, StringComparison.OrdinalIgnoreCase));
    }

    public static async Task<bool> CanAccessCenterAsync(
        this System.Security.Claims.ClaimsPrincipal user,
        SoftForTorg.Server.Data.AppDbContext db,
        Guid userId,
        Guid centerId,
        string? elevatedPermission = null)
    {
        if (user.IsOwnerOrAdmin()) return true;
        if (elevatedPermission is not null && user.HasPermission(elevatedPermission)) return true;
        var assigned = await Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.FirstOrDefaultAsync(
            db.Users.Where(u => u.Id == userId).Select(u => u.DefaultAccountingCenterId));
        return assigned is null || assigned == centerId;
    }

    public static async Task<bool> CanMutateShiftAsync(
        this System.Security.Claims.ClaimsPrincipal user,
        SoftForTorg.Server.Data.AppDbContext db,
        Guid userId,
        SoftForTorg.Server.Domain.CashShift shift,
        string? elevatedPermission = null)
    {
        if (user.IsOwnerOrAdmin()) return true;
        if (elevatedPermission is not null && user.HasPermission(elevatedPermission)) return true;
        var assigned = await Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.FirstOrDefaultAsync(
            db.Users.Where(u => u.Id == userId).Select(u => u.DefaultAccountingCenterId));
        if (assigned is not null) return assigned == shift.AccountingCenterId;
        return shift.OpenedByUserId == userId;
    }
}
