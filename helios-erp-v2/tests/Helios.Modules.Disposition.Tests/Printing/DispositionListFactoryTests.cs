using FluentAssertions;
using Helios.Modules.Disposition.Application.Printing;
using Helios.Shared.Application.Printing;

namespace Helios.Modules.Disposition.Tests.Printing;

/// <summary>Die Fabriken der Drucklisten: Filter, Reihenfolge, Gruppen und Spalten je Liste (Entwurf 5.6).</summary>
public sealed class DispositionListFactoryTests
{
    // ------------------------------------------------------------------------------------
    // Schreibweisen und gemeinsames Druckbild
    // ------------------------------------------------------------------------------------

    [Theory]
    [InlineData(30000001, "300-00001")]
    [InlineData(1200042, "12-00042")]
    [InlineData(0, "")]
    public void Auftragsnummer_wie_in_der_Oberflaeche(int number, string expected) =>
        DispositionListFormat.OrderNumber(number).Should().Be(expected);

    [Theory]
    [InlineData(1232611001L, "123.26.11.001")]
    [InlineData(2026303L, "202.63.03")]
    [InlineData(12345L, "12345")]
    [InlineData(0L, "")]
    public void Dossiernummer_wie_in_der_Oberflaeche(long number, string expected) =>
        DispositionListFormat.DossierNumber(number).Should().Be(expected);

    [Fact]
    public void Dauer_in_Stunden_und_Dateiname()
    {
        DispositionListFormat.Hours(new TimeOnly(7, 0), new TimeOnly(15, 30)).Should().Be("8.5");
        DispositionListFormat.Hours(new TimeOnly(7, 0), null).Should().BeEmpty();
        DispositionListFormat.Hours(new TimeOnly(17, 0), new TimeOnly(7, 0)).Should().BeEmpty();
        DispositionListFormat.FileName("Lade- / Abladeliste", PrintSample.Day, PrintSample.Day.AddDays(2))
            .Should().Be("Lade-Abladeliste-2026-11-26_2026-11-28.pdf");
        DispositionListFormat.FileName("Disposition definitiv", PrintSample.Day, null).Should().Be("Disposition-definitiv-2026-11-26.pdf");
        DispositionListFormat.DateWithWeekday(PrintSample.Day).Should().Be("Donnerstag, 26.11.2026");
    }

    [Fact]
    public void Jede_Liste_hat_Titel_Kopfzeile_Fusszeile_mit_Seitenzahl_und_keinen_Briefkopf()
    {
        foreach (var kind in DispositionLists.All)
        {
            var data = PrintSample.Data(kind) with { Notes = ["Der Auftrag ist nicht angeschlossen."] };

            var list = DispositionListFactory.Build(data);

            var document = list.Document;
            document.Blocks[0].Should().BeOfType<PrintHeading>().Which.Level.Should().Be(1);
            document.Title.Should().Be(((PrintHeading)document.Blocks[0]).Text);
            var head = document.Blocks[1].Should().BeOfType<PrintRichText>().Which.RichText;
            head.Should().Contain("Bereich: 300 Umzug").And.Contain("Gedruckt: 26.11.2026 14:05");
            document.Blocks[2].Should().BeOfType<PrintRichText>().Which.RichText.Should().Contain("Hinweis: Der Auftrag ist nicht angeschlossen.");
            document.Letterhead.Should().NotBeNull();
            document.Letterhead!.Logo.Should().BeNull();
            document.Letterhead.HeaderRichText.Should().BeEmpty();
            document.Letterhead.ShowPageNumbers.Should().BeTrue();
            document.Letterhead.FooterRichText.Should().Contain("300 Umzug").And.Contain("26.11.2026 14:05");
            document.Address.Should().BeNull();
            list.FileName.Should().EndWith(".pdf");
            PrintSample.Tables(list).Should().NotBeEmpty();
            foreach (var table in PrintSample.Tables(list))
            {
                table.Rows.Should().NotBeEmpty("eine leere Liste sagt «Keine Einträge.»");
                table.Rows.Where(row => row.Style == PrintRowStyle.Normal)
                    .Should().OnlyContain(row => row.Cells.Count <= table.Columns.Count);
            }
        }
    }

