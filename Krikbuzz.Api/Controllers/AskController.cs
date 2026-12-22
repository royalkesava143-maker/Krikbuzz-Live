using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Krikbuzz.Api.Data;
using Krikbuzz.Api.DTOs;
using Krikbuzz.Api.Services;

namespace Krikbuzz.Api.Controllers;

[ApiController]
[Route("api/matches/{id}/ask")]
public sealed class AskController(
    AppDbContext db,
    AiMatchService ai)
    : ControllerBase
{
    [HttpPost]
    [Authorize]
    public async Task<IActionResult> Ask(
        string id,
        AskRequest request,
        CancellationToken ct)
    {
        var question = request.Question.Trim();

        if (question.Length is < 1 or > 500)
        {
            return BadRequest(new
            {
                error = "Question must contain 1 to 500 characters."
            });
        }

        if (!await db.Matches.AnyAsync(
            m => m.Id == id, ct))
            return NotFound();

        var answer = await ai.AskAsync(
            id, question, ct);

        if (string.IsNullOrWhiteSpace(answer))
        {
            return StatusCode(503, new
            {
                error = "AI assistant is temporarily unavailable."
            });
        }

        return Ok(new { answer });
    }
}
