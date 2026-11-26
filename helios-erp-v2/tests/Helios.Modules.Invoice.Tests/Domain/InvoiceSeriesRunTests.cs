using FluentAssertions;
using Helios.Modules.Invoice.Domain.Invoices;
using Helios.Modules.Invoice.Domain.Series;
using Helios.Shared.Domain.Exceptions;

namespace Helios.Modules.Invoice.Tests.Domain;

/// <summary>
/// Lauf der Serienfakturierung (Entwurf 3.4, R-84 bis R-86): je Auftrag eine Zeile mit Zustand und
/// Meldung, wiederholbar. Das Original kannte keinen Lauf, einen Status für alle und stumme Fehler
/// (F-05, F-26).
/// </summary>
public sealed class InvoiceSeriesRunTests
{
    private static readonly DateOnly PeriodEnd = new(2026, 12, 31);
    private static readonly DateTimeOffset Now = new(2027, 1, 4, 8, 0, 0, TimeSpan.Zero);

    private static InvoiceSeriesRun Run() =>
        InvoiceSeriesRun.Create(InvoiceSeriesRunId.New(), InvoiceTestData.DossierId, PeriodEnd, InvoiceTestData.VatCodeId, InvoiceTestData.ClerkId);

    [Fact]
    public void Ein_neuer_Lauf_ist_offen_und_leer()
    {
        var run = Run();

        run.State.Should().Be(InvoiceSeriesRunState.Open);
        run.Items.Should().BeEmpty();
        run.PeriodEndDate.Should().Be(PeriodEnd);
        run.FinalizedAt.Should().BeNull();
        run.Revision.Should().Be(0);
    }

    [Fact]
    public void Pflichtangaben_des_Laufs_werden_verlangt()
    {
        var withoutDossier = () => InvoiceSeriesRun.Create(InvoiceSeriesRunId.New(), Guid.Empty, PeriodEnd, InvoiceTestData.VatCodeId, InvoiceTestData.ClerkId);
        var withoutVatCode = () => InvoiceSeriesRun.Create(InvoiceSeriesRunId.New(), InvoiceTestData.DossierId, PeriodEnd, Guid.Empty, InvoiceTestData.ClerkId);
        var withoutPeriod = () => InvoiceSeriesRun.Create(InvoiceSeriesRunId.New(), InvoiceTestData.DossierId, default, InvoiceTestData.VatCodeId, InvoiceTestData.ClerkId);

        withoutDossier.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be(InvoiceRules.RequiredPrefix + "dossier");
        withoutVatCode.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be(InvoiceRules.RequiredPrefix + "vat_code");
        withoutPeriod.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be(InvoiceRules.RequiredPrefix + "period_end_date");
    }

    [Fact]
    public void R84_Je_Auftrag_gibt_es_genau_eine_Zeile_mit_Zustand_und_Meldung()
    {
        var run = Run();
        var order = Guid.NewGuid();
        var invoice = Guid.NewGuid();

        run.SetItem(order, null, InvoiceSeriesItemState.Failed, "Kein gültiges oder aktives Gutschrifts-Dossier!");
        run.SetItem(order, invoice, InvoiceSeriesItemState.Saved, string.Empty);
        run.SetItem(order, null, InvoiceSeriesItemState.Failed, new string('x', 600));

        var item = run.Items.Should().ContainSingle().Subject;
        item.OrderId.Should().Be(order);
        item.InvoiceId.Should().Be(invoice, "eine gesetzte Rechnung bleibt, wenn der Aufruf keine nennt");
        item.State.Should().Be(InvoiceSeriesItemState.Failed);
        item.Message.Should().HaveLength(500);
        run.Revision.Should().Be(3);
    }

    [Fact]
    public void R84_Ein_Fehler_bei_einem_Auftrag_laesst_die_anderen_unberuehrt()
    {
        var run = Run();
        var failed = Guid.NewGuid();
        var saved = Guid.NewGuid();
        var savedInvoice = Guid.NewGuid();

        run.SetItem(failed, null, InvoiceSeriesItemState.Failed, "Kunde ist gesperrt");
        run.SetItem(saved, savedInvoice, InvoiceSeriesItemState.Saved, string.Empty);

        run.Items.Should().HaveCount(2);
        run.Items.Single(item => item.OrderId == failed).Message.Should().Be("Kunde ist gesperrt", "Fehler bleiben nicht stumm (F-26)");
        run.Items.Single(item => item.OrderId == saved).State.Should().Be(InvoiceSeriesItemState.Saved);
    }

    [Fact]
    public void R85_Der_Lauf_ist_abgeschlossen_wenn_keine_seiner_Rechnungen_mehr_Entwurf_ist()
    {
        var run = Run();
        var first = Guid.NewGuid();
        var second = Guid.NewGuid();
        run.SetItem(Guid.NewGuid(), first, InvoiceSeriesItemState.Saved, string.Empty);
        run.SetItem(Guid.NewGuid(), second, InvoiceSeriesItemState.Saved, string.Empty);
        run.SetItem(Guid.NewGuid(), null, InvoiceSeriesItemState.Failed, "Mietkonto ohne offene Periode");

        run.RefreshState([second], Now);

        run.State.Should().Be(InvoiceSeriesRunState.Open, "eine Rechnung ist noch Entwurf");
        run.Items.Single(item => item.InvoiceId == first).State.Should().Be(InvoiceSeriesItemState.Finalized);
        run.Items.Single(item => item.InvoiceId == second).State.Should().Be(InvoiceSeriesItemState.Saved);

        run.RefreshState([], Now);

        run.State.Should().Be(InvoiceSeriesRunState.Finalized);
        run.FinalizedAt.Should().Be(Now);
        run.Items.Where(item => item.InvoiceId is not null).Should().OnlyContain(item => item.State == InvoiceSeriesItemState.Finalized);

        var change = () => run.SetItem(Guid.NewGuid(), null, InvoiceSeriesItemState.Proposed, string.Empty);
        change.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be(InvoiceRules.SeriesRunFinalized);
    }

    [Fact]
    public void Ein_Lauf_ohne_gespeicherte_Rechnung_bleibt_offen()
    {
        var run = Run();
        run.SetItem(Guid.NewGuid(), null, InvoiceSeriesItemState.Proposed, string.Empty);
        var revision = run.Revision;

        run.RefreshState([], Now);

        run.State.Should().Be(InvoiceSeriesRunState.Open);
        run.Revision.Should().Be(revision, "ohne Änderung bleibt die Versionsmarke");
    }
}
