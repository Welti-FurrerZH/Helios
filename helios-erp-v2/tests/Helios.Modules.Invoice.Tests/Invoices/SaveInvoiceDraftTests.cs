using FluentAssertions;
using FluentResults;
using Helios.Modules.Invoice.Application.Common;
using Helios.Modules.Invoice.Application.Invoices;
using Helios.Modules.Invoice.Domain.Invoices;
using Helios.Shared.Application.Business;
using Helios.Shared.Application.Errors;

namespace Helios.Modules.Invoice.Tests.Invoices;

/// <summary>«Speichern» (Entwurf 5.4; R-70 bis R-73): Prüfungen, Reihenfolge nach Vertrag S-1, Wirkung auf den Auftrag.</summary>
public sealed class SaveInvoiceDraftTests
{
    private static readonly CancellationToken None = CancellationToken.None;
    private readonly InvoiceWorld _world = new();

    private Task<Result<InvoiceSavedDto>> SaveAsync(Guid? id, uint? version, InvoiceHeaderInput header, params InvoiceLineInput[] lines) =>
        _world.Writer.SaveAsync(new InvoiceDraftRequest(id, version, header, lines, []), None);

    private static string Rule(IResultBase result) => (string)result.Errors[0].Metadata[BusinessRuleError.RuleMetadataKey];

    [Fact]
    public async Task Neuer_Entwurf_hat_Status_35_keine_Nummer_und_vom_Server_gerechnete_Betraege()
    {
        var saved = await _world.SaveAsync(null, _world.ManualLine(_world.SalesItemId, 2m, 10m));

        var invoice = _world.Repository.Stored[InvoiceDocumentId.From(saved.Id)];
        invoice.Status.Should().Be(InvoiceStatus.Draft);
        invoice.Number.Should().BeNull("Entwürfe haben keine Nummer (R-60)");
        invoice.InvoiceDate.Should().Be(InvoiceWorld.Today);
        invoice.Language.Should().Be("de");
        invoice.NetAmount.Should().Be(20m);
        invoice.GrossAmount.Should().Be(21.60m);
        invoice.Lines.Should().ContainSingle().Which.LedgerAccountNumber.Should().Be("3400");
        invoice.VatTotals.Should().ContainSingle().Which.VatAmount.Should().Be(1.62m);
        invoice.Journal.Should().ContainSingle(entry => entry.Kind == InvoiceJournalKind.Created);
        _world.Numbers.Committed.Should().Be(1256964);
        _world.Transaction.Commits.Should().Be(1);

        // Ohne Auftragsposition kein Aufruf an den Auftrag.
        _world.Orders.WriteCalls.Should().Be(0);
    }

    [Fact]
    public async Task Auftragspositionen_werden_besetzt_und_entfallene_freigegeben()
    {
        var first = Guid.NewGuid();
        var second = Guid.NewGuid();
        var saved = await _world.SaveAsync(
            null,
            _world.OrderLine(first, _world.SalesItemId, 1m, 10m),
            _world.OrderLine(second, _world.SalesItemId, 1m, 10m));

        _world.Orders.SyncCalls.Should().ContainSingle();
        _world.Orders.SyncCalls[0].InvoiceId.Should().Be(saved.Id, "die Id der Rechnung entsteht vor dem Aufruf des Auftrags (5.4)");
        _world.Orders.SyncCalls[0].Reserve.Should().BeEquivalentTo([first, second]);
        _world.Orders.SyncCalls[0].Release.Should().BeEmpty();
        _world.Orders.SyncCalls[0].Status.Should().Be(InvoiceStatus.Draft);

        // Zweites Speichern ohne die zweite Position: Sie fällt zurück, die erste bleibt besetzt.
        var again = await SaveAsync(saved.Id, 0, _world.Header(), _world.OrderLine(first, _world.SalesItemId, 1m, 10m));

        again.IsSuccess.Should().BeTrue();
        _world.Orders.SyncCalls.Should().HaveCount(2);
        _world.Orders.SyncCalls[1].Reserve.Should().BeEquivalentTo([first]);
        _world.Orders.SyncCalls[1].Release.Should().BeEquivalentTo([second]);
        _world.Repository.Stored[InvoiceDocumentId.From(saved.Id)].Lines.Should().ContainSingle();
    }