    [Fact]
    public void Reihenfolge_der_Auswahl_wie_im_Original()
    {
        DispositionLists.All.Select(kind => (int)kind).Should().Equal(1, 5, 4, 2, 8, 9, 6, 7, 3);
        DispositionLists.Title(DispositionListKind.DefinitiveByResourceDay).Should().Be("Disposition definitiv Mitarbeiter/Fahrzeug Einsatz pro Tag");
        DispositionLists.All.Where(DispositionLists.UsesDateRange).Select(kind => (int)kind).Should().Equal(8, 7, 3);
        DispositionLists.All.Where(DispositionLists.UsesStaffMember).Should().Equal(DispositionListKind.DefinitiveByEmployee);
    }

    [Fact]
    public void Unbekannte_Liste_wird_abgelehnt()
    {
        var act = () => DispositionListFactory.Build(PrintSample.Data((DispositionListKind)99));

        act.Should().Throw<ArgumentOutOfRangeException>();
    }

    // ------------------------------------------------------------------------------------
    // Zellen einer Etappe
    // ------------------------------------------------------------------------------------

    [Fact]
    public void Zeilenkopf_Zeit_und_Angaben_einer_Etappe()
    {
        var task = PrintSample.Task(priority: 2) with
        {
            RecipientName = "Empfang AG",
            CustomerReference = "PO-77",
            CopiedFrom = "123.26.10.004/300-00009",
            LocationName = "Depot Nord",
            DispoRemarks = "Lift bestellt",
            Volume = "40 m3",
            Instructions = "Hintereingang",
            Addresses = [new ListAddress(1, "Alt AG", "Hans Muster", "Bahnhofstrasse 1", "8001", "Zürich"), new ListAddress(2, string.Empty, string.Empty, "Seeweg 2", "6300", "Zug")],
            Demand = [new ListDemand("Zügelmann", string.Empty, 2), new ListDemand("Chauffeur", "Kat. C", 1)],
        };

        DispositionListLayout.OrderCell(task, withState: true).Should().Be(
            "300-00001-M1, Muster AG (2), Empfang AG\nUmzug\nDossier-Nr.: 123.26.11.001\nReferenz-Nr.: PO-77\nKopie von: 123.26.10.004/300-00009\nStandort: Depot Nord\nStatus: disponiert");
        DispositionListLayout.TimeCell(task).Should().Be(
            "26.11.2026\nDepot: 07:00–17:00\nKunde: 08:00–16:00\nLadeadresse: Bahnhofstrasse 1, 8001 Zürich\nAbladeadresse: Seeweg 2, 6300 Zug");
        DispositionListLayout.DetailsCell(task).Should().Be(
            "Bedarf: 2 Zügelmann, 1 Chauffeur (Kat. C)\nDispo Bemerkungen: Lift bestellt\nVolumen: 40 m3\nInstruktionen: Hintereingang");
    }

    [Fact]
    public void Ressourcen_Fahrzeuge_zuerst_dann_nach_Reihenfolge_der_Funktion()
    {
        var task = PrintSample.Task();
        var assignments = new[]
        {
            PrintSample.Person("Zeller Urs", "Zügelmann", sort: 20),
            PrintSample.Person("Ammann Rolf", "Chauffeur", time: "06:30-12:00", leader: true, sort: 10),
            PrintSample.Vehicle("12 MAN"),
            PrintSample.Person("Wunsch Willi", "Zügelmann", scheduled: false, wish: true, sort: 20),
        };

        DispositionListLayout.ResourcesCell(assignments, task).Should().Be(
            "LKW 18 t: 12 MAN\nChauffeur: Ammann Rolf, 06:30–12:00 (Teamleiter)\nZügelmann: Wunsch Willi (Wunsch)\nZügelmann: Zeller Urs");
        DispositionListLayout.ResourcesCell([], task).Should().Be("keine Ressourcen");
    }

