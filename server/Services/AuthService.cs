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

public record LoginRequest(string Login, string Password, string? TotpCode = null);
public record LoginResponse(
    string? Token,
    UserDto? User,
    bool MustChangePassword = false,
    bool RequiresTwoFactor = false
);
public record ChangePasswordRequest(string CurrentPassword, string NewPassword);
public record UserDto(
    Guid Id,
    string Login,
    string DisplayName,
    string RoleCode,
    string RoleName,
    string[] Permissions,
    Guid? DefaultAccountingCenterId,
    bool MustChangePassword = false,
    bool TwoFactorEnabled = false
);

public class AuthService(AppDbContext db, JwtOptions jwt, IConfiguration config, SecretProtector secrets)
{
    public async Task<LoginResponse?> LoginAsync(LoginRequest request)
    {
        var user = await db.Users
            .Include(u => u.Role)
            .FirstOrDefaultAsync(u => u.Login == request.Login && u.IsActive);

        if (user is null || !BCrypt.Net.BCrypt.Verify(request.Password, user.PasswordHash))
            return null;

        // Wave 31–32: TOTP second factor or one-time recovery code
        if (user.TotpEnabled && !string.IsNullOrEmpty(user.TotpSecret))
        {
            if (string.IsNullOrWhiteSpace(request.TotpCode))
                return new LoginResponse(null, null, false, RequiresTwoFactor: true);

            var plain = secrets.Unprotect(user.TotpSecret) ?? user.TotpSecret;
            var codeOk = TotpService.Verify(plain, request.TotpCode!);
            if (!codeOk)
            {
                // Wave 32: try recovery code (XXXX-XXXX)
                if (!TryConsumeRecoveryCode(user, request.TotpCode!))
                    return null; // wrong code
                await db.SaveChangesAsync();
            }
        }

        var enforce = config.GetValue("Security:EnforcePasswordPolicy", true);
        // Auto-flag demo passwords when policy is enforced
        if (enforce && PasswordPolicy.IsDefaultDemoPassword(user.Login, request.Password) && !user.MustChangePassword)
        {
            user.MustChangePassword = true;
            await db.SaveChangesAsync();
        }

        // Wave 37: track last login
        user.LastLoginAt = DateTime.UtcNow;
        await db.SaveChangesAsync();

        var permissions = ParsePermissions(user.Role!.PermissionsJson);
        var token = CreateToken(user, permissions);
        var dto = ToDto(user, permissions);
        if (!enforce) dto = dto with { MustChangePassword = false };
        return new LoginResponse(token, dto, dto.MustChangePassword, false);
    }

    public async Task<object?> BeginTotpSetupAsync(Guid userId)
    {
        var user = await db.Users.FindAsync(userId);
        if (user is null) return null;
        var secret = TotpService.GenerateSecret();
        // store pending secret protected but not enabled until verify
        user.TotpSecret = secrets.Protect(secret);
        user.TotpEnabled = false;
        await db.SaveChangesAsync();
        var url = TotpService.BuildOtpAuthUrl("SoftForTorg", user.Login, secret);
        return new { secret, otpauthUrl = url, enabled = false };
    }

    public async Task<(bool Ok, string? Error, string[]? RecoveryCodes)> EnableTotpAsync(Guid userId, string code)
    {
        var user = await db.Users.FindAsync(userId);
        if (user is null) return (false, "Користувача не знайдено", null);
        if (string.IsNullOrEmpty(user.TotpSecret)) return (false, "Спочатку запустіть setup 2FA", null);
        var plain = secrets.Unprotect(user.TotpSecret) ?? user.TotpSecret;
        if (!TotpService.Verify(plain, code)) return (false, "Невірний код", null);
        user.TotpEnabled = true;
        var (codes, hashesJson) = GenerateRecoveryCodes(8);
        user.TotpRecoveryHashesJson = hashesJson;
        await db.SaveChangesAsync();
        return (true, null, codes);
    }

    public async Task<(bool Ok, string? Error)> DisableTotpAsync(Guid userId, string password, string? code)
    {
        var user = await db.Users.FindAsync(userId);
        if (user is null) return (false, "Користувача не знайдено");
        if (!BCrypt.Net.BCrypt.Verify(password, user.PasswordHash))
            return (false, "Невірний пароль");
        if (user.TotpEnabled && !string.IsNullOrEmpty(user.TotpSecret))
        {
            var plain = secrets.Unprotect(user.TotpSecret) ?? user.TotpSecret;
            var okCode = !string.IsNullOrWhiteSpace(code) && TotpService.Verify(plain, code!);
            var okRecovery = !okCode && !string.IsNullOrWhiteSpace(code) && TryConsumeRecoveryCode(user, code!);
            if (!okCode && !okRecovery)
                return (false, "Потрібен код 2FA або recovery");
        }
        user.TotpEnabled = false;
        user.TotpSecret = null;
        user.TotpRecoveryHashesJson = null;
        await db.SaveChangesAsync();
        return (true, null);
    }

    /// <summary>Wave 32: regenerate recovery codes (requires current TOTP).</summary>
    public async Task<(bool Ok, string? Error, string[]? Codes)> RegenerateRecoveryCodesAsync(Guid userId, string code)
    {
        var user = await db.Users.FindAsync(userId);
        if (user is null) return (false, "Користувача не знайдено", null);
        if (!user.TotpEnabled || string.IsNullOrEmpty(user.TotpSecret))
            return (false, "2FA вимкнено", null);
        var plain = secrets.Unprotect(user.TotpSecret) ?? user.TotpSecret;
        if (!TotpService.Verify(plain, code))
            return (false, "Невірний код 2FA", null);
        var (codes, hashesJson) = GenerateRecoveryCodes(8);
        user.TotpRecoveryHashesJson = hashesJson;
        await db.SaveChangesAsync();
        return (true, null, codes);
    }