    [Fact]
    public async Task Lehnt_der_Auftrag_ab_ist_nichts_gespeichert()
    {
        _world.Orders.SyncResult = Result.Fail(new BusinessRuleError("Die Position hängt bereits an einer anderen Rechnung."));

        var result = await SaveAsync(null, null, _world.Header(), _world.OrderLine(Guid.NewGuid(), _world.SalesItemId, 1m, 10m));

        result.IsFailed.Should().BeTrue();
        _world.Repository.Stored.Should().BeEmpty("vor dem fremden Schreibaufruf liegt keine eigene Änderung offen (Vertrag S-1)");
        _world.Transaction.Commits.Should().Be(0);
    }

    [Fact]
    public async Task F10_Eine_definitive_Rechnung_laesst_sich_auf_dem_Server_nicht_mehr_speichern()
    {
        var invoice = await _world.SaveAndFinalizeAsync(null, _world.ManualLine(_world.SalesItemId, 2m, 10m));
        var gross = invoice.GrossAmount;

        var result = await SaveAsync(invoice.Id.Value, invoice.Version, _world.Header(), _world.ManualLine(_world.SalesItemId, 99m, 10m));

        result.IsFailed.Should().BeTrue();
        Rule(result).Should().Be(InvoiceRuleNames.NotEditable);
        result.Errors[0].Message.Should().Contain("Gutschrift");
        invoice.GrossAmount.Should().Be(gross);
        invoice.Status.Should().Be(InvoiceStatus.Final);
        invoice.Lines.Single().Quantity.Should().Be(2m);
    }

    [Fact]
    public async Task Versionsmarke_ist_bei_einem_bestehenden_Entwurf_Pflicht()
    {
        var saved = await _world.SaveAsync(null, _world.ManualLine(_world.SalesItemId, 1m, 10m));

        var wrong = await SaveAsync(saved.Id, 5, _world.Header());
        var missing = await SaveAsync(saved.Id, null, _world.Header());
        var unknown = await SaveAsync(Guid.NewGuid(), 0, _world.Header());

        wrong.Errors[0].Should().BeOfType<ConflictError>();
        missing.Errors[0].Should().BeOfType<ConflictError>();
        unknown.Errors[0].Should().BeOfType<NotFoundError>();
    }

    [Fact]
    public async Task Pflichtfelder_und_Dossier_werden_mit_den_Meldungen_des_Originals_geprueft()
    {
        (await SaveAsync(null, null, _world.Header() with { DossierId = null })).Errors[0].Message.Should().Be("Kein gültiges oder aktives Gutschrifts-Dossier!");
        Rule(await SaveAsync(null, null, _world.Header() with { CustomerId = null })).Should().Be("invoice.invoice.required.customer");
        Rule(await SaveAsync(null, null, _world.Header() with { ResponsibleUserId = null })).Should().Be("invoice.invoice.required.responsible_user");
        Rule(await SaveAsync(null, null, _world.Header() with { PaymentTermNumber = 0 })).Should().Be("invoice.invoice.required.payment_term");
        Rule(await SaveAsync(null, null, _world.Header() with { CurrencyId = null })).Should().Be("invoice.invoice.required.currency");
        Rule(await SaveAsync(null, null, _world.Header() with { BankId = null })).Should().Be("invoice.invoice.required.bank");
        Rule(await SaveAsync(null, null, _world.Header() with { VatCodeId = null })).Should().Be("invoice.invoice.required.vat_code");

        _world.Dossiers.Items[0] = _world.Dossiers.Items[0] with { IsLocked = true };
        var locked = await SaveAsync(null, null, _world.Header());
        locked.Errors[0].Message.Should().StartWith("Kein gültiges oder aktives Gutschrifts-Dossier!");
        Rule(locked).Should().Be(InvoiceRuleNames.DossierInvalid);
        _world.Repository.Stored.Should().BeEmpty();
    }

