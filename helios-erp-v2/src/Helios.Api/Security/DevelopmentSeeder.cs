using Helios.Modules.SystemAdmin.Application.Identity;
using Helios.Modules.SystemAdmin.Application.Navigation;
using Helios.Modules.SystemAdmin.Domain.Identity;
using Helios.Modules.SystemAdmin.Infrastructure.Persistence;
using Helios.Shared.Application.Security;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Primitives;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Helios.Api.Security;

/// <summary>Zugang für die lokale Entwicklung (Abschnitt <c>Helios:DevelopmentSeed</c>).</summary>
public sealed class DevelopmentSeedOptions
{
    public const string SectionName = "Helios:DevelopmentSeed";

    /// <summary>Muss ausdrücklich eingeschaltet sein; der Umgebungsname allein genügt nicht.</summary>
    public bool Enabled { get; set; }

    /// <summary>Firma (Mandant), in der der Entwicklungsbenutzer arbeitet.</summary>
    public Guid CompanyId { get; set; }

    public string CompanyName { get; set; } = "Entwicklung";

    public string UserName { get; set; } = "entwicklung";

    /// <summary>Passwort des Entwicklungsbenutzers. Leer: es wird kein Benutzer angelegt.</summary>
    public string Password { get; set; } = string.Empty;

    public string RoleName { get; set; } = "Entwicklung (alle Rechte)";
}

/// <summary>
/// Legt in der Umgebung «Development» einen Benutzer mit allen Rechten an, damit sich die
/// Anwendung lokal ohne übernommene Altdaten bedienen lässt. Wird ausschliesslich in der
/// Entwicklung registriert und ändert bestehende Daten nicht, ausser dass die Entwicklungsrolle
/// für jede neue Maske des Menükatalogs volle Rechte erhält.
/// </summary>
public sealed class DevelopmentSeeder(
    IServiceScopeFactory scopeFactory,
    IOptions<DevelopmentSeedOptions> options,
    ILogger<DevelopmentSeeder> logger) : IHostedService
{
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        var seed = options.Value;
        if (seed.CompanyId == Guid.Empty || string.IsNullOrWhiteSpace(seed.Password))
        {
            logger.LogInformation("Kein Entwicklungsbenutzer: '{Section}' ist nicht vollständig gesetzt.", DevelopmentSeedOptions.SectionName);
            return;
        }

        try
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            await SeedAsync(scope.ServiceProvider, seed, cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // Typischer Grund: die Datenbank läuft nicht oder die Migrationen fehlen noch.
            logger.LogWarning(exception, "Der Entwicklungsbenutzer konnte nicht angelegt werden.");
        }
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    private static async Task SeedAsync(IServiceProvider services, DevelopmentSeedOptions seed, CancellationToken cancellationToken)
    {
        var context = services.GetRequiredService<SystemAdminDbContext>();
        var hasher = services.GetRequiredService<IPasswordHasher>();
        var clock = services.GetRequiredService<IDateTimeProvider>();
        var companyId = TenantId.From(seed.CompanyId);

        // Beim Start gibt es keinen angemeldeten Benutzer und damit keinen Mandanten:
        // die Abfragen nennen die Firma ausdrücklich.
        var company = await context.Companies.IgnoreQueryFilters()
            .FirstOrDefaultAsync(entry => entry.Id == companyId, cancellationToken);
        if (company is null)
        {
            company = Company.Create(companyId, seed.CompanyName, isLoginAllowed: true);
            context.Companies.Add(company);
        }

        var role = await context.Roles.IgnoreQueryFilters()
            .Include(entry => entry.Access)
            .FirstOrDefaultAsync(entry => entry.TenantId == seed.CompanyId && !entry.IsDeleted && entry.Name == seed.RoleName, cancellationToken);
        if (role is null)
        {
            role = Role.Create(RoleId.New(), seed.RoleName, "Nur für die lokale Entwicklung.");
            role.SetTenant(companyId);
            context.Roles.Add(role);
        }

        foreach (var screen in MenuCatalog.Default.Screens)
        {
            if (role.AccessFor(screen.Key) != AccessRights.Full)
            {
                role.SetAccess(screen.Key, AccessRights.Full);
            }
        }

        var normalizedName = User.Normalize(seed.UserName);
        var user = await context.Users.FirstOrDefaultAsync(entry => entry.NormalizedUserName == normalizedName, cancellationToken);
        if (user is null)
        {
            user = User.Create(UserId.From(Guid.CreateVersion7()), seed.UserName, "Entwicklung", "Lokal", null);
            user.SetPassword(hasher.Hash(seed.Password), mustChange: false, clock.UtcNow);
            context.Users.Add(user);
        }

        else if (user.LegacyId is not null)
        {
            // Ein aus dem Altsystem übernommenes Konto gleichen Namens bleibt unangetastet.
            await context.SaveChangesAsync(cancellationToken);
            return;
        }

        var userId = user.Id;
        var hasMembership = await context.Memberships.IgnoreQueryFilters()
            .AnyAsync(entry => entry.TenantId == seed.CompanyId && !entry.IsDeleted && entry.UserId == userId, cancellationToken);
        if (!hasMembership)
        {
            var membership = Membership.Create(MembershipId.New(), user.Id, role.Id, isAdministrator: true);
            membership.SetTenant(companyId);
            context.Memberships.Add(membership);
        }

        await context.SaveChangesAsync(cancellationToken);
    }
}
