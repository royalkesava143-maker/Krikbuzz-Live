using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Krikbuzz.Api.Data;

namespace Krikbuzz.Api.Controllers;

[ApiController]
[Route("api/matches/{id}/summaries")]
public sealed class InningsSummaryController(
    AppDbContext db)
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

        var summaries = await db.InningsSummaries
            .AsNoTracking()
            .Where(s => s.MatchId == id)
            .OrderByDescending(s => s.Innings)
            .Take(20)
            .ToListAsync(ct);

        return Ok(new
        {
            summaries = summaries.Select(s => new
            {
                s.MatchId,
                s.Innings,
                highlights = s.Highlights.Split(
                    '\n',
                    StringSplitOptions.RemoveEmptyEntries),
                s.IsAiGenerated,
                s.CreatedAt
            })
        });
    }
}
