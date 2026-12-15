using FluentAssertions;
using FluentResults;
using Helios.Api.Background;
using Helios.Modules.Warehouse.Infrastructure.Wms.History;
using Helios.Modules.Warehouse.Infrastructure.Wms.Orders;
using Helios.Modules.SystemAdmin.Application;
using Helios.Modules.SystemAdmin.Application.Identity;
using Helios.Modules.SystemAdmin.Domain.Identity;
using Helios.Shared.Application.Abstractions;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Primitives;
using MediatR;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using NSubstitute;

namespace Helios.Api.Tests.Background;

/// <summary>Mandant und Systembenutzer für Hintergrunddienste (Vorarbeit V-09).</summary>
public sealed class BackgroundRunnerTests : IDisposable
{
    private const string JobName = "offer-follow-up";

    private static readonly Guid TenantA = Guid.Parse("a0000000-0000-4000-8000-00000000000a");
    private static readonly Guid TenantB = Guid.Parse("a0000000-0000-4000-8000-00000000000b");
    private static readonly Guid TenantC = Guid.Parse("a0000000-0000-4000-8000-00000000000c");

    private readonly BackgroundTestHost _host = new();

    public void Dispose() => _host.Dispose();

    private async Task<List<ObservedScope>> RunAsync(IReadOnlyCollection<string> permissions)
    {
        var observed = new List<ObservedScope>();
        await _host.Runner.RunForEachTenantAsync(
            JobName,
            permissions,
            (services, _) =>
            {
                observed.Add(Observe.Scope(services));
                return Task.CompletedTask;
            },
            CancellationToken.None);
        return observed;
    }

    [Fact]
    public async Task Jeder_Mandant_arbeitet_in_einem_eigenen_Scope_mit_seinem_Mandanten_und_dem_Systembenutzer()
    {
        _host.TenantsAre(TenantA, TenantB);

        var observed = await RunAsync(["quotation.offers.view"]);

        observed.Select(scope => scope.TenantId).Should().Equal(TenantA, TenantB);
        observed[0].Services.Should().NotBeSameAs(observed[1].Services);
        foreach (var scope in observed)
        {
            scope.HasTenant.Should().BeTrue();
            scope.IsAuthenticated.Should().BeTrue();
            scope.UserName.Should().Be("system:offer-follow-up");
            scope.UserId.Should().Be(Guid.Empty);
            scope.UserTenantId.Should().Be(scope.TenantId);
            scope.HasSession.Should().BeFalse();
        }
    }

    [Fact]
    public async Task Die_Dienste_eines_Mandanten_gehoeren_nur_ihm_und_werden_danach_freigegeben()
    {
        using var host = new BackgroundTestHost(configure: services => services.AddScoped<ScopedProbe>());
        host.TenantsAre(TenantA, TenantB);
        var probes = new List<ScopedProbe>();

        await host.Runner.RunForEachTenantAsync(
            JobName,
            [],
            (services, _) =>
            {
                probes.Add(services.GetRequiredService<ScopedProbe>());
                return Task.CompletedTask;
            },
            CancellationToken.None);

        probes.Should().HaveCount(2);
        probes[0].Should().NotBeSameAs(probes[1]);
        probes.Should().OnlyContain(probe => probe.IsDisposed);
    }

    [Fact]
    public async Task Der_Systembenutzer_hat_genau_die_genannten_Rechte()
    {
        _host.TenantsAre(TenantA);
        bool[] checks = [];

        await _host.Runner.RunForEachTenantAsync(
            JobName,
            ["quotation.offers.view", "quotation.offers.edit"],
            (services, _) =>
            {
                var user = services.GetRequiredService<ICurrentUser>();
                user.Permissions.Should().BeEquivalentTo("quotation.offers.view", "quotation.offers.edit");
                checks =
                [
                    user.HasPermission("quotation.offers.view"),
                    user.HasPermission("quotation.offers.edit"),
                    user.HasPermission("quotation.offers.delete"),
                    user.HasPermission("Quotation.Offers.View"),
                    user.HasPermission(SystemAdminPermissions.Administrator),
                    user.HasPermission(string.Empty),
                ];
                return Task.CompletedTask;
            },
            CancellationToken.None);

        checks.Should().Equal(true, true, false, false, false, false);
    }

    [Fact]
    public async Task Ohne_genannte_Rechte_hat_der_Systembenutzer_keine()
    {
        _host.TenantsAre(TenantA);

        var observed = await RunAsync([]);

        observed.Should().ContainSingle().Which.Permissions.Should().BeEmpty();
        observed[0].IsAuthenticated.Should().BeTrue();
    }

