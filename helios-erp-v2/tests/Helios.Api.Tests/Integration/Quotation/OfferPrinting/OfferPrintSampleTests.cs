using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using FluentAssertions;
using FluentResults;
using Helios.Api.Integration;
using Helios.Modules.Document.Application.PrintLayouts;
using Helios.Modules.Quotation.Application.Common.Ports;
using Helios.Modules.Quotation.Application.OfferPrinting;
using Helios.Modules.Quotation.Domain.Contracts;
using Helios.Modules.Quotation.Domain.Offers;
using Helios.Shared.Application.Printing;
using Helios.Shared.Domain.Pricing;
using Helios.Shared.Domain.ValueObjects;
using Helios.Shared.Printing;
using MediatR;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using NSubstitute;

namespace Helios.Api.Tests.Integration.Quotation.OfferPrinting;

/// <summary>
/// Druck der Offerte, Stufe 2, durch die ganze Kette mit der echten PDF-Bibliothek: Druckmodell,
/// Druckvorlage, Drucklayout über den Adapter (Modul Dokumente als Attrappe), Vertrag,
/// <c>OfferPdfBuilder</c>, <c>IPdfRenderer</c>. Alle Daten sind erfunden. Ist die Umgebungsvariable
/// <c>HELIOS_PRINT_SAMPLES</c> gesetzt, schreibt der Test «offerte-stufe2.pdf» und
/// «offerte-stufe2-vertrag.pdf» in diesen Ordner.
/// </summary>
public sealed class OfferPrintSampleTests : IDisposable
{
    private const string OutputVariable = "HELIOS_PRINT_SAMPLES";

    private static readonly OfferId OfferKey = OfferId.From(Guid.Parse("5a7e0000-0000-4000-8000-00000000e001"));
    private static readonly Guid TemplateId = Guid.Parse("5a7e0000-0000-4000-8000-00000000e002");
    private static readonly Guid DepartmentId = Guid.Parse("5a7e0000-0000-4000-8000-00000000e003");
    private static readonly Guid StageOne = Guid.Parse("5a7e0000-0000-4000-8000-00000000e011");
    private static readonly Guid StageTwo = Guid.Parse("5a7e0000-0000-4000-8000-00000000e012");

    private readonly ISender _sender = Substitute.For<ISender>();
    private readonly ServiceProvider _provider;
    private readonly IServiceScope _scope;
    private readonly RecordingRenderer _renderer;
    private readonly OfferPdfBuilder _builder;

    public OfferPrintSampleTests()
    {
        var services = IntegrationTestServices.WithSender(_sender);
        services.AddHeliosIntegration(IntegrationTestServices.Configuration());
        var adapterType = typeof(IntegrationRegistration).Assembly
            .GetType("Helios.Api.Integration.Quotation.OfferPrinting.OfferPrintLayoutSourceAdapter", throwOnError: true)!;
        services.TryAdd(ServiceDescriptor.Scoped(typeof(IOfferPrintLayoutSource), adapterType));
        services.AddHeliosPrinting();
        _provider = IntegrationTestServices.Build(services);
        _scope = _provider.CreateScope();

        _sender.Send(Arg.Is<GetEffectivePrintLayout>(query => query.TemplateId == TemplateId && query.DepartmentId == DepartmentId), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(Result.Ok(Layout())));

        var loader = Substitute.For<IOfferPrintModelLoader>();
        loader.LoadAsync(OfferKey, Arg.Any<CancellationToken>()).Returns(Result.Ok(new OfferPrintSource(Model(), DepartmentId, [])));

        var contract = Contract.Create(ContractId.New(), 1, "Umzugsvertrag Privat", DepartmentId);
        var block = contract.AddBlock(ContractBlockId.New(), 1, [new ContractBlockText(LanguageCode.De, "Umzugsvertrag", ContractText)]);
        var contracts = Substitute.For<IContractRepository>();
        contracts.GetByIdAsync(contract.Id, Arg.Any<CancellationToken>()).Returns(contract);

        var templates = Substitute.For<IOfferTemplateSource>();
        templates.IsAvailable.Returns(true);
        templates.GetContentAsync(TemplateId, "de", Arg.Any<CancellationToken>())
            .Returns(Result.Ok(new OfferTemplateContent(
                TemplateId, "Offerte Privatumzug", "quotation", "de", Body, Advertisement, "", Closing, null, null, contract.Id.Value, block.Id.Value)));

        _renderer = new RecordingRenderer(_scope.ServiceProvider.GetRequiredService<IPdfRenderer>());
        _builder = new OfferPdfBuilder(loader, templates, _scope.ServiceProvider.GetRequiredService<IOfferPrintLayoutSource>(), contracts, _renderer);
    }

