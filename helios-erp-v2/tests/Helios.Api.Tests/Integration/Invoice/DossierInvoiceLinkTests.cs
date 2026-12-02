using FluentAssertions;
using Helios.Api.Integration;
using Helios.Api.Integration.Invoice;
using Helios.Modules.Invoice.Application.Common;
using Helios.Modules.Invoice.Application.Common.Ports;
using Helios.Modules.Invoice.Application.Invoices;
using Helios.Modules.Order.Application.Orders;
using Helios.Modules.Project.Application.Common.Ports;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Exceptions;
using MediatR;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using NSubstitute;

namespace Helios.Api.Tests.Integration.Invoice;

/// <summary>
/// Die beiden Adapter des Dossiers mit angeschlossener Rechnung (Entwurf Rechnung 6.5; Vertrag P-4,
/// P-5): Abschlussdatum aus dem spätesten Rechnungsdatum, Suche nach Rechnungsnummer. Dazu die
/// Registrierung der Rechnung und ihre Einstellungen.
/// </summary>
public sealed class DossierInvoiceLinkTests : IDisposable
{
    private static readonly Guid Dossier = Guid.Parse("0f3c2a61-8d1e-4b7a-9c55-1a2b3c4d7301");

    private readonly InvoiceAdapterTestServices _services;
    private readonly ServiceProvider _provider;
    private readonly IServiceScope _scope;

    public DossierInvoiceLinkTests()
    {
        // Die Adapter des Dossiers trägt AddHeliosIntegration ein; die Rechnung schliesst sie an.
        _services = new InvoiceAdapterTestServices();
        var services = IntegrationTestServices.WithSender(_services.Sender);
        services.AddHeliosIntegration(IntegrationTestServices.Configuration());
        services.AddHeliosInvoiceIntegration(IntegrationTestServices.Configuration());

        // Ohne angeschlossenes Mietkonto (Lager-Welle W1): diese Tests prüfen nur die Rechnung.
        services.RemoveAll(typeof(IntegrationRegistration).Assembly.GetType("Helios.Api.Integration.Warehouse.Rental.IDossierRentLink", throwOnError: true)!);
        _provider = IntegrationTestServices.Build(services);
        _scope = _provider.CreateScope();
    }

    private IDossierClosingFacts Facts => _scope.ServiceProvider.GetRequiredService<IDossierClosingFacts>();

    private IDossierRelatedSearch Search => _scope.ServiceProvider.GetRequiredService<IDossierRelatedSearch>();

    public void Dispose()
    {
        _scope.Dispose();
        _provider.Dispose();
        _services.Dispose();
    }

    private static DossierRelatedCriteria Criteria(long? invoiceFrom = null, long? invoiceTo = null, string? orderTitle = null) =>
        new(null, null, invoiceFrom, invoiceTo, orderTitle, null, null, null, null, null, null, null, null, null);

    // ---- Abschluss (P-5) ---------------------------------------------------------------------

    [Fact]
    public async Task Abschluss_kennt_das_spaeteste_Rechnungsdatum_das_Mietkonto_bleibt_unbekannt()
    {
        _services.Answer<GetDossierOrderFacts, DossierOrderFactsDto>(_ => new DossierOrderFactsDto(3, new DateOnly(2026, 12, 4)));
        _services.Answer<GetDossierInvoiceFacts, DossierInvoiceFactsDto>(_ => new DossierInvoiceFactsDto(2, 1, new DateOnly(2026, 12, 18)));

        var facts = await Facts.GetAsync(Dossier, CancellationToken.None);

        facts.Should().Be(new DossierClosingFacts(
            LatestOrderTaskDate: new DateOnly(2026, 12, 4),
            LatestInvoiceDate: new DateOnly(2026, 12, 18),
            HasOpenRentItems: false,
            OrderCount: 3,
            OrdersKnown: true,
            InvoicesKnown: true,
            RentAccountKnown: false));
        facts.IsComplete.Should().BeFalse("das Mietkonto ist nicht gebaut");
        _services.Sent<GetDossierInvoiceFacts>().Should().Equal(new GetDossierInvoiceFacts(Dossier));
    }

    [Fact]
    public async Task Scheitert_nur_die_Rechnung_bleiben_allein_die_Rechnungen_unbekannt()
    {
        _services.Answer<GetDossierOrderFacts, DossierOrderFactsDto>(_ => new DossierOrderFactsDto(1, new DateOnly(2026, 12, 4)));
        _services.Fails<GetDossierInvoiceFacts, DossierInvoiceFactsDto>(new UnauthorizedError());

        var facts = await Facts.GetAsync(Dossier, CancellationToken.None);

        facts.OrdersKnown.Should().BeTrue();
        facts.OrderCount.Should().Be(1);
        facts.InvoicesKnown.Should().BeFalse();
        facts.LatestInvoiceDate.Should().BeNull();
    }