    [Fact]
    public async Task Ein_Fehler_eines_Mandanten_bricht_die_anderen_nicht_ab_und_wird_am_Ende_gesammelt_gemeldet()
    {
        _host.TenantsAre(TenantA, TenantB, TenantC);
        var done = new List<Guid>();

        var act = () => _host.Runner.RunForEachTenantAsync(
            JobName,
            [],
            (services, _) =>
            {
                var tenant = services.GetRequiredService<ITenantContext>().CurrentTenant.Value;
                if (tenant == TenantB)
                {
                    throw new InvalidOperationException("Offerte 4711 an kunde@kunde.example: geheimer Inhalt");
                }

                done.Add(tenant);
                return Task.CompletedTask;
            },
            CancellationToken.None);

        var exception = (await act.Should().ThrowAsync<BackgroundJobFailedException>()).Which;
        done.Should().Equal(TenantA, TenantC);
        exception.JobName.Should().Be(JobName);
        exception.TenantCount.Should().Be(3);
        var failure = exception.Failures.Should().ContainSingle().Which;
        failure.TenantId.Should().Be(TenantId.From(TenantB));
        failure.ErrorType.Should().Be(typeof(InvalidOperationException).FullName);
        failure.Exception.Should().BeOfType<InvalidOperationException>();
        exception.InnerException.Should().BeNull();
        exception.Message.Should().Be("Der Hintergrunddienst «offer-follow-up» ist für 1 von 3 Mandanten gescheitert.");
        failure.ToString().Should().NotContain("geheim");

        _host.Logs.Entries.Should().Contain(entry => entry.Level == LogLevel.Error && entry.Text.Contains(TenantB.ToString()));
        _host.Logs.AllText.Should().NotContainAny("geheim", "kunde@kunde.example", "4711");
    }

    [Fact]
    public async Task Ein_Abbruch_beendet_den_Lauf_und_die_uebrigen_Mandanten_laufen_nicht()
    {
        _host.TenantsAre(TenantA, TenantB, TenantC);
        using var cancellation = new CancellationTokenSource();
        var started = new List<Guid>();

        var act = () => _host.Runner.RunForEachTenantAsync(
            JobName,
            [],
            async (services, cancellationToken) =>
            {
                started.Add(services.GetRequiredService<ITenantContext>().CurrentTenant.Value);
                await cancellation.CancelAsync();
                await Task.Delay(Timeout.Infinite, cancellationToken);
            },
            cancellation.Token);

        await act.Should().ThrowAsync<OperationCanceledException>();
        started.Should().Equal(TenantA);
    }

    [Fact]
    public async Task Ein_Abbruch_vor_dem_Start_fragt_nicht_einmal_nach_den_Mandanten()
    {
        _host.TenantsAre(TenantA);
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();
        var calls = 0;

        var act = () => _host.Runner.RunForEachTenantAsync(JobName, [], (_, _) => Task.FromResult(++calls), cancellation.Token);

        await act.Should().ThrowAsync<OperationCanceledException>();
        calls.Should().Be(0);
        _host.Sender.ReceivedCalls().Should().BeEmpty();
    }

    [Fact]
    public async Task Die_Mandanten_kommen_einmal_aus_der_Systemverwaltung_doppelte_und_leere_entfallen()
    {
        _host.TenantsAre(TenantA, Guid.Empty, TenantA, TenantB);

        var observed = await RunAsync([]);

        observed.Select(scope => scope.TenantId).Should().Equal(TenantA, TenantB);
        _host.Sender.ReceivedCalls().Should().ContainSingle()
            .Which.GetArguments()[0].Should().BeOfType<GetLoginCompanies>();
    }

    [Fact]
    public async Task Ist_die_Mandantenliste_nicht_verfuegbar_laeuft_nichts()
    {
        _host.Sender.Send(Arg.Any<GetLoginCompanies>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(Result.Fail<IReadOnlyList<LoginCompanyDto>>(new UnauthorizedError())));
        var calls = 0;

        var act = () => _host.Runner.RunForEachTenantAsync(JobName, [], (_, _) => Task.FromResult(++calls), CancellationToken.None);

        await act.Should().ThrowAsync<InvalidOperationException>();
        calls.Should().Be(0);
        _host.Logs.AllText.Should().Contain(ErrorCodes.Security.Unauthorized);
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("system:x")]
    [InlineData("mit leerzeichen")]
    [InlineData("-beginnt-mit-strich")]
    [InlineData("zeilen\numbruch")]
    [InlineData("äöü")]
    public async Task Ein_unzulaessiger_Dienstname_wird_abgelehnt(string jobName)
    {
        _host.TenantsAre(TenantA);

        var act = () => _host.Runner.RunForEachTenantAsync(jobName, [], (_, _) => Task.CompletedTask, CancellationToken.None);

        await act.Should().ThrowAsync<ArgumentException>();
        _host.Sender.ReceivedCalls().Should().BeEmpty();
    }

    [Fact]
    public async Task Die_Namen_der_WMS_Laeufe_sind_zulaessig()
    {
        // W5: mit «system:» davor scheiterte jeder Lauf des WMS an der Prüfung des Namens (Nachtlauf und Abgleich).
        _host.TenantsAre(TenantA);
        var services = new ServiceCollection();
        services.AddWmsOrders();
        using var provider = services.BuildServiceProvider();
        var names = provider.GetServices<IWmsIntervalJob>().Select(job => job.Name).Append(WmsJobsWorker.HistoryJobName).ToList();

        names.Should().HaveCountGreaterThan(1);
        foreach (var name in names)
        {
            await _host.Runner.RunForEachTenantAsync(name, [], (_, _) => Task.CompletedTask, CancellationToken.None);
        }
    }

