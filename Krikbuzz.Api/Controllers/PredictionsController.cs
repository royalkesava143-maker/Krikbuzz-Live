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
[Route("api/matches/{id}")]
public sealed class PredictionsController(
    AppDbContext db,
    MatchEngine engine,
    MatchSocketHub hub) : ControllerBase
{
    [HttpGet("predictions/next")]
    [AllowAnonymous]
    public async Task<IActionResult> GetNext(
        string id, CancellationToken ct)
    {
        await engine.Gate.WaitAsync(ct);

        try
        {
            var match = await db.Matches
                .SingleOrDefaultAsync(m => m.Id == id, ct);

            if (match is null)
                return NotFound();

            var next = await PredictionService
                .GetNextOverAsync(db, match, ct);

            return Ok(new
            {
                innings = next.Innings,
                over = next.Over,
                buckets = new[] { "0-5", "6-10", "11+" }
            });
        }
        finally
        {
            engine.Gate.Release();
        }
    }

    [HttpPost("predictions")]
    [Authorize(Roles = "fan")]
    public async Task<IActionResult> Predict(
        string id,
        PredictionRequest request,
        CancellationToken ct)
    {
        if (!Guid.TryParse(
            User.FindFirstValue(ClaimTypes.NameIdentifier),
            out Guid userId))
        {
            return Unauthorized();
        }

        if (!PredictionService.IsValidBucket(
            request.Bucket))
        {
            return BadRequest(new
            {
                error = "Bucket must be 0-5, 6-10 or 11+."
            });
        }

        await engine.Gate.WaitAsync(ct);

        try
        {
            var match = await db.Matches
                .SingleOrDefaultAsync(m => m.Id == id, ct);

            if (match is null)
                return NotFound();

            var next = await PredictionService
                .GetNextOverAsync(db, match, ct);

            if (request.Innings != next.Innings
                || request.Over != next.Over)
            {
                return Conflict(new
                {
                    error = "Prediction window is closed or invalid.",
                    nextInnings = next.Innings,
                    nextOver = next.Over
                });
            }

            bool exists = await db.Predictions.AnyAsync(
                p => p.UserId == userId
                    && p.MatchId == id
                    && p.Innings == request.Innings
                    && p.Over == request.Over, ct);

            if (exists)
            {
                return Conflict(new
                {
                    error = "You already predicted this over."
                });
            }

            var prediction = new Prediction
            {
                UserId = userId,
                MatchId = id,
                Innings = request.Innings,
                Over = request.Over,
                Bucket = request.Bucket,
                Points = 0,
                IsScored = false,
                CreatedAt = DateTime.UtcNow
            };

            db.Predictions.Add(prediction);
            await db.SaveChangesAsync(ct);

            hub.Publish(id, new
            {
                type = "leaderboard",
                matchId = id,
                leaderboard = await LeaderboardService
                    .GetAsync(db, id, ct)
            });

            return Ok(new
            {
                prediction.Id,
                prediction.MatchId,
                prediction.Innings,
                prediction.Over,
                prediction.Bucket,
                prediction.Points,
                prediction.IsScored,
                prediction.IsCancelled
            });
        }
        finally
        {
            engine.Gate.Release();
        }
    }

    [HttpGet("predictions")]
    [Authorize(Roles = "fan")]
    public async Task<IActionResult> GetMine(
        string id, CancellationToken ct)
    {
        if (!Guid.TryParse(
            User.FindFirstValue(ClaimTypes.NameIdentifier),
            out Guid userId))
        {
            return Unauthorized();
        }

        if (!await db.Matches.AnyAsync(
            m => m.Id == id, ct))
            return NotFound();

        var predictions = await db.Predictions
            .AsNoTracking()
            .Where(p => p.MatchId == id
                && p.UserId == userId)
            .OrderByDescending(p => p.Innings)
            .ThenByDescending(p => p.Over)
            .ToListAsync(ct);

        return Ok(new { predictions });
    }

    [HttpGet("leaderboard")]
    [AllowAnonymous]
    public async Task<IActionResult> Leaderboard(
        string id, CancellationToken ct)
    {
        if (!await db.Matches.AnyAsync(
            m => m.Id == id, ct))
            return NotFound();

        return Ok(new
        {
            leaderboard = await LeaderboardService
                .GetAsync(db, id, ct)
        });
    }
}