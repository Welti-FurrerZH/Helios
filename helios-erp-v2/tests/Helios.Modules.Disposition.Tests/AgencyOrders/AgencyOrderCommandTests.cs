using FluentAssertions;
using FluentResults;
using Helios.Modules.Disposition.Application.AgencyOrders;
using Helios.Modules.Disposition.Application.Common;
using Helios.Modules.Disposition.Application.Common.Ports;
using Helios.Modules.Disposition.Domain.AgencyOrders;
using Helios.Modules.Disposition.Domain.Rules;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Printing;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Disposition.Tests.AgencyOrders;

/// <summary>«Speichern», «PDF anzeigen» und «E-Mail senden» der Maske «Agentur Bestellung» (Entwurf Disposition 5.5; R-41 bis R-44).</summary>
public sealed class AgencyOrderCommandTests
{
    private static readonly Guid TaskA = Guid.Parse("d5000000-0000-4000-8000-0000000000f1");
    private static readonly Guid TaskB = Guid.Parse("d5000000-0000-4000-8000-0000000000f2");

    private static string RuleOf(IError error) => (string)error.Metadata[BusinessRuleError.RuleMetadataKey];

    private static SaveAgencyOrderHandler SaveHandler(AgencyScene scene, ICurrentUser user) =>
        new(scene.Loader, scene.Orders, scene.Directory, scene.Names, user);

    private static BuildAgencyOrderPdfHandler PdfHandler(AgencyScene scene, ICurrentUser user) =>
        new(scene.Loader, scene.Orders, scene.Directory, scene.Names, scene.PdfBuilder(user), user);

    private static SendAgencyOrderHandler SendHandler(AgencyScene scene, ICurrentUser user, AgencyOrderMailSettings? settings = null) =>
        new(scene.Loader, scene.Orders, scene.Directory, scene.Names, scene.Assignments, scene.PdfBuilder(user), scene.Mail, settings ?? AgencyOrderMailSettings.Default, scene.Clock, user);

    /// <summary>Adecco mit einem Mitarbeiter auf zwei Etappen und einem Fahrzeug auf der ersten.</summary>
    private static (AgencyScene Scene, DispoAgencyAssignment First, DispoAgencyAssignment Second) SceneWithResources()
    {
        var scene = AgencyScene.Create();
        var worker = scene.Resource(AgencyScene.Adecco, 7, "Keller Urs");
        var truck = scene.Resource(AgencyScene.Adecco, 31, "31 Lieferwagen", DispoResourceKinds.AgencyVehicle);
        var first = scene.Assign(worker, TaskA, remarks: "Bitte Sicherheitsschuhe");
        scene.Assign(truck, TaskA, kind: DispoResourceKinds.AgencyVehicle);
        var second = scene.Assign(worker, TaskB, orderNumber: 30000020, taskNumber: 2, time: "17:00-19:00");
        return (scene, first, second);
    }

    // --- Speichern --------------------------------------------------------------------

