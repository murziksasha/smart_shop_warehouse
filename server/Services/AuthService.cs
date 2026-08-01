using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using SoftForTorg.Server.Data;
using SoftForTorg.Server.Domain;

namespace SoftForTorg.Server.Services;

public class JwtOptions
{
    public string Key { get; set; } = "SoftForTorg-Dev-Secret-Key-Change-In-Production-32+";
    public string Issuer { get; set; } = "SoftForTorg";
    public string Audience { get; set; } = "SoftForTorg.Web";
    public int ExpireHours { get; set; } = 12;
}

public record LoginRequest(string Login, string Password);
public record LoginResponse(string Token, UserDto User);
public record UserDto(
    Guid Id,
    string Login,
    string DisplayName,
    string RoleCode,
    string RoleName,
    string[] Permissions,
    Guid? DefaultAccountingCenterId
);

public class AuthService(AppDbContext db, JwtOptions jwt)
{
    public async Task<LoginResponse?> LoginAsync(LoginRequest request)
    {
        var user = await db.Users
            .Include(u => u.Role)
            .FirstOrDefaultAsync(u => u.Login == request.Login && u.IsActive);

        if (user is null || !BCrypt.Net.BCrypt.Verify(request.Password, user.PasswordHash))
            return null;

        var permissions = ParsePermissions(user.Role!.PermissionsJson);
        var token = CreateToken(user, permissions);
        return new LoginResponse(token, ToDto(user, permissions));
    }

    public async Task<UserDto?> GetUserAsync(Guid userId)
    {
        var user = await db.Users.Include(u => u.Role).FirstOrDefaultAsync(u => u.Id == userId);
        if (user is null) return null;
        return ToDto(user, ParsePermissions(user.Role!.PermissionsJson));
    }

    public static UserDto ToDto(User user, string[] permissions) => new(
        user.Id,
        user.Login,
        user.DisplayName,
        user.Role!.Code,
        user.Role.Name,
        permissions,
        user.DefaultAccountingCenterId
    );

    public static string[] ParsePermissions(string json)
    {
        try
        {
            return JsonSerializer.Deserialize<string[]>(json) ?? [];
        }
        catch
        {
            return [];
        }
    }

    private string CreateToken(User user, string[] permissions)
    {
        var claims = new List<Claim>
        {
            new(JwtRegisteredClaimNames.Sub, user.Id.ToString()),
            new(JwtRegisteredClaimNames.UniqueName, user.Login),
            new(ClaimTypes.Name, user.DisplayName),
            new(ClaimTypes.Role, user.Role!.Code),
            new("role_name", user.Role.Name)
        };
        foreach (var p in permissions)
            claims.Add(new Claim("perm", p));

        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwt.Key));
        var creds = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);
        var token = new JwtSecurityToken(
            issuer: jwt.Issuer,
            audience: jwt.Audience,
            claims: claims,
            expires: DateTime.UtcNow.AddHours(jwt.ExpireHours),
            signingCredentials: creds
        );
        return new JwtSecurityTokenHandler().WriteToken(token);
    }
}
