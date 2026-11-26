using FluentAssertions;
using Helios.Modules.Invoice.Application.Common.Ports;
using Helios.Modules.Invoice.Application.Invoices;
using Helios.Modules.Invoice.Domain.Invoices;
using Helios.Shared.Application.Errors;
using Microsoft.Extensions.DependencyInjection;

namespace Helios.Modules.Invoice.Tests.Invoices;

/// <summary>Ports P-R1 bis P-R10: Ersatz-Umsetzungen nach Entwurf 6.1 und ihre Registrierung.</summary>
public sealed class InvoicePortsTests
{
    private static readonly CancellationToken None = CancellationToken.None;

    [Fact]
    public async Task Auftrag_ohne_Anbieter_liefert_leere_Listen_und_schreibt_nur_ohne_Positionen()
    {
        var port = new UnavailableInvoiceOrderGateway();
        var invoiceId = Guid.NewGuid();

        port.IsAvailable.Should().BeFalse();
        (await port.ListBillableTasksAsync(Guid.NewGuid(), null, null, None)).Value.Should().BeEmpty();
        (await port.GetBillablePositionsAsync([Guid.NewGuid()], null, None)).Value.Should().BeEmpty();
        (await port.GetOrderHeadersAsync([Guid.NewGuid()], None)).Should().BeEmpty();
        (await port.ListDraftInvoiceReferencesAsync(None)).Should().BeEmpty();
        (await port.FindDossierIdsAsync(new InvoiceOrderCriteria("x", null, null, null, null, null, null), 10, None)).Should().BeEmpty();

        // Erfolg ohne Wirkung, wenn keine Position betroffen ist: Rechnungen ohne Auftrag bleiben möglich.
        (await port.SyncAsync(invoiceId, [], [], InvoiceStatus.Draft, None)).IsSuccess.Should().BeTrue();
        (await port.MarkInvoicedAsync([], invoiceId, InvoiceStatus.Final, None)).IsSuccess.Should().BeTrue();
        (await port.ReleaseAsync(invoiceId, None)).IsSuccess.Should().BeTrue();

        var sync = await port.SyncAsync(invoiceId, [Guid.NewGuid()], [], InvoiceStatus.Draft, None);
        sync.IsFailed.Should().BeTrue();
        sync.Errors[0].Metadata[BusinessRuleError.RuleMetadataKey].Should().Be("integration.invoice_order_gateway.unavailable");
        (await port.MarkInvoicedAsync([Guid.NewGuid()], invoiceId, InvoiceStatus.Final, None)).IsFailed.Should().BeTrue();
        (await port.MarkClosedAsync([Guid.NewGuid()], invoiceId, None)).IsFailed.Should().BeTrue();
    }

    [Fact]
    public async Task Uebrige_Ports_ohne_Anbieter_liefern_harmlose_Vorgaben()
    {
        var id = Guid.NewGuid();

        (await new UnavailableInvoiceDossierDirectory().GetAsync(id, None)).Should().BeNull();
        (await new UnavailableInvoiceDossierDirectory().GetManyAsync([id], None)).Should().BeEmpty();
        (await new UnavailableInvoiceCustomerDirectory().GetAsync(id, None)).Should().BeNull();
        (await new UnavailableInvoiceAddressBook().GetManyAsync([id], None)).Should().BeEmpty();
        (await new UnavailableInvoiceItemCatalog().GetManyAsync([id], "de", None)).Should().BeEmpty();
        (await new UnavailableInvoiceItemCatalog().FindPriceAsync(new InvoicePriceRequest(id, InvoiceWorld.Today, 1m, null, null), None)).Should().BeNull();
        (await ((IInvoiceItemCatalog)new UnavailableInvoiceItemCatalog()).FindByNumbersAsync(["1000"], "de", None)).Should().BeEmpty();

        var finance = new UnavailableInvoiceFinance();
        (await finance.GetBaseCurrencyAsync(None)).Should().BeNull();
        (await finance.GetRateAsync(id, InvoiceWorld.Today, None)).Should().BeNull();
        (await finance.ListVatRatesAsync(InvoiceWorld.Today, None)).Should().BeEmpty();
        (await finance.GetLedgerAccountsAsync([id], None)).Should().BeEmpty();
        (await finance.GetDefaultBankAsync(null, None)).Should().BeNull();
        (await finance.GetBankPaymentProfileAsync(id, None)).Should().BeNull();

        var organisation = new UnavailableInvoiceOrganisation();
        (await organisation.GetCompanyProfileAsync(None)).Should().BeNull();
        (await organisation.GetDepartmentsAsync(None)).Should().BeEmpty();
        (await organisation.GetUserContactsAsync([id], None)).Should().BeEmpty();
        (await organisation.GetCurrentUserAsync(None)).Should().Be(new InvoiceUser(Guid.Empty, null, false, false));
        (await organisation.GetTypeTextsAsync(1273, "de", None)).Should().BeEmpty();

        (await new UnavailableInvoiceTemplateSource().ListAsync(null, None)).Value.Should().BeEmpty();
        (await new UnavailableInvoiceTemplateSource().GetContentAsync(id, "de", None)).IsFailed.Should().BeTrue();
        (await new UnavailableInvoicePrintLayoutSource().GetEffectiveAsync(null, null, None)).Value.Should().BeNull();
        (await new UnavailableInvoiceMailTexts().GetAsync(id, "de", None)).Should().BeNull();
        (await new UnavailableInvoiceDocumentArchive().FindAsync(id, None)).Should().BeNull();
        (await new UnavailableInvoiceDocumentArchive().StoreAsync(id, "Rechnung.pdf", [1], None)).IsFailed.Should().BeTrue();

        // P-R9: ohne Rückmeldung keine Zeilen; die Dienstleistungen kommen dann aus den Auftragspositionen.
        (await new UnavailableInvoiceFeedbackSource().GetServiceLinesAsync([id], None)).Should().BeEmpty();

        var rent = new UnavailableInvoiceRentSource();
        (await rent.ListOpenPeriodsAsync(id, null, InvoiceWorld.Today, None)).Should().BeEmpty();
        (await rent.ConfirmInvoicedAsync(id, [], None)).IsSuccess.Should().BeTrue();
        (await rent.HasOpenRentItemsAsync(id, None)).Should().BeNull();
    }