    // ---- Suche (P-4) -------------------------------------------------------------------------

    [Fact]
    public async Task Nur_Rechnungsnummern_fragt_allein_die_Rechnung()
    {
        var found = InvoiceAdapterTestServices.Ids(2);
        _services.Answer<FindDossierIdsByInvoiceNumber, IReadOnlyList<Guid>>(_ => found);

        var ids = await Search.FindDossierIdsAsync(Criteria(invoiceFrom: 2026_00100, invoiceTo: 2026_00199), 500, CancellationToken.None);

        ids.Should().Equal(found);
        _services.Sent<FindDossierIdsByInvoiceNumber>().Should().ContainSingle().Which.Should().Be(
            new FindDossierIdsByInvoiceNumber(2026_00100, 2026_00199, 501),
            "«Limit + 1», damit das Dossier «zu viele Treffer» erkennt");
        _services.Sent<FindDossierIdsByOrderCriteria>().Should().BeEmpty("ohne Kriterien des Auftrags träfe er jedes Dossier mit Auftrag");
    }

    [Fact]
    public async Task Rechnungsnummer_und_Kriterien_des_Auftrags_werden_geschnitten()
    {
        var both = Guid.NewGuid();
        var onlyInvoice = Guid.NewGuid();
        var onlyOrder = Guid.NewGuid();
        _services.Answer<FindDossierIdsByInvoiceNumber, IReadOnlyList<Guid>>(_ => [onlyInvoice, both]);
        _services.Answer<FindDossierIdsByOrderCriteria, IReadOnlyList<Guid>>(_ => [onlyOrder, both]);

        var ids = await Search.FindDossierIdsAsync(Criteria(invoiceFrom: 100, orderTitle: "Umzug"), 500, CancellationToken.None);

        ids.Should().Equal(both);
        var order = _services.Sent<FindDossierIdsByOrderCriteria>().Should().ContainSingle().Subject;
        order.Criteria.OrderTitle.Should().Be("Umzug");
        order.Limit.Should().Be(FindDossierIdsByOrderCriteria.MaxLimit, "für den Schnitt darf die Liste des Auftrags nicht gekürzt sein");
        _services.Sent<FindDossierIdsByInvoiceNumber>().Should().ContainSingle()
            .Which.Limit.Should().Be(10_000, "ebenso wenig die Liste der Rechnung");
    }

    [Fact]
    public async Task Der_Schnitt_liefert_hoechstens_Limit_plus_1_Ids()
    {
        var both = InvoiceAdapterTestServices.Ids(5);
        _services.Answer<FindDossierIdsByInvoiceNumber, IReadOnlyList<Guid>>(_ => both);
        _services.Answer<FindDossierIdsByOrderCriteria, IReadOnlyList<Guid>>(_ => both);

        var ids = await Search.FindDossierIdsAsync(Criteria(invoiceFrom: 100, orderTitle: "Umzug"), 3, CancellationToken.None);

        ids.Should().Equal(both.Take(4));
    }

    [Fact]
    public async Task Keine_Rechnung_im_Bereich_findet_nichts_ohne_den_Auftrag_zu_fragen_Fehler_brechen_ab()
    {
        _services.Answer<FindDossierIdsByInvoiceNumber, IReadOnlyList<Guid>>(_ => []);

        (await Search.FindDossierIdsAsync(Criteria(invoiceFrom: 100, orderTitle: "Umzug"), 500, CancellationToken.None)).Should().BeEmpty();
        _services.Sent<FindDossierIdsByOrderCriteria>().Should().BeEmpty();

        _services.Fails<FindDossierIdsByInvoiceNumber, IReadOnlyList<Guid>>(new UnauthorizedError());
        var act = () => Search.FindDossierIdsAsync(Criteria(invoiceTo: 100), 500, CancellationToken.None);
        (await act.Should().ThrowAsync<InvalidOperationException>()).Which.Message.Should().Contain("FindDossierIdsByInvoiceNumber");
    }

