using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using FluentAssertions;
using Helios.Modules.Order.Application.Papers;
using Helios.Modules.Order.Application.Papers.MaterialSlips;
using Helios.Modules.Order.Domain.Calculation;
using Helios.Modules.Order.Domain.Orders;
using Helios.Shared.Application.Printing;
using Helios.Shared.Domain.Pricing;
using Helios.Shared.Printing;
using Microsoft.Extensions.DependencyInjection;

namespace Helios.Api.Tests.Integration.Order.Papers;

/// <summary>
/// Auftragspapiere durch die echte PDF-Bibliothek (<c>AddHeliosPrinting</c>): jedes Papier von
/// <see cref="OrderPaperFactory"/> lässt sich darstellen. Alle Daten sind erfunden. Ist die
/// Umgebungsvariable <c>HELIOS_PRINT_SAMPLES</c> gesetzt, schreibt der Test die PDF in diesen Ordner
/// («auftrag-order-slip.pdf» usw.).
/// </summary>
public sealed class OrderPaperSampleTests : IDisposable
{
    private const string OutputVariable = "HELIOS_PRINT_SAMPLES";

    private static readonly Guid DepartmentId = Guid.Parse("7d7d0000-0000-4000-8000-0000000000d1");
    private static readonly Guid AddressId = Guid.Parse("7d7d0000-0000-4000-8000-0000000000a1");
    private static readonly Guid ClerkId = Guid.Parse("7d7d0000-0000-4000-8000-0000000000b1");
    private static readonly Guid EmployeeId = Guid.Parse("7d7d0000-0000-4000-8000-0000000000e1");
    private static readonly Guid VatCode = Guid.Parse("7d7d0000-0000-4000-8000-0000000000c1");

    private readonly ServiceProvider _provider;

    public OrderPaperSampleTests()
    {
        var services = new ServiceCollection();
        services.AddHeliosPrinting();
        _provider = services.BuildServiceProvider();
    }

    public void Dispose() => _provider.Dispose();

    [Theory]
    [InlineData(OrderPaperKind.OrderSlip)]
    [InlineData(OrderPaperKind.PickingSlip)]
    [InlineData(OrderPaperKind.DeliveryNote)]
    [InlineData(OrderPaperKind.Confirmation)]
    public async Task Jedes_Papier_laesst_sich_als_PDF_darstellen(OrderPaperKind kind)
    {
        var source = Source(kind);
        var paper = OrderPaperFactory.Build(source);

        await RenderAsync(paper, $"auftrag-{OrderPaperKinds.Code(kind)}.pdf");
    }

    /// <summary>
    /// Materialschein (Lager-Welle W1, Paket PS): Lieferschein mit bestellter Menge, Referenz aus einem
    /// anderen Dossier, Firmenname und Unterschriften der Rückdatei (Andockstelle X6) sowie der leere
    /// Schein mit 29 Katalogartikeln (zweispaltig 15 Zeilen).
    /// </summary>
    [Fact]
    public async Task Der_Materialschein_mit_Unterschriften_und_der_leere_Schein_lassen_sich_darstellen()
    {
        var source = Source(OrderPaperKind.DeliveryNote) with
        {
            ShowOrderedQuantity = true,
            SourceOrderNumber = OrderNumbering.Compose(300, 12),
            SourceDossierNumber = "300.20.26.1000",
            MaterialSlipSettings = MaterialSlipSettings.Original with { CompanyName = "Muster Umzüge AG" },
        };
        var signature = SignaturePng();
        var signed = MaterialSlipFactory.Build(source, new MaterialSlipSignatures(signature, "Hans Fahrer", signature, "Erika Muster"));
        var items = Enumerable.Range(1, 29)
            .Select(index => new MaterialSlipCatalogItem(
                Guid.NewGuid(),
                $"A-{index:00}",
                index % 3 == 0 ? $"Kleiderbox Grösse {index:00}" : $"Umzugskarton Typ {index:00}",
                index % 3 == 0 ? PriceLineKind.Rent : PriceLineKind.Sales))
            .ToList();
        var blank = MaterialSlipFactory.BuildBlank(items, MaterialSlipSettings.Original, new DateOnly(2026, 11, 25));

        signed.Document.Blocks.OfType<PrintSignature>().Select(block => block.Caption)
            .Should().Equal("Absender\nHans Fahrer", "Muster Umzüge AG", "Empfänger\nErika Muster");
        blank.Document.Blocks.OfType<PrintTable>().First().Rows.Should().HaveCount(15);

        await RenderAsync(signed, "auftrag-materialschein-unterschrieben.pdf");
        await RenderAsync(blank, "auftrag-materialschein-leer.pdf");
    }