    [Fact]
    public void Kontoangaben_der_Bank_und_der_Firma_stehen_nicht_im_Text_des_Datensatzes()
    {
        var bank = new InvoiceBankProfile(Guid.NewGuid(), "Musterbank", "CH0000000000000000001", "CH0030000000000000002", "000123", 123456, null, null, "CHF", false);
        var company = new InvoiceCompanyProfile("Muster AG", "Weg", "1", "9999", "Ort", "CHE-000.000.000", "CH0030000000000000009", 12345, "9", false, string.Empty, false);

        bank.ToString().Should().NotContain("CH00").And.Contain("Musterbank");
        company.ToString().Should().NotContain("CH00");
    }

    [Fact]
    public void Kriterien_des_Auftrags_gelten_als_leer_wenn_nichts_gesetzt_ist()
    {
        new InvoiceOrderCriteria(null, null, null, " ", null, null, null).IsEmpty.Should().BeTrue();
        new InvoiceOrderCriteria(null, 12.5m, null, null, null, null, null).IsEmpty.Should().BeFalse();
    }

    [Fact]
    public void Registrierung_traegt_jeden_Port_mit_seiner_Ersatz_Umsetzung_ein_und_laesst_Adapter_stehen()
    {
        var services = new ServiceCollection();
        services.AddScoped<IInvoiceFinance, FakeFinance>();

        services.AddInvoices();

        Type Implementation<TPort>() => services.Single(descriptor => descriptor.ServiceType == typeof(TPort)).ImplementationType!;
        Implementation<IInvoiceOrderGateway>().Should().Be<UnavailableInvoiceOrderGateway>();
        Implementation<IInvoiceDossierDirectory>().Should().Be<UnavailableInvoiceDossierDirectory>();
        Implementation<IInvoiceCustomerDirectory>().Should().Be<UnavailableInvoiceCustomerDirectory>();
        Implementation<IInvoiceAddressBook>().Should().Be<UnavailableInvoiceAddressBook>();
        Implementation<IInvoiceItemCatalog>().Should().Be<UnavailableInvoiceItemCatalog>();
        Implementation<IInvoiceOrganisation>().Should().Be<UnavailableInvoiceOrganisation>();
        Implementation<IInvoiceTemplateSource>().Should().Be<UnavailableInvoiceTemplateSource>();
        Implementation<IInvoicePrintLayoutSource>().Should().Be<UnavailableInvoicePrintLayoutSource>();
        Implementation<IInvoiceMailTexts>().Should().Be<UnavailableInvoiceMailTexts>();
        Implementation<IInvoiceDocumentArchive>().Should().Be<UnavailableInvoiceDocumentArchive>();
        Implementation<IInvoiceFeedbackSource>().Should().Be<UnavailableInvoiceFeedbackSource>();
        Implementation<IInvoiceRentSource>().Should().Be<UnavailableInvoiceRentSource>();
        services.Should().Contain(descriptor => descriptor.ServiceType == typeof(IInvoiceDraftWriter));
        services.Should().Contain(descriptor => descriptor.ServiceType == typeof(IInvoiceFinalizer));
        services.Should().Contain(descriptor => descriptor.ServiceType == typeof(IInvoiceAccessGuard));

        // Ein bereits eingetragener Adapter bleibt (TryAdd).
        Implementation<IInvoiceFinance>().Should().Be<FakeFinance>();
    }
}
