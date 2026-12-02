using FluentAssertions;
using Helios.Modules.Warehouse.Domain.Rental;
using Helios.Modules.Warehouse.Domain.Rental.Rules;
using Helios.Shared.Domain.Exceptions;

namespace Helios.Modules.Warehouse.Tests.Rental.Domain;

/// <summary>Position des Mietkontos mit Journal (Entwurf Mietkonto 3.2, 4.2 bis 4.4, 4.7, 4.13; KE 3.5).</summary>
public sealed class RentAccountLineTests
{
    private static readonly DateTimeOffset Later = RentSamples.Now.AddDays(3);

    [Fact]
    public void Create_legt_eine_Position_mit_Menge_0_und_den_Anzeigekopien_an()
    {
        var line = RentSamples.Line();

        line.Quantity.Should().Be(0m);
        line.ReturnedQuantity.Should().Be(0m);
        line.Balance.Should().Be(0m);
        line.IsClosed.Should().BeFalse();
        line.EntryCount.Should().Be(0);
        line.OrderNumber.Should().Be(4711);
        line.DossierId.Should().Be(RentSamples.DossierId);
        line.PositionId.Should().Be(RentSamples.PositionId);
        line.Item.Grid.Should().Be(RentGridKind.HalfMonth);
    }

    [Fact]
    public void Create_verlangt_Konto_Artikel_Auftrag_Etappe_und_Bereich()
    {
        var withoutAccount = () => RentAccountLine.Create(RentAccountId.Empty, RentSamples.Reference(), RentSamples.RentItem(), RentSamples.Now);
        var withoutItem = () => RentSamples.Line(item: RentSamples.RentItem(Guid.Empty));
        var withoutOrder = () => RentSamples.Line(reference: RentSamples.Reference(orderId: Guid.Empty));
        var withoutTask = () => RentSamples.Line(reference: RentSamples.Reference(taskId: Guid.Empty));
        var withoutDepartment = () => RentSamples.Line(reference: RentSamples.Reference(departmentId: Guid.Empty));

        withoutAccount.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be(RentalRules.RequiredPrefix + "account");
        withoutItem.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be(RentalRules.RequiredPrefix + "item");
        withoutOrder.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be(RentalRules.RequiredPrefix + "order");
        withoutTask.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be(RentalRules.RequiredPrefix + "task");
        withoutDepartment.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be(RentalRules.RequiredPrefix + "department");
    }

    [Fact]
    public void Lieferung_und_Ruecknahme_fuehren_Menge_Saldo_und_Journal()
    {
        var line = RentSamples.Delivered(10m);
        var back = RentSamples.Return(line, 4m, RentSamples.Day.AddDays(5));

        line.Quantity.Should().Be(10m);
        line.ReturnedQuantity.Should().Be(4m);
        line.Balance.Should().Be(6m);
        line.EntryCount.Should().Be(2);
        line.Entries.Should().HaveCount(2);
        back.Kind.Should().Be(RentEntryKind.Return);
        back.SignedQuantity.Should().Be(-4m);
        back.IsRecordedInHistory.Should().BeTrue("nur Verkauf und automatische Rücknahme kommen in den Mietverlauf");
        back.LineId.Should().Be(line.Id);
    }

    [Fact]
    public void Lieferung_fuellt_eine_leere_Auftragsposition()
    {
        var line = RentSamples.Line(reference: RentSamples.Reference(positionId: Guid.Empty));
        var position = Guid.NewGuid();

        line.PositionId.Should().BeNull();
        var entry = line.Deliver(RentJournalEntryId.New(), 2m, RentSamples.Day, "Lieferung", RentEntrySource.Warehouse, position, Guid.NewGuid(), RentSamples.Now);

        line.PositionId.Should().Be(position);
        entry.PositionId.Should().Be(position);
        entry.Source.Should().Be(RentEntrySource.Warehouse);
        entry.MovementId.Should().NotBeNull();
    }

