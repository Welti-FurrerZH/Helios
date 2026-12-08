using FluentAssertions;
using FluentResults;
using Helios.Modules.Order.Application.PaperLists;
using Helios.Modules.Order.Application.Papers;
using Helios.Modules.Order.Domain.Orders;
using Helios.Modules.Order.Tests.Orders;
using Helios.Shared.Application.Errors;

namespace Helios.Modules.Order.Tests.PaperLists;

/// <summary>
/// Sammeldruck der Masken «Materialschein drucken» und «Auftragsscheine drucken» (Entwurf
/// Materialschein 5, V-01 bis V-04, L-12, R-01): Reihenfolge, gemeinsames PDF, Vermerk nur mit
/// «Drucken», Abbruch ohne Vermerk, übergangene Etappen, Grenze 100.
/// </summary>
public sealed class PaperPrintTests : PaperListTestBase
{
    private static OrderTestUser DeliveryPrinter() => User(PaperListPermissions.DeliveryNotesView, PaperListPermissions.DeliveryNotesEdit);

    private static OrderTestUser SlipPrinter() => User(PaperListPermissions.OrderSlipsView, PaperListPermissions.OrderSlipsEdit);

    private Task<Result<OrderPaperPdf>> PrintDeliveryNotesAsync(bool markPrinted, OrderTestUser? user, params Guid[] taskIds) =>
        new PrintDeliveryNotesHandler(Store, Orders, Tasks, Positions, Builder, Merger, user ?? DeliveryPrinter())
            .Handle(new PrintDeliveryNotes(taskIds, markPrinted), CancellationToken.None);

    private Task<Result<OrderPaperPdf>> PrintOrderSlipsAsync(bool markPrinted, OrderTestUser? user, params Guid[] taskIds) =>
        new PrintOrderSlipsHandler(Store, Orders, Tasks, Positions, Builder, Merger, Users, user ?? SlipPrinter())
            .Handle(new PrintOrderSlips(taskIds, markPrinted), CancellationToken.None);

    private async Task<(OrderEntry Order, OrderTask First, OrderTask Second, OrderTask Third)> SeedThreeAsync(int status = 15)
    {
        var order = await AddOrderAsync(30_500_012);
        var first = await AddMaterialTaskAsync(order, 1, status: status);
        var second = await AddMaterialTaskAsync(order, 2, status: status);
        var third = await AddMaterialTaskAsync(order, 3, status: status);
        return (order, first, second, third);
    }

    // ---- Reihenfolge und gemeinsames PDF ------------------------------------------------------

    [Fact]
    public async Task Ein_PDF_in_der_Reihenfolge_der_Auswahl()
    {
        var (_, first, second, third) = await SeedThreeAsync();

        var result = await PrintDeliveryNotesAsync(false, null, third.Id.Value, first.Id.Value, second.Id.Value);

        result.IsSuccess.Should().BeTrue();
        FakePaperBuilder.Text(result.Value.Content).Should().Be("[305-00012-M3][305-00012-M1][305-00012-M2]");
        result.Value.PageCount.Should().Be(3);
        result.Value.FileName.Should().Be("Lieferscheine-01.12.2026.pdf");
        Builder.Built.Should().Equal(
            (third.Id, OrderPaperKind.DeliveryNote),
            (first.Id, OrderPaperKind.DeliveryNote),
            (second.Id, OrderPaperKind.DeliveryNote));
        var call = Merger.Calls.Should().ContainSingle().Subject;
        call.Pdfs.Should().HaveCount(3);
        call.Title.Should().Be("Lieferscheine 01.12.2026");
        Store.Calls.Should().Be(1, "alle Etappen in einem Zugriff");
    }

    [Fact]
    public async Task Auftragsscheine_tragen_ihren_eigenen_Dateinamen()
    {
        var (_, first, second, _) = await SeedThreeAsync(status: 25);

        var result = await PrintOrderSlipsAsync(false, null, first.Id.Value, second.Id.Value);

        result.Value.FileName.Should().Be("Auftragsscheine-01.12.2026.pdf");
        Merger.Calls.Should().ContainSingle().Which.Title.Should().Be("Auftragsscheine 01.12.2026");
        Builder.Built.Should().OnlyContain(built => built.Kind == OrderPaperKind.OrderSlip);
    }

