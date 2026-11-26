using System.Text;
using FluentAssertions;
using Helios.Modules.Order.Application.Papers;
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
        var document = new OrderPrintLayout("Muster", PrintPageSetup.A4Portrait, new PrintLetterhead
        {
            SenderLine = "Muster Umzüge AG · Bahnhofstrasse 1 · 8001 Zürich",
            HeaderRichText = "<p><strong>Muster Umzüge AG</strong><br>Bahnhofstrasse 1<br>8001 Zürich</p>",
            FooterRichText = "<p>Muster Umzüge AG · www.example.ch</p>",
        }).ApplyTo(paper.Document);

        var pdf = await _provider.GetRequiredService<IPdfRenderer>().RenderAsync(document);

        pdf.PageCount.Should().BeGreaterThan(0);
        Encoding.ASCII.GetString(pdf.Content, 0, 5).Should().Be("%PDF-");
        if (Environment.GetEnvironmentVariable(OutputVariable) is { Length: > 0 } folder)
        {
            Directory.CreateDirectory(folder);
            await File.WriteAllBytesAsync(Path.Combine(folder, $"auftrag-{OrderPaperKinds.Code(kind)}.pdf"), pdf.Content);
        }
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