    [Fact]
    public void VK1_Lagermiete_ohne_Journal_beginnt_am_Tag_der_ersten_Valuta()
    {
        var line = RentSamples.Line(RentSamples.WarehouseRentItem(), new DateTimeOffset(2026, 3, 10, 13, 0, 0, TimeSpan.Zero));

        line.Deliver(RentJournalEntryId.New(), 3m, new DateOnly(2026, 3, 1), "Einlagerung", RentEntrySource.Warehouse, null, null, RentSamples.Now);
        var afterFirst = line.EnteredAt;
        line.Deliver(RentJournalEntryId.New(), 2m, new DateOnly(2026, 2, 1), "Einlagerung", RentEntrySource.Warehouse, null, null, RentSamples.Now);

        afterFirst.Should().Be(new DateTimeOffset(2026, 2, 28, 23, 0, 0, TimeSpan.Zero), "Mitternacht des 01.03. in Schweizer Zeit");
        line.EnteredAt.Should().Be(afterFirst, "nur die erste Einlagerung setzt den Beginn");
        line.Item.Grid.Should().Be(RentGridKind.Month);
    }

    [Fact]
    public void VK1_gilt_nicht_fuer_Mietartikel()
    {
        var entered = new DateTimeOffset(2026, 3, 10, 13, 0, 0, TimeSpan.Zero);
        var line = RentSamples.Line(enteredAt: entered);

        line.Deliver(RentJournalEntryId.New(), 3m, new DateOnly(2026, 3, 1), "Lieferung", RentEntrySource.Manual, null, null, RentSamples.Now);

        line.EnteredAt.Should().Be(entered);
    }

    [Fact]
    public void F03_Auf_einer_geschlossenen_Position_wird_nicht_gebucht_und_nicht_verkauft()
    {
        var line = RentSamples.Delivered(10m);
        line.Close(RentCloseReason.Manual, Later);

        var deliver = () => line.Deliver(RentJournalEntryId.New(), 1m, RentSamples.Day, "Lieferung", RentEntrySource.Manual, null, null, Later);
        var back = () => RentSamples.Return(line, 1m);
        var sell = () => line.SellBalance(Guid.NewGuid(), Guid.NewGuid(), RentSamples.Day, Later);
        var move = () => line.MoveToOrder(RentSamples.Reference(orderId: Guid.NewGuid()), Later);

        deliver.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be(RentalRules.LineClosed);
        back.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be(RentalRules.LineClosed);
        sell.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be(RentalRules.LineClosed);
        move.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be(RentalRules.LineClosed);
        line.Entries.Should().HaveCount(1);
        RentLineRules.CanBook(line).Should().BeFalse();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(1.234)]
    [InlineData(100_000_000)]
    public void F04_Die_Menge_ist_groesser_als_0_mit_hoechstens_zwei_Stellen(double value)
    {
        var line = RentSamples.Delivered(10m);
        var quantity = (decimal)value;

        var deliver = () => line.Deliver(RentJournalEntryId.New(), quantity, RentSamples.Day, "Lieferung", RentEntrySource.Manual, null, null, RentSamples.Now);
        var back = () => RentSamples.Return(line, quantity);

        deliver.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be(RentalRules.QuantityInvalid);
        back.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be(RentalRules.QuantityInvalid);
        line.Quantity.Should().Be(10m);
        line.ReturnedQuantity.Should().Be(0m);
    }

    [Fact]
    public void F04_Eine_Ruecknahme_ueber_den_Saldo_wird_abgewiesen_statt_still_gekuerzt()
    {
        var line = RentSamples.Delivered(5m);

        var back = () => RentSamples.Return(line, 6m);

        back.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be(RentalRules.QuantityExceedsBalance);
        line.ReturnedQuantity.Should().Be(0m);
        RentSamples.Return(line, 5m);
        line.Balance.Should().Be(0m);
    }

    [Fact]
    public void F04_R09_Der_Buchungstext_ist_Pflicht_und_hoechstens_1000_Zeichen_lang()
    {
        var line = RentSamples.Delivered(5m);

        var empty = () => line.Deliver(RentJournalEntryId.New(), 1m, RentSamples.Day, "  ", RentEntrySource.Manual, null, null, RentSamples.Now);
        var tooLong = () => line.Deliver(RentJournalEntryId.New(), 1m, RentSamples.Day, new string('x', 1001), RentEntrySource.Manual, null, null, RentSamples.Now);
        var withoutDate = () => line.Deliver(RentJournalEntryId.New(), 1m, default, "Lieferung", RentEntrySource.Manual, null, null, RentSamples.Now);

        empty.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be(RentalRules.RequiredPrefix + "text");
        tooLong.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be(RentalRules.TextTooLong);
        withoutDate.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be(RentalRules.ValueDateRequired);
        RentLineRules.BookingText(RentMoveType.Delivery, null).Should().Be("Lieferung");
        RentLineRules.BookingText(RentMoveType.Return, "  ").Should().Be("Rücknahme");
        RentLineRules.BookingText(RentMoveType.Delivery, " Baustelle Nord ").Should().Be("Lieferung: Baustelle Nord");
    }

