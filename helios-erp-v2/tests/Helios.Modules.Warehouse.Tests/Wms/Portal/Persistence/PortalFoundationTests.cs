#if HELIOS_WAREHOUSE_INFRASTRUCTURE
using FluentAssertions;
using Helios.Modules.Warehouse.Application.Wms.Portal.Common;
using Helios.Modules.Warehouse.Application.Wms.Portal.Common.Ports;
using Helios.Modules.Warehouse.Domain.Wms.Portal;
using Helios.Modules.Warehouse.Domain.Wms.Portal.Rules;
using Helios.Modules.Warehouse.Infrastructure.Persistence;
using Helios.Modules.Warehouse.Infrastructure.Persistence.Wms.Portal;
using Helios.Modules.Warehouse.Tests.Persistence;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Security;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Primitives;
using Helios.Shared.Infrastructure.Security;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Primitives;
using NSubstitute;

namespace Helios.Modules.Warehouse.Tests.Wms.Portal.Persistence;

/// <summary>Registrierung, Einstellungen, Portal-Kontext, Berechtigung, Fehler, Protokoll und Passwort-Hash; Werte erfunden.</summary>
public sealed class PortalFoundationTests
{
    private const string Section = "Helios:Warehouse:Wms:Portal:";

    private static readonly DateTimeOffset Now = new(2026, 12, 16, 12, 0, 0, TimeSpan.Zero);

    private static PortalPrincipal Principal(params string[] functions) => new(
        PortalAccountId.New(), WarehouseStockModelTests.Tenant, Guid.NewGuid(), 1001, PortalRoleId.New(), "anna@example.com", "de",
        PortalSessionId.New(), functions.ToHashSet(StringComparer.Ordinal), IsMainAccount: false);