    private async Task RenderAsync(OrderPaperDocument paper, string sampleFileName)
    {
        var document = new OrderPrintLayout("Muster", PrintPageSetup.A4Portrait, new PrintLetterhead
        {
            SenderLine = "Muster Umzüge AG · Bahnhofstrasse 1 · 8001 Zürich",
            HeaderRichText = "<p><strong>Muster Umzüge AG</strong><br>Bahnhofstrasse 1<br>8001 Zürich</p>",
            FooterRichText = "<p>Muster Umzüge AG · www.example.ch</p>",
            ShowPageNumbers = true,
        }).ApplyTo(paper.Document);

        var pdf = await _provider.GetRequiredService<IPdfRenderer>().RenderAsync(document);

        pdf.PageCount.Should().BeGreaterThan(0);
        Encoding.ASCII.GetString(pdf.Content, 0, 5).Should().Be("%PDF-");
        if (Environment.GetEnvironmentVariable(OutputVariable) is { Length: > 0 } folder)
        {
            Directory.CreateDirectory(folder);
            await File.WriteAllBytesAsync(Path.Combine(folder, sampleFileName), pdf.Content);
        }
    }

    /// <summary>Ein erfundenes Bild einer Unterschrift (PNG, 240 × 80, dunkle Wellenlinie auf Weiss).</summary>
    private static PrintImage SignaturePng(int width = 240, int height = 80)
    {
        var raw = new byte[height * (1 + (width * 4))];
        var offset = 0;
        for (var y = 0; y < height; y++)
        {
            raw[offset++] = 0;
            for (var x = 0; x < width; x++)
            {
                var curve = (height / 2) + (int)(Math.Sin(x / 12.0) * (height / 4));
                var ink = Math.Abs(y - curve) <= 2;
                raw[offset++] = ink ? (byte)0x16 : (byte)0xFF;
                raw[offset++] = ink ? (byte)0x3A : (byte)0xFF;
                raw[offset++] = ink ? (byte)0x5F : (byte)0xFF;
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
        return new PrintImage(png.ToArray(), "image/png");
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

    private static OrderPaperSource Source(OrderPaperKind kind)
    {
        var order = OrderEntry.Create(
            OrderEntryId.New(),
            OrderNumbering.Compose(300, 17),
            new OrderOrigin { DepartmentId = DepartmentId },
            new OrderHeaderData
            {
                OrderDate = new DateOnly(2026, 11, 25),
                Title = "Umzug Familie Muster",
                CustomerAddressId = AddressId,
                ResponsibleUserId = ClerkId,
                CustomerReference = "PO-77",
                Phone1 = "044 111 22 33",
                TextIntroduction = "<p>Sehr geehrte Frau Muster</p><p>Wir bestätigen Ihren Auftrag [[Auftragsnummer]] wie folgt:</p>",
                TextOurServices = "<ul><li>Verpacken des Hausrats</li><li>Transport und Montage</li></ul>",
                TextClosing = "<p>Freundliche Grüsse</p>",
            });
        var tasks = new List<OrderPaperTaskSource>();
        foreach (var (number, option) in new[] { (1, false), (2, true) })
        {
            var task = OrderTask.Create(
                OrderTaskId.New(),
                order.Id,
                number,
                new OrderTaskData
                {
                    Name = option ? "Einlagerung (Option)" : "Umzug Zürich – Basel",
                    IsOption = option,
                    DateFrom = new DateOnly(2026, 12, number),
                    DepotTimeFrom = new TimeOnly(6, 30),
                    DepotTimeTo = new TimeOnly(18, 0),
                    CustomerTimeFrom = new TimeOnly(8, 0),
                    CustomerTimeTo = new TimeOnly(16, 0),
                    Description = "<p>Klavier im 3. OG, Lift vorhanden.</p>",
                    Freight = "<p>Hausrat einer 4½-Zimmer-Wohnung</p>",
                    Volume = "45 m³",
                    Instructions = "Parkbewilligung liegt bei.",
                },
                new OrderTaskState(OrderStatusRules.Dispatched));
            var positions = new List<OrderPosition>
            {
                Position(order, task, 2, "Möbelpacker", 3m, 85m, 8m, 1),
                Position(order, task, 2, "Möbelwagen 40 m³", 1m, 160m, 8m, 2),
                Position(order, task, 1, "Umzugskarton", 40m, 3.5m, 0m, 3),
                Position(order, task, 3, "Kleiderbox", 6m, 12m, 1m, 4),
                Position(order, task, 4, "Parkbewilligung", 1m, 60m, 0m, 5),
            };
            var addresses = new List<OrderTaskAddress>
            {
                OrderTaskAddress.Create(OrderTaskAddressId.New(), task.Id, 1, new OrderTaskAddressData
                {
                    Kind = OrderTaskAddressKinds.Loading, Name = "Muster", FirstName = "Erika", Street = "Seestrasse 5", Zip = "8001", City = "Zürich",
                    Floor = "3. OG", Elevator = "ja", Distance = "20 m", Phone1 = "079 000 00 00", Remarks = "Schlüssel beim Hauswart", PrintOnMaterialSlip = true,
                }),
                OrderTaskAddress.Create(OrderTaskAddressId.New(), task.Id, 2, new OrderTaskAddressData
                {
                    Kind = OrderTaskAddressKinds.Unloading, Name = "Muster", FirstName = "Erika", Street = "Rheinweg 10", Zip = "4058", City = "Basel", Floor = "EG",
                }),
            };
            var assignments = new List<OrderTaskAssignment>
            {
                OrderTaskAssignment.Create(OrderTaskAssignmentId.New(), task.Id, new OrderTaskAssignmentData
                {
                    ResourceKind = OrderResourceKinds.Employee, ResourceId = EmployeeId, DateFrom = task.DateFrom, DateTo = task.DateFrom, IsLeader = true,
                    DepotTimeFrom = new TimeOnly(6, 30), DepotTimeTo = new TimeOnly(18, 0),
                }),
            };
            tasks.Add(new OrderPaperTaskSource(task, positions, addresses, assignments));
        }

        var carrier = OrderCarrier.Create(OrderCarrierId.New(), order.Id, new OrderCarrierData { SortOrder = 1, CarrierTypeNumber = 1, VolumeM3 = 45m, WeightKg = 4200m, ContainerNo = "MSCU 123456-7" });
        var allPositions = tasks.SelectMany(task => task.Positions).ToList();
        var header = new PriceHeader(0m, 0m, 0m, 0m, 1m, true, false, 0m, 0m);
        var lines = allPositions
            .Select(position => (Line: new PriceLine(position.Id.Value, position.Kind, tasks.First(task => task.Task.Id == position.TaskId).Task.IsOption, position.Quantity, position.Factor, position.UnitPrice, position.UnitPriceForeign, 0m, true, false, VatCode), Result: Result(position)))
            .ToList();
        var prices = PriceCalculator.Summarize(header, lines, new PricingOptions());
        var vat = VatCalculator.Calculate(header, prices, lines.Select(entry => entry.Line).ToList(), new Dictionary<Guid, decimal?> { [VatCode] = 8.1m }, new PricingOptions());

        var names = new OrderPaperNames
        {
            Addresses = new Dictionary<Guid, OrderPaperAddress>
            {
                [AddressId] = new(AddressId, "", "Muster", "Erika", "", "", "Seestrasse 5", "", "8001", "Zürich", null, "", "", "", []),
            },
            Users = new Dictionary<Guid, OrderPaperPerson> { [ClerkId] = new(ClerkId, "Anna Beispiel", "044 555 66 77", "anna@example.ch") },
            Resources = new Dictionary<OrderPaperResourceKey, string> { [new OrderPaperResourceKey(OrderResourceKinds.Employee, EmployeeId)] = "Träger Hans" },
        };

        return new OrderPaperSource
        {
            Kind = kind,
            Order = order,
            Tasks = OrderPaperKinds.IsTaskPaper(kind) ? [tasks[0]] : tasks,
            Carriers = [carrier],
            Names = names,
            RecipientAddressId = AddressId,
            DossierNumber = "300.20.26.1878",
            Amounts = new OrderPaperAmounts(prices, vat),
            PrintedOn = new DateOnly(2026, 11, 25),
        };
    }

    private static OrderPosition Position(OrderEntry order, OrderTask task, int groupType, string name, decimal quantity, decimal price, decimal factor, int sequence)
    {
        var position = OrderPosition.Create(
            OrderPositionId.New(),
            order.Id,
            task.Id,
            sequence,
            new OrderPositionItem(Guid.NewGuid(), "A-" + sequence, name, 1, groupType, false, true, false, VatCode),
            new OrderPositionData { Quantity = quantity, Factor = factor, UnitPrice = price, UnitPriceForeign = price, Room = "Wohnzimmer" });
        var net = Math.Round(quantity * price * (groupType is 2 or 3 ? factor : 1m), 2);
        var amounts = new PriceAmounts(net, 0m, 0m, 0m, 0m, net);
        position.ApplyCalculation(new PriceLineResult(position.Id.Value, 0m, amounts, amounts));
        return position;
    }

    private static PriceLineResult Result(OrderPosition position)
    {
        var amounts = new PriceAmounts(position.NetAmount, 0m, 0m, 0m, 0m, position.TotalAmount);
        return new PriceLineResult(position.Id.Value, 0m, amounts, amounts);
    }
}
