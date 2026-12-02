using FluentAssertions;
using Helios.Modules.Warehouse.Domain.Rental;
using Helios.Shared.Domain.Exceptions;

namespace Helios.Modules.Warehouse.Tests.Rental.Domain;

/// <summary>Läufe des Mietverlaufs und Transfers (Entwurf Mietkonto 3.4, 3.5, 4.11, 4.12).</summary>
public sealed class RentHistoryAndTransferTests
{
    private static readonly DateOnly RunDay = new(2026, 3, 6);

    private static RentHistoryEntryData Entry(long key, RentHistoryEntryKind kind = RentHistoryEntryKind.Balance, decimal quantity = 10m, decimal returned = 4m, decimal balance = 6m, decimal price = 2.5m) =>
        new(
            key,
            kind,
            RentAccountLineId.New(),
            kind == RentHistoryEntryKind.Sale ? RentJournalEntryId.New() : null,
            RentSamples.OrderId,
            4711,
            RentSamples.DossierId,
            20_260_001,
            RentSamples.CustomerId,
            RentSamples.ItemId,
            "Gerüst",
            quantity,
            returned,
            balance,
            price,
            new DateOnly(2026, 3, 1),
            null,
            RentSamples.DepartmentId,
            null);

    [Fact]
    public void Ein_Lauf_beginnt_um_Mitternacht_Schweizer_Zeit_und_zaehlt_seine_Eintraege()
    {
        var run = RentHistoryRun.Start(RunDay);

        run.Add(Entry(1));
        run.Add(Entry(2));

        run.StartedAt.Should().Be(new DateTimeOffset(2026, 3, 5, 23, 0, 0, TimeSpan.Zero));
        run.EntryCount.Should().Be(2);
        run.Entries.Select(entry => entry.RunId).Should().OnlyContain(id => id == run.Id);
        run.IsFinished.Should().BeFalse();
    }

    [Fact]
    public void F12_Der_Betrag_rechnet_Bestand_mit_dem_Saldo_und_Verkauf_mit_der_Menge_der_Zeile()
    {
        var run = RentHistoryRun.Start(RunDay);

        var balance = run.Add(Entry(1, RentHistoryEntryKind.Balance, quantity: 10m, returned: 4m, balance: 6m, price: 2.5m));
        var sale = run.Add(Entry(2, RentHistoryEntryKind.Sale, quantity: 3.5m, returned: 10m, balance: 0m, price: 12.35m));

        balance.Amount.Should().Be(15m);
        sale.Amount.Should().Be(43.23m, "3.5 × 12.35 = 43.225, kaufmännisch gerundet; nicht Saldo 0 × Preis");
        sale.JournalEntryId.Should().NotBeNull();
        balance.JournalEntryId.Should().BeNull();
    }

    [Fact]
    public void Der_Preis_hat_zwei_Stellen_wie_der_Auftrag_und_der_Betrag_rechnet_mit_ihm()
    {
        var run = RentHistoryRun.Start(RunDay);

        var entry = run.Add(Entry(1, RentHistoryEntryKind.Sale, quantity: 3m, returned: 3m, balance: 0m, price: 12.345m));

        entry.UnitPrice.Should().Be(12.35m, "die Spalte hat zwei Stellen (numeric(18,2)) wie der Preis der Auftragsposition");
        entry.Amount.Should().Be(37.05m, "3 × 12.35; der Betrag passt zum gespeicherten Preis");
    }

    [Fact]
    public void Ein_Eintrag_verlangt_den_Bereich()
    {
        var run = RentHistoryRun.Start(RunDay);

        var withoutDepartment = () => run.Add(Entry(1) with { DepartmentId = Guid.Empty });

        withoutDepartment.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be(RentalRules.RequiredPrefix + "department");
        run.EntryCount.Should().Be(0);
    }

    [Fact]
    public void Ein_Schluessel_ist_je_Lauf_einmalig_und_ein_beendeter_Lauf_nimmt_nichts_mehr_auf()
    {
        var run = RentHistoryRun.Start(RunDay);
        run.Add(Entry(7));

        var twice = () => run.Add(Entry(7));
        var zero = () => run.Add(Entry(0));
        twice.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be(RentalRules.HistoryKeyDuplicate);
        zero.Should().Throw<ArgumentOutOfRangeException>();

        run.Complete(RentSamples.Now);
        var late = () => run.Add(Entry(8));

        run.IsFinished.Should().BeTrue();
        run.CompletedAt.Should().Be(RentSamples.Now);
        late.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be(RentalRules.HistoryRunFinished);
        run.EntryCount.Should().Be(1);
    }

    [Fact]
    public void Ein_fehlgeschlagener_Lauf_ist_beendet()
    {
        var run = RentHistoryRun.Start(RunDay);

        run.Fail(RentSamples.Now);

        run.Failed.Should().BeTrue();
        run.IsFinished.Should().BeTrue();
    }