    [Fact]
    public async Task Bei_einer_Etappe_das_einzelne_Papier_mit_seinem_Namen()
    {
        var (_, first, _, _) = await SeedThreeAsync();
        Builder.CommonWarnings.Add("Das Drucklayout ist nicht angeschlossen; das Papier hat keinen Briefkopf.");

        var result = await PrintDeliveryNotesAsync(false, null, first.Id.Value);

        result.Value.FileName.Should().Be("Lieferschein-305-00012-M1.pdf");
        FakePaperBuilder.Text(result.Value.Content).Should().Be("[305-00012-M1]");
        result.Value.PageCount.Should().Be(1);
        result.Value.Warnings.Should().Equal("Das Drucklayout ist nicht angeschlossen; das Papier hat keinen Briefkopf.");
        Merger.Calls.Should().BeEmpty("ein einzelnes Papier braucht kein Aneinanderhängen");
    }

    // ---- V-03: Vorschau ohne Wirkung, Drucken vermerkt ----------------------------------------

    /// <summary>
    /// Berichtigt F-Ms-04: Im Original vermerkt auch die «Druckvorschau» (<c>B/clsOrder.cs:945-957</c>,
    /// <c>:1210-1220</c>); <c>@IsPreview</c> steuert nur den Dialog.
    /// </summary>
    [Fact]
    public async Task V03_Die_Vorschau_vermerkt_nichts()
    {
        var (_, first, second, _) = await SeedThreeAsync();

        var result = await PrintDeliveryNotesAsync(false, User(PaperListPermissions.DeliveryNotesView), first.Id.Value, second.Id.Value);

        result.IsSuccess.Should().BeTrue();
        first.Status.Should().Be(15);
        second.Status.Should().Be(15);
        Positions.All.Should().OnlyContain(position => position.Status == 15);
        Tasks.Updates.Should().Be(0);
        Positions.Updates.Should().Be(0);
        result.Value.Warnings.Should().BeEmpty();
    }

    [Fact]
    public async Task V01_Drucken_erzeugt_dasselbe_PDF_und_hebt_Positionen_und_Etappen_auf_22()
    {
        var (order, first, second, _) = await SeedThreeAsync();
        var service = await AddPositionAsync(order, first, groupType: 2, sequence: 2);
        var warehouseRent = await AddPositionAsync(order, first, groupType: 3, isWarehouseRent: true, sequence: 3);
        var notDelivered = await AddPositionAsync(order, first, delivered: 0m, sequence: 4);
        var preview = await PrintDeliveryNotesAsync(false, null, first.Id.Value, second.Id.Value);

        var result = await PrintDeliveryNotesAsync(true, null, first.Id.Value, second.Id.Value);

        result.IsSuccess.Should().BeTrue();
        result.Value.Content.Should().Equal(preview.Value.Content);
        result.Value.FileName.Should().Be(preview.Value.FileName);
        first.Status.Should().Be(22);
        second.Status.Should().Be(22);
        Tasks.Updates.Should().Be(2);
        Positions.All.Where(position => position.TaskId == second.Id).Should().OnlyContain(position => position.Status == 22);
        // V-02 (berichtigt N-03): Lagermiete, Leistungen und Zeilen ohne Liefermenge bleiben unberührt.
        service.Status.Should().Be(15);
        warehouseRent.Status.Should().Be(15);
        notDelivered.Status.Should().Be(15);
        result.Value.Warnings.Should().Contain("Als gedruckt vermerkt: 1 Position(en) mit Status 22.");
    }

    [Fact]
    public async Task V02_Der_Vermerk_hebt_nur_an()
    {
        var order = await AddOrderAsync(30_500_012);
        var reported = await AddMaterialTaskAsync(order, 1, status: 30, positionStatus: 35);
        var captured = await AddMaterialTaskAsync(order, 2);

        var result = await PrintDeliveryNotesAsync(true, null, reported.Id.Value, captured.Id.Value);

        result.IsSuccess.Should().BeTrue();
        reported.Status.Should().Be(30);
        Positions.All.Single(position => position.TaskId == reported.Id).Status.Should().Be(35);
        captured.Status.Should().Be(22);
        Tasks.Updates.Should().Be(1, "nur geänderte Etappen werden gespeichert");
    }

