
using Krikbuzz.Api.Data;
using Krikbuzz.Api.DTOs;
using Krikbuzz.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Krikbuzz.Api.Controllers;

[ApiController]
[Route("api/matches")]
public sealed class MatchesController(
    AppDbContext db,
    MatchEngine engine) : ControllerBase
{
    [HttpGet]
    [AllowAnonymous]
    public async Task<IActionResult> GetMatches(
        CancellationToken cancellationToken)
    {
        var matches = await db.Matches
            .AsNoTracking()
            .OrderBy(x => x.Id)
            .ToListAsync(cancellationToken);

        return Ok(matches.Select(MatchScore.FromMatch));
    }

    [HttpGet("{id}")]
    [AllowAnonymous]
    public async Task<IActionResult> GetMatch(
        string id,
        CancellationToken cancellationToken)
    {
        var match = await db.Matches
            .AsNoTracking()
            .SingleOrDefaultAsync(
                x => x.Id == id,
                cancellationToken);

        if (match is null)
            return NotFound(new { message = "Match not found." });

        return Ok(MatchScore.FromMatch(match));
    }

    [HttpGet("{id}/balls")]
    [AllowAnonymous]
    public async Task<IActionResult> GetBalls(
        string id,
        [FromQuery] long since = 0,
        CancellationToken cancellationToken = default)
    {
        if (since < 0)
        {
            return BadRequest(
                new { message = "since must be non-negative." });
        }

        var exists = await db.Matches.AnyAsync(
            x => x.Id == id,
            cancellationToken);

        if (!exists)
            return NotFound(new { message = "Match not found." });

        var balls = await db.Balls
            .AsNoTracking()
            .Where(x => x.MatchId == id && x.Seq > since)
            .OrderBy(x => x.Seq)
            .ToListAsync(cancellationToken);

        return Ok(new
        {
            balls = balls.Select(BallEvent.FromBall)
        });
    }

    [HttpPost("{id}/simulate")]
    [Authorize(Roles = "admin")]
    public async Task<IActionResult> Simulate(
        string id,
        CancellationToken cancellationToken)
    {
        var ball = await engine.GenerateBallAsync(
            id,
            cancellationToken);

        if (ball is null)
            return NotFound(new { message = "Match not found." });

        return Ok(ball);
    }
}