    [Fact]
    public void Neue_Journalzeilen_stammen_nie_aus_dem_Altsystem_und_sind_eindeutig()
    {
        var line = RentSamples.Delivered(5m);
        var id = RentJournalEntryId.New();
        line.Deliver(id, 1m, RentSamples.Day, "Lieferung", RentEntrySource.Warehouse, null, null, RentSamples.Now);

        var legacy = () => line.Deliver(RentJournalEntryId.New(), 1m, RentSamples.Day, "Lieferung", RentEntrySource.Legacy, null, null, RentSamples.Now);
        var twice = () => line.Deliver(id, 1m, RentSamples.Day, "Lieferung", RentEntrySource.Warehouse, null, null, RentSamples.Now);
        var withoutId = () => line.Deliver(RentJournalEntryId.Empty, 1m, RentSamples.Day, "Lieferung", RentEntrySource.Manual, null, null, RentSamples.Now);

        legacy.Should().Throw<ArgumentOutOfRangeException>();
        twice.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be(RentalRules.EntryDuplicate);
        withoutId.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be(RentalRules.RequiredPrefix + "entry");
        line.Quantity.Should().Be(6m);
    }

    [Fact]
    public void R17_R18_Verkauf_bucht_den_Saldo_mit_Verkaufsartikel_und_schliesst()
    {
        var line = RentSamples.Delivered(10m);
        RentSamples.Return(line, 3m);
        var saleItem = Guid.NewGuid();
        var salePosition = Guid.NewGuid();

        var entry = line.SellBalance(saleItem, salePosition, new DateOnly(2026, 4, 2), Later);

        entry.Kind.Should().Be(RentEntryKind.Sale);
        entry.MoveType.Should().Be(RentMoveType.Return);
        entry.Quantity.Should().Be(7m);
        entry.ItemId.Should().Be(saleItem);
        entry.PositionId.Should().Be(salePosition);
        entry.Text.Should().Be(RentAccountLine.SaleText);
        entry.IsRecordedInHistory.Should().BeFalse("der Mietverlauf erfasst den Verkauf");
        line.ReturnedQuantity.Should().Be(10m);
        line.SaleCount.Should().Be(1);
        line.IsClosed.Should().BeTrue();
        line.ClosedReason.Should().Be(RentCloseReason.Sale);
        line.ClosedAt.Should().Be(Later);
    }

    [Fact]
    public void F06_Verkauf_bei_Saldo_0_wird_abgewiesen()
    {
        var line = RentSamples.Delivered(4m);
        RentSamples.Return(line, 4m);

        var sell = () => line.SellBalance(Guid.NewGuid(), Guid.NewGuid(), RentSamples.Day, Later);

        sell.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be(RentalRules.BalanceZero);
        line.IsClosed.Should().BeFalse();
        line.SaleCount.Should().Be(0);
        RentLineRules.CanSell(line).Should().BeFalse();
    }

    [Fact]
    public void F11_Automatische_Ruecknahme_bucht_den_Saldo_aus_dem_Nachtlauf_und_schliesst()
    {
        var line = RentSamples.Delivered(10m, new DateOnly(2026, 3, 5));
        RentSamples.Return(line, 4m, new DateOnly(2026, 3, 9));
        var valueDate = RentLineRules.AutoReturnValueDate(RentBalance.LatestValueDate(line.Entries), line.EnteredAt);

        var entry = line.AutoReturn(valueDate, Later);

        valueDate.Should().Be(new DateOnly(2026, 3, 10));
        entry.Kind.Should().Be(RentEntryKind.AutoReturn);
        entry.Quantity.Should().Be(6m);
        entry.Source.Should().Be(RentEntrySource.Job);
        entry.Text.Should().Be(RentAccountLine.AutoReturnText);
        entry.MovedAt.Should().Be(Later, "Zeitpunkt des Laufs, nicht der Valuta");
        entry.IsRecordedInHistory.Should().BeFalse();
        line.Balance.Should().Be(0m);
        line.ClosedReason.Should().Be(RentCloseReason.AutoReturn);
    }