    /// <summary>
    /// Berichtigt F-Ms-05: Im Original hebt das Drucken «nicht disponierter Auftragsscheine» Etappen
    /// von 15 auf 26; sie überspringen damit die Disposition.
    /// </summary>
    [Fact]
    public async Task V01_Auftragsscheine_heben_nur_disponierte_Etappen_auf_26()
    {
        var order = await AddOrderAsync(30_500_012);
        var dispatched = await AddTaskAsync(order, 1, status: 25);
        var captured = await AddTaskAsync(order, 2, status: 15);
        var reported = await AddTaskAsync(order, 3, status: 30);

        var result = await PrintOrderSlipsAsync(true, null, dispatched.Id.Value, captured.Id.Value, reported.Id.Value);

        result.IsSuccess.Should().BeTrue();
        dispatched.Status.Should().Be(26);
        captured.Status.Should().Be(15);
        reported.Status.Should().Be(30);
        Tasks.Updates.Should().Be(1);
        // Die Kennung ist die der Liste «Auftragsscheine drucken»: «Auftrag-A<Etappe>», nicht die des Materialscheins.
        result.Value.Warnings.Should().Equal(
            "305-00012-A1: Als gedruckt vermerkt: Bestellung 1 mit Status 26.",
            "305-00012-A2: Die Bestellung ist nicht disponiert; ihr Status bleibt.");
    }

    // ---- V-04: Abbruch ohne Vermerk -----------------------------------------------------------

    [Fact]
    public async Task V04_Scheitert_ein_Papier_entsteht_kein_PDF_und_nichts_ist_vermerkt()
    {
        var (_, first, second, third) = await SeedThreeAsync();
        Builder.Failing.Add(second.Id);

        var result = await PrintDeliveryNotesAsync(true, null, first.Id.Value, second.Id.Value, third.Id.Value);

        result.IsFailed.Should().BeTrue();
        var error = result.Errors.Should().ContainSingle().Which.Should().BeOfType<BusinessRuleError>().Subject;
        error.Message.Should().Be("305-00012-M2: Das PDF lässt sich nicht erstellen: Bild ungültig.");
        RuleOf(result).Should().Be(OrderPaperBuilder.NotPrintableRule);
        Tasks.All.Should().OnlyContain(task => task.Status == 15);
        Positions.All.Should().OnlyContain(position => position.Status == 15);
        Tasks.Updates.Should().Be(0);
        Positions.Updates.Should().Be(0);
        Merger.Calls.Should().BeEmpty();
        Builder.Built.Should().HaveCount(2, "nach dem gescheiterten Papier folgt keines mehr");
    }

    [Fact]
    public async Task V04_Scheitert_das_Aneinanderhaengen_ist_nichts_vermerkt()
    {
        var (_, first, second, _) = await SeedThreeAsync();
        Merger.FailWith = "Die Dateien sind zusammen grösser als 50 MB.";

        var result = await PrintDeliveryNotesAsync(true, null, first.Id.Value, second.Id.Value);

        result.Errors.Should().ContainSingle().Which.Message
            .Should().Be("Das gemeinsame PDF lässt sich nicht erstellen: Die Dateien sind zusammen grösser als 50 MB.");
        RuleOf(result).Should().Be(OrderPaperBuilder.NotPrintableRule);
        Tasks.All.Should().OnlyContain(task => task.Status == 15);
        Positions.All.Should().OnlyContain(position => position.Status == 15);
        Tasks.Updates.Should().Be(0);
        Positions.Updates.Should().Be(0);
    }

    // ---- Laufzeit: Zeitgrenze und abgebrochene Anfrage ----------------------------------------

    private PaperBatchPrinter Printer(ManualTimeProvider clock) => new(Store, Orders, Tasks, Positions, Builder, Merger, clock);

