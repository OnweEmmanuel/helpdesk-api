using Helpdesk.Api.Auth;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Helpdesk.Api.Data;

public static class DbInitializer
{
    public static async Task InitializeAsync(IServiceProvider services, CancellationToken cancellationToken = default)
    {
        using var scope = services.CreateScope();
        var logger = scope.ServiceProvider.GetRequiredService<ILoggerFactory>().CreateLogger("DbInitializer");
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        await db.Database.MigrateAsync(cancellationToken);

        var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
        foreach (var roleName in new[] { Roles.Customer, Roles.Agent })
        {
            if (await roleManager.RoleExistsAsync(roleName))
            {
                continue;
            }

            var roleResult = await roleManager.CreateAsync(new IdentityRole(roleName));
            if (!roleResult.Succeeded)
            {
                throw new InvalidOperationException(
                    $"Failed to create role '{roleName}': {string.Join("; ", roleResult.Errors.Select(error => error.Description))}");
            }
        }

        var configuration = scope.ServiceProvider.GetRequiredService<IConfiguration>();
        var agentEmail = configuration["Seed:AgentEmail"];
        var agentPassword = configuration["Seed:AgentPassword"];
        if (string.IsNullOrWhiteSpace(agentEmail) || string.IsNullOrWhiteSpace(agentPassword))
        {
            logger.LogWarning("Agent seed credentials are not configured; skipping agent seeding.");
            return;
        }

        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<IdentityUser>>();
        var agent = await userManager.FindByEmailAsync(agentEmail);
        if (agent is null)
        {
            agent = new IdentityUser
            {
                UserName = agentEmail,
                Email = agentEmail,
                EmailConfirmed = true
            };

            var createResult = await userManager.CreateAsync(agent, agentPassword);
            if (!createResult.Succeeded)
            {
                throw new InvalidOperationException(
                    $"Failed to create seeded agent: {string.Join("; ", createResult.Errors.Select(error => error.Description))}");
            }
        }

        if (!await userManager.IsInRoleAsync(agent, Roles.Agent))
        {
            var roleResult = await userManager.AddToRoleAsync(agent, Roles.Agent);
            if (!roleResult.Succeeded)
            {
                throw new InvalidOperationException(
                    $"Failed to assign the Agent role: {string.Join("; ", roleResult.Errors.Select(error => error.Description))}");
            }
        }
    }
}