    public async Task<object> TotpStatusAsync(Guid userId)
    {
        var user = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == userId);
        var remaining = 0;
        if (!string.IsNullOrEmpty(user?.TotpRecoveryHashesJson))
        {
            try
            {
                remaining = JsonSerializer.Deserialize<string[]>(user.TotpRecoveryHashesJson)?.Length ?? 0;
            }
            catch { /* ignore */ }
        }
        return new { enabled = user?.TotpEnabled == true, recoveryCodesRemaining = remaining };
    }

    static (string[] codes, string hashesJson) GenerateRecoveryCodes(int count)
    {
        var codes = new string[count];
        var hashes = new string[count];
        for (var i = 0; i < count; i++)
        {
            var raw = Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(4));
            codes[i] = $"{raw[..4]}-{raw[4..]}".ToLowerInvariant();
            hashes[i] = BCrypt.Net.BCrypt.HashPassword(NormalizeRecovery(codes[i]));
        }
        return (codes, JsonSerializer.Serialize(hashes));
    }

    static string NormalizeRecovery(string code) =>
        code.Trim().Replace(" ", "").Replace("-", "").ToLowerInvariant();

    bool TryConsumeRecoveryCode(User user, string code)
    {
        if (string.IsNullOrEmpty(user.TotpRecoveryHashesJson)) return false;
        string[]? hashes;
        try { hashes = JsonSerializer.Deserialize<string[]>(user.TotpRecoveryHashesJson); }
        catch { return false; }
        if (hashes is null || hashes.Length == 0) return false;

        var norm = NormalizeRecovery(code);
        // recovery codes are 8 hex chars (+ optional dash) — reject pure 6-digit TOTP-like
        if (norm.Length < 8) return false;

        for (var i = 0; i < hashes.Length; i++)
        {
            if (!BCrypt.Net.BCrypt.Verify(norm, hashes[i])) continue;
            var list = hashes.ToList();
            list.RemoveAt(i);
            user.TotpRecoveryHashesJson = list.Count == 0 ? null : JsonSerializer.Serialize(list);
            db.AuditLogs.Add(new AuditLog
            {
                UserId = user.Id,
                Action = "2fa.recovery_used",
                EntityType = "User",
                EntityId = user.Id.ToString(),
                Details = $"remaining={list.Count}"
            });
            return true;
        }
        return false;
    }

    public async Task<UserDto?> GetUserAsync(Guid userId)
    {
        var user = await db.Users.Include(u => u.Role).FirstOrDefaultAsync(u => u.Id == userId);
        if (user is null) return null;
        var dto = ToDto(user, ParsePermissions(user.Role!.PermissionsJson));
        if (!config.GetValue("Security:EnforcePasswordPolicy", true))
            dto = dto with { MustChangePassword = false };
        return dto;
    }

    public async Task<(bool Ok, string? Error, LoginResponse? Relogin)> ChangePasswordAsync(
        Guid userId, string currentPassword, string newPassword)
    {
        var user = await db.Users.Include(u => u.Role).FirstOrDefaultAsync(u => u.Id == userId);
        if (user is null) return (false, "Користувача не знайдено", null);

        if (!BCrypt.Net.BCrypt.Verify(currentPassword, user.PasswordHash))
            return (false, "Поточний пароль невірний", null);

        var enforce = config.GetValue("Security:EnforcePasswordPolicy", true);
        var pwdErr = PasswordPolicy.Validate(newPassword, allowWeakDev: !enforce);
        if (pwdErr is not null) return (false, pwdErr, null);

        if (string.Equals(currentPassword, newPassword, StringComparison.Ordinal))
            return (false, "Новий пароль має відрізнятися від поточного", null);

        if (PasswordPolicy.IsDefaultDemoPassword(user.Login, newPassword))
            return (false, "Не використовуйте демо-пароль", null);

        user.PasswordHash = BCrypt.Net.BCrypt.HashPassword(newPassword);
        user.MustChangePassword = false;
        user.TokenVersion++; // invalidate previous JWTs

        db.AuditLogs.Add(new AuditLog
        {
            UserId = user.Id,
            Action = "password.change",
            EntityType = "User",
            EntityId = user.Id.ToString(),
            Details = "Self-service password change"
        });
        await db.SaveChangesAsync();

        var permissions = ParsePermissions(user.Role!.PermissionsJson);
        var token = CreateToken(user, permissions);
        return (true, null, new LoginResponse(token, ToDto(user, permissions), false));
    }

    public async Task<int?> GetTokenVersionAsync(Guid userId)
    {
        return await db.Users.AsNoTracking()
            .Where(u => u.Id == userId && u.IsActive)
            .Select(u => (int?)u.TokenVersion)
            .FirstOrDefaultAsync();
    }

    public static UserDto ToDto(User user, string[] permissions) => new(
        user.Id,
        user.Login,
        user.DisplayName,
        user.Role!.Code,
        user.Role.Name,
        permissions,
        user.DefaultAccountingCenterId,
        user.MustChangePassword,
        user.TotpEnabled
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

    private string CreateToken(User user, string[] permissions) => CreateTokenPublic(user, permissions);

    /// <summary>Wave 33: shared JWT for WebAuthn login.</summary>
    public string CreateTokenPublic(User user, string[] permissions)
    {
        var claims = new List<Claim>
        {
            new(JwtRegisteredClaimNames.Sub, user.Id.ToString()),
            new(JwtRegisteredClaimNames.UniqueName, user.Login),
            new(ClaimTypes.Name, user.DisplayName),
            new(ClaimTypes.Role, user.Role!.Code),
            new("role_name", user.Role.Name),
            new("tv", user.TokenVersion.ToString())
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