    /// <summary>
    /// Nachprüfung W4 (Laufzeit): Die Oberfläche wartet 60 s auf das PDF. Entstehen die Papiere langsamer
    /// (grosses Logo im Drucklayout, langsame Datenbank), endet der Befehl mit einer Meldung, die sagt,
    /// was zu tun ist, statt mit «Der Server antwortet nicht.»; vermerkt ist nichts.
    /// </summary>
    [Fact]
    public async Task V04_Entstehen_die_Papiere_zu_langsam_endet_der_Druck_mit_Meldung_ohne_Vermerk()
    {
        var (order, first, second, third) = await SeedThreeAsync();
        var fourth = await AddMaterialTaskAsync(order, 4);
        var clock = new ManualTimeProvider();
        Builder.BeforeBuild = () => clock.Advance(TimeSpan.FromSeconds(20));

        var result = await Printer(clock).PrintAsync(
            OrderPaperKind.DeliveryNote,
            [first.Id.Value, second.Id.Value, third.Id.Value, fourth.Id.Value],
            markPrinted: true,
            onlyDepartmentId: null,
            CancellationToken.None);

        result.IsFailed.Should().BeTrue();
        result.Errors.Should().ContainSingle().Which.Message.Should().Be(
            "Der Druck dauert zu lange: In 45 Sekunden sind 3 von 4 Papieren entstanden. Bitte weniger Bestellungen anhaken und in mehreren Schritten drucken.");
        RuleOf(result).Should().Be("order.paperlists.print_too_slow");
        Builder.Built.Should().HaveCount(3, "nach Ablauf der Zeit beginnt kein Papier mehr");
        Merger.Calls.Should().BeEmpty();
        Tasks.All.Should().OnlyContain(task => task.Status == 15);
        Positions.All.Should().OnlyContain(position => position.Status == 15);
        Tasks.Updates.Should().Be(0);
        Positions.Updates.Should().Be(0);
    }

    [Fact]
    public async Task Innerhalb_der_Zeit_und_bei_einem_einzelnen_langsamen_Papier_entsteht_das_PDF()
    {
        var (_, first, second, third) = await SeedThreeAsync();
        var clock = new ManualTimeProvider();
        Builder.BeforeBuild = () => clock.Advance(TimeSpan.FromSeconds(20));

        // Vor dem dritten Papier sind 40 s vergangen: unter der Grenze.
        var three = await Printer(clock).PrintAsync(
            OrderPaperKind.DeliveryNote, [first.Id.Value, second.Id.Value, third.Id.Value], markPrinted: true, onlyDepartmentId: null, CancellationToken.None);
        // Ein Papier allein wird nicht abgebrochen, wie lange es auch dauert.
        Builder.BeforeBuild = () => clock.Advance(TimeSpan.FromSeconds(100));
        var single = await Printer(clock).PrintAsync(
            OrderPaperKind.DeliveryNote, [first.Id.Value], markPrinted: false, onlyDepartmentId: null, CancellationToken.None);

        three.IsSuccess.Should().BeTrue();
        three.Value.PageCount.Should().Be(3);
        first.Status.Should().Be(22);
        third.Status.Should().Be(22);
        single.IsSuccess.Should().BeTrue();
        PaperBatchPrinter.BuildBudget.Should().BeLessThan(TimeSpan.FromSeconds(60), "die Oberfläche wartet 60 s (pdfFetch.ts)");
    }

    [Fact]
    public async Task Eine_abgebrochene_Anfrage_vermerkt_nichts()
    {
        var (_, first, _, _) = await SeedThreeAsync();
        using var aborted = new CancellationTokenSource();
        await aborted.CancelAsync();
        var handler = new PrintDeliveryNotesHandler(Store, Orders, Tasks, Positions, Builder, Merger, DeliveryPrinter());

        var print = () => handler.Handle(new PrintDeliveryNotes([first.Id.Value], MarkPrinted: true), aborted.Token);

        await print.Should().ThrowAsync<OperationCanceledException>();
        first.Status.Should().Be(15);
        Positions.All.Should().OnlyContain(position => position.Status == 15);
        Tasks.Updates.Should().Be(0);
        Positions.Updates.Should().Be(0);
    }

    // ---- V-04: übergangene Etappen ------------------------------------------------------------

