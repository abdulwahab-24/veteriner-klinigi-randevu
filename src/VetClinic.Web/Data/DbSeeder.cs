using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using VetClinic.Web.Models.Entities;

namespace VetClinic.Web.Data;

/// <summary>
/// Fills the database with the data the application needs to start: roles, the Admin account,
/// specialties, clinic services and clinic working hours.
/// Every step first checks whether the data already exists, so running it again changes nothing.
/// </summary>
public static class DbSeeder
{
    public static async Task SeedAsync(IServiceProvider services)
    {
        var db = services.GetRequiredService<VetClinicDbContext>();
        var userManager = services.GetRequiredService<UserManager<ApplicationUser>>();
        var roleManager = services.GetRequiredService<RoleManager<IdentityRole>>();
        var configuration = services.GetRequiredService<IConfiguration>();
        var logger = services.GetRequiredService<ILoggerFactory>().CreateLogger(nameof(DbSeeder));

        await SeedRolesAsync(roleManager);
        await SeedAdminAsync(userManager, configuration, logger);
        await SeedSpecialtiesAsync(db);
        await SeedServicesAsync(db);
        await SeedWorkingHoursAsync(db);
    }

    private static async Task SeedRolesAsync(RoleManager<IdentityRole> roleManager)
    {
        foreach (var role in AppRoles.All)
        {
            if (!await roleManager.RoleExistsAsync(role))
                await roleManager.CreateAsync(new IdentityRole(role));
        }
    }

    /// <summary>
    /// Creates the Admin account required by the assignment. The e-mail and password are read from
    /// configuration (user-secrets or environment variables), never from source code.
    /// The assignment's Admin password is shorter than the normal password policy, so this one
    /// account is created with a directly hashed password; every other account uses the normal rules.
    /// </summary>
    private static async Task SeedAdminAsync(
        UserManager<ApplicationUser> userManager, IConfiguration configuration, ILogger logger)
    {
        var email = configuration["AdminAccount:Email"];
        var password = configuration["AdminAccount:Password"];

        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(password))
        {
            logger.LogWarning("Admin account was not created: set AdminAccount:Email and AdminAccount:Password.");
            return;
        }

        var admin = await userManager.FindByEmailAsync(email);
        if (admin == null)
        {
            admin = new ApplicationUser
            {
                UserName = email,
                Email = email,
                EmailConfirmed = true,
                FullName = "Sistem Yöneticisi",
                CreatedAt = DateTime.Now
            };
            admin.PasswordHash = userManager.PasswordHasher.HashPassword(admin, password);

            var result = await userManager.CreateAsync(admin);
            if (!result.Succeeded)
                throw new InvalidOperationException("Admin account could not be created: " +
                    string.Join(", ", result.Errors.Select(e => e.Description)));
        }

        if (!await userManager.IsInRoleAsync(admin, AppRoles.Admin))
            await userManager.AddToRoleAsync(admin, AppRoles.Admin);
    }

    private static async Task SeedSpecialtiesAsync(VetClinicDbContext db)
    {
        string[] names = ["Küçük Hayvan", "Egzotik Hayvan", "Cerrahi", "Dermatoloji", "Dahiliye"];

        foreach (var name in names)
        {
            if (!await db.Specialties.AnyAsync(s => s.Name == name))
                db.Specialties.Add(new Specialty { Name = name });
        }

        await db.SaveChangesAsync();
    }

    private static async Task SeedServicesAsync(VetClinicDbContext db)
    {
        var services = new List<ClinicService>
        {
            new() { Name = "Genel Muayene", Description = "Genel sağlık kontrolü ve fiziksel muayene.", DurationMinutes = 30, Price = 750 },
            new() { Name = "Aşı Uygulaması", Description = "Rutin aşı uygulaması ve aşı kartı güncellemesi.", DurationMinutes = 15, Price = 500 },
            new() { Name = "Kısırlaştırma", Description = "Kısırlaştırma operasyonu (ön muayene dahil).", DurationMinutes = 120, Price = 4500 },
            new() { Name = "Diş Temizliği", Description = "Diş taşı temizliği ve ağız bakımı.", DurationMinutes = 60, Price = 2500 },
            new() { Name = "Tıraş ve Bakım", Description = "Tüy kesimi, banyo ve tırnak bakımı.", DurationMinutes = 60, Price = 1200 }
        };

        foreach (var service in services)
        {
            if (!await db.ClinicServices.AnyAsync(s => s.Name == service.Name))
                db.ClinicServices.Add(service);
        }

        await db.SaveChangesAsync();
    }

    private static async Task SeedWorkingHoursAsync(VetClinicDbContext db)
    {
        if (await db.ClinicWorkingHours.AnyAsync())
            return;

        var weekdayOpen = new TimeOnly(9, 0);
        var weekdayClose = new TimeOnly(18, 0);

        foreach (var day in new[] { DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday })
            db.ClinicWorkingHours.Add(new ClinicWorkingHour { DayOfWeek = day, OpenTime = weekdayOpen, CloseTime = weekdayClose });

        db.ClinicWorkingHours.Add(new ClinicWorkingHour { DayOfWeek = DayOfWeek.Saturday, OpenTime = new TimeOnly(10, 0), CloseTime = new TimeOnly(14, 0) });
        db.ClinicWorkingHours.Add(new ClinicWorkingHour { DayOfWeek = DayOfWeek.Sunday, OpenTime = new TimeOnly(0, 0), CloseTime = new TimeOnly(0, 0), IsClosed = true });

        await db.SaveChangesAsync();
    }
}