    public void Dispose()
    {
        _scope.Dispose();
        _provider.Dispose();
    }

    [Fact]
    public async Task Offerte_mit_Briefkopf_aus_dem_Drucklayout_und_Vertrag_als_zweites_PDF()
    {
        var offer = await _builder.BuildAsync(OfferKey, TemplateId, CancellationToken.None);

        offer.IsSuccess.Should().BeTrue(string.Join("; ", offer.Errors.Select(error => error.Message)));
        var pdf = offer.Value;
        Encoding.ASCII.GetString(pdf.Content, 0, 5).Should().Be("%PDF-");
        pdf.PageCount.Should().BeGreaterThanOrEqualTo(2);
        pdf.FileName.Should().Be("Beispiel Lea 3002026-1501.pdf");
        pdf.Unresolved.Should().BeEmpty();
        pdf.Warnings.Should().BeEmpty();

        var document = _renderer.Last!;
        document.Page.AddressWindowSide.Should().Be(PrintAddressWindowSide.Right);
        document.Letterhead!.Logo.Should().NotBeNull();
        document.Letterhead.HeaderRichText.Should().Contain("Privatumzug");
        document.Letterhead.FooterRichText.Should().Contain("CHE-000.000.000");
        document.Address!.Lines.Should().Equal("Frau", "Lea Beispiel", "Rosenweg 12", "8001 Zürich");
        document.Info.Select(line => line.Label).Should().Equal("Datum", "Offerte-Nr.", "Referenz", "Sachbearbeiter", "Telefon direkt", "E-Mail");
        document.Blocks.OfType<PrintTable>().Should().NotBeEmpty();
        document.Blocks.OfType<PrintSignature>().Should().ContainSingle().Which.Image.Should().BeNull("Unterschriftsbilder folgen mit der Dokumentablage");
        Write("offerte-stufe2.pdf", pdf.Content);

        var contract = await _builder.BuildContractAsync(OfferKey, TemplateId, CancellationToken.None);

        contract.IsSuccess.Should().BeTrue(string.Join("; ", contract.Errors.Select(error => error.Message)));
        var contractPdf = contract.Value!;
        Encoding.ASCII.GetString(contractPdf.Content, 0, 5).Should().Be("%PDF-");
        contractPdf.FileName.Should().Be("Beispiel Lea 3002026-1501-Vertrag.pdf");
        contractPdf.Unresolved.Should().BeEmpty();
        _renderer.Last!.Title.Should().Be("Vertrag zur Offerte 3002026-1501");
        _renderer.Last.Address.Should().BeNull();
        _renderer.Last.Letterhead!.Logo.Should().NotBeNull();
        Write("offerte-stufe2-vertrag.pdf", contractPdf.Content);
    }

    private static void Write(string fileName, byte[] content)
    {
        var directory = Environment.GetEnvironmentVariable(OutputVariable);
        if (string.IsNullOrWhiteSpace(directory))
        {
            return;
        }

        Directory.CreateDirectory(directory);
        File.WriteAllBytes(Path.Combine(directory, fileName), content);
    }

    // ---- Musterdaten (erfunden) ----------------------------------------------------------------