    [Fact]
    public async Task V04_Geloeschte_und_unbekannte_Etappen_werden_mit_Hinweis_uebergangen()
    {
        var (_, first, second, third) = await SeedThreeAsync();
        Tasks.Remove(second);

        var result = await PrintDeliveryNotesAsync(true, null, first.Id.Value, second.Id.Value, Guid.NewGuid(), third.Id.Value);

        result.IsSuccess.Should().BeTrue();
        FakePaperBuilder.Text(result.Value.Content).Should().Be("[305-00012-M1][305-00012-M3]");
        result.Value.Warnings[0].Should().Be("2 Bestellungen gibt es nicht mehr (gelöscht oder unbekannt); sie wurden übergangen.");
        first.Status.Should().Be(22);
        second.Status.Should().Be(15);
        third.Status.Should().Be(22);
    }

    [Fact]
    public async Task V04_Etappen_geloeschter_Auftraege_werden_uebergangen()
    {
        var kept = await AddOrderAsync(30_500_012);
        var gone = await AddOrderAsync(30_500_013);
        var first = await AddMaterialTaskAsync(kept, 1);
        var orphan = await AddMaterialTaskAsync(gone, 1);
        Orders.Remove(gone);

        var result = await PrintDeliveryNotesAsync(true, null, orphan.Id.Value, first.Id.Value);

        result.IsSuccess.Should().BeTrue();
        result.Value.FileName.Should().Be("Lieferschein-305-00012-M1.pdf");
        result.Value.Warnings[0].Should().Be("Eine Bestellung gibt es nicht mehr (gelöscht oder unbekannt); sie wurde übergangen.");
        orphan.Status.Should().Be(15);
    }

    [Fact]
    public async Task V04_Bleibt_keine_Etappe_gibt_es_kein_PDF()
    {
        var result = await PrintDeliveryNotesAsync(true, null, Guid.NewGuid(), Guid.NewGuid());

        result.IsFailed.Should().BeTrue();
        RuleOf(result).Should().Be("order.paperlists.nothing_to_print");
        result.Errors[0].Message.Should().Be(
            "Keine der gewählten Bestellungen lässt sich drucken. 2 Bestellungen gibt es nicht mehr (gelöscht oder unbekannt); sie wurden übergangen.");
        Builder.Built.Should().BeEmpty();
        Merger.Calls.Should().BeEmpty();
    }

    // ---- V-04: Grenze und Auswahl -------------------------------------------------------------

    [Fact]
    public void V04_Hoechstens_100_Etappen_je_Druck()
    {
        static Guid[] Ids(int count) => Enumerable.Range(0, count).Select(_ => Guid.NewGuid()).ToArray();
        static List<string> Delivery(IReadOnlyList<Guid> taskIds) =>
            new PrintDeliveryNotesValidator().Validate(new PrintDeliveryNotes(taskIds, true)).Errors.Select(error => error.ErrorMessage).ToList();
        static List<string> Slips(IReadOnlyList<Guid> taskIds) =>
            new PrintOrderSlipsValidator().Validate(new PrintOrderSlips(taskIds, false)).Errors.Select(error => error.ErrorMessage).ToList();

        Delivery(Ids(100)).Should().BeEmpty();
        Slips(Ids(100)).Should().BeEmpty();
        Delivery(Ids(101)).Should().Equal("Höchstens 100 Bestellungen je Druck; bitte in mehreren Schritten drucken.");
        Slips(Ids(101)).Should().Equal("Höchstens 100 Bestellungen je Druck; bitte in mehreren Schritten drucken.");
    }

    [Fact]
    public void Die_Auswahl_braucht_mindestens_eine_Etappe_ohne_Wiederholung()
    {
        var taskId = Guid.NewGuid();
        static List<string> Errors(IReadOnlyList<Guid> taskIds) =>
            new PrintDeliveryNotesValidator().Validate(new PrintDeliveryNotes(taskIds, false)).Errors.Select(error => error.ErrorMessage).ToList();

        Errors([]).Should().Equal("Bitte mindestens eine Bestellung anhaken.");
        Errors(null!).Should().Equal("Bitte mindestens eine Bestellung anhaken.");
        Errors([taskId, Guid.Empty]).Should().Equal("Die Zeile nennt keine Bestellung.");
        Errors([taskId, Guid.NewGuid(), taskId]).Should().Equal("Eine Bestellung kommt mehrfach vor.");
        new PrintOrderSlipsValidator().Validate(new PrintOrderSlips([], true)).Errors.Select(error => error.ErrorMessage)
            .Should().Equal("Bitte mindestens eine Bestellung anhaken.");
    }