    [Fact]
    public void R54_MarkExported_markiert_nur_die_genannten_Schluessel_und_nur_einmal()
    {
        var run = RentHistoryRun.Start(RunDay);
        run.Add(Entry(1));
        run.Add(Entry(2));
        run.Add(Entry(3));
        run.Complete(RentSamples.Now);
        var revision = run.Revision;

        var first = run.MarkExported([1, 3, 99], "Abacus 2026-03-06", RentSamples.Now.AddHours(1));
        var again = run.MarkExported([1], "Abacus 2026-03-07", RentSamples.Now.AddHours(2));
        var withoutReference = () => run.MarkExported([2], "  ", RentSamples.Now);

        first.Should().Be(2);
        again.Should().Be(0);
        run.Revision.Should().Be(revision + 1);
        run.Entries.Single(entry => entry.ExportKey == 1).ExportReference.Should().Be("Abacus 2026-03-06");
        run.Entries.Single(entry => entry.ExportKey == 2).ExportedAt.Should().BeNull();
        withoutReference.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be(RentalRules.RequiredPrefix + "export_reference");
    }

    private static readonly Guid SourceDossier = Guid.Parse("6d000000-0000-4000-8000-0000000000a1");

    private static readonly Guid TargetDossier = Guid.Parse("6d000000-0000-4000-8000-0000000000a2");

    private static RentTransferStepPlan Step(Guid sourceOrder, params RentAccountLineId[] lines) =>
        new(sourceOrder, Guid.NewGuid(), lines, [Guid.NewGuid()], null);

    [Fact]
    public void R60_Transfer_verlangt_verschiedene_Dossiers_und_offene_Positionen()
    {
        var same = () => RentTransfer.Plan(SourceDossier, SourceDossier, [Step(Guid.NewGuid(), RentAccountLineId.New())]);
        var nothing = () => RentTransfer.Plan(SourceDossier, TargetDossier, [Step(Guid.NewGuid())]);
        var order = Guid.NewGuid();
        var doubled = () => RentTransfer.Plan(SourceDossier, TargetDossier, [Step(order, RentAccountLineId.New()), Step(order, RentAccountLineId.New())]);

        same.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be(RentalRules.TransferSameDossier);
        nothing.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be(RentalRules.TransferNothingOpen);
        doubled.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void R66_Transfer_durchlaeuft_die_Schritte_und_ist_nach_einer_Unterbrechung_fortsetzbar()
    {
        var firstOrder = Guid.NewGuid();
        var secondOrder = Guid.NewGuid();
        var line = RentAccountLineId.New();
        var transfer = RentTransfer.Plan(SourceDossier, TargetDossier, [Step(firstOrder, line, line), Step(secondOrder, RentAccountLineId.New()), Step(Guid.NewGuid())]);

        transfer.Steps.Select(step => step.Sequence).Should().Equal(1, 2);
        transfer.Steps[0].LineIds.Should().Equal(line);
        transfer.State.Should().Be(RentTransferState.Pending);

        transfer.MarkOrderCreated(firstOrder, 9001);
        transfer.MarkLinked(firstOrder);
        transfer.MarkDone(firstOrder, 1);
        transfer.MarkDone(firstOrder, 1);
        transfer.MovedCount.Should().Be(1, "ein wiederholter Abschluss des Schritts zählt nicht doppelt");
        transfer.NextOpenStep!.SourceOrderId.Should().Be(secondOrder);

        var linkTooEarly = () => transfer.MarkLinked(secondOrder);
        linkTooEarly.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be(RentalRules.TransferState);

        transfer.Interrupt(secondOrder, "Auftrag gesperrt");
        transfer.State.Should().Be(RentTransferState.Interrupted);
        transfer.Message.Should().Be("Auftrag gesperrt");
        var whileInterrupted = () => transfer.MarkOrderCreated(secondOrder, 9002);
        whileInterrupted.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be(RentalRules.TransferState);
        var completeEarly = () => transfer.Complete("fertig");
        completeEarly.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be(RentalRules.TransferState);

        transfer.Resume();
        transfer.Steps[1].Error.Should().BeNull();
        transfer.MarkOrderCreated(secondOrder, 9002);
        transfer.MarkLinked(secondOrder);
        transfer.MarkDone(secondOrder, 1);
        transfer.Complete("2 Positionen umgezogen");
        transfer.Complete("noch einmal");

        transfer.State.Should().Be(RentTransferState.Completed);
        transfer.Message.Should().Be("2 Positionen umgezogen");
        transfer.MovedCount.Should().Be(2);
        transfer.Steps.Should().OnlyContain(step => step.State == RentTransferStepState.Done);
        var resume = () => transfer.Resume();
        resume.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be(RentalRules.TransferState);
    }

    [Fact]
    public void Ein_fremder_Quellauftrag_gehoert_nicht_zum_Transfer()
    {
        var transfer = RentTransfer.Plan(SourceDossier, TargetDossier, [Step(Guid.NewGuid(), RentAccountLineId.New())]);

        var foreign = () => transfer.MarkOrderCreated(Guid.NewGuid(), 1);

        foreign.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be(RentalRules.TransferState);
    }
}
