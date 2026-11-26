using FluentAssertions;
using FluentResults;
using Helios.Modules.Invoice.Application.Common;
using Helios.Modules.Invoice.Application.Ledger;
using Helios.Modules.Invoice.Domain.Invoices;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Models;
using Helios.Shared.Domain.Abstractions;
using NSubstitute;

namespace Helios.Modules.Invoice.Tests.Ledger;

/// <summary>
/// Abfragen und Befehle der Übergabe an die Buchhaltung (Paket R8; Entwurf Rechnung 4.13 Punkt 3,
/// 8.4): Rechte, Zustände und Wiederholbarkeit.
/// </summary>
public sealed class LedgerRequestsTests
{
    private static readonly DateTimeOffset _now = new(2026, 11, 26, 8, 0, 0, TimeSpan.Zero);

    private readonly IInvoiceRepository _invoices = Substitute.For<IInvoiceRepository>();
    private readonly IInvoiceReadStore _store = Substitute.For<IInvoiceReadStore>();
    private readonly IDateTimeProvider _clock = Substitute.For<IDateTimeProvider>();

    public LedgerRequestsTests() => _clock.UtcNow.Returns(_now);

    // ----- Liste -----

    [Fact]
    public async Task Die_Liste_der_Uebergabesaetze_verlangt_den_Administrator()
    {
        var handler = new ListLedgerExportsHandler(_store, User(isAdministrator: false));

        var result = await handler.Handle(new ListLedgerExports(null, 1, 50), CancellationToken.None);

        result.IsFailed.Should().BeTrue();
        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        await _store.DidNotReceiveWithAnyArgs().ListLedgerExportsAsync(default, default, default, default);
    }

