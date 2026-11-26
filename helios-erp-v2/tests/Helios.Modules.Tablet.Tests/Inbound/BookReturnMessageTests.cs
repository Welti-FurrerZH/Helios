using FluentAssertions;
using FluentResults;
using Helios.Modules.Tablet.Application.Common;
using Helios.Modules.Tablet.Application.Common.Ports;
using Helios.Modules.Tablet.Application.Inbound;
using Helios.Modules.Tablet.Domain;
using Helios.Modules.Tablet.Domain.Inbound;
using Helios.Modules.Tablet.Domain.Returns;
using Helios.Modules.Tablet.Domain.Runs;
using Helios.Modules.Tablet.Domain.Transfers;
using Helios.Shared.Application.Errors;

namespace Helios.Modules.Tablet.Tests.Inbound;

/// <summary>Rückdateien verbuchen (Entwurf 5.5 Schritte 5 bis 7; XR-21 bis XR-33; Reg. C-075; V6).</summary>
public sealed class BookReturnMessageTests
{
    private const string LockedRule = "order.feedback.resource_locked";

    [Fact]
    public async Task Verbucht_Stunden_Kilometer_und_Material_nur_ueber_den_Port_des_Auftrags_und_archiviert_die_Datei()
    {
        var host = new InboundHost();
        var message = await host.ReceiveOneAsync();

        var result = await host.Book(message.Id);

        result.IsSuccess.Should().BeTrue();
        result.Value.Booked.Should().BeTrue();
        var booking = host.Writer.Bookings.Should().ContainSingle().Subject;
        booking.TaskId.Should().Be(InboundHost.TaskId);
        booking.RaiseStatus.Should().BeFalse("Reg. C-075: die Etappe bleibt «disponiert»");
        var person = booking.Resources.Single(row => row.ResourceKind == TabletResourceKinds.Employee);
        person.AssignmentId.Should().Be(InboundHost.LeaderAssignment, "XR-17, XR-19: alter Schlüssel der Zuteilung mit Vorsatz");
        person.Hours.Should().Be(8.5m);
        person.BreakHours.Should().Be(0.5m);
        person.Kilometres.Should().BeNull("XF-16");
        person.TimeFrom.Should().Be(new TimeOnly(7, 0));
        var truck = booking.Resources.Single(row => row.ResourceKind == TabletResourceKinds.Vehicle);
        truck.AssignmentId.Should().Be(InboundHost.TruckAssignment, "XR-17: neuer Schlüssel aus tablet.external_keys");
        truck.Kilometres.Should().Be(120m);
        truck.Hours.Should().BeNull("XF-16");
        booking.Materials.Should().ContainSingle().Which.Should().Be(new TabletBookingMaterial(InboundHost.Box, 10m, InboundHost.BoxPosition));

        message.State.Should().Be(TabletInboundStates.Booked);
        message.TaskId.Should().Be(InboundHost.TaskId);
        message.BookedAt.Should().NotBeNull();
        message.Positions.Should().OnlyContain(position => position.State == TabletInboundPositionStates.Booked);
        host.Attachments.Attachments.Should().OnlyContain(attachment => attachment.TaskId == InboundHost.TaskId);
        var transfer = host.Transfers.Transfers.Should().ContainSingle().Subject;
        transfer.ReturnCount.Should().Be(1);
        transfer.LastReturnMessageId.Should().Be(message.Id);
        var booked = host.Events.Events.Should().ContainSingle().Subject;
        booked.Kind.Should().Be(TabletTransferEventKinds.ReturnBooked);
        booked.TaskId.Should().Be(InboundHost.TaskId);
        booked.Text.Should().StartWith("300-00017-A2: Rückmeldung verbucht");
        host.Folder.Names(TabletFolderKind.Inbound).Should().BeEmpty();
        host.Folder.Names(TabletFolderKind.Archive).Should().ContainSingle()
            .Which.Should().Be($"XOR2Dispo/2026/11/export_300-00017-A2_{message.ContentHash[..12]}.xml");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task C075_Status_der_Etappe_folgt_der_Einstellung_Vorgabe_nein(bool raise)
    {
        var host = new InboundHost();
        host.Options = host.Options with { RaiseStatusOnReturn = raise };
        var message = await host.ReceiveOneAsync();

        await host.Book(message.Id);

        host.Writer.Bookings.Single().RaiseStatus.Should().Be(raise);
        new TabletOptions().RaiseStatusOnReturn.Should().BeFalse();
    }

    [Fact]
    public async Task Gesperrte_Ist_Zeile_geht_an_den_Auftrag_und_ist_ein_sichtbarer_Fehler_der_Verbuchung()
    {
        var host = new InboundHost();
        host.Orders.Tasks[(InboundHost.OrderNumber, InboundHost.TaskNumber)] = InboundHost.TaskState(
            new TabletStateReportRow(InboundHost.LeaderRow, InboundHost.LeaderAssignment, TabletResourceKinds.Employee, InboundHost.Leader, TabletReportOrigins.Import, IsLocked: true));
        host.Writer.Respond = _ => Result.Fail<TabletBookingResult>(LockedError());
        var message = await host.ReceiveOneAsync();

        var result = await host.Book(message.Id);

        result.IsFailed.Should().BeTrue("der Aufrufer beendet den Schritt und verwirft den Scope");
        host.Writer.Bookings.Single().Resources.Should().Contain(row => row.ResourceId == InboundHost.Leader,
            "die gesperrte Zeile wird nicht still übersprungen, der Auftrag entscheidet");
        message.State.Should().Be(TabletInboundStates.Failed);
        message.Attempts.Should().Be(1);
        message.LastError.Should().Contain("gesperrt");
        var error = host.Events.Events.Should().ContainSingle().Subject;
        error.Kind.Should().Be(TabletTransferEventKinds.Error);
        error.Rule.Should().Be(LockedRule);
        error.Text.Should().Contain("Versuch 1 von 3");
        host.UnitOfWork.Saves.Should().BeGreaterThan(1, "der Fehler ist ausdrücklich im Modul Tablet gespeichert");
        host.Folder.Contains(TabletFolderKind.Inbound, InboundHost.FileName).Should().BeTrue();
        host.Transfers.Transfers.Should().BeEmpty();
    }

    [Fact]
    public async Task Gesperrte_Zeile_nach_drei_Versuchen_im_Fehlerordner_erneut_verbuchen_ist_moeglich()
    {
        var host = new InboundHost();
        host.Writer.Respond = _ => Result.Fail<TabletBookingResult>(LockedError());
        var message = await host.ReceiveOneAsync();

        for (var attempt = 0; attempt < 3; attempt++)
        {
            await host.Book(message.Id);
        }

        message.Attempts.Should().Be(3);
        host.Folder.Names(TabletFolderKind.Inbound).Should().BeEmpty();
        host.Folder.Names(TabletFolderKind.Error).Should().ContainSingle().Which.Should().EndWith($"_{message.ContentHash[..12]}.xml");
        host.Events.Events[^1].Text.Should().Contain("Fehlerordner");

        host.Writer.Respond = null;
        var retried = await host.Retry(message.Id);

        retried.IsSuccess.Should().BeTrue();
        message.State.Should().Be(TabletInboundStates.Booked);
        host.Folder.Names(TabletFolderKind.Error).Should().BeEmpty();
        host.Folder.Names(TabletFolderKind.Archive).Should().ContainSingle();
    }

    [Fact]
    public async Task XR33_Unbekannte_Etappe_verbucht_nichts_und_ist_wiederholbar()
    {
        var host = new InboundHost();
        host.Orders.Tasks.Clear();
        var message = await host.ReceiveOneAsync();

        var result = await host.Book(message.Id);

        result.IsSuccess.Should().BeTrue("kein anderes Modul wurde geschrieben; der Dienst darf weitermachen");
        result.Value.Booked.Should().BeFalse();
        result.Value.State.Should().Be(TabletInboundStates.Failed);
        result.Value.Rule.Should().Be(TabletRules.ReturnUnknownTask);
        host.Writer.Bookings.Should().BeEmpty();
        message.TaskId.Should().BeNull();
        message.CanRetry.Should().BeTrue();

        host.Orders.Tasks[(InboundHost.OrderNumber, InboundHost.TaskNumber)] = InboundHost.TaskState();
        (await host.Book(message.Id)).Value.Booked.Should().BeTrue("die Etappe ist inzwischen übernommen");
    }

    [Fact]
    public async Task Ausnahme_im_Auftrag_wird_als_Fehler_festgehalten()
    {
        var host = new InboundHost();
        host.Writer.ThrowNext = new TimeoutException("Datenbank");
        var message = await host.ReceiveOneAsync();

        var result = await host.Book(message.Id);

        result.IsFailed.Should().BeTrue();
        message.State.Should().Be(TabletInboundStates.Failed);
        message.LastError.Should().Contain(nameof(TimeoutException)).And.NotContain("Datenbank", "Meldungen von Ausnahmen können Inhalte tragen");
        host.Events.Events.Single().Rule.Should().Be(TabletInboundRules.ReturnBookingFailed);
    }

    [Fact]
    public async Task Eine_Ausnahme_beim_Lesen_der_Etappe_zaehlt_als_Versuch_und_haelt_den_Dienst_nicht_dauernd_auf()
    {
        var host = new InboundHost();
        host.Orders.ThrowNext = new InvalidOperationException("Verbindung");
        var message = await host.ReceiveOneAsync();

        var result = await host.Book(message.Id);

        result.IsFailed.Should().BeTrue();
        message.Attempts.Should().Be(1);
        message.State.Should().Be(TabletInboundStates.Failed);
        host.Events.Events.Single().Rule.Should().Be(TabletInboundRules.ReturnBookingFailed);
        (await host.Book(message.Id)).Value.Booked.Should().BeTrue("der nächste Versuch gelingt");
    }

    [Fact]
    public async Task Ohne_angeschlossenen_Auftrag_wird_kein_Versuch_gezaehlt()
    {
        var host = new InboundHost();
        host.Writer.IsAvailable = false;
        var message = await host.ReceiveOneAsync();

        var result = await host.Book(message.Id);

        result.IsFailed.Should().BeTrue();
        message.Attempts.Should().Be(0);
        message.State.Should().Be(TabletInboundStates.Read);
    }

    [Fact]
    public async Task Unbekannte_Ressource_wird_mit_Warnung_uebersprungen_Zustand_3_Ereignis_6()
    {
        var host = new InboundHost();
        host.Keys.Keys.Clear();
        var message = await host.ReceiveOneAsync();

        var result = await host.Book(message.Id);

        result.Value.Booked.Should().BeTrue();
        message.State.Should().Be(TabletInboundStates.BookedWithWarnings);
        message.Warnings.Should().Contain(TabletRules.ReturnUnknownResource);
        message.Positions.Single(position => position.PositionType == 3).State.Should().Be(TabletInboundPositionStates.Skipped);
        host.Writer.Bookings.Single().Resources.Should().ContainSingle(row => row.ResourceKind == TabletResourceKinds.Employee);
        host.Events.Events.Single().Kind.Should().Be(TabletTransferEventKinds.ReturnWithWarnings);
    }

    [Fact]
    public async Task Warnungen_des_Auftrags_kommen_in_die_Rueckdatei()
    {
        var host = new InboundHost();
        host.Writer.Respond = booking => Result.Ok(new TabletBookingResult(Guid.NewGuid(), 1, ["order.tablet.manual_row_kept"]));
        var message = await host.ReceiveOneAsync();

        await host.Book(message.Id);

        message.State.Should().Be(TabletInboundStates.BookedWithWarnings);
        message.Warnings.Should().Contain("order.tablet.manual_row_kept");
    }

    [Fact]
    public async Task V6_Dieselbe_Rueckdatei_zweimal_verbuchen_aendert_nichts()
    {
        var host = new InboundHost();
        var message = await host.ReceiveOneAsync();
        await host.Book(message.Id);

        var again = await host.Book(message.Id);

        again.IsSuccess.Should().BeTrue();
        again.Value.Booked.Should().BeFalse();
        host.Writer.Bookings.Should().ContainSingle();
        host.Events.Events.Should().ContainSingle();
        host.Transfers.Transfers.Single().ReturnCount.Should().Be(1);
    }

    [Fact]
    public async Task V6_Abbruch_nach_dem_Befehl_des_Auftrags_bucht_beim_naechsten_Schritt_dieselbe_Buchung_ohne_doppelte_Anhaenge()
    {
        // Die Buchung, die der Auftrag beim ersten Versuch erhielt (Schritt 6) …
        var earlier = new InboundHost();
        await earlier.Book((await earlier.ReceiveOneAsync()).Id);
        var firstBooking = earlier.Writer.Bookings.Single();

        // … dann brach der Host ab, bevor das Modul Tablet speicherte: Rückdatei im Zustand 1, Datei liegt noch.
        var host = new InboundHost();
        var message = await host.ReceiveOneAsync();
        await host.Writer.ApplyReturnAsync(firstBooking, CancellationToken.None);

        var result = await host.Book(message.Id);

        result.Value.Booked.Should().BeTrue();
        host.Writer.Bookings.Should().HaveCount(2);
        host.Writer.Bookings[1].Should().BeEquivalentTo(host.Writer.Bookings[0], "der Befehl des Auftrags bekommt denselben Inhalt und ändert nichts");
        host.Attachments.Attachments.Should().HaveCount(2).And.OnlyContain(attachment => attachment.TaskId == InboundHost.TaskId);
        host.Events.Events.Should().ContainSingle(entry => entry.Kind == TabletTransferEventKinds.ReturnBooked);
        host.Folder.Names(TabletFolderKind.Inbound).Should().BeEmpty();
    }

    [Fact]
    public async Task V6_Abbruch_nach_dem_Speichern_vor_dem_Verschieben_holt_der_naechste_Schritt_als_Duplikat_nach()
    {
        var host = new InboundHost();
        var message = await host.ReceiveOneAsync();
        host.Folder.FailNext = new IOException("Netz weg");

        var booked = await host.Book(message.Id);

        booked.Value.Booked.Should().BeTrue();
        host.Folder.Contains(TabletFolderKind.Inbound, InboundHost.FileName).Should().BeTrue("das Verschieben ist gescheitert");

        var received = await host.Receive();

        received.Value.Should().Be(0);
        host.Writer.Bookings.Should().ContainSingle();
        host.Folder.Names(TabletFolderKind.Inbound).Should().BeEmpty();
        host.Folder.Names(TabletFolderKind.Archive).Should().ContainSingle();
        host.Events.Events.Should().Contain(entry => entry.Kind == TabletTransferEventKinds.Duplicate);
    }

    [Fact]
    public async Task V6_Abbruch_vor_der_Aufnahme_liest_die_Datei_im_naechsten_Schritt_wie_neu()
    {
        var host = new InboundHost();
        host.Put(InboundHost.ReturnFile());
        host.Folder.FailNext = new IOException("Netz weg");

        var failed = await host.Receive();
        failed.Errors.Single().Metadata[BusinessRuleError.RuleMetadataKey].Should().Be(TabletInboundRules.FolderUnavailable);
        host.Inbound.Messages.Should().BeEmpty();

        (await host.Receive()).Value.Should().Be(1);

        host.Inbound.Messages.Should().ContainSingle();
    }

    [Fact]
    public async Task XR21_Zwei_verschiedene_Rueckdateien_derselben_Etappe_die_juengste_gilt_Anhaenge_einmal()
    {
        var host = new InboundHost();
        var older = await host.ReceiveOneAsync();
        await host.Book(older.Id);
        host.Advance(TimeSpan.FromHours(1));
        var newer = await host.ReceiveOneAsync(InboundHost.ReturnFile(hours: "9"));

        var result = await host.Book(newer.Id);

        result.Value.Booked.Should().BeTrue();
        older.State.Should().Be(TabletInboundStates.Replaced);
        newer.State.Should().Be(TabletInboundStates.Booked);
        host.Writer.Bookings.Select(booking => booking.Resources.Single(row => row.ResourceKind == TabletResourceKinds.Employee).Hours)
            .Should().Equal(8.5m, 9m);
        host.Attachments.Attachments.Count(attachment => attachment.TaskId == InboundHost.TaskId).Should().Be(2, "Unterschrift und PDF sind gleich und kommen nur einmal zur Etappe");
        host.Attachments.Attachments.Where(attachment => attachment.MessageId == newer.Id).Should().OnlyContain(attachment => attachment.TaskId == null);
        host.Transfers.Transfers.Single().ReturnCount.Should().Be(2);
        host.Folder.Names(TabletFolderKind.Archive).Should().HaveCount(2);
    }

    [Fact]
    public async Task XR21_Eine_aeltere_gescheiterte_Rueckdatei_wird_durch_die_juengere_ersetzt_und_nie_mehr_verbucht()
    {
        var host = new InboundHost();
        host.Writer.Respond = _ => Result.Fail<TabletBookingResult>(LockedError());
        var older = await host.ReceiveOneAsync();
        await host.Book(older.Id);
        await host.Book(older.Id);
        await host.Book(older.Id);
        host.Writer.Respond = null;
        host.Advance(TimeSpan.FromHours(1));
        var newer = await host.ReceiveOneAsync(InboundHost.ReturnFile(hours: "9"));

        await host.Book(newer.Id);
        var retried = await host.Retry(older.Id);

        older.State.Should().Be(TabletInboundStates.Replaced);
        retried.IsFailed.Should().BeTrue();
        retried.Errors.Single().Metadata[BusinessRuleError.RuleMetadataKey].Should().Be(TabletInboundRules.ReturnNotRetryable);
        host.Writer.Bookings.Should().HaveCount(4, "drei abgelehnte Versuche der älteren, einer der jüngeren");
    }

    [Fact]
    public async Task Beim_Verbuchen_wird_eine_neuere_Datei_gleichen_Namens_nicht_verschoben()
    {
        var host = new InboundHost();
        host.Orders.Tasks.Clear();
        var message = await host.ReceiveOneAsync();
        for (var attempt = 0; attempt < 3; attempt++)
        {
            await host.Book(message.Id);
        }

        host.Folder.Names(TabletFolderKind.Inbound).Should().BeEmpty();
        var newer = InboundHost.ReturnFile(hours: "11");
        host.Put(newer);
        host.Orders.Tasks[(InboundHost.OrderNumber, InboundHost.TaskNumber)] = InboundHost.TaskState();

        var retried = await host.Retry(message.Id);

        retried.IsSuccess.Should().BeTrue();
        host.Folder.Get(TabletFolderKind.Inbound, InboundHost.FileName).Should().Equal(newer, "XOR schreibt jede Rückdatei unter demselben Namen; der Hash entscheidet");
    }

    [Fact]
    public async Task Erneut_verbuchen_waehrend_ein_Schritt_laeuft_scheitert()
    {
        var host = new InboundHost();
        var message = await host.ReceiveOneAsync();
        host.StepLock.HeldElsewhere = true;

        var result = await host.Retry(message.Id);

        result.Errors.Single().Metadata[BusinessRuleError.RuleMetadataKey].Should().Be(TabletInboundRules.ReturnBusy);
        host.Writer.Bookings.Should().BeEmpty();
    }

    [Fact]
    public async Task Erneut_verbuchen_einer_unbekannten_Etappe_scheitert_mit_dem_Grund_und_eigenem_Lauf()
    {
        var host = new InboundHost();
        host.Orders.Tasks.Clear();
        var message = await host.ReceiveOneAsync();

        var result = await host.Retry(message.Id);

        result.IsFailed.Should().BeTrue();
        result.Errors.Single().Metadata[BusinessRuleError.RuleMetadataKey].Should().Be(TabletRules.ReturnUnknownTask);
        host.StepLock.Released.Should().Be(host.StepLock.Acquired);
        host.Runs.Runs.Should().Contain(run => run.Trigger == TabletRunTriggers.User && run.RequestedByUserId == host.User.Id!.Value.Value);
    }

    [Fact]
    public async Task Erneut_verbuchen_braucht_das_Recht_Senden()
    {
        var host = new InboundHost();
        var message = await host.ReceiveOneAsync();
        host.User = new FakeCurrentUser(TabletPermissions.Run, TabletPermissions.View);

        var result = await host.Retry(message.Id);

        result.Errors.Single().Should().BeOfType<ForbiddenError>();
    }

    [Fact]
    public async Task Probelauf_verbucht_nicht()
    {
        var host = new InboundHost();
        var message = await host.ReceiveOneAsync();
        host.Options = host.Options with { DryRun = true };

        var result = await host.Book(message.Id);

        result.Errors.Single().Metadata[BusinessRuleError.RuleMetadataKey].Should().Be(TabletRules.TransferDisabled);
        host.Writer.Bookings.Should().BeEmpty();
    }

    private static BusinessRuleError LockedError()
    {
        var error = new BusinessRuleError("Die Ist-Zeile ist verrechnet oder an den Lohn übertragen und gesperrt.");
        error.WithMetadata(BusinessRuleError.RuleMetadataKey, LockedRule);
        return error;
    }
}
