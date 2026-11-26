using FluentAssertions;
using Helios.Modules.Order.Application.Integration;
using Helios.Modules.Order.Tests.Assignments;
using Helios.Shared.Application.Errors;

namespace Helios.Modules.Order.Tests.Invoicing;

/// <summary>
/// Rückwirkung der Rechnung auf Positionen und Kopf des Auftrags (Entwurf Rechnung 4.12, 6.4):
/// Speichern eines Entwurfs (R-73), Löschen (R-78), Abschliessen (R-75), «Aufträge schliessen» (W-9).
/// Belegt die Berichtigungen F-11 (Löschen setzt nur die eigenen Positionen zurück, der Kopf folgt den
/// übrigen) und F-25 (ein fremder Rechnungsbezug wird nie überschrieben).
/// </summary>
public sealed class InvoicePositionCommandsTests
{
    private const int Draft = 35;
    private const int Final = 45;

    private readonly InvoicingWorld _world = new();

    private Task<FluentResults.Result> Sync(IReadOnlyList<Guid> reserve, IReadOnlyList<Guid> release, int status = Draft, Guid? invoice = null) =>
        _world.SyncHandler().Handle(new SyncInvoicePositions(invoice ?? InvoicingWorld.Invoice, reserve, release, status), CancellationToken.None);

    // ---- Speichern eines Entwurfs (R-73) -----------------------------------------------------

    [Fact]
    public async Task Aufgenommene_Positionen_erhalten_Bezug_und_35_und_heben_den_Kopf()
    {
        var order = _world.AddOrder();
        var task = _world.AddTask(order);
        var first = _world.AddPosition(order, task, status: 30);
        var second = _world.AddPosition(order, task, status: 15);
        var untouched = _world.AddPosition(order, task, status: 30);

        var result = await Sync([first.Id.Value, second.Id.Value], []);

        result.IsSuccess.Should().BeTrue();
        first.InvoiceId.Should().Be(InvoicingWorld.Invoice);
        first.Status.Should().Be(35);
        second.Status.Should().Be(35);
        untouched.InvoiceId.Should().BeNull();
        untouched.Status.Should().Be(30);
        order.Status.Should().Be(35);
    }

    [Fact]
    public async Task Entfernte_Positionen_verlieren_den_Bezug_und_fallen_auf_30_der_Kopf_folgt_den_uebrigen()
    {
        var order = _world.AddOrder();
        var task = _world.AddTask(order);
        var kept = _world.AddPosition(order, task, status: 35, invoiceId: InvoicingWorld.Invoice);
        var removed = _world.AddPosition(order, task, status: 35, invoiceId: InvoicingWorld.Invoice);
        order.RaiseStatus(35);

        var partly = await Sync([], [removed.Id.Value]);

        partly.IsSuccess.Should().BeTrue();
        removed.InvoiceId.Should().BeNull();
        removed.Status.Should().Be(30);
        kept.Status.Should().Be(35);
        order.Status.Should().Be(35, "eine Position hängt noch an der Rechnung");

        await Sync([], [kept.Id.Value]);

        order.Status.Should().Be(30, "keine Position trägt mehr einen Status der Rechnung");
    }

    [Fact]
    public async Task Eine_Position_einer_anderen_Rechnung_lehnt_den_ganzen_Befehl_ab_F_25()
    {
        var order = _world.AddOrder();
        var task = _world.AddTask(order);
        var free = _world.AddPosition(order, task, status: 30);
        var taken = _world.AddPosition(order, task, status: 35, invoiceId: InvoicingWorld.OtherInvoice);
        var closed = _world.AddPosition(order, task, status: 99);

        var result = await Sync([free.Id.Value, taken.Id.Value, closed.Id.Value], []);

        AssignmentWorld.RuleOf(result).Should().Be(InvoicingRules.PositionTakenRule);
        result.Errors[0].Message.Should().StartWith("2 Positionen");
        free.InvoiceId.Should().BeNull("ein abgelehnter Befehl ändert nichts");
        free.Status.Should().Be(30);
        taken.InvoiceId.Should().Be(InvoicingWorld.OtherInvoice, "der fremde Bezug bleibt");
        closed.Status.Should().Be(99);
        order.Status.Should().Be(15);
    }

    [Fact]
    public async Task Freigegeben_wird_nur_was_an_dieser_Rechnung_haengt()
    {
        var order = _world.AddOrder();
        var task = _world.AddTask(order);
        var foreign = _world.AddPosition(order, task, status: 45, invoiceId: InvoicingWorld.OtherInvoice);
        var free = _world.AddPosition(order, task, status: 30);
        order.RaiseStatus(45);

        var result = await Sync([], [foreign.Id.Value, free.Id.Value, Guid.NewGuid()]);

        result.IsSuccess.Should().BeTrue("eine fremde, freie oder inzwischen gelöschte Position ist für diese Rechnung schon frei");
        foreign.InvoiceId.Should().Be(InvoicingWorld.OtherInvoice);
        foreign.Status.Should().Be(45);
        order.Status.Should().Be(45);
    }

