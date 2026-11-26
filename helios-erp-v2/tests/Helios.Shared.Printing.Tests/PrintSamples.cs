using System.Globalization;
using Helios.Shared.Application.Printing;
using Helios.Shared.Domain.Text;

namespace Helios.Shared.Printing.Tests;

/// <summary>
/// Musterdokumente mit erfundenen Daten (keine echten Personen oder Firmen): eine Offerte über zwei
/// Seiten und eine lange Liste. Ist die Umgebungsvariable <see cref="OutputVariable"/> gesetzt,
/// schreiben die Tests die PDF-Dateien in diesen Ordner.
/// </summary>
internal static class PrintSamples
{
    /// <summary>Ordner für die Musterdokumente; leer = nichts schreiben.</summary>
    public const string OutputVariable = "HELIOS_PRINT_SAMPLES";

    private const string Sender = "Helios Muster AG · Werkstrasse 5 · 8000 Zürich";

    private const string HeaderRichText =
        "<p><strong>Helios Muster AG</strong></p>"
        + "<p>Lüftung · Klima · Service</p>"
        + "<p>Werkstrasse 5<br>8000 Zürich</p>"
        + "<p>Telefon 000 000 00 00<br>info@helios-muster.example</p>";

    private const string FooterRichText =
        "<p>Helios Muster AG · Werkstrasse 5 · 8000 Zürich · MWST-Nr. CHE-000.000.000 MWST<br>"
        + "Musterbank Zürich · IBAN CH00 0000 0000 0000 0000 0 · <em>Es gelten unsere Allgemeinen Geschäftsbedingungen.</em></p>";

    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

    /// <summary>Schreibt eine Datei in den Ordner aus <see cref="OutputVariable"/>, wenn er gesetzt ist.</summary>
    public static void WriteIfRequested(string fileName, byte[] content)
    {
        var directory = Environment.GetEnvironmentVariable(OutputVariable);
        if (string.IsNullOrWhiteSpace(directory))
        {
            return;
        }

        Directory.CreateDirectory(directory);
        File.WriteAllBytes(Path.Combine(directory, fileName), content);
    }

    /// <summary>Betrag in Schweizer Schreibweise: 12'480.50.</summary>
    public static string Amount(decimal value) =>
        value.ToString("#,##0.00", Invariant).Replace(",", "'", StringComparison.Ordinal);

    /// <summary>Offerte: Briefkopf mit Logo, Adresse, Infozeilen, Betreff, Einleitung, Positionen über zwei Seiten, Schluss, Unterschrift.</summary>
    public static PrintDocument Offer(PrintAddressWindowSide windowSide = PrintAddressWindowSide.Left)
    {
        var values = new Dictionary<string, string?>
        {
            ["BriefAnrede"] = "Sehr geehrte Frau Beispiel",
            ["AnfrageDatum"] = "18. November 2026",
            ["Objekt"] = "Wohnüberbauung «Seeblick»",
        };
        var introduction = RichTextPlaceholders.Fill(
            "<p>[[BriefAnrede]]</p><p></p>"
            + "<p>Vielen Dank für Ihre Anfrage vom [[AnfrageDatum]]. Gerne unterbreiten wir Ihnen unsere Offerte für die "
            + "<strong>Erneuerung der Lüftungsanlage</strong> in der [[Objekt]]. Die Offerte umfasst:</p>"
            + "<ul><li>Planung und Koordination mit den übrigen Gewerken</li>"
            + "<li>Lieferung des Materials ab unserem Lager</li>"
            + "<li><em>Montage</em>, Inbetriebnahme und Instruktion</li></ul>",
            values).Text;

        return new PrintDocument
        {
            Title = "Offerte OF-2026-0147",
            Language = "de",
            Page = PrintPageSetup.A4Portrait with { AddressWindowSide = windowSide },
            Letterhead = new PrintLetterhead
            {
                Logo = new PrintImage(TestImages.PlaceholderLogoPng(), "image/png"),
                LogoPosition = PrintLogoPosition.Left,
                LogoWidthMm = 45,
                SenderLine = Sender,
                HeaderRichText = HeaderRichText,
                FooterRichText = FooterRichText,
                ShowPageNumbers = true,
            },
            Address = new PrintAddressBlock(
            [
                "Muster Immobilien AG",
                "Frau Anna Beispiel",
                "Beispielstrasse 12",
                "Postfach",
                "3000 Bern",
            ]),
            Info =
            [
                new PrintInfoLine("Datum", "25.11.2026"),
                new PrintInfoLine("Offerte", "OF-2026-0147"),
                new PrintInfoLine("Kunde", "10 482"),
                new PrintInfoLine("Ihr Zeichen", "Lüftung Seeblick"),
                new PrintInfoLine("Gültig bis", "31.12.2026"),
            ],
            Blocks =
            [
                new PrintHeading("Offerte OF-2026-0147 – Erneuerung Lüftungsanlage"),
                new PrintRichText(introduction),
                OfferTable(),
                new PrintRichText(
                    "<p>Die Preise verstehen sich in Schweizer Franken, inklusive Transport, exklusive Bauseits-Leistungen. "
                    + "<u>Die Offerte ist gültig bis 31. Dezember 2026.</u></p><p></p>"
                    + "<p>Zahlungsbedingungen:</p>"
                    + "<ol><li>30 % bei Auftragserteilung</li><li>60 % nach Montage</li><li>10 % nach Abnahme, 30 Tage netto</li></ol>"
                    + "<p></p><p>Für Fragen stehen wir Ihnen gerne zur Verfügung und freuen uns auf Ihren Auftrag.</p>"),
                new PrintSignature("Freundliche Grüsse\nHelios Muster AG"),
                new PrintRichText("<p>Verkauf Innendienst</p>"),
            ],
        };
    }

