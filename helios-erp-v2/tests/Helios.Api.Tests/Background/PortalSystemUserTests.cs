using FluentAssertions;
using Helios.Api.Background;
using Helios.Modules.SystemAdmin.Application.Identity;
using Helios.Modules.SystemAdmin.Domain.Identity;
using Helios.Modules.Warehouse.Application.Wms.Portal.Common;
using Helios.Modules.Warehouse.Domain.Wms.Portal;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Primitives;
using Microsoft.Extensions.DependencyInjection;

namespace Helios.Api.Tests.Background;

/// <summary>Portal-Systembenutzer im Host (Entwurf «Kundenportal» V-P2, B-7, WR-P59).</summary>
public sealed class PortalSystemUserTests : IDisposable
{
    private static readonly Guid TenantA = Guid.Parse("a0000000-0000-4000-8000-00000000000a");
    private static readonly Guid PortalTenant = Guid.Parse("a0000000-0000-4000-8000-0000000000f1");
    private static readonly Guid AnnaId = Guid.Parse("0f3c2a61-8d1e-4b7a-9c55-1a2b3c4d5e01");

    private readonly BackgroundTestHost _host = new(configure: services =>
    {
        services.AddScoped<IPortalRequestContext, PortalRequestContext>();
        services.AddSingleton(new PortalSettings { ModulePermissions = ["project.dossiers.edit", " order.orders.view ", ""] });
    });

    public void Dispose() => _host.Dispose();

    [Fact]
    public void Mit_Portal_Kontext_gilt_der_Portal_Systembenutzer_mit_Mandant_des_Kontos_und_den_Modulrechten()
    {
        using var scope = _host.Provider.CreateScope();
        scope.ServiceProvider.GetRequiredService<IPortalRequestContext>().Set(Portal(clientNumber: 1001));

        var observed = Observe.Scope(scope.ServiceProvider);

        observed.IsAuthenticated.Should().BeTrue();
        observed.UserName.Should().Be("portal:1001");
        observed.UserId.Should().Be(Guid.Empty, "das Portalkonto ist kein Benutzer der Systemverwaltung");
        observed.UserTenantId.Should().Be(PortalTenant);
        observed.TenantId.Should().Be(PortalTenant);
        observed.Permissions.Should().BeEquivalentTo("project.dossiers.edit", "order.orders.view");
        scope.ServiceProvider.GetRequiredService<ICurrentUser>().HasPermission("system.administrator").Should().BeFalse();
    }

    [Fact]
    public void Auf_Portalrouten_wird_eine_interne_Sitzung_nicht_beachtet()
    {
        using var scope = _host.Provider.CreateScope();
        scope.ServiceProvider.GetRequiredService<SessionContext>().Set(Session("anna.muster", "system.administrator"));
        scope.ServiceProvider.GetRequiredService<IPortalRequestContext>().Set(Portal(clientNumber: 7));

        var user = scope.ServiceProvider.GetRequiredService<ICurrentUser>();

        user.UserName.Should().Be("portal:7");
        user.TenantId.Should().Be(TenantId.From(PortalTenant));
        user.HasPermission("system.administrator").Should().BeFalse();
    }

    [Fact]
    public void Ohne_Portal_Kontext_gilt_wie_bisher_die_Sitzung()
    {
        using var scope = _host.Provider.CreateScope();
        scope.ServiceProvider.GetRequiredService<SessionContext>().Set(Session("anna.muster", "quotation.offers.view"));

        var observed = Observe.Scope(scope.ServiceProvider);

        observed.UserName.Should().Be("anna.muster");
        observed.TenantId.Should().Be(TenantA);
    }

    [Theory]
    [InlineData("portal:1001")]
    [InlineData("Portal:x")]
    public void Ein_Sitzungsbenutzer_mit_dem_Namen_des_Portal_Systembenutzers_gilt_nicht_als_angemeldet(string userName)
    {
        using var scope = _host.Provider.CreateScope();
        scope.ServiceProvider.GetRequiredService<SessionContext>().Set(Session(userName, "system.administrator"));

        var observed = Observe.Scope(scope.ServiceProvider);

        observed.IsAuthenticated.Should().BeFalse();
        observed.UserName.Should().BeNull();
        observed.HasTenant.Should().BeFalse();
    }

    private static PortalPrincipal Portal(int clientNumber) => new(
        PortalAccountId.From(Guid.Parse("5b1e0c3a-7d2f-4e6a-9b8c-0d1e2f3a4b5c")),
        PortalTenant,
        Guid.Parse("6c2f1d4b-8e3a-4f7b-8c9d-1e2f3a4b5c6d"),
        clientNumber,
        PortalRoleId.From(Guid.Parse("7d3a2e5c-9f4b-4a8c-9d0e-2f3a4b5c6d7e")),
        "lager@example.ch",
        "de",
        PortalSessionId.From(Guid.Parse("8e4b3f6d-0a5c-4b9d-8e1f-3a4b5c6d7e8f")),
        new HashSet<string>(StringComparer.Ordinal) { "orders" },
        IsMainAccount: true);

    private static SessionPrincipal Session(string userName, params string[] permissions) => new(
        SessionId.New(),
        UserId.From(AnnaId),
        userName,
        "Anna Muster",
        TenantId.From(TenantA),
        "Firma 1",
        RoleId.New(),
        "Rolle",
        IsAdministrator: false,
        MustChangePassword: false,
        LanguageCode: "de",
        WorkLanguageCode: "de",
        ExpiresAt: DateTimeOffset.UtcNow.AddHours(1),
        Permissions: permissions.ToHashSet(StringComparer.Ordinal),
        ScreenAccess: new Dictionary<string, AccessRights>());
}