    // ------------------------------------------------------------------------------------
    // 1, 5, 4 Disposition Vorschlag
    // ------------------------------------------------------------------------------------

    [Fact]
    public void Vorschlag_Alles_zeigt_beide_Gruppen_in_der_Reihenfolge_der_Tafel()
    {
        var late = PrintSample.Task(order: 30000005, customer: "Ohne Priorität AG");
        var first = PrintSample.Task(order: 30000009, customer: "Wichtig AG", priority: 1, status: 15);
        var untimedToday = PrintSample.Task(order: 30000002, depot: null, customerTime: null, status: 15);
        var backlog = PrintSample.Task(order: 30000001, depot: null, customerTime: null, status: 15, date: PrintSample.Day.AddDays(-3));
        var data = PrintSample.Data(DispositionListKind.ProposalAll, late, first, untimedToday) with { UntimedTasks = [backlog, untimedToday] };

        var list = DispositionListFactory.Build(data);

        list.Document.Page.WidthMm.Should().Be(297, "vier breite Spalten stehen quer");
        PrintSample.Tables(list)[0].Columns.Select(column => column.Header).Should().Equal("Auftrag", "Datum, Zeit, Adressen", "Bedarf und Angaben", "Ressourcen");
        PrintSample.Groups(list).Should().Equal("Aufträge mit Zeitangaben (2)", "Aufträge ohne Zeitangaben (2)");
        PrintSample.DataRows(list).Select(row => row.Cells[0].Split(',')[0])
            .Should().Equal("300-00009-M1", "300-00005-M1", "300-00001-M1", "300-00002-M1");
        PrintSample.DataRows(list)[0].Cells[0].Should().EndWith("Status: offen");
        PrintSample.DataRows(list)[0].Cells[3].Should().Be("keine Ressourcen");
        list.Document.Title.Should().Be("Disposition Vorschlag vom 26.11.2026");
    }

    [Fact]
    public void Vorschlag_nur_mit_oder_nur_ohne_Zeitangaben()
    {
        var timed = PrintSample.Task(order: 30000005);
        var untimed = PrintSample.Task(order: 30000002, depot: null, customerTime: null, status: 15);

        var onlyTimed = DispositionListFactory.Build(PrintSample.Data(DispositionListKind.ProposalTimed, timed, untimed));
        var onlyUntimed = DispositionListFactory.Build(PrintSample.Data(DispositionListKind.ProposalUntimed, timed, untimed));

        PrintSample.Groups(onlyTimed).Should().Equal("Aufträge mit Zeitangaben (1)");
        PrintSample.Groups(onlyUntimed).Should().Equal("Aufträge ohne Zeitangaben (1)");
        PrintSample.Text(onlyTimed).Should().Contain("nur mit Zeitangaben").And.NotContain("300-00002");
        PrintSample.Text(onlyUntimed).Should().Contain("nur ohne Zeitangaben").And.NotContain("300-00005");
    }

    [Fact]
    public void Vorschlag_zeigt_die_Ausfaelle_mit_der_Art_der_Absenz()
    {
        var data = PrintSample.Data(DispositionListKind.ProposalAll) with
        {
            Absences =
            [
                new ListAbsence(true, "12 MAN", null, null, "Service"),
                new ListAbsence(false, "Zeller Urs", new TimeOnly(13, 0), new TimeOnly(17, 0), "Ferien"),
                new ListAbsence(false, "Ammann Rolf", null, null, string.Empty),
            ],
        };

        var list = DispositionListFactory.Build(data);

        list.Document.Blocks.OfType<PrintHeading>().Select(heading => heading.Text).Should().Contain("Ausfälle");
        var absences = PrintSample.Tables(list)[1];
        absences.Columns.Select(column => column.Header).Should().Equal("Ressource", "Zeit", "Art");
        absences.Rows.Select(row => string.Join("|", row.Cells)).Should().Equal(
            "Mitarbeiter",
            "Ammann Rolf|ganzer Tag|Ausfall",
            "Zeller Urs|13:00–17:00|Ferien",
            "Fahrzeuge",
            "12 MAN|ganzer Tag|Service");
    }

