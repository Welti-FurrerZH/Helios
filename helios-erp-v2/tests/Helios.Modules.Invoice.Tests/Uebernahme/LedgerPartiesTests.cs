using FluentAssertions;
using Helios.Modules.Invoice.Application.Common;
using Helios.Modules.Invoice.Application.Common.Ports;
using Helios.Modules.Invoice.Application.Ledger;
using Helios.Modules.Invoice.Domain.Invoices;
using Helios.Modules.Invoice.Tests.Ledger;
using Helios.Shared.Application.Business;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Pricing;
using NSubstitute;

namespace Helios.Modules.Invoice.Tests.Uebernahme;

/// <summary>
/// uebernahme/B2: «Projekt Belastung» und die Abacus-Nummern der Kopfzeile wie im Original
/// (<c>usp_INVO_SaveInvoice.sql:1150-1154</c>, <c>:1231-1259</c>, <c>:1284</c>, <c>:1286</c>). Ohne
/// Belastungs-Dossier gilt die Dossier-Nummer des Referenzauftrags des ersten Auftrags; CreatedBy ist der
/// Ersteller des Entwurfs, ModifiedBy der abschliessende Benutzer. Alle Nummern sind frei erfunden.
/// </summary>
public sealed class LedgerPartiesTests
{
    private static readonly Guid _creatorId = Guid.Parse("0193b000-0000-7000-8000-0000000000c1");
    private static readonly Guid _orderA = Guid.Parse("0193b000-0000-7000-8000-0000000000a1");
    private static readonly Guid _orderB = Guid.Parse("0193b000-0000-7000-8000-0000000000a2");
    private static readonly Guid _referenceOrder = Guid.Parse("0193b000-0000-7000-8000-0000000000a3");
    private static readonly Guid _referenceDossier = Guid.Parse("0193b000-0000-7000-8000-0000000000d1");
    private static readonly LedgerInterfaceOptions _options = new() { ClientNumber = 77 };

    private readonly IInvoiceRepository _invoices = Substitute.For<IInvoiceRepository>();
    private readonly IInvoiceOrderGateway _orders = Substitute.For<IInvoiceOrderGateway>();
    private readonly IInvoiceDossierDirectory _dossiers = Substitute.For<IInvoiceDossierDirectory>();
    private readonly IInvoiceOrganisation _organisation = Substitute.For<IInvoiceOrganisation>();

