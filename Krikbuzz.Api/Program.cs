
using System.Net.WebSockets;
using System.Text;
using Krikbuzz.Api.Data;
using Krikbuzz.Api.DTOs;
using Krikbuzz.Api.Interfaces;
using Krikbuzz.Api.Models;
using Krikbuzz.Api.Services;
using Krikbuzz.Api.WebSockets;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllers();
builder.Services.AddOpenApi();

var connectionString =
    builder.Configuration.GetConnectionString(
        "DefaultConnection")
    ?? throw new InvalidOperationException(
        "Database connection string is missing.");

builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseNpgsql(connectionString));

builder.Services.AddScoped<
    IPasswordHasher<User>,
    PasswordHasher<User>>();

builder.Services.AddScoped<
    ITokenService,
    TokenService>();

builder.Services.AddSingleton<MatchSocketHub>();
builder.Services.AddSingleton<ChatRateLimiter>();
builder.Services.AddSingleton<MatchEngine>();
builder.Services.AddHostedService<MatchSimulator>();

var jwtKey = builder.Configuration["Jwt:Key"]
    ?? throw new InvalidOperationException(
        "JWT key is missing.");

builder.Services
    .AddAuthentication(
        JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.TokenValidationParameters =
            new TokenValidationParameters
            {
                ValidateIssuer = true,
                ValidateAudience = true,
                ValidateLifetime = true,
                ValidateIssuerSigningKey = true,

                ValidIssuer = "Krikbuzz.Api",
                ValidAudience = "Krikbuzz.Client",

                IssuerSigningKey =
                    new SymmetricSecurityKey(
                        Encoding.UTF8.GetBytes(jwtKey)),

                ClockSkew = TimeSpan.FromSeconds(30)
            };
    });

builder.Services.AddAuthorization();

var app = builder.Build();

using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider
        .GetRequiredService<AppDbContext>();

    await db.Database.EnsureCreatedAsync();

    await db.Database.ExecuteSqlRawAsync(
    """
    ALTER TABLE "Predictions"
    ADD COLUMN IF NOT EXISTS "IsCancelled"
    boolean NOT NULL DEFAULT FALSE;
    """);

    if (!await db.Matches.AnyAsync(x => x.Id == "demo"))
    {
        db.Matches.Add(new Match
        {
            Id = "demo",
            TeamA = "India",
            TeamB = "Australia",
            BattingTeam = "India",
            Innings = 1,
            Runs = 0,
            Wickets = 0,
            LegalBalls = 0,
            TotalOvers = 20,
            LastSeq = 0,
            Status = "live",
            CreatedAt = DateTime.UtcNow
        });

        await db.SaveChangesAsync();
    }
}

await AdminSeeder.SeedAsync(
    app.Services,
    app.Configuration);

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.UseHttpsRedirection();

app.UseWebSockets(new WebSocketOptions
{
    KeepAliveInterval = TimeSpan.FromSeconds(20)
});

app.UseAuthentication();
app.UseAuthorization();

app.MapControllers();

app.MapGet("/ws", async (
    HttpContext context,
    AppDbContext db,
    MatchEngine engine,
    MatchSocketHub hub) =>
{
    if (!context.WebSockets.IsWebSocketRequest)
    {
        context.Response.StatusCode = 400;
        return;
    }

    var matchId =
        context.Request.Query["matchId"].ToString();

    var sinceText =
        context.Request.Query["since"].ToString();

    long since = 0;

    if (!string.IsNullOrEmpty(sinceText) &&
        (!long.TryParse(sinceText, out since) || since < 0))
    {
        context.Response.StatusCode = 400;
        return;
    }

    if (string.IsNullOrWhiteSpace(matchId))
    {
        context.Response.StatusCode = 400;
        return;
    }

    if (!await db.Matches.AnyAsync(
        x => x.Id == matchId,
        context.RequestAborted))
    {
        context.Response.StatusCode = 404;
        return;
    }

    using var socket =
        await context.WebSockets.AcceptWebSocketAsync();

    using var cancellation =
        CancellationTokenSource.CreateLinkedTokenSource(
            context.RequestAborted);

    MatchSocketHub.Subscriber? subscriber = null;

    try
    {
        List<Ball> missedBalls;

        await engine.Gate.WaitAsync(cancellation.Token);

        try
        {
            missedBalls = await db.Balls
                .AsNoTracking()
                .Where(x =>
                    x.MatchId == matchId &&
                    x.Seq > since)
                .OrderBy(x => x.Seq)
                .ToListAsync(cancellation.Token);

            subscriber = hub.Subscribe(matchId);
        }
        finally
        {
            engine.Gate.Release();
        }

        var receiveTask = WatchSocketAsync(
            socket,
            cancellation.Token);

        var sendTask = SendEventsAsync(
            socket,
            subscriber,
            missedBalls,
            cancellation.Token);

        await Task.WhenAny(receiveTask, sendTask);

        await cancellation.CancelAsync();

        try
        {
            await Task.WhenAll(receiveTask, sendTask);
        }
        catch (OperationCanceledException)
        {
        }
    }
    catch (OperationCanceledException)
    {
    }
    catch (WebSocketException)
    {
    }
    finally
    {
        if (subscriber is not null)
        {
            hub.Unsubscribe(subscriber.Id);
        }

        if (socket.State == WebSocketState.Open ||
            socket.State == WebSocketState.CloseReceived)
        {
            using var closeTimeout =
                new CancellationTokenSource(
                    TimeSpan.FromSeconds(2));

            try
            {
                await socket.CloseAsync(
                    WebSocketCloseStatus.NormalClosure,
                    "Disconnected",
                    closeTimeout.Token);
            }
            catch
            {
                socket.Abort();
            }
        }
    }
}).AllowAnonymous();

app.Run();

static async Task WatchSocketAsync(
    WebSocket socket,
    CancellationToken cancellationToken)
{
    var buffer = new byte[4096];

    while (socket.State == WebSocketState.Open &&
           !cancellationToken.IsCancellationRequested)
    {
        var result = await socket.ReceiveAsync(
            new ArraySegment<byte>(buffer),
            cancellationToken);

        if (result.MessageType ==
            WebSocketMessageType.Close)
        {
            break;
        }
    }
}

static async Task SendEventsAsync(
    WebSocket socket,
    MatchSocketHub.Subscriber subscriber,
    List<Ball> missedBalls,
    CancellationToken cancellationToken)
{
    foreach (var ball in missedBalls)
    {
        await MatchSocketHub.SendAsync(
            socket,
            BallEvent.FromBall(ball),
            cancellationToken);
    }

    await foreach (var message in subscriber.Messages.Reader
        .ReadAllAsync(cancellationToken))
    {
        await MatchSocketHub.SendTextAsync(
            socket,
            message,
            cancellationToken);
    }
}
