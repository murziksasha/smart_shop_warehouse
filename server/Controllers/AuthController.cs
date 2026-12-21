using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SoftForTorg.Server.Services;

namespace SoftForTorg.Server.Controllers;

[ApiController]
[Route("api/auth")]
public class AuthController(AuthService auth, LoginRateLimiter rateLimiter) : ControllerBase
{
    [HttpPost("login")]
    [AllowAnonymous]
    public async Task<ActionResult<LoginResponse>> Login([FromBody] LoginRequest request)
    {
        if (request is null || string.IsNullOrWhiteSpace(request.Login))
            return BadRequest(new { message = "Логін обов'язковий" });

        var ip = HttpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown";
        var clientKey = $"{ip}|{request.Login.Trim()}";
        var ipKey = $"{ip}|*";
        var (allowed, retryAfter) = rateLimiter.Check(clientKey);
        if (allowed) (allowed, retryAfter) = rateLimiter.Check(ipKey);
        if (!allowed)
        {
            Response.Headers.RetryAfter = retryAfter?.ToString() ?? "900";
            return StatusCode(StatusCodes.Status429TooManyRequests, new
            {
                message = "Забагато спроб входу. Спробуйте пізніше.",
                retryAfterSeconds = retryAfter
            });
        }

        var result = await auth.LoginAsync(request);
        if (result is null)
        {
            rateLimiter.RecordFailure(clientKey);
            rateLimiter.RecordFailure(ipKey);
            return Unauthorized(new { message = "Невірний логін, пароль або код 2FA" });
        }

        if (result.RequiresTwoFactor)
        {
            // password ok — do not burn rate limit hard; still mild failure record optional
            return Ok(result);
        }

        rateLimiter.Reset(clientKey);
        rateLimiter.Reset(ipKey);
        return Ok(result);
    }

    /// <summary>Wave 31: start TOTP enrollment (returns base32 secret + otpauth URL).</summary>
    [HttpPost("2fa/setup")]
    [Authorize]
    public async Task<ActionResult> TotpSetup()
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();
        var setup = await auth.BeginTotpSetupAsync(userId.Value);
        return setup is null ? NotFound() : Ok(setup);
    }

    [HttpPost("2fa/enable")]
    [Authorize]
    public async Task<ActionResult> TotpEnable([FromBody] TotpCodeBody body)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();
        var (ok, err, codes) = await auth.EnableTotpAsync(userId.Value, body?.Code ?? "");
        return ok
            ? Ok(new { enabled = true, recoveryCodes = codes })
            : BadRequest(new { message = err });
    }

    /// <summary>Wave 32: regenerate one-time recovery codes (shows plaintext once).</summary>
    [HttpPost("2fa/recovery-codes")]
    [Authorize]
    public async Task<ActionResult> TotpRecoveryCodes([FromBody] TotpCodeBody body)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();
        var (ok, err, codes) = await auth.RegenerateRecoveryCodesAsync(userId.Value, body?.Code ?? "");
        return ok
            ? Ok(new { recoveryCodes = codes })
            : BadRequest(new { message = err });
    }

    [HttpPost("2fa/disable")]
    [Authorize]
    public async Task<ActionResult> TotpDisable([FromBody] TotpDisableBody body)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();
        var (ok, err) = await auth.DisableTotpAsync(userId.Value, body?.Password ?? "", body?.Code);
        return ok ? Ok(new { enabled = false }) : BadRequest(new { message = err });
    }

    [HttpGet("2fa/status")]
    [Authorize]
    public async Task<ActionResult> TotpStatus()
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();
        return Ok(await auth.TotpStatusAsync(userId.Value));
    }

    public record TotpCodeBody(string? Code);
    public record TotpDisableBody(string? Password, string? Code);

    [HttpGet("me")]
    [Authorize]
    public async Task<ActionResult<UserDto>> Me()
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();

        var user = await auth.GetUserAsync(userId.Value);
        return user is null ? NotFound() : Ok(user);
    }

    /// <summary>Self-service password change for any authenticated user.</summary>
    [HttpPost("change-password")]
    [Authorize]
    public async Task<ActionResult<LoginResponse>> ChangePassword([FromBody] ChangePasswordRequest request)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();
        if (request is null)
            return BadRequest(new { message = "Тіло запиту обов'язкове" });

        var (ok, error, relogin) = await auth.ChangePasswordAsync(
            userId.Value, request.CurrentPassword, request.NewPassword);
        if (!ok)
            return BadRequest(new { message = error });
        return Ok(relogin);
    }

    private Guid? GetUserId()
    {
        var id = User.FindFirstValue(ClaimTypes.NameIdentifier)
                 ?? User.FindFirstValue("sub");
        return id is not null && Guid.TryParse(id, out var userId) ? userId : null;
    }
}