    [Fact]
    public async Task Ein_zu_langer_Dienstname_und_ein_leeres_Recht_werden_abgelehnt()
    {
        _host.TenantsAre(TenantA);

        var tooLong = () => _host.Runner.RunForEachTenantAsync(new string('a', 65), [], (_, _) => Task.CompletedTask, CancellationToken.None);
        var emptyPermission = () => _host.Runner.RunForEachTenantAsync(JobName, ["quotation.offers.view", " "], (_, _) => Task.CompletedTask, CancellationToken.None);

        await tooLong.Should().ThrowAsync<ArgumentException>();
        await emptyPermission.Should().ThrowAsync<ArgumentException>();
        await _host.Runner.RunForEachTenantAsync(new string('a', 64), [], (_, _) => Task.CompletedTask, CancellationToken.None);
    }

    [Fact]
    public async Task Ausserhalb_des_Runners_gibt_es_keinen_Systembenutzer()
    {
        _host.TenantsAre(TenantA);
        await RunAsync(["system.administrator"]);

        // Ein Scope wie der einer Anfrage ohne Sitzung, auch nach einem Lauf.
        using var scope = _host.Provider.CreateScope();
        var observed = Observe.Scope(scope.ServiceProvider);

        observed.IsAuthenticated.Should().BeFalse();
        observed.UserName.Should().BeNull();
        observed.UserId.Should().BeNull();
        observed.Permissions.Should().BeEmpty();
        observed.HasTenant.Should().BeFalse();
        scope.ServiceProvider.GetRequiredService<ICurrentUser>().HasPermission("system.administrator").Should().BeFalse();
    }

    [Fact]
    public void In_einer_Anfrage_gilt_der_Benutzer_der_Sitzung()
    {
        using var scope = _host.Provider.CreateScope();
        scope.ServiceProvider.GetRequiredService<SessionContext>().Set(Principal("anna.muster", "quotation.offers.view"));

        var observed = Observe.Scope(scope.ServiceProvider);

        observed.IsAuthenticated.Should().BeTrue();
        observed.UserName.Should().Be("anna.muster");
        observed.UserId.Should().Be(AnnaId);
        observed.TenantId.Should().Be(TenantA);
        observed.Permissions.Should().Equal("quotation.offers.view");
    }

    [Theory]
    [InlineData("system:offer-follow-up")]
    [InlineData("System:Offer-Follow-Up")]
    [InlineData("SYSTEM:")]
    public void Ein_Sitzungsbenutzer_mit_dem_Namen_eines_Systembenutzers_gilt_nicht_als_angemeldet(string userName)
    {
        using var scope = _host.Provider.CreateScope();
        scope.ServiceProvider.GetRequiredService<SessionContext>().Set(Principal(userName, "system.administrator"));

        var observed = Observe.Scope(scope.ServiceProvider);

        observed.IsAuthenticated.Should().BeFalse();
        observed.UserName.Should().BeNull();
        observed.Permissions.Should().BeEmpty();
        observed.HasTenant.Should().BeFalse();
        scope.ServiceProvider.GetRequiredService<ICurrentUser>().HasPermission("system.administrator").Should().BeFalse();
    }

    [Fact]
    public async Task Steht_die_Registrierung_zu_frueh_bricht_der_Lauf_ab_statt_ohne_Anmeldung_zu_arbeiten()
    {
        using var host = new BackgroundTestHost(backgroundFirst: true);
        host.TenantsAre(TenantA, TenantB);
        var calls = 0;

        var act = () => host.Runner.RunForEachTenantAsync(JobName, [], (_, _) => Task.FromResult(++calls), CancellationToken.None);

        var exception = (await act.Should().ThrowAsync<InvalidOperationException>()).Which;
        exception.Message.Should().Contain("AddHeliosBackground");
        calls.Should().Be(0);
    }

    [Fact]
    public void Die_Registrierung_ersetzt_den_angemeldeten_Benutzer_genau_einmal()
    {
        var services = new ServiceCollection();
        services.AddScoped<SessionContext>();
        services.AddScoped<ICurrentUser, SessionCurrentUser>();

        services.AddHeliosBackground();

        services.Where(descriptor => descriptor.ServiceType == typeof(ICurrentUser)).Should().ContainSingle()
            .Which.ImplementationType!.Name.Should().Be("HostCurrentUser");
        services.Where(descriptor => descriptor.ServiceType == typeof(IBackgroundRunner)).Should().ContainSingle()
            .Which.Lifetime.Should().Be(ServiceLifetime.Singleton);
    }

    private static readonly Guid AnnaId = Guid.Parse("0f3c2a61-8d1e-4b7a-9c55-1a2b3c4d5e01");

    private static SessionPrincipal Principal(string userName, params string[] permissions) => new(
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

    private sealed class ScopedProbe : IDisposable
    {
        public bool IsDisposed { get; private set; }

        public void Dispose() => IsDisposed = true;
    }
}
