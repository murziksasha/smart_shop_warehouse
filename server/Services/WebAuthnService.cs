using System.Text;
using System.Text.Json;
using Fido2NetLib;
using Fido2NetLib.Objects;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using SoftForTorg.Server.Data;
using SoftForTorg.Server.Domain;

namespace SoftForTorg.Server.Services;

/// <summary>Wave 33: WebAuthn / passkeys via Fido2NetLib.</summary>
public class WebAuthnService(AppDbContext db, AuthService auth, IConfiguration config, IHttpContextAccessor http, IMemoryCache cache)
{
    static readonly TimeSpan ChallengeTtl = TimeSpan.FromMinutes(5);
    static string RegKey(Guid userId) => $"webauthn:reg:{userId:N}";
    static string AssertKey(string challenge) => $"webauthn:assert:{challenge}";

    Fido2 CreateFido2()
    {
        var domain = config["WebAuthn:ServerDomain"]
                     ?? http.HttpContext?.Request.Host.Host
                     ?? "localhost";
        var origins = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var cfgOrigins = config.GetSection("WebAuthn:Origins").Get<string[]>();
        if (cfgOrigins is { Length: > 0 })
        {
            foreach (var o in cfgOrigins) origins.Add(o.TrimEnd('/'));
        }
        else
        {
            var req = http.HttpContext?.Request;
            if (req is not null)
                origins.Add($"{req.Scheme}://{req.Host}");
            origins.Add("http://localhost:5173");
            origins.Add("http://127.0.0.1:5173");
            origins.Add("http://localhost:5080");
            origins.Add("http://127.0.0.1:5080");
        }

        return new Fido2(new Fido2Configuration
        {
            ServerDomain = domain,
            ServerName = config["WebAuthn:ServerName"] ?? "SoftForTorg",
            Origins = origins,
            TimestampDriftTolerance = 300_000
        });
    }

    public async Task<object> ListAsync(Guid userId)
    {
        var list = await db.WebAuthnCredentials.AsNoTracking()
            .Where(c => c.UserId == userId)
            .OrderByDescending(c => c.CreatedAt)
            .Select(c => new
            {
                c.Id,
                c.Nickname,
                c.CredType,
                c.CreatedAt,
                c.LastUsedAt,
                credentialId = c.CredentialId
            })
            .ToListAsync();
        return list;
    }

    public async Task<object> BeginRegistrationAsync(Guid userId, string? nickname)
    {
        var user = await db.Users.Include(u => u.Role).FirstOrDefaultAsync(u => u.Id == userId)
                   ?? throw new InvalidOperationException("Користувача не знайдено");

        var existing = await db.WebAuthnCredentials.Where(c => c.UserId == userId).ToListAsync();
        var existingKeys = existing.Select(c => new PublicKeyCredentialDescriptor(Base64Url.Decode(c.CredentialId))).ToList();

        var fidoUser = new Fido2User
        {
            Id = Encoding.UTF8.GetBytes(user.Id.ToString()),
            Name = user.Login,
            DisplayName = user.DisplayName
        };

        var fido2 = CreateFido2();
        var options = fido2.RequestNewCredential(
            fidoUser,
            existingKeys,
            new AuthenticatorSelection
            {
                RequireResidentKey = false,
                UserVerification = UserVerificationRequirement.Preferred
            },
            AttestationConveyancePreference.None);

        cache.Set(RegKey(userId), options, ChallengeTtl);
        // ToJson() encodes challenge/user.id as base64url for browsers
        using var doc = JsonDocument.Parse(options.ToJson());
        return new
        {
            options = doc.RootElement.Clone(),
            nickname = nickname ?? "Passkey"
        };
    }

    public async Task<object> CompleteRegistrationAsync(Guid userId, JsonElement attestationResponse, string? nickname)
    {
        var key = RegKey(userId);
        if (!cache.TryGetValue(key, out CredentialCreateOptions? options) || options is null)
            throw new InvalidOperationException("Немає активного challenge реєстрації");
        cache.Remove(key);

        var fido2 = CreateFido2();
        var attestation = JsonSerializer.Deserialize<AuthenticatorAttestationRawResponse>(attestationResponse.GetRawText())
                          ?? throw new InvalidOperationException("Невірний attestation payload");

        var result = await fido2.MakeNewCredentialAsync(attestation, options, async (args, ct) =>
        {
            var id = Base64Url.Encode(args.CredentialId);
            return !await db.WebAuthnCredentials.AnyAsync(c => c.CredentialId == id, ct);
        });

        if (result.Result is null)
            throw new InvalidOperationException(result.ErrorMessage ?? "Помилка реєстрації passkey");

        var cred = result.Result;
        var entity = new WebAuthnCredential
        {
            UserId = userId,
            CredentialId = Base64Url.Encode(cred.CredentialId),
            PublicKey = Convert.ToBase64String(cred.PublicKey),
            SignatureCounter = cred.Counter,
            CredType = cred.CredType,
            AaGuid = cred.Aaguid.ToString(),
            Nickname = string.IsNullOrWhiteSpace(nickname) ? "Passkey" : nickname.Trim()
        };
        db.WebAuthnCredentials.Add(entity);
        await db.SaveChangesAsync();
        return new { entity.Id, entity.Nickname, entity.CreatedAt };
    }