    [Fact]
    public void Ohne_Ausfaelle_keine_Tabelle_der_Ausfaelle()
    {
        var list = DispositionListFactory.Build(PrintSample.Data(DispositionListKind.ProposalAll));

        PrintSample.Tables(list).Should().HaveCount(1);
    }

    // ------------------------------------------------------------------------------------
    // 2 Disposition definitiv
    // ------------------------------------------------------------------------------------

    [Fact]
    public void Definitiv_nur_disponierte_Etappen_mit_Zeit_und_nur_disponierte_Zuteilungen()
    {
        var open = PrintSample.Task(order: 30000001, status: 15);
        var untimed = PrintSample.Task(order: 30000002, depot: null, customerTime: null);
        var afternoon = PrintSample.Task(
            order: 30000003,
            depot: "13:00-17:00",
            assignments: [PrintSample.Person("Zeller Urs"), PrintSample.Person("Wunsch Willi", scheduled: false, wish: true)]);
        var morning = PrintSample.Task(order: 30000004, depot: "06:00-12:00", status: 30);

        var list = DispositionListFactory.Build(PrintSample.Data(DispositionListKind.DefinitiveDay, open, untimed, afternoon, morning));

        PrintSample.Groups(list).Should().BeEmpty();
        PrintSample.DataRows(list).Select(row => row.Cells[0].Split(',')[0]).Should().Equal("300-00004-M1", "300-00003-M1");
        PrintSample.DataRows(list)[1].Cells[3].Should().Be("Zügelmann: Zeller Urs");
        PrintSample.DataRows(list)[0].Cells[0].Should().NotContain("Status:");
        list.Document.Title.Should().Be("Disposition definitiv vom 26.11.2026");
        list.FileName.Should().Be("Disposition-definitiv-2026-11-26.pdf");
    }

    // ------------------------------------------------------------------------------------
    // 3 Auftragsliste
    // ------------------------------------------------------------------------------------

    [Fact]
    public void Auftragsliste_gruppiert_nach_Zeit_und_sortiert_nach_Wahl()
    {
        var second = PrintSample.Task(order: 30000001, date: PrintSample.Day.AddDays(1), status: 15);
        var first = PrintSample.Task(order: 30000007, status: 30) with { Demand = [new ListDemand("Zügelmann", string.Empty, 3)], Volume = "20 m3" };
        var untimed = PrintSample.Task(order: 30000003, depot: null, customerTime: null, status: 15) with { DateTimeText = "nach Absprache" };
        var data = PrintSample.Data(DispositionListKind.OrderList, second, first, untimed) with { DateTo = PrintSample.Day.AddDays(6) };

        var byDate = DispositionListFactory.Build(data);
        var byNumber = DispositionListFactory.Build(data with { Sort = DispositionListSort.ByOrderNumber });

        PrintSample.Groups(byDate).Should().Equal("Aufträge mit Datum und Zeit Angaben (2)", "Aufträge ohne Zeit Angaben (1)");
        PrintSample.Tables(byDate)[0].Columns.Select(column => column.Header).Should().Equal("Auftrag", "Datum, Zeit, Adressen", "Angaben", "Status");
        PrintSample.DataRows(byDate).Select(row => row.Cells[0].Split(',')[0]).Should().Equal("300-00007-M1", "300-00001-M1", "300-00003-M1");
        PrintSample.DataRows(byNumber).Select(row => row.Cells[0].Split(',')[0]).Should().Equal("300-00001-M1", "300-00007-M1", "300-00003-M1");
        var row = PrintSample.DataRows(byDate)[0];
        row.Cells[0].Should().EndWith("3 Zügelmann", "der Bedarf steht wie im Original im Zeilenkopf");
        row.Cells[2].Should().Be("Volumen: 20 m3");
        row.Cells[3].Should().Be("30");
        PrintSample.DataRows(byDate)[2].Cells[1].Should().Contain("nach Absprache");
        PrintSample.Text(byDate).Should().Contain("Aufträge selektiert nach Ausführungsdatum vom: 26.11.2026 bis 02.12.2026")
            .And.Contain("Sortierung: nach Datum, Auftrags-Nr.");
        PrintSample.Text(byNumber).Should().Contain("Sortierung: nach Auftrags-Nr., Datum");
    }