    [Fact]
    public void F11_Automatische_Ruecknahme_auf_geschlossener_Position_behaelt_den_Grund()
    {
        var line = RentSamples.Delivered(10m);
        line.Close(RentCloseReason.Manual, RentSamples.Now);

        line.AutoReturn(RentSamples.Day.AddDays(1), Later);

        line.IsClosed.Should().BeTrue();
        line.ClosedReason.Should().Be(RentCloseReason.Manual);
        line.ClosedAt.Should().Be(RentSamples.Now);
        line.Balance.Should().Be(0m);
    }

    [Fact]
    public void F11_Ohne_Journal_gilt_der_Eingang_in_Schweizer_Zeit_plus_ein_Tag()
    {
        var entered = new DateTimeOffset(2026, 3, 31, 22, 30, 0, TimeSpan.Zero);

        RentLineRules.AutoReturnValueDate(null, entered).Should().Be(new DateOnly(2026, 4, 2), "00:30 am 01.04. in Schweizer Sommerzeit");
        RentLineRules.AutoReturnValueDate(new DateOnly(2026, 5, 31), entered).Should().Be(new DateOnly(2026, 6, 1));
    }

    [Fact]
    public void F11_Automatische_Ruecknahme_ohne_Saldo_wird_abgewiesen()
    {
        var line = RentSamples.Line();

        var auto = () => line.AutoReturn(RentSamples.Day, Later);

        auto.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be(RentalRules.BalanceZero);
    }

    [Fact]
    public void Close_hat_keine_Saldo_Bedingung_und_lehnt_den_Grund_Altdaten_ab()
    {
        var empty = RentSamples.Line();
        var open = RentSamples.Delivered(3m);
        var invoice = Guid.NewGuid();

        empty.Close(RentCloseReason.Manual, Later);
        open.Close(RentCloseReason.FinalInvoice, Later, invoice);
        var legacy = () => RentSamples.Line().Close(RentCloseReason.Legacy, Later);
        var twice = () => empty.Close(RentCloseReason.Manual, Later);

        empty.IsClosed.Should().BeTrue("der Befehl der Maske prüft den Saldo (R-11), die Rechnung und der Kundenlager-Kern nicht");
        open.ClosedByInvoiceId.Should().Be(invoice);
        open.Balance.Should().Be(3m);
        legacy.Should().Throw<ArgumentOutOfRangeException>();
        twice.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be(RentalRules.LineClosed);
        RentLineRules.CanClose(RentSamples.Line()).Should().BeFalse("die Maske schliesst nur bei Saldo > 0");
    }

    [Fact]
    public void Reopen_nur_bei_geschlossener_Position()
    {
        var line = RentSamples.Delivered(3m);
        var reopenOpen = () => line.Reopen();
        reopenOpen.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be(RentalRules.LineNotClosed);

        line.Close(RentCloseReason.FinalInvoice, Later, Guid.NewGuid());
        RentLineRules.CanReopen(line).Should().BeTrue();
        line.Reopen();

        line.IsClosed.Should().BeFalse();
        line.ClosedReason.Should().BeNull();
        line.ClosedAt.Should().BeNull();
        line.ClosedByInvoiceId.Should().BeNull();
        RentLineRules.CanBook(line).Should().BeTrue();
    }