    [Fact]
    public async Task Interner_Kunde_verlangt_ein_gueltiges_Belastungs_Dossier_sonst_bleibt_es_leer()
    {
        var target = Guid.NewGuid();
        _world.Dossiers.Items.Add(new(target, 2609999, "Intern", _world.DepartmentId, null, null, new BusinessResponsibles(null, null, null), false, null, false));

        // Kein interner Kunde: Ein mitgegebenes Belastungs-Dossier wird nicht gespeichert (R-72).
        var external = await SaveAsync(null, null, _world.Header() with { TargetDossierId = target });
        _world.Repository.Stored[InvoiceDocumentId.From(external.Value.Id)].TargetDossierId.Should().BeNull();

        _world.Customers.Items[0] = _world.Customer(accountProposal: 30);
        var missing = await SaveAsync(null, null, _world.Header());
        var invalid = await SaveAsync(null, null, _world.Header() with { TargetDossierId = Guid.NewGuid() });
        var valid = await SaveAsync(null, null, _world.Header() with { TargetDossierId = target });

        Rule(missing).Should().Be(InvoiceRuleNames.TargetDossierRequired);
        invalid.Errors[0].Message.Should().StartWith("Kein gültiges oder aktives Belastungs-Dossier!");
        valid.IsSuccess.Should().BeTrue();
        _world.Repository.Stored[InvoiceDocumentId.From(valid.Value.Id)].TargetDossierId.Should().Be(target);
    }

    [Fact]
    public async Task Gesperrter_Kunde_fehlendes_Recht_unbekannter_Artikel_und_fremde_Bank_werden_abgelehnt()
    {
        var unknownItem = await SaveAsync(null, null, _world.Header(), _world.ManualLine(Guid.NewGuid(), 1m, 10m));
        Rule(unknownItem).Should().Be(InvoiceRuleNames.ItemUnknown);

        _world.Finance.Banks[_world.BankId] = _world.Finance.Banks[_world.BankId] with { CurrencyId = _world.EurId };
        Rule(await SaveAsync(null, null, _world.Header())).Should().Be(InvoiceRuleNames.BankInvalid);
        _world.Finance.Banks[_world.BankId] = _world.Finance.Banks[_world.BankId] with { CurrencyId = null };

        _world.Customers.Items[0] = _world.Customer(isBlocked: true);
        Rule(await SaveAsync(null, null, _world.Header())).Should().Be(InvoiceRuleNames.CustomerBlocked);

        _world.User.Granted.Remove(InvoicePermissions.Edit);
        (await SaveAsync(null, null, _world.Header())).Errors[0].Should().BeOfType<ForbiddenError>();
        _world.Repository.Stored.Should().BeEmpty();
    }

    [Fact]
    public async Task Ohne_angeschlossene_Finanzen_oder_ohne_Dossier_wird_das_Speichern_abgelehnt()
    {
        _world.Finance.IsAvailable = false;
        _world.Finance.Banks.Clear();
        var withoutFinance = await SaveAsync(null, null, _world.Header());

        Rule(withoutFinance).Should().Be("integration.invoice_finance.unavailable");
        _world.Repository.Stored.Should().BeEmpty();
    }

    [Fact]
    public async Task F17_Entwurf_ohne_gueltigen_Satz_ist_speicherbar_aber_nicht_abschliessbar()
    {
        var oldDate = new DateOnly(2019, 1, 15);
        _world.Finance.RatesOnDate[(_world.VatId, oldDate)] = null;

        var saved = await _world.SaveAsync(null, _world.ManualLine(_world.SalesItemId, 1m, 100m) with { ServiceDate = oldDate });
        var finalized = await _world.Finalizer.FinalizeAsync(saved.Id, 0, None);

        _world.Repository.Stored[InvoiceDocumentId.From(saved.Id)].Lines.Single().VatRatePercent.Should().BeNull();
        finalized.IsFailed.Should().BeTrue();
        Rule(finalized).Should().Be(InvoiceRuleNames.LineWithoutVatRate);
        _world.Numbers.Committed.Should().Be(1256964);
    }