    /// <summary>Haupttext, wie er nach der Bereinigung der übernommenen Vorlagen aussieht: ohne Anschrift und Infoblock.</summary>
    private const string Body =
        "<p><strong>Offerte für Ihren Umzug</strong></p>"
        + "<p>[[BriefAnrede]]</p>"
        + "<p>[[Einleitung]]</p>"
        + "<p>Umziehende: [[Vorname]] [[Nachname]]<br>Termine: [[Termine]]<br>Volumen: [[Volumen]]<br>"
        + "von: [[LadePLZ]] [[LadeOrt]], [[LadeAdresse1]]<br>nach: [[AbladePLZ]] [[AbladeOrt]], [[AbladeAdresse1]]</p>"
        + "<p>[[Transportgut]]</p>"
        + "<p>[[Leistungsdetail1]]</p>"
        + "<p><strong>Unsere Preise</strong></p>"
        + "<p>[[Bestellung]]</p>"
        + "<p>[[KostenzusammenstellungKomplex]]</p>"
        + "<p>[[Bemerkungen]]</p>"
        + "<p>[[Abschluss]]</p>";

    private const string Closing =
        "<p>Freundliche Grüsse</p><p>Helios Muster Umzüge AG</p><p>[[SachbearbeiterUnterschrift]]</p>"
        + "<p>[[Sachbearbeiter]], [[SachbearbeiterFunktion]]</p>";

    private const string Advertisement =
        "<p><strong>Ihr Umzug in guten Händen</strong></p>"
        + "<ul><li>Persönliche Beratung vom ersten Besuch bis zur letzten Kiste</li>"
        + "<li>Geschulte Umzugsteams und eigene Fahrzeuge</li>"
        + "<li>Einlagerung in klimatisierten Räumen</li></ul>";

    private const string ContractText =
        "<p><strong>Helios Muster Umzüge AG</strong><br>[[Bereich]]<br>Werkweg 7<br>5200 Brugg</p>"
        + "<p></p>"
        + "<p><strong>Umzugsvertrag zur Offerte [[OffertNummer]]</strong></p>"
        + "<p>Guten Tag</p>"
        + "<p>Wir sind mit der Offerte [[OffertNummer]] vom [[OffertDatum]] einverstanden und beauftragen Sie wie folgt:</p>"
        + "<p>Umziehende: [[Vorname]] [[Nachname]]<br>Termine: [[Termine]]<br>Volumen: [[Volumen]]<br>"
        + "von: [[LadePLZ]] [[LadeOrt]], [[LadeAdresse1]]<br>nach: [[AbladePLZ]] [[AbladeOrt]], [[AbladeAdresse1]]</p>"
        + "<p>[[Transportgut]]</p>"
        + "<p>Zahlungsart: Vorauszahlung oder Barzahlung am Umzugstag</p>"
        + "<p>Es gelten die Allgemeinen Umzugsbedingungen der Helios Muster Umzüge AG.</p>"
        + "<p></p><p>Ort, Datum: ______________________________</p><p></p>"
        + "<p>Unterschrift: ______________________________</p>";

    private static EffectivePrintLayoutDto Layout() =>
        new(
            Guid.Parse("5a7e0000-0000-4000-8000-00000000e021"),
            "Briefkopf Privatumzug",
            PrintLayoutSources.Department,
            PrintPageSetup.A4Portrait with { AddressWindowSide = PrintAddressWindowSide.Right },
            new PrintLetterhead
            {
                Logo = new PrintImage(LogoPng(), "image/png"),
                LogoPosition = PrintLogoPosition.Left,
                LogoWidthMm = 45,
                SenderLine = "Helios Muster Umzüge AG · Werkweg 7 · 5200 Brugg",
                HeaderRichText = "<p><strong>Helios Muster Umzüge AG</strong></p><p>[[Bereich]]</p><p>Werkweg 7, 5200 Brugg<br>Telefon 056 000 00 00</p>",
                FooterRichText = "<p>Helios Muster Umzüge AG · Werkweg 7 · 5200 Brugg · www.helios-muster.example · MWST-Nr. CHE-000.000.000 MWST</p>",
                ShowPageNumbers = true,
            });