    [Fact]
    public void R40_R41_Nachmeldung_haelt_das_spaeteste_bis_und_schliesst_mit_Abschlussrechnung()
    {
        var line = RentSamples.Delivered(3m);
        var first = Guid.NewGuid();
        var second = Guid.NewGuid();

        line.ConfirmInvoiced(first, new DateOnly(2026, 4, 30), closes: false, Later);
        line.ConfirmInvoiced(second, new DateOnly(2026, 3, 31), closes: false, Later);

        line.LastInvoicedThrough.Should().Be(new DateOnly(2026, 4, 30));
        line.LastInvoiceId.Should().Be(first);
        line.IsClosed.Should().BeFalse();

        line.ConfirmInvoiced(second, new DateOnly(2026, 5, 15), closes: true, Later);
        line.ClosedReason.Should().Be(RentCloseReason.FinalInvoice);
        line.ClosedByInvoiceId.Should().Be(second);

        line.ConfirmInvoiced(Guid.NewGuid(), new DateOnly(2026, 5, 31), closes: true, Later.AddDays(1));
        line.ClosedByInvoiceId.Should().Be(second, "eine geschlossene Position bleibt mit ihrem Grund geschlossen");
        line.LastInvoicedThrough.Should().Be(new DateOnly(2026, 5, 31));
    }

    [Fact]
    public void R87_Wiederholte_Nachmeldung_schliesst_eine_wieder_geoeffnete_Position_nicht_erneut()
    {
        var line = RentSamples.Delivered(3m);
        var final = Guid.NewGuid();
        var through = new DateOnly(2026, 4, 30);

        line.ConfirmInvoiced(final, through, closes: true, Later);
        line.ClosedByInvoiceId.Should().Be(final);
        line.Reopen();

        line.ConfirmInvoiced(final, through, closes: true, Later.AddDays(1));

        line.IsClosed.Should().BeFalse("der nächtliche Abgleich wiederholt dieselbe Nachmeldung; das Öffnen von Hand bleibt");
        line.ClosedReason.Should().BeNull();
        line.LastInvoiceId.Should().Be(final);
        line.LastInvoicedThrough.Should().Be(through);
        line.IsKnownConfirmation(final, through).Should().BeTrue();
    }

    [Fact]
    public void R87_Aeltere_Nachmeldung_nach_einer_neueren_Rechnung_schliesst_nicht()
    {
        var line = RentSamples.Delivered(3m);
        var final = Guid.NewGuid();
        var later = Guid.NewGuid();

        line.ConfirmInvoiced(final, new DateOnly(2026, 4, 30), closes: true, Later);
        line.Reopen();
        line.ConfirmInvoiced(later, new DateOnly(2026, 5, 31), closes: false, Later.AddDays(1));

        line.ConfirmInvoiced(final, new DateOnly(2026, 4, 30), closes: true, Later.AddDays(2));

        line.IsClosed.Should().BeFalse("die Schlussrechnung ist von einer neueren Rechnung überholt");
        line.LastInvoiceId.Should().Be(later);
        line.LastInvoicedThrough.Should().Be(new DateOnly(2026, 5, 31));
    }

    [Fact]
    public void R41_Neue_Nachmeldung_schliesst_auch_eine_wieder_geoeffnete_Position()
    {
        var line = RentSamples.Delivered(3m);
        var first = Guid.NewGuid();
        var next = Guid.NewGuid();

        line.ConfirmInvoiced(first, new DateOnly(2026, 4, 30), closes: true, Later);
        line.Reopen();

        line.IsKnownConfirmation(first, new DateOnly(2026, 5, 31)).Should().BeFalse("ein späteres «bis» ist neu");
        line.IsKnownConfirmation(next, new DateOnly(2026, 4, 30)).Should().BeFalse("eine andere Rechnung mit demselben «bis» ist neu");
        line.ConfirmInvoiced(next, new DateOnly(2026, 5, 31), closes: true, Later.AddDays(1));

        line.IsClosed.Should().BeTrue();
        line.ClosedReason.Should().Be(RentCloseReason.FinalInvoice);
        line.ClosedByInvoiceId.Should().Be(next);
    }

    [Fact]
    public void Erste_Nachmeldung_ist_nie_bekannt()
    {
        var line = RentSamples.Delivered(3m);

        line.IsKnownConfirmation(Guid.NewGuid(), new DateOnly(2026, 4, 30)).Should().BeFalse();
    }

    [Fact]
    public void R31_Fakturiert_bis_ist_das_Spaeteste_aus_Altdaten_Nachmeldung_und_Rechnungen()
    {
        var line = RentSamples.Delivered(3m);

        line.BilledThrough(null).Should().BeNull();
        line.ConfirmInvoiced(Guid.NewGuid(), new DateOnly(2026, 3, 31), closes: false, Later);
        line.BilledThrough(new DateOnly(2026, 3, 15)).Should().Be(new DateOnly(2026, 3, 31));
        line.BilledThrough(new DateOnly(2026, 4, 15)).Should().Be(new DateOnly(2026, 4, 15));
    }