    [Fact]
    public async Task Der_Befehl_ist_wiederholbar_und_laedt_je_Tabelle_einmal()
    {
        var order = _world.AddOrder();
        var other = _world.AddOrder();
        var first = _world.AddPosition(order, _world.AddTask(order), status: 30);
        var second = _world.AddPosition(other, _world.AddTask(other), status: 30);

        await Sync([first.Id.Value, second.Id.Value], []);
        var loadsOfFirstRun = _world.Store.Loads;
        var again = await Sync([first.Id.Value, second.Id.Value], []);

        again.IsSuccess.Should().BeTrue();
        loadsOfFirstRun.Should().Be(2, "Positionen und Aufträge je in einer Abfrage, nicht je Position");
        first.Status.Should().Be(35);
        order.Status.Should().Be(35);
        other.Status.Should().Be(35);
    }

    [Fact]
    public async Task Eine_unbekannte_aufzunehmende_Position_aendert_nichts()
    {
        var order = _world.AddOrder();
        var known = _world.AddPosition(order, _world.AddTask(order), status: 30);

        var result = await Sync([known.Id.Value, Guid.NewGuid()], []);

        result.HasError<NotFoundError>().Should().BeTrue();
        known.InvoiceId.Should().BeNull();
    }

    [Fact]
    public void Listen_des_Abgleichs_hoechstens_200_Ids_keine_in_beiden()
    {
        var validator = new SyncInvoicePositionsValidator();
        var id = Guid.NewGuid();
        var many = Enumerable.Range(0, 201).Select(_ => Guid.NewGuid()).ToList();

        validator.Validate(new SyncInvoicePositions(InvoicingWorld.Invoice, [], [], Draft)).IsValid.Should().BeTrue("ohne Positionen geschieht nichts");
        validator.Validate(new SyncInvoicePositions(InvoicingWorld.Invoice, [id], [Guid.NewGuid()], Draft)).IsValid.Should().BeTrue();
        validator.Validate(new SyncInvoicePositions(InvoicingWorld.Invoice, [id], [id], Draft)).IsValid.Should().BeFalse();
        validator.Validate(new SyncInvoicePositions(InvoicingWorld.Invoice, many, [], Draft)).IsValid.Should().BeFalse();
        validator.Validate(new SyncInvoicePositions(InvoicingWorld.Invoice, [Guid.Empty], [], Draft)).IsValid.Should().BeFalse();
        validator.Validate(new SyncInvoicePositions(Guid.Empty, [id], [], Draft)).IsValid.Should().BeFalse();
        validator.Validate(new SyncInvoicePositions(InvoicingWorld.Invoice, [id], [], 30)).IsValid.Should().BeFalse();
    }

    // ---- Löschen eines Entwurfs (R-78) -------------------------------------------------------

