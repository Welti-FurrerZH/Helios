using Helios.Modules.Quotation.Application.Common.Ports;
using Helios.Modules.Quotation.Application.OfferPrinting;
using Helios.Shared.Application.Printing;
using Helios.Shared.Domain.Pricing;

namespace Helios.Modules.Quotation.Tests.OfferPrinting;

/// <summary>Eine Offerte für die Tests des Drucks: Umzug mit zwei Etappen und einer Option.</summary>
internal static class OfferPrintTestData
{
    public static readonly Guid StageOneId = Guid.Parse("0193a000-0000-7000-8000-000000000001");
    public static readonly Guid StageTwoId = Guid.Parse("0193a000-0000-7000-8000-000000000002");
    public static readonly Guid OptionStageId = Guid.Parse("0193a000-0000-7000-8000-000000000003");

    public static OfferPrintPosition Service(decimal quantity = 2m, decimal hours = 3.5m, decimal price = 95m, decimal discountPercent = 0m) =>
        Line(PriceLineKind.Service, "2001", "Umzugsmitarbeiter", "Std.", quantity, hours, price, discountPercent);

    public static OfferPrintPosition Sale(string number, string name, decimal quantity, decimal price, decimal discountPercent = 0m) =>
        Line(PriceLineKind.Sales, number, name, "Stk.", quantity, 0m, price, discountPercent);

    public static OfferPrintPosition Flat(PriceLineKind kind, decimal price) =>
        Line(kind, "7001", "Pauschale Umzug", "", 1m, 0m, price, 0m);

    public static OfferPrintPosition WarehouseRent(decimal months, decimal price) =>
        Line(PriceLineKind.WarehouseRent, "3101", "Lagerraum", "Monat", 1m, months, price, 0m);

    /// <summary>Position mit Beträgen wie der Rechenkern sie speichert (N = q × f × p, D = N × r / 100).</summary>
    public static OfferPrintPosition Line(
        PriceLineKind kind,
        string number,
        string name,
        string unit,
        decimal quantity,
        decimal period,
        decimal price,
        decimal discountPercent,
        decimal rate = 1m)
    {
        var factor = PriceLineKinds.UsesFactor(kind) ? period : 1m;
        var net = Math.Round(quantity * factor * price, 2, MidpointRounding.AwayFromZero);
        var discount = Math.Round(net * discountPercent / 100m, 2, MidpointRounding.AwayFromZero);
        var foreignPrice = Math.Round(price / rate, 2, MidpointRounding.AwayFromZero);
        var foreignNet = Math.Round(quantity * factor * foreignPrice, 2, MidpointRounding.AwayFromZero);
        var foreignDiscount = Math.Round(foreignNet * discountPercent / 100m, 2, MidpointRounding.AwayFromZero);
        return new OfferPrintPosition
        {
            Kind = kind,
            ItemNumber = number,
            ItemName = name,
            UnitText = unit,
            Quantity = quantity,
            Period = period,
            UnitPrice = price,
            UnitPriceForeign = foreignPrice,
            DiscountPercent = discountPercent,
            NetAmount = net,
            DiscountAmount = discount,
            TotalAmount = net - discount,
            NetAmountForeign = foreignNet,
            DiscountAmountForeign = foreignDiscount,
            TotalAmountForeign = foreignNet - foreignDiscount,
        };
    }

    public static OfferPrintStage Stage(
        Guid id,
        int number,
        string name,
        DateOnly? from,
        bool isOption,
        params OfferPrintPosition[] positions) =>
        new()
        {
            Id = id,
            Number = number,
            Name = name,
            DateFrom = from,
            IsOption = isOption,
            Positions = positions,
        };

    public static OfferPrintStageAddress Address(int type, int sort, string street, string zip, string city) =>
        new()
        {
            TypeNumber = type,
            SortOrder = sort,
            Street1 = street,
            Zip = zip,
            City = city,
            CountryName = "Schweiz",
            Floor = "3. Stock",
        };