    /// <summary>Lange Liste: Titel, Angaben zur Auswahl und eine Tabelle mit genau <paramref name="rows"/> Zeilen.</summary>
    public static PrintDocument List(int rows)
    {
        string[] products = ["Rohrbogen 90°", "Muffe", "Reduktion", "T-Stück", "Endkappe", "Rohrschelle", "Flexschlauch", "Lüftungsgitter", "Tellerventil", "Drosselklappe"];
        string[] materials = ["verzinkt", "Edelstahl", "Aluminium", "Kunststoff"];
        int[] sizes = [80, 100, 125, 160, 200, 250, 315];
        string[] stores = ["Zürich", "Bern", "Basel"];

        var tableRows = new List<PrintTableRow>(rows);
        for (var index = 0; index < rows; index++)
        {
            if (index % 40 == 0)
            {
                tableRows.Add(new PrintTableRow([$"Warengruppe {(index / 40) + 1:D3}"], PrintRowStyle.GroupHeader));
                continue;
            }

            var price = 3.50m + ((index * 13 % 400) * 0.85m);
            tableRows.Add(new PrintTableRow(
            [
                $"A-{10000 + index}",
                $"{products[index % products.Length]} {materials[index % materials.Length]} Ø {sizes[index % sizes.Length]} mm",
                stores[index % stores.Length],
                ((index * 37) % 500).ToString("#,##0", Invariant).Replace(",", "'", StringComparison.Ordinal),
                Amount(price),
            ]));
        }

        return new PrintDocument
        {
            Title = "Artikelliste",
            Language = "de",
            Letterhead = new PrintLetterhead
            {
                FooterRichText = "<p>Helios Muster AG · Artikelliste · Stand 25.11.2026</p>",
                ShowPageNumbers = true,
            },
            Blocks =
            [
                new PrintHeading("Artikelliste"),
                new PrintKeyValues(
                [
                    new PrintInfoLine("Stand", "25.11.2026, 07:30"),
                    new PrintInfoLine("Lager", "alle"),
                    new PrintInfoLine("Sortierung", "Warengruppe, Artikelnummer"),
                ]),
                new PrintTable(
                    [
                        new PrintTableColumn("Art.-Nr.", 22),
                        new PrintTableColumn("Bezeichnung", 0),
                        new PrintTableColumn("Lager", 20),
                        new PrintTableColumn("Bestand", 18, PrintAlignment.Right),
                        new PrintTableColumn("Preis CHF", 24, PrintAlignment.Right),
                    ],
                    tableRows),
            ],
        };
    }

