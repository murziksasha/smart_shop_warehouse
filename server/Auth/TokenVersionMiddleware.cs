using System.Security.Claims;
using SoftForTorg.Server.Services;

namespace SoftForTorg.Server.Auth;

/// <summary>
/// Rejects JWT when claim "tv" does not match User.TokenVersion (password change / revoke).
/// </summary>
public sealed class TokenVersionMiddleware(RequestDelegate next)
{
    public async Task InvokeAsync(HttpContext context, AuthService auth)
    {
        if (context.User.Identity?.IsAuthenticated == true)
        {
            var sub = context.User.FindFirstValue(ClaimTypes.NameIdentifier)
                      ?? context.User.FindFirstValue("sub");
            var tvClaim = context.User.FindFirstValue("tv");
            if (sub is not null && Guid.TryParse(sub, out var userId))
            {
                var current = await auth.GetTokenVersionAsync(userId);
                if (current is null)
                {
                    context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                    await context.Response.WriteAsJsonAsync(new { message = "Користувача деактивовано" });
                    return;
                }

                // Legacy tokens without tv: allow once (will re-login after password change)
                if (tvClaim is not null
                    && int.TryParse(tvClaim, out var tokenTv)
                    && tokenTv != current.Value)
                {
                    context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                    await context.Response.WriteAsJsonAsync(new
                    {
                        message = "Сесію анульовано (зміна пароля). Увійдіть знову."
                    });
                    return;
                }
            }
        }

        await next(context);
    }
}