    /// <summary>
    /// Zwei Etappen und eine Option. Etappe 1: Dienstleistung 2 × 3.5 Std. à 95 und zwei Verkäufe,
    /// Etappe 2: Lagermiete; Option: Pauschale. Summen wie gespeichert.
    /// </summary>
    public static OfferPrintModel Model()
    {
        var stageOne = Stage(StageOneId, 1, "Umzug", new DateOnly(2026, 12, 3), false,
            Service(),
            Sale("1002", "Umzugskarton", 20m, 3.5m),
            Sale("1001", "Bücherkarton", 10m, 2.8m)) with
        {
            DescriptionText = "<p>Laden in [[LadeOrt]], Abladen in [[AbladeOrt]].</p>",
            Addresses =
            [
                Address(2, 1, "Seestrasse 5", "8002", "Zürich"),
                Address(1, 1, "Bahnhofstrasse 10", "5210", "Windisch"),
            ],
        };
        var stageTwo = Stage(StageTwoId, 2, "Einlagerung", new DateOnly(2026, 12, 4), false, WarehouseRent(3m, 150m)) with
        {
            DateTo = new DateOnly(2027, 3, 4),
            Addresses = [Address(1, 1, "Lagerweg 1", "5200", "Brugg")],
        };
        var option = Stage(OptionStageId, 3, "Reinigung (Option)", new DateOnly(2026, 12, 5), true, Flat(PriceLineKind.FlatNational, 480m));

        return new OfferPrintModel
        {
            Number = "3002026-1878",
            Title = "Umzug Windisch–Zürich",
            OfferDate = new DateOnly(2026, 11, 25),
            FirstContactDate = new DateOnly(2026, 11, 20),
            SurveyDate = new DateOnly(1900, 1, 1),
            Language = "de",
            DepartmentName = "Privatumzug",
            BranchName = "Umzug national",
            CustomerNumber = "4711",
            Reference = "R-77",
            PaymentTermText = "30 Tage netto",
            ContactTypeText = "Telefon",
            VolumeText = "35 m³",
            Recipient = new OfferPrintRecipient(
                ["Herr", "Hans Muster", "Bahnhofstrasse 10", "CH-5210 Windisch"],
                "Muster",
                "Hans",
                "Sehr geehrter Herr Muster",
                "",
                "",
                "hans.muster@example.ch"),
            Clerk = new OfferPrintPerson("Anna Beispiel", "Anna", "Beispiel", "Umzugsberaterin", "056 460 00 00", "anna.beispiel@example.ch"),
            Consultant = new OfferPrintPerson("Peter Berater", "Peter", "Berater", "", "079 111 22 33", "peter.berater@example.ch"),
            Sales = new OfferPrintPerson("Vera Verkauf", "Vera", "Verkauf", "", "079 444 55 66", "vera@example.ch"),
            // 665.00 + 70.00 + 28.00 + 450.00 + 480.00 (Option zählt) = 1'693.00; MwSt. 8.1 % = 137.13.
            Amounts = new OfferPrintAmounts(1693.00m, 0m, 1693.00m, 137.13m, 1830.15m, 1693.00m, 0m, 1693.00m),
            VatLines = [new OfferPrintVatLine("N81", 8.1m, 1693.00m, 137.13m)],
            Texts = OfferPrintTexts.Empty with
            {
                Intro = "<p>Vielen Dank für Ihre Anfrage, [[BriefAnrede]].</p>",
                OurServices = "<ul><li>Einpacken</li><li>Transport</li></ul>",
            },
            Stages = [stageTwo, option, stageOne],
        };
    }

    /// <summary>Ein Drucklayout der Vorlage mit dem Briefkopf und wahlweise einer eigenen Seiteneinrichtung.</summary>
    public static OfferPrintLayout Layout(PrintLetterhead letterhead, PrintPageSetup? page = null, string source = OfferPrintLayoutSources.Template) =>
        new(Guid.Parse("0193a000-0000-7000-8000-0000000000f1"), "Briefkopf Muster", source, page ?? PrintPageSetup.A4Portrait, letterhead);

    /// <summary>Alle Zeilen aller Tabellen der Bausteine.</summary>
    public static IEnumerable<PrintTableRow> Rows(IEnumerable<PrintBlock> blocks) =>
        blocks.OfType<PrintTable>().SelectMany(table => table.Rows);

    /// <summary>Der reine Text aller formatierten Bausteine.</summary>
    public static string PlainText(IEnumerable<PrintBlock> blocks) =>
        string.Join("\n", blocks.OfType<PrintRichText>().Select(block => Helios.Shared.Domain.Text.RichText.ToPlainText(block.RichText)));
}
