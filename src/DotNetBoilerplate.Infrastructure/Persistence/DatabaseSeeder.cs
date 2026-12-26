using DotNetBoilerplate.Application.Common.Helpers;
using DotNetBoilerplate.Domain.Entities;
using DotNetBoilerplate.Domain.Enums;
using DotNetBoilerplate.Domain.Interfaces;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace DotNetBoilerplate.Infrastructure.Persistence;

public static class DatabaseSeeder
{
    public static async Task SeedAsync(
        ApplicationDbContext context,
        IPasswordHasher passwordHasher,
        ILogger logger,
        CancellationToken cancellationToken = default)
    {
        if (!await context.Users.AnyAsync(cancellationToken))
        {
            var users = new[]
            {
                new User
                {
                    Email = "admin@boilerplate.local",
                    FullName = "System Administrator",
                    PasswordHash = passwordHasher.Hash("Admin123!"),
                    Role = UserRoles.Admin,
                    IsActive = true
                },
                new User
                {
                    Email = "user@boilerplate.local",
                    FullName = "Demo User",
                    PasswordHash = passwordHasher.Hash("User1234!"),
                    Role = UserRoles.User,
                    IsActive = true
                }
            };

            await context.Users.AddRangeAsync(users, cancellationToken);
            logger.LogInformation("Seeded default admin and user accounts.");
        }

        if (!await context.Products.AnyAsync(cancellationToken))
        {
            var products = new[]
            {
                new Product
                {
                    Name = "Mechanical Keyboard Pro",
                    Sku = "KB-MECH-001",
                    Slug = StringHelper.Slugify("Mechanical Keyboard Pro"),
                    Description = "Hot-swappable wireless mechanical keyboard with tactile switches.",
                    Price = 149.99m,
                    Stock = 50,
                    Category = "Hardware",
                    IsActive = true
                },
                new Product
                {
                    Name = "4K Ergonomic Monitor 27\"",
                    Sku = "MON-4K-027",
                    Slug = StringHelper.Slugify("4K Ergonomic Monitor 27"),
                    Description = "IPS UHD monitor with USB-C 90W power delivery.",
                    Price = 429.00m,
                    Stock = 25,
                    Category = "Hardware",
                    IsActive = true
                }
            };

            await context.Products.AddRangeAsync(products, cancellationToken);
            logger.LogInformation("Seeded initial sample products.");
        }

        await context.SaveChangesAsync(cancellationToken);
    }
}