    [Fact]
    public async Task Speichern_legt_die_Bestellung_mit_Bemerkungen_und_Papieren_an()
    {
        var (scene, first, _) = SceneWithResources();

        var result = await SaveHandler(scene, AgencyTestUser.Dispatcher()).Handle(
            new SaveAgencyOrder(AgencyScene.Adecco, AgencyScene.Day, AgencyScene.Zurich, null, "<p>Treffpunkt <em>Rampe 3</em></p>", [TaskA]),
            CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        var order = scene.Orders.Orders.Should().ContainSingle().Subject;
        result.Value.Should().Be(order.Id.Value);
        order.Status.Should().Be(AgencyOrderRules.Ready);
        order.Remarks.Should().Contain("Rampe 3");
        order.Papers.Select(paper => (paper.TaskId, paper.Label, paper.IsIncluded)).Should().BeEquivalentTo(
            [(TaskA, "300-00012-A1", true), (TaskB, "300-00020-A2", false)]);
        order.Papers.Single(paper => paper.TaskId == TaskA).OrderId.Should().Be(first.OrderId);
    }

    [Fact]
    public async Task Speichern_aendert_eine_bestehende_Bestellung_nur_mit_passender_Versionsmarke()
    {
        var (scene, _, _) = SceneWithResources();
        var handler = SaveHandler(scene, AgencyTestUser.Dispatcher());
        await handler.Handle(new SaveAgencyOrder(AgencyScene.Adecco, AgencyScene.Day, AgencyScene.Zurich, null, "<p>eins</p>", []), CancellationToken.None);
        var order = scene.Orders.Orders.Single();

        var withoutVersion = await handler.Handle(new SaveAgencyOrder(AgencyScene.Adecco, AgencyScene.Day, AgencyScene.Zurich, null, "<p>zwei</p>", []), CancellationToken.None);
        var wrongVersion = await handler.Handle(new SaveAgencyOrder(AgencyScene.Adecco, AgencyScene.Day, AgencyScene.Zurich, order.Version + 1, "<p>zwei</p>", []), CancellationToken.None);
        var rightVersion = await handler.Handle(new SaveAgencyOrder(AgencyScene.Adecco, AgencyScene.Day, AgencyScene.Zurich, order.Version, "<p>zwei</p>", [TaskB]), CancellationToken.None);

        withoutVersion.Errors[0].Should().BeOfType<ConflictError>("jemand anderes hat die Bestellung inzwischen angelegt");
        wrongVersion.Errors[0].Should().BeOfType<ConflictError>();
        rightVersion.IsSuccess.Should().BeTrue();
        scene.Orders.Orders.Should().ContainSingle();
        order.Remarks.Should().Contain("zwei");
        order.Papers.Single(paper => paper.TaskId == TaskB).IsIncluded.Should().BeTrue();
    }

    [Fact]
    public async Task Speichern_lehnt_ein_Papier_ab_das_zu_keiner_Etappe_der_Bestellung_gehoert()
    {
        var (scene, _, _) = SceneWithResources();

        var result = await SaveHandler(scene, AgencyTestUser.Dispatcher()).Handle(
            new SaveAgencyOrder(AgencyScene.Adecco, AgencyScene.Day, AgencyScene.Zurich, null, string.Empty, [Guid.NewGuid()]), CancellationToken.None);

        result.IsFailed.Should().BeTrue();
        RuleOf(result.Errors[0]).Should().Be(AgencyOrderSupport.UnknownPaperRule);
        scene.Orders.Orders.Should().BeEmpty();
    }

    [Fact]
    public async Task Speichern_ohne_Ressourcen_und_ohne_Bestellung_ist_nicht_moeglich()
    {
        var scene = AgencyScene.Create();

        var result = await SaveHandler(scene, AgencyTestUser.Dispatcher()).Handle(
            new SaveAgencyOrder(AgencyScene.Adecco, AgencyScene.Day, AgencyScene.Zurich, null, string.Empty, []), CancellationToken.None);

        RuleOf(result.Errors[0]).Should().Be(AgencyOrderSupport.NoResourcesRule);
    }

    [Fact]
    public async Task Speichern_verlangt_das_Aenderungsrecht_und_eine_bekannte_Agentur()
    {
        var (scene, _, _) = SceneWithResources();
        var command = new SaveAgencyOrder(AgencyScene.Adecco, AgencyScene.Day, AgencyScene.Zurich, null, string.Empty, []);

        var readOnly = await SaveHandler(scene, new AgencyTestUser(DispositionPermissions.AgencyOrdersView)).Handle(command, CancellationToken.None);
        var unknown = await SaveHandler(scene, AgencyTestUser.Dispatcher()).Handle(command with { AgencyId = Guid.NewGuid() }, CancellationToken.None);

        readOnly.Errors[0].Should().BeOfType<ForbiddenError>();
        unknown.Errors[0].Should().BeOfType<NotFoundError>();
        scene.Orders.Orders.Should().BeEmpty();
    }

    [Fact]
    public void Speichern_prueft_Pflichtangaben_und_Laengen()
    {
        var validator = new SaveAgencyOrderValidator();

        validator.Validate(new SaveAgencyOrder(Guid.Empty, default, Guid.Empty, null, string.Empty, [])).Errors.Should().HaveCount(3);
        validator.Validate(new SaveAgencyOrder(AgencyScene.Adecco, AgencyScene.Day, AgencyScene.Zurich, null, new string('x', AgencyOrder.RemarksMaxLength + 1), [])).IsValid.Should().BeFalse();
        validator.Validate(new SaveAgencyOrder(AgencyScene.Adecco, AgencyScene.Day, AgencyScene.Zurich, null, "<p>Text</p>", [TaskA])).IsValid.Should().BeTrue();
    }

    // --- PDF --------------------------------------------------------------------------

    [Fact]
    public async Task Das_Bestell_PDF_traegt_Anschrift_Sachbearbeiter_und_je_Etappe_die_Ressourcen_R41()
    {
        var (scene, _, _) = SceneWithResources();
        var saved = AgencyOrder.Create(AgencyOrderId.New(), AgencyScene.Adecco, AgencyScene.Day, AgencyScene.Zurich);
        saved.ChangeRemarks("<p>Treffpunkt Rampe 3</p>");
        scene.Orders.Orders.Add(saved);

        var result = await PdfHandler(scene, AgencyTestUser.Dispatcher()).Handle(new BuildAgencyOrderPdf(AgencyScene.Adecco, AgencyScene.Day, AgencyScene.Zurich), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value.FileName.Should().Be("Agenturbestellung-Adecco-30.11.2026.pdf");
        result.Value.PageCount.Should().Be(1);
        result.Value.Warnings.Should().ContainSingle().Which.Should().Contain("Drucklayout");
        var document = scene.Renderer.Document!;
        document.Address!.Lines.Should().Equal("Adecco", "Hans Muster", "Bahnhofstrasse 1", "8001 Zürich");
        document.Info.Should().Equal(
            new PrintInfoLine("Einsatztag", "30.11.2026"),
            new PrintInfoLine("Bereich", "Umzug Zürich"),
            new PrintInfoLine("Sachbearbeiter", "Dora Disponentin"),
            new PrintInfoLine("Telefon", "044 111 11 11"),
            new PrintInfoLine("E-Mail", "dora@welti.example"));
        document.Blocks.OfType<PrintHeading>().Select(heading => heading.Text).Should().Equal(
            "Agenturbestellung für Montag, 30.11.2026", "Auftrag 300-00012-A1", "Mitarbeiter", "Fahrzeuge", "Auftrag 300-00020-A2", "Mitarbeiter");
        document.Blocks.OfType<PrintRichText>().Should().ContainSingle().Which.RichText.Should().Contain("Treffpunkt Rampe 3");
        var facts = document.Blocks.OfType<PrintKeyValues>().First().Lines;
        facts.Should().Equal(
            new PrintInfoLine("Dossier", "123.26.11.001"),
            new PrintInfoLine("Ladeadresse", "8000 Zürich, Hauptstrasse 9, 3. Stock, Muster AG, Muster Max"),
            new PrintInfoLine("Abladeadresse", "6300 Zug, Seeweg 4, Meier Anna"));
        var employees = document.Blocks.OfType<PrintTable>().First();
        employees.Columns.Select(column => column.Header).Should().Equal("Nr.", "Name", "Funktion", "Zeit / Standort", "Dauer", "Bemerkung");
        employees.Rows.Should().ContainSingle().Which.Cells.Should().Equal("7", "Keller Urs", "Packer", "07:00 / Depot Nord", "09:30", "Bitte Sicherheitsschuhe");
        var vehicles = document.Blocks.OfType<PrintTable>().ElementAt(1);
        vehicles.Rows.Should().ContainSingle().Which.Cells.Should().Equal("31", "31 Lieferwagen", "07:00", "09:30", string.Empty);
    }

    [Fact]
    public async Task Das_PDF_aendert_nichts_und_verlangt_Leserecht_und_Ressourcen()
    {
        var (scene, _, _) = SceneWithResources();
        var query = new BuildAgencyOrderPdf(AgencyScene.Adecco, AgencyScene.Day, AgencyScene.Zurich);

        var forbidden = await PdfHandler(scene, new AgencyTestUser()).Handle(query, CancellationToken.None);
        var empty = await PdfHandler(scene, AgencyTestUser.Dispatcher()).Handle(query with { AgencyId = AgencyScene.Manpower }, CancellationToken.None);
        var built = await PdfHandler(scene, new AgencyTestUser(DispositionPermissions.AgencyOrdersView, DispositionPermissions.Administrator)).Handle(query, CancellationToken.None);

        forbidden.Errors[0].Should().BeOfType<ForbiddenError>();
        RuleOf(empty.Errors[0]).Should().Be(AgencyOrderSupport.NoResourcesRule);
        built.IsSuccess.Should().BeTrue();
        scene.Orders.Orders.Should().BeEmpty("«PDF anzeigen» legt keine Bestellung an");
        scene.Mail.Sent.Should().BeEmpty();
    }

    [Fact]
    public async Task Ein_nicht_darstellbares_Dokument_ist_eine_verstaendliche_Meldung()
    {
        var (scene, _, _) = SceneWithResources();
        scene.Renderer.Fails = true;

        var result = await PdfHandler(scene, AgencyTestUser.Dispatcher()).Handle(new BuildAgencyOrderPdf(AgencyScene.Adecco, AgencyScene.Day, AgencyScene.Zurich), CancellationToken.None);

        RuleOf(result.Errors[0]).Should().Be(AgencyOrderSupport.NotPrintableRule);
    }

    // --- Senden -----------------------------------------------------------------------

    [Fact]
    public async Task Senden_schickt_PDF_und_angekreuzte_Arbeitspapiere_an_den_Empfaenger_der_Agentur_R42()
    {
        var (scene, first, second) = SceneWithResources();
        var user = AgencyTestUser.Dispatcher();
        await SaveHandler(scene, user).Handle(new SaveAgencyOrder(AgencyScene.Adecco, AgencyScene.Day, AgencyScene.Zurich, null, "<p>Rampe 3</p>", [TaskA]), CancellationToken.None);
        var order = scene.Orders.Orders.Single();

        var result = await SendHandler(scene, user, new AgencyOrderMailSettings("Welti-Furrer")).Handle(
            new SendAgencyOrder(AgencyScene.Adecco, AgencyScene.Day, AgencyScene.Zurich, order.Version), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().BeEquivalentTo(new AgencyOrderSent(order.Id.Value, AgencyOrderRules.Sent, "Versendet am 26.11.2026 14:05", ["Das Drucklayout ist nicht angeschlossen; die Bestellung hat keinen Briefkopf."]));
        var mail = scene.Mail.Sent.Should().ContainSingle().Subject;
        mail.To.Should().Equal("dispo@adecco.example");
        mail.From.Should().BeEmpty("Vorgabe: Absender des Servers");
        mail.ReplyTo.Should().Be("dora@welti.example");
        mail.Subject.Should().Be("Agenturbestellung Welti-Furrer vom 30.11.2026");
        mail.HtmlBody.Should().Contain("Bitte die Bestellung bestätigen.").And.Contain("Dora Disponentin").And.NotContain("[[");
        mail.Attachments.Select(attachment => attachment.FileName).Should().Equal(
            "Agenturbestellung-Adecco-30.11.2026.pdf", $"OrderSlip-{TaskA:N}.pdf", $"DeliveryNote-{TaskA:N}.pdf");
        mail.Attachments.Should().OnlyContain(attachment => attachment.ContentType == "application/pdf");
        scene.Assignments.BuiltPapers.Should().Equal((first.OrderId, TaskA, DispoPaperKind.OrderSlip), (first.OrderId, TaskA, DispoPaperKind.DeliveryNote));
        order.Status.Should().Be(AgencyOrderRules.Sent);
        order.SentByUserId.Should().Be(AgencyTestUser.UserGuid);
        var link = scene.Assignments.Links.Should().ContainSingle().Subject;
        link.AgencyOrderId.Should().Be(order.Id.Value);
        link.AssignmentIds.Should().HaveCount(3).And.Contain([first.Assignment.Id, second.Assignment.Id]);
    }

    [Fact]
    public async Task Senden_ohne_gespeicherte_Bestellung_legt_sie_erst_nach_dem_Versand_an_S1()
    {
        var (scene, _, _) = SceneWithResources();
        var ordersWhileBuilding = -1;
        scene.Assignments.BeforePaper = () => ordersWhileBuilding = scene.Orders.Orders.Count;

        var result = await SendHandler(scene, AgencyTestUser.Dispatcher()).Handle(new SendAgencyOrder(AgencyScene.Adecco, AgencyScene.Day, AgencyScene.Zurich, null), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value.IsSent.Should().BeTrue();
        ordersWhileBuilding.Should().Be(-1, "ohne gespeicherte Bestellung ist kein Arbeitspapier angekreuzt");
        scene.Mail.Sent.Single().Attachments.Should().ContainSingle();
        scene.Mail.Sent.Single().Subject.Should().Be("Agenturbestellung vom 30.11.2026");
        var order = scene.Orders.Orders.Should().ContainSingle().Subject;
        order.Papers.Should().HaveCount(2).And.OnlyContain(paper => !paper.IsIncluded);
        scene.Assignments.Links.Single().AgencyOrderId.Should().Be(order.Id.Value);
    }

    [Fact]
    public async Task Beim_Holen_der_Arbeitspapiere_liegen_keine_eigenen_Aenderungen_offen_S1()
    {
        var (scene, _, _) = SceneWithResources();
        var user = AgencyTestUser.Dispatcher();
        await SaveHandler(scene, user).Handle(new SaveAgencyOrder(AgencyScene.Adecco, AgencyScene.Day, AgencyScene.Zurich, null, string.Empty, [TaskA, TaskB]), CancellationToken.None);
        var order = scene.Orders.Orders.Single();
        var updatesBefore = scene.Orders.Updates;
        var statusWhileBuilding = new List<int>();
        scene.Assignments.BeforePaper = () =>
        {
            statusWhileBuilding.Add(order.Status);
            scene.Orders.Updates.Should().Be(updatesBefore);
        };

        await SendHandler(scene, user).Handle(new SendAgencyOrder(AgencyScene.Adecco, AgencyScene.Day, AgencyScene.Zurich, order.Version), CancellationToken.None);

        statusWhileBuilding.Should().HaveCount(4).And.OnlyContain(status => status == AgencyOrderRules.Ready);
        scene.Mail.Sent.Single().Attachments.Should().HaveCount(5);
    }

    [Fact]
    public async Task Ein_gescheiterter_Versand_wird_als_Status_9_gespeichert_und_nicht_nachgemeldet_R43()
    {
        var (scene, _, _) = SceneWithResources();
        scene.Mail.FailWith = "Der Mailserver hat die Mail abgelehnt.";

        var result = await SendHandler(scene, AgencyTestUser.Dispatcher()).Handle(new SendAgencyOrder(AgencyScene.Adecco, AgencyScene.Day, AgencyScene.Zurich, null), CancellationToken.None);

        result.IsSuccess.Should().BeTrue("der Befehl gelingt, damit der Fehlerstatus gespeichert wird (F-08)");
        result.Value.Status.Should().Be(AgencyOrderRules.Failed);
        result.Value.IsSent.Should().BeFalse();
        result.Value.SendNote.Should().Be("Fehler: Der Mailserver hat die Mail abgelehnt.");
        scene.Orders.Orders.Single().Status.Should().Be(AgencyOrderRules.Failed);
        scene.Assignments.Links.Should().BeEmpty();
    }

    [Fact]
    public async Task Fehlt_ein_Arbeitspapier_geht_die_Mail_mit_Warnung_trotzdem()
    {
        var (scene, _, _) = SceneWithResources();
        var user = AgencyTestUser.Dispatcher();
        await SaveHandler(scene, user).Handle(new SaveAgencyOrder(AgencyScene.Adecco, AgencyScene.Day, AgencyScene.Zurich, null, string.Empty, [TaskA]), CancellationToken.None);
        scene.Assignments.FailingPaperKind = DispoPaperKind.DeliveryNote;

        var result = await SendHandler(scene, user).Handle(
            new SendAgencyOrder(AgencyScene.Adecco, AgencyScene.Day, AgencyScene.Zurich, scene.Orders.Orders.Single().Version), CancellationToken.None);

        result.Value.IsSent.Should().BeTrue();
        result.Value.Warnings.Should().Contain(warning => warning.StartsWith("Lieferschein zu 300-00012-A1 liegt nicht bei"));
        scene.Mail.Sent.Single().Attachments.Should().HaveCount(2);
    }

    [Fact]
    public async Task Scheitert_die_Nachmeldung_gilt_der_Versand_trotzdem_S2()
    {
        var (scene, _, _) = SceneWithResources();
        scene.Assignments.LinkFails = true;

        var result = await SendHandler(scene, AgencyTestUser.Dispatcher()).Handle(new SendAgencyOrder(AgencyScene.Adecco, AgencyScene.Day, AgencyScene.Zurich, null), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value.IsSent.Should().BeTrue();
        result.Value.Warnings.Should().Contain(warning => warning.Contains("verknüpfen"));
    }

    [Fact]
    public async Task Senden_verlangt_einen_Empfaenger_und_mindestens_eine_Ressource_R44()
    {
        var (scene, _, _) = SceneWithResources();
        scene.Assign(scene.Resource(AgencyScene.Manpower, 3, "Fremd Fritz"), Guid.NewGuid());
        var handler = SendHandler(scene, AgencyTestUser.Dispatcher());

        var withoutRecipient = await handler.Handle(new SendAgencyOrder(AgencyScene.Manpower, AgencyScene.Day, AgencyScene.Zurich, null), CancellationToken.None);
        var withoutResources = await handler.Handle(new SendAgencyOrder(AgencyScene.Adecco, AgencyScene.Day.AddDays(1), AgencyScene.Zurich, null), CancellationToken.None);
        var unknownAgency = await handler.Handle(new SendAgencyOrder(Guid.NewGuid(), AgencyScene.Day, AgencyScene.Zurich, null), CancellationToken.None);

        RuleOf(withoutRecipient.Errors[0]).Should().Be(AgencyOrderSupport.NoRecipientRule);
        RuleOf(withoutResources.Errors[0]).Should().Be(AgencyOrderSupport.NoResourcesRule);
        unknownAgency.Errors[0].Should().BeOfType<NotFoundError>();
        scene.Mail.Sent.Should().BeEmpty();
        scene.Orders.Orders.Should().BeEmpty("nichts wurde versucht, also bleibt auch kein Fehlerstatus");
    }

    [Fact]
    public async Task Senden_prueft_Recht_Bereich_und_Versionsmarke()
    {
        var (scene, _, _) = SceneWithResources();
        var command = new SendAgencyOrder(AgencyScene.Adecco, AgencyScene.Day, AgencyScene.Zurich, 99);

        var readOnly = await SendHandler(scene, new AgencyTestUser(DispositionPermissions.AgencyOrdersView)).Handle(command, CancellationToken.None);
        var otherDepartment = await SendHandler(scene, AgencyTestUser.Dispatcher()).Handle(command with { DepartmentId = AgencyScene.Basel }, CancellationToken.None);
        var staleVersion = await SendHandler(scene, AgencyTestUser.Dispatcher()).Handle(command, CancellationToken.None);

        readOnly.Errors[0].Should().BeOfType<ForbiddenError>();
        otherDepartment.Errors[0].Should().BeOfType<ForbiddenError>();
        staleVersion.Errors[0].Should().BeOfType<ConflictError>();
        scene.Mail.Sent.Should().BeEmpty();
    }

    [Fact]
    public async Task Ein_unbekannter_Platzhalter_im_Mail_Text_verhindert_den_Versand()
    {
        var (scene, _, _) = SceneWithResources();
        var contact = scene.Directory.Contacts.Single(entry => entry.Id == AgencyScene.Adecco);
        scene.Directory.Contacts.Remove(contact);
        scene.Directory.Contacts.Add(contact with { MailText = "Guten Tag [[Anrede]]\n[[Sachbearbeiter]]" });

        var result = await SendHandler(scene, AgencyTestUser.Dispatcher()).Handle(new SendAgencyOrder(AgencyScene.Adecco, AgencyScene.Day, AgencyScene.Zurich, null), CancellationToken.None);

        RuleOf(result.Errors[0]).Should().Be(AgencyOrderSupport.PlaceholdersRule);
        result.Errors[0].Message.Should().Contain("[[Anrede]]");
        scene.Mail.Sent.Should().BeEmpty();
    }

    // --- Mail (reine Funktionen) --------------------------------------------------------

    [Fact]
    public void Der_Betreff_nennt_Firma_und_Datum_und_bleibt_einzeilig()
    {
        AgencyOrderMailComposer.Subject("Welti-Furrer", AgencyScene.Day).Should().Be("Agenturbestellung Welti-Furrer vom 30.11.2026");
        AgencyOrderMailComposer.Subject(" Welti\r\nFurrer ", AgencyScene.Day).Should().Be("Agenturbestellung Welti Furrer vom 30.11.2026");
        AgencyOrderMailComposer.Subject(null, AgencyScene.Day).Should().Be("Agenturbestellung vom 30.11.2026");
        AgencyOrderMailComposer.Subject(new string('x', 400), AgencyScene.Day).Length.Should().Be(AgencyOrderMailComposer.SubjectMaxLength);
    }

    [Fact]
    public void Der_Text_der_Mail_kommt_aus_dem_Mail_Text_der_Agentur_und_wird_maskiert()
    {
        var body = AgencyOrderMailComposer.Body("Hallo <Team>\n[[Sachbearbeiter]]", "Dora & Co");

        body.Unresolved.Should().BeEmpty();
        body.UsedFallback.Should().BeFalse();
        body.Html.Should().Contain("Hallo &lt;Team&gt;").And.Contain("Dora &amp; Co").And.StartWith("<!DOCTYPE html>");
    }

    [Fact]
    public void Ohne_Mail_Text_traegt_die_Mail_einen_festen_Satz_und_ohne_Namen_entfaellt_der_Platzhalter()
    {
        var empty = AgencyOrderMailComposer.Body("  ", "Dora");
        var withoutName = AgencyOrderMailComposer.Body("Gruss [[Sachbearbeiter]]", null);

        empty.UsedFallback.Should().BeTrue();
        empty.Html.Should().Contain(AgencyOrderMailComposer.FallbackText);
        withoutName.Unresolved.Should().BeEmpty();
        withoutName.Html.Should().Contain("Gruss").And.NotContain("[[");
    }

    [Fact]
    public void Der_Absender_ist_der_Server_mit_Antwort_an_den_Benutzer_oder_der_Benutzer_selbst()
    {
        AgencyOrderMailComposer.Sender(AgencyOrderMailSettings.Default, " dora@welti.example ").Should().Be(new AgencyOrderMailSender(string.Empty, "dora@welti.example"));
        AgencyOrderMailComposer.Sender(new AgencyOrderMailSettings(SendAsUser: true), "dora@welti.example").Should().Be(new AgencyOrderMailSender("dora@welti.example", null));
        AgencyOrderMailComposer.Sender(new AgencyOrderMailSettings(SendAsUser: true), " ").Should().Be(new AgencyOrderMailSender(string.Empty, null));
    }
}