    private static OfferPrintModel Model()
    {
        var one = new OfferPrintStage
        {
            Id = StageOne,
            Number = 1,
            Name = "Umzug Zürich – Baden",
            DescriptionText = "<p>Beladen in [[LadeOrt]] ab 07:30 Uhr, Entladen in [[AbladeOrt]] am Nachmittag.</p>",
            DateFrom = new DateOnly(2027, 3, 18),
            Addresses =
            [
                new OfferPrintStageAddress { TypeNumber = 1, SortOrder = 1, Street1 = "Rosenweg 12", Zip = "8001", City = "Zürich", Floor = "3. Stock", Elevator = "ja" },
                new OfferPrintStageAddress { TypeNumber = 2, SortOrder = 1, Street1 = "Lindenstrasse 4", Zip = "5400", City = "Baden", Floor = "Erdgeschoss" },
            ],
            Positions =
            [
                Line(PriceLineKind.Service, "2001", "Umzugsmitarbeiter", "Std.", 3m, 8m, 92m),
                Line(PriceLineKind.Service, "2010", "Möbelwagen 40 m³ mit Chauffeur", "Std.", 1m, 8m, 145m),
                Line(PriceLineKind.Sales, "1001", "Umzugskarton", "Stk.", 40m, 0m, 3.9m),
                Line(PriceLineKind.Sales, "1003", "Kleiderbox", "Stk.", 4m, 0m, 12.5m),
                Line(PriceLineKind.Fee, "4001", "Parkbewilligung", "", 1m, 0m, 60m),
            ],
        };
        var two = new OfferPrintStage
        {
            Id = StageTwo,
            Number = 2,
            Name = "Einlagerung",
            DateFrom = new DateOnly(2027, 3, 19),
            DateTo = new DateOnly(2027, 6, 18),
            Positions = [Line(PriceLineKind.WarehouseRent, "3101", "Lagerraum 10 m³", "Monat", 1m, 3m, 180m)],
        };

        // 2'208.00 + 1'160.00 + 156.00 + 50.00 + 60.00 + 540.00 = 4'174.00; MwSt. 8.1 % = 338.09.
        return new OfferPrintModel
        {
            Number = "3002026-1501",
            Title = "Privatumzug Zürich – Baden",
            OfferDate = new DateOnly(2026, 11, 25),
            Language = "de",
            DepartmentName = "Privatumzug",
            BranchName = "Umzug national",
            Reference = "Anfrage vom 20.11.2026",
            VolumeText = "ca. 45 m³",
            Recipient = new OfferPrintRecipient(
                ["Frau", "Lea Beispiel", "Rosenweg 12", "8001 Zürich"],
                "Beispiel",
                "Lea",
                "Sehr geehrte Frau Beispiel",
                "",
                "",
                "lea.beispiel@example.ch"),
            Clerk = new OfferPrintPerson("Marco Muster", "Marco", "Muster", "Umzugsberater", "056 000 00 11", "marco.muster@helios-muster.example"),
            Amounts = new OfferPrintAmounts(4174.00m, 0m, 4174.00m, 338.09m, 4512.10m, 4174.00m, 0m, 4174.00m),
            VatLines = [new OfferPrintVatLine("N81", 8.1m, 4174.00m, 338.09m)],
            Texts = new OfferPrintTexts(
                "<p>Vielen Dank für Ihre Anfrage und das angenehme Gespräch bei der Besichtigung. Gerne unterbreiten wir Ihnen unsere Offerte für Ihren Umzug.</p>",
                "<ul><li>Ein- und Auspacken der Küche</li><li>Demontage und Montage der Betten und Schränke</li><li>Transport mit gepolstertem Möbelwagen</li></ul>",
                "",
                "",
                "<p>Die Preise verstehen sich als Richtpreise; verrechnet wird nach Aufwand.</p>",
                "<p>Wir freuen uns auf Ihren Auftrag und stehen für Fragen gerne zur Verfügung.</p>",
                "<p>Umzugsgut: Möbel einer 3½-Zimmer-Wohnung, etwa 40 Kartons, ein Klavier.</p>"),
            Stages = [one, two],
        };
    }

