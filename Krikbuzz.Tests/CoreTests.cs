using Xunit;
using Krikbuzz.Api.Services;
using Krikbuzz.Api.Models;
using Krikbuzz.Api.DTOs;
using Krikbuzz.Api.Controllers;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;

namespace Krikbuzz.Tests;

public class CoreTests
{
    [Theory]
    [InlineData(0, "0-5")]
    [InlineData(5, "0-5")]
    [InlineData(6, "6-10")]
    [InlineData(10, "6-10")]
    [InlineData(11, "11+")]
    [InlineData(25, "11+")]
    public void PredictionBucket_IsCorrect(int runs, string expected)
    {
        Assert.Equal(expected, PredictionService.GetBucket(runs));
    }

    [Theory]
    [InlineData("0-5", 4, 10)]
    [InlineData("6-10", 8, 10)]
    [InlineData("11+", 15, 10)]
    [InlineData("0-5", 8, 3)]
    [InlineData("6-10", 4, 3)]
    [InlineData("6-10", 15, 3)]
    [InlineData("11+", 8, 3)]
    [InlineData("0-5", 15, 0)]
    [InlineData("11+", 4, 0)]
    [InlineData("invalid", 5, 0)]
    public void PredictionPoints_AreCorrect(
        string bucket, int runs, int expected)
    {
        Assert.Equal(expected,
            PredictionService.CalculatePoints(bucket, runs));
    }

    [Theory]
    [InlineData("0-5", true)]
    [InlineData("6-10", true)]
    [InlineData("11+", true)]
    [InlineData("invalid", false)]
    [InlineData("", false)]
    public void BucketValidation_IsCorrect(
        string bucket, bool expected)
    {
        Assert.Equal(expected,
            PredictionService.IsValidBucket(bucket));
    }

    [Theory]
    [InlineData(0, 0, "0.0", 0.0)]
    [InlineData(12, 18, "2.0", 9.0)]
    [InlineData(14, 20, "2.2", 8.57)]
    [InlineData(5, 7, "0.5", 8.4)]
    public void Scorecard_IsCorrect(
        int legalBalls, int runs,
        string overs, double rate)
    {
        var match = new Match
        {
            Id = "demo",
            TeamA = "India",
            TeamB = "Australia",
            BattingTeam = "India",
            Innings = 1,
            TotalOvers = 20,
            LegalBalls = legalBalls,
            Runs = runs,
            Status = "live"
        };

        var result = MatchScore.FromMatch(match);

        Assert.Equal(overs, result.Overs);
        Assert.Equal(rate, result.RunRate);
    }

    [Theory]
    [InlineData("wide")]
    [InlineData("no-ball")]
    public void ExtraBall_Contract_IsCorrect(string extraType)
    {
        var ball = new Ball
        {
            MatchId = "demo",
            Seq = 15,
            Innings = 1,
            Over = 2,
            BallNumber = 3,
            Batter = "India Batter 1",
            Bowler = "Australia Bowler 1",
            Runs = 0,
            Extras = 1,
            ExtraType = extraType,
            IsLegal = false,
            LegalBalls = 14,
            TotalRuns = 20,
            Commentary = "Extra delivery",
            CreatedAt = DateTime.UtcNow
        };

        var result = BallEvent.FromBall(ball);

        Assert.False(result.IsLegal);
        Assert.Equal(1, result.Extras);
        Assert.Equal("2.2", result.Overs);

        var json = JsonSerializer.Serialize(result,
            new JsonSerializerOptions(JsonSerializerDefaults.Web));

        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;

        Assert.Equal("ball",
            root.GetProperty("type").GetString());

        Assert.Equal(15L,
            root.GetProperty("seq").GetInt64());

        Assert.Equal(extraType,
            root.GetProperty("extraType").GetString());
    }

    [Fact]
    public async Task HealthEndpoint_ReturnsExpectedContract()
    {
        var builder = WebApplication.CreateBuilder();

        builder.Services.AddControllers()
            .AddApplicationPart(typeof(HealthController).Assembly);

        await using var app = builder.Build();

        app.MapControllers();
        app.Urls.Add("http://127.0.0.1:0");

        await app.StartAsync();

        using var client = new HttpClient();
        var response = await client.GetAsync(
            app.Urls.Single() + "/api/health");

        Assert.Equal(System.Net.HttpStatusCode.OK,
            response.StatusCode);

        using var document = JsonDocument.Parse(
            await response.Content.ReadAsStringAsync());

        Assert.Equal("ok",
            document.RootElement
                .GetProperty("status").GetString());

        await app.StopAsync();
    }
}