    [Fact]
    public async Task Die_Liste_liefert_die_Saetze_des_gewaehlten_Zustands_seitenweise()
    {
        var row = new LedgerExportRow(
            Guid.NewGuid(), 1_256_965, InvoiceKind.Invoice, new DateOnly(2026, 11, 20), LedgerTestData.CurrencyId, 687.05m, 687.05m,
            LedgerExportState.Failed, _now.AddDays(-1), null, 2, "Zwischendatenbank nicht erreichbar", string.Empty);
        _store.ListLedgerExportsAsync(LedgerExportState.Failed, 2, 25, Arg.Any<CancellationToken>())
            .Returns(PagedResult<LedgerExportRow>.Create([row], 2, 25, 26));
        var handler = new ListLedgerExportsHandler(_store, User(isAdministrator: true));

        var result = await handler.Handle(new ListLedgerExports(LedgerExportState.Failed, 2, 25), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value.TotalCount.Should().Be(26);
        result.Value.Page.Should().Be(2);
        var item = result.Value.Items.Should().ContainSingle().Subject;
        item.InvoiceId.Should().Be(row.InvoiceId);
        item.Number.Should().Be(1_256_965);
        item.State.Should().Be(LedgerExportState.Failed);
        item.Attempts.Should().Be(2);
        item.LastError.Should().Be("Zwischendatenbank nicht erreichbar");
    }

    [Theory]
    [InlineData(0, 50)]
    [InlineData(1, 0)]
    [InlineData(1, 201)]
    public void Seite_und_Seitengroesse_der_Liste_sind_begrenzt(int page, int pageSize)
    {
        new ListLedgerExportsValidator().Validate(new ListLedgerExports(null, page, pageSize)).IsValid.Should().BeFalse();
    }

    [Fact]
    public void Ein_unbekannter_Zustand_ist_ungueltig()
    {
        var validator = new ListLedgerExportsValidator();

        validator.Validate(new ListLedgerExports((LedgerExportState)5, 1, 50)).IsValid.Should().BeFalse();
        validator.Validate(new ListLedgerExports(LedgerExportState.Pending, 1, 200)).IsValid.Should().BeTrue();
    }

    // ----- Übergabesatz -----

    [Fact]
    public async Task Der_Uebergabesatz_verlangt_eine_Anmeldung()
    {
        var handler = new GetInvoiceLedgerRecordHandler(_invoices, InvoiceSettings.Default, User(isAuthenticated: false));

        var result = await handler.Handle(new GetInvoiceLedgerRecord(Guid.NewGuid()), CancellationToken.None);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<UnauthorizedError>();
    }

    [Fact]
    public async Task Der_Uebergabesatz_einer_unbekannten_Rechnung_ist_nicht_gefunden()
    {
        _invoices.ListWithLinesAsync(Arg.Any<IReadOnlyCollection<InvoiceDocumentId>>(), Arg.Any<CancellationToken>())
            .Returns(Array.Empty<InvoiceDocument>());
        var handler = new GetInvoiceLedgerRecordHandler(_invoices, InvoiceSettings.Default, User());

        var result = await handler.Handle(new GetInvoiceLedgerRecord(Guid.NewGuid()), CancellationToken.None);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
    }

    [Fact]
    public async Task Der_Uebergabesatz_kommt_aus_der_Rechnung_mit_der_Kontogrenze_der_Einstellungen()
    {
        var invoice = LedgerTestData.Final();
        _invoices.ListWithLinesAsync(
                Arg.Is<IReadOnlyCollection<InvoiceDocumentId>>(ids => ids.Count == 1 && ids.Contains(invoice.Id)),
                Arg.Any<CancellationToken>())
            .Returns([invoice]);
        var settings = InvoiceSettings.Default with { ProfitAccountFrom = 3300 };
        var handler = new GetInvoiceLedgerRecordHandler(_invoices, settings, User());

        var result = await handler.Handle(new GetInvoiceLedgerRecord(invoice.Id.Value), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value.Number.Should().Be(LedgerTestData.Number);
        result.Value.Lines[0].CostCenter.Should().Be(150_003, "Konto 3400 liegt über der eingestellten Grenze 3300");
        result.Value.Lines[1].CostCenter.Should().Be(0, "Konto 3200 liegt unter der eingestellten Grenze 3300");
    }

    // ----- Bestätigen, Fehler melden, erneut einstellen -----

    [Fact]
    public async Task Bestaetigen_setzt_den_Zustand_und_ist_wiederholbar()
    {
        var invoice = Tracked(LedgerTestData.Final());
        var handler = new ConfirmLedgerExportHandler(_invoices, _clock, User());

        var first = await handler.Handle(new ConfirmLedgerExport(invoice.Id.Value, "77/1256965"), CancellationToken.None);
        var second = await handler.Handle(new ConfirmLedgerExport(invoice.Id.Value, "anderer Wert"), CancellationToken.None);

        first.IsSuccess.Should().BeTrue();
        second.IsSuccess.Should().BeTrue("ein bestätigter Satz bleibt, wie er ist");
        invoice.LedgerExportState.Should().Be(LedgerExportState.Exported);
        invoice.LedgerExportedAt.Should().Be(_now);
        invoice.LedgerExport!.ExternalReference.Should().Be("77/1256965");
    }

    [Fact]
    public async Task Ein_gemeldeter_Fehler_zaehlt_die_Versuche_und_bleibt_wiederholbar()
    {
        var invoice = Tracked(LedgerTestData.Final());
        var handler = new FailLedgerExportHandler(_invoices, _clock, User());

        await handler.Handle(new FailLedgerExport(invoice.Id.Value, "Zeitüberschreitung"), CancellationToken.None);
        var second = await handler.Handle(new FailLedgerExport(invoice.Id.Value, "Zwischendatenbank nicht erreichbar"), CancellationToken.None);

        second.IsSuccess.Should().BeTrue();
        invoice.LedgerExportState.Should().Be(LedgerExportState.Failed);
        invoice.LedgerExport!.Attempts.Should().Be(2);
        invoice.LedgerExport.LastError.Should().Be("Zwischendatenbank nicht erreichbar");
    }

    [Fact]
    public async Task Nach_einem_Fehler_laesst_sich_die_Uebergabe_bestaetigen()
    {
        var invoice = Tracked(LedgerTestData.Final());
        await new FailLedgerExportHandler(_invoices, _clock, User()).Handle(new FailLedgerExport(invoice.Id.Value, "Zeitüberschreitung"), CancellationToken.None);

        var result = await new ConfirmLedgerExportHandler(_invoices, _clock, User()).Handle(new ConfirmLedgerExport(invoice.Id.Value, "4711"), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        invoice.LedgerExportState.Should().Be(LedgerExportState.Exported);
        invoice.LedgerExport!.LastError.Should().BeEmpty();
    }

    [Fact]
    public async Task Ein_bestaetigter_Satz_nimmt_keinen_Fehler_mehr_an()
    {
        var invoice = Tracked(LedgerTestData.Final());
        await new ConfirmLedgerExportHandler(_invoices, _clock, User()).Handle(new ConfirmLedgerExport(invoice.Id.Value, "4711"), CancellationToken.None);

        var result = await new FailLedgerExportHandler(_invoices, _clock, User()).Handle(new FailLedgerExport(invoice.Id.Value, "zu spät"), CancellationToken.None);

        RuleOf(result).Should().Be(InvoiceRules.LedgerAlreadyExported);
        invoice.LedgerExportState.Should().Be(LedgerExportState.Exported);
    }

    [Fact]
    public async Task Ohne_Uebergabesatz_gibt_es_nichts_zu_bestaetigen()
    {
        var invoice = Tracked(LedgerTestData.Final(queueLedgerExport: false));

        var result = await new ConfirmLedgerExportHandler(_invoices, _clock, User()).Handle(new ConfirmLedgerExport(invoice.Id.Value, "4711"), CancellationToken.None);

        invoice.LedgerExportState.Should().Be(LedgerExportState.NotRequired);
        RuleOf(result).Should().Be(InvoiceRules.LedgerNotQueued);
    }

    [Fact]
    public async Task Bestaetigen_und_Fehler_melden_verlangen_eine_Anmeldung_und_eine_vorhandene_Rechnung()
    {
        var id = Guid.NewGuid();

        var anonymous = await new ConfirmLedgerExportHandler(_invoices, _clock, User(isAuthenticated: false)).Handle(new ConfirmLedgerExport(id, "x"), CancellationToken.None);
        var missing = await new FailLedgerExportHandler(_invoices, _clock, User()).Handle(new FailLedgerExport(id, "x"), CancellationToken.None);

        anonymous.Errors.Should().ContainSingle().Which.Should().BeOfType<UnauthorizedError>();
        missing.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
    }

    [Fact]
    public async Task Erneut_einstellen_darf_nur_der_Administrator()
    {
        var invoice = Tracked(LedgerTestData.Final());
        await new ConfirmLedgerExportHandler(_invoices, _clock, User()).Handle(new ConfirmLedgerExport(invoice.Id.Value, "4711"), CancellationToken.None);

        var forbidden = await new RequeueLedgerExportHandler(_invoices, _clock, User(isAdministrator: false)).Handle(new RequeueLedgerExport(invoice.Id.Value), CancellationToken.None);
        var allowed = await new RequeueLedgerExportHandler(_invoices, _clock, User(isAdministrator: true)).Handle(new RequeueLedgerExport(invoice.Id.Value), CancellationToken.None);

        forbidden.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        allowed.IsSuccess.Should().BeTrue();
        invoice.LedgerExportState.Should().Be(LedgerExportState.Pending);
        invoice.LedgerExportedAt.Should().BeNull();
        invoice.LedgerExport!.ExternalReference.Should().BeEmpty();
    }

    [Fact]
    public async Task Eine_uebernommene_Rechnung_laesst_sich_nicht_einstellen()
    {
        var invoice = Tracked(LedgerTestData.Legacy());

        var result = await new RequeueLedgerExportHandler(_invoices, _clock, User(isAdministrator: true)).Handle(new RequeueLedgerExport(invoice.Id.Value), CancellationToken.None);

        RuleOf(result).Should().Be(InvoiceRules.LedgerNotQueued);
        invoice.LedgerExportState.Should().Be(LedgerExportState.LegacyAssumed);
    }

    [Fact]
    public void Die_Kennung_der_Bestaetigung_ist_auf_die_Spalte_begrenzt()
    {
        var validator = new ConfirmLedgerExportValidator();

        validator.Validate(new ConfirmLedgerExport(Guid.NewGuid(), new string('x', 101))).IsValid.Should().BeFalse();
        validator.Validate(new ConfirmLedgerExport(Guid.Empty, "x")).IsValid.Should().BeFalse();
        validator.Validate(new ConfirmLedgerExport(Guid.NewGuid(), new string('x', 100))).IsValid.Should().BeTrue();
    }

    // ----- Aufbau -----

    private InvoiceDocument Tracked(InvoiceDocument invoice)
    {
        _invoices.GetByIdAsync(invoice.Id, Arg.Any<CancellationToken>()).Returns(invoice);
        return invoice;
    }

    private static ICurrentUser User(bool isAuthenticated = true, bool isAdministrator = false)
    {
        var user = Substitute.For<ICurrentUser>();
        user.IsAuthenticated.Returns(isAuthenticated);
        user.HasPermission(InvoicePermissions.Administrator).Returns(isAuthenticated && isAdministrator);
        return user;
    }

    private static string? RuleOf(Result result)
    {
        result.IsFailed.Should().BeTrue();
        return result.Errors[0].Metadata.TryGetValue(BusinessRuleError.RuleMetadataKey, out var rule) ? rule as string : null;
    }
}
