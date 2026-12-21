using Krikbuzz.Api.Data;
using Krikbuzz.Api.DTOs;
using Krikbuzz.Api.Interfaces;
using Krikbuzz.Api.Models;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Krikbuzz.Api.Controllers;

[ApiController]
[Route("api/auth")]
public class AuthController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly ITokenService _tokens;
    private readonly IPasswordHasher<User> _hasher;

    public AuthController(
        AppDbContext db,
        ITokenService tokens,
        IPasswordHasher<User> hasher)
    {
        _db = db;
        _tokens = tokens;
        _hasher = hasher;
    }

    [HttpPost("signup")]
    public async Task<IActionResult> Signup(
        SignupRequest request)
    {
        var email = request.Email.Trim().ToLowerInvariant();
        var name = request.Name.Trim();

        if (string.IsNullOrWhiteSpace(name))
        {
            return BadRequest(new
            {
                message = "Name is required."
            });
        }

        if (await _db.Users.AnyAsync(x => x.Email == email))
        {
            return Conflict(new
            {
                message = "Email already registered."
            });
        }

        var user = new User
        {
            Name = name,
            Email = email,
            Role = "fan"
        };

        user.PasswordHash = _hasher.HashPassword(
            user,
            request.Password);

        _db.Users.Add(user);

        try
        {
            await _db.SaveChangesAsync();
        }
        catch (DbUpdateException ex)
            when (ex.InnerException is Npgsql.PostgresException pg
                  && pg.SqlState == "23505")
        {
            return Conflict(new
            {
                message = "Email already registered."
            });
        }

        return Ok(CreateResponse(user));
    }

    [HttpPost("login")]
    public async Task<IActionResult> Login(
        LoginRequest request)
    {
        var email = request.Email.Trim().ToLowerInvariant();

        var user = await _db.Users
            .SingleOrDefaultAsync(x => x.Email == email);

        if (user is null)
        {
            return Unauthorized(new
            {
                message = "Invalid email or password."
            });
        }

        var result = _hasher.VerifyHashedPassword(
            user,
            user.PasswordHash,
            request.Password);

        if (result == PasswordVerificationResult.Failed)
        {
            return Unauthorized(new
            {
                message = "Invalid email or password."
            });
        }

        if (result ==
            PasswordVerificationResult.SuccessRehashNeeded)
        {
            user.PasswordHash = _hasher.HashPassword(
                user,
                request.Password);

            await _db.SaveChangesAsync();
        }

        return Ok(CreateResponse(user));
    }

    private AuthResponse CreateResponse(User user)
    {
        return new AuthResponse(
            _tokens.CreateToken(user),
            new UserResponse(
                user.Id,
                user.Name,
                user.Email,
                user.Role));
    }
}