    public async Task<object> BeginAssertionAsync(string? login)
    {
        List<PublicKeyCredentialDescriptor> allowed;
        if (!string.IsNullOrWhiteSpace(login))
        {
            var user = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Login == login.Trim() && u.IsActive);
            var creds = user is null
                ? []
                : await db.WebAuthnCredentials.Where(c => c.UserId == user.Id).ToListAsync();
            if (creds.Count == 0)
                throw new InvalidOperationException("Passkey не знайдено або користувача деактивовано");
            allowed = creds.Select(c => new PublicKeyCredentialDescriptor(Base64Url.Decode(c.CredentialId))).ToList();
        }
        else
        {
            // discoverable: empty allowCredentials
            allowed = [];
        }

        var fido2 = CreateFido2();
        var options = fido2.GetAssertionOptions(allowed, UserVerificationRequirement.Preferred);
        var challengeKey = Base64Url.Encode(options.Challenge);
        cache.Set(AssertKey(challengeKey), options, ChallengeTtl);
        using var doc = JsonDocument.Parse(options.ToJson());
        return doc.RootElement.Clone();
    }

    public async Task<LoginResponse> CompleteAssertionAsync(JsonElement assertionResponse)
    {
        var assertion = JsonSerializer.Deserialize<AuthenticatorAssertionRawResponse>(assertionResponse.GetRawText())
                        ?? throw new InvalidOperationException("Невірний assertion payload");

        var credId = Base64Url.Encode(assertion.Id);
        var stored = await db.WebAuthnCredentials.Include(c => c.User).ThenInclude(u => u!.Role)
            .FirstOrDefaultAsync(c => c.CredentialId == credId)
            ?? throw new InvalidOperationException("Невідомий passkey");

        if (stored.User is null || !stored.User.IsActive)
            throw new InvalidOperationException("Користувача деактивовано");

        AssertionOptions? options = null;
        var clientJson = Encoding.UTF8.GetString(assertion.Response.ClientDataJson);
        using (var doc = JsonDocument.Parse(clientJson))
        {
            if (doc.RootElement.TryGetProperty("challenge", out var ch))
            {
                var chStr = ch.GetString();
                if (!string.IsNullOrWhiteSpace(chStr))
                {
                    var cacheKey = AssertKey(chStr);
                    if (cache.TryGetValue(cacheKey, out AssertionOptions? opt))
                    {
                        cache.Remove(cacheKey);
                        options = opt;
                    }
                }
            }
        }

        if (options is null)
            throw new InvalidOperationException("Немає активного challenge входу");

        var fido2 = CreateFido2();
        var pubKey = Convert.FromBase64String(stored.PublicKey);
        var result = await fido2.MakeAssertionAsync(
            assertion,
            options,
            pubKey,
            (uint)Math.Max(0, stored.SignatureCounter),
            (args, ct) =>
            {
                var id = Base64Url.Encode(args.CredentialId);
                return Task.FromResult(id == stored.CredentialId && stored.User.IsActive);
            });

        stored.SignatureCounter = result.Counter;
        stored.LastUsedAt = DateTime.UtcNow;
        await db.SaveChangesAsync();

        var user = stored.User!;
        var permissions = AuthService.ParsePermissions(user.Role!.PermissionsJson);
        // Reuse AuthService token creation via GetUser + manual login path
        var dto = AuthService.ToDto(user, permissions);
        var token = CreateTokenLikeAuth(user, permissions);
        return new LoginResponse(token, dto, user.MustChangePassword, false);
    }

    public async Task DeleteAsync(Guid userId, Guid credentialId)
    {
        var c = await db.WebAuthnCredentials.FirstOrDefaultAsync(x => x.Id == credentialId && x.UserId == userId)
                ?? throw new InvalidOperationException("Ключ не знайдено");
        db.WebAuthnCredentials.Remove(c);
        await db.SaveChangesAsync();
    }

    string CreateTokenLikeAuth(User user, string[] permissions)
    {
        // Delegate through a minimal re-login by generating JWT same as AuthService — inject JwtOptions via field
        // We use AuthService pattern: call private via public GetUser is not enough.
        // Use AuthService.Login after dummy — cleaner: expose CreateToken on AuthService.
        return auth.CreateTokenPublic(user, permissions);
    }
}