    private static OfferPrintPosition Line(PriceLineKind kind, string number, string name, string unit, decimal quantity, decimal period, decimal price)
    {
        var factor = PriceLineKinds.UsesFactor(kind) ? period : 1m;
        var net = Math.Round(quantity * factor * price, 2, MidpointRounding.AwayFromZero);
        return new OfferPrintPosition
        {
            Kind = kind,
            ItemNumber = number,
            ItemName = name,
            UnitText = unit,
            Quantity = quantity,
            Period = period,
            UnitPrice = price,
            UnitPriceForeign = price,
            NetAmount = net,
            TotalAmount = net,
            NetAmountForeign = net,
            TotalAmountForeign = net,
        };
    }

    /// <summary>Platzhalter für ein Logo als PNG: dunkelblaue Fläche mit orangem Punkt und hellem Balken.</summary>
    private static byte[] LogoPng(int width = 360, int height = 120)
    {
        var raw = new byte[height * (1 + (width * 4))];
        var offset = 0;
        for (var y = 0; y < height; y++)
        {
            raw[offset++] = 0;
            for (var x = 0; x < width; x++)
            {
                var dx = x - (height / 2);
                var dy = y - (height / 2);
                (byte R, byte G, byte B) color =
                    (dx * dx) + (dy * dy) <= (height / 4) * (height / 4) ? ((byte)0xF2, (byte)0xA9, (byte)0x00)
                    : x > height && x < width - (height / 3) && Math.Abs(y - (height / 2)) <= height / 12 ? ((byte)0xFF, (byte)0xFF, (byte)0xFF)
                    : ((byte)0x16, (byte)0x3A, (byte)0x5F);
                raw[offset++] = color.R;
                raw[offset++] = color.G;
                raw[offset++] = color.B;
                raw[offset++] = 255;
            }
        }

        using var compressed = new MemoryStream();
        using (var zlib = new ZLibStream(compressed, CompressionLevel.Optimal, leaveOpen: true))
        {
            zlib.Write(raw);
        }

        using var png = new MemoryStream();
        png.Write([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);
        var header = new byte[13];
        BinaryPrimitives.WriteUInt32BigEndian(header, (uint)width);
        BinaryPrimitives.WriteUInt32BigEndian(header.AsSpan(4), (uint)height);
        header[8] = 8;
        header[9] = 6;
        WriteChunk(png, "IHDR", header);
        WriteChunk(png, "IDAT", compressed.ToArray());
        WriteChunk(png, "IEND", []);
        return png.ToArray();
    }

    private static void WriteChunk(Stream stream, string type, byte[] data)
    {
        var typeBytes = Encoding.ASCII.GetBytes(type);
        Span<byte> number = stackalloc byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(number, (uint)data.Length);
        stream.Write(number);
        stream.Write(typeBytes);
        stream.Write(data);
        BinaryPrimitives.WriteUInt32BigEndian(number, Crc(typeBytes, data));
        stream.Write(number);
    }

    private static uint Crc(byte[] type, byte[] data)
    {
        var crc = 0xFFFFFFFFu;
        foreach (var value in type.Concat(data))
        {
            crc ^= value;
            for (var bit = 0; bit < 8; bit++)
            {
                crc = (crc & 1) != 0 ? 0xEDB88320u ^ (crc >> 1) : crc >> 1;
            }
        }

        return crc ^ 0xFFFFFFFFu;
    }

    /// <summary>Gibt an den echten Renderer weiter und merkt sich das letzte Druckdokument.</summary>
    private sealed class RecordingRenderer(IPdfRenderer inner) : IPdfRenderer
    {
        public PrintDocument? Last { get; private set; }

        public Task<RenderedPdf> RenderAsync(PrintDocument document, CancellationToken cancellationToken = default)
        {
            Last = document;
            return inner.RenderAsync(document, cancellationToken);
        }
    }
}