    [Theory]
    [InlineData(true, 5, null, "2026-03-31", true)]
    [InlineData(false, 5, "2026-03-20", "2026-03-31", false)]
    [InlineData(false, 0, "2026-03-20", "2026-03-31", true)]
    [InlineData(false, 0, "2026-03-20", "2026-03-20", true)]
    [InlineData(false, 0, "2026-03-20", "2026-03-15", false)]
    [InlineData(false, 0, null, "2026-03-31", false)]
    public void R41_ClosesOnInvoice(bool isFinal, int balance, string? lastReturn, string through, bool expected)
    {
        var last = lastReturn is null ? (DateOnly?)null : DateOnly.Parse(lastReturn, System.Globalization.CultureInfo.InvariantCulture);

        RentLineRules.ClosesOnInvoice(isFinal, balance, last, DateOnly.Parse(through, System.Globalization.CultureInfo.InvariantCulture))
            .Should().Be(expected);
    }

    [Fact]
    public void R27_UpdateReferences_fuehrt_die_Kopien_nach_ohne_Auftrag_und_Position_zu_wechseln()
    {
        var line = RentSamples.Delivered(3m);

        line.UpdateReferences(RentSamples.Reference(positionId: Guid.NewGuid(), orderNumber: 815) with { IsOrderDeleted = true, DossierId = null });

        line.OrderNumber.Should().Be(815);
        line.IsOrderDeleted.Should().BeTrue();
        line.DossierId.Should().BeNull();
        line.PositionId.Should().Be(RentSamples.PositionId);
        var other = () => line.UpdateReferences(RentSamples.Reference(orderId: Guid.NewGuid()));
        other.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be(RentalRules.ReferenceMismatch);
        var otherItem = () => line.UpdateItem(RentSamples.RentItem(Guid.NewGuid()));
        otherItem.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be(RentalRules.ReferenceMismatch);

        line.UpdateItem(RentSamples.RentItem(hasSerialNumbers: true));
        line.HasSerialNumbers.Should().BeTrue();
    }

    [Fact]
    public void R66_MoveToOrder_haengt_um_merkt_den_alten_Auftrag_und_ist_wiederholbar()
    {
        var line = RentSamples.Delivered(3m);
        var newOrder = Guid.NewGuid();
        var newTask = Guid.NewGuid();
        var newPosition = Guid.NewGuid();
        var target = RentSamples.Reference(newOrder, newTask, newPosition, orderNumber: 5000);

        line.MoveToOrder(target, Later);
        line.MoveToOrder(target, Later.AddHours(1));

        line.OrderId.Should().Be(newOrder);
        line.TaskId.Should().Be(newTask);
        line.PositionId.Should().Be(newPosition);
        line.OrderNumber.Should().Be(5000);
        line.TransferredFromOrderId.Should().Be(RentSamples.OrderId, "die Wiederholung überschreibt den alten Auftrag nicht");
        line.TransferredAt.Should().Be(Later);
        line.Entries.Should().HaveCount(1, "das Journal bleibt unverändert");
    }

    [Fact]
    public void R52_MarkRecordedInHistory_verlangt_eine_geladene_Zeile()
    {
        var line = RentSamples.Delivered(3m);
        var sale = line.SellBalance(Guid.NewGuid(), Guid.NewGuid(), RentSamples.Day, Later);
        var run = RentHistoryRunId.New();

        line.MarkRecordedInHistory(sale.Id, run);
        var unknown = () => line.MarkRecordedInHistory(RentJournalEntryId.New(), run);

        sale.IsRecordedInHistory.Should().BeTrue();
        sale.HistoryRunId.Should().Be(run);
        unknown.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be(RentalRules.EntryUnknown);
    }

