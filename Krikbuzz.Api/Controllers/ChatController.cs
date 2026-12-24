using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Krikbuzz.Api.Data;
using Krikbuzz.Api.DTOs;
using Krikbuzz.Api.Models;
using Krikbuzz.Api.Services;
using Krikbuzz.Api.WebSockets;

namespace Krikbuzz.Api.Controllers;

[ApiController]
[Route("api/matches/{id}/chat")]
public sealed class ChatController(
    AppDbContext db,
    ChatRateLimiter limiter,
    MatchSocketHub hub,
    AiModerationService moderation)
    : ControllerBase
{
    [HttpGet]
    [AllowAnonymous]
    public async Task<IActionResult> Get(
        string id,
        CancellationToken ct)
    {
        if (!await db.Matches.AnyAsync(
            m => m.Id == id, ct))
            return NotFound();

        var messages = await db.ChatMessages
            .AsNoTracking()
            .Where(m => m.MatchId == id)
            .OrderByDescending(m => m.CreatedAt)
            .Take(100)
            .ToListAsync(ct);

        return Ok(new
        {
            messages = messages
                .OrderBy(m => m.CreatedAt)
        });
    }

    [HttpPost]
    [Authorize(Roles = "fan")]
    public async Task<IActionResult> Post(
        string id,
        ChatRequest request,
        CancellationToken ct)
    {
        if (!Guid.TryParse(
            User.FindFirstValue(
                ClaimTypes.NameIdentifier),
            out var userId))
            return Unauthorized();

        var text = request.Text.Trim();

        if (text.Length is < 1 or > 500)
            return BadRequest(new
            {
                error = "Message must contain 1 to 500 characters."
            });

        if (!await db.Matches.AnyAsync(
            m => m.Id == id, ct))
            return NotFound();

        bool allowed;
        try { allowed = await limiter.TryAcquireAsync(userId); }
        catch (StackExchange.Redis.RedisException)
        {
            return StatusCode(503, new { error = "Chat rate limiter temporarily unavailable." });
        }
        if (!allowed)
        {
            Response.Headers["Retry-After"] = "10";

            return StatusCode(429, new
            {
                error = "Maximum 5 messages per 10 seconds."
            });
        }

        var user = await db.Users
            .AsNoTracking()
            .SingleOrDefaultAsync(
                u => u.Id == userId, ct);

        if (user is null)
            return Unauthorized();

        if (AiPrivacyService
            .ContainsPersonalInformation(text))
        {
            return UnprocessableEntity(new
            {
                error = "Please do not share personal or sensitive information."
            });
        }

        var decision = await moderation
            .CheckAsync(text, ct);

        if (decision == ModerationDecision.Blocked)
        {
            return UnprocessableEntity(new
            {
                error = "Message blocked by AI moderation."
            });
        }

        if (decision == ModerationDecision.Unavailable)
        {
            return StatusCode(503, new
            {
                error = "Chat moderation is temporarily unavailable. Please try again."
            });
        }

        var message = new ChatMessage
        {
            UserId = userId,
            MatchId = id,
            UserName = user.Name,
            Text = text,
            CreatedAt = DateTime.UtcNow
        };

        db.ChatMessages.Add(message);

        await db.SaveChangesAsync(ct);

        var chatEvent = new
        {
            type = "chat",
            message.Id,
            message.MatchId,
            message.UserId,
            message.UserName,
            message.Text,
            message.CreatedAt
        };

        await hub.PublishAsync(id, chatEvent);

        return Ok(chatEvent);
    }
}