    // ---- Hinweise je Etappe -------------------------------------------------------------------

    [Fact]
    public async Task Hinweise_tragen_die_Kennung_der_Etappe_und_gemeinsame_stehen_einmal()
    {
        var (_, first, second, third) = await SeedThreeAsync();
        Builder.CommonWarnings.Add("Das Drucklayout ist nicht angeschlossen; das Papier hat keinen Briefkopf.");
        Builder.TaskWarnings[second.Id] = ["Die Systemverwaltung ist nicht angeschlossen; der Lieferschein zeigt die gelieferte Menge."];
        Builder.Unresolved[first.Id] = ["KUNDE"];
        Builder.Unresolved[third.Id] = ["KUNDE", "DATUM"];

        var result = await PrintDeliveryNotesAsync(false, null, first.Id.Value, second.Id.Value, third.Id.Value);

        result.Value.Warnings.Should().Equal(
            "Das Drucklayout ist nicht angeschlossen; das Papier hat keinen Briefkopf.",
            "305-00012-M2: Die Systemverwaltung ist nicht angeschlossen; der Lieferschein zeigt die gelieferte Menge.");
        result.Value.Unresolved.Should().Equal("KUNDE", "DATUM");
    }

    /// <summary>
    /// Nachprüfung W4: Die Hinweise nennen die Etappe so, wie die Liste der Maske sie zeigt. Die Liste
    /// «Auftragsscheine drucken» schreibt «A» vor die Nummer der Etappe
    /// (<c>P/usp_ORDE_GetOrderPaperList.sql:66</c>), die Liste «Materialschein drucken» «M»
    /// (<c>P/usp_WARE_GetOrderTaskDeliveryNoteList.sql:46</c>).
    /// </summary>
    [Fact]
    public async Task Hinweise_der_Auftragsscheine_tragen_die_Kennung_ihrer_Liste()
    {
        var (_, first, second, third) = await SeedThreeAsync(status: 25);
        Builder.TaskWarnings[second.Id] = ["Adressen, Benutzer und Ressourcen sind nicht angeschlossen; Namen und Anschriften fehlen auf dem Papier."];

        var slips = await PrintOrderSlipsAsync(false, null, first.Id.Value, second.Id.Value, third.Id.Value);
        var notes = await PrintDeliveryNotesAsync(false, null, first.Id.Value, second.Id.Value, third.Id.Value);

        slips.Value.Warnings.Should().Equal(
            "305-00012-A2: Adressen, Benutzer und Ressourcen sind nicht angeschlossen; Namen und Anschriften fehlen auf dem Papier.");
        notes.Value.Warnings.Should().Equal(
            "305-00012-M2: Adressen, Benutzer und Ressourcen sind nicht angeschlossen; Namen und Anschriften fehlen auf dem Papier.");
    }

    [Fact]
    public async Task V04_Scheitert_ein_Auftragsschein_nennt_der_Fehler_die_Kennung_der_Liste()
    {
        var (_, first, second, _) = await SeedThreeAsync(status: 25);
        Builder.Failing.Add(second.Id);

        var result = await PrintOrderSlipsAsync(true, null, first.Id.Value, second.Id.Value);

        result.Errors.Should().ContainSingle().Which.Message
            .Should().Be("305-00012-A2: Das PDF lässt sich nicht erstellen: Bild ungültig.");
        first.Status.Should().Be(25, "ohne PDF ist nichts vermerkt");
        Tasks.Updates.Should().Be(0);
    }

    [Theory]
    [InlineData(OrderPaperKind.OrderSlip, "305-00012-A7")]
    [InlineData(OrderPaperKind.DeliveryNote, "305-00012-M7")]
    [InlineData(OrderPaperKind.PickingSlip, "305-00012-M7")]
    public void Die_Kennung_folgt_der_Papierart(OrderPaperKind kind, string expected)
    {
        PaperListSupport.Label(kind, 30_500_012, 7).Should().Be(expected);
        PaperListSupport.Label(30_500_012, 7).Should().Be("305-00012-M7", "«Materialschein bearbeiten» nennt den Materialschein");
    }

    // ---- L-12: fester Bereich auch beim Druck -------------------------------------------------