    // ------------------------------------------------------------------------------------
    // 6 Wunschliste
    // ------------------------------------------------------------------------------------

    [Fact]
    public void Wunschliste_trennt_Personen_und_Fahrzeuge_und_zeigt_nur_Wuensche_des_Tages()
    {
        var tomorrow = PrintSample.Person("Morgen Max", wish: true, scheduled: false) with { DateFrom = PrintSample.Day.AddDays(1), DateTo = PrintSample.Day.AddDays(1) };
        var later = PrintSample.Task(
            order: 30000009,
            dossier: 1232611009,
            status: 15,
            assignments: [PrintSample.Person("Zeller Urs", wish: true, scheduled: false, time: "09:00-11:00"), PrintSample.Vehicle("12 MAN", wish: true, scheduled: false), tomorrow]);
        var earlier = PrintSample.Task(
            order: 30000002,
            dossier: 1232611002,
            assignments: [PrintSample.Person("Ammann Rolf", wish: true), PrintSample.Person("Fest Fritz"), PrintSample.Person("Temp Tina", wish: true, kind: DispositionListRules.AgencyEmployeeKind)]);

        var list = DispositionListFactory.Build(PrintSample.Data(DispositionListKind.Wishes, later, earlier));

        list.Document.Page.WidthMm.Should().Be(210);
        list.Document.Blocks.OfType<PrintHeading>().Select(heading => heading.Text)
            .Should().Equal("Wunschpersonen / Fahrzeuge vom 26.11.2026", "Wunschpersonen", "Wunschfahrzeuge");
        var persons = PrintSample.Tables(list)[0];
        persons.Columns.Select(column => column.Header).Should().Equal("Dossier-Nr.", "Auftrag", "Kunde", "Wunschperson", "Zeit");
        persons.Rows.Select(row => string.Join("|", row.Cells)).Should().Equal(
            "123.26.11.002|300-00002-M1|Muster AG|Ammann Rolf|07:00–17:00",
            "123.26.11.002|300-00002-M1|Muster AG|Temp Tina|07:00–17:00",
            "123.26.11.009|300-00009-M1|Muster AG|Zeller Urs|09:00–11:00");
        var vehicles = PrintSample.Tables(list)[1];
        vehicles.Columns[3].Header.Should().Be("Wunschfahrzeug");
        vehicles.Rows.Should().ContainSingle().Which.Cells[3].Should().Be("12 MAN");
    }

    // ------------------------------------------------------------------------------------
    // 7 Lade- / Abladeliste
    // ------------------------------------------------------------------------------------

    [Fact]
    public void Ladeliste_eine_Zeile_je_Adresse_gruppiert_je_Tag()
    {
        var load = new ListAddress(1, "Alt AG", "Hans Muster", "Bahnhofstrasse 1", "8001", "Zürich");
        var unload = new ListAddress(2, string.Empty, "Neu GmbH", "Seeweg 2", "6300", "Zug");
        var today = PrintSample.Task(order: 30000005) with { Addresses = [load, unload] };
        var tomorrow = PrintSample.Task(order: 30000001, date: PrintSample.Day.AddDays(1), status: 15) with { Addresses = [load] };
        var withoutAddress = PrintSample.Task(order: 30000002);
        var before = PrintSample.Task(order: 30000003, date: PrintSample.Day.AddDays(-1)) with { Addresses = [load] };
        var data = PrintSample.Data(DispositionListKind.LoadUnload, tomorrow, today, withoutAddress, before) with { DateTo = PrintSample.Day.AddDays(1) };

        var list = DispositionListFactory.Build(data);

        PrintSample.Tables(list)[0].Columns.Select(column => column.Header)
            .Should().Equal("Zeit", "Dossier-Nr.", "Auftrag", "Kunde", "Art", "Firma, Name", "Adresse", "PLZ", "Ort");
        PrintSample.Groups(list).Should().Equal("Donnerstag, 26.11.2026", "Freitag, 27.11.2026");
        PrintSample.DataRows(list).Select(row => string.Join("|", row.Cells)).Should().Equal(
            "08:00–16:00|123.26.11.001|300-00005-M1|Muster AG|Laden|Alt AG, Hans Muster|Bahnhofstrasse 1|8001|Zürich",
            "08:00–16:00|123.26.11.001|300-00005-M1|Muster AG|Abladen|Neu GmbH|Seeweg 2|6300|Zug",
            "08:00–16:00|123.26.11.001|300-00001-M1|Muster AG|Laden|Alt AG, Hans Muster|Bahnhofstrasse 1|8001|Zürich");
        list.Document.Title.Should().Be("Lade- / Abladeliste 26.11.2026 – 27.11.2026");
    }