    [Fact]
    public async Task Valutadatum_aendert_nur_wer_das_Kennzeichen_traegt()
    {
        var saved = await _world.SaveAsync(null, _world.ManualLine(_world.SalesItemId, 1m, 10m));
        var changed = _world.Header() with { ValueDate = InvoiceWorld.Today.AddDays(-10) };

        var denied = await SaveAsync(saved.Id, 0, changed);
        _world.Organisation.CurrentUser = _world.Organisation.CurrentUser with { CanEditInvoiceValueDate = true };
        var allowed = await SaveAsync(saved.Id, 0, changed);

        Rule(denied).Should().Be(InvoiceRuleNames.ValueDateLocked);
        allowed.IsSuccess.Should().BeTrue();
    }

    [Fact]
    public async Task Akonto_Abzuege_werden_je_gewaehlte_Akontorechnung_gespeichert()
    {
        var advanceInvoice = Guid.NewGuid();
        _world.ReadStore.Advances.Add(new AdvanceInvoiceRow(advanceInvoice, 1256001, InvoiceWorld.Today.AddDays(-20), _world.ChfId, 500m, 500m, 0m, 0m));

        var saved = await _world.Writer.SaveAsync(
            new InvoiceDraftRequest(null, null, _world.Header(), [_world.ManualLine(_world.SalesItemId, 1m, 1000m)], [new InvoiceAdvanceInput(advanceInvoice, 500m)]),
            None);

        var invoice = _world.Repository.Stored[InvoiceDocumentId.From(saved.Value.Id)];
        invoice.AdvanceAmount.Should().Be(500m);
        invoice.AdvanceDeductions.Should().ContainSingle().Which.Amount.Should().Be(500m);
        invoice.PayableAmount.Should().Be(invoice.GrossAmount - 500m);
    }

    [Fact]
    public async Task Befehl_reicht_an_den_Speicherdienst_weiter()
    {
        var result = await new SaveInvoiceDraftHandler(_world.Writer).Handle(
            new SaveInvoiceDraft(null, null, _world.Header(), [_world.ManualLine(_world.SalesItemId, 1m, 10m)], []),
            None);

        result.IsSuccess.Should().BeTrue();
        _world.Repository.Added.Should().ContainSingle();
    }

    [Fact]
    public async Task Fremder_Bereich_wird_auf_dem_Server_abgelehnt_ausser_fuer_Administratoren()
    {
        // 3.8: Im Original war der Bereich nur im Client gesperrt.
        var foreign = _world.Header() with { DepartmentId = _world.OtherDepartmentId };

        var denied = await SaveAsync(null, null, foreign, _world.ManualLine(_world.SalesItemId, 1m, 10m));
        Rule(denied).Should().Be(InvoiceRuleNames.OtherDepartment);
        _world.Repository.Stored.Should().BeEmpty();

        _world.User.Granted.Add(InvoicePermissions.Administrator);
        var allowed = await SaveAsync(null, null, foreign, _world.ManualLine(_world.SalesItemId, 1m, 10m));
        allowed.IsSuccess.Should().BeTrue(string.Join("; ", allowed.Errors.Select(error => error.Message)));
    }

    [Fact]
    public async Task Serienrechnung_entsteht_mit_vorgegebener_Id_und_traegt_den_Lauf()
    {
        var id = Guid.NewGuid();
        var run = Guid.NewGuid();

        var saved = await _world.Writer.SaveAsync(
            new InvoiceDraftRequest(id, null, _world.Header(), [_world.ManualLine(_world.SalesItemId, 1m, 10m)], []) { SeriesRunId = run },
            None);

        saved.Value.Id.Should().Be(id);
        var invoice = _world.Repository.Stored[InvoiceDocumentId.From(id)];
        invoice.IsSeries.Should().BeTrue();
        invoice.SeriesRunId.Should().Be(run);
    }
}
