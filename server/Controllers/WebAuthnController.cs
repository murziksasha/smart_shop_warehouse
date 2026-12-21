using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SoftForTorg.Server.Services;

namespace SoftForTorg.Server.Controllers;

[ApiController]
[Route("api/webauthn")]
public class WebAuthnController(WebAuthnService webAuthn, LoginRateLimiter rateLimiter) : ControllerBase
{
    private string RateKey(string scope, string? login = null)
        => $"{HttpContext.Connection.RemoteIpAddress}|webauthn:{scope}:{login?.Trim() ?? "*"}";

    private ActionResult? CheckThrottle(string key)
    {
        var (allowed, retryAfter) = rateLimiter.Check(key);
        if (allowed) return null;
        Response.Headers.RetryAfter = retryAfter?.ToString() ?? "900";
        return StatusCode(StatusCodes.Status429TooManyRequests, new
        {
            message = "Забагато спроб входу. Спробуйте пізніше.",
            retryAfterSeconds = retryAfter
        });
    }
    [HttpGet("credentials")]
    [Authorize]
    public async Task<ActionResult> List()
    {
        var uid = GetUserId();
        if (uid is null) return Unauthorized();
        return Ok(await webAuthn.ListAsync(uid.Value));
    }

    [HttpPost("register/options")]
    [Authorize]
    public async Task<ActionResult> RegisterOptions([FromBody] NicknameBody? body)
    {
        var uid = GetUserId();
        if (uid is null) return Unauthorized();
        try
        {
            return Ok(await webAuthn.BeginRegistrationAsync(uid.Value, body?.Nickname));
        }
        catch (Exception ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    [HttpPost("register")]
    [Authorize]
    public async Task<ActionResult> Register([FromBody] WebAuthnRegisterBody body)
    {
        var uid = GetUserId();
        if (uid is null) return Unauthorized();
        try
        {
            return Ok(await webAuthn.CompleteRegistrationAsync(uid.Value, body.Attestation, body.Nickname));
        }
        catch (Exception ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    [HttpPost("login/options")]
    [AllowAnonymous]
    public async Task<ActionResult> LoginOptions([FromBody] LoginOptionsBody? body)
    {
        var key = RateKey("opts", body?.Login);
        if (CheckThrottle(key) is { } limited) return limited;
        try
        {
            return Ok(await webAuthn.BeginAssertionAsync(body?.Login));
        }
        catch (Exception ex)
        {
            rateLimiter.RecordFailure(key);
            return BadRequest(new { message = ex.Message });
        }
    }

    [HttpPost("login")]
    [AllowAnonymous]
    public async Task<ActionResult> Login([FromBody] WebAuthnLoginBody body)
    {
        var key = RateKey("assert");
        if (CheckThrottle(key) is { } limited) return limited;
        try
        {
            var res = await webAuthn.CompleteAssertionAsync(body.Assertion);
            rateLimiter.Reset(key);
            return Ok(res);
        }
        catch (Exception ex)
        {
            rateLimiter.RecordFailure(key);
            return BadRequest(new { message = ex.Message });
        }
    }

    [HttpDelete("credentials/{id:guid}")]
    [Authorize]
    public async Task<ActionResult> Delete(Guid id)
    {
        var uid = GetUserId();
        if (uid is null) return Unauthorized();
        try
        {
            await webAuthn.DeleteAsync(uid.Value, id);
            return NoContent();
        }
        catch (Exception ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    Guid? GetUserId()
    {
        var id = User.FindFirstValue(ClaimTypes.NameIdentifier)
                 ?? User.FindFirstValue("sub");
        return id is not null && Guid.TryParse(id, out var userId) ? userId : null;
    }

    public record NicknameBody(string? Nickname);
    public record LoginOptionsBody(string? Login);
    public record WebAuthnRegisterBody(JsonElement Attestation, string? Nickname);
    public record WebAuthnLoginBody(JsonElement Assertion);
}