    [Fact]
    public async Task L12_Auftragsscheine_fremder_Bereiche_werden_uebergangen()
    {
        var order = await AddOrderAsync(30_500_012);
        var own = await AddTaskAsync(order, 1, status: 25, departmentId: Zurich);
        var foreign = await AddTaskAsync(order, 2, status: 25, departmentId: Bern);
        var none = await AddTaskAsync(order, 3, status: 25);
        var ownToo = await AddTaskAsync(order, 4, status: 25, departmentId: Zurich);
        Users.Departments[Anna] = Zurich;

        var result = await PrintOrderSlipsAsync(true, null, own.Id.Value, foreign.Id.Value, none.Id.Value, ownToo.Id.Value);

        result.IsSuccess.Should().BeTrue();
        FakePaperBuilder.Text(result.Value.Content).Should().Be("[305-00012-A1][305-00012-A4]");
        result.Value.Warnings.Should().Equal(
            "2 Bestellungen gehören nicht zu Ihrem Bereich; sie wurden übergangen.",
            "305-00012-A1: Als gedruckt vermerkt: Bestellung 1 mit Status 26.",
            "305-00012-A4: Als gedruckt vermerkt: Bestellung 4 mit Status 26.");
        own.Status.Should().Be(26);
        ownToo.Status.Should().Be(26);
        foreign.Status.Should().Be(25);
        none.Status.Should().Be(25);
    }

    [Fact]
    public async Task L12_Administratoren_und_Benutzer_ohne_Bereich_drucken_alle_Bereiche()
    {
        var order = await AddOrderAsync(30_500_012);
        var zurich = await AddTaskAsync(order, 1, status: 25, departmentId: Zurich);
        var bern = await AddTaskAsync(order, 2, status: 25, departmentId: Bern);

        var withoutDepartment = await PrintOrderSlipsAsync(false, null, zurich.Id.Value, bern.Id.Value);
        Users.Departments[Anna] = Zurich;
        var administrator = await PrintOrderSlipsAsync(
            false,
            Administrator(PaperListPermissions.OrderSlipsView),
            zurich.Id.Value,
            bern.Id.Value);

        withoutDepartment.Value.PageCount.Should().Be(2);
        administrator.Value.PageCount.Should().Be(2);
    }

    /// <summary>L-12 gilt nur für «Auftragsscheine drucken»; Lieferscheine kennen keinen festen Bereich.</summary>
    [Fact]
    public async Task L12_Lieferscheine_kennen_keinen_festen_Bereich()
    {
        var order = await AddOrderAsync(30_500_012);
        var bern = await AddMaterialTaskAsync(order, 1, departmentId: Bern);
        Users.Departments[Anna] = Zurich;

        var result = await PrintDeliveryNotesAsync(false, null, bern.Id.Value);

        result.IsSuccess.Should().BeTrue();
    }

    // ---- R-01: Rechte -------------------------------------------------------------------------

    [Fact]
    public async Task R01_Vorschau_verlangt_das_Leserecht_Drucken_das_Aenderungsrecht()
    {
        var (_, first, _, _) = await SeedThreeAsync(status: 25);
        var reader = User(PaperListPermissions.DeliveryNotesView, PaperListPermissions.OrderSlipsView);
        var other = User(PaperListPermissions.MaterialSlipsEdit, "order.orders.edit");

        (await PrintDeliveryNotesAsync(false, reader, first.Id.Value)).IsSuccess.Should().BeTrue();
        (await PrintOrderSlipsAsync(false, reader, first.Id.Value)).IsSuccess.Should().BeTrue();
        Missing(await PrintDeliveryNotesAsync(true, reader, first.Id.Value)).Should().Be("order.deliverynotes.edit");
        Missing(await PrintOrderSlipsAsync(true, reader, first.Id.Value)).Should().Be("order.orderslips.edit");
        Missing(await PrintDeliveryNotesAsync(false, other, first.Id.Value)).Should().Be("order.deliverynotes.view");
        Missing(await PrintOrderSlipsAsync(false, other, first.Id.Value)).Should().Be("order.orderslips.view");
        first.Status.Should().Be(25);
        Tasks.Updates.Should().Be(0);
    }

    private static object Missing(IResultBase result) =>
        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>().Which.Metadata["permission"];
}