    // ------------------------------------------------------------------------------------
    // 8 Mitarbeitereinsatzliste
    // ------------------------------------------------------------------------------------

    [Fact]
    public void Mitarbeitereinsatzliste_eines_Mitarbeiters_nur_disponierte_Einsaetze()
    {
        var urs = Guid.NewGuid();
        var done = PrintSample.Task(order: 30000005, assignments: [PrintSample.Person("Zeller Urs", id: urs, time: "06:30-12:00", leader: true), PrintSample.Person("Ammann Rolf")]);
        var open = PrintSample.Task(order: 30000006, status: 15, assignments: [PrintSample.Person("Zeller Urs", id: urs)]);
        var wish = PrintSample.Task(order: 30000007, assignments: [PrintSample.Person("Zeller Urs", id: urs, scheduled: false, wish: true)]);
        var next = PrintSample.Task(order: 30000001, date: PrintSample.Day.AddDays(1), assignments: [PrintSample.Person("Zeller Urs", id: urs)]);
        var data = PrintSample.Data(DispositionListKind.DefinitiveByEmployee, next, done, open, wish) with
        {
            DateTo = PrintSample.Day.AddDays(6),
            Staff = [new ListStaffMember(urs, "Zeller Urs")],
        };

        var list = DispositionListFactory.Build(data);

        PrintSample.Tables(list)[0].Columns.Select(column => column.Header)
            .Should().Equal("Datum", "Zeit", "Dossier-Nr.", "Auftrag", "Kunde", "Funktion", "Status");
        PrintSample.Groups(list).Should().Equal("Zeller Urs (2)");
        PrintSample.DataRows(list).Select(row => string.Join("|", row.Cells)).Should().Equal(
            "26.11.2026|06:30–12:00|123.26.11.001|300-00005-M1|Muster AG|Zügelmann (TL)|25",
            "27.11.2026|07:00–17:00|123.26.11.001|300-00001-M1|Muster AG|Zügelmann|25");
        PrintSample.Text(list).Should().Contain("Mitarbeiter: Zeller Urs");
        list.Document.Title.Should().Be("Mitarbeitereinsatzliste 26.11.2026 – 02.12.2026");
    }

    [Fact]
    public void Mitarbeitereinsatzliste_aller_ueberspringt_Mitarbeiter_ohne_Einsatz()
    {
        var urs = Guid.NewGuid();
        var rolf = Guid.NewGuid();
        var idle = Guid.NewGuid();
        var task = PrintSample.Task(assignments: [PrintSample.Person("Zeller Urs", id: urs), PrintSample.Person("Ammann Rolf", id: rolf)]);
        var data = PrintSample.Data(DispositionListKind.DefinitiveByEmployee, task) with
        {
            Staff = [new ListStaffMember(rolf, "Ammann Rolf"), new ListStaffMember(idle, "Ohne Einsatz"), new ListStaffMember(urs, "Zeller Urs")],
        };

        var list = DispositionListFactory.Build(data);

        PrintSample.Groups(list).Should().Equal("Ammann Rolf (1)", "Zeller Urs (1)");
        PrintSample.Text(list).Should().Contain("alle Mitarbeiter");
    }

