
using Krikbuzz.Api.Data;
using Krikbuzz.Api.Models;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Krikbuzz.Api.Services;

public static class AdminSeeder
{
    public static async Task SeedAsync(
        IServiceProvider services,
        IConfiguration configuration)
    {
        var email = configuration["Admin:Email"]?
            .Trim().ToLowerInvariant();

        var password = configuration["Admin:Password"];

        if (string.IsNullOrWhiteSpace(email) ||
            string.IsNullOrWhiteSpace(password))
        {
            return;
        }

        if (password.Length < 12)
        {
            throw new InvalidOperationException(
                "Admin password must contain at least 12 characters.");
        }

        using var scope = services.CreateScope();

        var db = scope.ServiceProvider
            .GetRequiredService<AppDbContext>();

        var hasher = scope.ServiceProvider
            .GetRequiredService<IPasswordHasher<User>>();

        var existing = await db.Users
            .SingleOrDefaultAsync(x => x.Email == email);

        if (existing is not null)
        {
            if (existing.Role != "admin")
            {
                throw new InvalidOperationException(
                    "Configured admin email belongs to a non-admin user.");
            }

            return;
        }

        var admin = new User
        {
            Id = Guid.NewGuid(),
            Name = "Krikbuzz Admin",
            Email = email,
            Role = "admin",
            CreatedAt = DateTime.UtcNow
        };

        admin.PasswordHash =
            hasher.HashPassword(admin, password);

        db.Users.Add(admin);

        await db.SaveChangesAsync();
    }
}
