using FluentAssertions;
using Helios.Modules.Order.Application.Common;
using Helios.Modules.Order.Application.Common.Ports;
using Helios.Modules.Order.Domain.Orders;
using Helios.Modules.Order.Infrastructure.Persistence.Orders;
using Helios.Shared.Application.Errors;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace Helios.Modules.Order.Tests.Persistence;

/// <summary>
/// Registrierung des Fundaments und Verhalten der Ersatz-Umsetzungen (Vertrag 1.1, M-5; Entwurf
/// Auftrag 6.1).
/// </summary>
public sealed class OrderFoundationRegistrationTests
{
    private static ServiceProvider Provider(Action<IServiceCollection>? before = null)
    {
        var services = new ServiceCollection();
        before?.Invoke(services);
        services.AddOrderFoundation();
        return services.BuildServiceProvider();
    }

    [Fact]
    public void Jedes_Repository_und_die_Nummernvergabe_sind_eingetragen()
    {
        var services = new ServiceCollection().AddOrderFoundation();

        var expected = new[]
        {
            typeof(IOrderEntryRepository), typeof(IOrderTaskRepository), typeof(IOrderPositionRepository),
            typeof(IOrderTaskAddressRepository), typeof(IOrderTaskRequirementRepository), typeof(IOrderTaskAssignmentRepository),
            typeof(IOrderCarrierRepository), typeof(IOrderClaimRepository), typeof(IOrderTotalsRepository), typeof(IOrderNumberAllocator),
        };

        foreach (var service in expected)
        {
            services.Should().ContainSingle(descriptor => descriptor.ServiceType == service && descriptor.Lifetime == ServiceLifetime.Scoped, service.Name);
        }
    }

    [Fact]
    public void Ohne_Adapter_gelten_die_Ersatz_Umsetzungen()
    {
        using var provider = Provider();
        using var scope = provider.CreateScope();

        scope.ServiceProvider.GetRequiredService<IQuotationHandoverSource>().Should().BeOfType<UnavailableQuotationHandoverSource>();
        scope.ServiceProvider.GetRequiredService<IDossierDirectory>().IsAvailable.Should().BeFalse();
        scope.ServiceProvider.GetRequiredService<IItemCatalog>().IsAvailable.Should().BeFalse();
        scope.ServiceProvider.GetRequiredService<ICurrencyRates>().IsAvailable.Should().BeFalse();
        scope.ServiceProvider.GetRequiredService<IDepartmentDirectory>().IsAvailable.Should().BeFalse();
        scope.ServiceProvider.GetRequiredService<ICustomerDirectory>().IsAvailable.Should().BeFalse();
        scope.ServiceProvider.GetRequiredService<IReferenceOrderSync>().Should().BeOfType<NoReferenceOrderSync>();
    }

    [Fact]
    public void Ein_vorher_eingetragener_Adapter_bleibt()
    {
        var adapter = Substitute.For<IDossierDirectory>();
        using var provider = Provider(services => services.AddScoped(_ => adapter));
        using var scope = provider.CreateScope();

        scope.ServiceProvider.GetRequiredService<IDossierDirectory>().Should().BeSameAs(adapter);
    }

    [Fact]
    public async Task Ohne_Offerte_scheitert_das_Lesen_und_die_Meldungen_gelingen_ohne_Wirkung()
    {
        var source = new UnavailableQuotationHandoverSource();

        var read = await source.GetAsync(Guid.NewGuid(), CancellationToken.None);
        var marked = await source.MarkOrderedAsync(Guid.NewGuid(), Guid.NewGuid(), CancellationToken.None);
        var released = await source.ReleaseOrderedAsync(Guid.NewGuid(), Guid.NewGuid(), CancellationToken.None);

        read.IsFailed.Should().BeTrue();
        read.Errors.Should().ContainSingle()
            .Which.Metadata[BusinessRuleError.RuleMetadataKey].Should().Be("integration.quotation_handover.unavailable");
        read.Errors[0].Should().BeOfType<BusinessRuleError>()
            .Which.Code.Should().Be(ErrorCodes.BusinessRule.ResourceUnavailable);
        marked.IsSuccess.Should().BeTrue();
        released.IsSuccess.Should().BeTrue();
    }