    [Fact]
    public async Task Ohne_angeschlossene_Rechnung_bleibt_es_beim_bisherigen_Verhalten()
    {
        var sender = Substitute.For<ISender>();
        var services = IntegrationTestServices.WithSender(sender);
        services.AddHeliosIntegration(IntegrationTestServices.Configuration());
        services.RemoveAll(typeof(IntegrationRegistration).Assembly.GetType("Helios.Api.Integration.Invoice.Dossiers.IDossierInvoiceLink", throwOnError: true)!);
        await using var provider = IntegrationTestServices.Build(services);
        using var scope = provider.CreateScope();

        var act = () => scope.ServiceProvider.GetRequiredService<IDossierRelatedSearch>()
            .FindDossierIdsAsync(Criteria(invoiceFrom: 100), 500, CancellationToken.None);

        (await act.Should().ThrowAsync<InvalidValueObjectException>()).Which.ValueObjectName.Should().Be("Re.-Nr.");
        sender.ReceivedCalls().Should().BeEmpty();
    }

    // ---- Registrierung und Einstellungen -----------------------------------------------------

    [Fact]
    public void Jeder_Port_der_Rechnung_mit_Anbieter_hat_seinen_Adapter()
    {
        (Type Port, string Adapter)[] expected =
        [
            (typeof(IInvoiceOrderGateway), "InvoiceOrderGatewayAdapter"),
            (typeof(IInvoiceFeedbackSource), "InvoiceFeedbackSourceAdapter"),
            (typeof(IInvoiceDossierDirectory), "InvoiceDossierDirectoryAdapter"),
            (typeof(IInvoiceCustomerDirectory), "InvoiceCustomerDirectoryAdapter"),
            (typeof(IInvoiceAddressBook), "InvoiceAddressBookAdapter"),
            (typeof(IInvoiceItemCatalog), "InvoiceItemCatalogAdapter"),
            (typeof(IInvoiceFinance), "InvoiceFinanceAdapter"),
            (typeof(IInvoiceOrganisation), "InvoiceOrganisationAdapter"),
            (typeof(IInvoiceTemplateSource), "InvoiceTemplateSourceAdapter"),
            (typeof(IInvoicePrintLayoutSource), "InvoicePrintLayoutSourceAdapter"),
            (typeof(IInvoiceMailTexts), "InvoiceMailTextsAdapter"),
        ];

        foreach (var (port, adapter) in expected)
        {
            _scope.ServiceProvider.GetRequiredService(port).GetType().Name.Should().Be(adapter);
        }

        // Das Mietkonto ist seit Lager-Welle W1 angeschlossen; die Dokumentablage ist nicht gebaut: kein Adapter,
        // es gilt die Ersatz-Umsetzung des Moduls.
        _scope.ServiceProvider.GetRequiredService<IInvoiceRentSource>().GetType().Name.Should().Be("InvoiceRentSourceAdapter");
        _scope.ServiceProvider.GetService<IInvoiceDocumentArchive>().Should().BeNull();
    }

    [Fact]
    public void Einstellungen_der_Rechnung_aus_der_Konfiguration_sonst_die_Vorgaben()
    {
        _scope.ServiceProvider.GetRequiredService<InvoiceSettings>().Should().BeEquivalentTo(new InvoiceSettings());
        _scope.ServiceProvider.GetRequiredService<InvoiceMailSettings>().Should().Be(new InvoiceMailSettings(false));

        var settings = InvoiceConfiguration.Read(IntegrationTestServices.Configuration(
            ("Helios:Invoice:SalesBillableFromStatus", "15"),
            ("Helios:Invoice:RentBillableFromStatus", "15"),
            ("Helios:Invoice:SalesUseDeliveredQuantity", "false"),
            ("Helios:Invoice:AdvanceAccountNumbers:0", "2030"),
            ("Helios:Invoice:PaymentTermByDepartmentNumber:300", "3"),
            ("Helios:Invoice:CreditNotePaymentTermNumber", "9")));
        var mail = InvoiceConfiguration.ReadMail(IntegrationTestServices.Configuration(("Helios:Invoice:Mail:SendAsClerk", "true")));

        settings.SalesBillableFromStatus.Should().Be(15);
        settings.RentBillableFromStatus.Should().Be(15);
        settings.SalesUseDeliveredQuantity.Should().BeFalse();
        settings.AdvanceAccountNumbers.Should().Equal("2030");
        settings.PaymentTermFor(300).Should().Be(3);
        settings.CreditNotePaymentTermNumber.Should().Be(9);
        mail.SendAsClerk.Should().BeTrue();

        var invalid = () => InvoiceConfiguration.Read(IntegrationTestServices.Configuration(("Helios:Invoice:SalesBillableFromStatus", "40")));
        invalid.Should().Throw<InvalidOperationException>().WithMessage("*SalesBillableFromStatus*");
    }
}