    [Fact]
    public void Mitarbeitereinsatzliste_eines_Mitarbeiters_ohne_Einsatz_sagt_es()
    {
        var data = PrintSample.Data(DispositionListKind.DefinitiveByEmployee) with { Staff = [new ListStaffMember(Guid.NewGuid(), "Zeller Urs")] };

        var list = DispositionListFactory.Build(data);

        PrintSample.Groups(list).Should().Equal("Zeller Urs (0)");
        PrintSample.DataRows(list).Should().ContainSingle().Which.Cells[0].Should().Be("Keine Einsätze im Zeitraum.");
    }

    // ------------------------------------------------------------------------------------
    // 9 Mitarbeiter/Fahrzeug Einsatz pro Tag
    // ------------------------------------------------------------------------------------

    [Fact]
    public void Einsatz_pro_Tag_teilt_in_Vormittag_und_Nachmittag_und_zieht_Fahrzeuge_zusammen()
    {
        var morning = PrintSample.Task(
            order: 30000005,
            depot: "07:00-12:00",
            assignments:
            [
                PrintSample.Person("Zeller Urs", mobile: "079 111 11 11"),
                PrintSample.Person("Ammann Rolf", "Chauffeur", leader: true, sort: 5),
                PrintSample.Vehicle("12 MAN"),
                PrintSample.Vehicle("7 Anhänger"),
                PrintSample.Person("Wunsch Willi", scheduled: false, wish: true),
            ]);
        var split = PrintSample.Task(
            order: 30000002,
            depot: "06:00-17:00",
            assignments: [PrintSample.Person("Früh Fritz", time: "06:00-11:30"), PrintSample.Person("Spät Sepp", time: "13:00-17:00")]);
        var vehiclesOnly = PrintSample.Task(order: 30000008, depot: "14:00-16:00", assignments: [PrintSample.Vehicle("3 Lift")]);
        var open = PrintSample.Task(order: 30000001, status: 15, assignments: [PrintSample.Person("Offen Otto")]);
        var data = PrintSample.Data(DispositionListKind.DefinitiveByResourceDay, morning, split, vehiclesOnly, open) with
        {
            OutsideJobs = [new ListOutsideJob("Fremd Franz", new TimeOnly(8, 0), new TimeOnly(12, 0))],
        };

        var list = DispositionListFactory.Build(data);

        var table = PrintSample.Tables(list)[0];
        table.Columns.Select(column => column.Header).Should().Equal("Kunde / Auftrag", "Mitarbeiter / Funktion", "Fahrzeuge", "Zeit", "Dauer (h)", "Mobil");
        table.Rows.Select(row => string.Join("|", row.Cells).Replace("\n", "¶", StringComparison.Ordinal)).Should().Equal(
            "Vormittag (3)",
            "Muster AG¶123.26.11.001 / 300-00002-M1|Früh Fritz / Zügelmann||06:00–11:30|5.5|",
            "Muster AG¶123.26.11.001 / 300-00005-M1|Ammann Rolf / Chauffeur (Teamleiter)|12 MAN, 7 Anhänger|07:00–12:00|5|",
            "|Zeller Urs / Zügelmann||07:00–12:00|5|079 111 11 11",
            "Nachmittag (2)",
            "Muster AG¶123.26.11.001 / 300-00002-M1|Spät Sepp / Zügelmann||13:00–17:00|4|",
            "Muster AG¶123.26.11.001 / 300-00008-M1||3 Lift|14:00–16:00|2|");
        list.Document.Blocks.OfType<PrintHeading>().Select(heading => heading.Text)
            .Should().Contain("Mitarbeiter des Bereichs im Einsatz für andere Bereiche");
        PrintSample.Tables(list)[1].Rows.Should().ContainSingle().Which.Cells.Should().Equal("Fremd Franz", "08:00–12:00");
        PrintSample.Text(list).Should().NotContain("Offen Otto").And.NotContain("Wunsch Willi");
    }
}