    [Fact]
    public async Task Geloeschter_Entwurf_gibt_genau_seine_Positionen_frei_der_Kopf_folgt_der_anderen_Rechnung_F_11()
    {
        var order = _world.AddOrder();
        var lonely = _world.AddOrder();
        var task = _world.AddTask(order);
        var mine = _world.AddPosition(order, task, status: 35, invoiceId: InvoicingWorld.Invoice);
        var other = _world.AddPosition(order, task, status: 45, invoiceId: InvoicingWorld.OtherInvoice);
        var alone = _world.AddPosition(lonely, _world.AddTask(lonely), status: 35, invoiceId: InvoicingWorld.Invoice);
        order.RaiseStatus(45);
        lonely.RaiseStatus(35);

        var result = await _world.ReleaseHandler().Handle(new ReleaseInvoicePositions(InvoicingWorld.Invoice), CancellationToken.None);
        var again = await _world.ReleaseHandler().Handle(new ReleaseInvoicePositions(InvoicingWorld.Invoice), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        again.IsSuccess.Should().BeTrue("wiederholbar: ohne Positionen dieser Rechnung geschieht nichts");
        mine.InvoiceId.Should().BeNull();
        mine.Status.Should().Be(30);
        alone.Status.Should().Be(30);
        other.InvoiceId.Should().Be(InvoicingWorld.OtherInvoice, "die Position der anderen Rechnung bleibt verrechnet");
        other.Status.Should().Be(45);
        order.Status.Should().Be(45, "das Original setzte den Kopf pauschal auf 30");
        lonely.Status.Should().Be(30);
    }

    // ---- Abschliessen (R-75) -----------------------------------------------------------------

    [Fact]
    public async Task Abschliessen_hebt_die_eigenen_Positionen_auf_45_und_lehnt_fremde_ab()
    {
        var order = _world.AddOrder();
        var task = _world.AddTask(order);
        var mine = _world.AddPosition(order, task, status: 35, invoiceId: InvoicingWorld.Invoice);
        var foreign = _world.AddPosition(order, task, status: 35, invoiceId: InvoicingWorld.OtherInvoice);

        var refused = await _world.MarkInvoicedHandler().Handle(new MarkInvoiced([mine.Id.Value, foreign.Id.Value], InvoicingWorld.Invoice, Final), CancellationToken.None);

        AssignmentWorld.RuleOf(refused).Should().Be(InvoicingRules.PositionTakenRule);
        mine.Status.Should().Be(35, "ein abgelehnter Befehl ändert nichts");
        foreign.InvoiceId.Should().Be(InvoicingWorld.OtherInvoice, "früher wurde der Bezug überschrieben");

        var done = await _world.MarkInvoicedHandler().Handle(new MarkInvoiced([mine.Id.Value], InvoicingWorld.Invoice, Final), CancellationToken.None);

        done.IsSuccess.Should().BeTrue();
        mine.Status.Should().Be(45);
        order.Status.Should().Be(45);
    }

    // ---- «Aufträge schliessen» (W-9) ---------------------------------------------------------

    [Fact]
    public async Task Etappen_schliessen_setzt_offene_Positionen_auf_99_mit_Bezug_der_Kopf_bleibt()
    {
        var order = _world.AddOrder();
        var task = _world.AddTask(order, 1);
        var otherTask = _world.AddTask(order, 2);
        var open = _world.AddPosition(order, task, status: 30);
        var captured = _world.AddPosition(order, task, groupType: 1, status: 15);
        var invoiced = _world.AddPosition(order, task, status: 45, invoiceId: InvoicingWorld.OtherInvoice);
        var elsewhere = _world.AddPosition(order, otherTask, status: 30);
        order.RaiseStatus(45);

        var result = await _world.CloseTasksHandler().Handle(new MarkTasksAsInvoiced([task.Id.Value], InvoicingWorld.Invoice), CancellationToken.None);
        var again = await _world.CloseTasksHandler().Handle(new MarkTasksAsInvoiced([task.Id.Value], InvoicingWorld.Invoice), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        again.IsSuccess.Should().BeTrue();
        open.Status.Should().Be(99);
        open.InvoiceId.Should().Be(InvoicingWorld.Invoice);
        captured.Status.Should().Be(99, "auch Verkauf unter der Untergrenze wird geschlossen");
        invoiced.Status.Should().Be(45);
        invoiced.InvoiceId.Should().Be(InvoicingWorld.OtherInvoice);
        elsewhere.Status.Should().Be(30);
        order.Status.Should().Be(45);
    }

    [Fact]
    public async Task Als_fakturiert_markieren_mit_Rechnung_setzt_den_Bezug_nur_bei_offenen_Positionen()
    {
        var order = _world.AddOrder();
        var task = _world.AddTask(order);
        var open = _world.AddPosition(order, task, status: 30);
        var invoiced = _world.AddPosition(order, task, status: 45, invoiceId: InvoicingWorld.OtherInvoice);

        var withInvoice = await _world.MarkPositionsHandler().Handle(
            new MarkPositionsAsInvoiced([open.Id.Value, invoiced.Id.Value], InvoicingWorld.Invoice), CancellationToken.None);

        withInvoice.IsSuccess.Should().BeTrue();
        open.Status.Should().Be(99);
        open.InvoiceId.Should().Be(InvoicingWorld.Invoice);
        invoiced.Status.Should().Be(45, "bereits verrechnete Positionen bleiben unberührt");
        invoiced.InvoiceId.Should().Be(InvoicingWorld.OtherInvoice);

        // Der bisherige Aufruf ohne Rechnung behält seine Bedeutung: alle auf 99, der Bezug bleibt.
        var legacy = await _world.MarkPositionsHandler().Handle(new MarkPositionsAsInvoiced([invoiced.Id.Value]), CancellationToken.None);

        legacy.IsSuccess.Should().BeTrue();
        invoiced.Status.Should().Be(99);
        invoiced.InvoiceId.Should().Be(InvoicingWorld.OtherInvoice);
        new MarkPositionsAsInvoicedValidator().Validate(new MarkPositionsAsInvoiced([open.Id.Value], Guid.Empty)).IsValid.Should().BeFalse();
    }

    [Fact]
    public async Task Die_Befehle_verlangen_eine_Anmeldung()
    {
        var anonymous = new AnonymousInvoicingUser();
        var id = Guid.NewGuid();

        var sync = await new SyncInvoicePositionsHandler(_world.Store, anonymous).Handle(new SyncInvoicePositions(InvoicingWorld.Invoice, [id], [], Draft), CancellationToken.None);
        var release = await new ReleaseInvoicePositionsHandler(_world.Store, anonymous).Handle(new ReleaseInvoicePositions(InvoicingWorld.Invoice), CancellationToken.None);
        var close = await new MarkTasksAsInvoicedHandler(_world.Store, anonymous).Handle(new MarkTasksAsInvoiced([id], InvoicingWorld.Invoice), CancellationToken.None);

        sync.HasError<UnauthorizedError>().Should().BeTrue();
        release.HasError<UnauthorizedError>().Should().BeTrue();
        close.HasError<UnauthorizedError>().Should().BeTrue();
    }
}