    [Fact]
    public void EntriesInOrder_ordnet_nach_Valuta()
    {
        var line = RentSamples.Line();
        line.Deliver(RentJournalEntryId.New(), 2m, new DateOnly(2026, 3, 9), "b", RentEntrySource.Manual, null, null, RentSamples.Now);
        line.Deliver(RentJournalEntryId.New(), 1m, new DateOnly(2026, 3, 2), "a", RentEntrySource.Manual, null, null, RentSamples.Now);

        line.EntriesInOrder.Select(entry => entry.Text).Should().Equal("a", "b");
    }

    [Fact]
    public void Uebernahme_ist_nachsichtig_und_wiederholbar()
    {
        var line = RentAccountLine.ImportLegacy(new RentAccountLineLegacyData
        {
            LegacyId = 77,
            AccountId = RentAccountId.New(),
            Reference = RentSamples.Reference(),
            Item = RentSamples.RentItem(),
            Quantity = 5.555m,
            ReturnedQuantity = null,
            EnteredAt = RentSamples.Now,
            IsClosed = true,
            LegacyBilledThrough = new DateOnly(2025, 12, 31),
        });

        line.LegacyId.Should().Be(77);
        line.Quantity.Should().Be(5.56m);
        line.ReturnedQuantity.Should().Be(0m);
        line.ClosedReason.Should().Be(RentCloseReason.Legacy);
        line.BilledThrough(null).Should().Be(new DateOnly(2025, 12, 31));

        var data = new RentJournalEntryLegacyData
        {
            LegacyId = 901,
            MoveType = RentMoveType.Return,
            Kind = RentLegacyEntryKinds.FromLegacy(2, "Verkauf ausstehender Saldo"),
            Quantity = 5.56m,
            Text = "Verkauf ausstehender Saldo",
            ValueDate = new DateOnly(2026, 1, 15),
            MovedAt = RentSamples.Now,
            IsRecordedInHistory = RentLegacyEntryKinds.IsRecordedInHistory(0, "Verkauf ausstehender Saldo"),
        };
        line.ImportLegacyEntry(data);
        line.ImportLegacyEntry(data);

        line.Entries.Should().ContainSingle();
        line.EntryCount.Should().Be(1);
        line.SaleCount.Should().Be(1);
        line.ClosedReason.Should().Be(RentCloseReason.Sale, "der Grund «Altdaten» wird durch den Verkauf ersetzt");
        var entry = line.Entries[0];
        entry.Source.Should().Be(RentEntrySource.Legacy);
        entry.ItemId.Should().Be(RentSamples.ItemId, "ohne Artikel gilt der Artikel der Position");
        entry.IsRecordedInHistory.Should().BeFalse();
    }

    [Fact]
    public void Uebernahme_der_automatischen_Ruecknahme_setzt_den_Grund()
    {
        var line = RentAccountLine.ImportLegacy(new RentAccountLineLegacyData
        {
            LegacyId = 78,
            AccountId = RentAccountId.New(),
            Reference = RentSamples.Reference(),
            Item = RentSamples.RentItem(),
            Quantity = 2m,
            ReturnedQuantity = 2m,
            EnteredAt = RentSamples.Now,
            IsClosed = true,
        });

        line.ImportLegacyEntry(new RentJournalEntryLegacyData
        {
            LegacyId = 902,
            MoveType = RentMoveType.Return,
            Kind = RentLegacyEntryKinds.FromLegacy(2, "Automatische Rücknahme, Mietkonto schliessen (Verkauf)"),
            Quantity = 2m,
            ValueDate = new DateOnly(2026, 1, 15),
            MovedAt = RentSamples.Now,
            IsRecordedInHistory = true,
        });

        line.ClosedReason.Should().Be(RentCloseReason.AutoReturn);
        line.SaleCount.Should().Be(0);
    }

    [Fact]
    public void Konto_verlangt_den_Kunden()
    {
        var account = RentSamples.Account(RentAccountKind.CustomerStorage);
        var withoutCustomer = () => RentAccount.Create(Guid.Empty, RentAccountKind.Rent, null);

        account.Kind.Should().Be(RentAccountKind.CustomerStorage);
        account.CustomerId.Should().Be(RentSamples.CustomerId);
        account.LegacyId.Should().BeNull();
        withoutCustomer.Should().Throw<BusinessRuleViolationException>();
        RentAccount.ImportLegacy(12, RentSamples.CustomerId, RentAccountKind.Rent, null).LegacyId.Should().Be(12);
    }
}