    public LedgerPartiesTests()
    {
        _orders.IsAvailable.Returns(true);
        _dossiers.IsAvailable.Returns(true);
        _organisation.IsAvailable.Returns(true);
        _orders.GetOrderHeadersAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>())
            .Returns(call => (IReadOnlyList<InvoicingOrderHeader>)[.. Headers().Where(header => call.Arg<IReadOnlyCollection<Guid>>().Contains(header.OrderId))]);
        _dossiers.GetManyAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>())
            .Returns((IReadOnlyList<InvoiceDossier>)[new InvoiceDossier(_referenceDossier, 51_234, "Referenz", Guid.NewGuid(), null, null, new BusinessResponsibles(null, null, null), false, null, false)]);
        _organisation.GetUserContactsAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>())
            .Returns((IReadOnlyList<InvoiceUserContact>)
            [
                new InvoiceUserContact(_creatorId, "Ersteller", string.Empty, string.Empty, string.Empty, false, 11),
                new InvoiceUserContact(LedgerTestData.FinalizerId, "Abschliesser", string.Empty, string.Empty, string.Empty, false, 22),
            ]);
    }

    [Fact]
    public void B2_Die_Momentaufnahme_fuehrt_Referenzauftrag_und_abschliessenden_Benutzer_bis_in_die_Kopfzeile()
    {
        var debtor = LedgerTestData.Debtor() with { ReferenceOrderDossierNumber = 51_234, FinalizerLedgerNumber = 34 };
        var invoice = LedgerTestData.Final(debtor: debtor);

        var record = InvoiceLedgerRecordFactory.Create(invoice, 3000).Value;
        var head = LedgerInterfaceRows.Build(record, _options).Value.Head;

        record.ReferenceOrderDossierNumber.Should().Be(51_234);
        record.FinalizerLedgerNumber.Should().Be(34);
        head.ProjektNrBelastung.Should().Be(51_234, "ohne Belastungs-Dossier gilt das Dossier des Referenzauftrags, nicht das eigene (1_500_001)");
        head.CreatedBy.Should().Be(12);
        head.ModifiedBy.Should().Be(34, "ModifiedBy ist der abschliessende Benutzer, nicht der Ersteller");
    }

    [Fact]
    public async Task B2_Der_Uebergabesatz_bildet_fehlende_Werte_aus_Journal_Auftraegen_und_Benutzern()
    {
        var debtor = LedgerTestData.Debtor() with { CreatorLedgerNumber = 99 };
        var invoice = LedgerTestData.Final(OrderLines(), debtor);
        Arrange(invoice, Created(invoice));
        var handler = new GetInvoiceLedgerRecordHandler(_invoices, InvoiceSettings.Default, User(), _orders, _dossiers, _organisation);

        var result = await handler.Handle(new GetInvoiceLedgerRecord(invoice.Id.Value), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value.ReferenceOrderDossierNumber.Should().Be(51_234, "erste Zeile mit Auftrag → Referenzauftrag → dessen Dossier");
        result.Value.CreatorLedgerNumber.Should().Be(11, "Ersteller des Entwurfs aus dem Journal, nicht der in älteren Momentaufnahmen abgelegte abschliessende Benutzer");
        result.Value.FinalizerLedgerNumber.Should().Be(22);
        var head = LedgerInterfaceRows.Build(result.Value, _options).Value.Head;
        head.ProjektNrBelastung.Should().Be(51_234);
        head.CreatedBy.Should().Be(11);
        head.ModifiedBy.Should().Be(22);
    }

    [Fact]
    public async Task B2_Ein_Belastungs_Dossier_geht_dem_Referenzauftrag_vor()
    {
        var invoice = LedgerTestData.Final(OrderLines(), LedgerTestData.Debtor(targetDossierNumber: 2_609_999));
        Arrange(invoice, Created(invoice));
        var handler = new GetInvoiceLedgerRecordHandler(_invoices, InvoiceSettings.Default, User(), _orders, _dossiers, _organisation);

        var record = (await handler.Handle(new GetInvoiceLedgerRecord(invoice.Id.Value), CancellationToken.None)).Value;

        LedgerInterfaceRows.Build(record, _options).Value.Head.ProjektNrBelastung.Should().Be(2_609_999);
    }

    [Fact]
    public async Task B2_Ohne_Ports_bleibt_es_bei_der_Momentaufnahme()
    {
        var invoice = LedgerTestData.Final(OrderLines());
        Arrange(invoice, Created(invoice));
        var handler = new GetInvoiceLedgerRecordHandler(_invoices, InvoiceSettings.Default, User());

        var record = (await handler.Handle(new GetInvoiceLedgerRecord(invoice.Id.Value), CancellationToken.None)).Value;

        record.ReferenceOrderDossierNumber.Should().BeNull();
        record.CreatorLedgerNumber.Should().Be(12);
        await _invoices.DidNotReceive().ListJournalAsync(Arg.Any<InvoiceDocumentId>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task B2_Ohne_Referenzauftrag_und_ohne_Journal_bleiben_die_Werte_leer()
    {
        var invoice = LedgerTestData.Final();

        var parties = await InvoiceLedgerParties.ResolveAsync(invoice, [], null, _orders, _dossiers, _organisation, CancellationToken.None);

        parties.ReferenceOrderDossierNumber.Should().BeNull("die Zeilen tragen keinen Auftrag");
        parties.CreatorLedgerNumber.Should().BeNull("ein Entwurf ohne Journal «angelegt» (z. B. übernommen) nennt keinen Ersteller");
        parties.FinalizerLedgerNumber.Should().Be(22, "der abschliessende Benutzer steht an der Rechnung");
    }

    [Fact]
    public void B2_ApplyTo_schreibt_die_Werte_in_die_Momentaufnahme_und_laesst_bekannte_stehen()
    {
        var debtor = LedgerTestData.Debtor() with { CustomerDepartmentNumber = 150 };

        var applied = new InvoiceLedgerParties(11, 22, 51_234, null).ApplyTo(debtor);

        applied.CreatorLedgerNumber.Should().Be(11);
        applied.FinalizerLedgerNumber.Should().Be(22);
        applied.ReferenceOrderDossierNumber.Should().Be(51_234);
        applied.CustomerDepartmentNumber.Should().Be(150);
        applied.CustomerNumber.Should().Be(debtor.CustomerNumber);
    }

    private static IReadOnlyList<InvoiceLineData> OrderLines() =>
    [
        LedgerTestData.Line(10, PriceLineKind.Other, 1m, 1m, 50m, "3400", fromOrder: false, name: "Pauschale"),
        LedgerTestData.Line(20, PriceLineKind.Service, 2m, 1m, 95m, "3400", orderId: _orderA),
        LedgerTestData.Line(30, PriceLineKind.Sales, 1m, 1m, 12.35m, "3200", orderId: _orderB),
    ];

    private static IEnumerable<InvoicingOrderHeader> Headers() =>
    [
        Header(_orderA, 15_000_001, Guid.NewGuid(), _referenceOrder),
        Header(_orderB, 15_000_002, Guid.NewGuid(), null),
        Header(_referenceOrder, 15_000_000, _referenceDossier, null),
    ];

    private static InvoicingOrderHeader Header(Guid id, int number, Guid dossierId, Guid? sourceOrderId) =>
        new(id, number, dossierId, null, sourceOrderId, null, string.Empty, 0, 1, null, null, 1m, 0m, 0m, 0m, 0m, false, 0m, 0m, false);

    private static InvoiceJournalEntry Created(InvoiceDocument invoice) =>
        invoice.AddJournal(InvoiceJournalKind.Created, LedgerTestData.FinalizedAt.AddDays(-2), _creatorId, "Rechnung angelegt.");

    private void Arrange(InvoiceDocument invoice, params InvoiceJournalEntry[] journal)
    {
        _invoices.ListWithLinesAsync(Arg.Any<IReadOnlyCollection<InvoiceDocumentId>>(), Arg.Any<CancellationToken>()).Returns([invoice]);
        _invoices.ListJournalAsync(invoice.Id, Arg.Any<CancellationToken>()).Returns((IReadOnlyList<InvoiceJournalEntry>)journal);
    }

    private static ICurrentUser User()
    {
        var user = Substitute.For<ICurrentUser>();
        user.IsAuthenticated.Returns(true);
        return user;
    }
}
