using System.Security.Claims;
using Krikbuzz.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Krikbuzz.Api.Controllers;

[ApiController, Route("api/push"), Authorize]
public sealed class PushController(WicketPushService push) : ControllerBase
{
    [HttpGet("key"), AllowAnonymous]
    public IActionResult Key() => push.Enabled ? Ok(new { publicKey = push.PublicKey }) : StatusCode(503, new { error = "Push is not configured." });
    [HttpPost("subscribe")]
    public async Task<IActionResult> Subscribe(PushRegistration registration)
    {
        if (!push.Enabled) return StatusCode(503);
        if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var user)) return Unauthorized();
        if (!WicketPushService.Valid(registration)) return BadRequest(new { error = "Unsupported push subscription." });
        await push.SaveAsync(user, registration);
        return Ok(new { subscribed = true });
    }
    [HttpDelete("subscribe")]
    public async Task<IActionResult> Unsubscribe()
    {
        if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var user)) return Unauthorized();
        await push.RemoveAsync(user);
        return Ok(new { subscribed = false });
    }
}