    private static ServiceProvider Provider(IConfiguration? configuration)
    {
        var tenantContext = Substitute.For<ITenantContext>();
        tenantContext.HasTenant.Returns(true);
        tenantContext.CurrentTenant.Returns(new TenantId(WarehouseStockModelTests.Tenant));

        var services = new ServiceCollection();
        services.AddSingleton(tenantContext);
        services.AddSingleton(Substitute.For<ICurrentUser>());
        services.AddSingleton(Substitute.For<IDateTimeProvider>());
        services.AddDbContext<WarehouseDbContext>(options => options.UseNpgsql("Host=localhost;Database=helios_model_only"));
        if (configuration is null)
        {
            services.AddWmsPortalFoundation();
            services.AddWmsPortalFoundation();
        }
        else
        {
            services.AddSingleton(configuration);
            services.AddWmsPortalFoundation(configuration);
        }

        return services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true });
    }

    [Fact]
    public void Registrierung_loest_Repositories_Dienste_und_Ersatz_Ports_auf()
    {
        using var provider = Provider(null);
        using var scope = provider.CreateScope();
        var services = scope.ServiceProvider;

        services.GetRequiredService<IPortalAccountRepository>().Should().BeOfType<PortalAccountRepository>();
        services.GetRequiredService<IPortalRoleRepository>().Should().NotBeNull();
        services.GetRequiredService<IPortalAccessRepository>().Should().NotBeNull();
        services.GetRequiredService<IPortalTokenRepository>().Should().NotBeNull();
        services.GetRequiredService<IPortalSessionRepository>().Should().NotBeNull();
        services.GetRequiredService<IPortalAddressRepository>().Should().NotBeNull();
        services.GetRequiredService<IPortalClientSettingsRepository>().Should().NotBeNull();
        services.GetRequiredService<IPortalNotificationRepository>().Should().NotBeNull();
        services.GetRequiredService<IPortalAccessGuard>().Should().NotBeNull();
        services.GetRequiredService<IPortalEventLog>().Should().NotBeNull();
        services.GetRequiredService<IPortalAccountLookup>().Should().NotBeNull();
        services.GetRequiredService<IPortalPasswordHasher>().Should().NotBeNull();
        services.GetRequiredService<IPortalTypeDirectory>().IsAvailable.Should().BeFalse();
        services.GetRequiredService<IPortalStaffDirectory>().IsAvailable.Should().BeFalse();
        services.GetRequiredService<IPortalCountryDirectory>().IsAvailable.Should().BeFalse();
        services.GetRequiredService<IPortalRequestContext>()
            .Should().BeSameAs(services.GetRequiredService<IPortalRequestContext>(), "ein Kontext je Anfrage");
        provider.GetRequiredService<PortalSettings>().SessionIdleMinutes.Should().Be(60, "ohne Konfiguration gelten die Vorgaben");
    }

    [Fact]
    public void Registrierung_mit_Konfiguration_liest_die_Einstellungen()
    {
        using var provider = Provider(new FakeConfiguration(new() { [Section + "LockoutMinutes"] = "20" }));

        provider.GetRequiredService<PortalSettings>().LockoutMinutes.Should().Be(20);
    }

    [Fact]
    public void Einstellungen_ohne_Abschnitt_sind_die_Vorgaben()
    {
        var settings = PortalSettingsReader.Read(new FakeConfiguration([]));

        settings.MaxFailedSignIns.Should().Be(5);
        settings.LockoutDuration.Should().Be(TimeSpan.FromMinutes(15));
        settings.PasswordMinLength.Should().Be(12);
        settings.TokenLifetimes().Should().Be(PortalTokenLifetimes.Default);
        settings.TypeGroupsOrDefault().Should().BeSameAs(PortalTypeGroups.Default);
        settings.Notifications.Enabled.Should().BeNull();
        PortalSettingsReader.Read(null).SessionAbsoluteHours.Should().Be(12);
    }

    [Fact]
    public void Einstellungen_werden_gelesen_Typengruppen_und_Rechte_als_Listen()
    {
        var settings = PortalSettingsReader.Read(new FakeConfiguration(new()
        {
            [Section + "PublicBaseUrl"] = "https://portal.example.com/",
            [Section + "PasswordMinLength"] = "14",
            [Section + "DispositionMail"] = "dispo@example.com",
            [Section + "TypeGroups:1092:0"] = "14",
            [Section + "TypeGroups:1092:1"] = "15",
            [Section + "TypeGroups:1072"] = "",
            [Section + "TypeGroups:1106"] = null,
            [Section + "ModulePermissions:0"] = "project.dossiers.edit",
            [Section + "ModulePermissions:1"] = "project.dossiers.edit",
            [Section + "Notifications:Enabled"] = "false",
            [Section + "Notifications:BatchSize"] = "20",
        }));

        settings.PublicBaseUrl.Should().Be("https://portal.example.com");
        settings.PasswordMinLength.Should().Be(14);
        settings.TypeGroups[1092].Should().Equal(14, 15);
        settings.TypeGroups[1072].Should().BeNull("JSON null heisst alle Werte");
        settings.TypeGroups[1106].Should().BeEmpty("eine leere Liste heisst kein Wert");
        settings.ModulePermissions.Should().Equal("project.dossiers.edit");
        settings.Notifications.Enabled.Should().BeFalse();
        settings.Notifications.BatchSize.Should().Be(20);
    }

    [Theory]
    [InlineData("PasswordMinLength", "7")]
    [InlineData("MaxFailedSignIns", "null")]
    [InlineData("PublicBaseUrl", "http://portal.example.com")]
    [InlineData("MailFrom", "kein-absender")]
    [InlineData("Notifications:Enabled", "vielleicht")]
    [InlineData("TypeGroups:abc:0", "77")]
    public void Unzulaessiger_Wert_verhindert_den_Start_und_nennt_nur_den_Schluessel(string key, string value)
    {
        var read = () => PortalSettingsReader.Read(new FakeConfiguration(new() { [Section + key] = value }));

        var message = read.Should().Throw<InvalidOperationException>().Which.Message;
        message.Should().Contain("Helios:Warehouse:Wms:Portal");
        message.Should().NotContain(value);
    }

    [Fact]
    public async Task Ohne_uebergebene_Konfiguration_prueft_der_Start_des_Hosts_die_Einstellungen()
    {
        var services = new ServiceCollection();
        services.AddSingleton<IConfiguration>(new FakeConfiguration(new() { [Section + "PasswordMinLength"] = "7" }));
        services.AddWmsPortalFoundation();
        services.AddWmsPortalFoundation();

        services.Should().ContainSingle(descriptor =>
            descriptor.ServiceType == typeof(IHostedService) && descriptor.ImplementationType == typeof(PortalSettingsStartupCheck));
        await using var provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
        var check = provider.GetServices<IHostedService>().OfType<PortalSettingsStartupCheck>().Single();

        var start = () => check.StartAsync(CancellationToken.None);

        var message = (await start.Should().ThrowAsync<InvalidOperationException>("ein unzulässiger Wert verhindert den Start")).Which.Message;
        message.Should().Contain("PasswordMinLength").And.NotContain("7");
    }

    [Fact]
    public async Task Gueltige_Einstellungen_lassen_den_Host_starten()
    {
        using var provider = Provider(new FakeConfiguration(new() { [Section + "LockoutMinutes"] = "20" }));
        var check = provider.GetServices<IHostedService>().OfType<PortalSettingsStartupCheck>().Single();

        await check.StartAsync(CancellationToken.None);
        await check.StopAsync(CancellationToken.None);

        provider.GetRequiredService<PortalSettings>().LockoutMinutes.Should().Be(20);
    }

    [Fact]
    public void Ohne_Anmeldung_401_ohne_Funktion_403_WR_P14()
    {
        var context = new PortalRequestContext();
        var guard = new PortalAccessGuard(context);

        var anonymous = guard.Require(PortalFunctions.OrdersRead);
        anonymous.IsFailed.Should().BeTrue();
        anonymous.Errors.Single().Should().BeOfType<UnauthorizedError>();

        context.Set(Principal(PortalFunctions.OrdersRead));
        guard.RequireSignedIn().IsSuccess.Should().BeTrue();
        guard.Require(PortalFunctions.OrdersRead).IsSuccess.Should().BeTrue();
        var missing = guard.Require(PortalFunctions.OrdersDelete);
        missing.Errors.Single().Should().BeOfType<ForbiddenError>()
            .Which.Metadata[Error.CodeMetadataKey].Should().Be("warehouse.wms.portal.function_missing");
    }

    [Fact]
    public void Portal_Kontext_nimmt_kein_zweites_Konto_an()
    {
        var context = new PortalRequestContext();
        var first = Principal();
        context.Set(first);
        context.Set(first);

        var other = () => context.Set(Principal());

        other.Should().Throw<InvalidOperationException>();
        context.Current.Should().BeSameAs(first);
    }

    [Fact]
    public void Ablehnungen_der_Domaene_werden_zu_Fehlern_mit_Code_WR_P58()
    {
        var status = PortalErrors.From(PortalResult.Fail(PortalResultCodes.StatusInvalid, "WR-P40", "Status 21 ist nicht zulässig."));
        var conflict = PortalErrors.From(PortalResult.Fail(PortalResultCodes.StatusInvalid, "WR-P13", "deaktiviert"));
        var link = PortalErrors.From(PortalResult.Fail(PortalResultCodes.InvalidLink, "WR-P04", "ungültig"));
        var role = PortalErrors.From(PortalResult.Fail(PortalResultCodes.RoleInUse, "WR-P20", "in Gebrauch"));

        status.Should().BeOfType<BusinessRuleError>().Which.Code.Should().Be("warehouse.wms.portal.status_invalid");
        status.Metadata[BusinessRuleError.RuleMetadataKey].Should().Be("WR-P40");
        conflict.Should().BeOfType<ConflictError>();
        link.Should().BeOfType<BusinessRuleError>();
        role.Should().BeOfType<ConflictError>().Which.Code.Should().Be("warehouse.wms.portal.role_in_use");
        ((Action)(() => PortalErrors.From(PortalResult.Ok()))).Should().Throw<ArgumentException>();
    }

    [Fact]
    public void Protokoll_haengt_mit_Mandant_und_Konto_als_Handelndem_an()
    {
        using var db = WarehouseStockModelTests.CreateContext(WarehouseStockModelTests.Tenant);
        var portal = new PortalRequestContext();
        var principal = Principal();
        portal.Set(principal);
        var clock = Substitute.For<IDateTimeProvider>();
        clock.UtcNow.Returns(Now);
        var tenant = Substitute.For<ITenantContext>();
        tenant.HasTenant.Returns(false);
        var log = new PortalEventLog(db, portal, Substitute.For<ICurrentUser>(), tenant, clock);

        log.Append(PortalEventKinds.SignIn, null, principal.AccountId, null, null);

        var entry = db.ChangeTracker.Entries<PortalEvent>().Single().Entity;
        entry.TenantId.Should().Be(WarehouseStockModelTests.Tenant);
        entry.WmsClientId.Should().Be(principal.WmsClientId);
        entry.Actor.Should().Be(PortalActors.ForAccount(principal.AccountId));
        entry.At.Should().Be(Now);
    }

    [Fact]
    public void Protokoll_ohne_Mandant_schreibt_nichts()
    {
        using var db = WarehouseStockModelTests.CreateContext();
        var tenant = Substitute.For<ITenantContext>();
        tenant.HasTenant.Returns(false);
        var log = new PortalEventLog(db, new PortalRequestContext(), Substitute.For<ICurrentUser>(), tenant, Substitute.For<IDateTimeProvider>());

        log.Append(PortalEventKinds.Invited, Guid.NewGuid(), null, null, null);

        db.ChangeTracker.Entries<PortalEvent>().Should().BeEmpty();
    }

    [Fact]
    public void Passwort_Hash_ueber_den_gemeinsamen_Hasher_V_P1()
    {
        var hasher = new PortalPasswordHasher(new Pbkdf2PasswordHasher(1_000));
        const string password = "erfundenes-test-passwort";

        var hash = hasher.Hash(password);

        hash.Should().NotContain(password);
        hasher.Verify(hash, password).Should().BeTrue();
        hasher.Verify(hash, "anderes-test-passwort").Should().BeFalse();
        hasher.Verify(string.Empty, password).Should().BeFalse("ein eingeladenes Konto hat kein Passwort");
    }

    [Fact]
    public void Ersatz_Ports_liefern_leere_Listen()
    {
        new UnavailablePortalTypeDirectory().IsAvailable.Should().BeFalse();
        new UnavailablePortalStaffDirectory().IsAvailable.Should().BeFalse();
        new UnavailablePortalCountryDirectory().IsAvailable.Should().BeFalse();
    }

    /// <summary>Kleine Konfiguration aus Pfaden (die Tests haben nur die Abstraktionen); <c>null</c> = Schlüssel ohne Wert.</summary>
    private sealed class FakeConfiguration(Dictionary<string, string?> values) : IConfiguration
    {
        public string? this[string key]
        {
            get => values.GetValueOrDefault(key);
            set => values[key] = value;
        }

        public IConfigurationSection GetSection(string key) => new FakeSection(values, key);

        public IEnumerable<IConfigurationSection> GetChildren() => Children(values, string.Empty);

        public IChangeToken GetReloadToken() => NoChange.Instance;

        internal static IEnumerable<IConfigurationSection> Children(Dictionary<string, string?> values, string path)
        {
            var prefix = path.Length == 0 ? string.Empty : path + ":";
            return values.Keys
                .Where(key => key.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) && key.Length > prefix.Length)
                .Select(key => key[prefix.Length..].Split(':')[0])
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Select(child => (IConfigurationSection)new FakeSection(values, prefix + child))
                .ToList();
        }
    }

    private sealed class FakeSection(Dictionary<string, string?> values, string path) : IConfigurationSection
    {
        public string Key => path.Split(':')[^1];

        public string Path => path;

        public string? Value
        {
            get => values.GetValueOrDefault(path);
            set => values[path] = value;
        }

        public string? this[string key]
        {
            get => values.GetValueOrDefault(path + ":" + key);
            set => values[path + ":" + key] = value;
        }

        public IConfigurationSection GetSection(string key) => new FakeSection(values, path + ":" + key);

        public IEnumerable<IConfigurationSection> GetChildren() => FakeConfiguration.Children(values, path);

        public IChangeToken GetReloadToken() => NoChange.Instance;
    }

    private sealed class NoChange : IChangeToken, IDisposable
    {
        public static readonly NoChange Instance = new();

        public bool HasChanged => false;

        public bool ActiveChangeCallbacks => false;

        public IDisposable RegisterChangeCallback(Action<object?> callback, object? state) => this;

        public void Dispose()
        {
        }
    }
}
#endif
