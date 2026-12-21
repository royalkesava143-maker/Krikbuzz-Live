using System.Security.Claims;
using Krikbuzz.Api.Data;
using Krikbuzz.Api.DTOs;
using Krikbuzz.Api.Models;
using Krikbuzz.Api.Services;
using Krikbuzz.Api.WebSockets;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Krikbuzz.Api.Controllers;

[ApiController]
[Route("api/matches/{id}/chat")]
public sealed class ChatController(
    AppDbContext db,
    ChatRateLimiter limiter,
    MatchSocketHub hub) : ControllerBase
{
    [HttpGet]
    [AllowAnonymous]
    public async Task<IActionResult> GetHistory(
        string id, CancellationToken ct)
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
    public async Task<IActionResult> Send(
        string id,
        ChatRequest request,
        CancellationToken ct)
    {
        if (!Guid.TryParse(
            User.FindFirstValue(ClaimTypes.NameIdentifier),
            out Guid userId))
        {
            return Unauthorized();
        }

        var text = request.Text.Trim();

        if (string.IsNullOrWhiteSpace(text)
            || text.Length > 500)
        {
            return BadRequest(new
            {
                error = "Message must contain 1-500 characters."
            });
        }

        if (!await db.Matches.AnyAsync(
            m => m.Id == id, ct))
            return NotFound();

        if (!limiter.TryAcquire(userId))
        {
            Response.Headers["Retry-After"] = "10";

            return StatusCode(429, new
            {
                error = "Maximum 5 messages per 10 seconds."
            });
        }

        var user = await db.Users
            .AsNoTracking()
            .SingleOrDefaultAsync(u => u.Id == userId, ct);

        if (user is null)
            return Unauthorized();

        // AI moderation will be integrated in Batch 4.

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

        hub.Publish(id, chatEvent);

        return Ok(chatEvent);
    }
}