    [Fact]
    public async Task Ersatz_Umsetzungen_liefern_harmlose_Vorgaben()
    {
        var currency = Guid.NewGuid();

        var rate = await new UnavailableCurrencyRates().GetRateAsync(currency, new DateOnly(2026, 11, 25), CancellationToken.None);
        var baseCurrency = await new UnavailableCurrencyRates().GetBaseCurrencyAsync(CancellationToken.None);
        var item = await new UnavailableItemCatalog().GetAsync(Guid.NewGuid(), "de", CancellationToken.None);
        var price = await new UnavailableItemCatalog().FindUnitPriceAsync(Guid.NewGuid(), new DateOnly(2026, 11, 25), null, CancellationToken.None);
        var dossier = await new UnavailableDossierDirectory().GetAsync(Guid.NewGuid(), CancellationToken.None);
        var dossiers = await new UnavailableDossierDirectory().GetManyAsync([Guid.NewGuid()], CancellationToken.None);
        var department = await new UnavailableDepartmentDirectory().GetAsync(Guid.NewGuid(), CancellationToken.None);
        var customer = await new UnavailableCustomerDirectory().GetAsync(Guid.NewGuid(), CancellationToken.None);

        rate.Should().Be(new CurrencyRate(currency, string.Empty, 1m, HasValidPeriod: false), "ohne Finanzen gilt Kurs 1");
        baseCurrency.IsChf.Should().BeTrue("ohne Finanzen gilt die Hauswährung als CHF; die 5-Rappen-Rundung bleibt");
        item.Should().BeNull();
        price.Should().Be(0m);
        dossier.Should().BeNull();
        dossiers.Should().BeEmpty();
        department.Should().BeNull();
        customer.Should().BeNull();
    }

    [Fact]
    public void Momentaufnahmen_der_Ports_ergeben_die_Momentaufnahme_der_Position()
    {
        var vat = Guid.NewGuid();
        var snapshot = new ItemSnapshot(Guid.NewGuid(), "M-1", "Karton", 1, false, true, false, true, UnitNumber: 7, VatCodeId: vat);
        var handover = new QuotationHandoverPosition(
            snapshot.Id, "M-1", "Karton", 7, 1, false, true, false, vat,
            10m, 0m, 2.5m, 2.5m, 0m, 25m, 0m, 0m, 0m, 0m, 25m, 25m, 0m, 0m, 0m, 0m, 25m);

        snapshot.ToPositionItem().Should().Be(handover.ToPositionItem());
        snapshot.ToPositionItem().VatCodeId.Should().Be(vat);
    }

    [Fact]
    public void Gesperrtes_Dossier_ist_inaktiv_oder_nicht_offen()
    {
        static DossierReference Dossier(bool isActive, bool isOpen) =>
            new(Guid.NewGuid(), 1, null, Guid.NewGuid(), null, new(null, null, null), null, null, isActive, isOpen, null, false);

        Dossier(true, true).IsLocked.Should().BeFalse();
        Dossier(false, true).IsLocked.Should().BeTrue();
        Dossier(true, false).IsLocked.Should().BeTrue();
    }

    [Fact]
    public async Task Referenzauftrag_wird_ohne_Wirkung_nachgefuehrt()
    {
        var sync = new NoReferenceOrderSync();

        var act = () => sync.SyncTaskAsync(OrderTaskId.New(), CancellationToken.None);

        await act.Should().NotThrowAsync();
    }

    [Fact]
    public void Handover_meldet_die_Zustaendigen_zwischen_den_Modulen()
    {
        var responsible = Guid.NewGuid();
        var external = Guid.NewGuid();
        var handover = new QuotationHandover
        {
            QuotationId = Guid.NewGuid(),
            QuotationNumber = "ZH2026-1001",
            Version = 1,
            DepartmentId = Guid.NewGuid(),
            ResponsibleUserId = responsible,
            ExternalUserId = external,
        };

        handover.Responsibles.Should().Be(new Helios.Shared.Application.Business.BusinessResponsibles(responsible, external, null));
        handover.Language.Should().Be("de");
        handover.ExchangeRate.Should().Be(1m);
        handover.Tasks.Should().BeEmpty();
    }
}