    private static PrintTable OfferTable()
    {
        var rows = new List<PrintTableRow>();
        decimal net = 0;

        void Group(string title, params (string Number, string Article, string Text, decimal Quantity, string Unit, decimal Price)[] items)
        {
            rows.Add(new PrintTableRow([title], PrintRowStyle.GroupHeader));
            decimal sum = 0;
            foreach (var item in items)
            {
                var amount = item.Quantity * item.Price;
                sum += amount;
                rows.Add(new PrintTableRow(
                [
                    item.Number,
                    item.Article,
                    item.Text,
                    item.Quantity.ToString("0.##", Invariant),
                    item.Unit,
                    Amount(item.Price),
                    Amount(amount),
                ]));
            }

            rows.Add(new PrintTableRow(["", "", "Zwischentotal " + title[(title.IndexOf(' ', StringComparison.Ordinal) + 1)..], "", "", "", Amount(sum)], PrintRowStyle.Subtotal));
            net += sum;
        }

        Group(
            "1 Planung",
            ("1.1", "PL-100", "Bestandesaufnahme vor Ort\nAufnahme der Anlage, Fotodokumentation", 1, "Psch", 850.00m),
            ("1.2", "PL-110", "Ausführungsplanung Lüftung", 16, "Std", 135.00m),
            ("1.3", "PL-120", "Koordination mit Elektro und Bau", 6, "Std", 135.00m),
            ("1.4", "PL-130", "Unterlagen für die Feuerpolizei", 1, "Psch", 480.00m));
        Group(
            "2 Material",
            ("2.1", "LU-2040", "Lüftungsgerät mit Wärmerückgewinnung\nVolumenstrom 1'200 m³/h, Filter F7/M5", 1, "Stk", 8940.00m),
            ("2.2", "LU-2110", "Wickelfalzrohr verzinkt Ø 250 mm", 48, "m", 24.50m),
            ("2.3", "LU-2115", "Wickelfalzrohr verzinkt Ø 200 mm", 36, "m", 19.80m),
            ("2.4", "LU-2210", "Bogen 90° Ø 250 mm", 14, "Stk", 31.20m),
            ("2.5", "LU-2215", "Bogen 90° Ø 200 mm", 10, "Stk", 26.40m),
            ("2.6", "LU-2300", "Brandschutzklappe EI 30, motorisiert", 4, "Stk", 612.00m),
            ("2.7", "LU-2410", "Schalldämpfer rund, Länge 900 mm", 2, "Stk", 385.00m),
            ("2.8", "LU-2500", "Zuluftventil verstellbar", 18, "Stk", 42.90m),
            ("2.9", "LU-2510", "Abluftventil verstellbar", 16, "Stk", 39.60m),
            ("2.10", "LU-2600", "Aussenluftgitter Aluminium eloxiert", 2, "Stk", 296.00m),
            ("2.11", "LU-2700", "Isolation Kautschuk 19 mm, inkl. Kleber", 30, "m²", 38.50m),
            ("2.12", "KL-1000", "Befestigungsmaterial und Kleinteile", 1, "Psch", 420.00m));
        Group(
            "3 Montage",
            ("3.1", "MO-300", "Demontage und Entsorgung der Altanlage", 1, "Psch", 1650.00m),
            ("3.2", "MO-310", "Montage Lüftungsgerät inkl. Kran", 1, "Psch", 1980.00m),
            ("3.3", "MO-320", "Montage Kanalnetz", 64, "Std", 98.00m),
            ("3.4", "MO-330", "Elektrischer Anschluss und Steuerung", 12, "Std", 112.00m),
            ("3.5", "MO-340", "Inbetriebnahme, Einregulierung\nMessprotokoll nach SWKI", 8, "Std", 125.00m),
            ("3.6", "MO-350", "Instruktion Hauswartung", 2, "Std", 125.00m));

        var vat = Math.Round(net * 0.081m / 0.05m, MidpointRounding.AwayFromZero) * 0.05m;
        rows.Add(new PrintTableRow(["", "", "Total netto", "", "", "", Amount(net)], PrintRowStyle.Subtotal));
        rows.Add(new PrintTableRow(["", "", "MWST 8.1 %", "", "", "", Amount(vat)]));
        rows.Add(new PrintTableRow(["", "", "Total inkl. MWST", "", "", "CHF", Amount(net + vat)], PrintRowStyle.Total));

        return new PrintTable(
            [
                new PrintTableColumn("Pos.", 11),
                new PrintTableColumn("Art.-Nr.", 19),
                new PrintTableColumn("Bezeichnung", 0),
                new PrintTableColumn("Menge", 14, PrintAlignment.Right),
                new PrintTableColumn("Einh.", 12),
                new PrintTableColumn("Preis", 20, PrintAlignment.Right),
                new PrintTableColumn("Betrag", 23, PrintAlignment.Right),
            ],
            rows);
    }
}
