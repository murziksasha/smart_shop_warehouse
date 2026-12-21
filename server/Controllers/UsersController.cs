using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SoftForTorg.Server.Auth;
using SoftForTorg.Server.Data;
using SoftForTorg.Server.Domain;
using SoftForTorg.Server.Services;
using SoftForTorg.Shared;

namespace SoftForTorg.Server.Controllers;

public record UserListItem(
    Guid Id,
    string Login,
    string DisplayName,
    string RoleCode,
    string RoleName,
    bool IsActive,
    DateTime? LastLoginAt = null,
    int TokenVersion = 0);
public record CreateUserRequest(string Login, string DisplayName, string Password, string RoleCode);
public record UpdateUserRequest(string DisplayName, string? Password, string RoleCode, bool IsActive);

[ApiController]
[Authorize]
[RequirePermission(Permissions.UsersManage)]
[Route("api/users")]
public class UsersController(AppDbContext db) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<List<UserListItem>>> List()
    {
        var users = await db.Users.Include(u => u.Role).OrderBy(u => u.Login).ToListAsync();
        return Ok(users.Select(u => new UserListItem(
            u.Id, u.Login, u.DisplayName, u.Role!.Code, u.Role.Name, u.IsActive,
            u.LastLoginAt, u.TokenVersion)).ToList());
    }

    [HttpGet("roles")]
    public async Task<ActionResult> Roles()
    {
        var roles = await db.Roles.OrderBy(r => r.Name)
            .Select(r => new { r.Id, r.Code, r.Name, Permissions = AuthService.ParsePermissions(r.PermissionsJson) })
            .ToListAsync();
        return Ok(roles);
    }

    [HttpPost]
    public async Task<ActionResult<UserListItem>> Create(
        [FromBody] CreateUserRequest request,
        [FromServices] IConfiguration config)
    {
        if (string.IsNullOrWhiteSpace(request.Login) || string.IsNullOrWhiteSpace(request.Password))
            return BadRequest(new { message = "Логін і пароль обов'язкові" });

        var enforce = config.GetValue("Security:EnforcePasswordPolicy", true);
        var pwdErr = PasswordPolicy.Validate(request.Password, allowWeakDev: !enforce);
        if (pwdErr is not null)
            return BadRequest(new { message = pwdErr });

        if (await db.Users.AnyAsync(u => u.Login == request.Login.Trim()))
            return BadRequest(new { message = "Такий логін уже існує" });

        var role = await db.Roles.FirstOrDefaultAsync(r => r.Code == request.RoleCode)
            ?? throw new InvalidOperationException("Роль не знайдено");

        if ((string.Equals(role.Code, SoftForTorg.Shared.Roles.Owner, StringComparison.OrdinalIgnoreCase)
             || string.Equals(role.Code, SoftForTorg.Shared.Roles.Admin, StringComparison.OrdinalIgnoreCase))
            && !User.IsOwnerOrAdmin())
            return Forbid();

        var user = new User
        {
            Login = request.Login.Trim(),
            DisplayName = request.DisplayName.Trim(),
            PasswordHash = BCrypt.Net.BCrypt.HashPassword(request.Password),
            RoleId = role.Id
        };
        db.Users.Add(user);
        await db.SaveChangesAsync();
        return Ok(new UserListItem(user.Id, user.Login, user.DisplayName, role.Code, role.Name, true, user.LastLoginAt, user.TokenVersion));
    }

    [HttpPut("{id:guid}")]
    public async Task<ActionResult<UserListItem>> Update(
        Guid id,
        [FromBody] UpdateUserRequest request,
        [FromServices] IConfiguration config)
    {
        var user = await db.Users.Include(u => u.Role).FirstOrDefaultAsync(u => u.Id == id);
        if (user is null) return NotFound();

        var role = await db.Roles.FirstOrDefaultAsync(r => r.Code == request.RoleCode)
            ?? throw new InvalidOperationException("Роль не знайдено");

        var targetPrivileged = string.Equals(user.Role?.Code, SoftForTorg.Shared.Roles.Owner, StringComparison.OrdinalIgnoreCase)
                               || string.Equals(user.Role?.Code, SoftForTorg.Shared.Roles.Admin, StringComparison.OrdinalIgnoreCase)
                               || string.Equals(role.Code, SoftForTorg.Shared.Roles.Owner, StringComparison.OrdinalIgnoreCase)
                               || string.Equals(role.Code, SoftForTorg.Shared.Roles.Admin, StringComparison.OrdinalIgnoreCase);
        if (targetPrivileged && !User.IsOwnerOrAdmin())
            return Forbid();

        user.DisplayName = request.DisplayName.Trim();
        user.RoleId = role.Id;
        var deactivated = user.IsActive && !request.IsActive;
        user.IsActive = request.IsActive;
        if (deactivated || !user.IsActive)
            user.TokenVersion++;
        if (!string.IsNullOrWhiteSpace(request.Password))
        {
            var enforce = config.GetValue("Security:EnforcePasswordPolicy", true);
            var pwdErr = PasswordPolicy.Validate(request.Password, allowWeakDev: !enforce);
            if (pwdErr is not null)
                return BadRequest(new { message = pwdErr });
            user.PasswordHash = BCrypt.Net.BCrypt.HashPassword(request.Password);
            user.MustChangePassword = false;
            user.TokenVersion++; // revoke existing sessions
        }

        await db.SaveChangesAsync();
        return Ok(new UserListItem(user.Id, user.Login, user.DisplayName, role.Code, role.Name, user.IsActive, user.LastLoginAt, user.TokenVersion));
    }
}
