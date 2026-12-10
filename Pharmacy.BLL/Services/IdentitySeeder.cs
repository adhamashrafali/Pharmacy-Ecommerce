using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Pharmacy.BLL.Configuration;
using Pharmacy.DAL.Data;
using Pharmacy.DAL.Entities;

namespace Pharmacy.BLL.Services;

/// <summary>
/// Startup seeding for Identity. Idempotent: roles are always ensured; demo accounts only when explicitly enabled;
/// a bootstrap administrator only when no Admin exists. Every account gets exactly one role.
/// </summary>
public static class IdentitySeeder
{
    // Same Guids as the Development-only mock accounts, so the mock UI fixtures stay attached to the seeded accounts.
    public static readonly Guid DemoCustomerId = Guid.Parse("10000000-0000-0000-0000-000000000001");
    public static readonly Guid DemoAdminId = Guid.Parse("10000000-0000-0000-0000-000000000002");
    public static readonly Guid DemoPharmacistId = Guid.Parse("10000000-0000-0000-0000-000000000003");
    public static readonly Guid DemoDriverId = Guid.Parse("10000000-0000-0000-0000-000000000004");

    public static async Task SeedAsync(IServiceProvider services, SeedOptions options, CancellationToken cancellationToken = default)
    {
        var roles = services.GetRequiredService<RoleManager<IdentityRole<Guid>>>();
        var users = services.GetRequiredService<UserManager<ApplicationUser>>();
        var db = services.GetRequiredService<PharmacyDbContext>();
        var logger = services.GetRequiredService<ILoggerFactory>().CreateLogger("Pharmacy.IdentitySeeder");

        await EnsureDeliveryZonesAsync(db, cancellationToken);

        foreach (var role in new[] { AppRoles.Admin, AppRoles.Pharmacist, AppRoles.Driver, AppRoles.Customer })
        {
            if (await roles.RoleExistsAsync(role)) continue;
            var created = await roles.CreateAsync(new IdentityRole<Guid>(role) { Id = Guid.NewGuid() });
            if (!created.Succeeded) throw new InvalidOperationException($"Could not initialize role {role}.");
        }

        if (options.DemoAccounts)
        {
            if (string.IsNullOrWhiteSpace(options.DemoPassword)) throw new InvalidOperationException("Seed:DemoPassword is required when Seed:DemoAccounts is true.");
            await EnsureAsync(users, DemoCustomerId, AppRoles.Customer, "customer@demo.local", "Customer", "Demo", "01000000000", options.DemoPassword, true);
            await EnsureAsync(users, DemoAdminId, AppRoles.Admin, "admin@demo.local", "Admin", "Demo", "01000000000", options.DemoPassword, true);
            await EnsureAsync(users, DemoPharmacistId, AppRoles.Pharmacist, "pharmacist@demo.local", "Pharmacist", "Demo", "01000000000", options.DemoPassword, true);
            await EnsureAsync(users, DemoDriverId, AppRoles.Driver, "driver@demo.local", "Driver", "Demo", "01000000000", options.DemoPassword, true);
        }

        if (!string.IsNullOrWhiteSpace(options.AdminEmail) && !string.IsNullOrWhiteSpace(options.AdminPassword))
        {
            var adminRoleId = (await roles.FindByNameAsync(AppRoles.Admin))!.Id;
            var hasAdmin = await db.UserRoles.AnyAsync(ur => ur.RoleId == adminRoleId, cancellationToken);
            if (!hasAdmin)
            {
                await EnsureAsync(users, Guid.NewGuid(), AppRoles.Admin, options.AdminEmail.Trim(), options.AdminFirstName, options.AdminLastName, options.AdminPhoneNumber, options.AdminPassword, false);
                logger.LogInformation("Bootstrap administrator created.");
            }
        }

        // Sign-in requires exactly one role per account; report accounts that violate that so they can be repaired.
        var memberships = await db.UserRoles.GroupBy(ur => ur.UserId).Select(g => new { g.Key, Count = g.Count() }).Where(x => x.Count != 1).ToListAsync(cancellationToken);
        foreach (var m in memberships) logger.LogWarning("Account {UserId} has {Count} roles and cannot sign in until it has exactly one.", m.Key, m.Count);
        var roleless = await db.Users.CountAsync(u => !db.UserRoles.Any(ur => ur.UserId == u.Id), cancellationToken);
        if (roleless > 0) logger.LogWarning("{Count} account(s) have no role and cannot sign in.", roleless);
    }

    private static async Task EnsureDeliveryZonesAsync(PharmacyDbContext db, CancellationToken cancellationToken)
    {
        var defaults = new[]
        {
            (NameAr: "القاهرة", NameEn: "Cairo"),
            (NameAr: "الجيزة", NameEn: "Giza")
        };

        foreach (var zone in defaults)
        {
            var exists = await db.DeliveryZones.AnyAsync(
                z => z.NameAr == zone.NameAr || z.NameEn == zone.NameEn, cancellationToken);
            if (exists) continue;

            db.DeliveryZones.Add(new DeliveryZone
            {
                NameAr = zone.NameAr,
                NameEn = zone.NameEn,
                Fee = 80m,
                IsActive = true
            });
        }

        await db.SaveChangesAsync(cancellationToken);
    }

    private static async Task EnsureAsync(UserManager<ApplicationUser> users, Guid id, string role, string email, string first, string last,
        string phone, string password, bool verified)
    {
        var existing = await users.FindByIdAsync(id.ToString()) ?? await users.FindByEmailAsync(email);
        if (existing is not null) return;

        var user = new ApplicationUser
        {
            Id = id,
            UserName = email,
            Email = email,
            EmailConfirmed = true,
            PhoneNumber = phone,
            PhoneNumberConfirmed = verified,
            FirstName = first,
            LastName = last,
            IsActive = true,
            CreatedAt = DateTime.UtcNow
        };
        var created = await users.CreateAsync(user, password);
        if (!created.Succeeded) throw new InvalidOperationException($"Could not seed {role}: {string.Join("; ", created.Errors.Select(e => e.Code))}");
        var assigned = await users.AddToRoleAsync(user, role);
        if (!assigned.Succeeded)
        {
            await users.DeleteAsync(user);
            throw new InvalidOperationException($"Could not assign {role} to the seeded account.");
        }
    }
}
